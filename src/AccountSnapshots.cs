using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// These eight public fields are the entire on-disk format. Raw account info stays in Quota.
internal sealed class AccountSnapshot {
    public string AccountId,MaskedEmail,PlanName,UpdatedUtcIso;
    public decimal? FiveHourFraction,WeeklyFraction;
    public string FiveHourResetIso,WeeklyResetIso;

    internal DateTimeOffset UpdatedUtc { get { return DateTimeOffset.Parse(UpdatedUtcIso,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal); } }
    internal DateTimeOffset? FiveHourResetUtc { get { return ParseReset(FiveHourResetIso); } }
    internal DateTimeOffset? WeeklyResetUtc { get { return ParseReset(WeeklyResetIso); } }

    static DateTimeOffset? ParseReset(string iso){
        DateTimeOffset reset;
        return Quota.TryReset(iso,out reset)?(DateTimeOffset?)reset:null;
    }
}

internal sealed class ProjectedBucket {
    internal bool Available,ProjectedRefilled;
    internal decimal? DisplayFraction;
    internal string StatusText;
}

internal sealed class AccountSnapshotStore {
    internal const string FileName="account-quotas.json";
    internal static readonly string DefaultPath=Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QuotaBuddy",FileName);
    const int MaxAccounts=4;
    static readonly object WriteLock=new object();
    static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
    readonly string path;
    internal string ActiveAccountId { get; set; }

    internal AccountSnapshotStore():this(DefaultPath){}
    internal AccountSnapshotStore(string path){this.path=path;}

    internal static string ComputeAccountId(string email){
        if(string.IsNullOrWhiteSpace(email) || email.IndexOf('@')<0)return null;
        string normalized=email.Trim().ToLowerInvariant();
        using(var sha=SHA256.Create()){
            byte[] hash=sha.ComputeHash(Encoding.UTF8.GetBytes(" HakimiQuotaAccount:v1:"+normalized));
            return BitConverter.ToString(hash,0,8).Replace("-","").ToLowerInvariant();
        }
    }

    static bool ValidDomain(string domain){
        if(domain.Length>253 || domain.IndexOf('.')<0)return false;
        foreach(string label in domain.Split('.')){
            if(label.Length==0 || label.Length>63 || label[0]=='-' || label[label.Length-1]=='-' ||
               Regex.IsMatch(label,@"[^\p{L}\p{M}\p{Nd}-]"))return false;
        }
        return true;
    }

    internal static string MaskEmail(string email){
        if(string.IsNullOrWhiteSpace(email))return null;
        email=email.Trim();
        int at=email.LastIndexOf('@');
        if(at<0)return null;
        string local=email.Substring(0,at),domain=email.Substring(at+1);
        string suffix="@"+(ValidDomain(domain)?domain:"***");
        if(local.IndexOf('@')>=0 || local.Any(char.IsControl))return "*"+suffix;
        // Don't split a surrogate pair or a base character and its combining marks.
        var parts=new StringInfo(local);
        int count=parts.LengthInTextElements;
        if(count<=1)return "*"+suffix;
        string first=parts.SubstringByTextElements(0,count>=4?2:1);
        string last=count>=3?parts.SubstringByTextElements(count-1):"";
        return first+"***"+last+suffix;
    }

    // Plan names also come from the server. Never allow them to smuggle an address into a snapshot.
    static string SafePlan(string plan){
        if(string.IsNullOrWhiteSpace(plan) || plan.Length>128 || plan.IndexOf('@')>=0 || plan.Any(char.IsControl))return null;
        return plan.Trim();
    }

    internal static ProjectedBucket ProjectStatus(decimal? fraction,DateTimeOffset? resetUtc,DateTimeOffset nowUtc,bool isCurrentAccount){
        if(!fraction.HasValue || fraction<0m || fraction>1m)return new ProjectedBucket{StatusText="暂无数据"};
        var bucket=new ProjectedBucket{Available=true,DisplayFraction=fraction};
        if(resetUtc.HasValue && nowUtc>=resetUtc.Value){
            bucket.ProjectedRefilled=!isCurrentAccount;
            if(bucket.ProjectedRefilled)bucket.DisplayFraction=1m;
            bucket.StatusText=isCurrentAccount?"已到点，待同步":"推算已回满 · 待切号同步";
            return bucket;
        }
        bucket.StatusText=RefillMonitor.FormatPercentValue(fraction.Value);
        if(fraction==1m)bucket.StatusText+=" · 满额";
        else if(resetUtc.HasValue){
            var remaining=resetUtc.Value-nowUtc;
            long minutes=(long)Math.Ceiling(remaining.TotalMinutes),hours=minutes/60;
            string countdown;
            if(hours>=24)countdown=hours/24+"天"+(hours%24>0?hours%24+"小时":"");
            else if(hours>0)countdown=hours+"小时"+(minutes%60>0?minutes%60+"分":"");
            else countdown=remaining.TotalMinutes<1?"不到1分钟":minutes+"分钟";
            bucket.StatusText+=" · "+countdown+"后";
        }
        return bucket;
    }

    static string Iso(DateTimeOffset date){return date.UtcDateTime.ToString("o",CultureInfo.InvariantCulture);}

    static string ResetIso(Quota.Entry entry){
        DateTimeOffset reset;
        return entry!=null && Quota.TryReset(entry.RawReset,out reset)?Iso(reset):null;
    }

    static bool SelectBuckets(List<Quota.Group> groups,out Quota.Entry five,out Quota.Entry week){
        five=week=null;
        if(groups==null)return false;
        // Prefer an explicit Gemini group. Older responses can have only unnamed, ungrouped buckets.
        foreach(var group in groups){
            if(group==null)continue;
            Quota.Entry groupFive=null,groupWeek=null;
            bool gemini=false;
            foreach(var entry in group.Entries){
                if(entry==null || !entry.Fraction.HasValue || entry.Fraction<0m || entry.Fraction>1m)continue;
                string name=group.Name+" "+entry.GroupName;
                if(Quota.IsThirdPartyBucket(name,entry.Id,entry.Label) || name.IndexOf("3p",StringComparison.OrdinalIgnoreCase)>=0)continue;
                var period=Quota.PeriodOf(entry.Window,entry.Label,entry.Id);
                if(period==Quota.Period.FiveHours && groupFive==null)groupFive=entry;
                else if(period==Quota.Period.Weekly && groupWeek==null)groupWeek=entry;
                else continue;
                if((name+" "+entry.Id+" "+entry.Label).IndexOf("gemini",StringComparison.OrdinalIgnoreCase)>=0)gemini=true;
            }
            if(groupFive==null && groupWeek==null)continue;
            if(gemini || (five==null && week==null)){five=groupFive;week=groupWeek;}
            if(gemini)break;
        }
        return five!=null || week!=null;
    }

    internal bool Record(string rawEmail,string planName,List<Quota.Group> groups,DateTimeOffset nowUtc){
        string id=ComputeAccountId(rawEmail);
        if(id==null)return false;
        string masked=MaskEmail(rawEmail);
        // A literal '*' is legal in an address and could otherwise match our mask verbatim.
        if(rawEmail.Trim().LastIndexOf('@')<=0 || masked.IndexOf(rawEmail.Trim(),StringComparison.OrdinalIgnoreCase)>=0)return false;
        Quota.Entry five,week;
        if(!SelectBuckets(groups,out five,out week))return false;
        var snapshot=new AccountSnapshot{
            AccountId=id,MaskedEmail=masked,PlanName=SafePlan(planName),UpdatedUtcIso=Iso(nowUtc),
            FiveHourFraction=five==null?null:five.Fraction,FiveHourResetIso=ResetIso(five),
            WeeklyFraction=week==null?null:week.Fraction,WeeklyResetIso=ResetIso(week)
        };
        lock(WriteLock){
            List<AccountSnapshot> list;string active;
            if(!TryLoad(out list,out active))return false;
            if(list.Any(a=>a.AccountId==id && a.UpdatedUtc>nowUtc))return false;
            list.RemoveAll(a=>a.AccountId==id);
            list.Insert(0,snapshot);
            return Save(list.OrderByDescending(a=>a.UpdatedUtc).Take(MaxAccounts).ToList());
        }
    }

    static bool ValidSnapshot(AccountSnapshot item){
        DateTimeOffset updated;
        if(item==null || !Regex.IsMatch(item.AccountId??"",@"\A[0-9a-f]{16}\z") ||
           !Quota.TryReset(item.UpdatedUtcIso,out updated) || item.PlanName!=SafePlan(item.PlanName))return false;
        string masked=item.MaskedEmail??"";
        int at=masked.LastIndexOf('@');
        if(at<1 || masked.Length>512)return false;
        string local=masked.Substring(0,at),domain=masked.Substring(at+1);
        if((domain!="***" && !ValidDomain(domain)) || local.Any(char.IsControl) || local.IndexOf('@')>=0)return false;
        if(local!="*" && !local.Contains("***"))return false;
        return (item.FiveHourFraction.HasValue || item.WeeklyFraction.HasValue) &&
            !(item.FiveHourFraction<0m || item.FiveHourFraction>1m || item.WeeklyFraction<0m || item.WeeklyFraction>1m) &&
            (string.IsNullOrEmpty(item.FiveHourResetIso) || item.FiveHourResetUtc.HasValue) &&
            (string.IsNullOrEmpty(item.WeeklyResetIso) || item.WeeklyResetUtc.HasValue);
    }

    internal List<AccountSnapshot> Load(){
        List<AccountSnapshot> list;string active;
        TryLoad(out list,out active);
        return list;
    }

    internal bool TryLoad(out List<AccountSnapshot> list,out string activeAccountId){
        list=new List<AccountSnapshot>();activeAccountId=null;
        if(string.IsNullOrEmpty(path))return true;
        try{
            string json;
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                if(stream.Length==0)return true;
                if(stream.Length>64*1024)return false;
                using(var reader=new StreamReader(stream,Utf8))json=reader.ReadToEnd();
            }
            var saved=new JavaScriptSerializer().Deserialize<List<AccountSnapshot>>(json);
            if(saved==null || saved.Count>MaxAccounts || !saved.All(ValidSnapshot) ||
               saved.Select(a=>a.AccountId).Distinct().Count()!=saved.Count)return false;
            list=saved.OrderByDescending(a=>a.UpdatedUtc).ToList();
            if(list.Count>0)activeAccountId=list.Any(a=>a.AccountId==ActiveAccountId)?ActiveAccountId:list[0].AccountId;
            return true;
        }catch(FileNotFoundException){return true;}
        catch(DirectoryNotFoundException){return true;}
        catch(Exception){return false;}
    }

    bool Save(List<AccountSnapshot> list){
        if(string.IsNullOrEmpty(path) || !list.All(ValidSnapshot))return false;
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            string dir=Path.GetDirectoryName(path);
            if(!string.IsNullOrEmpty(dir))Directory.CreateDirectory(dir);
            File.WriteAllText(tmp,new JavaScriptSerializer().Serialize(list),Utf8);
            if(File.Exists(path))File.Replace(tmp,path,null);
            else File.Move(tmp,path);
            return true;
        }catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
        catch(ArgumentException){return false;}
        finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }

    internal bool Forget(string accountId){
        lock(WriteLock){
            List<AccountSnapshot> list;string active;
            if(!TryLoad(out list,out active) || list.RemoveAll(a=>a.AccountId==accountId)==0)return false;
            return Save(list);
        }
    }

    internal bool ClearAll(){
        lock(WriteLock){
            List<AccountSnapshot> list;string active;
            if(string.IsNullOrEmpty(path) || !TryLoad(out list,out active))return false;
            try{File.Delete(path);return true;}
            catch(DirectoryNotFoundException){return true;}
            catch(IOException){return false;}
            catch(UnauthorizedAccessException){return false;}
        }
    }
}
