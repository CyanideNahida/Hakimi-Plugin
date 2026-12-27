using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Controls;

static class SoulSyncAudit {
    static readonly BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Check(bool cond,string msg){if(!cond)throw new Exception("SoulSyncAudit: "+msg);}

    internal static void Run(){
        TestMapping();
        TestDeduplicationAndToggle();
        TestBindingGuard();
        TestSettling();
        TestAsyncCoalescing();
        TestSettingsAndWidgetIntegration();
        Console.WriteLine("PASS SoulSyncAudit");
    }

    static void TestMapping(){
        Check(SoulSync.MapModelToCharacter("Gemini 4 Hydrogen Medium")==SoulSync.HydrogenCardId,"Hydrogen medium maps to hydrogen-kimi");
        Check(SoulSync.MapModelToCharacter("Gemini 4 Hydrogen High")==SoulSync.HydrogenCardId,"Hydrogen high maps to hydrogen-kimi");
        Check(SoulSync.MapModelToCharacter("Gemini Helium High")==SoulSync.HeliumCardId,"Helium display maps to helium-kimi");
        Check(SoulSync.MapModelToCharacter("Gemini Helium (Extra High)")==SoulSync.HeliumCardId,"Helium extra high maps to helium-kimi");
        Check(SoulSync.MapModelToCharacter("models/gemini-helium-xhigh")==SoulSync.HeliumCardId,"Helium slug maps to helium-kimi");
        Check(SoulSync.MapModelToCharacter("models/gemini-4-neon-xhigh")==SoulSync.NeonCardId,"Neon slug maps to neon-kimi");
        Check(SoulSync.MapModelToCharacter("Gemini 4 Neon High")==SoulSync.NeonCardId,"Neon display maps to neon-kimi");
        Check(SoulSync.MapModelToCharacter("Orchestrator Gemini Neon High")==SoulSync.NeonCardId,"Orchestrator Gemini Neon maps to neon-kimi");
        Check(SoulSync.MapModelToCharacter("Orchestrator (Neon)")==SoulSync.NeonCardId,"Orchestrator (Neon) maps to neon-kimi");
        Check(SoulSync.MapModelToCharacter("Gemini Neon 高")==SoulSync.NeonCardId,"Localized Chinese Gemini Neon maps to neon-kimi");
        Check(SoulSync.MapModelToCharacter("Gemini Helium 超高")==SoulSync.HeliumCardId,"Localized Chinese Gemini Helium maps to helium-kimi");
        Check(SoulSync.MapModelToCharacter("Gemini Carbon High")==SoulSync.CarbonCardId,"Carbon display maps to carbon-kimi");
        Check(SoulSync.MapModelToCharacter("Gemini 4 Carbon Medium")==SoulSync.CarbonCardId,"Gemini 4 Carbon maps to carbon-kimi");
        Check(SoulSync.MapModelToCharacter("models/gemini-carbon-xhigh")==SoulSync.CarbonCardId,"Carbon slug maps to carbon-kimi");
        Check(SoulSync.MapModelToCharacter("Orchestrator Gemini Carbon High")==SoulSync.CarbonCardId,"Orchestrator Gemini Carbon maps to carbon-kimi");
        Check(SoulSync.MapModelToCharacter("Gemini Carbon 超高")==SoulSync.CarbonCardId,"Localized Chinese Gemini Carbon maps to carbon-kimi");
        Check(SoulSync.MapModelToCharacter("Orchestrator Claude Opus 5.5 High")==null,"Orchestrator Claude returns null");
        Check(SoulSync.MapModelToCharacter("Gemini 3 Pro")==null,"Non-Hydrogen/Helium/Neon/Carbon model returns null");
        Check(SoulSync.MapModelToCharacter("Claude Sonnet")==null,"Claude model returns null");
        Check(SoulSync.MapModelToCharacter(null)==null,"null model returns null");
        Check(SoulSync.MapModelToCharacter("   ")==null,"whitespace model returns null");
    }

    static void TestDeduplicationAndToggle(){
        var calls=new List<string>();
        var sync=SoulSync.CreateForTest(delegate(string id){calls.Add(id);return true;},true);
        sync.RequestSync("Gemini 4 Hydrogen High",false);
        Check(calls.Count==0,"disabled toggle must not sync");

        sync.RequestSync("Gemini 4 Hydrogen High",true);
        sync.RequestSync("Gemini 4 Hydrogen Medium",true);
        Check(calls.Count==1 && calls[0]==SoulSync.HydrogenCardId,"same mapped card deduplicates");

        sync.RequestSync("Gemini 3 Pro",true);
        Check(calls.Count==1,"unmapped model leaves binding untouched");

        sync.RequestSync("Gemini 4 Neon High",true);
        Check(calls.Count==2 && calls[1]==SoulSync.NeonCardId,"switching to Neon syncs neon-kimi");

        sync.RequestSync("Gemini Helium High",true);
        Check(calls.Count==3 && calls[2]==SoulSync.HeliumCardId,"switching to Helium syncs helium-kimi");

        sync.RequestSync("Gemini Carbon High",true);
        Check(calls.Count==4 && calls[3]==SoulSync.CarbonCardId,"switching to Carbon syncs carbon-kimi");

        sync.ResetCache();
        sync.RequestSync("Gemini Carbon High",true);
        Check(calls.Count==5 && calls[4]==SoulSync.CarbonCardId,"ResetCache allows re-syncing current model");

        // External drift on bindings.json must bypass in-memory deduplication.
        string diskChar=SoulSync.HydrogenCardId;
        var driftSync=SoulSync.CreateForTest(delegate(string id){
            calls.Add(id);
            diskChar=id;
            return true;
        },true,delegate(){return diskChar;});
        driftSync.RequestSync("Gemini 4 Hydrogen High",true);
        driftSync.RequestSync("Gemini 4 Hydrogen Medium",true);
        Check(calls.Count==5,"matching disk binding still deduplicates");
        diskChar=SoulSync.NeonCardId;
        driftSync.RequestSync("Gemini 4 Hydrogen Medium",true);
        Check(calls.Count==6 && calls[5]==SoulSync.HydrogenCardId,"external drift on bindings.json triggers re-sync");
    }

    static void TestBindingGuard(){
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
        int calls=0;
        var sync=SoulSync.CreateForTest(delegate(string id){calls++;return true;},true,
            delegate{return SoulSync.ReadGlobalCharId(path);});
        try{
            sync.RequestSync("Hydrogen",true);
            foreach(string bad in new[]{"","{","{}",@"{""global"":[]}",@"{""global"":{""characterId"":null}}",
                @"{""global"":{""characterId"":42}}",@"{""global"":{""characterId"":""bad id""}}"}){
                File.WriteAllText(path,bad);
                sync.RequestSync("Hydrogen",true);
            }
            File.WriteAllText(path,@"{""global"":{""characterId"":""neon-kimi""}}");
            using(File.Open(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
                sync.RequestSync("Hydrogen",true);
            }
            Check(calls==0,"missing, malformed or locked bindings must not trigger CLI");
            sync.RequestSync("Neon",true);
            Check(calls==0,"cold cache skips matching global");
            sync.RequestSync("Hydrogen",true);
            Check(calls==1,"retry after lock release");
        }finally{File.Delete(path);}
    }

    static void TestSettling(){
        var done=new ManualResetEventSlim(false);
        var calls=new List<string>();
        var sync=SoulSync.CreateForTest(delegate(string id){
            lock(calls){calls.Add(id);}
            done.Set();
            return true;
        },false);
        sync.RequestSync("Hydrogen",true);
        sync.RequestSync("Neon",true);
        Check(done.Wait(2000),"settled selection runs");
        lock(calls){Check(calls.Count==1 && calls[0]==SoulSync.NeonCardId,"skip transient selection");}
        done.Reset();
        sync.RequestSync("Hydrogen",true);
        sync.RequestSync("Hydrogen",false);
        Check(!done.Wait(400),"disable cancels pending selection");
        sync.RequestSync("Helium",true);
        sync.RequestSync("Claude",true);
        Check(!done.Wait(400),"unmapped model cancels pending selection");
    }

    static void TestAsyncCoalescing(){
        var firstEntered=new ManualResetEventSlim(false);
        var releaseFirst=new ManualResetEventSlim(false);
        var done=new ManualResetEventSlim(false);
        var calls=new List<string>();
        var sync=SoulSync.CreateForTest(delegate(string id){
            lock(calls){calls.Add(id);}
            if(calls.Count==1){
                firstEntered.Set();
                releaseFirst.Wait(3000);
            }else if(id==SoulSync.HydrogenCardId){
                done.Set();
            }
            return true;
        },false);

        sync.RequestSync("Gemini 4 Hydrogen High",true);
        Check(firstEntered.Wait(2000),"first async sync starts");
        // Rapidly switch Neon -> Hydrogen while first is still running; coalesces to latest pending.
        sync.RequestSync("Gemini 4 Neon High",true);
        sync.RequestSync("Gemini 4 Hydrogen Medium",true);
        releaseFirst.Set();
        Check(done.Wait(2000),"coalesced final sync completes");
        lock(calls){
            Check(calls.Count==2 && calls[0]==SoulSync.HydrogenCardId && calls[1]==SoulSync.HydrogenCardId,
                "rapid switching coalesces intermediate updates");
        }
    }

    static void TestSettingsAndWidgetIntegration(){
        string dir=Path.Combine(Path.GetTempPath(),"hakimi-soul-audit-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try{
            string alertsFile=Path.Combine(dir,"alerts.txt");
            var def=AlertSettings.Load(alertsFile);
            Check(def.SyncSoulPersona,"SyncSoulPersona defaults to true");

            def.SyncSoulPersona=false;
            def.Save(alertsFile);
            Check(!AlertSettings.Load(alertsFile).SyncSoulPersona,"SyncSoulPersona=false persists");

            def.SyncSoulPersona=true;
            def.Save(alertsFile);
            Check(AlertSettings.Load(alertsFile).SyncSoulPersona,"SyncSoulPersona=true persists");

            var calls=new List<string>();
            var testSync=SoulSync.CreateForTest(delegate(string id){calls.Add(id);return true;},true);
            var widget=new Widget(null,
                delegate(IntPtr _){return new Quota.Balance{Error="test"};},
                Path.Combine(dir,"appearance.txt"),testSync);
            try{
                widget.SetSelectedModel("Gemini 4 Hydrogen High");
                Check(calls.Count==1 && calls[0]==SoulSync.HydrogenCardId,"Widget SetSelectedModel syncs Hydrogen");

                var alerts=(AlertSettings)typeof(Widget).GetField("alerts",Private).GetValue(widget);
                alerts.SyncSoulPersona=false;
                widget.SetSelectedModel("Gemini 4 Neon High");
                Check(calls.Count==1,"Widget skips SoulSync when toggle is disabled");

                // Open SettingsWindow, toggle chkSoulSync on, and confirm it persists & re-syncs current Neon model.
                typeof(Widget).GetMethod("OpenSettingsWindow",Private).Invoke(widget,null);
                var swin=(SettingsWindow)typeof(Widget).GetField("settingsWindow",Private).GetValue(widget);
                Check(swin!=null && swin.IsVisible,"SettingsWindow opens");
                var chk=(CheckBox)typeof(SettingsWindow).GetField("chkSoulSync",Private).GetValue(swin);
                Check(chk!=null && chk.IsChecked==false,"chkSoulSync reflects disabled state");
                chk.IsChecked=true;
                swin.Close();
                Check(AlertSettings.Load(alertsFile).SyncSoulPersona,"chkSoulSync persists enabled state to alerts.txt");
                Check(calls.Count==2 && calls[1]==SoulSync.NeonCardId,"re-enabling chkSoulSync immediately syncs current model");
            }finally{
                widget.Dispose();
            }
        }finally{
            try{Directory.Delete(dir,true);}catch(Exception){}
        }
    }
}
