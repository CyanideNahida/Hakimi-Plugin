using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

internal static class AccountSnapshotAudit {
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    static readonly DateTimeOffset Epoch=new DateTimeOffset(2030,1,2,10,0,0,TimeSpan.Zero);

    static void Check(bool condition,string message){
        if(!condition)throw new Exception(message);
    }

    internal static void Run(){
        TestIdentity();
        TestProjection();
        string dir=Path.Combine(Path.GetTempPath(),"qb-accounts-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try{
            string path=Path.Combine(dir,"account-quotas.json");
            TestStore(path);
            TestWindow(dir,path);
        }finally{Directory.Delete(dir,true);}
    }

    static void TestIdentity(){
        const string status=@"{""userStatus"":{""email"":""cyanna@gmail.com"",""planStatus"":{""planInfo"":{""planName"":""Ultra""}}}}";
        foreach(string json in new[]{status,"{\"response\":"+status+"}"}){
            var info=Quota.ParseAccountInfo(json);
            Check(info!=null && info.Email=="cyanna@gmail.com" && info.PlanName=="Ultra","read both GetUserStatus envelopes");
        }
        foreach(string json in new[]{null,"","{","{}","{\"userStatus\":42}"})
            Check(Quota.ParseAccountInfo(json)==null,"malformed or absent userStatus must not identify an account");
        var withoutPlan=Quota.ParseAccountInfo("{\"userStatus\":{\"email\":\"abc@qq.com\"}}");
        Check(withoutPlan!=null && withoutPlan.Email=="abc@qq.com" && string.IsNullOrEmpty(withoutPlan.PlanName),"plan is optional");

        Check(AccountSnapshotStore.ComputeAccountId(" CYANNA@gmail.com ")=="4c0f60d6f4b1486a","normalize before hashing with the exact v1 prefix");
        foreach(string invalid in new[]{null,"","  ","no-domain"})
            Check(AccountSnapshotStore.ComputeAccountId(invalid)==null && AccountSnapshotStore.MaskEmail(invalid)==null,"reject missing email");
        Check(AccountSnapshotStore.MaskEmail("a@qq.com")=="*@qq.com","one-character local part");
        Check(AccountSnapshotStore.MaskEmail("ab@qq.com")=="a***@qq.com","two-character local part");
        Check(AccountSnapshotStore.MaskEmail("abc@qq.com")=="a***c@qq.com","three-character local part");
        Check(AccountSnapshotStore.MaskEmail("cyanna@gmail.com")=="cy***a@gmail.com","long local part");
        Check(AccountSnapshotStore.MaskEmail("小草莓@qq.com")=="小***莓@qq.com","Unicode local part");
        Check(AccountSnapshotStore.MaskEmail("🌱@gmail.com")=="*@gmail.com","single supplementary character");
        Check(AccountSnapshotStore.MaskEmail("a@bad domain")=="*@***","hide malformed domain");
    }

    static void TestProjection(){
        var reset=Epoch.AddMinutes(134);
        foreach(bool current in new[]{true,false}){
            var before=AccountSnapshotStore.ProjectStatus(.82m,reset,Epoch,current);
            Check(before.Available && before.DisplayFraction==.82m && !before.ProjectedRefilled && before.StatusText=="82% · 2小时14分后",
                "both accounts show remaining quota and a local countdown before reset");
            foreach(var now in new[]{reset,reset.AddMinutes(10)}){
                var due=AccountSnapshotStore.ProjectStatus(.82m,reset,now,current);
                Check(due.Available && due.ProjectedRefilled==!current && due.DisplayFraction==(current?0.82m:1m) &&
                      due.StatusText==(current?"已到点，待同步":"推算已回满 · 待切号同步"),"only background accounts project a refill at or after reset");
            }
        }
        Check(AccountSnapshotStore.ProjectStatus(1m,reset,Epoch,true).StatusText=="100% · 满额","full quota needs no countdown");
        Check(!AccountSnapshotStore.ProjectStatus(null,null,Epoch,false).Available,"missing bucket is unavailable");
    }

    static List<Quota.Group> Groups(DateTimeOffset now,decimal five){
        var third=new Quota.Group{Name="Claude and GPT models"};
        third.Entries.Add(new Quota.Entry{Id="3p-5h",Fraction=.12m});
        third.Entries.Add(new Quota.Entry{Id="3p-weekly",Fraction=.11m});
        var gemini=new Quota.Group{Name="Gemini Models"};
        gemini.Entries.Add(new Quota.Entry{Id="gemini-weekly",Fraction=.35m,RawReset=now.AddDays(4).ToString("o",CultureInfo.InvariantCulture)});
        gemini.Entries.Add(new Quota.Entry{Id="gemini-5h",Fraction=five,RawReset=now.AddHours(2).ToString("o",CultureInfo.InvariantCulture)});
        return new List<Quota.Group>{third,gemini};
    }

    static void TestStore(string path){
        var store=new AccountSnapshotStore(path);
        string[] emails={"cyanna@gmail.com","ab@qq.com","小草莓@qq.com","abc@qq.com","a@qq.com"};
        var groups=Groups(Epoch,.82m);
        foreach(int i in new[]{0,1,4,3,2}){
            Check(store.Record(emails[i],i==2?"Plan "+emails[i]:"Pro",groups,Epoch.AddMinutes(i)),"record snapshot");
            string bytes=Encoding.UTF8.GetString(File.ReadAllBytes(path));
            Check(!emails.Any(email=>bytes.IndexOf(email,StringComparison.OrdinalIgnoreCase)>=0),"UTF-8 bytes never include a raw email, even in planName");
        }
        List<AccountSnapshot> list;
        string active;
        Check(store.TryLoad(out list,out active) && list.Select(s=>s.AccountId).SequenceEqual(emails.Reverse().Take(4).Select(AccountSnapshotStore.ComputeAccountId))
              && active==list[0].AccountId,"retain the four newest timestamps and select the latest account");
        DateTimeOffset five,weekly;
        Check(list[0].FiveHourFraction==.82m && list[0].WeeklyFraction==.35m &&
              Quota.TryReset(list[0].FiveHourResetIso,out five) && five==Epoch.AddHours(2) &&
              Quota.TryReset(list[0].WeeklyResetIso,out weekly) && weekly==Epoch.AddDays(4),"save Gemini percentages and reset times, ignoring 3P");

        string original=File.ReadAllText(path);
        var saved=new JavaScriptSerializer().Deserialize<List<Dictionary<string,object>>>(original);
        string[] fields={"AccountId","MaskedEmail","PlanName","UpdatedUtcIso","FiveHourFraction","FiveHourResetIso","WeeklyFraction","WeeklyResetIso"};
        Check(saved.Count==4 && saved.All(s=>new HashSet<string>(s.Keys).SetEquals(fields)),"persist only the eight snapshot fields");
        using(var reader=new StreamReader(new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))){
            Check(store.Record(" AB@qq.com ","Ultra",Groups(Epoch,.6m),Epoch.AddMinutes(5)),"update normalized account ID");
            Check(reader.ReadToEnd()==original,"existing reader still sees the complete pre-replacement version");
        }
        list=store.Load();
        Check(list.Count==4 && list[0].AccountId==AccountSnapshotStore.ComputeAccountId(emails[1]) && list[0].PlanName=="Ultra" &&
              list[0].FiveHourFraction==.6m && !File.Exists(path+".tmp"),"update in place and promote to current");
        string id=list[0].AccountId;
        Check(store.Forget(id),"forget known account");
        list=store.Load();
        Check(list.Count==3 && !list.Any(s=>s.AccountId==id),"forget removes only the requested account");
        original=File.ReadAllText(path);
        using(new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
            Check(!store.TryLoad(out list,out active) && !store.Record(emails[0],"Pro",groups,Epoch),"refuse to replace a locked snapshot");
        }
        Check(File.ReadAllText(path)==original,"preserve locked file bytes");
        Check(store.ClearAll() && store.Load().Count==0,"clear all accounts");
        foreach(string corrupt in new[]{"{broken","[{}]"}){
            File.WriteAllText(path,corrupt);
            Check(!store.TryLoad(out list,out active) && !store.Record(emails[0],"Pro",groups,Epoch) && File.ReadAllText(path)==corrupt,
                "preserve non-empty corrupt snapshots");
        }
        File.Delete(path);
    }

    static IEnumerable<T> Descendants<T>(DependencyObject parent) where T:DependencyObject{
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
            var child=VisualTreeHelper.GetChild(parent,i);
            if(child is T)yield return (T)child;
            foreach(var nested in Descendants<T>(child))yield return nested;
        }
    }

    static void TestWindow(string dir,string path){
        var store=new AccountSnapshotStore(path);
        using(var widget=new Widget(null,w=>new Quota.Balance{Error="test"},Path.Combine(dir,"appearance.txt"))){
            ((DispatcherTimer)typeof(Widget).GetField("tick",Private).GetValue(widget)).Stop();
            var menu=(ContextMenu)typeof(Widget).GetField("sizeMenu",Private).GetValue(widget);
            var apply=typeof(Widget).GetMethod("ApplyMenuTheme",Private);
            if(!SystemParameters.HighContrast)apply.Invoke(widget,new object[]{false});
            var win=new UsageWindow(Path.Combine(dir,"history.jsonl"),menu.Resources,false);
            var timer=(DispatcherTimer)typeof(UsageWindow).GetField("accountTimer",Private).GetValue(win);
            try{
                win.Show();
                var card=(Border)typeof(UsageWindow).GetField("accountCard",Private).GetValue(win);
                var rows=(StackPanel)typeof(UsageWindow).GetField("accountRows",Private).GetValue(win);
                Check(card.Visibility==Visibility.Collapsed && rows.Children.Count==0,"empty snapshot card collapses");
                var now=DateTimeOffset.UtcNow;
                Check(store.Record("cyanna@gmail.com","Pro",Groups(now,.82m),now.AddMinutes(-1)) &&
                      store.Record("abc@qq.com","Ultra",Groups(now,.12m),now),"seed two accounts");
                win.Reload(false);
                win.UpdateLayout();
                Check(card.IsVisible && rows.Children.Count==2 && timer.IsEnabled && timer.Interval==TimeSpan.FromSeconds(30),
                    "snapshots reload independently of unchanged history and start the 30-second countdown");
                var labels=Descendants<TextBlock>(card).Select(t=>t.Text).ToList();
                Check(labels.Contains("多账号额度快照") && labels.Contains("本地脱敏 · 实时推算") && labels.Contains("cy***a@gmail.com") &&
                      labels.Contains("a***c@qq.com") && labels.Contains("Ultra") && labels.Count(t=>t=="当前")==1 &&
                      Descendants<TextBlock>(rows.Children[0]).Any(t=>t.Text=="当前"),"show masked identities, plan and a single latest-account pill");
                if(!SystemParameters.HighContrast){
                    foreach(bool dark in new[]{true,false}){
                        apply.Invoke(widget,new object[]{dark});
                        win.RefreshTitleBarTheme(dark);
                        win.UpdateLayout();
                        Check(Descendants<TextBlock>(rows).Any(t=>Equals(t.Foreground,menu.Resources["UsageZeroInk"])),"quota ink follows dark/light resources");
                    }
                }
                var forget=Descendants<Button>(rows.Children[0]).Single();
                Check(Equals(forget.Content,"×") && Equals(forget.ToolTip,"遗忘"),"compact forget control");
                forget.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(rows.Children.Count==1 && new AccountSnapshotStore(path).Load().Single().MaskedEmail=="cy***a@gmail.com",
                    "forget immediately removes the chosen row and persists");
                Descendants<Button>(rows).Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(card.Visibility==Visibility.Collapsed && store.Load().Count==0,"forget last account collapses card");
            }finally{win.Close();}
            Check(!timer.IsEnabled,"closing UsageWindow stops snapshot countdown");
        }
    }
}
