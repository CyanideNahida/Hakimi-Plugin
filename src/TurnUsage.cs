using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

internal static class TurnUsage {
    static readonly Regex StateName=new Regex(@"^(?:[a-f0-9]{32}\.turn|[0-9]{19}-[a-f0-9]{32}\.(?:notice|say|ledger))(?:\.[a-f0-9]{32}\.tmp)?\z",RegexOptions.CultureInvariant);
    static readonly Regex TranscriptSender=new Regex(@"\bsender=([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})(?=\s|$)",RegexOptions.CultureInvariant);
    static readonly TimeSpan StartupGraceWindow=TimeSpan.FromSeconds(15);
    public sealed class SayRequest {
        public string Message;
        public bool Sound,Toast;
        public int DurationSeconds;
    }
    public sealed class Bucket {
        public string Id,Window,Label,Reset,GroupName;
        public bool Percent;
        public decimal Value;
    }
    public sealed class Sample {
        public int HostPid;
        public List<Bucket> Buckets=new List<Bucket>();
    }
    public sealed class Turn {
        public Sample Before;
        public bool Shared,Waiting,Closed;
        public int StartStep=-1;
        public int ServerPid;
    }
    static readonly TimeSpan PeerActiveWindow=TimeSpan.FromMinutes(5);
    static readonly TimeSpan WaitingActiveWindow=TimeSpan.FromMinutes(15);
    internal static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "QuotaBuddy","turns-"+Process.GetCurrentProcess().SessionId);
    static readonly string MutexName=@"Local\QuotaBuddyTurns-"+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
    internal static readonly string BalanceChangedName=MutexName+"-BalanceChanged";
    internal const string ResetPrefix="重置时间 ";
    internal const string RemainingPrefix="剩余 ";
    internal const string SharedHeader="本轮消耗（含并发）";
    const string WatermarkFileName="watermark.json";

    static string FormatValue(decimal value,bool percent){
        if(!percent)return value.ToString("G29",CultureInfo.InvariantCulture)+" 额度单位";
        if(value==0m || value==100m)return value.ToString("0",CultureInfo.InvariantCulture)+"%";
        if(value>0 && value<0.01m)return "<0.01%";
        if(value<100 && value>99.99m)return ">99.99%";
        return value.ToString("0.00",CultureInfo.InvariantCulture)+"%";
    }

    internal static Sample Parse(string json,int pid){ return Parse(json,pid,false); }
    internal static Sample Parse(string json,int pid,bool includeAllModels){
        var sample=new Sample{HostPid=pid};
        foreach(var entry in Quota.Groups(json,includeAllModels).SelectMany(group=>group.Entries)){
            if(entry.Id=="" || sample.Buckets.Any(b=>b.Id==entry.Id && b.Window==entry.Window))continue;
            sample.Buckets.Add(new Bucket{Id=entry.Id,Window=entry.Window,Label=entry.Label,Reset=entry.RawReset,
                GroupName=entry.GroupName??"",Percent=entry.Fraction.HasValue,Value=entry.Remaining});
        }
        return sample;
    }
    static Sample Capture(){
        try{
            bool includeAll=AlertSettings.Load(AlertSettings.DefaultPath).ShowAllModels;
            using(var self=Process.GetCurrentProcess()){
                Sample sample=null;
                Quota.ReadForSession(self.SessionId,7500,(json,serverPid)=>{sample=Parse(json,serverPid,includeAll);return "";});
                return sample;
            }
        }catch(Exception){return null;}
    }
    static bool HasBuckets(Sample sample){
        return sample!=null && sample.Buckets!=null && sample.Buckets.Count>0;
    }
    static bool SameReset(string first,string second){
        if(first==second)return true;
        DateTimeOffset a,b;
        return Quota.TryReset(first,out a) && Quota.TryReset(second,out b) && a==b;
    }
    static bool CompatibleReset(Bucket before,Bucket after){
        if(SameReset(before.Reset,after.Reset))return true;
        // Rolling 5h/weekly buckets omit resetTime while completely unused (100%);
        // the server begins returning resetTime on the first turn that spends from them.
        return string.IsNullOrEmpty(before.Reset) && before.Percent && before.Value>=100m;
    }
    internal static string Difference(Turn turn,Sample after){
        string status;
        List<UsageHistory.BucketDelta> deltas;
        return Analyze(turn,after,out status,out deltas);
    }
    internal static string Analyze(Turn turn,Sample after,out string status,out List<UsageHistory.BucketDelta> deltas){
        deltas=new List<UsageHistory.BucketDelta>();
        var before=turn==null?null:turn.Before;
        if(!HasBuckets(before) || !HasBuckets(after) || after.HostPid!=before.HostPid){
            if(turn!=null && turn.Shared){status="parallel";return "有对话并行，无法单独计算本轮消耗。";}
            status="missing";
            return "缺少可比较的余额，无法计算本轮消耗。";
        }
        var changes=new List<string>();bool skipped=after.Buckets.Count!=before.Buckets.Count;
        foreach(var item in before.Buckets.Select(b=>new {Bucket=b,Cycle=Quota.PeriodOf(b.Window,b.Label,b.Id)}).OrderBy(x=>x.Cycle)){
            var b=item.Bucket;
            var end=after.Buckets.Find(x=>x.Id==b.Id && x.Window==b.Window);
            if(end==null || b.Percent!=end.Percent || !CompatibleReset(b,end) || end.Value>b.Value){skipped=true;continue;}
            decimal used=b.Value-end.Value;
            if(used==0)continue;
            string label=Quota.FriendlyBucketLabel(item.Cycle,b.GroupName,b.Id,b.Label);
            string usedText=!b.Percent
                ?used.ToString("G29",CultureInfo.InvariantCulture)+" 额度单位"
                :(used<0.01m?"<0.01%":used.ToString("0.00",CultureInfo.InvariantCulture)+"%");
            changes.Add(label+" · "+usedText);
            changes.Add(RemainingPrefix+FormatValue(end.Value,b.Percent));
            DateTimeOffset reset;
            if(Quota.TryReset(end.Reset,out reset))changes.Add(ResetPrefix+reset.ToString("o",CultureInfo.InvariantCulture));
            deltas.Add(new UsageHistory.BucketDelta{
                Id=b.Id??"",Group=b.GroupName??"",Label=label,PeriodCode=(int)item.Cycle,
                Percent=b.Percent,Used=used,Remaining=end.Value
            });
        }
        if(changes.Count==0){
            status=skipped?"reset":"zero";
            return skipped?"额度已刷新或分组有变化，无法计算本轮消耗。":"本轮额度暂未观察到扣减。";
        }
        status="ok";
        string header=turn.Shared?SharedHeader:"本轮消耗";
        return header+"\n"+string.Join("\n",changes)+(skipped?"\n部分额度无法比较。":"");
    }
    static Sample ReadWatermark(string folder,JavaScriptSerializer json){
        try{
            string wmPath=Path.Combine(folder,WatermarkFileName);
            if(!File.Exists(wmPath))return null;
            string raw=ReadTextShared(wmPath);
            return raw==null?null:json.Deserialize<Sample>(raw);
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}
        return null;
    }
    static void WriteWatermark(string folder,Sample after,JavaScriptSerializer json){
        if(!HasBuckets(after))return;
        try{
            var prev=ReadWatermark(folder,json);
            var merged=new Sample{HostPid=after.HostPid};
            foreach(var b in after.Buckets){
                decimal val=b.Value;
                if(prev!=null && prev.HostPid==after.HostPid && prev.Buckets!=null){
                    var old=prev.Buckets.Find(x=>x.Id==b.Id && x.Window==b.Window);
                    // Within the same reset window, watermark moves monotonically downward with real quota spend.
                    if(old!=null && old.Percent==b.Percent && CompatibleReset(old,b) && old.Value<val)val=old.Value;
                }
                merged.Buckets.Add(new Bucket{Id=b.Id,Window=b.Window,Label=b.Label,Reset=b.Reset,GroupName=b.GroupName,Percent=b.Percent,Value=val});
            }
            Write(Path.Combine(folder,WatermarkFileName),json.Serialize(merged));
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static List<UsageHistory.BucketDelta> LedgerDeltasWithWatermark(Turn turn,Sample after,Sample watermark,List<UsageHistory.BucketDelta> rawDeltas){
        if(turn==null || !turn.Shared || rawDeltas==null || rawDeltas.Count==0 || !HasBuckets(turn.Before) || !HasBuckets(after) ||
           !HasBuckets(watermark) || watermark.HostPid!=after.HostPid)
            return rawDeltas;
        var adjusted=new List<UsageHistory.BucketDelta>(rawDeltas.Count);
        foreach(var d in rawDeltas){
            var beforeBucket=turn.Before.Buckets.Find(x=>x.Id==d.Id && (int)Quota.PeriodOf(x.Window,x.Label,x.Id)==d.PeriodCode);
            var afterBucket=after.Buckets.Find(x=>x.Id==d.Id && (int)Quota.PeriodOf(x.Window,x.Label,x.Id)==d.PeriodCode);
            if(beforeBucket==null || afterBucket==null){adjusted.Add(d);continue;}
            var wmBucket=watermark.Buckets.Find(x=>x.Id==afterBucket.Id && x.Window==afterBucket.Window);
            decimal effectiveBefore=beforeBucket.Value;
            if(wmBucket!=null && wmBucket.Percent==afterBucket.Percent && CompatibleReset(wmBucket,afterBucket) && wmBucket.Value<effectiveBefore){
                effectiveBefore=wmBucket.Value;
            }
            decimal incremental=effectiveBefore-afterBucket.Value;
            if(incremental<=0m)continue;
            adjusted.Add(new UsageHistory.BucketDelta{
                Id=d.Id,Group=d.Group,Label=d.Label,PeriodCode=d.PeriodCode,
                Percent=d.Percent,Used=incremental,Remaining=d.Remaining
            });
        }
        return adjusted;
    }
    static string ExpandHome(string path,string userProfile){
        if(string.IsNullOrWhiteSpace(path))return "";
        if(path.StartsWith("~/") || path.StartsWith(@"~\"))
            path=Path.Combine(userProfile,path.Substring(2));
        try{return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);}
        catch(ArgumentException){return "";}
        catch(NotSupportedException){return "";}
        catch(PathTooLongException){return "";}
    }
    internal static bool IsDesktopConversation(IDictionary<string,object> meta,Guid id,string userProfile){
        string brainDir=Path.GetFullPath(Path.Combine(userProfile,@".gemini\antigravity\brain",id.ToString("D")))
            .TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
        string brainPrefix=brainDir+Path.DirectorySeparatorChar;
        string rawTranscript=Quota.Text(meta,"transcriptPath");
        if(!string.IsNullOrWhiteSpace(rawTranscript)){
            string transcript=ExpandHome(rawTranscript,userProfile);
            return transcript!="" &&
                   transcript.StartsWith(brainPrefix,StringComparison.OrdinalIgnoreCase) &&
                   transcript.EndsWith(".jsonl",StringComparison.OrdinalIgnoreCase);
        }
        string artifacts=ExpandHome(Quota.Text(meta,"artifactDirectoryPath"),userProfile);
        return artifacts!="" &&
               (string.Equals(artifacts,brainDir,StringComparison.OrdinalIgnoreCase) ||
                artifacts.StartsWith(brainPrefix,StringComparison.OrdinalIgnoreCase));
    }
    static bool TryIntField(IDictionary<string,object> meta,string key,int omittedDefault,out int value){
        object raw;
        if(meta==null || !meta.TryGetValue(key,out raw) || raw==null){
            value=omittedDefault;
            return true;
        }
        return int.TryParse(Convert.ToString(raw,CultureInfo.InvariantCulture),NumberStyles.Integer,CultureInfo.InvariantCulture,out value);
    }
    internal static bool WithHistoryLock(Func<bool> action){return WithMutex(action);}
    static bool WithMutex(Func<bool> action){
        using(var gate=new Mutex(false,MutexName)){
            try{if(!gate.WaitOne(7000))return false;}catch(AbandonedMutexException){}
            try{return action();}
            finally{gate.ReleaseMutex();}
        }
    }
    static void SignalBalanceChanged(){
        EventWaitHandle signal;
        if(EventWaitHandle.TryOpenExisting(BalanceChangedName,out signal))using(signal)signal.Set();
    }
    static readonly object ServerPidLock=new object();
    static readonly Stopwatch ServerPidClock=Stopwatch.StartNew();
    static int cachedServerPid;
    static TimeSpan cachedServerPidAt;
    static bool hasCachedServerPid;
    static int CurrentServerPid(bool allowCache){
        if(allowCache){
            lock(ServerPidLock){
                if(hasCachedServerPid && ServerPidClock.Elapsed-cachedServerPidAt<TimeSpan.FromSeconds(15))return cachedServerPid;
            }
        }
        int pid=0;
        try{using(var self=Process.GetCurrentProcess())pid=Quota.FindActiveServerPid(self.SessionId);}
        catch(Exception){pid=0;}
        lock(ServerPidLock){cachedServerPid=pid;cachedServerPidAt=ServerPidClock.Elapsed;hasCachedServerPid=true;}
        return pid;
    }
    internal static bool IsTurnActive(Turn turn,DateTime fileLastWriteUtc,DateTime nowUtc,int currentServerPid){
        if(turn==null || turn.Closed)return false;
        if(currentServerPid>0 && turn.ServerPid>0 && turn.ServerPid!=currentServerPid)return false;
        var window=turn.Waiting?WaitingActiveWindow:PeerActiveWindow;
        return nowUtc-fileLastWriteUtc<=window;
    }
    static Quota.ConversationInfo DefaultProbeConversationInfo(Guid id){
        try{
            using(var self=Process.GetCurrentProcess())return Quota.QueryConversationInfo(self.SessionId,id,500);
        }catch(Exception){return new Quota.ConversationInfo();}
    }
    static bool TryParseTurnId(string path,out Guid id){
        id=Guid.Empty;
        string name=Path.GetFileNameWithoutExtension(path);
        return !string.IsNullOrEmpty(name) && Guid.TryParseExact(name,"N",out id);
    }
    static bool ShouldAutoCloseByServerInfo(Turn turn,DateTime fileLastWriteUtc,DateTime nowUtc,Quota.ConversationInfo info){
        if(turn==null || turn.Closed || info==null)return false;
        if(info.IsSubagent)return true;
        if(info.RunState==Quota.ConversationRunState.CanceledOrMissing)return true;
        if(info.RunState==Quota.ConversationRunState.Idle && !turn.Waiting && nowUtc-fileLastWriteUtc>=StartupGraceWindow)return true;
        return false;
    }
    static bool IsMetaSubagent(IDictionary<string,object> meta,Guid id,out Guid rootId){
        rootId=Guid.Empty;
        if(meta==null)return false;
        string parentRaw=Quota.Text(meta,"parentConversationId");
        string rootRaw=Quota.Text(meta,"rootConversationId");
        Guid parsedParent=Guid.Empty;
        bool hasParentGuid=!string.IsNullOrWhiteSpace(parentRaw) && Guid.TryParse(parentRaw,out parsedParent);
        bool hasValidParent=(hasParentGuid && parsedParent!=Guid.Empty && parsedParent!=id) ||
            (!hasParentGuid && !string.IsNullOrWhiteSpace(parentRaw));
        if(!string.IsNullOrWhiteSpace(rootRaw))Guid.TryParse(rootRaw,out rootId);
        if(rootId==Guid.Empty && hasParentGuid && parsedParent!=Guid.Empty)rootId=parsedParent;
        if(hasValidParent)return true;
        if(rootId!=Guid.Empty && id!=Guid.Empty && rootId!=id)return true;
        return object.Equals(Quota.Get(meta,"isSubagent"),true);
    }
    static bool TryReadTranscriptSubagent(IDictionary<string,object> meta,Guid id,string userProfile,out Guid parentId){
        parentId=Guid.Empty;
        string transcript=ExpandHome(Quota.Text(meta,"transcriptPath"),userProfile);
        if(string.IsNullOrEmpty(transcript)){
            string artifacts=ExpandHome(Quota.Text(meta,"artifactDirectoryPath"),userProfile);
            if(!string.IsNullOrEmpty(artifacts))transcript=Path.Combine(artifacts,@".system_generated\logs\transcript.jsonl");
        }
        if(string.IsNullOrEmpty(transcript) || !File.Exists(transcript))return false;
        try{
            string firstLine;
            using(var stream=new FileStream(transcript,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using(var reader=new StreamReader(stream))
                firstLine=reader.ReadLine();
            if(string.IsNullOrWhiteSpace(firstLine) ||
               firstLine.IndexOf("\"SYSTEM_MESSAGE\"",StringComparison.OrdinalIgnoreCase)<0)return false;
            var step=new JavaScriptSerializer{MaxJsonLength=Math.Max(2097152,firstLine.Length*2)}.Deserialize<Dictionary<string,object>>(firstLine);
            if(step==null)return false;
            int idx;
            if(!TryIntField(step,"step_index",0,out idx) || idx!=0)return false;
            if(!Quota.Text(step,"source").Equals("SYSTEM",StringComparison.OrdinalIgnoreCase))return false;
            if(!Quota.Text(step,"type").Equals("SYSTEM_MESSAGE",StringComparison.OrdinalIgnoreCase))return false;
            var match=TranscriptSender.Match(Quota.Text(step,"content"));
            if(!match.Success)return false;
            Guid sender;
            if(!Guid.TryParse(match.Groups[1].Value,out sender) || sender==Guid.Empty || sender==id)return false;
            parentId=sender;
            return true;
        }catch(Exception){return false;}
    }
    static void TouchOpenRootTurn(string folder,Guid rootId){
        if(string.IsNullOrEmpty(folder) || rootId==Guid.Empty)return;
        try{
            string rootPath=Path.Combine(folder,rootId.ToString("N")+".turn");
            if(!File.Exists(rootPath))return;
            var turn=ReadTurn(rootPath,new JavaScriptSerializer());
            if(turn!=null && !turn.Closed)File.SetLastWriteTimeUtc(rootPath,DateTime.UtcNow);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static void CloseStraySubagentTurn(string folder,Guid subagentId){
        if(string.IsNullOrEmpty(folder) || subagentId==Guid.Empty)return;
        try{
            string subPath=Path.Combine(folder,subagentId.ToString("N")+".turn");
            if(!File.Exists(subPath))return;
            var json=new JavaScriptSerializer();
            var turn=ReadTurn(subPath,json);
            if(turn==null || turn.Closed)return;
            turn.Waiting=false;turn.Closed=true;turn.Before=null;
            Write(subPath,json.Serialize(turn));
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static void TryCloseStaleTurn(string path,DateTime expectedMtimeUtc,JavaScriptSerializer json,bool alreadyLocked){
        Action close=()=>{
            try{
                if(!File.Exists(path))return;
                if(File.GetLastWriteTimeUtc(path)!=expectedMtimeUtc)return;
                var latest=ReadTurn(path,json);
                if(latest==null || latest.Closed)return;
                latest.Waiting=false;
                latest.Closed=true;
                latest.Before=null;
                Write(path,json.Serialize(latest));
            }catch(IOException){}catch(UnauthorizedAccessException){}
        };
        if(alreadyLocked)close();
        else WithMutex(()=>{close();return true;});
    }
    static bool IsTerminalCancelReason(string reason){
        if(string.IsNullOrWhiteSpace(reason))return false;
        return reason.Equals("USER_CANCELED",StringComparison.OrdinalIgnoreCase) ||
               reason.Equals("USER_CANCELLED",StringComparison.OrdinalIgnoreCase) ||
               reason.Equals("TERMINAL_CUSTOM_HOOK",StringComparison.OrdinalIgnoreCase);
    }
    static string ReadTextShared(string path){
        for(int attempt=0;attempt<3;attempt++){
            try{
                using(var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                using(var sr=new StreamReader(fs,System.Text.Encoding.UTF8))
                    return sr.ReadToEnd();
            }catch(IOException){
                if(attempt==2)throw;
                Thread.Sleep(10);
            }
        }
        return null;
    }
    static void FlushPendingLedger(string folder,string historyPath,JavaScriptSerializer json){
        if(string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(historyPath) || !Directory.Exists(folder))return;
        try{
            foreach(string pending in Directory.EnumerateFiles(folder,"*.ledger").OrderBy(x=>x,StringComparer.Ordinal)){
                if(!StateName.IsMatch(Path.GetFileName(pending)))continue;
                string raw;
                try{raw=ReadTextShared(pending);}
                catch(IOException){continue;}
                catch(UnauthorizedAccessException){continue;}
                if(string.IsNullOrWhiteSpace(raw)){
                    try{File.Delete(pending);}catch(IOException){}catch(UnauthorizedAccessException){}
                    continue;
                }
                UsageHistory.Entry entry=null;
                try{entry=json.Deserialize<UsageHistory.Entry>(raw);}
                catch(ArgumentException){}catch(InvalidOperationException){}
                if(entry==null || string.IsNullOrEmpty(entry.TimestampUtc)){
                    try{File.Delete(pending);}catch(IOException){}catch(UnauthorizedAccessException){}
                    continue;
                }
                if(!UsageHistory.Append(historyPath,entry))return; // History still locked; retry next hook.
                try{File.Delete(pending);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static void PersistLedgerOrQueue(string folder,string historyPath,UsageHistory.Entry entry,DateTime now,JavaScriptSerializer json){
        if(string.IsNullOrEmpty(historyPath) || entry==null)return;
        if(UsageHistory.Append(historyPath,entry))return;
        Thread.Sleep(35);
        if(UsageHistory.Append(historyPath,entry))return;
        // History file remained transiently locked: queue for idempotent flush on the next hook.
        try{
            Write(Path.Combine(folder,now.Ticks.ToString("D19")+"-"+Guid.NewGuid().ToString("N")+".ledger"),json.Serialize(entry));
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal static void HandleHook(string input,bool end){
        ProcessHook(input,end,Folder,Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),Capture,WithMutex,SignalBalanceChanged,CurrentServerPid(false),UsageHistory.DefaultPath,DefaultProbeConversationInfo);
    }
    internal static bool ProcessHook(string input,bool end,string folder,string userProfile,Func<Sample> capture,
        Func<Func<bool>,bool> locked,Action onSettled,int serverPid=0,string historyPath=null,Func<Guid,Quota.ConversationInfo> probeConversationInfo=null){
        if(string.IsNullOrWhiteSpace(input))return false;
        var meta=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(input);
        Guid id;
        if(meta==null || !Guid.TryParse(Quota.Text(meta,"conversationId"),out id))return false;
        if(!IsDesktopConversation(meta,id,userProfile))return false;
        Guid subagentRoot;
        bool isSubagent=IsMetaSubagent(meta,id,out subagentRoot);
        bool confirmedRoot=false;
        if(!isSubagent && probeConversationInfo!=null){
            var selfInfo=probeConversationInfo(id);
            if(selfInfo!=null && selfInfo.IsSubagent){
                isSubagent=true;
                subagentRoot=selfInfo.RootConversationId;
            }else if(selfInfo!=null && selfInfo.RootConversationId!=Guid.Empty && selfInfo.RootConversationId==id){
                confirmedRoot=true;
            }
        }
        if(!isSubagent && !confirmedRoot){
            isSubagent=TryReadTranscriptSubagent(meta,id,userProfile,out subagentRoot);
        }
        if(isSubagent){
            // Child subagents run as part of their parent conversation's single turn:
            // never let them create peer .turn files or mark the root Shared.
            bool hasStray=!string.IsNullOrEmpty(folder) && File.Exists(Path.Combine(folder,id.ToString("N")+".turn"));
            if(subagentRoot!=Guid.Empty || hasStray){
                locked(()=>{
                    if(subagentRoot!=Guid.Empty)TouchOpenRootTurn(folder,subagentRoot);
                    if(hasStray)CloseStraySubagentTurn(folder,id);
                    return false;
                });
            }
            return false;
        }
        int startStep=-1,invocation,step;
        bool firstInvocation=!end && TryIntField(meta,"invocationNum",0,out invocation) && invocation==0;
        Dictionary<Guid,Quota.ConversationInfo> preProbedPeers=null;
        if(firstInvocation && probeConversationInfo!=null && !string.IsNullOrEmpty(folder) && Directory.Exists(folder)){
            var peerIds=new List<Guid>();
            var selfPath=Path.Combine(folder,id.ToString("N")+".turn");
            var nowScan=DateTime.UtcNow;
            var activeScanCutoff=nowScan.Subtract(WaitingActiveWindow);
            locked(()=>{
                var scanJson=new JavaScriptSerializer();
                foreach(var other in Directory.EnumerateFiles(folder,"*.turn")){
                    if(string.Equals(other,selfPath,StringComparison.OrdinalIgnoreCase) || !StateName.IsMatch(Path.GetFileName(other)))continue;
                    DateTime peerMtime;
                    try{peerMtime=File.GetLastWriteTimeUtc(other);}
                    catch(IOException){continue;}
                    catch(UnauthorizedAccessException){continue;}
                    if(peerMtime<activeScanCutoff)continue;
                    var peer=ReadTurn(other,scanJson);
                    Guid peerId;
                    if(peer!=null && IsTurnActive(peer,peerMtime,nowScan,serverPid) && TryParseTurnId(other,out peerId)){
                        peerIds.Add(peerId);
                        if(peerIds.Count>=4)break; // Keep total hook latency safely under 12s budget.
                    }
                }
                return false;
            });
            if(peerIds.Count>0){
                preProbedPeers=new Dictionary<Guid,Quota.ConversationInfo>();
                foreach(var peerId in peerIds)preProbedPeers[peerId]=probeConversationInfo(peerId);
            }
        }
        Func<Guid,Quota.ConversationInfo> lockedProbe=null;
        if(preProbedPeers!=null){
            lockedProbe=peerId=>{Quota.ConversationInfo info;return preProbedPeers.TryGetValue(peerId,out info)?info:null;};
        }
        return locked(()=>{
            if(firstInvocation && TryIntField(meta,"initialNumSteps",0,out step) && step>=0)startStep=step;
            string reason=Quota.Text(meta,"terminationReason");
            bool canceled=end && IsTerminalCancelReason(reason);
            bool idle=!end || canceled || ((meta.ContainsKey("fullyIdle") && meta["fullyIdle"]!=null)
                ?!Equals(meta["fullyIdle"],false)
                :!(meta.ContainsKey("terminationReason") || meta.ContainsKey("executionNum")));
            string modelName=null;
            if(end && idle && !string.IsNullOrEmpty(historyPath)){
                string rawModel=Quota.Text(meta,"model");
                if(string.IsNullOrWhiteSpace(rawModel))rawModel=Quota.Text(meta,"modelName");
                if(string.IsNullOrWhiteSpace(rawModel))rawModel=Quota.Text(meta,"modelId");
                if(!string.IsNullOrWhiteSpace(rawModel)){
                    modelName=UsageHistory.FormatModelName(rawModel);
                }else{
                    string transcript=ExpandHome(Quota.Text(meta,"transcriptPath"),userProfile);
                    string artifacts=ExpandHome(Quota.Text(meta,"artifactDirectoryPath"),userProfile);
                    modelName=UsageHistory.ReadModelFromTranscript(transcript,artifacts);
                }
            }
            if(!RecordCore(folder,id,end,idle,capture,startStep,firstInvocation,serverPid,historyPath,modelName,lockedProbe))return false;
            if(onSettled!=null)onSettled();
            return true;
        });
    }
    static void Write(string path,string contents){
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(tmp,contents);
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        }finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    static bool AlreadyHandled(Turn turn,bool end,bool idle,int startStep,bool firstInvocation){
        if(turn==null)return false;
        if(end)return turn.Closed || (turn.Waiting && !idle);
        if(turn.Closed)return firstInvocation && startStep>=0 && turn.StartStep==startStep;
        return !firstInvocation || startStep<0 || turn.StartStep==startStep;
    }
    static Turn ReadTurn(string path,JavaScriptSerializer json){
        string contents;
        try{contents=ReadTextShared(path);}
        catch(IOException){return null;}
        catch(UnauthorizedAccessException){return null;}
        if(contents==null)return null;
        try{return json.Deserialize<Turn>(contents);}
        catch(ArgumentException){return null;}
        catch(InvalidOperationException){return null;}
        catch(FormatException){return null;}
        catch(OverflowException){return null;}
    }
    // True when this hook commits a new settlement (pending or final).
    internal static bool Record(string folder,Guid id,bool end,bool idle,Func<Sample> capture,int startStep=-1,bool firstInvocation=true,int serverPid=0,string historyPath=null,string modelName=null,Func<Guid,Quota.ConversationInfo> probeConversation=null){
        return RecordCore(folder,id,end,idle,capture,startStep,firstInvocation,serverPid,historyPath,modelName,probeConversation);
    }
    static bool RecordCore(string folder,Guid id,bool end,bool idle,Func<Sample> capture,int startStep,bool firstInvocation,int serverPid,string historyPath,string modelName,Func<Guid,Quota.ConversationInfo> probeConversation){
        var now=DateTime.UtcNow;
        var cutoff=now.AddDays(-1);
        var json=new JavaScriptSerializer();
        if(!string.IsNullOrEmpty(historyPath))FlushPendingLedger(folder,historyPath,json);
        string path=Path.Combine(folder,id.ToString("N")+".turn");
        var current=new FileInfo(path);
        var turn=current.Exists && current.LastWriteTimeUtc>=cutoff?ReadTurn(path,json):null;
        if(turn!=null && !end){
            bool restarted=serverPid>0 && turn.ServerPid>0 && turn.ServerPid!=serverPid;
            // Discard an abandoned unclosed turn only when a fresh invocation begins;
            // a mid-turn continuation after a long (>5m) tool/thinking step must keep its baseline.
            if(restarted || (firstInvocation && !turn.Closed && !IsTurnActive(turn,current.LastWriteTimeUtc,now,serverPid)))turn=null;
        }
        if(AlreadyHandled(turn,end,idle,startStep,firstInvocation)){
            // Heartbeat only genuinely open turns on continuation invocations; never extend a closed turn's mtime.
            if(!end && turn!=null && !turn.Closed){
                try{File.SetLastWriteTimeUtc(path,now);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return false;
        }

        var directory=Directory.CreateDirectory(folder);
        foreach(var file in directory.EnumerateFiles()){
            if(!StateName.IsMatch(file.Name) || file.LastWriteTimeUtc>=cutoff)continue;
            try{file.Delete();}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        if(!end){
            bool resumingWaiting=turn!=null && turn.Waiting && IsTurnActive(turn,current.LastWriteTimeUtc,now,serverPid);
            var fresh=resumingWaiting
                ?new Turn{Before=turn.Before,Shared=turn.Shared,StartStep=startStep,ServerPid=turn.ServerPid!=0?turn.ServerPid:serverPid}
                :new Turn{StartStep=startStep,ServerPid=serverPid};
            bool unknownPeer=false;
            var corruptCutoff=now.Subtract(PeerActiveWindow);
            var activeScanCutoff=now.Subtract(WaitingActiveWindow);
            foreach(var other in Directory.EnumerateFiles(folder,"*.turn")){
                if(string.Equals(other,path,StringComparison.OrdinalIgnoreCase) || !StateName.IsMatch(Path.GetFileName(other)))continue;
                DateTime peerMtime;
                try{peerMtime=File.GetLastWriteTimeUtc(other);}
                catch(IOException){continue;}
                catch(UnauthorizedAccessException){continue;}
                if(peerMtime<activeScanCutoff)continue;
                var peer=ReadTurn(other,json);
                if(peer==null){
                    if(peerMtime>=corruptCutoff)unknownPeer=true;
                    continue;
                }
                if(!IsTurnActive(peer,peerMtime,now,serverPid))continue;
                Guid peerId;
                if(probeConversation!=null && TryParseTurnId(other,out peerId)){
                    var peerInfo=probeConversation(peerId);
                    if(ShouldAutoCloseByServerInfo(peer,peerMtime,now,peerInfo)){
                        TryCloseStaleTurn(other,peerMtime,json,true);
                        continue;
                    }
                }
                fresh.Shared=true;
                if(!peer.Shared){
                    peer.Shared=true;
                    Write(other,json.Serialize(peer));
                    // Marking a peer shared must never refresh its own activity clock.
                    try{File.SetLastWriteTimeUtc(other,peerMtime);}catch(IOException){}catch(UnauthorizedAccessException){}
                }
            }
            // Always capture a starting baseline on fresh invocations even when peers are active,
            // so the user always sees how much quota was spent during this turn (tagged with 含并发 if overlapping).
            if(!resumingWaiting && firstInvocation && !unknownPeer){
                fresh.Before=capture();
                if(fresh.ServerPid==0 && fresh.Before!=null)fresh.ServerPid=fresh.Before.HostPid;
            }
            Write(path,json.Serialize(fresh));return false;
        }
        if(turn==null)turn=new Turn();
        if(!idle){
            // Do not emit an interim notice while background tasks are still running;
            // keep the original baseline and notify once when the turn actually finishes.
            turn.Waiting=true;turn.Closed=false;
            if(turn.ServerPid==0)turn.ServerPid=serverPid!=0?serverPid:(turn.Before!=null?turn.Before.HostPid:0);
            Write(path,json.Serialize(turn));
            return false;
        }
        var after=HasBuckets(turn.Before)?capture():null;
        var prevWatermark=ReadWatermark(folder,json);
        string status;
        List<UsageHistory.BucketDelta> deltas;
        string result=Analyze(turn,after,out status,out deltas);
        var ledgerDeltas=LedgerDeltasWithWatermark(turn,after,prevWatermark,deltas);
        string ledgerStatus=status;
        if(status=="ok" && turn.Shared && ledgerDeltas.Count==0)ledgerStatus="zero";
        string shortId=id.ToString("N").Substring(0,8);
        // Persist (or durably queue) the ledger record before closing the turn and advancing the watermark,
        // so a transient lock on history.jsonl never silently loses a turn's spend.
        if(!string.IsNullOrEmpty(historyPath)){
            PersistLedgerOrQueue(folder,historyPath,new UsageHistory.Entry{
                TimestampUtc=now.ToString("o",CultureInfo.InvariantCulture),
                SessionId=shortId,
                Model=modelName??"",
                Status=ledgerStatus,
                Deltas=ledgerDeltas
            },now,json);
        }
        if(HasBuckets(after))WriteWatermark(folder,after,json);
        turn.Waiting=false;turn.Closed=true;
        if(turn.ServerPid==0)turn.ServerPid=serverPid!=0?serverPid:(after!=null?after.HostPid:0);
        turn.Before=null;
        Write(path,json.Serialize(turn));
        string sessionTag="\n会话 "+shortId;
        foreach(string existing in Directory.EnumerateFiles(folder,"*.notice")){
            if(!StateName.IsMatch(Path.GetFileName(existing)))continue;
            try{
                string existingText=ReadTextShared(existing);
                if(existingText!=null && existingText.EndsWith(sessionTag,StringComparison.Ordinal))File.Delete(existing);
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        Write(Path.Combine(folder,now.Ticks.ToString("D19")+"-"+Guid.NewGuid().ToString("N")+".notice"),
            result+sessionTag);
        return true;
    }
    static DateTime NoticeTime(string name,DateTime mtime){
        long ticks;
        return long.TryParse(name.Substring(0,19),NumberStyles.Integer,CultureInfo.InvariantCulture,out ticks)
            && ticks>0 && ticks<=DateTime.MaxValue.Ticks?new DateTime(ticks,DateTimeKind.Utc):mtime;
    }
    // Background alerts must leave the notices queued for the foreground usage bubble.
    internal static DateTime LatestNoticeUtc(string folder){
        var latest=DateTime.MinValue;
        var cutoff=DateTime.UtcNow.AddHours(-1);
        try{
            if(!Directory.Exists(folder))return latest;
            foreach(var file in new DirectoryInfo(folder).EnumerateFiles("*.notice")){
                if(!StateName.IsMatch(file.Name) || file.LastWriteTimeUtc<cutoff)continue;
                var settled=NoticeTime(file.Name,file.LastWriteTimeUtc);
                if(settled>latest)latest=settled;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return latest;
    }
    internal static string NextNotice(){DateTime ignored;return NextNotice(out ignored);}
    internal static string NextNotice(out DateTime settledUtc){return NextNotice(Folder,out settledUtc);}
    internal static string NextNotice(string folder,out DateTime settledUtc){
        settledUtc=DateTime.MinValue;
        try{
            if(!Directory.Exists(folder))return null;
            foreach(string path in Directory.EnumerateFiles(folder,"*.notice").OrderBy(x=>x,StringComparer.Ordinal)){
                string name=Path.GetFileName(path);
                if(!StateName.IsMatch(name))continue;
                try{
                    var mtime=File.GetLastWriteTimeUtc(path);
                    if(mtime<DateTime.UtcNow.AddHours(-1)){File.Delete(path);continue;}
                    settledUtc=NoticeTime(name,mtime);
                    string text=ReadTextShared(path);File.Delete(path);return text;
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return null;
    }
    internal static bool HasActiveTurn(){return CountActiveTurns()>0;}
    internal static bool HasActiveTurn(string folder,DateTime utcNow,int currentServerPid=0){return CountActiveTurns(folder,utcNow,currentServerPid)>0;}
    internal static int CountActiveTurns(){return CountActiveTurns(Folder,DateTime.UtcNow,-1);}
    internal static int CountActiveTurns(string folder,DateTime utcNow,int currentServerPid=0){
        int count=0;
        try{
            if(!Directory.Exists(folder))return 0;
            var maxCutoff=utcNow.Subtract(WaitingActiveWindow);
            JavaScriptSerializer json=null;
            int resolvedPid=currentServerPid;
            foreach(string path in Directory.EnumerateFiles(folder,"*.turn")){
                if(!StateName.IsMatch(Path.GetFileName(path)))continue;
                var mtime=File.GetLastWriteTimeUtc(path);
                if(mtime<maxCutoff)continue;
                if(json==null)json=new JavaScriptSerializer();
                var turn=ReadTurn(path,json);
                if(turn==null || turn.Closed)continue;
                if(resolvedPid<0)resolvedPid=turn.ServerPid>0?CurrentServerPid(true):0;
                if(IsTurnActive(turn,mtime,utcNow,resolvedPid))count++;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return count;
    }
    internal static void EnqueueSay(SayRequest request){EnqueueSay(Folder,request);}
    internal static void EnqueueSay(string folder,SayRequest request){
        if(request==null || string.IsNullOrWhiteSpace(request.Message))return;
        try{
            Directory.CreateDirectory(folder);
            string file=Path.Combine(folder,DateTime.UtcNow.Ticks.ToString("D19")+"-"+Guid.NewGuid().ToString("N")+".say");
            Write(file,new JavaScriptSerializer().Serialize(request));
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal static SayRequest NextSay(){return NextSay(Folder);}
    internal static SayRequest NextSay(string folder){
        try{
            if(!Directory.Exists(folder))return null;
            JavaScriptSerializer json=null;
            foreach(string path in Directory.EnumerateFiles(folder,"*.say").OrderBy(x=>x,StringComparer.Ordinal)){
                if(!StateName.IsMatch(Path.GetFileName(path)))continue;
                string raw;
                try{
                    if(File.GetLastWriteTimeUtc(path)<DateTime.UtcNow.AddMinutes(-2)){File.Delete(path);continue;}
                    raw=ReadTextShared(path);File.Delete(path);
                }catch(IOException){continue;}catch(UnauthorizedAccessException){continue;}
                if(json==null)json=new JavaScriptSerializer();
                try{
                    var req=json.Deserialize<SayRequest>(raw);
                    if(req!=null && !string.IsNullOrWhiteSpace(req.Message))return req;
                }catch(ArgumentException){}catch(InvalidOperationException){}
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return null;
    }
}
