using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static class CompanionAudit {
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;

    static void Check(bool condition,string label){
        if(!condition)throw new Exception(label);
    }

    static List<Quota.Group> MakeGroups(decimal fiveHour,string fiveReset,decimal weekly,string weekReset){
        var group=new Quota.Group{Name="Gemini Models"};
        group.Entries.Add(new Quota.Entry{
            Id="gemini-5h",Window="5h",Label="Five Hour Limit Remaining 5h",
            Fraction=fiveHour,Remaining=fiveHour*100m,Value=(fiveHour*100m).ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+"%",
            RawReset=fiveReset
        });
        group.Entries.Add(new Quota.Entry{
            Id="gemini-weekly",Window="weekly",Label="Weekly Limit Remaining",
            Fraction=weekly,Remaining=weekly*100m,Value=(weekly*100m).ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+"%",
            RawReset=weekReset
        });
        return new List<Quota.Group>{group};
    }

    internal static void Run(){
        TestToastXmlAndChime();
        TestAlertSettings();
        TestRefillMonitor();
        TestMcpTools();
        TestTurnActiveAndSayRelay();
        TestUsageCardVisualLayout();
        TestSettlementAlerts();
        TestWidgetIntegration();
        TestV130Integration();
    }

    static void TestV130Settings(Widget widget,string path){
        var defaults=AlertSettings.Load(path);
        Check(defaults.AvoidSidePane && !defaults.MiniPeek && !defaults.MiniQuotaPill && defaults.RecordAccountSnapshots,"v1.3 display and snapshot defaults");
        typeof(Widget).GetMethod("OpenSettingsWindow",Private).Invoke(widget,null);
        var window=(SettingsWindow)typeof(Widget).GetField("settingsWindow",Private).GetValue(widget);
        try{
            var scroll=((DockPanel)window.Content).Children.OfType<ScrollViewer>().Single();
            Check(Math.Abs(window.MaxHeight-EditorWindow.ComputeMaxDialogHeight(SystemParameters.WorkArea.Height))<0.01 &&
                  scroll.VerticalScrollBarVisibility==ScrollBarVisibility.Auto && scroll.HorizontalScrollBarVisibility==ScrollBarVisibility.Disabled,
                  "Settings scroll inside the available workspace");
            Func<string,CheckBox> toggle=name=>(CheckBox)typeof(SettingsWindow).GetField(name,Private).GetValue(window);
            var avoid=toggle("chkAvoidSidePane");
            var peek=toggle("chkMiniPeek");
            var miniQuota=toggle("chkMiniQuotaPill");
            var record=toggle("chkRecordSnapshots");
            Check(avoid.IsChecked==true && peek.IsChecked==false && miniQuota.IsChecked==false && record.IsChecked==true,"SettingsWindow shows v1.3 defaults");
            avoid.IsChecked=false;peek.IsChecked=true;miniQuota.IsChecked=true;record.IsChecked=false;
            var saved=AlertSettings.Load(path);
            Check(!saved.AvoidSidePane && saved.MiniPeek && saved.MiniQuotaPill && !saved.RecordAccountSnapshots,"SettingsWindow saves all four toggles immediately");
            typeof(SettingsWindow).GetMethod("ResetDefaults",Private).Invoke(window,null);
            saved=AlertSettings.Load(path);
            Check(avoid.IsChecked==true && peek.IsChecked==false && miniQuota.IsChecked==false && record.IsChecked==true &&
                  saved.AvoidSidePane && !saved.MiniPeek && !saved.MiniQuotaPill && saved.RecordAccountSnapshots,"ResetDefaults restores controls and persisted settings");
        }finally{window.Close();}
    }

    static void TestV130Skins(Widget widget,string dir,Image portrait){
        var neon=portrait.Source;
        var skins=Directory.CreateDirectory(Path.Combine(dir,"skins")).FullName;
        foreach(var suffix in new[]{".png",".pressed.png"})
            File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\assets","helium"+suffix),Path.Combine(skins,"TestCat"+suffix));
        widget.RebuildCustomSkinMenuItems();
        var menu=(MenuItem)typeof(Widget).GetField("appearanceMenu",Private).GetValue(widget);
        var folder=menu.Items.Cast<MenuItem>().Single(m=>Equals(m.Tag,"__open_skins__"));
        var folderIcon=((Image)folder.Icon).Source as BitmapSource;
        Check(!folder.IsCheckable && folderIcon!=null && folderIcon.IsFrozen && folderIcon.PixelWidth==36 && folderIcon.PixelHeight==36 &&
              folderIcon.DpiX==192 && folderIcon.DpiY==192,"The folder action has a frozen, high-DPI menu icon");
        Func<MenuItem> findSkin=()=>menu.Items.Cast<MenuItem>().Single(m=>Equals(m.Tag,"skin:TestCat"));
        var skin=findSkin();
        var icon=((Image)skin.Icon).Source as BitmapSource;
        Check(icon!=null && icon.PixelWidth==36 && icon.PixelHeight==36,"Custom skin menu has a 36px preview");
        skin.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        string path=Path.Combine(dir,"appearance.txt");
        var idle=portrait.Source;
        Check(skin.IsChecked && idle!=null && idle!=neon && File.ReadAllText(path).Trim()=="skin:TestCat",
            "Selecting the custom menu item switches and persists its portrait");
        var media=(MascotMedia)typeof(Widget).GetField("media",Private).GetValue(widget);
        media.SetPressed(true);
        Check(portrait.Source!=idle,"Custom pressed frame replaces idle portrait");
        media.SetPressed(false);
        typeof(Widget).GetMethod("ApplyAppearance",Private).Invoke(widget,new object[]{null});
        Check(portrait.Source==neon,"Automatic appearance restores Neon before reload");
        File.WriteAllText(path,"SKIN:testcat");
        typeof(Widget).GetMethod("LoadAppearance",Private).Invoke(widget,null);
        Check(findSkin().IsChecked && portrait.Source!=null && portrait.Source!=neon,
            "Reload resolves a case-insensitive skin key and restores the portrait and checkmark");
        File.Delete(Path.Combine(skins,"TestCat.png"));
        widget.RebuildCustomSkinMenuItems();
        Check(portrait.Source==neon && !menu.Items.Cast<MenuItem>().Any(m=>Equals(m.Tag,"skin:TestCat")),
            "Removing the idle PNG drops the menu entry and restores the model portrait");
    }

    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam);

    static bool NativeClickThrough(Widget widget,Point point){
        var surface=(HwndSource)PresentationSource.FromVisual(widget);
        var screen=widget.PointToScreen(point);
        int xy=(((int)Math.Round(screen.Y))<<16) | ((int)Math.Round(screen.X)&0xffff);
        return SendMessage(surface.Handle,0x0084,IntPtr.Zero,new IntPtr(xy))==new IntPtr(-1);
    }

    static void TestV130Integration(){
        string dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"qb-v130-"+Guid.NewGuid().ToString("N"))).FullName;
        try{
            var now=DateTimeOffset.UtcNow;
            var groups=MakeGroups(.72m,now.AddHours(3).ToString("o"),.81m,now.AddDays(3).ToString("o"));
            groups.Add(new Quota.Group{Name="Claude and GPT models",Entries={
                new Quota.Entry{Id="claude-weekly",Window="weekly",Fraction=.32m,Value="32%",GroupName="Claude and GPT models"}
            }});
            var p=new HwndSourceParameters("qb-v130-offscreen"){WindowStyle=unchecked((int)0x90000000)};
            p.SetPosition(-8000,-8000);p.SetSize(1280,720);
            using(var host=new HwndSource(p))
            using(var widget=new Widget(null,w=>new Quota.Balance{Groups=groups},Path.Combine(dir,"appearance.txt"))){
                var type=typeof(Widget);
                Func<string,object> field=name=>type.GetField(name,Private).GetValue(widget);
                ((DispatcherTimer)field("tick")).Stop();
                TestV130Settings(widget,Path.Combine(dir,"alerts.txt"));
                var alerts=(AlertSettings)field("alerts");
                // SetWindowPos takes physical pixels. Keep the fixture at 1280 x 720 DIPs at non-100% DPI.
                var scale=host.CompositionTarget.TransformToDevice;
                Check(SetWindowPos(host.Handle,IntPtr.Zero,0,0,(int)Math.Round(1280*scale.M11),(int)Math.Round(720*scale.M22),0x16),
                    "Resize off-screen fixture for display scale");
                string layoutPath=Path.Combine(dir,"layout.txt");
                const string original="zoom=100\nedge=Right\nfraction=0.625\n";
                File.WriteAllText(layoutPath,original);
                type.GetMethod("LoadLayout",Private).Invoke(widget,null);
                widget.TestRightInsetOverride=0;
                widget.Attach(host.Handle);
                widget.SetSelectedModel("Gemini 4 Neon High");
                var dock=(EdgeDock)field("dock");
                var button=(Button)field("button");
                Action<bool> place=force=>type.GetMethod("Place",Private).Invoke(widget,new object[]{force});
                place(true);
                var before=(Point)field("mascotAt");
                widget.TestRightInsetOverride=460;
                place(true);
                var shifted=(Point)field("mascotAt");
                Check(shifted.X+button.Width<=1280-460-7 && Math.Abs(before.X-shifted.X-460)<.01 && shifted.Y==before.Y,
                    "Right dock moves left by exactly the pane width");
                Check(dock.EdgeName=="Right" && dock.Fraction==.625 && (string)field("goodGirlEdge")=="Right" &&
                      (double)field("goodGirlFraction")==.625 && File.ReadAllText(layoutPath)==original,"Pane leaves saved dock and layout untouched");
                widget.TestRightInsetOverride=0;
                place(false);
                Check((Point)field("mascotAt")==before && File.ReadAllText(layoutPath)==original,"Closing the pane restores the exact original position");
                // Live probe against host must never mistake the widget's own WS_CHILD surface for a right side pane.
                var selfSurface=(HwndSource)PresentationSource.FromVisual(widget);
                var selfProbe=HostSidePaneTracker.Probe(host.Handle,new Size(1280,720),selfSurface.Handle);
                Check(SidePaneDetector.ComputeRightInset(new Size(1280,720),selfProbe,null)==0,"Live side-pane probe ignores widget's own child HWND");

                alerts.MiniPeek=true;
                alerts.MiniQuotaPill=false;
                dock.Restore("Bottom",.625);
                place(true);
                widget.RefreshMiniPeek(false);
                var offset=(TranslateTransform)field("portraitPeek");
                var pill=(Border)field("miniQuotaPill");
                Check(offset.Y>0 && button.ClipToBounds && pill.Visibility==Visibility.Collapsed,"Mini Peek retracts without showing the pill when MiniQuotaPill is off");
                Check(field("readAccountInfo")==null,"An injected quota reader disables live account lookups");
                widget.HandleQuotaGroups(groups);
                Check(pill.Visibility==Visibility.Collapsed,"MiniQuotaPill=false keeps the pill hidden even after quota arrives");
                alerts.MiniQuotaPill=true;
                widget.RefreshMiniPeek(false);
                Check(pill.Visibility==Visibility.Visible,"Enabling MiniQuotaPill reveals the pill above the peeking ears");
                var workingBadge=(Border)field("workingBadge");
                type.GetField("activeTurnCount",Private).SetValue(widget,2);
                type.GetMethod("UpdateBadgeContent",Private).Invoke(widget,null);
                double badgeBottom=Canvas.GetTop(workingBadge)+workingBadge.DesiredSize.Height*((ScaleTransform)field("workingBadgeScale")).ScaleY;
                Check(workingBadge.Visibility==Visibility.Visible && Math.Abs(Canvas.GetTop(pill)-badgeBottom-4)<=1.5,
                    "Mini Peek stacks workingBadge cleanly 4 DIPs above miniQuotaPill instead of floating in mid-air");
                type.GetField("activeTurnCount",Private).SetValue(widget,0);
                type.GetMethod("UpdateBadgeContent",Private).Invoke(widget,null);
                var pillCenter=new Point(Canvas.GetLeft(pill)+pill.DesiredSize.Width/2,Canvas.GetTop(pill)+pill.DesiredSize.Height/2);
                Check(!widget.ShouldHitTestTransparent(pillCenter) && widget.ShouldHitTestTransparent(new Point(Canvas.GetLeft(button)+65,Canvas.GetTop(button)+25)),
                    "The quota pill captures clicks while the empty space above the ears passes through");
                pill.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent});
                widget.RefreshMiniPeek(false);
                Check(offset.Y==0 && !button.ClipToBounds && pill.Visibility==Visibility.Visible,
                    "Hover reveals the full unclipped portrait while independent MiniQuotaPill stays visible above the head");
                type.GetField("peekHovered",Private).SetValue(widget,false);
                widget.RefreshMiniPeek(false);
                Check(offset.Y>0 && button.ClipToBounds && pill.Visibility==Visibility.Visible,"Leaving restores Mini Peek");
                alerts.MiniPeek=false;
                widget.RefreshMiniPeek(false);
                Check(offset.Y==0 && !button.ClipToBounds && pill.Visibility==Visibility.Visible,
                    "Disabling Mini Peek keeps standalone MiniQuotaPill visible on the full-body portrait");
                alerts.MiniQuotaPill=false;
                widget.RefreshMiniPeek(false);
                Check(offset.Y==0 && !button.ClipToBounds && pill.Visibility==Visibility.Collapsed,"Disabling MiniQuotaPill hides the pill");

                double bx=Canvas.GetLeft(button),by=Canvas.GetTop(button);
                var corner=new Point(bx+2,by+2);
                var chest=new Point(bx+65,by+95);
                Check(widget.ShouldHitTestTransparent(corner) && !widget.ShouldHitTestTransparent(chest),
                      "Neon transparent corner passes through while opaque chest stays clickable");
                widget.UpdateLayout();
                Check(NativeClickThrough(widget,corner) && !NativeClickThrough(widget,chest),
                      "WM_NCHITTEST maps negative screen coordinates to the correct portrait pixels");
                TestV130Skins(widget,dir,(Image)button.Content);

                string snapshot=Path.Combine(dir,AccountSnapshotStore.FileName);
                Func<IntPtr,Quota.AccountInfo> reader=w=>new Quota.AccountInfo{Email="cyanna@gmail.com",PlanName="Ultra"};
                type.GetField("readAccountInfo",Private).SetValue(widget,reader);
                alerts.RecordAccountSnapshots=false;
                widget.HandleQuotaGroups(groups);
                Check(!(bool)field("recordingAccountSnapshot") && !File.Exists(snapshot),"Disabled recording skips the account lookup");
                alerts.RecordAccountSnapshots=true;
                widget.HandleQuotaGroups(groups);
                WaitUntil(()=>File.Exists(snapshot),3000);
                Check(File.Exists(snapshot),"Quota observation records account-quotas.json");
                var json=File.ReadAllText(snapshot);
                Check(json.Contains("cy***a@gmail.com") && json.Contains("Ultra") && !json.Contains("cyanna@gmail.com"),
                    "Account snapshot includes only the masked email and plan");
                widget.HandleQuotaGroups(groups);
                Check(!(bool)field("recordingAccountSnapshot") && ((AccountSnapshotStore)field("accountSnapshots")).ActiveAccountId==
                      AccountSnapshotStore.ComputeAccountId("cyanna@gmail.com"),"Identical quota skips a second lookup and keeps the active account");

                widget.SetSelectedModel("Claude Sonnet");
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var content=(Viewbox)field("bubbleContent");
                WaitUntil(()=>content.Child is BalanceCard,3000);
                var card=content.Child as BalanceCard;
                Check(card!=null && card.SelectedGroupIndex==1,"Active Claude model opens the second balance tab");
                var bubble=(Grid)field("bubble");
                var center=new Point(Canvas.GetLeft(bubble)+bubble.Width/2,Canvas.GetTop(bubble)+bubble.Height/2);
                Check(bubble.Visibility==Visibility.Visible && !widget.ShouldHitTestTransparent(center),"Visible balance bubble captures clicks");
                var tabs=((StackPanel)card.Children[3]).Children.OfType<StackPanel>().Single();
                var click=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=UIElement.MouseLeftButtonUpEvent};
                tabs.Children[0].RaiseEvent(click);
                Check(click.Handled && card.SelectedGroupIndex==0 && Equals(field("preferredQuotaGroup"),"Gemini Models") &&
                      content.Child==card && (bool)field("balanceBubble") && !(bool)field("quoteBubble"),"Tab click saves preference without switching to a quote");
                var message=(TextBlock)field("message");
                var showQuote=type.GetMethod("ShowQuote",Private,null,new[]{typeof(QuoteItem)},null);
                foreach(var sample in new[]{Tuple.Create("新的一句！",QuoteSize.Large,23.0),Tuple.Create("降级文字",QuoteSize.Medium,16.5)}){
                    showQuote.Invoke(widget,new object[]{new QuoteItem{Text=sample.Item1,Size=sample.Item2}});
                    Check(content.Child==message && message.Text==sample.Item1 && message.FontSize==sample.Item3,
                        "Fitting short quote keeps exact text and display size: "+sample.Item1);
                }
                const string quote="「先别着急，」小猫咪抬起头说，「窗外还有好多星星在等你，等你准备好了，我们就一起出发去看星星吧……」";
                showQuote.Invoke(widget,new object[]{new QuoteItem{Text=quote,Size=QuoteSize.Large}});
                var lines=message.Text.Split('\n');
                Check(content.Child==message && message.FontSize<23.0 && lines.Length>1 && string.Concat(lines)==quote &&
                      lines.All(line=>line.Length>0 && "，。！？…」".IndexOf(line[0])<0),"Kinsoku wraps and shrinks a 50-character quote without losing punctuation");
            }
        }finally{Directory.Delete(dir,true);}
    }

    static void TestUsageCardVisualLayout(){
        var now=DateTimeOffset.UtcNow;
        string r5h=now.AddHours(3).AddMinutes(14).ToString("o");
        string rWk=now.AddDays(6).AddHours(3).ToString("o");
        string twoBuckets="本轮消耗\n五小时额度 · 3.12%\n剩余 72.19%\n重置时间 "+r5h+"\n每周额度 · 0.84%\n剩余 91.21%\n重置时间 "+rWk+"\n会话 800cf4a9";
        var card=BalanceCard.ForNotice(twoBuckets);
        Check(card!=null && card.Children.Count==6 && Equals(card.ToolTip,"会话 800cf4a9"),
            "option A2 2-bucket card renders header, 2 rows + meta, hairline divider, and session tooltip");
        card.Measure(new Size(BalanceCard.ContentWidth,double.PositiveInfinity));
        Check(card.DesiredSize.Height<=83.01,"2-bucket option A2 card fits at 1:1 height without Viewbox shrinking");
        var firstRow=(DockPanel)((Border)card.Children[1]).Child;
        var dualRing=(Grid)firstRow.Children[0];
        var deltaText=(TextBlock)firstRow.Children[1];
        Check(dualRing.Children.Count==3 && ((System.Windows.Shapes.Path)dualRing.Children[1]).Stroke.ToString()=="#FF22A06B" &&
              ((System.Windows.Shapes.Path)dualRing.Children[2]).Stroke.ToString()=="#FFF05A66",
            "dual-color ring draws green remaining arc plus warm coral spend arc");
        Check(deltaText.Text=="-3.12%" && deltaText.Foreground.ToString()=="#FFD94150",
            "option A2 renders warm coral spend delta");

        string lowSpend="本轮消耗\n五小时额度 · 12.4%\n剩余 11.2%\n重置时间 "+r5h+"\n会话 800cf4a9";
        var lowCard=BalanceCard.ForNotice(lowSpend);
        var lowRing=(Grid)((DockPanel)((Border)lowCard.Children[1]).Child).Children[0];
        Check(lowRing.Children.Count==3 && ((System.Windows.Shapes.Path)lowRing.Children[1]).Stroke.ToString()=="#FFE5484D" &&
              ((System.Windows.Shapes.Path)lowRing.Children[2]).Stroke.ToString()=="#FFFF8A93",
            "low (<15%) remaining arc uses distinct lighter coral for spend segment");

        foreach(string status in new[]{
            "本轮额度暂未观察到扣减。\n会话 800cf4a9",
            "有对话并行，无法单独计算本轮消耗。\n会话 800cf4a9",
            "缺少可比较的余额，无法计算本轮消耗。\n后台仍在运行，最终额度待结算。\n会话 800cf4a9"
        }){
            var sc=BalanceCard.ForNotice(status);
            Check(sc!=null && Equals(sc.ToolTip,"会话 800cf4a9"),"turn status notice renders styled Option A2 BalanceCard");
            sc.Measure(new Size(BalanceCard.ContentWidth,double.PositiveInfinity));
            Check(sc.DesiredSize.Height<=83.01,"status notice card fits at 1:1 inside bubble");
        }
        Check(BalanceCard.ForNotice("通知")==null && BalanceCard.ForNotice("请求老大批准中...")==null,
            "non-turn plain notices continue returning null");
    }

    static void TestToastXmlAndChime(){
        string xml=DesktopAlert.BuildToastXml("标题 <A&B>","正文 \"测试\" & 100%",null,true);
        Check(xml.Contains("标题 &lt;A&amp;B&gt;") && xml.Contains("&quot;测试&quot; &amp; 100%") && xml.Contains("<audio silent=\"true\"/>"),
            "toast XML escapes special characters and honors silent flag");
        string ctrlXml=DesktopAlert.BuildToastXml("A\0B\u0007C","D\u001FE",null,true);
        Check(ctrlXml.Contains("<text>ABC</text>") && ctrlXml.Contains("<text>DE</text>"),
            "toast XML strips illegal XML control characters");
        string surrogateXml=DesktopAlert.BuildToastXml("Hi\uD83D!\uFFFE","🎉\uDC00ok\uFFFF",null,true);
        Check(surrogateXml.Contains("<text>Hi!</text>") && surrogateXml.Contains("<text>🎉ok</text>"),
            "toast XML strips unpaired surrogates and non-characters while keeping valid emoji pairs");
        var nearFull=BalanceCard.Build(MakeGroups(0.99999m,"",0.50m,""));
        var nearFullRing=(Grid)((DockPanel)((StackPanel)nearFull.Children[1]).Children[0]).Children[0];
        Check(nearFullRing.Children.Count==2 && nearFullRing.Children[1] is System.Windows.Shapes.Ellipse,
            "near-100% quota ring renders crisp full Ellipse instead of degenerate ArcTo");
        string loudXml=DesktopAlert.BuildToastXml("标题","正文",null,false);
        Check(!loudXml.Contains("silent=\"true\""),"non-silent toast omits silent audio override");
        foreach(ChimeKind kind in new[]{ChimeKind.Approval,ChimeKind.Refill,ChimeKind.Mascot,ChimeKind.TurnComplete,ChimeKind.Question}){
            byte[] wav=DesktopAlert.BuildChimeWav(kind);
            Check(wav.Length>44 && wav[0]=='R' && wav[1]=='I' && wav[8]=='W' && wav[9]=='A' &&
                  BitConverter.ToInt32(wav,24)==48000 && BitConverter.ToInt16(wav,22)==2 &&
                  BitConverter.ToInt16(wav,34)==16,"valid 48kHz stereo 16-bit WAV header for "+kind);
            bool nonZero=false;
            for(int i=44;i<wav.Length;i+=2){
                if(BitConverter.ToInt16(wav,i)!=0){nonZero=true;break;}
            }
            Check(nonZero,"chime audio must contain non-zero samples for "+kind);
        }
    }

    static void TestAlertSettings(){
        string dir=Path.Combine(Path.GetTempPath(),"qb-alerts-"+Guid.NewGuid().ToString("N"));
        string file=Path.Combine(dir,"alerts.txt");
        try{
            var defaults=AlertSettings.Load(file);
            Check(defaults.RefillToast && defaults.ApprovalAlert && defaults.WorkingPulse,"alert settings default to enabled");
            defaults.RefillToast=false;defaults.WorkingPulse=false;
            defaults.Save(file);
            var loaded=AlertSettings.Load(file);
            Check(!loaded.RefillToast && loaded.ApprovalAlert && !loaded.WorkingPulse,"alert settings persist cleanly");
            File.WriteAllText(file,"refillToast=false\r\napprovalAlert=0\r\nworkingPulse=true\r\n");
            var parsed=AlertSettings.Load(file);
            Check(!parsed.RefillToast && !parsed.ApprovalAlert && parsed.WorkingPulse,"alert settings accept bool and numeric flags");
        }finally{if(Directory.Exists(dir))Directory.Delete(dir,true);}
    }

    static void TestRefillMonitor(){
        string dir=Path.Combine(Path.GetTempPath(),"qb-refill-"+Guid.NewGuid().ToString("N"));
        string file=Path.Combine(dir,"refill-watch.txt");
        try{
            var t0=new DateTimeOffset(2030,1,2,10,0,0,TimeSpan.Zero);
            string reset5h=t0.AddHours(2).ToString("o");
            string resetWeek=t0.AddDays(5).ToString("o");
            var mon=new RefillMonitor(file);
            // Initial full balance must never false-alarm.
            Check(mon.Observe(MakeGroups(1.0m,reset5h,1.0m,resetWeek),t0).Count==0,"initial 100% must not trigger refill alert");
            Check(!mon.ShouldProbe(t0.AddHours(3)),"full buckets do not schedule background probes");

            // Drop 5h to 82%: should schedule probe shortly after reset5h.
            Check(mon.Observe(MakeGroups(0.82m,reset5h,0.95m,resetWeek),t0.AddMinutes(5)).Count==0,"depletion does not trigger refill");
            Check(!mon.ShouldProbe(t0.AddHours(2)),"do not probe before reset buffer elapses");
            Check(mon.ShouldProbe(t0.AddHours(2).AddSeconds(10)),"probe becomes due right after reset window");

            // Backoff advances NextProbeUtc and stops after max retries.
            var probeTime=t0.AddHours(2).AddSeconds(10);
            mon.MarkProbeStarted(probeTime);
            Check(!mon.ShouldProbe(probeTime.AddSeconds(5)),"probe backs off immediately after starting");
            Check(mon.ShouldProbe(probeTime.AddSeconds(35)),"second probe fires after 30s backoff");

            // Reload from disk (simulating restart during wait) and observe 100% refill.
            var restarted=new RefillMonitor(file);
            string next5hReset=t0.AddHours(7).ToString("o");
            var events=restarted.Observe(MakeGroups(1.0m,next5hReset,0.95m,resetWeek),t0.AddHours(2).AddSeconds(45));
            Check(events.Count==1 && events[0].Period==Quota.Period.FiveHours && events[0].Label=="五小时额度","refill detected across restart");
            Check(RefillMonitor.FormatToastBody(events).Contains("五小时额度已满血回满"),"friendly toast copy for 5h refill");

            // Repeated 100% reads with the same reset timestamp must be deduplicated.
            Check(restarted.Observe(MakeGroups(1.0m,next5hReset,0.95m,resetWeek),t0.AddHours(2).AddMinutes(1)).Count==0,
                "repeat 100% observation must not double-notify");

            // Both 5h and weekly refilling together produce a single combined event list.
            restarted.Observe(MakeGroups(0.70m,next5hReset,0.80m,resetWeek),t0.AddHours(3));
            var both=restarted.Observe(MakeGroups(1.0m,t0.AddHours(12).ToString("o"),1.0m,t0.AddDays(12).ToString("o")),t0.AddDays(5).AddMinutes(1));
            Check(both.Count==2 && RefillMonitor.FormatToastBody(both).Contains("五小时额度、每周额度"),
                "combined 5h + weekly refill merges cleanly");

            // Exhausted backoff probes for an unchanged reset window must NOT restart on subsequent Observe calls.
            var stuckTime=t0.AddDays(15);
            string stuckReset=stuckTime.AddMinutes(-5).ToString("o");
            var probeMon=new RefillMonitor();
            probeMon.Observe(MakeGroups(0.50m,stuckReset,1.0m,t0.AddDays(20).ToString("o")),stuckTime);
            var cursor=stuckTime.AddSeconds(10);
            for(int attempt=0;attempt<6;attempt++){
                Check(probeMon.ShouldProbe(cursor),"backoff probe "+attempt+" must fire");
                probeMon.MarkProbeStarted(cursor);
                cursor=cursor.AddMinutes(15);
            }
            Check(!probeMon.ShouldProbe(cursor.AddHours(1)),"probes stop once backoff schedule is exhausted");
            probeMon.Observe(MakeGroups(0.50m,stuckReset,1.0m,t0.AddDays(20).ToString("o")),cursor.AddHours(2));
            Check(!probeMon.ShouldProbe(cursor.AddHours(3)),"same unchanged reset window must not restart exhausted probe loop");

            // Buckets without a resetTime must still notify on subsequent Depleted -> Full cycles (never permanently locked to 'full').
            var noResetMon=new RefillMonitor();
            noResetMon.Observe(MakeGroups(0.60m,"",1.0m,""),t0);
            Check(noResetMon.Observe(MakeGroups(1.0m,"",1.0m,""),t0.AddMinutes(1)).Count==1,"first no-reset refill fires");
            Check(noResetMon.Observe(MakeGroups(1.0m,"",1.0m,""),t0.AddMinutes(2)).Count==0,"steady full does not repeat");
            noResetMon.Observe(MakeGroups(0.40m,"",1.0m,""),t0.AddMinutes(3));
            Check(noResetMon.Observe(MakeGroups(1.0m,"",1.0m,""),t0.AddMinutes(4)).Count==1,"second no-reset refill cycle must still notify");

            // When a previous refill recorded LastNotifiedReset = R2, depleting inside cycle R2 and later refilling
            // with either cleared resetTime ("") or at/after R2 must still fire the new refill notification.
            var cycleMon=new RefillMonitor();
            var r2=t0.AddHours(5);
            string r2Iso=r2.ToString("o");
            cycleMon.Observe(MakeGroups(0.50m,t0.ToString("o"),1.0m,resetWeek),t0.AddMinutes(-10));
            Check(cycleMon.Observe(MakeGroups(1.0m,r2Iso,1.0m,resetWeek),t0.AddSeconds(10)).Count==1,"cycle 1 refill records R2");
            cycleMon.Observe(MakeGroups(0.65m,r2Iso,1.0m,resetWeek),t0.AddHours(1));
            Check(cycleMon.Observe(MakeGroups(1.0m,"",1.0m,resetWeek),r2.AddSeconds(10)).Count==1,
                "cycle 2 refill with omitted resetTime must not collide with prior cycle LastNotifiedReset");
            cycleMon.Observe(MakeGroups(0.55m,r2Iso,1.0m,resetWeek),r2.AddMinutes(1));
            Check(cycleMon.Observe(MakeGroups(1.0m,r2Iso,1.0m,resetWeek),r2.AddMinutes(2)).Count==1,
                "refill at/after expired reset timestamp must still notify");
        }finally{if(Directory.Exists(dir))Directory.Delete(dir,true);}
    }

    static void TestMcpTools(){
        var ser=new System.Web.Script.Serialization.JavaScriptSerializer();
        var listObj=ser.Deserialize<Dictionary<string,object>>(ser.Serialize(Program.ListTools()));
        var tools=(System.Collections.ArrayList)listObj["tools"];
        var names=tools.Cast<Dictionary<string,object>>().Select(t=>(string)t["name"]).ToArray();
        Check(names.Contains("mascot_say") && names.Contains("get_quota_summary"),"tools/list exposes mascot_say and get_quota_summary");

        TurnUsage.SayRequest captured=null;
        int code;string err;
        var okSay=ser.Deserialize<Dictionary<string,object>>(ser.Serialize(Program.HandleToolCall(
            new Dictionary<string,object>{
                {"name","mascot_say"},
                {"arguments",new Dictionary<string,object>{{"message","  打包完成啦！  "},{"sound",true},{"toast",true},{"durationSeconds",99}}}
            },
            req=>{captured=req;},null,out code,out err)));
        Check(code==0 && Equals(okSay["isError"],false) && captured!=null &&
              captured.Message=="打包完成啦！" && captured.Sound && captured.Toast && captured.DurationSeconds==20,
            "mascot_say parses arguments and clamps durationSeconds");

        var emptySay=ser.Deserialize<Dictionary<string,object>>(ser.Serialize(Program.HandleToolCall(
            new Dictionary<string,object>{{"name","mascot_say"},{"arguments",new Dictionary<string,object>{{"message","   "}}}},
            req=>{throw new Exception("should not fire");},null,out code,out err)));
        Check(code==0 && Equals(emptySay["isError"],true),"empty mascot_say returns tool error");

        var nonStringSay=ser.Deserialize<Dictionary<string,object>>(ser.Serialize(Program.HandleToolCall(
            new Dictionary<string,object>{{"name","mascot_say"},{"arguments",new Dictionary<string,object>{{"message",new object[]{"bad"}}}}},
            req=>{throw new Exception("should not fire");},null,out code,out err)));
        Check(code==0 && Equals(nonStringSay["isError"],true),"non-string mascot_say message must return tool error");

        TurnUsage.SayRequest emojiTrunc=null;
        Program.HandleToolCall(
            new Dictionary<string,object>{{"name","mascot_say"},{"arguments",new Dictionary<string,object>{{"message",new string('a',158)+"\uD83C\uDF89tail"}}}},
            req=>{emojiTrunc=req;},null,out code,out err);
        Check(code==0 && emojiTrunc!=null && emojiTrunc.Message.Length==159 && emojiTrunc.Message.EndsWith("…") &&
              !char.IsHighSurrogate(emojiTrunc.Message[157]),
            "mascot_say 160-char truncation never splits a UTF-16 emoji surrogate pair");

        var reset=DateTimeOffset.UtcNow.AddHours(3);
        var quotaRes=ser.Deserialize<Dictionary<string,object>>(ser.Serialize(Program.HandleToolCall(
            new Dictionary<string,object>{{"name","get_quota_summary"}},
            null,()=>new Quota.Balance{Groups=MakeGroups(0.85m,reset.ToString("o"),0.93m,reset.AddDays(5).ToString("o"))},
            out code,out err)));
        var content=(System.Collections.ArrayList)quotaRes["content"];
        string text=(string)((Dictionary<string,object>)content[0])["text"];
        Check(code==0 && Equals(quotaRes["isError"],false) && text.Contains("五小时额度: 85%") && text.Contains("每周额度: 93%"),
            "get_quota_summary formats 5h and weekly remaining balances");

        Program.HandleToolCall(new Dictionary<string,object>{{"name","nonexistent_tool"}},null,null,out code,out err);
        Check(code==-32602,"unknown MCP tool returns -32602");
    }

    static void TestTurnActiveAndSayRelay(){
        string dir=Path.Combine(Path.GetTempPath(),"qb-active-"+Guid.NewGuid().ToString("N"));
        Guid id=Guid.NewGuid();
        try{
            Check(!TurnUsage.HasActiveTurn(dir,DateTime.UtcNow),"missing directory has no active turn");
            TurnUsage.Record(dir,id,false,true,()=>new TurnUsage.Sample{HostPid=1},10);
            Check(TurnUsage.HasActiveTurn(dir,DateTime.UtcNow),"open recent turn reports active");
            string turnFile=Path.Combine(dir,id.ToString("N")+".turn");
            File.SetLastWriteTimeUtc(turnFile,DateTime.UtcNow.AddMinutes(-20));
            Check(!TurnUsage.HasActiveTurn(dir,DateTime.UtcNow),"stale unclosed turn older than 10 min does not pulse forever");
            File.SetLastWriteTimeUtc(turnFile,DateTime.UtcNow);
            TurnUsage.Record(dir,id,true,true,()=>new TurnUsage.Sample{HostPid=1});
            Check(!TurnUsage.HasActiveTurn(dir,DateTime.UtcNow),"closed turn is no longer active");

            TurnUsage.EnqueueSay(dir,new TurnUsage.SayRequest{Message="测试中继",Sound=true,Toast=false,DurationSeconds=8});
            var dequeued=TurnUsage.NextSay(dir);
            Check(dequeued!=null && dequeued.Message=="测试中继" && dequeued.Sound && dequeued.DurationSeconds==8 &&
                  TurnUsage.NextSay(dir)==null,"say relay enqueues and consumes once");
        }finally{if(Directory.Exists(dir))Directory.Delete(dir,true);}
    }

    static void PumpMs(int ms){
        var frame=new DispatcherFrame();
        var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};
        t.Tick+=(s,e)=>{t.Stop();frame.Continue=false;};
        t.Start();
        Dispatcher.PushFrame(frame);
    }
    static void WaitUntil(Func<bool> done,int maxMs){
        var limit=System.Diagnostics.Stopwatch.StartNew();
        while(!done() && limit.ElapsedMilliseconds<maxMs)PumpMs(20);
    }
    static void TestSettlementAlerts(){
        string dir=Path.Combine(Path.GetTempPath(),"qb-settlements-"+Guid.NewGuid().ToString("N"));
        string sounds=Path.Combine(dir,"sounds");
        string turns=Path.Combine(dir,"turns");
        var toasts=new List<string>();
        var chimes=new List<ChimeKind>();
        DesktopAlert.TestToastSink=(title,body,silent,tag)=>{
            toasts.Add(silent?tag:"audible:"+tag);
            throw new COMException("Notifications blocked",unchecked((int)0x803E0111));
        };
        DesktopAlert.TestChimeSink=chimes.Add;
        try{
            Directory.CreateDirectory(sounds);
            string voice=Guid.NewGuid().ToString("N")+".wav";
            File.WriteAllBytes(Path.Combine(sounds,voice),DesktopAlert.BuildChimeWav(ChimeKind.TurnComplete));
            File.WriteAllLines(Path.Combine(sounds,"settings.txt"),new[]{"custom","","","","",voice,"done.wav","","","",""});
            var type=typeof(Widget);
            foreach(bool background in new[]{false,true}){
                toasts.Clear();chimes.Clear();
                using(var widget=new Widget(null,w=>new Quota.Balance{Error="test"},Path.Combine(dir,"appearance.txt"),turnFolder:turns)){
                    ((DispatcherTimer)type.GetField("tick",Private).GetValue(widget)).Stop();
                    ((CustomSounds)type.GetField("customSounds",Private).GetValue(widget)).Load();
                    type.GetField("checkingApproval",Private).SetValue(widget,true);
                    type.GetField("leader",Private).SetValue(widget,true);
                    try{
                        if(!background){
                            var now=DateTimeOffset.UtcNow;
                            string week=now.AddDays(4).ToString("o"),five=now.AddHours(3).ToString("o");
                            widget.HandleQuotaGroups(MakeGroups(0.50m,five,0.30m,week));
                            widget.HandleQuotaGroups(MakeGroups(0.50m,five,0.80m,week));
                            Check(toasts.SequenceEqual(new[]{"weekly_reset"}) && chimes.SequenceEqual(new[]{ChimeKind.WeeklyReset}),
                                "Blocked weekly reset toast must be silent and play exactly one festive chime");
                            toasts.Clear();chimes.Clear();
                        }
                        Guid peer=Guid.NewGuid(),done=Guid.NewGuid();
                        Func<TurnUsage.Sample> capture=()=>new TurnUsage.Sample();
                        TurnUsage.Record(turns,peer,false,true,capture);
                        TurnUsage.Record(turns,done,false,true,capture);
                        widget.SetAgentWorking(true);
                        Check(TurnUsage.Record(turns,done,true,true,capture) && TurnUsage.CountActiveTurns(turns,DateTime.UtcNow)==1,
                            "The settled conversation must leave one live peer");
                        var check=type.GetMethod("CheckActivity",Private);
                        if(background){
                            type.GetField("nextDiscovery",Private).SetValue(widget,TimeSpan.MaxValue);
                            type.GetField("nextActiveCheck",Private).SetValue(widget,TimeSpan.MaxValue);
                            ((System.Threading.EventWaitHandle)type.GetField("balanceChanged",Private).GetValue(widget)).Set();
                            widget.FollowWindow(IntPtr.Zero);
                            WaitUntil(()=>!(bool)type.GetField("checkingActive",Private).GetValue(widget),2000);
                            Check(chimes.Count==1 && Directory.GetFiles(turns,"*.notice").Length==1,
                                "A hidden widget must alert on settlement and keep the usage notice queued");
                            // Simulate returning after the 3s audio cooldown.
                            type.GetField("lastTurnChimeAt",Private).SetValue(widget,TimeSpan.MinValue);
                        }
                        type.GetField("shown",Private).SetValue(widget,true);
                        check.Invoke(widget,null);
                        Check((bool)type.GetField("agentWorking",Private).GetValue(widget) && Directory.GetFiles(turns,"*.notice").Length==0 &&
                            chimes.SequenceEqual(new[]{ChimeKind.TurnComplete}) && toasts.SequenceEqual(new[]{"turn_done"}),
                            "A settled turn plays its custom voice once despite a live peer and a blocked silent toast");
                        File.SetLastWriteTimeUtc(Path.Combine(turns,peer.ToString("N")+".turn"),DateTime.UtcNow.AddMinutes(-6));
                        type.GetField("lastTurnChimeAt",Private).SetValue(widget,TimeSpan.MinValue);
                        widget.SetAgentWorking(false);
                        Check(!(bool)type.GetField("turnCompletePending",Private).GetValue(widget) && chimes.Count==1 && toasts.Count==1,
                            "A stale peer expiring after the cooldown must not rearm the same completion");
                        // Reverse the ordering for a new turn: the idle scan wins the race with its notice.
                        PumpMs(25);
                        widget.SetAgentWorking(true);
                        var next=Guid.NewGuid();
                        TurnUsage.Record(turns,next,false,true,capture);
                        TurnUsage.Record(turns,next,true,true,capture);
                        widget.SetAgentWorking(false);
                        Check((bool)type.GetField("turnCompletePending",Private).GetValue(widget),"New work rearms the idle fallback");
                        type.GetField("nextCheck",Private).SetValue(widget,TimeSpan.Zero);
                        check.Invoke(widget,null);
                        Check(!(bool)type.GetField("turnCompletePending",Private).GetValue(widget) &&
                            chimes.Count==2 && toasts.Count==2,"A replacement notice supersedes an already scheduled idle fallback");
                    }finally{type.GetField("leader",Private).SetValue(widget,false);}
                }
            }
        }finally{
            DesktopAlert.TestToastSink=null;
            DesktopAlert.TestChimeSink=null;
            if(Directory.Exists(dir))Directory.Delete(dir,true);
        }
    }

    static void TestWidgetIntegration(){
        string dir=Path.Combine(Path.GetTempPath(),"qb-widget-companion-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var toasts=new List<Tuple<string,string,bool,string>>();
        var chimes=new List<ChimeKind>();
        DesktopAlert.TestToastSink=(title,body,silent,tag)=>toasts.Add(Tuple.Create(title,body,silent,tag));
        DesktopAlert.TestChimeSink=kind=>chimes.Add(kind);
        try{
            string pref=Path.Combine(dir,"appearance.txt");
            using(var widget=new Widget(null,w=>new Quota.Balance{Error="test"},pref)){
                var type=typeof(Widget);
                try{
                ((DispatcherTimer)type.GetField("tick",Private).GetValue(widget)).Stop();
                type.GetField("leader",Private).SetValue(widget,true);
                type.GetField("shown",Private).SetValue(widget,true);

                // 1. Agent working pulse shows badge, debounces completion alerts across multi-step gaps,
                //    cancels pending alert if work resumes or disk turn is still active, and fires once when truly idle.
                var badge=(Border)type.GetField("workingBadge",Private).GetValue(widget);
                var breath=(ScaleTransform)type.GetField("breathScale",Private).GetValue(widget);
                var debounceTimer=(DispatcherTimer)type.GetField("turnCompleteDebounce",Private).GetValue(widget);
                bool fakeDiskActive=false;
                type.GetField("hasActiveTurn",Private).SetValue(widget,(Func<bool>)(()=>fakeDiskActive));
                // Drain any pending Dispatcher work queued by earlier tests so debounce timing is deterministic.
                PumpMs(20);
                toasts.Clear();chimes.Clear();
                Check(badge.Visibility==Visibility.Collapsed,"working badge hidden while idle");
                widget.SetAgentWorking(true);
                Check(badge.Visibility==Visibility.Visible,"working badge visible when agent is active");
                // A busy pulse alone must not schedule the idle fallback.
                type.GetMethod("ScheduleTurnCompleteAlert",Private).Invoke(widget,null);
                Check(!(bool)type.GetField("turnCompletePending",Private).GetValue(widget),
                    "active turn must suppress scheduling turn-complete alert");
                // Brief idle gap followed by rapid next step cancels pending alert (using real 2.5s window).
                widget.SetAgentWorking(false);
                Check(badge.Visibility==Visibility.Collapsed && breath.ScaleX==1.0 && breath.ScaleY==1.0,
                    "working badge hides and breathing transform resets when idle");
                Check(toasts.Count==0 && chimes.Count==0 && (bool)type.GetField("turnCompletePending",Private).GetValue(widget),
                    "turn completion arms idle debounce instead of firing immediately");
                PumpMs(40);
                widget.SetAgentWorking(true);
                Check(!(bool)type.GetField("turnCompletePending",Private).GetValue(widget),
                    "resuming work cancels pending turn-complete alert");
                // Shrink debounce window for fast expiry checks.
                debounceTimer.Interval=TimeSpan.FromMilliseconds(100);
                PumpMs(160);
                Check(toasts.Count==0 && chimes.Count==0,"cancelled completion alert never fires after resuming work");
                // If a new PreInvocation landed on disk right before debounce expires, alert cancels and re-enters working state.
                fakeDiskActive=true;
                widget.SetAgentWorking(false);
                WaitUntil(()=>(bool)type.GetField("agentWorking",Private).GetValue(widget),1200);
                Check(toasts.Count==0 && chimes.Count==0 && (bool)type.GetField("agentWorking",Private).GetValue(widget),
                    "live disk turn detected on debounce expiry suppresses alert and restores working state");
                // Final idle settles cleanly and notifies exactly once.
                fakeDiskActive=false;
                widget.SetAgentWorking(false);
                WaitUntil(()=>toasts.Count(t=>t.Item4=="turn_done")+chimes.Count(c=>c==ChimeKind.TurnComplete)>=1,1200);
                Check(toasts.Count(t=>t.Item4=="turn_done")+chimes.Count(c=>c==ChimeKind.TurnComplete)==1,
                    "turn completion notifies exactly once after idle debounce settles");
                // A delayed .notice settled BEFORE the last chime (e.g. consumed when returning from background)
                // must NOT trigger a second chime, while a genuinely newer .notice MUST still be eligible.
                var alertedAt=(DateTime)type.GetField("lastTurnAlertedUtc",Private).GetValue(widget);
                var shouldAlert=type.GetMethod("ShouldAlertForNotice",Private);
                Check(!(bool)shouldAlert.Invoke(widget,new object[]{alertedAt.AddSeconds(-3)}),
                    "stale notice settled before last completion chime must not double-chime");
                Check((bool)shouldAlert.Invoke(widget,new object[]{alertedAt.AddSeconds(1)}),
                    "newer notice settled after last completion chime remains eligible to alert");
                toasts.Clear();chimes.Clear();

                // 1b. Closing host surface while agent is working stops breathing animations (no CPU leak).
                var hostParams=new System.Windows.Interop.HwndSourceParameters("qb-breath-dispose-test");
                hostParams.SetPosition(-8000,-8000);hostParams.SetSize(400,300);
                hostParams.WindowStyle=unchecked((int)0x90000000);
                using(var tempHost=new System.Windows.Interop.HwndSource(hostParams)){
                    widget.Attach(tempHost.Handle);
                    type.GetField("shown",Private).SetValue(widget,true);
                    widget.SetAgentWorking(true);
                    Check((bool)type.GetField("breathingActive",Private).GetValue(widget) && badge.Visibility==Visibility.Visible,
                        "breathing active on attached host");
                }
                Check(!(bool)type.GetField("breathingActive",Private).GetValue(widget) && badge.Visibility==Visibility.Collapsed,
                    "disposing host surface stops breathing timelines cleanly");
                widget.SetAgentWorking(false);
                type.GetMethod("CancelPendingTurnCompleteAlert",Private).Invoke(widget,null);
                type.GetField("shown",Private).SetValue(widget,true);

                // 2. mascot_say updates bubble card, plays chime, and optionally toasts.
                toasts.Clear();chimes.Clear();
                var content=(Viewbox)type.GetField("bubbleContent",Private).GetValue(widget);
                widget.SayFromAgent(new TurnUsage.SayRequest{Message="构建全绿啦！",Sound=true,Toast=false,DurationSeconds=7});
                Check(content.Child is BalanceCard && chimes.Contains(ChimeKind.Mascot) && toasts.Count==0,
                    "mascot_say renders BalanceCard and plays mascot chime");
                widget.SayFromAgent(new TurnUsage.SayRequest{Message="后台提醒测试",Sound=false,Toast=true,DurationSeconds=5});
                Check(toasts.Count==1 && toasts[0].Item4=="mascot" && toasts[0].Item3,"mascot_say toast respects silent flag");

                // 3. Refill monitor fires Windows toast when transitioning <100% -> 100%.
                toasts.Clear();
                var now=DateTimeOffset.UtcNow;
                widget.HandleQuotaGroups(MakeGroups(0.65m,now.AddHours(1).ToString("o"),0.90m,now.AddDays(3).ToString("o")));
                Check(toasts.Count==0,"depletion triggers no toast");
                widget.HandleQuotaGroups(MakeGroups(1.0m,now.AddHours(6).ToString("o"),0.90m,now.AddDays(3).ToString("o")));
                Check(toasts.Count==1 && toasts[0].Item4=="refill" && toasts[0].Item2.Contains("五小时额度"),
                    "full refill fires native Windows toast");

                // 4. Background approval triggers Windows toast once and resets when cleared.
                toasts.Clear();chimes.Clear();
                var approval=type.GetMethod("ApprovalChanged",Private);
                approval.Invoke(widget,new object[]{true});
                Check(toasts.Count==1 && toasts[0].Item4=="approval","background approval fires Windows toast once");
                approval.Invoke(widget,new object[]{true});
                Check(toasts.Count==1,"duplicate approval event does not spam toast");
                approval.Invoke(widget,new object[]{false});
                approval.Invoke(widget,new object[]{true});
                Check(toasts.Count==2,"clearing approval rearms alert for next prompt");
                var promptChanged=type.GetMethod("PromptChanged",Private);
                promptChanged.Invoke(widget,new object[]{ApprovalPrompt.PromptKind.Question});
                Check(toasts.Count==3 && toasts[2].Item4=="question","question prompt fires tailored question toast/voice alert");
                promptChanged.Invoke(widget,new object[]{ApprovalPrompt.PromptKind.None});

                // 5. Context menu keeps lean 挂件设置 item above 关闭猫猫, and SettingsWindow persists bubble & debounce durations.
                var menu=(ContextMenu)type.GetField("sizeMenu",Private).GetValue(widget);
                var settingsItem=menu.Items.OfType<MenuItem>().Single(m=>Equals(m.Header,"挂件设置"));
                Check(Equals(((MenuItem)menu.Items[menu.Items.Count-1]).Header,"关闭猫猫"),
                    "lean menu keeps 挂件设置 above 关闭猫猫");
                settingsItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                var swin=(SettingsWindow)type.GetField("settingsWindow",Private).GetValue(widget);
                Check(swin!=null && swin.IsVisible,"clicking 挂件设置 opens SettingsWindow");
                var sldUsage=(Slider)typeof(SettingsWindow).GetField("sldUsageSec",Private).GetValue(swin);
                var sldIdle=(Slider)typeof(SettingsWindow).GetField("sldIdleSec",Private).GetValue(swin);
                var sldDebounce=(Slider)typeof(SettingsWindow).GetField("sldDebounce",Private).GetValue(swin);
                sldUsage.Value=10;sldIdle.Value=7;sldDebounce.Value=1.5;
                swin.Close();
                var savedAlerts=AlertSettings.Load(Path.Combine(dir,"alerts.txt"));
                Check(savedAlerts.UsageBubbleSeconds==10 && savedAlerts.IdleBubbleSeconds==7 && savedAlerts.TurnDebounceMs==1500,
                    "SettingsWindow persists usageBubbleSec, idleBubbleSec and turnDebounceMs cleanly");
                Check(type.GetField("settingsWindow",Private).GetValue(widget)==null,"closing SettingsWindow clears reference");

                // 6. Early weekly quota reset detection (1.5) with same-cycle partial deduplication & golden card.
                var weeklyMon=new RefillMonitor();
                var wt0=new DateTimeOffset(2030,1,1,12,0,0,TimeSpan.Zero);
                var wtReset=wt0.AddDays(5);
                var wLow=new List<Quota.Group>{new Quota.Group{Name="Gemini Models"}};
                wLow[0].Entries.Add(new Quota.Entry{Id="gemini-weekly",Window="weekly",Label="Weekly",GroupName="Gemini Models",Fraction=0.30m,Remaining=30m,RawReset=wtReset.ToString("o")});
                Check(weeklyMon.Observe(wLow,wt0).Count==0,"initial weekly depletion records baseline");
                Check(weeklyMon.ShouldProbeWeeklyReset(wt0.AddMinutes(16),false),"weekly patrol schedules after 15m");
                var wJump1=new List<Quota.Group>{new Quota.Group{Name="Gemini Models"}};
                wJump1[0].Entries.Add(new Quota.Entry{Id="gemini-weekly",Window="weekly",Label="Weekly",GroupName="Gemini Models",Fraction=0.80m,Remaining=80m,RawReset=wtReset.ToString("o")});
                var earlyEvents=weeklyMon.Observe(wJump1,wt0.AddHours(2));
                Check(earlyEvents.Count==1 && earlyEvents[0].IsEarlyReset && earlyEvents[0].SavedTime.TotalHours>100,"early partial weekly jump fires celebration event");
                // Second jump inside the same reset cycle must be deduplicated.
                var wJump2=new List<Quota.Group>{new Quota.Group{Name="Gemini Models"}};
                wJump2[0].Entries.Add(new Quota.Entry{Id="gemini-weekly",Window="weekly",Label="Weekly",GroupName="Gemini Models",Fraction=0.96m,Remaining=96m,RawReset=wtReset.ToString("o")});
                Check(weeklyMon.Observe(wJump2,wt0.AddHours(3)).Count==0,"same-cycle second partial weekly jump is deduplicated");
                var weeklyCard=BalanceCard.BuildWeeklyReset(earlyEvents);
                Check(weeklyCard!=null && weeklyCard.Children.Count>=4,"BuildWeeklyReset builds golden card with saved time");
                Check(DesktopAlert.BuildChimeWav(ChimeKind.WeeklyReset).Length>44,"WeeklyReset builds 4-note festive chime");

                // 7. MultiSession title trimming & clickable session board (1.4).
                Check(MultiSession.ShortTitle("Gemini — Antigravity")=="Gemini","MultiSession.ShortTitle trims Antigravity suffix");
                IntPtr clickedHwnd=IntPtr.Zero;
                var board=BalanceCard.BuildSessionBoard(2,new List<MultiSession.WindowEntry>{
                    new MultiSession.WindowEntry{Handle=new IntPtr(0x1234),Title="Window A",WaitingApproval=true},
                    new MultiSession.WindowEntry{Handle=new IntPtr(0x5678),Title="Window B",IsCurrent=true}
                },h=>{clickedHwnd=h;});
                Check(board!=null && board.Children.Count>=3,"BuildSessionBoard renders waiting and current windows");

                // 8. Living micro-animations (1.2): idle 5m doze + Zzz, wake on activity, low-weekly (<15%) expression & state precedence.
                var mediaField=(MascotMedia)type.GetField("media",Private).GetValue(widget);
                widget.SetSelectedModel("Gemini 4 Hydrogen High");
                Check(mediaField.HasBlinkImage() && mediaField.HasDozeImage() && mediaField.HasLowImage(),
                    "Hydrogen loads .blink/.doze/.low expression sprites");
                var portraitImg=(Image)((Button)((Canvas)widget.Child).Children[0]).Content;
                var idleSrc=portraitImg.Source;
                mediaField.SetBlinking(true);
                Check(!ReferenceEquals(portraitImg.Source,idleSrc),"blink expression overrides idle sprite");
                mediaField.SetDozing(true);
                var dozeSrc=portraitImg.Source;
                Check(!ReferenceEquals(dozeSrc,idleSrc),"doze expression overrides blink sprite");
                mediaField.SetLowWeekly(true);
                var lowSrc=portraitImg.Source;
                Check(!ReferenceEquals(lowSrc,idleSrc) && !ReferenceEquals(lowSrc,dozeSrc),"low-weekly expression overrides doze sprite");
                mediaField.SetPressed(true);
                Check(!ReferenceEquals(portraitImg.Source,lowSrc),"pressed expression has highest precedence");
                mediaField.SetPressed(false);mediaField.SetLowWeekly(false);mediaField.SetDozing(false);mediaField.SetBlinking(false);
                Check(ReferenceEquals(portraitImg.Source,idleSrc),"clearing expressions restores exact idle sprite");

                // Graceful fallback for custom portraits without sibling .blink/.doze/.low PNGs (e.g. Neon).
                widget.SetSelectedModel("Gemini 4 Neon High");
                Check(!mediaField.HasDozeImage() && !mediaField.HasLowImage(),"Neon gracefully reports no separate doze/low sheets");
                var neonIdle=portraitImg.Source;
                widget.NoteActivity(false);
                widget.StepMicroAnimations(TimeSpan.FromMinutes(10));
                Check(widget.IsDozingVisual && ReferenceEquals(portraitImg.Source,neonIdle),
                    "idle 5m doze activates Zzz/doze visual even on Neon without crashing or clearing portrait");
                widget.NoteActivity(false);
                Check(!widget.IsDozingVisual,"NoteActivity immediately wakes dozing mascot");

                // Low weekly threshold (<15%) triggers media.IsLowWeekly and clears at >=15%.
                widget.HandleQuotaGroups(MakeGroups(0.50m,now.AddHours(2).ToString("o"),0.12m,now.AddDays(3).ToString("o")));
                Check(mediaField.IsLowWeekly,"weekly <15% enables low-weekly state");
                widget.HandleQuotaGroups(MakeGroups(0.50m,now.AddHours(2).ToString("o"),0.25m,now.AddDays(3).ToString("o")));
                Check(!mediaField.IsLowWeekly,"weekly >=15% clears low-weekly state");

                // MicroAnim persists cleanly in AlertSettings.
                var a2=AlertSettings.Load(Path.Combine(dir,"alerts.txt"));
                Check(a2.MicroAnim,"MicroAnim defaults to true");
                a2.MicroAnim=false;a2.Save(Path.Combine(dir,"alerts.txt"));
                Check(!AlertSettings.Load(Path.Combine(dir,"alerts.txt")).MicroAnim,"MicroAnim=false persists round-trip");

                // 9. Crawler form & wall patrol (2.6 beta): form switch, 3-frame idle & 24-frame working sprites, 4-edge rotation, patrol stepping & clean teardown.
                var dockField=(EdgeDock)type.GetField("dock",Private).GetValue(widget);
                dockField.Restore("Left",0.42);
                type.GetMethod("SaveLayout",Private).Invoke(widget,null);
                widget.SetSelectedModel("Gemini 4 Neon High");
                var neonBeforeCrawler=portraitImg.Source;
                widget.SwitchForm(true);
                Check(mediaField.IsCrawlerMode && mediaField.IsPatrolSkin && mediaField.HasSpriteAnimation && mediaField.SpriteAnimationFps==12,
                    "SwitchForm(true) activates built-in crawler sprite sheet at 12 FPS");
                Check(mediaField.HasWorkingSprite,"crawler loads 24-frame working sprite sheet");
                var crawlerIdleFrame=portraitImg.Source;
                mediaField.SetSpriteFrameIndex(1);
                Check(!ReferenceEquals(portraitImg.Source,crawlerIdleFrame),"SetSpriteFrameIndex advances crawler animation frame");
                widget.SetAgentWorking(true);
                Check(mediaField.SpriteAnimationFps==24,"working crawler switches to 24 FPS working animation");
                widget.SetAgentWorking(false);
                var speedMenu=(MenuItem)type.GetField("patrolSpeedMenu",Private).GetValue(widget);
                var edgeMenu=(MenuItem)type.GetField("patrolEdgeMenu",Private).GetValue(widget);
                Check(speedMenu.Visibility==Visibility.Visible && edgeMenu.Visibility==Visibility.Visible,
                    "crawler mode reveals patrol speed and edge submenus");
                var rot=(RotateTransform)type.GetField("patrolEdgeRotate",Private).GetValue(widget);
                widget.SetDockEdge("Top");
                Check(Math.Abs(rot.Angle-180.0)<0.01,"Top wall rotates crawler 180 degrees");
                widget.SetDockEdge("Left");
                Check(Math.Abs(rot.Angle-90.0)<0.01,"Left wall rotates crawler 90 degrees");
                widget.SetDockEdge("Right");
                Check(Math.Abs(rot.Angle-(-90.0))<0.01,"Right wall rotates crawler -90 degrees");
                widget.SetDockEdge("Bottom");
                Check(Math.Abs(rot.Angle)<0.01,"Bottom wall keeps crawler upright");
                // StepPatrol advances along bottom edge and reverses cleanly at boundary.
                type.GetField("placedClient",Private).SetValue(widget,new Size(800,600));
                type.GetField("placedZoom",Private).SetValue(widget,1.0);
                type.GetField("mascotAt",Private).SetValue(widget,new Point(200,472));
                type.GetField("patrolDir",Private).SetValue(widget,-1);
                type.GetField("patrolResumeAt",Private).SetValue(widget,TimeSpan.Zero);
                type.GetField("expanded",Private).SetValue(widget,false);
                widget.StepPatrol(0.2);
                var movedPt=(Point)type.GetField("mascotAt",Private).GetValue(widget);
                Check(movedPt.X<200,"StepPatrol moves crawler along the wall");
                // Saving layout while patrolling must not overwrite the remembered Good-Girl dock anchor.
                type.GetMethod("SaveLayout",Private).Invoke(widget,null);
                string savedLayoutText=File.ReadAllText(Path.Combine(dir,"layout.txt"));
                Check(savedLayoutText.Contains("edge=Left") && savedLayoutText.Contains("fraction=0.42"),
                    "SaveLayout in crawler mode preserves the original Good-Girl dock position");
                // Switching back to 好女孩 tears down patrol hook, resets rotation, restores original anchor & Neon portrait.
                widget.SwitchForm(false);
                var facingTr=(ScaleTransform)type.GetField("portraitFacing",Private).GetValue(widget);
                Check(!mediaField.IsCrawlerMode && !mediaField.IsPatrolSkin && Math.Abs(rot.Angle)<0.01 &&
                      dockField.EdgeName=="Left" && Math.Abs(dockField.Fraction-0.42)<0.001 && facingTr.ScaleX==-1 &&
                      speedMenu.Visibility==Visibility.Collapsed && edgeMenu.Visibility==Visibility.Collapsed &&
                      ReferenceEquals(portraitImg.Source,neonBeforeCrawler),
                    "SwitchForm(false) cleanly restores original remembered dock anchor, facing, 好女孩 portrait and resets transform");
                Check(!(bool)type.GetField("patrolRenderHooked",Private).GetValue(widget),
                    "SwitchForm(false) unhooks CompositionTarget.Rendering");
                }finally{
                    type.GetField("leader",Private).SetValue(widget,false);
                }
            }
        }finally{
            DesktopAlert.TestToastSink=null;
            DesktopAlert.TestChimeSink=null;
            if(Directory.Exists(dir))Directory.Delete(dir,true);
        }
    }
}
