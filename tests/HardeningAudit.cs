using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

internal static class HardeningAudit {
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;

    static void Check(bool condition,string message){
        if(!condition)throw new Exception("HardeningAudit: "+message);
    }

    static List<Quota.Group> MakeGroups(decimal fiveHour,string fiveReset,decimal weekly,string weekReset){
        var group=new Quota.Group{Name="Gemini Models"};
        group.Entries.Add(new Quota.Entry{
            Id="gemini-5h",Window="5h",Label="Five Hour Limit Remaining 5h",
            Fraction=fiveHour,Remaining=fiveHour*100m,
            Value=(fiveHour*100m).ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+"%",
            RawReset=fiveReset
        });
        group.Entries.Add(new Quota.Entry{
            Id="gemini-weekly",Window="weekly",Label="Weekly Limit Remaining",
            Fraction=weekly,Remaining=weekly*100m,
            Value=(weekly*100m).ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+"%",
            RawReset=weekReset
        });
        return new List<Quota.Group>{group};
    }

    internal static void Run(){
        TestToastClassificationSuppressionAndErrorLog();
        TestDpiPlacementAndShortWindowZoom();
        TestBadgeMemoizationAndCrawlerVisibility();
        TestRefillAndBalanceClockAndWake();
        TestModelEventsDisposeAndSkinFingerprint();
    }

    static void TestToastClassificationSuppressionAndErrorLog(){
        var blocked=new COMException("disabled",unchecked((int)0x803E0111));
        var unavail=new COMException("platform unavailable",unchecked((int)0x803E0105));
        var other=new COMException("other",unchecked((int)0x80004005));
        Check(DesktopAlert.ClassifyToastError(blocked)==ToastErrorKind.BlockedBySettings,"0x803E0111 classifies as BlockedBySettings");
        Check(DesktopAlert.ClassifyToastError(unavail)==ToastErrorKind.PlatformUnavailable,"0x803E0105 classifies as PlatformUnavailable");
        Check(DesktopAlert.ClassifyToastError(new InvalidOperationException("wrap",blocked))==ToastErrorKind.BlockedBySettings,"InnerException 0x803E0111 classifies as BlockedBySettings");
        Check(DesktopAlert.ClassifyToastError(new AggregateException(other,unavail))==ToastErrorKind.PlatformUnavailable,"AggregateException 0x803E0105 classifies as PlatformUnavailable");
        Check(DesktopAlert.ClassifyToastError(other)==ToastErrorKind.Unexpected,"other HResult classifies as Unexpected");
        Check(DesktopAlert.ClassifyToastError(null)==ToastErrorKind.Unexpected,"null classifies as Unexpected");

        // PlatformUnavailable (0x803E0105) must short-circuit FallbackAppId and fire onFallback once.
        int attempts=0,fallbacks=0;
        bool sent=DesktopAlert.DispatchToastWithFallback(new[]{"primary","secondary"},(id,fail)=>{
            attempts++;throw unavail;
        },()=>fallbacks++,false);
        Check(!sent && attempts==1 && fallbacks==1,"0x803E0105 skips FallbackAppId and fires fallback once");

        attempts=fallbacks=0;
        Action<Exception> asyncFail=null;
        sent=DesktopAlert.DispatchToastWithFallback(new[]{"primary","secondary"},(id,fail)=>{
            attempts++;asyncFail=fail;return true;
        },()=>fallbacks++,false);
        Check(sent && asyncFail!=null && fallbacks==0,"accepted toast awaits async failure");
        asyncFail(unavail);asyncFail(unavail);
        Check(attempts==1 && fallbacks==1,"async 0x803E0105 skips retry and fires fallback once");

        // Single-log suppression per episode, 30m cooldown, recovery on Setting==Enabled / DeliveryHealthy, and ErrorLog backward clock jump.
        string dir=Path.Combine(Path.GetTempPath(),"qb-hardening-log-"+Guid.NewGuid().ToString("N"));
        string logFile=Path.Combine(dir,"error.log");
        string prevLog=ErrorLog.CurrentPath;
        var prevClock=DesktopAlert.UtcNowProvider;
        try{
            ErrorLog.Configure(logFile,"1.3.1");
            DesktopAlert.ResetToastSuppressionForTest();
            var fakeNow=new DateTime(2031,6,1,12,0,0,DateTimeKind.Utc);
            DesktopAlert.UtcNowProvider=()=>fakeNow;

            // Setting disabled episode logs once.
            Check(DesktopAlert.TryLogToastSuppressed("app","setting=DisabledForApplication",true),"first setting-disabled logs once");
            fakeNow=fakeNow.AddMinutes(5);
            Check(!DesktopAlert.TryLogToastSuppressed("app","setting=DisabledForApplication",true),"repeat within episode is suppressed");
            // Setting flips back to Enabled -> resets suppression.
            DesktopAlert.RecordToastSettingEnabled();
            fakeNow=fakeNow.AddSeconds(10);
            Check(DesktopAlert.TryLogToastSuppressed("app","setting=DisabledForUser",true),"re-disabling after setting recovery logs new episode");

            // Runtime 0x803E0105 / 0x803E0111 logs [DesktopAlert.ToastSuppressed], never [DesktopAlert.ToastFailed].
            DesktopAlert.ResetToastSuppressionForTest();
            DesktopAlert.RecordToastFailure("app",unavail);
            // Setting==Enabled must NOT reset a runtime-error suppression episode.
            DesktopAlert.RecordToastSettingEnabled();
            fakeNow=fakeNow.AddMinutes(10);
            DesktopAlert.RecordToastFailure("app",blocked);
            // After 30m cooldown, logs once again.
            fakeNow=fakeNow.AddMinutes(31);
            DesktopAlert.RecordToastFailure("app",unavail);
            // Delivery healthy resets runtime suppression immediately.
            DesktopAlert.RecordToastDeliveryHealthy();
            fakeNow=fakeNow.AddSeconds(5);
            DesktopAlert.RecordToastFailure("app",unavail);
            // Unexpected error logs [DesktopAlert.ToastFailed].
            DesktopAlert.RecordToastFailure("app",other);

            string text=File.ReadAllText(logFile);
            int suppressedCount=text.Split(new[]{"[DesktopAlert.ToastSuppressed]"},StringSplitOptions.None).Length-1;
            int failedCount=text.Split(new[]{"[DesktopAlert.ToastFailed]"},StringSplitOptions.None).Length-1;
            Check(suppressedCount==5,"expected exact 5 ToastSuppressed records across episodes/recovery, got "+suppressedCount);
            Check(failedCount==1,"only Unexpected error logs [DesktopAlert.ToastFailed], got "+failedCount);

            // ErrorLog backward clock jump must NOT suppress subsequent writes.
            var t0=new DateTime(2031,7,1,10,0,0,DateTimeKind.Utc);
            ErrorLog.WriteAt("ClockTest","jump-msg",null,t0,false);
            ErrorLog.WriteAt("ClockTest","jump-msg",null,t0.AddSeconds(15),false); // forward within 60s -> suppressed
            ErrorLog.WriteAt("ClockTest","jump-msg",null,t0.AddSeconds(-30),false); // backward jump -> must NOT suppress
            string clockLog=File.ReadAllText(logFile);
            int jumpCount=clockLog.Split(new[]{"[ClockTest] jump-msg"},StringSplitOptions.None).Length-1;
            Check(jumpCount==2,"backward clock jump must bypass repeat suppression instead of hiding logs, got "+jumpCount);
        }finally{
            DesktopAlert.UtcNowProvider=prevClock;
            DesktopAlert.ResetToastSuppressionForTest();
            ErrorLog.Configure(prevLog,"1.3.1");
            if(Directory.Exists(dir))Directory.Delete(dir,true);
        }
    }

    static void TestDpiPlacementAndShortWindowZoom(){
        // 1. Pure dialog placement on negative-origin secondary monitor and 175% DPI 1080p work area.
        var negWork=new Rect(-1920,-200,1920,1040);
        var negOwner=new Rect(-1800,-150,1200,800);
        var pNeg=EditorWindow.ComputeDialogPlacement(negOwner,negWork,new Size(472,600));
        Check(pNeg.Left>=negWork.Left && pNeg.Left+pNeg.Width<=negWork.Right+0.01 &&
              pNeg.Top>=negWork.Top && pNeg.Top+pNeg.Height<=negWork.Bottom+0.01 &&
              Math.Abs(pNeg.Left-(-1436))<0.5 && Math.Abs(pNeg.Top-(-50))<0.5,
              "ComputeDialogPlacement centers cleanly on negative-origin monitor");

        var offOwner=new Rect(-2200,700,300,500);
        var pClamp=EditorWindow.ComputeDialogPlacement(offOwner,negWork,new Size(600,600));
        Check(pClamp.Left==negWork.Left && Math.Abs(pClamp.Top-(negWork.Bottom-600))<0.01,
              "ComputeDialogPlacement clamps partially off-screen owner inside negative work area");

        // 1080p @ 175% DPI (1920x1032 physical / 1.75 => 1097.14 x 589.71 DIPs)
        var dpi175Work=new Rect(0,0,1920.0/1.75,1032.0/1.75);
        var p175=EditorWindow.ComputeDialogPlacement(new Rect(100,40,900,500),dpi175Work,new Size(472,720));
        Check(Math.Abs(p175.MaxHeight-(dpi175Work.Height-32.0))<0.01 &&
              p175.Height<=p175.MaxHeight+0.01 &&
              p175.Top>=dpi175Work.Top && p175.Top+p175.Height<=dpi175Work.Bottom+0.01,
              "ComputeDialogPlacement clamps tall dialogs to workArea.Height - 32 at 175% DPI");

        Check(EditorWindow.SafeGetDpiForWindow(IntPtr.Zero)==0,"SafeGetDpiForWindow(Zero) returns 0");

        // 2. Pure zoom clamping against usableClient & standalone MiniQuotaPill headroom.
        double narrowZoom=Widget.ComputePlacedZoom(200,new Size(180,600),128,false);
        Check(Math.Abs(narrowZoom-(180.0/130.0))<0.001,"ComputePlacedZoom clamps against usableClient.Width/130");
        double shortZoomWithPill=Widget.ComputePlacedZoom(100,new Size(800,148),128,true);
        Check(shortZoomWithPill*128<=148-34+0.01 && shortZoomWithPill<1.0,
              "ComputePlacedZoom reserves vertical headroom for standalone MiniQuotaPill on short windows");
        double normalZoomWithPill=Widget.ComputePlacedZoom(100,new Size(800,600),128,true);
        Check(Math.Abs(normalZoomWithPill-1.0)<0.001,"ComputePlacedZoom keeps full 100% zoom on normal-height windows");

        // 3. WM_DPICHANGED / WM_DPICHANGED_AFTERPARENT + live Place() short-window MiniQuotaPill non-overlap + EditorWindow dictionary cleanup.
        var hp=new HwndSourceParameters("qb-hardening-dpi"){WindowStyle=unchecked((int)0x90000000)};
        hp.SetPosition(-8000,-8000);hp.SetSize(800,152);
        using(var host=new HwndSource(hp))
        using(var widget=new Widget(null,w=>new Quota.Balance{Error="test"})){
            var type=typeof(Widget);
            ((DispatcherTimer)type.GetField("tick",Private).GetValue(widget)).Stop();
            widget.Attach(host.Handle);
            var surface=(HwndSource)PresentationSource.FromVisual(widget);
            var wndProc=type.GetMethod("WndProcHook",Private);
            object[] args1=new object[]{surface.Handle,0x02E0,IntPtr.Zero,IntPtr.Zero,false};
            wndProc.Invoke(widget,args1);
            Check((bool)type.GetField("reattachNeeded",Private).GetValue(widget) && !(bool)args1[4],
                "WM_DPICHANGED sets reattachNeeded without consuming message");
            type.GetField("reattachNeeded",Private).SetValue(widget,false);
            object[] args2=new object[]{surface.Handle,0x02E3,IntPtr.Zero,IntPtr.Zero,false};
            wndProc.Invoke(widget,args2);
            Check((bool)type.GetField("reattachNeeded",Private).GetValue(widget) && !(bool)args2[4],
                "WM_DPICHANGED_AFTERPARENT sets reattachNeeded without consuming message");

            // Standalone MiniQuotaPill on short window (152 DIP tall) must not overlap portrait.
            var alerts=(AlertSettings)type.GetField("alerts",Private).GetValue(widget);
            alerts.MiniPeek=false;
            alerts.MiniQuotaPill=true;
            widget.HandleQuotaGroups(MakeGroups(0.80m,"",0.90m,""));
            var place=type.GetMethod("Place",Private);
            place.Invoke(widget,new object[]{true});
            var button=(Button)type.GetField("button",Private).GetValue(widget);
            var pill=(Border)type.GetField("miniQuotaPill",Private).GetValue(widget);
            Check(pill.Visibility==Visibility.Visible,"standalone MiniQuotaPill visible on short window");
            var btnRect=new Rect(Canvas.GetLeft(button),Canvas.GetTop(button),button.Width,button.Height);
            var pillRect=new Rect(Canvas.GetLeft(pill),Canvas.GetTop(pill),pill.DesiredSize.Width,pill.DesiredSize.Height);
            var overlap=Rect.Intersect(btnRect,pillRect);
            Check(overlap.IsEmpty || overlap.Height<=0.5,"standalone MiniQuotaPill must not overlap portrait on short window");

            // Live host switch keeps open SettingsWindow alive; CloseForSession closes it and clears MergedDictionaries.
            type.GetMethod("OpenSettingsWindow",Private).Invoke(widget,null);
            var sw=(SettingsWindow)type.GetField("settingsWindow",Private).GetValue(widget);
            Check(sw!=null && sw.IsVisible,"SettingsWindow opened on host 1");
            Check(sw.Resources.MergedDictionaries.Count>0 || SystemParameters.HighContrast,"EditorWindow loads theme dictionary");
            var hp2=new HwndSourceParameters("qb-hardening-host2"){WindowStyle=unchecked((int)0x90000000)};
            hp2.SetPosition(-8000,-7600);hp2.SetSize(800,600);
            using(var host2=new HwndSource(hp2)){
                widget.Attach(host2.Handle);
                Check(type.GetField("settingsWindow",Private).GetValue(widget)==sw && sw.IsVisible,
                    "switching between two live hosts must not force-close open SettingsWindow");
            }
            type.GetMethod("CloseForSession",Private).Invoke(widget,null);
            Check(type.GetField("settingsWindow",Private).GetValue(widget)==null && sw.Resources.MergedDictionaries.Count==0,
                "CloseForSession closes SettingsWindow and Closed clears Resources.MergedDictionaries");
        }
    }

    static void TestBadgeMemoizationAndCrawlerVisibility(){
        using(var widget=new Widget(null,w=>new Quota.Balance{Error="test"})){
            var type=typeof(Widget);
            ((DispatcherTimer)type.GetField("tick",Private).GetValue(widget)).Stop();
            type.GetField("shown",Private).SetValue(widget,true);
            var badge=(Border)type.GetField("workingBadge",Private).GetValue(widget);
            var label=(TextBlock)type.GetField("workingBadgeLabel",Private).GetValue(widget);
            var updateBadge=type.GetMethod("UpdateBadgeContent",Private);

            // Multi-turn mode uses static frozen brushes and keeps identical references across repeated ticks.
            type.GetField("activeTurnCount",Private).SetValue(widget,2);
            updateBadge.Invoke(widget,null);
            var bg1=badge.Background;var border1=badge.BorderBrush;var ink1=label.Foreground;
            Check(bg1.IsFrozen && border1.IsFrozen && ink1.IsFrozen,"badge normal brushes must be frozen");
            updateBadge.Invoke(widget,null);
            Check(ReferenceEquals(badge.Background,bg1) && ReferenceEquals(badge.BorderBrush,border1) && ReferenceEquals(label.Foreground,ink1),
                "repeated unchanged UpdateBadgeContent keeps identical brush references");

            // Background waiting mode uses static frozen warning brushes.
            type.GetField("bgWaitingCount",Private).SetValue(widget,1);
            updateBadge.Invoke(widget,null);
            var wbg1=badge.Background;var wborder1=badge.BorderBrush;var wink1=label.Foreground;
            Check(wbg1.IsFrozen && wborder1.IsFrozen && wink1.IsFrozen && !ReferenceEquals(wbg1,bg1),"badge warn brushes must be frozen and distinct");
            updateBadge.Invoke(widget,null);
            Check(ReferenceEquals(badge.Background,wbg1) && ReferenceEquals(badge.BorderBrush,wborder1) && ReferenceEquals(label.Foreground,wink1),
                "repeated unchanged warn UpdateBadgeContent keeps identical brush references");

            // Reset counts, enter Crawler mode, and verify workingBadge stays visible when agentWorking && HasWorkingSprite.
            type.GetField("bgWaitingCount",Private).SetValue(widget,0);
            type.GetField("activeTurnCount",Private).SetValue(widget,0);
            widget.SwitchForm(true);
            var media=(MascotMedia)type.GetField("media",Private).GetValue(widget);
            Check(media.HasWorkingSprite,"crawler mode has working sprite");
            widget.SetAgentWorking(true);
            Check((int)type.GetField("breathMode",Private).GetValue(widget)==0,"crawler working uses sprite instead of breathMode==2");
            updateBadge.Invoke(widget,null);
            Check(badge.Visibility==Visibility.Visible,"crawler workingBadge must remain visible after UpdateBadgeContent");
            widget.SetAgentWorking(false);
            updateBadge.Invoke(widget,null);
            Check(badge.Visibility==Visibility.Collapsed,"crawler workingBadge hides when idle");
        }
    }

    static void TestRefillAndBalanceClockAndWake(){
        // 1. RefillMonitor.OnSystemResume reschedules overdue exhausted depleted buckets.
        var t0=new DateTimeOffset(2031,3,1,10,0,0,TimeSpan.Zero);
        var reset5h=t0.AddHours(1);
        var resetWk=t0.AddDays(5);
        var mon=new RefillMonitor();
        mon.Observe(MakeGroups(0.50m,reset5h.ToString("o"),0.40m,resetWk.ToString("o")),t0);
        var cursor=reset5h.AddSeconds(10);
        for(int i=0;i<6;i++){
            Check(mon.ShouldProbe(cursor),"probe "+i+" fires");
            mon.MarkProbeStarted(cursor);
            cursor=cursor.AddMinutes(15);
        }
        Check(!mon.ShouldProbe(cursor.AddHours(1)),"exhausted backoff stops probing before sleep");
        var wakeTime=cursor.AddHours(4);
        mon.OnSystemResume(wakeTime);
        Check(!mon.ShouldProbe(wakeTime),"OnSystemResume schedules short post-wake settle delay");
        Check(mon.ShouldProbe(wakeTime.AddSeconds(10)),"OnSystemResume re-arms probe for overdue exhausted bucket");

        // 2. RefillMonitor backward clock jump re-clamps weekly patrol cleanly.
        var jumpMon=new RefillMonitor();
        var jt0=new DateTimeOffset(2031,4,10,12,0,0,TimeSpan.Zero);
        jumpMon.Observe(MakeGroups(1.0m,"",0.50m,jt0.AddDays(4).ToString("o")),jt0);
        Check(!jumpMon.ShouldProbeWeeklyReset(jt0.AddMinutes(5)),"weekly patrol waits 15m normally");
        var jumpedBack=jt0.AddHours(-3);
        Check(!jumpMon.ShouldProbeWeeklyReset(jumpedBack),"backward clock jump re-clamps without immediate spam");
        Check(jumpMon.ShouldProbeWeeklyReset(jumpedBack.AddMinutes(16)),"weekly patrol fires 15m after backward clock jump instead of 3h15m");

        // 3. BalanceCard.UpdateCountdowns refreshes immediately on backward clock jump (>2s).
        var baseNow=new DateTimeOffset(2031,5,1,10,0,0,TimeSpan.Zero);
        var targetReset=baseNow.AddHours(2);
        var card=BalanceCard.Build(MakeGroups(0.60m,targetReset.ToString("o"),0.90m,""));
        var rows=(StackPanel)card.Children[1];
        var countdownBlock=(TextBlock)rows.Children[1];
        card.UpdateCountdowns(baseNow);
        string textAtBase=countdownBlock.Text;
        card.UpdateCountdowns(baseNow.AddMilliseconds(250));
        Check(countdownBlock.Text==textAtBase,"normal 250ms tick stays throttled");
        var backNow=baseNow.AddMinutes(-10);
        card.UpdateCountdowns(backNow);
        Check(countdownBlock.Text==BalanceCard.RemainingWithClock(targetReset,backNow),
            "backward clock jump >2s refreshes countdown immediately");

        // 4. Widget sessionPaused skips work & wakeInvalidationNeeded invalidates caches even with open editor, plus ObserveQuota override check.
        using(var widget=new Widget(null,w=>new Quota.Balance{Error="test"})){
            var type=typeof(Widget);
            ((DispatcherTimer)type.GetField("tick",Private).GetValue(widget)).Stop();
            type.GetField("nextDiscovery",Private).SetValue(widget,TimeSpan.MaxValue);
            var completedNull=Task.FromResult<Quota.Balance>(null);
            type.GetField("inFlight",Private).SetValue(widget,completedNull);
            type.GetField("queryHost",Private).SetValue(widget,IntPtr.Zero);
            var readBalance=type.GetMethod("ReadBalance",Private);
            var nextTask=(Task<Quota.Balance>)readBalance.Invoke(widget,null);
            Check(nextTask!=null && !ReferenceEquals(nextTask,completedNull),"ReadBalance handles null completed Result without NRE");

            int epochBefore=(int)type.GetField("balanceEpoch",Private).GetValue(widget);
            type.GetField("sessionPaused",Private).SetValue(widget,true);
            type.GetField("wakeInvalidationNeeded",Private).SetValue(widget,true);
            widget.FollowWindow(IntPtr.Zero);
            Check((int)type.GetField("balanceEpoch",Private).GetValue(widget)==epochBefore &&
                  (bool)type.GetField("wakeInvalidationNeeded",Private).GetValue(widget),
                  "sessionPaused short-circuits FollowWindow before wake invalidation");
            type.GetField("sessionPaused",Private).SetValue(widget,false);
            widget.FollowWindow(IntPtr.Zero);
            Check((int)type.GetField("balanceEpoch",Private).GetValue(widget)==epochBefore+1 &&
                  !(bool)type.GetField("wakeInvalidationNeeded",Private).GetValue(widget) &&
                  type.GetField("inFlight",Private).GetValue(widget)==null,
                  "resuming runs wakeInvalidationNeeded and increments balanceEpoch");

            // ObserveQuota ignores mismatched includeAllOverride.
            type.GetField("latestQuotaGroups",Private).SetValue(widget,null);
            var alerts=(AlertSettings)type.GetField("alerts",Private).GetValue(widget);
            alerts.ShowAllModels=false;
            widget.ObserveQuota(MakeGroups(0.5m,"",0.5m,""),true);
            Check(type.GetField("latestQuotaGroups",Private).GetValue(widget)==null,
                "ObserveQuota drops snapshot when includeAllOverride disagrees with alerts.ShowAllModels");
            widget.ObserveQuota(MakeGroups(0.5m,"",0.5m,""),false);
            Check(type.GetField("latestQuotaGroups",Private).GetValue(widget)!=null,
                "ObserveQuota accepts snapshot when includeAllOverride matches alerts.ShowAllModels");
        }
    }

    static void TestModelEventsDisposeAndSkinFingerprint(){
        // 1. ModelSelectorEvents recovers cleanly when Remove throws ArgumentException or unexpected Exception.
        string logDir=Path.Combine(Path.GetTempPath(),"qb-hardening-uia-"+Guid.NewGuid().ToString("N"));
        string logFile=Path.Combine(logDir,"error.log");
        string prevLog=ErrorLog.CurrentPath;
        try{
            ErrorLog.Configure(logFile,"1.3.1");
            var events=new ModelSelectorEvents();
            int addCalls=0,removeCalls=0;
            events.TestFromHandle=hwnd=>AutomationElement.RootElement;
            events.TestAddHandler=(el,scope,h,prop)=>addCalls++;
            events.TestRemoveHandler=(el,h)=>{
                removeCalls++;
                if(removeCalls==1)throw new ArgumentException("dead root");
                if(removeCalls==2)throw new NotSupportedException("unexpected uia fault");
            };
            events.Watch(new IntPtr(1),_=>{}).GetAwaiter().GetResult();
            events.Watch(new IntPtr(2),_=>{}).GetAwaiter().GetResult();
            events.Watch(new IntPtr(3),_=>{}).GetAwaiter().GetResult();
            events.Watch(IntPtr.Zero,null).GetAwaiter().GetResult();
            Check(addCalls==3 && removeCalls==3,"ModelSelectorEvents must recover from ArgumentException and unexpected Exception during unwatch");
            Check(File.Exists(logFile) && File.ReadAllText(logFile).Contains("[ModelSelectorEvents.Unwatch]"),
                "unexpected ModelSelectorEvents unwatch exception must be logged via ErrorLog");
        }finally{
            ErrorLog.Configure(prevLog,"1.3.1");
            if(Directory.Exists(logDir))Directory.Delete(logDir,true);
        }

        // 2. Widget.Dispose() idempotency & peekRetractTimer stopped in CloseForSession / surface.Disposed.
        var widget=new Widget(null,w=>new Quota.Balance{Error="test"});
        var type=typeof(Widget);
        ((DispatcherTimer)type.GetField("tick",Private).GetValue(widget)).Stop();
        var peekTimer=(DispatcherTimer)type.GetField("peekRetractTimer",Private).GetValue(widget);
        peekTimer.Start();
        Check(peekTimer.IsEnabled,"peekRetractTimer started");
        widget.Dispose();
        Check(!peekTimer.IsEnabled,"Dispose stops peekRetractTimer");
        widget.Dispose(); // Must be idempotent (no ObjectDisposedException / ApplicationException).

        // 3. CustomSkins fingerprint skips redundant reloads on unchanged skinsDir and reloads on file change.
        string skinsDir=Path.Combine(Path.GetTempPath(),"qb-hardening-skins-"+Guid.NewGuid().ToString("N"));
        string assets=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\assets"));
        try{
            Directory.CreateDirectory(skinsDir);
            string skinFile=Path.Combine(skinsDir,"Alpha.png");
            File.Copy(Path.Combine(assets,"helium.png"),skinFile);
            var media=new MascotMedia(assets,new Image());
            Check(media.ReloadCustomSkins(skinsDir),"first ReloadCustomSkins loads directory");
            var firstAvatar=media.GetCustomSkinAvatar("skin:Alpha");
            Check(firstAvatar!=null && firstAvatar.IsFrozen && firstAvatar.PixelWidth==36 && firstAvatar.PixelHeight==36,
                "BuildMenuAvatar produces frozen 36x36 avatar");
            Check(!media.ReloadCustomSkins(skinsDir),"second ReloadCustomSkins with unchanged directory skips reload");
            Check(ReferenceEquals(media.GetCustomSkinAvatar("skin:Alpha"),firstAvatar),
                "skipped reload preserves cached decoded custom skin avatar");
            File.Copy(Path.Combine(assets,"neon.png"),Path.Combine(skinsDir,"Beta.png"));
            Check(media.ReloadCustomSkins(skinsDir) && media.CustomSkinList.Count==2,
                "adding a skin changes fingerprint and triggers reload");
        }finally{
            if(Directory.Exists(skinsDir))Directory.Delete(skinsDir,true);
        }
    }
}
