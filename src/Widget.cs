using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Input;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal sealed class Widget : Decorator, IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct POINT {public int X,Y;}
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr w,out RECT r);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr w,ref POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    delegate bool EnumWindowCallback(IntPtr window,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowCallback callback,IntPtr data);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr w,int index);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w,int command);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr w,IntPtr z,int x,int y,int cx,int cy,uint flags);
    [StructLayout(LayoutKind.Sequential)] struct GuiThreadInfo {
        public int size,flags;
        public IntPtr active,focus,capture,menuOwner,moveSize,caret;
        public RECT caretRect;
    }
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread,ref GuiThreadInfo info);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr w);
    [DllImport("user32.dll")] static extern bool EnableWindow(IntPtr w,bool enable);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr w);
    [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr w);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr w,uint relation);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr w,StringBuilder text,int capacity);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT point);
    readonly EdgeDock dock=new EdgeDock();
    readonly HostSidePaneTracker sidePaneTracker=new HostSidePaneTracker();
    internal double? TestRightInsetOverride=null;
    double placedRightInset;
    readonly Button button;
    readonly MascotMedia media;
    readonly GestureAudio audio=new GestureAudio();
    readonly PointerSounds pointerSounds;
    readonly ContextMenu sizeMenu=new ContextMenu();
    readonly MenuItem appearanceMenu=new MenuItem{Header="角色形象"};
    readonly int builtInAppearanceCount;
    readonly MenuItem formMenu=new MenuItem{Header="形态 (Beta)"};
    readonly MenuItem miniPeekItem=new MenuItem{Header="边缘半身探头",IsCheckable=true,IsChecked=false};
    readonly MenuItem miniQuotaItem=new MenuItem{Header="迷你额度胶囊",IsCheckable=true,IsChecked=false};
    readonly MenuItem goodGirlFormItem=new MenuItem{Header="好女孩",IsCheckable=true,IsChecked=true};
    readonly MenuItem crawlerFormItem=new MenuItem{Header="！？区区？！ (Beta)",IsCheckable=true,IsChecked=false};
    readonly MenuItem patrolSpeedMenu=new MenuItem{Header="巡逻速度",Visibility=Visibility.Collapsed};
    readonly MenuItem patrolPauseItem=new MenuItem{Header="暂停巡逻",IsCheckable=true,IsChecked=false};
    readonly MenuItem patrolEdgeMenu=new MenuItem{Header="巡逻边缘",Visibility=Visibility.Collapsed};
    readonly MenuItem patrolLoopItem=new MenuItem{Header="绕窗口整圈爬行",IsCheckable=true,IsChecked=false};
    readonly string appearancePath,layoutPath,alertsPath,refillPath,historyPath,logoPath,assetsDir;
    readonly string skinsDir,accountSnapshotsPath;
    readonly AccountSnapshotStore accountSnapshots;
    Func<IntPtr,Quota.AccountInfo> readAccountInfo;
    string lastAccountSnapshotSig;
    TimeSpan nextAccountSnapshotAt;
    bool recordingAccountSnapshot;
    AlertSettings alerts=new AlertSettings();
    readonly RefillMonitor refillMonitor;
    readonly SoulSync soulSync;
    readonly QuoteBook quotes;
    QuoteEditor quoteEditor;
    readonly CustomSounds customSounds;
    SoundEditor soundEditor;
    SettingsWindow settingsWindow;
    UsageWindow usageWindow;
    DispatcherTimer gifFrameTimer;
    string lastFiveHourRem,lastWeeklyRem,preferredQuotaGroup;
    TimeSpan quoteDeadline;
    bool quoteBubble,loadingLayout;
    string pinnedName,currentModel,currentChromaFile,savedAppearance,savedLayout;
    readonly Slider zoomSlider=new Slider{
        Minimum=50,Maximum=200,Value=100,Width=105,TickFrequency=5,SmallChange=5,LargeChange=10,
        IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,VerticalAlignment=VerticalAlignment.Center
    };
    readonly ScaleTransform portraitFacing=new ScaleTransform(1,1);
    readonly ScaleTransform pressScale=new ScaleTransform(1,1);
    readonly ScaleTransform breathScale=new ScaleTransform(1,1);
    readonly TranslateTransform breathTranslate=new TranslateTransform(0,0);
    readonly RotateTransform breathRotate=new RotateTransform(0);
    readonly RotateTransform twitchRotate=new RotateTransform(0);
    readonly RotateTransform patrolEdgeRotate=new RotateTransform(0);
    readonly TranslateTransform patrolEdgeShift=new TranslateTransform(0,0);
    readonly TranslateTransform portraitPeek=new TranslateTransform(0,0);
    readonly Border miniQuotaPill;
    readonly System.Windows.Shapes.Ellipse miniQuotaDot=new System.Windows.Shapes.Ellipse{Width=6,Height=6};
    readonly TextBlock miniQuotaLabel=new TextBlock{
        FontFamily=BalanceCard.NumberFont,FontSize=11,FontWeight=FontWeights.Bold,Foreground=BalanceCard.Indigo,
        Margin=new Thickness(4,0,0,0),VerticalAlignment=VerticalAlignment.Center
    };
    readonly DispatcherTimer peekRetractTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(550)};
    bool peekHovered,peekCollapsed;
    readonly ScaleTransform zzzOverlayScale=new ScaleTransform(1,1);
    readonly Canvas zzzOverlay;
    readonly TextBlock[] zzzLetters;
    readonly TranslateTransform[] zzzShifts;
    readonly DispatcherTimer blinkEndTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(130)};
    readonly Random microRng=new Random();
    internal static readonly TimeSpan DozeIdleTimeout=TimeSpan.FromMinutes(5);
    internal const decimal LowWeeklyThreshold=0.15m;
    static readonly SolidColorBrush ZzzInkDark=ColorOf("#9EC0FF");
    static readonly SolidColorBrush ZzzInkLight=ColorOf("#3B66D4");
    static readonly SolidColorBrush BadgeNormalBg=ColorOf("#F2FFFFFF");
    static readonly SolidColorBrush BadgeNormalBorder=ColorOf("#7AB3FF");
    static readonly SolidColorBrush BadgeNormalInk=ColorOf("#1D5FD6");
    static readonly SolidColorBrush BadgeWarnBg=ColorOf("#FFF8E8");
    static readonly SolidColorBrush BadgeWarnBorder=ColorOf("#E59400");
    static readonly SolidColorBrush BadgeWarnInk=ColorOf("#B86B00");
    static readonly SolidColorBrush MiniQuotaLowBrush=ColorOf("#E5484D");
    static readonly SolidColorBrush MiniQuotaMidBrush=ColorOf("#E59400");
    static readonly SolidColorBrush MiniQuotaHighBrush=ColorOf("#22A06B");
    static readonly Thickness BadgeLabelZeroMargin=new Thickness(0);
    static readonly Thickness BadgeLabelDotMargin=new Thickness(4,0,0,0);
    const double MiniQuotaPillRoom=26.0;
    const int WmDpiChanged=0x02E0;
    const int WmDpiChangedAfterParent=0x02E3;
    bool dozingVisual,zzzAnimActive;
    TimeSpan lastActivityAt,nextBlinkAt,nextTwitchAt,patrolResumeAt,lastPatrolElapsed,spriteAnimOriginElapsed;
    int patrolDir=-1;
    double patrolSpeedMultiplier=1.0;
    bool patrolPaused,patrolRenderHooked;
    string goodGirlEdge="Right";
    double goodGirlFraction=1.0;
    double placedBoundsWidth,placedBoundsHeight,placedMascotLocalX,placedMascotLocalY,placedMascotWidth,placedMascotHeight;
    string placedEdgeName;
    double placedPatrolAngle;
    bool placedDragging,placedReserveBubble,placedReservePill,placing;
    int placedLocalX,placedLocalY;
    List<Quota.Group> latestQuotaGroups;
    int breathMode;
    int badgeStateMode=-1,badgeStateCount=-1;
    bool badgeStateVisible,badgeStatePeekCollapsed;
    readonly ScaleTransform bubbleScale=new ScaleTransform(1,1);
    readonly ScaleTransform workingBadgeScale=new ScaleTransform(1,1);
    readonly Border workingBadge;
    TextBlock workingBadgeLabel;
    StackPanel workingBadgeDots;
    int activeTurnCount,bgWaitingCount;
    bool checkingMultiSession;
    TimeSpan nextMultiSessionScan;
    List<MultiSession.WindowEntry> multiWindows=new List<MultiSession.WindowEntry>();
    List<RefillEvent> pendingWeeklyReset;
    const double PressedHeight=0.84, ReboundHeight=1.025, WidthGainPerHeightLost=0.375;
    const int FlipDurationMs=280, FlipSteps=24;
    static readonly DependencyProperty PortraitHeightScaleProperty=DependencyProperty.Register(
        "PortraitHeightScale",typeof(double),typeof(Widget),new PropertyMetadata(1.0,OnPortraitHeightChanged));
    static void OnPortraitHeightChanged(DependencyObject sender,DependencyPropertyChangedEventArgs args) {
        var scale=((Widget)sender).pressScale;
        double height=(double)args.NewValue;
        scale.ScaleX=1+(1-height)*WidthGainPerHeightLost;
        scale.ScaleY=height;
    }
    Point pressAt,grab,mascotAt;
    bool pressed,dragging;
    readonly DispatcherTimer tick=new DispatcherTimer();
    static readonly TimeSpan IdleTimeout=TimeSpan.FromSeconds(5);
    TimeSpan CurrentIdleTimeout { get { return TimeSpan.FromSeconds(Math.Max(3,Math.Min(15,alerts.IdleBubbleSeconds))); } }
    TimeSpan CurrentUsageNoticeTimeout { get { return TimeSpan.FromSeconds(Math.Max(4,Math.Min(20,alerts.UsageBubbleSeconds))); } }
    readonly DispatcherTimer bubbleIdle=new DispatcherTimer { Interval=IdleTimeout };
    readonly DispatcherTimer turnCompleteDebounce=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(2500) };
    readonly string turnFolder;
    Func<bool> hasActiveTurn;
    bool turnCompletePending,checkingDebounceTurn,alertedWhileWorking;
    int turnCompleteToken;
    readonly Stopwatch lifetime=Stopwatch.StartNew();
    TimeSpan idleDeadline,interruptedDeadline,currentBubbleTimeout=IdleTimeout,lastTurnChimeAt=TimeSpan.MinValue;
    DateTime lastTurnAlertedUtc=DateTime.MinValue;
    readonly EventWaitHandle balanceChanged;
    readonly Func<IntPtr,Quota.Balance> readQuota;
    readonly bool useBuiltInQuotaReader;
    readonly Mutex singleton=new Mutex(false,@"Local\AntigravityQuotaBuddy_v1");
    readonly Canvas layout=new Canvas();
    readonly Grid bubble=new Grid { Width=224, Height=162, HorizontalAlignment=HorizontalAlignment.Right,
        VerticalAlignment=VerticalAlignment.Bottom,Visibility=Visibility.Collapsed};
    readonly TextBlock message=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=14,Width=BalanceCard.ContentWidth,
        FontFamily=BalanceCard.BubbleFont,Foreground=BalanceCard.Indigo,TextAlignment=TextAlignment.Center};
    readonly Viewbox bubbleContent;
    readonly Image bubbleOutline;
    readonly Grid textArea=new Grid{Height=118,VerticalAlignment=VerticalAlignment.Top};
    EdgeDock.BubbleTail bubbleTail;
    HwndSource surface;
    IntPtr host,lastDpiReattachHost;
    uint lastDpiReattachDpi;
    int hostPid;
    volatile bool leader,closedForSession;
    bool expanded,retry,shown,disposed,preservingEditorsOnReattach;
    Task<Quota.Balance> inFlight;
    IntPtr queryHost;
    readonly Stopwatch queryAge=new Stopwatch();
    int lastX,lastY,lastWidth,lastHeight;
    Size placedClient;
    Matrix placedScale;
    Point placedAt;
    double placedZoom;
    int generation,balanceEpoch;
    bool approvalPending,checkingApproval,approvalNotified;
    ApprovalPrompt.PromptKind activePromptKind;
    bool approvalBubble,usageBubble,balanceBubble;
    bool agentWorking,breathingActive,checkingRefill,checkingActive;
    volatile bool reattachNeeded,sessionPaused,wakeInvalidationNeeded;
    bool envSubscribed;
    string interruptedUsage;
    TimeSpan nextCheck,nextUiaCheck,nextActiveCheck,nextBgApprovalCheck,nextSayCheck,nextRefillCheck;
    int lastCheckedPid;
    bool lastCheckedIsAntigravity;
    TimeSpan lastPidCheckAt;
    internal bool IsLeader { get { return leader; } }
    static SolidColorBrush ColorOf(string value){
        var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        brush.Freeze();
        return brush;
    }
    static Canvas BuildZzzOverlay(out TextBlock[] letters,out TranslateTransform[] shifts){
        var canvas=new Canvas{Width=46,Height=56,IsHitTestVisible=false,Visibility=Visibility.Collapsed};
        string[] glyphs=new[]{"z","Z","Z"};
        double[] sizes=new[]{11.0,13.5,16.5};
        letters=new TextBlock[3];
        shifts=new TranslateTransform[3];
        var fg=ZzzInkDark;
        for(int i=0;i<3;i++){
            var tr=new TranslateTransform(0,0);
            var tb=new TextBlock{
                Text=glyphs[i],FontSize=sizes[i],FontWeight=FontWeights.ExtraBold,
                Foreground=fg,FontFamily=BalanceCard.NumberFont,Opacity=0,
                RenderTransform=tr,IsHitTestVisible=false
            };
            Canvas.SetLeft(tb,6);
            Canvas.SetTop(tb,38);
            canvas.Children.Add(tb);
            letters[i]=tb;
            shifts[i]=tr;
        }
        return canvas;
    }
    Border BuildMiniQuotaPill(){
        var row=new StackPanel{Orientation=Orientation.Horizontal};
        row.Children.Add(miniQuotaDot);
        row.Children.Add(miniQuotaLabel);
        var pill=new Border{
            Background=ColorOf("#FAFFFFFF"),BorderBrush=ColorOf("#B6C9EC"),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(11),Padding=new Thickness(7,2,7,2),Child=row,
            Visibility=Visibility.Collapsed,IsHitTestVisible=true,Cursor=Cursors.Hand
        };
        pill.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;ClickMascot();};
        pill.MouseEnter+=(s,e)=>{
            if(!alerts.MiniPeek)return;
            // Leave the pill in place for a direct click before waking on a sustained hover.
            peekHovered=true;
            peekRetractTimer.Stop();
            peekRetractTimer.Start();
        };
        return pill;
    }
    void OnPeekLeave(object sender,MouseEventArgs e){
        peekRetractTimer.Stop();
        if(shown && !closedForSession && alerts.MiniPeek)peekRetractTimer.Start();
        else peekHovered=false;
    }
    bool ShouldShowMiniQuotaPill(){
        return alerts.MiniQuotaPill && shown && !closedForSession && !expanded && !dragging && !media.IsPatrolSkin;
    }
    void UpdateMiniQuotaPill(double peekOffset){
        if(!ShouldShowMiniQuotaPill()){
            miniQuotaPill.Visibility=Visibility.Collapsed;
            return;
        }
        decimal frac;
        string label=MiniPeekHelper.FormatMiniQuotaLabel(latestQuotaGroups,out frac);
        if(string.IsNullOrEmpty(label)){
            miniQuotaPill.Visibility=Visibility.Collapsed;
            return;
        }
        miniQuotaLabel.Text=label;
        miniQuotaDot.Fill=frac<0.15m?MiniQuotaLowBrush:(frac<0.40m?MiniQuotaMidBrush:MiniQuotaHighBrush);
        miniQuotaPill.Visibility=Visibility.Visible;
        miniQuotaPill.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        var size=miniQuotaPill.DesiredSize;
        double x=placedMascotLocalX+(button.Width-size.Width)/2;
        double y=peekOffset>0.5
            ?(placedMascotLocalY+peekOffset-size.Height-3)
            :(placedMascotLocalY>=size.Height+2
                ?(placedMascotLocalY-size.Height-2)
                :(placedMascotLocalY+button.Height+2));
        Canvas.SetLeft(miniQuotaPill,Math.Max(0,Math.Min(x,Math.Max(0,placedBoundsWidth-size.Width))));
        Canvas.SetTop(miniQuotaPill,Math.Max(0,Math.Min(y,Math.Max(0,placedBoundsHeight-size.Height))));
    }
    void PositionMascotOverlays(double zoom,double peekOffset){
        if(zoom<=0 || placedBoundsWidth<=0 || placedBoundsHeight<=0)return;
        double badgeZoom=Math.Max(0.75,Math.Min(1.25,zoom));
        workingBadgeScale.ScaleX=badgeZoom;workingBadgeScale.ScaleY=badgeZoom;
        if(peekCollapsed && peekOffset>0.5){
            workingBadge.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            double bw=workingBadge.DesiredSize.Width*badgeZoom;
            double bh=workingBadge.DesiredSize.Height*badgeZoom;
            double anchorY=miniQuotaPill.Visibility==Visibility.Visible?Canvas.GetTop(miniQuotaPill):(placedMascotLocalY+peekOffset);
            if(double.IsNaN(anchorY))anchorY=placedMascotLocalY+peekOffset;
            double bx=placedMascotLocalX+(placedMascotWidth-bw)/2;
            double by=anchorY-bh-4;
            Canvas.SetLeft(workingBadge,Math.Max(0,Math.Min(bx,Math.Max(0,placedBoundsWidth-bw))));
            Canvas.SetTop(workingBadge,Math.Max(0,Math.Min(by,Math.Max(0,placedBoundsHeight-bh))));
            PositionZzzOverlay(placedMascotLocalX,placedMascotLocalY+peekOffset,placedMascotWidth,placedBoundsWidth,zoom);
            return;
        }
        double badgeX=dock.IsLeft?(placedMascotLocalX+placedMascotWidth-30*zoom):(placedMascotLocalX+6*zoom);
        bool topCrawler=media.IsPatrolSkin && !dragging && dock.EdgeName=="Top";
        double badgeY=topCrawler?(placedMascotLocalY+Math.Max(6*zoom,placedMascotHeight-24*zoom)):(placedMascotLocalY+6*zoom);
        Canvas.SetLeft(workingBadge,Math.Max(0,badgeX));Canvas.SetTop(workingBadge,Math.Max(0,badgeY));
        PositionZzzOverlay(placedMascotLocalX,placedMascotLocalY,placedMascotWidth,placedBoundsWidth,zoom);
    }
    internal void RefreshMiniPeek(bool animate=true){
        if(!shown || closedForSession){
            peekRetractTimer.Stop();
            peekHovered=false;
            animate=false;
        }
        bool wantCollapse=MiniPeekHelper.ShouldCollapse(alerts.MiniPeek,media.IsPatrolSkin,dock.EdgeName,dock.Fraction,
            shown,peekHovered,expanded,pressed,dragging,sizeMenu.IsOpen,approvalPending,bgWaitingCount,closedForSession);
        double targetY=MiniPeekHelper.ComputePeekOffsetY(wantCollapse,button.Height);
        bool collapsedChanged=wantCollapse!=peekCollapsed;
        peekCollapsed=wantCollapse;
        if(wantCollapse)button.ClipToBounds=true;
        if(collapsedChanged && alerts.MiniQuotaPill && !wantCollapse && !placedReservePill && !placing && shown && surface!=null && !surface.IsDisposed){
            PlaceCore(false,animate);
            return;
        }
        UpdateMiniQuotaPill(targetY);
        PositionMascotOverlays(placedZoom,targetY);

        // Placement and quota updates can arrive during a slide. Keep its original end time.
        if(animate && (double)portraitPeek.GetAnimationBaseValue(TranslateTransform.YProperty)==targetY)return;
        double from=portraitPeek.Y;
        portraitPeek.BeginAnimation(TranslateTransform.YProperty,null);
        portraitPeek.Y=targetY;
        if(!animate || Math.Abs(from-targetY)<=0.5){
            button.ClipToBounds=wantCollapse;
            return;
        }
        var slide=new DoubleAnimation(from,targetY,TimeSpan.FromMilliseconds(wantCollapse?180:160)){
            EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop
        };
        if(!wantCollapse)slide.Completed+=(s,e)=>{if(!peekCollapsed)button.ClipToBounds=false;};
        portraitPeek.BeginAnimation(TranslateTransform.YProperty,slide);
    }
    Border BuildWorkingBadge(){
        workingBadgeDots=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        string[] hexes=new[]{"#2B6EF3","#5B90FF","#8BB9FE"};
        for(int i=0;i<hexes.Length;i++){
            workingBadgeDots.Children.Add(new System.Windows.Shapes.Ellipse{
                Width=4.5,Height=4.5,Fill=ColorOf(hexes[i]),Margin=new Thickness(i==0?0:2.5,0,0,0)
            });
        }
        workingBadgeLabel=new TextBlock{
            FontSize=9.5,FontWeight=FontWeights.Bold,Foreground=BadgeNormalInk,
            VerticalAlignment=VerticalAlignment.Center,Margin=BadgeLabelDotMargin,
            Visibility=Visibility.Collapsed
        };
        var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        row.Children.Add(workingBadgeDots);
        row.Children.Add(workingBadgeLabel);
        var badge=new Border{
            Background=BadgeNormalBg,BorderBrush=BadgeNormalBorder,BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(7),Padding=new Thickness(5.5,3,5.5,3),
            Cursor=System.Windows.Input.Cursors.Hand,ToolTip="查看并发任务 / 待批窗口",
            IsHitTestVisible=true,Visibility=Visibility.Collapsed,Child=row
        };
        badge.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;OpenSessionBoard();};
        return badge;
    }
    bool ShouldShowWorkingSpriteBadge(){
        return agentWorking && media.HasWorkingSprite && shown && !pressed && !dragging && !closedForSession;
    }
    void UpdateBadgeContent(){
        int mode=bgWaitingCount>0?2:(activeTurnCount>1?1:0);
        int count=mode==2?bgWaitingCount:(mode==1?activeTurnCount:0);
        bool visible=mode>0?shown:(breathMode==2 || ShouldShowWorkingSpriteBadge());
        var targetVis=visible?Visibility.Visible:Visibility.Collapsed;
        if(mode==badgeStateMode && count==badgeStateCount && visible==badgeStateVisible &&
           peekCollapsed==badgeStatePeekCollapsed && workingBadge.Visibility==targetVis)return;
        badgeStateMode=mode;
        badgeStateCount=count;
        badgeStateVisible=visible;
        badgeStatePeekCollapsed=peekCollapsed;
        if(mode==2){
            workingBadgeDots.Visibility=Visibility.Collapsed;
            workingBadgeLabel.Text="待批 "+count;
            workingBadgeLabel.Foreground=BadgeWarnInk;
            workingBadgeLabel.Margin=BadgeLabelZeroMargin;
            workingBadgeLabel.Visibility=Visibility.Visible;
            workingBadge.Background=BadgeWarnBg;
            workingBadge.BorderBrush=BadgeWarnBorder;
        }else if(mode==1){
            workingBadgeDots.Visibility=Visibility.Visible;
            workingBadgeLabel.Text=count+" 任务";
            workingBadgeLabel.Foreground=BadgeNormalInk;
            workingBadgeLabel.Margin=BadgeLabelDotMargin;
            workingBadgeLabel.Visibility=Visibility.Visible;
            workingBadge.Background=BadgeNormalBg;
            workingBadge.BorderBrush=BadgeNormalBorder;
        }else{
            workingBadgeDots.Visibility=Visibility.Visible;
            workingBadgeLabel.Visibility=Visibility.Collapsed;
            workingBadge.Background=BadgeNormalBg;
            workingBadge.BorderBrush=BadgeNormalBorder;
        }
        workingBadge.Visibility=targetVis;
        if(peekCollapsed)PositionMascotOverlays(placedZoom,MiniPeekHelper.ComputePeekOffsetY(true,button.Height));
    }
    async void OpenSessionBoard(){
        if(closedForSession || !shown)return;
        try{
            var currentHost=host;
            bool curWaiting=approvalPending;
            string curModel=currentModel;
            int turns=activeTurnCount;
            var snapshot=await Task.Run(()=>{
                try{return MultiSession.ScanWindows(currentHost,curWaiting,curModel,true);}
                catch(Exception){return new List<MultiSession.WindowEntry>();}
            });
            if(closedForSession || !shown)return;
            multiWindows=snapshot;
            bgWaitingCount=snapshot.Count(w=>!w.IsCurrent && w.WaitingApproval);
            UpdateBadgeContent();
            ShowBubbleNotice("多窗口状态",BalanceCard.BuildSessionBoard(turns,snapshot,hwnd=>{
                Collapse();
                MultiSession.ActivateWindow(hwnd);
            }),TimeSpan.FromSeconds(10));
        }catch(Exception ex){
            ErrorLog.Write("Widget.OpenSessionBoard",ex);
        }
    }
    public Widget():this(TurnUsage.BalanceChangedName,null,Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QuotaBuddy","appearance.txt"),new SoulSync()){}
    internal Widget(string signalName,Func<IntPtr,Quota.Balance> readQuota,string appearancePath=null,SoulSync soulSync=null,string turnFolder=null) {
        this.appearancePath=appearancePath;
        this.turnFolder=turnFolder??TurnUsage.Folder;
        hasActiveTurn=()=>TurnUsage.HasActiveTurn(this.turnFolder,DateTime.UtcNow,-1);
        this.soulSync=soulSync??SoulSync.CreateNoOp();
        string dataDir=appearancePath==null?null:Path.GetDirectoryName(appearancePath);
        layoutPath=dataDir==null?null:Path.Combine(dataDir,"layout.txt");
        alertsPath=dataDir==null?null:Path.Combine(dataDir,"alerts.txt");
        refillPath=dataDir==null?null:Path.Combine(dataDir,"refill-watch.txt");
        historyPath=dataDir==null?null:Path.Combine(dataDir,"history.jsonl");
        skinsDir=dataDir==null?null:Path.Combine(dataDir,"skins");
        accountSnapshotsPath=dataDir==null?null:Path.Combine(dataDir,AccountSnapshotStore.FileName);
        accountSnapshots=new AccountSnapshotStore(accountSnapshotsPath);
        refillMonitor=new RefillMonitor(refillPath);
        quotes=new QuoteBook(dataDir==null?null:Path.Combine(dataDir,"quotes.txt"));
        balanceChanged=new EventWaitHandle(false,EventResetMode.AutoReset,signalName);
        useBuiltInQuotaReader=readQuota==null;
        readAccountInfo=useBuiltInQuotaReader?(Func<IntPtr,Quota.AccountInfo>)(w=>Quota.ReadAccountInfoForWindow(w)):null;
        this.readQuota=readQuota??Quota.Read;
        Focusable=false;
        var assets=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\assets"));
        assetsDir=assets;
        logoPath=Path.Combine(assets,"logo.png");
        var sheet=new BitmapImage();
        sheet.BeginInit();sheet.CacheOption=BitmapCacheOption.OnLoad;
        sheet.UriSource=new Uri(Path.Combine(assets,"character-sheet.png"));sheet.EndInit();sheet.Freeze();
        RenderOptions.SetBitmapScalingMode(layout,BitmapScalingMode.HighQuality);
        var bubbleArt=new Grid{Width=224,Height=162};
        bubbleOutline=new Image{Source=BuildVectorBubble(),Stretch=Stretch.Fill};
        bubbleArt.Children.Add(bubbleOutline);
        bubbleContent=new Viewbox{Width=BalanceCard.ContentWidth,MaxHeight=83,VerticalAlignment=VerticalAlignment.Center,
            Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=message};
        textArea.Children.Add(bubbleContent);bubbleArt.Children.Add(textArea);
        bubble.RenderTransformOrigin=new Point(0.5,0.85);
        bubble.RenderTransform=bubbleScale;
        bubble.Children.Add(new Viewbox{Child=bubbleArt,Stretch=Stretch.Uniform});
        var portrait=ArtPart(sheet,assets,"character");
        media=new MascotMedia(assets,portrait);
        customSounds=new CustomSounds(dataDir==null?null:Path.Combine(dataDir,"sounds"));
        pointerSounds=new PointerSounds(media,audio.Enqueue,customSounds);
        portrait.RenderTransformOrigin=new Point(0.5,1);
        var transforms=new TransformGroup();
        transforms.Children.Add(portraitFacing);
        transforms.Children.Add(pressScale);
        transforms.Children.Add(breathScale);
        transforms.Children.Add(breathTranslate);
        transforms.Children.Add(breathRotate);
        transforms.Children.Add(twitchRotate);
        transforms.Children.Add(patrolEdgeRotate);
        transforms.Children.Add(patrolEdgeShift);
        transforms.Children.Add(portraitPeek);
        portrait.RenderTransform=transforms;
        portrait.CacheMode=new BitmapCache(2.0);
        zzzOverlay=BuildZzzOverlay(out zzzLetters,out zzzShifts);
        zzzOverlay.RenderTransform=zzzOverlayScale;
        blinkEndTimer.Tick+=(s,e)=>{blinkEndTimer.Stop();media.SetBlinking(false);};
        workingBadge=BuildWorkingBadge();
        workingBadge.RenderTransform=workingBadgeScale;
        miniQuotaPill=BuildMiniQuotaPill();
        button=new Button{Content=portrait,BorderThickness=new Thickness(0),Padding=new Thickness(0),
            Width=130,Height=128,VerticalAlignment=VerticalAlignment.Bottom,Focusable=false,
            Cursor=System.Windows.Input.Cursors.Hand,HorizontalAlignment=HorizontalAlignment.Right};
        var template=new ControlTemplate(typeof(Button));
        template.VisualTree=new FrameworkElementFactory(typeof(ContentPresenter));button.Template=template;
        System.Windows.Automation.AutomationProperties.SetName(button,"点击查询套餐余额");
        sizeMenu.Items.Add(CreateZoomMenuItem());
        foreach(string name in new string[]{null,"Gemini","Helium","Hydrogen","Neon","Carbon","Argon","Roll"}){
            object header=name??"跟随模型";
            string tip=null;
            if(name=="Argon"){
                header=BuildTaggedMenuHeader("Argon","官方已下架");
                tip="官方已下架该模型，仅保留角色形象供手动固定";
            }else if(name=="Helium"){
                tip="氦基米 · 氦辉桃 / 日冕桃金";
            }else if(name=="Roll"){
                header=BuildTaggedMenuHeader("Roll","炫彩随机");
                tip="每次点击随机切换一只炫彩哈基米（不连续重复，自动扫描 assets/chroma/）";
            }
            var item=new MenuItem{Header=header,Tag=name,ToolTip=tip,IsCheckable=true,IsChecked=name==null,
                Icon=BuildAppearanceIcon(assets,sheet,name)};
            if(name=="Roll")item.Click+=(s,e)=>RollChromaAppearance();
            else item.Click+=(s,e)=>ChooseAppearance(name);
            appearanceMenu.Items.Add(item);
        }
        builtInAppearanceCount=appearanceMenu.Items.Count;
        sizeMenu.Items.Add(appearanceMenu);
        goodGirlFormItem.Click+=(s,e)=>SwitchForm(false);
        crawlerFormItem.Click+=(s,e)=>SwitchForm(true);
        formMenu.Items.Add(goodGirlFormItem);
        formMenu.Items.Add(crawlerFormItem);
        sizeMenu.Items.Add(formMenu);
        miniPeekItem.Click+=(s,e)=>{
            alerts.MiniPeek=!alerts.MiniPeek;
            miniPeekItem.IsChecked=alerts.MiniPeek;
            alerts.Save(alertsPath);
            RefreshMiniPeek();
        };
        sizeMenu.Items.Add(miniPeekItem);
        miniQuotaItem.Click+=(s,e)=>{
            alerts.MiniQuotaPill=!alerts.MiniQuotaPill;
            miniQuotaItem.IsChecked=alerts.MiniQuotaPill;
            alerts.Save(alertsPath);
            RefreshMiniPeek();
            if(alerts.MiniQuotaPill && latestQuotaGroups==null && shown && !expanded)ReadBalance();
        };
        sizeMenu.Items.Add(miniQuotaItem);
        Action syncPatrolSpeedChecks=()=>{
            patrolPauseItem.IsChecked=patrolPaused;
            foreach(var entry in patrolSpeedMenu.Items){
                var mi=entry as MenuItem;
                if(mi==null || ReferenceEquals(mi,patrolPauseItem))continue;
                mi.IsChecked=!patrolPaused && mi.Tag is double && Math.Abs((double)mi.Tag-patrolSpeedMultiplier)<0.01;
            }
        };
        patrolPauseItem.Click+=(s,e)=>{
            patrolPaused=!patrolPaused;
            lastPatrolElapsed=lifetime.Elapsed;
            syncPatrolSpeedChecks();
        };
        patrolSpeedMenu.Items.Add(patrolPauseItem);
        patrolSpeedMenu.Items.Add(new Separator());
        foreach(var sp in new[]{Tuple.Create("慢",0.6),Tuple.Create("中",1.0),Tuple.Create("快",1.6)}){
            var speedVal=sp.Item2;
            var spItem=new MenuItem{Header=sp.Item1,Tag=speedVal,IsCheckable=true,IsChecked=Math.Abs(speedVal-1.0)<0.01};
            spItem.Click+=(s,e)=>{
                patrolPaused=false;
                patrolSpeedMultiplier=speedVal;
                lastPatrolElapsed=lifetime.Elapsed;
                syncPatrolSpeedChecks();
            };
            patrolSpeedMenu.Items.Add(spItem);
        }
        sizeMenu.Items.Add(patrolSpeedMenu);
        patrolLoopItem.Click+=(s,e)=>{
            alerts.PatrolLoop=!alerts.PatrolLoop;
            alerts.Save(alertsPath);
            if(alerts.PatrolLoop && patrolPaused){
                patrolPaused=false;
                lastPatrolElapsed=lifetime.Elapsed;
                syncPatrolSpeedChecks();
            }
            SyncPatrolEdgeChecks();
        };
        patrolEdgeMenu.Items.Add(patrolLoopItem);
        patrolEdgeMenu.Items.Add(new Separator());
        foreach(var ed in new[]{Tuple.Create("底边","Bottom"),Tuple.Create("顶边","Top"),Tuple.Create("左边","Left"),Tuple.Create("右边","Right")}){
            var edgeName=ed.Item2;
            var edItem=new MenuItem{Header=ed.Item1,Tag=edgeName,IsCheckable=true,IsChecked=string.Equals(dock.EdgeName,edgeName,StringComparison.OrdinalIgnoreCase)};
            edItem.Click+=(s,e)=>SetDockEdge(edgeName);
            patrolEdgeMenu.Items.Add(edItem);
        }
        sizeMenu.Items.Add(patrolEdgeMenu);
        sizeMenu.Items.Add(new Separator());
        var openUsage=new MenuItem{Header="用量账本与趋势"};
        openUsage.Click+=(s,e)=>OpenUsageWindow();
        sizeMenu.Items.Add(openUsage);
        var manageQuotes=new MenuItem{Header="管理自动语录"};
        manageQuotes.Click+=(s,e)=>OpenQuoteEditor();
        sizeMenu.Items.Add(manageQuotes);
        var manageSounds=new MenuItem{Header="自定义音效"};
        manageSounds.Click+=(s,e)=>OpenSoundEditor();
        sizeMenu.Items.Add(manageSounds);
        var openSettings=new MenuItem{Header="挂件设置"};
        openSettings.Click+=(s,e)=>OpenSettingsWindow();
        sizeMenu.Items.Add(openSettings);
        sizeMenu.Items.Add(new Separator());
        var closeItem=new MenuItem{Header="关闭猫猫"};
        if(!SystemParameters.HighContrast)closeItem.SetResourceReference(Control.ForegroundProperty,"MenuCloseInk");
        closeItem.Click+=(s,e)=>CloseForSession();
        sizeMenu.Items.Add(closeItem);
        ConfigureMenu();
        button.ContextMenu=sizeMenu;
        button.PreviewMouseLeftButtonDown+=Press;
        button.PreviewMouseMove+=Move;
        button.PreviewMouseLeftButtonUp+=Release;
        button.LostMouseCapture+=(s,e)=>CancelPressState();
        button.Click+=(s,e)=>ClickMascot();
        button.MouseEnter+=(s,e)=>{
            peekRetractTimer.Stop();
            peekHovered=true;
            RefreshMiniPeek();
            if(shown && !expanded)ReadBalance();
        };
        button.MouseLeave+=OnPeekLeave;
        miniQuotaPill.MouseLeave+=OnPeekLeave;
        peekRetractTimer.Tick+=(s,e)=>{
            peekRetractTimer.Stop();
            peekHovered=button.IsMouseOver || miniQuotaPill.IsMouseOver;
            RefreshMiniPeek();
        };
        bubble.MouseLeftButtonUp+=(s,e)=>{
            if(retry){Query();return;}
            if(!expanded || approvalBubble)return;
            if(balanceBubble){
                NoteActivity(false);
                QuoteItem picked=null;
                try{picked=quotes.PickItem(currentModel,pinnedName);}catch(IOException){}catch(UnauthorizedAccessException){}
                if(picked!=null){
                    ShowQuote(picked);
                    return;
                }
            }
            Collapse();
        };
        bubbleIdle.Tick+=(s,e)=>{
            if(expanded && bubble.IsMouseOver){
                ArmBubbleIdleCore(TimeSpan.FromSeconds(1),true);
                return;
            }
            var remaining=idleDeadline-lifetime.Elapsed;
            if(remaining<=TimeSpan.Zero)Collapse();
            else ArmBubbleIdleCore(remaining,true);
        };
        foreach(UIElement area in new UIElement[]{this,sizeMenu}){
            area.PreviewMouseMove+=(s,e)=>ResetBubbleIdle();
            area.PreviewMouseDown+=(s,e)=>ResetBubbleIdle();
            area.PreviewMouseUp+=(s,e)=>ResetBubbleIdle();
            area.PreviewMouseWheel+=(s,e)=>ResetBubbleIdle();
            area.PreviewKeyDown+=(s,e)=>ResetBubbleIdle();
        }
        Panel.SetZIndex(bubble,1);Panel.SetZIndex(zzzOverlay,2);Panel.SetZIndex(workingBadge,3);
        Panel.SetZIndex(miniQuotaPill,4);
        layout.Children.Add(button);layout.Children.Add(bubble);layout.Children.Add(zzzOverlay);layout.Children.Add(workingBadge);
        layout.Children.Add(miniQuotaPill);Child=layout;
        sizeMenu.Closed+=(s,e)=>{SaveLayout();RefreshMiniPeek();};
        turnCompleteDebounce.Tick+=(s,e)=>OnTurnCompleteDebounceTick();
        tick.Interval=TimeSpan.FromMilliseconds(220);tick.Tick+=(s,e)=>Follow();tick.Start();
    }
    void SubscribeEnvironmentEvents(){
        if(envSubscribed)return;
        try{
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=OnEnvironmentChanged;
            Microsoft.Win32.SystemEvents.PowerModeChanged+=OnPowerModeChanged;
            Microsoft.Win32.SystemEvents.SessionSwitch+=OnSessionSwitch;
            envSubscribed=true;
        }catch(Exception){}
    }
    void UnsubscribeEnvironmentEvents(){
        if(!envSubscribed)return;
        envSubscribed=false;
        try{
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=OnEnvironmentChanged;
            Microsoft.Win32.SystemEvents.PowerModeChanged-=OnPowerModeChanged;
            Microsoft.Win32.SystemEvents.SessionSwitch-=OnSessionSwitch;
        }catch(Exception){}
    }
    void OnEnvironmentChanged(object sender,EventArgs e){reattachNeeded=true;}
    void OnPowerModeChanged(object sender,Microsoft.Win32.PowerModeChangedEventArgs e){
        if(e.Mode==Microsoft.Win32.PowerModes.Suspend){
            sessionPaused=true;
            return;
        }
        if(e.Mode!=Microsoft.Win32.PowerModes.Resume)return;
        sessionPaused=false;
        reattachNeeded=true;
        wakeInvalidationNeeded=true;
        audio.InvalidateDevice();
    }
    void OnSessionSwitch(object sender,Microsoft.Win32.SessionSwitchEventArgs e){
        if(e.Reason==Microsoft.Win32.SessionSwitchReason.SessionLock){
            sessionPaused=true;
            return;
        }
        if(e.Reason!=Microsoft.Win32.SessionSwitchReason.SessionUnlock)return;
        sessionPaused=false;
        reattachNeeded=true;
        wakeInvalidationNeeded=true;
        audio.InvalidateDevice();
    }
    void CancelPressState(){
        media.SetPressed(false);
        pointerSounds.Cancel();
        if(pressed)AnimatePortrait(null);
        pressed=false;dragging=false;
        UpdateBreathingVisual();
        RefreshMiniPeek();
    }
    static bool IsPrimaryButtonDown(){
        int vk=GetSystemMetrics(23)!=0?0x02:0x01; // SM_SWAPBUTTON: VK_RBUTTON vs VK_LBUTTON
        return (GetAsyncKeyState(vk)&0x8000)!=0;
    }
    static bool HasVisibleSiblingAbove(IntPtr hwnd){
        int steps=0;
        for(IntPtr prev=GetWindow(hwnd,3);prev!=IntPtr.Zero && steps<64;prev=GetWindow(prev,3),steps++){
            if(IsWindowVisible(prev))return true;
        }
        return false;
    }
    IntPtr WndProcHook(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam,ref bool handled) {
        if(msg==WmDpiChanged || msg==WmDpiChangedAfterParent){
            reattachNeeded=true;
            return IntPtr.Zero;
        }
        if(msg==0x0021){ // WM_MOUSEACTIVATE
            // A click on an inactive host should activate it like a click on the frame.
            handled=true;return new IntPtr(GetForegroundWindow()==wParam?3:1);
        }
        if(msg==0x0084 && surface!=null && !surface.IsDisposed){ // WM_NCHITTEST
            var pt=new POINT{
                X=unchecked((short)((long)lParam & 0xFFFF)),
                Y=unchecked((short)(((long)lParam >> 16) & 0xFFFF))
            };
            if(ScreenToClient(hwnd,ref pt)){
                var ct=surface.CompositionTarget;
                var scale=(ct!=null && ct.TransformToDevice.M11>0 && ct.TransformToDevice.M22>0)
                    ?ct.TransformToDevice
                    :(placedScale.M11>0 && placedScale.M22>0?placedScale:Matrix.Identity);
                if(ShouldHitTestTransparent(new Point(pt.X/scale.M11,pt.Y/scale.M22))){
                    handled=true;return new IntPtr(-1); // HTTRANSPARENT
                }
            }
        }
        return IntPtr.Zero;
    }
    static Rect LayoutRect(FrameworkElement element,ScaleTransform scale=null){
        double x=Canvas.GetLeft(element),y=Canvas.GetTop(element);
        double w=double.IsNaN(element.Width)?element.DesiredSize.Width:element.Width;
        double h=double.IsNaN(element.Height)?element.DesiredSize.Height:element.Height;
        return new Rect(double.IsNaN(x)?0:x,double.IsNaN(y)?0:y,
            scale==null?w:w*scale.ScaleX,scale==null?h:h*scale.ScaleY);
    }
    internal bool ShouldHitTestTransparent(Point ptInLayout){
        if(pressed || dragging || sizeMenu.IsOpen)return false;
        if(bubble.Visibility==Visibility.Visible && LayoutRect(bubble).Contains(ptInLayout))return false;
        if(workingBadge.Visibility==Visibility.Visible && LayoutRect(workingBadge,workingBadgeScale).Contains(ptInLayout))return false;
        if(miniQuotaPill.Visibility==Visibility.Visible && LayoutRect(miniQuotaPill).Contains(ptInLayout))return false;
        var rect=LayoutRect(button);
        if(!rect.Contains(ptInLayout))return true;
        var ptInButton=new Point(ptInLayout.X-rect.X,ptInLayout.Y-rect.Y-portraitPeek.Y);
        if(ptInButton.Y<0 || ptInButton.Y>=button.Height)return true;
        return !media.HitTestPortrait(ptInButton,rect.Size,portraitFacing.ScaleX,patrolEdgeRotate.Angle);
    }
    // Pure WPF vector thought bubble matching bubble.clip's exact 224x162 design space
    // so all zoom levels, DPIs and left-dock rotations stay razor-sharp.
    static DrawingImage BuildVectorBubble(){
        var group=new DrawingGroup();
        group.ClipGeometry=new RectangleGeometry(new Rect(0,0,224,162));
        var outline=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E2452"));outline.Freeze();
        var fill=new LinearGradientBrush(Colors.White,(Color)ColorConverter.ConvertFromString("#F7F9FF"),new Point(0,0),new Point(0,1));fill.Freeze();
        var sheen=new SolidColorBrush(Color.FromArgb(145,255,255,255));sheen.Freeze();
        var dotFill=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FDFEFF"));dotFill.Freeze();
        var mainPen=new Pen(outline,4.4){LineJoin=PenLineJoin.Round};mainPen.Freeze();
        var midPen=new Pen(outline,3.4){LineJoin=PenLineJoin.Round};midPen.Freeze();
        var smallPen=new Pen(outline,2.8){LineJoin=PenLineJoin.Round};smallPen.Freeze();

        // Symmetric soft outer glow so TopLeft / Left transforms stay balanced in every orientation.
        var halo=new SolidColorBrush(Color.FromArgb(30,7,10,20));halo.Freeze();
        group.Children.Add(new GeometryDrawing(halo,null,new EllipseGeometry(new Point(112,60.5),110.2,59.4)));
        group.Children.Add(new GeometryDrawing(halo,null,new EllipseGeometry(new Point(83,134),14.0,8.6)));
        // Main oval (exact Fig[0] bounds 0..224 x 0..123.2)
        group.Children.Add(new GeometryDrawing(fill,mainPen,new EllipseGeometry(new Point(112,60.5),108.2,57.4)));
        group.Children.Add(new GeometryDrawing(sheen,null,new EllipseGeometry(new Point(112,34),68,14)));
        // Trailing thought dots (exact Fig[1] & Fig[2] positions)
        group.Children.Add(new GeometryDrawing(dotFill,midPen,new EllipseGeometry(new Point(83,134),12.5,7.2)));
        group.Children.Add(new GeometryDrawing(dotFill,smallPen,new EllipseGeometry(new Point(109.2,154.5),8.4,5.2)));
        var image=new DrawingImage(group);image.Freeze();return image;
    }

    static StackPanel BuildTaggedMenuHeader(string title,string badgeText){
        var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        row.Children.Add(new TextBlock{Text=title,VerticalAlignment=VerticalAlignment.Center});
        var tagText=new TextBlock{Text=badgeText,FontSize=10.5,VerticalAlignment=VerticalAlignment.Center,Opacity=0.82};
        if(!SystemParameters.HighContrast)tagText.SetResourceReference(TextBlock.ForegroundProperty,"MenuMuted");
        var pill=new Border{
            CornerRadius=new CornerRadius(4),
            Padding=new Thickness(5,1,5,1),
            Margin=new Thickness(6,0,0,0),
            BorderThickness=new Thickness(1),
            VerticalAlignment=VerticalAlignment.Center,
            Child=tagText
        };
        if(!SystemParameters.HighContrast){
            pill.SetResourceReference(Border.BackgroundProperty,"MenuHover");
            pill.SetResourceReference(Border.BorderBrushProperty,"MenuOutline");
        }
        row.Children.Add(pill);
        return row;
    }

    static UIElement BuildAppearanceIcon(string assets,BitmapSource defaultSheet,string name){
        const double size=18;
        const double r=8.2;
        double c=size/2.0;
        var visual=new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.HighQuality);
        using(var dc=visual.RenderOpen()){
            dc.PushClip(new RectangleGeometry(new Rect(0,0,size,size)));
            if(name==null){
                var bg=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#333B52"));bg.Freeze();
                var ring=new Pen(new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8BB9FE")),1.2);ring.Freeze();
                dc.DrawEllipse(bg,ring,new Point(c,c),r,r);
                var star=new StreamGeometry();
                using(var ctx=star.Open()){
                    double sr=4.5,k=0.25;
                    ctx.BeginFigure(new Point(c,c-sr),true,true);
                    ctx.QuadraticBezierTo(new Point(c+sr*k,c-sr*k),new Point(c+sr,c),true,true);
                    ctx.QuadraticBezierTo(new Point(c+sr*k,c+sr*k),new Point(c,c+sr),true,true);
                    ctx.QuadraticBezierTo(new Point(c-sr*k,c+sr*k),new Point(c-sr,c),true,true);
                    ctx.QuadraticBezierTo(new Point(c-sr*k,c-sr*k),new Point(c,c-sr),true,true);
                }
                star.Freeze();
                var starBrush=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#A8C7FA"));starBrush.Freeze();
                dc.DrawGeometry(starBrush,null,star);
            }else if(name=="Roll"){
                var prism=new LinearGradientBrush(new GradientStopCollection{
                    new GradientStop((Color)ColorConverter.ConvertFromString("#5CE1E6"),0.0),
                    new GradientStop((Color)ColorConverter.ConvertFromString("#B084FF"),0.38),
                    new GradientStop((Color)ColorConverter.ConvertFromString("#FF66B3"),0.72),
                    new GradientStop((Color)ColorConverter.ConvertFromString("#FFBA52"),1.0)
                },new Point(0,0),new Point(1,1));prism.Freeze();
                var ring=new Pen(new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFD480")),1.2);ring.Freeze();
                dc.DrawEllipse(prism,ring,new Point(c,c),r,r);
                var star=new StreamGeometry();
                using(var ctx=star.Open()){
                    double sr=4.6,k=0.24;
                    ctx.BeginFigure(new Point(c,c-sr),true,true);
                    ctx.QuadraticBezierTo(new Point(c+sr*k,c-sr*k),new Point(c+sr,c),true,true);
                    ctx.QuadraticBezierTo(new Point(c+sr*k,c+sr*k),new Point(c,c+sr),true,true);
                    ctx.QuadraticBezierTo(new Point(c-sr*k,c+sr*k),new Point(c-sr,c),true,true);
                    ctx.QuadraticBezierTo(new Point(c-sr*k,c-sr*k),new Point(c,c-sr),true,true);
                }
                star.Freeze();
                dc.DrawGeometry(Brushes.White,null,star);
            }else{
                string file=name=="Gemini"?null:(name.ToLowerInvariant()+".png");
                string bgHex=name=="Gemini"?"#E6F1FF":name=="Neon"?"#EEF0FF":name=="Helium"?"#FFF0F6":name=="Hydrogen"?"#FFFBE4":name=="Carbon"?"#EEEEF8":"#F1E7FF";
                string ringHex=name=="Gemini"?"#5AA9FF":name=="Neon"?"#FFBA52":name=="Helium"?"#FF9EC2":name=="Hydrogen"?"#FFB84D":name=="Carbon"?"#9DA3C8":"#9D6BFF";
                BitmapSource src=defaultSheet;
                bool centeredPortrait=name=="Neon" || name=="Helium";
                if(file!=null){
                    try{
                        string path=Path.Combine(assets,file);
                        if(File.Exists(path)){
                            var thumb=new BitmapImage();
                            thumb.BeginInit();
                            thumb.CacheOption=BitmapCacheOption.OnLoad;
                            thumb.DecodePixelWidth=128;
                            thumb.UriSource=new Uri(path);
                            thumb.EndInit();
                            thumb.Freeze();
                            src=thumb;
                        }
                    }catch(Exception){}
                }
                var bg=new SolidColorBrush((Color)ColorConverter.ConvertFromString(bgHex));bg.Freeze();
                dc.DrawEllipse(bg,null,new Point(c,c),r,r);
                if(src!=null){
                    dc.PushClip(new EllipseGeometry(new Point(c,c),r-0.4,r-0.4));
                    if(centeredPortrait){
                        double drawW=r*4.15;
                        double drawH=src.PixelWidth>0?drawW*src.PixelHeight/src.PixelWidth:drawW;
                        double anchorX=name=="Neon"?0.568:0.525;
                        double anchorY=name=="Neon"?0.600:0.595;
                        double fx=c-drawW*anchorX,fy=c-drawH*anchorY;
                        dc.DrawImage(src,new Rect(fx,fy,drawW,drawH));
                    }else{
                        double scale=(r*2.45)/560.0;
                        double fx=c-865.0*scale,fy=c-825.0*scale;
                        double drawW=1254.0*scale;
                        double drawH=src.PixelWidth>0?drawW*src.PixelHeight/src.PixelWidth:drawW;
                        dc.DrawImage(src,new Rect(fx,fy,drawW,drawH));
                    }
                    dc.Pop();
                }
                var ring=new Pen(new SolidColorBrush((Color)ColorConverter.ConvertFromString(ringHex)),1.3);ring.Freeze();
                dc.DrawEllipse(null,ring,new Point(c,c),r,r);
            }
            dc.Pop();
        }
        // Rasterize once at 36x36 (200% DPI) so the full 1254x1254 source PNGs are immediately eligible for GC.
        return RenderMenuIcon(visual);
    }
    static Pen CreateFrozenPen(string hex,double thickness){
        var pen=new Pen(ColorOf(hex),thickness);
        pen.Freeze();
        return pen;
    }
    static Geometry CreateFrozenGeometry(string pathData){
        var geo=Geometry.Parse(pathData);
        geo.Freeze();
        return geo;
    }
    static readonly SolidColorBrush OpenSkinsBg=ColorOf("#E6F1FF");
    static readonly Pen OpenSkinsRing=CreateFrozenPen("#5AA9FF",1.2);
    static readonly SolidColorBrush OpenSkinsFolderBack=ColorOf("#2365C8");
    static readonly SolidColorBrush OpenSkinsFolderFront=ColorOf("#579DF5");
    static readonly Geometry OpenSkinsFolderGeo=CreateFrozenGeometry("M3.7,5 L7.7,5 9,6.4 14.3,6.4 14.3,12.8 3.7,12.8 Z");
    static Image BuildOpenSkinsIcon(){
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()){
            dc.DrawEllipse(OpenSkinsBg,OpenSkinsRing,new Point(9,9),8.2,8.2);
            dc.DrawGeometry(OpenSkinsFolderBack,null,OpenSkinsFolderGeo);
            dc.DrawRoundedRectangle(OpenSkinsFolderFront,null,new Rect(3.7,7.8,10.6,5),0.8,0.8);
        }
        return RenderMenuIcon(visual);
    }
    static Image RenderMenuIcon(DrawingVisual visual){
        var rtb=new RenderTargetBitmap(36,36,192,192,PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        return MenuIcon(rtb);
    }
    static Image MenuIcon(BitmapSource bitmap){
        var icon=new Image{Source=bitmap,Width=18,Height=18,Stretch=Stretch.Uniform};
        RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);
        return icon;
    }
    internal void RebuildCustomSkinMenuItems(){
        bool changed=media.ReloadCustomSkins(skinsDir);
        bool hasPopulated=appearanceMenu.Items.Count>builtInAppearanceCount &&
            Equals(((MenuItem)appearanceMenu.Items[appearanceMenu.Items.Count-1]).Tag,"__open_skins__");
        if(!changed && hasPopulated)return;
        // Avoid invalidating an opening WPF submenu when only the folder action is present.
        if(media.CustomSkinList.Count==0 && appearanceMenu.Items.Count==builtInAppearanceCount+1 &&
           Equals(((MenuItem)appearanceMenu.Items[builtInAppearanceCount]).Tag,"__open_skins__"))return;
        while(appearanceMenu.Items.Count>builtInAppearanceCount)
            appearanceMenu.Items.RemoveAt(appearanceMenu.Items.Count-1);
        var itemStyle=sizeMenu.Resources!=null?sizeMenu.Resources["WidgetItem"] as Style:null;
        foreach(var skin in media.CustomSkinList){
            var avatar=media.GetCustomSkinAvatar(skin.Key);
            if(avatar==null)continue; // Removed or replaced while scanning.
            var item=new MenuItem{
                Header=BuildTaggedMenuHeader(skin.DisplayName,"自定义"),Tag=skin.Key,ToolTip=skin.IdlePath,
                IsCheckable=true,IsChecked=string.Equals(pinnedName,skin.Key,StringComparison.OrdinalIgnoreCase),
                Icon=MenuIcon(avatar),Style=itemStyle
            };
            item.Click+=(s,e)=>ChooseAppearance(skin.Key);
            appearanceMenu.Items.Add(item);
        }
        var open=new MenuItem{
            Header="自定义皮肤目录…",Tag="__open_skins__",IsCheckable=false,Style=itemStyle,
            ToolTip="将静态 PNG 放入此目录即可免编译热加载（支持 <名称>.pressed.png 双帧）",
            Icon=BuildOpenSkinsIcon()
        };
        open.Click+=(s,e)=>OpenCustomSkinsFolder();
        appearanceMenu.Items.Add(open);
        if(pinnedName!=null && pinnedName.StartsWith(MascotMedia.CustomSkinPrefix,StringComparison.OrdinalIgnoreCase))
            media.Select(currentModel,pinnedName);
    }
    void OpenCustomSkinsFolder(){
        if(skinsDir==null)return;
        try{
            Directory.CreateDirectory(skinsDir);
            Process.Start("explorer.exe",skinsDir);
        }catch(Exception){ShowNotice("无法打开自定义皮肤目录。");}
    }

    // Both pieces sample the same original artwork. WPF clips the outside background
    // and the thought bubble separately so hiding the bubble leaves the portrait intact.
    static Image ArtPart(BitmapSource sheet,string assets,string piece) {
        return new Image{Source=MascotMedia.ClipSheet(sheet,Path.Combine(assets,piece+".clip")),Stretch=Stretch.Fill};
    }
    // Called on the widget dispatcher by the host model-selection integration.
    internal void SetSelectedModel(string modelId) {
        Dispatcher.VerifyAccess();
        currentModel=modelId;
        soulSync.RequestSync(currentModel,alerts.SyncSoulPersona);
        var portrait=button.Content as Image;
        var before=portrait==null?null:portrait.Source;
        media.Select(currentModel,pinnedName);
        if(latestQuotaGroups!=null)media.SetLowWeekly(IsWeeklyQuotaLow(latestQuotaGroups));
        if(shown && !pressed && portrait!=null && !ReferenceEquals(before,portrait.Source))ReboundPortrait();
    }
    void ApplyAppearance(string name){
        pinnedName=name;
        bool isChroma=name!=null && name.StartsWith(MascotMedia.ChromaPrefix,StringComparison.OrdinalIgnoreCase);
        currentChromaFile=isChroma?Path.GetFileName(name.Substring(MascotMedia.ChromaPrefix.Length).Trim()):null;
        string checkTag=isChroma?"Roll":name;
        foreach(MenuItem item in appearanceMenu.Items)
            if(item.IsCheckable)item.IsChecked=string.Equals(item.Tag as string,checkTag,StringComparison.OrdinalIgnoreCase);
        media.Select(currentModel,pinnedName);
    }
    void RollChromaAppearance(){
        string next=media.RollChromaSkin(currentChromaFile);
        if(string.IsNullOrWhiteSpace(next)){
            if(shown)ShowNotice("未在 assets/chroma/ 找到炫彩素材。");
            return;
        }
        var portrait=button.Content as Image;
        var before=portrait==null?null:portrait.Source;
        ChooseAppearance(MascotMedia.ChromaPrefix+next);
        if(shown && !pressed && portrait!=null && !ReferenceEquals(before,portrait.Source))ReboundPortrait();
        if(shown && !approvalBubble && !usageBubble){
            ShowBubbleNotice("Roll · "+MascotMedia.FormatChromaDisplayName(next),null,TimeSpan.FromMilliseconds(2600));
            quoteBubble=true;message.FontSize=18;message.FontWeight=FontWeights.SemiBold;
        }
    }
    void LoadAppearance(){
        RebuildCustomSkinMenuItems();
        string name=null;
        savedAppearance=null;
        try{
            if(appearancePath!=null){
                string stored=File.ReadAllText(appearancePath).Trim();
                if(stored.StartsWith(MascotMedia.ChromaPrefix,StringComparison.OrdinalIgnoreCase)){
                    string file=Path.GetFileName(stored.Substring(MascotMedia.ChromaPrefix.Length).Trim());
                    if(media.HasChromaFile(file))name=MascotMedia.ChromaPrefix+file;
                }else{
                    foreach(MenuItem item in appearanceMenu.Items){
                        string tag=item.Tag as string;
                        if(item.IsCheckable && tag!="Roll" && string.Equals(tag,stored,StringComparison.OrdinalIgnoreCase)){
                            name=tag;
                            break;
                        }
                    }
                }
                savedAppearance=stored;
            }
        }catch(FileNotFoundException){savedAppearance="auto";}
        catch(DirectoryNotFoundException){savedAppearance="auto";}
        catch(IOException){}catch(UnauthorizedAccessException){}
        ApplyAppearance(name);
    }
    void ChooseAppearance(string name){
        ApplyAppearance(name);
        string setting=name??"auto";
        if(appearancePath==null || savedAppearance==setting)return;
        string temporary=appearancePath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(appearancePath));
            try{
                File.WriteAllText(temporary,setting);
                if(File.Exists(appearancePath))File.Replace(temporary,appearancePath,null);
                else File.Move(temporary,appearancePath);
                savedAppearance=setting;
            }finally{if(File.Exists(temporary))File.Delete(temporary);}
        }catch(IOException){ShowNotice("形象已切换，本次选择未能保存。");}
        catch(UnauthorizedAccessException){ShowNotice("形象已切换，本次选择未能保存。");}
    }
    string FormatLayout(){
        int zoom=(int)Math.Round(zoomSlider.Value);
        string edge=(alerts.CrawlerMode || media.IsPatrolSkin)?goodGirlEdge:dock.EdgeName;
        double frac=(alerts.CrawlerMode || media.IsPatrolSkin)?goodGirlFraction:dock.Fraction;
        return string.Format(System.Globalization.CultureInfo.InvariantCulture,"zoom={0}\nedge={1}\nfraction={2:R}",
            zoom,edge,frac);
    }
    void LoadLayout(){
        savedLayout=null;
        loadingLayout=true;
        try{
            if(layoutPath!=null && File.Exists(layoutPath)){
                string edgeName=null;
                double fraction=1.0;
                bool hasFraction=false;
                foreach(string raw in File.ReadAllLines(layoutPath)){
                    int eq=raw.IndexOf('=');
                    if(eq<=0)continue;
                    string key=raw.Substring(0,eq).Trim();
                    string val=raw.Substring(eq+1).Trim();
                    int z;
                    double f;
                    if(key.Equals("zoom",StringComparison.OrdinalIgnoreCase) && int.TryParse(val,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out z)){
                        z=Math.Min(200,Math.Max(50,z));
                        z=(int)(Math.Round(z/5.0)*5);
                        zoomSlider.Value=z;
                    }else if(key.Equals("edge",StringComparison.OrdinalIgnoreCase)){
                        edgeName=val;
                    }else if(key.Equals("fraction",StringComparison.OrdinalIgnoreCase) && double.TryParse(val,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out f)){
                        fraction=f;hasFraction=true;
                    }
                }
                if(edgeName!=null && hasFraction && dock.Restore(edgeName,fraction)){
                    goodGirlEdge=dock.EdgeName;
                    goodGirlFraction=dock.Fraction;
                    SetPortraitFacing(dock.IsLeft?-1:1);
                    placedZoom=0;
                }else{
                    goodGirlEdge=dock.EdgeName;
                    goodGirlFraction=dock.Fraction;
                }
            }else{
                goodGirlEdge=dock.EdgeName;
                goodGirlFraction=dock.Fraction;
            }
            savedLayout=FormatLayout();
        }catch(IOException){savedLayout=FormatLayout();}
        catch(UnauthorizedAccessException){savedLayout=FormatLayout();}
        finally{loadingLayout=false;}
    }
    void SaveLayout(){
        if(loadingLayout || layoutPath==null || (!leader && savedLayout==null))return;
        string setting=FormatLayout();
        if(savedLayout==setting)return;
        string temporary=layoutPath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(layoutPath));
            try{
                File.WriteAllText(temporary,setting);
                if(File.Exists(layoutPath))File.Replace(temporary,layoutPath,null);
                else File.Move(temporary,layoutPath);
                savedLayout=setting;
            }finally{if(File.Exists(temporary))File.Delete(temporary);}
        }catch(IOException){}
        catch(UnauthorizedAccessException){}
    }
    void ApplyModelSnapshot(string model,int revision){
        // A rebuilt or temporarily disabled selector gives no evidence of a switch.
        if(revision==modelRevision && !string.IsNullOrWhiteSpace(model))SetSelectedModel(model);
    }
    void ResetBubbleIdle(){
        if(!expanded)return;
        var minIdle=CurrentIdleTimeout;
        var span=currentBubbleTimeout>minIdle?currentBubbleTimeout:minIdle;
        if(bubbleIdle.IsEnabled)idleDeadline=lifetime.Elapsed+span;
        else ArmBubbleIdleCore(span,true);
    }
    void ArmBubbleIdle(TimeSpan remaining){
        ArmBubbleIdleCore(remaining,false);
    }
    void ArmBubbleIdleCore(TimeSpan remaining,bool keepTimeout){
        if(!keepTimeout)currentBubbleTimeout=remaining;
        idleDeadline=lifetime.Elapsed+remaining;
        bubbleIdle.Stop();bubbleIdle.Interval=remaining;bubbleIdle.Start();
    }
    void AnimateBubbleOpen(){
        bubble.RenderTransformOrigin=bubbleTail==EdgeDock.BubbleTail.Left?new Point(0.05,0.5)
            :(bubbleTail==EdgeDock.BubbleTail.TopLeft?new Point(0.25,0.12)
            :(bubbleTail==EdgeDock.BubbleTail.BottomLeft?new Point(0.25,0.88):new Point(0.5,0.88)));
        var ease=new BackEase{Amplitude=0.32,EasingMode=EasingMode.EaseOut};
        var pop=new DoubleAnimation(0.88,1.0,TimeSpan.FromMilliseconds(165)){EasingFunction=ease,FillBehavior=FillBehavior.Stop};
        bubbleScale.BeginAnimation(ScaleTransform.ScaleXProperty,pop);
        bubbleScale.BeginAnimation(ScaleTransform.ScaleYProperty,pop);
        bubble.BeginAnimation(OpacityProperty,new DoubleAnimation(0.0,1.0,TimeSpan.FromMilliseconds(125)){FillBehavior=FillBehavior.Stop});
    }
    void StopQuoteGif(){
        if(gifFrameTimer!=null){gifFrameTimer.Stop();gifFrameTimer=null;}
    }
    void Collapse(){
        bubbleIdle.Stop();
        StopQuoteGif();
        quoteDeadline=TimeSpan.Zero;
        if(quoteBubble){
            message.FontSize=14;message.FontWeight=FontWeights.Normal;
            quoteBubble=false;
        }
        bubbleScale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
        bubbleScale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
        bubble.BeginAnimation(OpacityProperty,null);
        bubble.Opacity=1.0;
        bubbleContent.Child=message;
        approvalBubble=false;usageBubble=false;balanceBubble=false;
        expanded=false;retry=false;generation++;
        message.Text=String.Empty;
        bubble.Visibility=Visibility.Collapsed;
        if(media.IsPatrolSkin && shown && placedReserveBubble && surface!=null && !surface.IsDisposed)Place(false);
        RefreshMiniPeek();
    }
    void ClickMascot(){
        NoteActivity(false);
        if(expanded){
            if(balanceBubble){
                QuoteItem picked=null;
                try{picked=quotes.PickItem(currentModel,pinnedName);}catch(IOException){}catch(UnauthorizedAccessException){}
                if(picked!=null){
                    ShowQuote(picked);
                    return;
                }
            }
            Collapse();
            return;
        }
        Query();
    }
    void OpenQuoteEditor(){
        sizeMenu.IsOpen=false;
        quoteDeadline=TimeSpan.Zero;
        if(quoteEditor!=null){quoteEditor.WindowState=WindowState.Normal;quoteEditor.Activate();return;}
        bool dark=RefreshMenuTheme();
        try{quoteEditor=new QuoteEditor(quotes,sizeMenu.Resources,dark,assetsDir,item=>{if(item!=null)ShowQuote(item);});}
        catch(IOException){ShowNotice("语录读取失败，请稍后重试。");return;}
        catch(UnauthorizedAccessException){ShowNotice("没有权限读取语录文件。");return;}
        quoteEditor.AttachOwnerAndClamp(host);
        quoteEditor.Closed+=(s,e)=>quoteEditor=null;
        quoteEditor.Show();
    }
    void ApplySoundVolume(int percent,bool save){
        int clamped=Math.Max(0,Math.Min(100,percent));
        alerts.SoundVolume=clamped;
        audio.SetVolume(clamped);
        DesktopAlert.GlobalVolumePercent=clamped;
        if(save)alerts.Save(alertsPath);
    }
    void OpenSoundEditor(){
        sizeMenu.IsOpen=false;quoteDeadline=TimeSpan.Zero;
        if(soundEditor!=null){soundEditor.WindowState=WindowState.Normal;soundEditor.Activate();return;}
        customSounds.Load();
        soundEditor=new SoundEditor(customSounds,sizeMenu.Resources,RefreshMenuTheme(),alerts.SoundVolume,v=>ApplySoundVolume(v,false),v=>ApplySoundVolume(v,true),media.DefaultPressSound,media.DefaultClickSound);
        soundEditor.AttachOwnerAndClamp(host);
        soundEditor.Closed+=(s,e)=>soundEditor=null;
        soundEditor.Show();
    }
    void OpenUsageWindow(){
        sizeMenu.IsOpen=false;quoteDeadline=TimeSpan.Zero;
        if(usageWindow!=null){RefreshMenuTheme();usageWindow.Reload(true);usageWindow.WindowState=WindowState.Normal;usageWindow.Activate();return;}
        usageWindow=new UsageWindow(historyPath,sizeMenu.Resources,RefreshMenuTheme(),accountSnapshotsPath);
        usageWindow.AttachOwnerAndClamp(host);
        usageWindow.Closed+=(s,e)=>usageWindow=null;
        usageWindow.Show();
    }
    void OpenSettingsWindow(){
        sizeMenu.IsOpen=false;quoteDeadline=TimeSpan.Zero;
        if(settingsWindow!=null){settingsWindow.WindowState=WindowState.Normal;settingsWindow.Activate();return;}
        bool prevShowAll=alerts.ShowAllModels;
        bool prevSoulSync=alerts.SyncSoulPersona;
        settingsWindow=new SettingsWindow(alerts,sizeMenu.Resources,RefreshMenuTheme(),save=>{
            bool showAllChanged=alerts.ShowAllModels!=prevShowAll;
            bool soulReenabled=!prevSoulSync && alerts.SyncSoulPersona;
            prevShowAll=alerts.ShowAllModels;
            prevSoulSync=alerts.SyncSoulPersona;
            ApplyAlertSettings(save,showAllChanged);
            if(!alerts.SyncSoulPersona)soulSync.RequestSync(currentModel,false);
            else if(soulReenabled){
                soulSync.ResetCache();
                soulSync.RequestSync(currentModel,true);
            }
        },TestRefillToast);
        settingsWindow.AttachOwnerAndClamp(host);
        settingsWindow.Closed+=(s,e)=>settingsWindow=null;
        settingsWindow.Show();
    }
    void ShowBubbleNotice(string text,BalanceCard card){
        ShowBubbleNotice(text,card,CurrentIdleTimeout);
    }
    void ShowBubbleNotice(string text,BalanceCard card,TimeSpan timeout,bool animate=true){
        NoteActivity(false);
        Collapse();expanded=true;
        RefreshMiniPeek();
        ArmBubbleIdle(timeout);
        bubble.Visibility=Visibility.Visible;message.Text=text;
        if(card!=null)bubbleContent.Child=card;
        if(media.IsPatrolSkin && shown && surface!=null && !surface.IsDisposed)Place(false);
        if(shown && animate)AnimateBubbleOpen();
    }
    void ShowNotice(string text){
        ShowBubbleNotice(text,BalanceCard.ForNotice(text));
    }
    QuoteContext CurrentQuoteContext(){
        string model=currentModel;
        if(!string.IsNullOrWhiteSpace(model)){
            model=MascotMedia.StripEffortSuffix(model);
        }else if(!string.IsNullOrWhiteSpace(pinnedName) && !pinnedName.StartsWith(MascotMedia.ChromaPrefix,StringComparison.OrdinalIgnoreCase)){
            model=pinnedName;
        }
        return new QuoteContext{
            ModelName=string.IsNullOrWhiteSpace(model)?"Gemini":model,
            FiveHourRemaining=lastFiveHourRem,
            WeeklyRemaining=lastWeeklyRem
        };
    }
    UIElement BuildQuoteImageVisual(string filePath,string caption){
        if(string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))return null;
        const long maxImageBytes=6L*1024*1024;
        const int maxStaticSide=8192;
        const long maxStaticPixels=32L*1024*1024;
        const int maxGifFrames=48;
        const int maxGifSide=1024;
        const long maxGifTotalPixels=16L*1024*1024;
        try{
            var fileInfo=new FileInfo(filePath);
            if(!fileInfo.Exists || fileInfo.Length<=0 || fileInfo.Length>maxImageBytes)return null;
            byte[] data=File.ReadAllBytes(filePath);
            BitmapSource initial=null;
            BitmapFrame[] gifFrames=null;
            if(string.Equals(Path.GetExtension(filePath),".gif",StringComparison.OrdinalIgnoreCase)){
                using(var ms=new MemoryStream(data,false)){
                    var dec=new GifBitmapDecoder(ms,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnDemand);
                    if(dec.Frames.Count>0){
                        int limit=Math.Min(dec.Frames.Count,maxGifFrames);
                        var accepted=new List<BitmapFrame>(limit);
                        long totalPixels=0;
                        for(int i=0;i<limit;i++){
                            var f=dec.Frames[i];
                            if(f.PixelWidth<=0 || f.PixelHeight<=0 || f.PixelWidth>maxGifSide || f.PixelHeight>maxGifSide)break;
                            long framePixels=(long)f.PixelWidth*f.PixelHeight;
                            if(accepted.Count>0 && totalPixels+framePixels>maxGifTotalPixels)break;
                            totalPixels+=framePixels;
                            // Materialize pixel data from OnDemand decoder before closing MemoryStream.
                            var copy=BitmapFrame.Create(new WriteableBitmap(f));
                            if(copy.CanFreeze)copy.Freeze();
                            accepted.Add(copy);
                        }
                        if(accepted.Count>0){
                            gifFrames=accepted.ToArray();
                            initial=gifFrames[0];
                        }
                    }
                }
            }else{
                int probeW=0,probeH=0;
                using(var probe=new MemoryStream(data,false)){
                    var dec=BitmapDecoder.Create(probe,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
                    if(dec.Frames.Count==0)return null;
                    probeW=dec.Frames[0].PixelWidth;
                    probeH=dec.Frames[0].PixelHeight;
                }
                if(probeW<=0 || probeH<=0 || probeW>maxStaticSide || probeH>maxStaticSide || (long)probeW*probeH>maxStaticPixels)
                    return null;
                using(var ms=new MemoryStream(data,false)){
                    var bmp=new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption=BitmapCacheOption.OnLoad;
                    if(probeW>640)bmp.DecodePixelWidth=320;
                    bmp.StreamSource=ms;
                    bmp.EndInit();
                    if(bmp.CanFreeze)bmp.Freeze();
                    initial=bmp;
                }
            }
            if(initial==null)return null;
            bool hasCaption=!string.IsNullOrWhiteSpace(caption);
            var img=new Image{
                Source=initial,
                MaxWidth=152,
                MaxHeight=hasCaption?60:78,
                Stretch=Stretch.Uniform,
                HorizontalAlignment=HorizontalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(img,BitmapScalingMode.HighQuality);
            if(gifFrames!=null && gifFrames.Length>1){
                int frameIndex=0;
                gifFrameTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(95)};
                gifFrameTimer.Tick+=(s,e)=>{
                    frameIndex=(frameIndex+1)%gifFrames.Length;
                    img.Source=gifFrames[frameIndex];
                };
                gifFrameTimer.Start();
            }
            var box=new StackPanel{
                Width=BalanceCard.ContentWidth,
                HorizontalAlignment=HorizontalAlignment.Center,
                VerticalAlignment=VerticalAlignment.Center
            };
            box.Children.Add(img);
            if(hasCaption){
                box.Children.Add(new TextBlock{
                    Text=caption,
                    FontFamily=BalanceCard.BubbleFont,
                    FontSize=11.5,
                    FontWeight=FontWeights.Bold,
                    Foreground=BalanceCard.Indigo,
                    TextAlignment=TextAlignment.Center,
                    TextTrimming=TextTrimming.CharacterEllipsis,
                    Margin=new Thickness(0,2,0,0)
                });
            }
            return box;
        }catch(Exception){return null;}
    }
    void ShowQuote(string line){
        ShowQuote(new QuoteItem{Text=line,Weight=10,Size=QuoteSize.Large});
    }
    void ShowQuote(QuoteItem item){
        if(item==null)return;
        string formatted=QuoteBook.FormatText(item.Text??"",CurrentQuoteContext());
        if(item.IsImage){
            string resolved=quotes.ResolveImagePath(item.Image,assetsDir);
            Collapse();
            var visual=BuildQuoteImageVisual(resolved,formatted);
            if(visual!=null){
                expanded=true;
                RefreshMiniPeek();
                ArmBubbleIdle(TimeSpan.FromSeconds(6.5));
                bubble.Visibility=Visibility.Visible;
                bubbleContent.Child=visual;
                quoteBubble=true;
                if(shown)AnimateBubbleOpen();
                return;
            }
            if(string.IsNullOrWhiteSpace(formatted))formatted="贴图跑丢啦喵…";
        }
        var weight=item.Size==QuoteSize.Small?FontWeights.SemiBold:FontWeights.Bold;
        double maxW=bubbleTail==EdgeDock.BubbleTail.Left?138.0:BalanceCard.ContentWidth;
        // Honor the user's configured QuoteItem preset size when it fits cleanly inside the oval.
        double preferred=item.FontSizePx;
        string wrapped;
        double fitted=BalanceCard.FitQuoteFontSize(formatted,preferred,11.5,maxW,83.0,weight,out wrapped);
        ShowBubbleNotice(wrapped,null);
        quoteBubble=true;
        message.FontSize=fitted;
        message.FontWeight=weight;
    }
    void ApplyAlertSettings(bool save,bool showAllChanged){
        ApplySoundVolume(alerts.SoundVolume,false);
        turnCompleteDebounce.Interval=TimeSpan.FromMilliseconds(Math.Max(1000,Math.Min(5000,alerts.TurnDebounceMs)));
        if(!alerts.MicroAnim)StopMicroAnimations();
        if(media.IsCrawlerMode!=alerts.CrawlerMode)ApplyCrawlerMode(false);
        else{SyncFormMenuChecks();SyncPatrolEdgeChecks();}
        miniPeekItem.IsChecked=alerts.MiniPeek;
        miniQuotaItem.IsChecked=alerts.MiniQuotaPill;
        if(shown && surface!=null && !surface.IsDisposed)Place(false);
        RefreshMiniPeek();
        if(alerts.MiniQuotaPill && latestQuotaGroups==null && shown && !expanded)ReadBalance();
        UpdateBreathingVisual();
        if(showAllChanged){
            balanceEpoch++;
            inFlight=null;
            nextRefillCheck=TimeSpan.Zero;
            if(balanceBubble)LoadBalance();
            else if(shown)ReadBalance();
        }
        if(save)alerts.Save(alertsPath);
    }
    void LoadAlerts(){
        alerts=AlertSettings.Load(alertsPath);
        ApplyAlertSettings(false,false);
        if(alerts.SyncSoulPersona && !string.IsNullOrWhiteSpace(currentModel))soulSync.RequestSync(currentModel,true);
    }
    void PlayCustomOrChime(SoundClip clip,ChimeKind fallbackKind){
        if(customSounds.Enabled && clip!=null && File.Exists(clip.Path)){
            DesktopAlert.PlayWavFile(clip.Path,fallbackKind);
        }else{
            DesktopAlert.PlayChime(fallbackKind);
        }
    }
    bool CanAlertTurnComplete {
        get { return leader && !closedForSession && !approvalPending && (alerts.TurnCompleteSound || alerts.TurnCompleteToast); }
    }
    void PlayTurnCompleteChimeOnce(){
        if(!CanAlertTurnComplete)return;
        var elapsed=lifetime.Elapsed;
        if(lastTurnChimeAt!=TimeSpan.MinValue && elapsed-lastTurnChimeAt<TimeSpan.FromSeconds(3))return;
        lastTurnChimeAt=elapsed;
        lastTurnAlertedUtc=DateTime.UtcNow;
        bool foreground=shown && host!=IntPtr.Zero && GetForegroundWindow()==host;
        bool hasCustomVoice=customSounds.Enabled && customSounds.TurnComplete!=null && File.Exists(customSounds.TurnComplete.Path);
        if(!foreground && alerts.TurnCompleteToast){
            DesktopAlert.ShowToastAsync("Hakimi Plugin · 任务已完成",
                "Antigravity 已完成本轮回答（点击返回窗口）",logoPath,hasCustomVoice || !alerts.TurnCompleteSound,"turn_done",ActivateHost,
                (!hasCustomVoice && alerts.TurnCompleteSound)?(Action)(()=>PlayCustomOrChime(customSounds.TurnComplete,ChimeKind.TurnComplete)):null);
            if(alerts.TurnCompleteSound && hasCustomVoice)PlayCustomOrChime(customSounds.TurnComplete,ChimeKind.TurnComplete);
        }else if(alerts.TurnCompleteSound){
            PlayCustomOrChime(customSounds.TurnComplete,ChimeKind.TurnComplete);
        }
    }
    bool ShouldAlertForNotice(DateTime noticeSettledUtc){
        return noticeSettledUtc==DateTime.MinValue || noticeSettledUtc>lastTurnAlertedUtc;
    }
    void AlertForNotice(DateTime settledUtc){
        if(!CanAlertTurnComplete || !ShouldAlertForNotice(settledUtc))return;
        // A final Stop is authoritative for this conversation even if a peer is still working.
        // Supersede both a queued idle timer and a disk probe already in flight.
        CancelPendingTurnCompleteAlert();
        alertedWhileWorking=agentWorking;
        PlayTurnCompleteChimeOnce();
        // A notice coalesced by the 3s cooldown must not replay on the next background scan.
        if(settledUtc>lastTurnAlertedUtc)lastTurnAlertedUtc=settledUtc;
    }
    void CancelPendingTurnCompleteAlert(){
        turnCompleteToken++;
        turnCompletePending=false;
        turnCompleteDebounce.Stop();
    }
    void ScheduleTurnCompleteAlert(){
        if(agentWorking || !CanAlertTurnComplete)return;
        turnCompleteToken++;
        turnCompletePending=true;
        turnCompleteDebounce.Stop();
        turnCompleteDebounce.Start();
    }
    async void OnTurnCompleteDebounceTick(){
        if(checkingDebounceTurn)return;
        try{
            turnCompleteDebounce.Stop();
            if(!turnCompletePending)return;
            int token=turnCompleteToken;
            turnCompletePending=false;
            if(agentWorking || !CanAlertTurnComplete)return;
            checkingDebounceTurn=true;
            bool activeNow=false;
            try{
                var probe=hasActiveTurn;
                activeNow=await Task.Run(()=>{try{return probe!=null && probe();}catch(Exception){return false;}});
            }finally{checkingDebounceTurn=false;}
            if(!CanAlertTurnComplete || token!=turnCompleteToken)return;
            if(activeNow){
                SetAgentWorking(true);
                return;
            }
            if(!agentWorking && !turnCompletePending)PlayTurnCompleteChimeOnce();
        }catch(Exception ex){
            ErrorLog.Write("Widget.OnTurnCompleteDebounceTick",ex);
        }
    }
    internal void SetAgentWorking(bool active){
        if(active)CancelPendingTurnCompleteAlert();
        media.SetWorking(active);
        if(active==agentWorking){UpdateBreathingVisual();return;}
        bool finished=agentWorking && !active;
        agentWorking=active;
        if(active){
            alertedWhileWorking=false;
            nextUiaCheck=TimeSpan.Zero;
        }
        spriteAnimOriginElapsed=lifetime.Elapsed;
        UpdateBreathingVisual();
        if(finished){
            // A late idle transition (including expiry of a stale peer) is only a fallback.
            if(!alertedWhileWorking)ScheduleTurnCompleteAlert();
            if(shown && !pressed && !dragging && alerts.WorkingPulse && !media.IsPatrolSkin)ReboundPortrait();
        }
    }
    void StopBreathingTimelines(){
        breathScale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
        breathScale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
        breathScale.ScaleX=1.0;breathScale.ScaleY=1.0;
        breathTranslate.BeginAnimation(TranslateTransform.YProperty,null);
        breathTranslate.Y=0.0;
        breathRotate.BeginAnimation(RotateTransform.AngleProperty,null);
        breathRotate.Angle=0.0;
        workingBadge.BeginAnimation(OpacityProperty,null);
        workingBadge.Opacity=1.0;
        if(bgWaitingCount<=0 && activeTurnCount<=1 && !ShouldShowWorkingSpriteBadge())workingBadge.Visibility=Visibility.Collapsed;
    }
    void PositionZzzOverlay(double mascotLocalX,double mascotLocalY,double mascotW,double boundsW,double zoom){
        if(zoom<=0 || boundsW<=0)return;
        double zScale=Math.Max(0.75,Math.Min(1.25,zoom));
        zzzOverlayScale.ScaleX=zScale;zzzOverlayScale.ScaleY=zScale;
        double rawX=mascotLocalX+mascotW-44*zoom;
        double x=Math.Max(2,Math.Min(Math.Max(2,boundsW-46*zScale),rawX));
        double y=Math.Max(0,mascotLocalY-6*zoom);
        Canvas.SetLeft(zzzOverlay,x);Canvas.SetTop(zzzOverlay,y);
    }
    internal void NoteActivity(bool wakeRebound){
        lastActivityAt=lifetime.Elapsed;
        if(dozingVisual || media.IsDozing)SetDozingVisual(false,wakeRebound);
    }
    void StopBlink(){
        blinkEndTimer.Stop();
        media.SetBlinking(false);
    }
    void StopMicroAnimations(){
        StopBlink();
        SetDozingVisual(false,false);
        twitchRotate.BeginAnimation(RotateTransform.AngleProperty,null);
        twitchRotate.Angle=0;
        nextBlinkAt=TimeSpan.Zero;
        nextTwitchAt=TimeSpan.Zero;
    }
    void TriggerIdleBlink(){
        if(!alerts.MicroAnim || !shown || pressed || dragging || agentWorking || dozingVisual ||
           media.IsLowWeekly || closedForSession)return;
        if(media.HasBlinkImage()){
            media.SetBlinking(true);
            blinkEndTimer.Stop();
            blinkEndTimer.Start();
            return;
        }
        // Graceful subtle ear-tilt micro-animation for portraits without separate .blink.png sprites (e.g. Neon/Helium/Chroma).
        double dir=dock.IsLeft?-1.0:1.0;
        var kf=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        kf.KeyFrames.Add(new LinearDoubleKeyFrame(0,TimeSpan.Zero));
        kf.KeyFrames.Add(new LinearDoubleKeyFrame(1.6*dir,TimeSpan.FromMilliseconds(75)));
        kf.KeyFrames.Add(new LinearDoubleKeyFrame(-0.6*dir,TimeSpan.FromMilliseconds(150)));
        kf.KeyFrames.Add(new LinearDoubleKeyFrame(0,TimeSpan.FromMilliseconds(220)));
        Timeline.SetDesiredFrameRate(kf,24);
        twitchRotate.BeginAnimation(RotateTransform.AngleProperty,kf);
    }
    void TriggerWorkingTwitch(){
        if(!alerts.MicroAnim || !agentWorking || !shown || pressed || dragging || closedForSession)return;
        double dir=dock.IsLeft?-1.0:1.0;
        var kf=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        kf.KeyFrames.Add(new LinearDoubleKeyFrame(0,TimeSpan.Zero));
        kf.KeyFrames.Add(new LinearDoubleKeyFrame(2.2*dir,TimeSpan.FromMilliseconds(70)));
        kf.KeyFrames.Add(new LinearDoubleKeyFrame(-1.0*dir,TimeSpan.FromMilliseconds(150)));
        kf.KeyFrames.Add(new LinearDoubleKeyFrame(0,TimeSpan.FromMilliseconds(220)));
        Timeline.SetDesiredFrameRate(kf,30);
        twitchRotate.BeginAnimation(RotateTransform.AngleProperty,kf);
    }
    void StartZzzAnimation(){
        if(zzzAnimActive)return;
        zzzAnimActive=true;
        var zInk=RefreshMenuTheme()?ZzzInkDark:ZzzInkLight;
        zzzOverlay.Visibility=Visibility.Visible;
        var cycle=TimeSpan.FromMilliseconds(3200);
        for(int i=0;i<zzzLetters.Length;i++){
            zzzLetters[i].Foreground=zInk;
            var begin=TimeSpan.FromMilliseconds(i*1050);
            var op=new DoubleAnimationUsingKeyFrames{Duration=cycle,BeginTime=begin,RepeatBehavior=RepeatBehavior.Forever};
            op.KeyFrames.Add(new LinearDoubleKeyFrame(0.0,KeyTime.FromPercent(0.0)));
            op.KeyFrames.Add(new LinearDoubleKeyFrame(0.95,KeyTime.FromPercent(0.20)));
            op.KeyFrames.Add(new LinearDoubleKeyFrame(0.70,KeyTime.FromPercent(0.75)));
            op.KeyFrames.Add(new LinearDoubleKeyFrame(0.0,KeyTime.FromPercent(1.0)));
            var dx=new DoubleAnimation(0,14,cycle){BeginTime=begin,RepeatBehavior=RepeatBehavior.Forever};
            var dy=new DoubleAnimation(0,-34,cycle){BeginTime=begin,RepeatBehavior=RepeatBehavior.Forever};
            Timeline.SetDesiredFrameRate(op,24);
            Timeline.SetDesiredFrameRate(dx,24);
            Timeline.SetDesiredFrameRate(dy,24);
            zzzLetters[i].BeginAnimation(OpacityProperty,op);
            zzzShifts[i].BeginAnimation(TranslateTransform.XProperty,dx);
            zzzShifts[i].BeginAnimation(TranslateTransform.YProperty,dy);
        }
    }
    void StopZzzAnimation(){
        if(!zzzAnimActive && zzzOverlay.Visibility!=Visibility.Visible)return;
        zzzAnimActive=false;
        for(int i=0;i<zzzLetters.Length;i++){
            zzzLetters[i].BeginAnimation(OpacityProperty,null);
            zzzLetters[i].Opacity=0;
            zzzShifts[i].BeginAnimation(TranslateTransform.XProperty,null);
            zzzShifts[i].BeginAnimation(TranslateTransform.YProperty,null);
            zzzShifts[i].X=0;zzzShifts[i].Y=0;
        }
        zzzOverlay.Visibility=Visibility.Collapsed;
    }
    internal bool IsDozingVisual { get { return dozingVisual; } }
    internal void SetDozingVisual(bool active,bool wakeRebound){
        if(active){
            StopBlink();
            media.SetDozing(true);
            if(!dozingVisual){
                dozingVisual=true;
                if(breathMode==1){
                    StopBreathingTimelines();
                    breathMode=0;
                }
                if(!breathingActive){
                    var ease=new SineEase{EasingMode=EasingMode.EaseInOut};
                    var dur=TimeSpan.FromMilliseconds(1800);
                    var animY=new DoubleAnimation(1.0,0.972,dur){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=ease};
                    var animX=new DoubleAnimation(1.0,1.012,dur){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=ease};
                    Timeline.SetDesiredFrameRate(animY,24);
                    Timeline.SetDesiredFrameRate(animX,24);
                    breathScale.BeginAnimation(ScaleTransform.ScaleYProperty,animY);
                    breathScale.BeginAnimation(ScaleTransform.ScaleXProperty,animX);
                    if(!media.HasDozeImage()){
                        double tilt=dock.IsLeft?3.2:-3.2;
                        var tiltAnim=new DoubleAnimation(0.0,tilt,TimeSpan.FromMilliseconds(700)){EasingFunction=ease};
                        Timeline.SetDesiredFrameRate(tiltAnim,24);
                        twitchRotate.BeginAnimation(RotateTransform.AngleProperty,tiltAnim);
                    }
                }
                StartZzzAnimation();
            }
        }else{
            media.SetDozing(false);
            if(dozingVisual){
                dozingVisual=false;
                StopZzzAnimation();
                twitchRotate.BeginAnimation(RotateTransform.AngleProperty,null);
                twitchRotate.Angle=0;
                if(!breathingActive){
                    breathScale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
                    breathScale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
                    breathScale.ScaleX=1.0;breathScale.ScaleY=1.0;
                }
                UpdateBreathingVisual();
                if(wakeRebound && shown && !pressed && !dragging)ReboundPortrait();
            }
        }
    }
    internal void StepMicroAnimations(TimeSpan elapsed){
        if(!alerts.MicroAnim || !shown || pressed || dragging || closedForSession || sessionPaused ||
           media.IsLowWeekly || approvalPending || media.IsPatrolSkin){
            if(pressed || dragging || approvalPending)lastActivityAt=elapsed;
            StopBlink();
            if(dozingVisual || media.IsDozing)SetDozingVisual(false,false);
            return;
        }
        if(agentWorking){
            StopBlink();
            if(dozingVisual || media.IsDozing)SetDozingVisual(false,false);
            lastActivityAt=elapsed;
            if(nextTwitchAt==TimeSpan.Zero){
                nextTwitchAt=elapsed+TimeSpan.FromMilliseconds(microRng.Next(3200,6800));
            }else if(elapsed>=nextTwitchAt){
                TriggerWorkingTwitch();
                nextTwitchAt=elapsed+TimeSpan.FromMilliseconds(microRng.Next(3800,7600));
            }
            return;
        }
        nextTwitchAt=TimeSpan.Zero;
        if(expanded || sizeMenu.IsOpen){
            lastActivityAt=elapsed;
            if(dozingVisual || media.IsDozing)SetDozingVisual(false,false);
        }else if(elapsed-lastActivityAt>=DozeIdleTimeout){
            SetDozingVisual(true,false);
            return;
        }
        if(!dozingVisual){
            if(nextBlinkAt==TimeSpan.Zero){
                nextBlinkAt=elapsed+TimeSpan.FromMilliseconds(microRng.Next(8000,16000));
            }else if(elapsed>=nextBlinkAt){
                TriggerIdleBlink();
                nextBlinkAt=elapsed+TimeSpan.FromMilliseconds(microRng.Next(12000,24000));
            }
        }
    }
    bool IsWeeklyQuotaLow(List<Quota.Group> groups){
        if(groups==null || groups.Count==0)return false;
        Quota.Group primary=null;
        foreach(var g in groups){
            if(g!=null && !Quota.IsThirdPartyBucket(g.Name,null,null)){primary=g;break;}
        }
        if(primary==null)primary=groups[0];
        if(primary==null || primary.Entries==null)return false;
        foreach(var e in primary.Entries){
            if(e!=null && e.Fraction.HasValue && Quota.PeriodOf(e.Window,e.Label,e.Id)==Quota.Period.Weekly)
                return e.Fraction.Value<LowWeeklyThreshold;
        }
        return false;
    }
    void UpdateLowWeeklyExpression(){
        bool low=IsWeeklyQuotaLow(latestQuotaGroups);
        bool changed=low!=media.IsLowWeekly;
        media.SetLowWeekly(low);
        if(low && (dozingVisual || media.IsDozing))SetDozingVisual(false,false);
        if(changed && low && shown && !pressed && !dragging)ReboundPortrait();
    }
    void SyncFormMenuChecks(){
        goodGirlFormItem.IsChecked=!alerts.CrawlerMode;
        crawlerFormItem.IsChecked=alerts.CrawlerMode;
    }
    void SyncPatrolEdgeChecks(){
        patrolLoopItem.IsChecked=alerts.PatrolLoop;
        string cur=dock.EdgeName;
        foreach(var entry in patrolEdgeMenu.Items){
            var mi=entry as MenuItem;
            if(mi==null || ReferenceEquals(mi,patrolLoopItem))continue;
            mi.IsChecked=!alerts.PatrolLoop && string.Equals(mi.Tag as string,cur,StringComparison.OrdinalIgnoreCase);
        }
    }
    internal void SetDockEdge(string edgeName){
        if(string.IsNullOrWhiteSpace(edgeName))return;
        if(alerts.PatrolLoop){
            alerts.PatrolLoop=false;
            alerts.Save(alertsPath);
        }
        double frac=dock.Fraction;
        if(frac<=0.02 || frac>=0.98)frac=0.5;
        if(!dock.Restore(edgeName,frac))return;
        placedZoom=0;
        SetPortraitFacing(media.IsPatrolSkin?PatrolFacingScale():(dock.IsLeft?-1:1));
        SyncPatrolWallTransform(button.Width,button.Height);
        SyncPatrolEdgeChecks();
        SaveLayout();
        if(shown && surface!=null && !surface.IsDisposed)Place(true);
    }
    void ApplyCrawlerMode(bool save){
        bool crawler=alerts.CrawlerMode;
        bool wasPatrol=media.IsPatrolSkin;
        if(crawler && !wasPatrol){
            goodGirlEdge=dock.EdgeName;
            goodGirlFraction=dock.Fraction;
        }
        SyncFormMenuChecks();
        StopBlink();
        if(crawler && (dozingVisual || media.IsDozing))SetDozingVisual(false,false);
        media.SetCrawlerMode(crawler);
        media.Select(currentModel,pinnedName);
        media.SetWorking(agentWorking);
        if(!crawler && wasPatrol){
            dock.Restore(goodGirlEdge,goodGirlFraction);
        }
        if(save)alerts.Save(alertsPath);
        SyncPatrolWallTransform(button.Width,button.Height);
        SyncPatrolTimersAndMenu();
        SetPortraitFacing(media.IsPatrolSkin?PatrolFacingScale():(dock.IsLeft?-1:1));
        UpdateBreathingVisual();
        placedZoom=0;
        if(shown && surface!=null && !surface.IsDisposed)Place(true);
    }
    internal void SwitchForm(bool crawler){
        bool changed=alerts.CrawlerMode!=crawler;
        alerts.CrawlerMode=crawler;
        if(changed)ApplyCrawlerMode(true);
        else SyncFormMenuChecks();
        RefreshMiniPeek();
    }
    bool IsVerticalPatrolEdge(){
        return media.IsPatrolSkin && !dragging && (dock.EdgeName=="Left" || dock.EdgeName=="Right");
    }
    double ComputePatrolWallAngle(){
        if(!media.IsPatrolSkin || dragging)return 0.0;
        string edge=dock.EdgeName;
        if(edge=="Top")return 180.0;
        if(edge=="Left")return 90.0;
        if(edge=="Right")return -90.0;
        return 0.0;
    }
    void SyncPatrolWallTransform(double bw,double bh){
        if(!media.IsPatrolSkin || dragging){
            patrolEdgeRotate.Angle=0.0;
            patrolEdgeShift.X=0.0;
            patrolEdgeShift.Y=0.0;
            return;
        }
        double w=bw>0?bw:130.0;
        double h=bh>0?bh:128.0;
        string edge=dock.EdgeName;
        if(edge=="Top"){
            patrolEdgeRotate.Angle=180.0;
            patrolEdgeShift.X=0.0;
            patrolEdgeShift.Y=-h;
        }else if(edge=="Left"){
            patrolEdgeRotate.Angle=90.0;
            patrolEdgeShift.X=-w/2.0;
            patrolEdgeShift.Y=-h/2.0;
        }else if(edge=="Right"){
            patrolEdgeRotate.Angle=-90.0;
            patrolEdgeShift.X=w/2.0;
            patrolEdgeShift.Y=-h/2.0;
        }else{
            patrolEdgeRotate.Angle=0.0;
            patrolEdgeShift.X=0.0;
            patrolEdgeShift.Y=0.0;
        }
    }
    double PatrolFacingScale(){
        bool invertedEdge=dock.EdgeName=="Top" || dock.EdgeName=="Right";
        bool forwardMatchesLeft=invertedEdge?(patrolDir>0):(patrolDir<0);
        return forwardMatchesLeft==media.PatrolFacesLeft?1.0:-1.0;
    }
    void OnPatrolRendering(object sender,EventArgs e){
        if(!shown || closedForSession || sessionPaused || (!media.IsPatrolSkin && !media.HasSpriteAnimation)){
            SetPatrolRenderHook(false);
            return;
        }
        int fps=media.SpriteAnimationFps;
        if(fps>0 && media.HasSpriteAnimation){
            long frameIdx=(long)Math.Floor((lifetime.Elapsed-spriteAnimOriginElapsed).TotalSeconds*fps);
            media.SetSpriteFrameIndex(frameIdx);
        }
        if(media.IsPatrolSkin)StepPatrol();
    }
    void SetPatrolRenderHook(bool enable){
        if(enable==patrolRenderHooked)return;
        patrolRenderHooked=enable;
        if(enable){
            var now=lifetime.Elapsed;
            lastPatrolElapsed=now;
            spriteAnimOriginElapsed=now;
            CompositionTarget.Rendering+=OnPatrolRendering;
        }else{
            CompositionTarget.Rendering-=OnPatrolRendering;
        }
    }
    internal void SyncPatrolTimersAndMenu(){
        bool isPatrol=media.IsPatrolSkin;
        bool hasAnim=media.HasSpriteAnimation;
        patrolSpeedMenu.Visibility=isPatrol?Visibility.Visible:Visibility.Collapsed;
        patrolEdgeMenu.Visibility=isPatrol?Visibility.Visible:Visibility.Collapsed;
        miniPeekItem.Visibility=isPatrol?Visibility.Collapsed:Visibility.Visible;
        miniQuotaItem.Visibility=isPatrol?Visibility.Collapsed:Visibility.Visible;
        if(isPatrol)SyncPatrolEdgeChecks();
        if(shown && !closedForSession && isPatrol){
            double facing=PatrolFacingScale();
            if(Math.Abs(portraitFacing.ScaleX-facing)>0.001)SetPortraitFacing(facing);
            SyncPatrolWallTransform(button.Width,button.Height);
        }
        SetPatrolRenderHook(shown && !closedForSession && (isPatrol || hasAnim));
    }
    bool TryAdvancePatrolCorner(string edge,bool hitStart,TimeSpan nowElapsed){
        if(!alerts.PatrolLoop)return false;
        string nextEdge;
        double nextFrac;
        int nextDir;
        if(edge=="Bottom"){
            nextEdge=hitStart?"Left":"Right";
            nextFrac=1.0;
            nextDir=-1;
        }else if(edge=="Top"){
            nextEdge=hitStart?"Left":"Right";
            nextFrac=0.0;
            nextDir=1;
        }else if(edge=="Left"){
            nextEdge=hitStart?"Top":"Bottom";
            nextFrac=0.0;
            nextDir=1;
        }else if(edge=="Right"){
            nextEdge=hitStart?"Top":"Bottom";
            nextFrac=1.0;
            nextDir=-1;
        }else{
            return false;
        }
        bool nextVertical=nextEdge=="Left" || nextEdge=="Right";
        var nextMascot=new Size(130*placedZoom,(nextVertical?130:128)*placedZoom);
        var usableClient=EdgeDock.UsableClient(placedClient,placedRightInset);
        var nextRange=EdgeDock.Travel(usableClient,nextMascot);
        if(nextVertical?(nextRange.Height<=1):(nextRange.Width<=1))return false;
        dock.Restore(nextEdge,nextFrac);
        var pos=dock.Position(nextRange);
        if(nextEdge=="Top")pos=new Point(pos.X,0.0);
        else if(nextEdge=="Left")pos=new Point(0.0,pos.Y);
        else if(nextEdge=="Right")pos=new Point(Math.Max(0,usableClient.Right-nextMascot.Width),pos.Y);
        else pos=new Point(pos.X,Math.Max(0,usableClient.Bottom-nextMascot.Height));
        mascotAt=pos;
        patrolDir=nextDir;
        patrolResumeAt=nowElapsed+TimeSpan.FromMilliseconds(160);
        SetPortraitFacing(PatrolFacingScale());
        SyncPatrolWallTransform(nextMascot.Width,nextMascot.Height);
        SyncPatrolEdgeChecks();
        if(host!=IntPtr.Zero && surface!=null && !surface.IsDisposed)Place(false);
        return true;
    }
    internal void StepPatrol(double? dtOverride=null){
        var nowElapsed=lifetime.Elapsed;
        double dt=dtOverride.HasValue?dtOverride.Value:(nowElapsed-lastPatrolElapsed).TotalSeconds;
        lastPatrolElapsed=nowElapsed;
        if(!shown || closedForSession || sessionPaused || !media.IsPatrolSkin){
            SetPatrolRenderHook(false);
            return;
        }
        if(patrolPaused || pressed || dragging || expanded || sizeMenu.IsOpen || approvalPending ||
           button.IsMouseOver || nowElapsed<patrolResumeAt)return;
        if(dt<=0 || dt>0.25)dt=1.0/60.0;
        if(placedClient.Width<=0 || placedClient.Height<=0 || placedZoom<=0)return;
        string edge=dock.EdgeName;
        bool vertical=edge=="Left" || edge=="Right";
        var mascot=new Size(130*placedZoom,(vertical?130:128)*placedZoom);
        var usableClient=EdgeDock.UsableClient(placedClient,placedRightInset);
        var range=EdgeDock.Travel(usableClient,mascot);
        bool turned=false;
        if(vertical){
            double minY=range.Top;
            double maxY=range.Bottom;
            if(maxY<=minY+1)return;
            double nextY=mascotAt.Y+patrolDir*media.PatrolBaseSpeed*patrolSpeedMultiplier*dt;
            if(nextY<=minY){
                if(TryAdvancePatrolCorner(edge,true,nowElapsed))return;
                nextY=minY;
                patrolDir=1;
                turned=true;
            }else if(nextY>=maxY){
                if(TryAdvancePatrolCorner(edge,false,nowElapsed))return;
                nextY=maxY;
                patrolDir=-1;
                turned=true;
            }
            double wallX=edge=="Left"?0.0:Math.Max(0,usableClient.Right-mascot.Width);
            mascotAt=new Point(wallX,nextY);
            double frac=Math.Max(0.0,Math.Min(1.0,(nextY-minY)/(maxY-minY)));
            dock.Restore(edge,frac);
            if(turned){
                patrolResumeAt=nowElapsed+TimeSpan.FromMilliseconds(220);
                SetPortraitFacing(PatrolFacingScale());
            }
            if(host==IntPtr.Zero || surface==null || surface.IsDisposed)return;
            // Native WS_CHILD zero-layout fast path: slide directly in host client coordinates via SWP_NOSIZE.
            if(!turned && !placedReserveBubble && placedScale.M22>0 && placedBoundsHeight>0 && lastWidth>0 && lastHeight>0 && placedEdgeName==edge){
                double boundsY=nextY-placedMascotLocalY;
                if(boundsY>=0 && boundsY+placedBoundsHeight<=usableClient.Bottom){
                    int newLocalY=(int)Math.Round(boundsY*placedScale.M22);
                    if(placedLocalX!=lastX || newLocalY!=lastY){
                        if(SetWindowPos(surface.Handle,IntPtr.Zero,placedLocalX,newLocalY,0,0,0x0015u)){
                            lastX=placedLocalX;lastY=newLocalY;
                            placedLocalY=newLocalY;placedAt=mascotAt;
                        }else{Place(false);}
                    }else{
                        placedLocalY=newLocalY;placedAt=mascotAt;
                    }
                    return;
                }
            }
            Place(false);
            return;
        }
        double minX=range.Left;
        double maxX=range.Right;
        if(maxX<=minX+1)return;
        double nextX=mascotAt.X+patrolDir*media.PatrolBaseSpeed*patrolSpeedMultiplier*dt;
        if(nextX<=minX){
            if(TryAdvancePatrolCorner(edge,true,nowElapsed))return;
            nextX=minX;
            patrolDir=1;
            turned=true;
        }else if(nextX>=maxX){
            if(TryAdvancePatrolCorner(edge,false,nowElapsed))return;
            nextX=maxX;
            patrolDir=-1;
            turned=true;
        }
        double wallY=edge=="Top"?0.0:Math.Max(0,usableClient.Bottom-mascot.Height);
        mascotAt=new Point(nextX,wallY);
        double hFrac=Math.Max(0.0,Math.Min(1.0,(nextX-minX)/(maxX-minX)));
        dock.Restore(edge,hFrac);
        if(turned){
            patrolResumeAt=nowElapsed+TimeSpan.FromMilliseconds(220);
            SetPortraitFacing(PatrolFacingScale());
        }
        if(host==IntPtr.Zero || surface==null || surface.IsDisposed)return;
        if(!turned && !placedReserveBubble && placedScale.M11>0 && placedBoundsWidth>0 && lastWidth>0 && lastHeight>0 && placedEdgeName==edge){
            double boundsX=nextX-placedMascotLocalX;
            if(boundsX>=0 && boundsX+placedBoundsWidth<=usableClient.Right){
                int newLocalX=(int)Math.Round(boundsX*placedScale.M11);
                if(newLocalX!=lastX || placedLocalY!=lastY){
                    if(SetWindowPos(surface.Handle,IntPtr.Zero,newLocalX,placedLocalY,0,0,0x0015u)){
                        lastX=newLocalX;lastY=placedLocalY;
                        placedLocalX=newLocalX;placedAt=mascotAt;
                    }else{Place(false);}
                }else{
                    placedLocalX=newLocalX;placedAt=mascotAt;
                }
                return;
            }
        }
        Place(false);
    }
    void UpdateBreathingVisual(){
        bool workingSpriteOverride=agentWorking && media.HasWorkingSprite;
        bool canAnimate=alerts.WorkingPulse && shown && !pressed && !dragging && !closedForSession;
        int targetMode=!canAnimate?0:(approvalPending?3:(agentWorking?(workingSpriteOverride?0:2):(dozingVisual || media.IsPatrolSkin?0:1)));
        if(targetMode==breathMode){
            breathingActive=(breathMode==2 || breathMode==3);
            UpdateBadgeContent();
            return;
        }
        if(dozingVisual && (targetMode==2 || targetMode==3))SetDozingVisual(false,false);
        if(!dozingVisual)StopBreathingTimelines();
        breathMode=targetMode;
        breathingActive=(targetMode==2 || targetMode==3);
        if(targetMode==0){
            UpdateBadgeContent();
            return;
        }
        var ease=new SineEase{EasingMode=EasingMode.EaseInOut};
        if(targetMode==1){
            // Gentle idle float (smooth 20 FPS, matches antigravity-observer gnNekoFloat)
            var floatY=new DoubleAnimation(0.0,-2.8,TimeSpan.FromMilliseconds(1400)){
                AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=ease
            };
            Timeline.SetDesiredFrameRate(floatY,20);
            breathTranslate.BeginAnimation(TranslateTransform.YProperty,floatY);
        }else if(targetMode==2){
            // Elastic working breath (24 FPS) + subtle status dots
            var dur=TimeSpan.FromMilliseconds(1200);
            var animY=new DoubleAnimation(1.0,1.036,dur){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=ease};
            var animX=new DoubleAnimation(1.0,0.986,dur){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=ease};
            var floatY=new DoubleAnimation(0.0,-2.2,dur){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=ease};
            var animBadge=new DoubleAnimation(0.45,1.0,dur){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=ease};
            Timeline.SetDesiredFrameRate(animY,24);
            Timeline.SetDesiredFrameRate(animX,24);
            Timeline.SetDesiredFrameRate(floatY,24);
            Timeline.SetDesiredFrameRate(animBadge,24);
            breathScale.BeginAnimation(ScaleTransform.ScaleYProperty,animY);
            breathScale.BeginAnimation(ScaleTransform.ScaleXProperty,animX);
            breathTranslate.BeginAnimation(TranslateTransform.YProperty,floatY);
            workingBadge.Visibility=Visibility.Visible;
            workingBadge.BeginAnimation(OpacityProperty,animBadge);
        }else if(targetMode==3){
            // Playful approval attention tilt & hop (24 FPS)
            var hopY=new DoubleAnimation(0.0,-3.5,TimeSpan.FromMilliseconds(460)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=ease};
            var tilt=new DoubleAnimation(-1.8,1.8,TimeSpan.FromMilliseconds(920)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=ease};
            Timeline.SetDesiredFrameRate(hopY,24);
            Timeline.SetDesiredFrameRate(tilt,24);
            breathTranslate.BeginAnimation(TranslateTransform.YProperty,hopY);
            breathRotate.BeginAnimation(RotateTransform.AngleProperty,tilt);
        }
    }
    void ActivateHost(){
        Dispatcher.BeginInvoke(new Action(()=>{
            if(closedForSession || host==IntPtr.Zero || !IsWindow(host))return;
            if(IsIconic(host))ShowWindow(host,9); // SW_RESTORE
            SetForegroundWindow(host);
        }));
    }
    internal void DeliverAgentSay(TurnUsage.SayRequest request){
        if(request==null || string.IsNullOrWhiteSpace(request.Message) || closedForSession)return;
        if(leader)Dispatcher.BeginInvoke(new Action(()=>SayFromAgent(request)));
        else TurnUsage.EnqueueSay(request);
    }
    internal void SayFromAgent(TurnUsage.SayRequest request){
        if(closedForSession || request==null || string.IsNullOrWhiteSpace(request.Message))return;
        int secs=Math.Min(20,Math.Max(3,request.DurationSeconds>0?request.DurationSeconds:6));
        if(request.Toast){
            Action fallback=request.Sound?(Action)(()=>DesktopAlert.PlayChime(ChimeKind.Mascot)):null;
            DesktopAlert.ShowToastAsync("反重力猫猫",request.Message,logoPath,!request.Sound,"mascot",ActivateHost,fallback);
        }else if(request.Sound){
            DesktopAlert.PlayChime(ChimeKind.Mascot);
        }
        if(!approvalPending){
            ShowBubbleNotice(request.Message,BalanceCard.BuildAgentMessage(request.Message),TimeSpan.FromSeconds(secs));
            if(shown && !pressed && !dragging)ReboundPortrait();
        }
    }
    internal void ObserveQuota(List<Quota.Group> groups){
        ObserveQuota(groups,null);
    }
    internal void ObserveQuota(List<Quota.Group> groups,bool? includeAllOverride){
        if(groups==null || groups.Count==0 || closedForSession)return;
        Action apply=()=>{
            if(closedForSession)return;
            if(includeAllOverride.HasValue && includeAllOverride.Value!=alerts.ShowAllModels)return;
            HandleQuotaGroups(groups);
        };
        if(Dispatcher.CheckAccess())apply();
        else Dispatcher.BeginInvoke(apply);
    }
    void ObserveQuotaChecked(List<Quota.Group> groups,IntPtr reqHost,bool reqIncludeAll,int reqEpoch){
        if(groups==null || groups.Count==0 || closedForSession)return;
        Action apply=()=>{
            if(closedForSession || host!=reqHost || alerts.ShowAllModels!=reqIncludeAll || balanceEpoch!=reqEpoch)return;
            HandleQuotaGroups(groups);
        };
        if(Dispatcher.CheckAccess())apply();
        else Dispatcher.BeginInvoke(apply);
    }
    internal void HandleQuotaGroups(List<Quota.Group> groups){
        if(groups==null || groups.Count==0 || closedForSession)return;
        latestQuotaGroups=groups;
        if(peekCollapsed || alerts.MiniQuotaPill)RefreshMiniPeek();
        MaybeRecordAccountSnapshot(groups);
        UpdateLowWeeklyExpression();
        foreach(var g in groups){
            if(g==null || g.Entries==null)continue;
            foreach(var entry in g.Entries){
                if(entry==null || string.IsNullOrWhiteSpace(entry.Value))continue;
                var period=Quota.PeriodOf(entry.Window,entry.Label,entry.Id);
                if(period==Quota.Period.FiveHours && string.IsNullOrEmpty(lastFiveHourRem))lastFiveHourRem=entry.Value;
                else if(period==Quota.Period.Weekly && string.IsNullOrEmpty(lastWeeklyRem))lastWeeklyRem=entry.Value;
            }
        }
        foreach(var g in groups){
            if(g==null || g.Entries==null)continue;
            if(!Quota.IsThirdPartyBucket(g.Name,null,null)){
                foreach(var entry in g.Entries){
                    if(entry==null || string.IsNullOrWhiteSpace(entry.Value))continue;
                    var period=Quota.PeriodOf(entry.Window,entry.Label,entry.Id);
                    if(period==Quota.Period.FiveHours)lastFiveHourRem=entry.Value;
                    else if(period==Quota.Period.Weekly)lastWeeklyRem=entry.Value;
                }
            }
        }
        var refilled=refillMonitor.Observe(groups,DateTimeOffset.UtcNow);
        if(refilled.Count==0 || !alerts.RefillToast)return;
        inFlight=null;
        var weeklyResets=refilled.FindAll(e=>e.Period==Quota.Period.Weekly && (e.IsEarlyReset || e.NewFraction<RefillMonitor.FullThreshold));
        var regularRefills=refilled.FindAll(e=>!(e.Period==Quota.Period.Weekly && (e.IsEarlyReset || e.NewFraction<RefillMonitor.FullThreshold)));
        bool inForeground=shown && !pressed && !dragging && !approvalPending && host!=IntPtr.Zero && GetForegroundWindow()==host;
        if(weeklyResets.Count>0){
            DesktopAlert.ShowToastAsync(RefillMonitor.FormatWeeklyResetToastTitle(weeklyResets),
                RefillMonitor.FormatWeeklyResetToastBody(weeklyResets),logoPath,silent:true,tag:"weekly_reset",
                onActivated:ActivateHost,onFallback:null);
            DesktopAlert.PlayChime(ChimeKind.WeeklyReset);
            if(inForeground){
                if(!balanceBubble)ShowBubbleNotice(RefillMonitor.FormatWeeklyResetBubbleText(weeklyResets),BalanceCard.BuildWeeklyReset(weeklyResets),TimeSpan.FromSeconds(10));
                ReboundPortrait();
            }else{
                pendingWeeklyReset=weeklyResets;
            }
        }
        if(regularRefills.Count>0){
            DesktopAlert.ShowToastAsync(RefillMonitor.FormatToastTitle(regularRefills),
                RefillMonitor.FormatToastBody(regularRefills),logoPath,false,"refill",ActivateHost,
                ()=>DesktopAlert.PlayChime(ChimeKind.Refill));
            if(inForeground && weeklyResets.Count==0){
                if(!balanceBubble)ShowBubbleNotice(RefillMonitor.FormatBubbleText(regularRefills),BalanceCard.BuildRefill(regularRefills),TimeSpan.FromSeconds(8));
                ReboundPortrait();
            }
        }
    }
    static string AccountSnapshotSignature(List<Quota.Group> groups){
        var primary=groups.Find(g=>g!=null && g.Name!=null && g.Name.IndexOf("gemini",StringComparison.OrdinalIgnoreCase)>=0)
            ?? groups.Find(g=>g!=null && !Quota.IsThirdPartyBucket(g.Name,null,null));
        if(primary==null)return null;
        string five=null,week=null;
        foreach(var entry in primary.Entries){
            if(entry==null || !entry.Fraction.HasValue || Quota.IsThirdPartyBucket(entry.GroupName,entry.Id,entry.Label))continue;
            var period=Quota.PeriodOf(entry.Window,entry.Label,entry.Id);
            string value=entry.Fraction.Value.ToString("G29",System.Globalization.CultureInfo.InvariantCulture)+"@"+entry.RawReset;
            if(period==Quota.Period.FiveHours && five==null)five=value;
            if(period==Quota.Period.Weekly && week==null)week=value;
            if(five!=null && week!=null)break;
        }
        return five==null && week==null?null:five+"|"+week;
    }
    async void MaybeRecordAccountSnapshot(List<Quota.Group> groups){
        if(!alerts.RecordAccountSnapshots || closedForSession || accountSnapshotsPath==null ||
           readAccountInfo==null || recordingAccountSnapshot)return;
        string sig=AccountSnapshotSignature(groups);
        if(sig==null || (sig==lastAccountSnapshotSig && lifetime.Elapsed<nextAccountSnapshotAt))return;
        recordingAccountSnapshot=true;
        var targetHost=host;
        var reader=readAccountInfo;
        try{
            var info=await Task.Run(()=>{
                try{return reader(targetHost);}catch(Exception){return null;}
            });
            if(closedForSession || !alerts.RecordAccountSnapshots || host!=targetHost ||
               info==null || string.IsNullOrWhiteSpace(info.Email))return;
            if(accountSnapshots.Record(info.Email,info.PlanName,groups,DateTimeOffset.UtcNow)){
                accountSnapshots.ActiveAccountId=AccountSnapshotStore.ComputeAccountId(info.Email);
                lastAccountSnapshotSig=sig;
                nextAccountSnapshotAt=lifetime.Elapsed+TimeSpan.FromSeconds(60);
                if(usageWindow!=null)usageWindow.Reload(false);
            }
        }catch(Exception ex){
            ErrorLog.Write("Widget.MaybeRecordAccountSnapshot",ex);
        }finally{recordingAccountSnapshot=false;}
    }
    void TestRefillToast(){
        sizeMenu.IsOpen=false;
        var sample=new List<RefillEvent>{new RefillEvent{Period=Quota.Period.FiveHours,Label="五小时额度"}};
        DesktopAlert.ShowToastAsync(RefillMonitor.FormatToastTitle(sample),
            RefillMonitor.FormatToastBody(sample),logoPath,false,"refill",ActivateHost,
            ()=>DesktopAlert.PlayChime(ChimeKind.Refill));
        ShowBubbleNotice(RefillMonitor.FormatBubbleText(sample),BalanceCard.BuildRefill(sample),TimeSpan.FromSeconds(6));
        if(shown && !pressed)ReboundPortrait();
    }
    async void CheckRefillProbe(){
        if(!leader || closedForSession || !alerts.RefillToast || checkingRefill)return;
        var elapsed=lifetime.Elapsed;
        if(elapsed<nextRefillCheck)return;
        nextRefillCheck=elapsed+TimeSpan.FromSeconds(5);
        var now=DateTimeOffset.UtcNow;
        bool includeAll=alerts.ShowAllModels;
        bool dueRefill=refillMonitor.ShouldProbe(now,includeAll);
        bool dueWeekly=!dueRefill && refillMonitor.ShouldProbeWeeklyReset(now,includeAll);
        if(!dueRefill && !dueWeekly)return;
        checkingRefill=true;
        int reqEpoch=balanceEpoch;
        if(dueRefill)refillMonitor.MarkProbeStarted(now,includeAll);
        else refillMonitor.MarkWeeklyProbeStarted(now);
        try{
            var groups=await Task.Run(()=>{
                try{
                    int session;
                    using(var self=Process.GetCurrentProcess())session=self.SessionId;
                    List<Quota.Group> parsed=null;
                    Quota.ReadForSession(session,6000,(json,serverPid)=>{parsed=Quota.Groups(json,includeAll);return "";});
                    return parsed;
                }catch(Exception){return null;}
            });
            if(!closedForSession && balanceEpoch==reqEpoch && alerts.ShowAllModels==includeAll){
                if(groups!=null && groups.Count>0)HandleQuotaGroups(groups);
                else if(dueWeekly)refillMonitor.MarkWeeklyProbeFailed(now,DateTimeOffset.UtcNow);
            }
        }catch(Exception ex){
            ErrorLog.Write("Widget.CheckRefillProbe",ex);
        }finally{checkingRefill=false;}
    }
    async void CheckActiveTurn(bool checkNotices){
        if(checkingActive || closedForSession)return;
        checkingActive=true;
        try{
            var alertedBeforeScan=lastTurnAlertedUtc;
            var noticeUtc=DateTime.MinValue;
            int turns=await Task.Run(()=>{
                if(checkNotices)noticeUtc=TurnUsage.LatestNoticeUtc(turnFolder);
                try{return TurnUsage.CountActiveTurns(turnFolder,DateTime.UtcNow,-1);}catch(Exception){return 0;}
            });
            if(!closedForSession){
                activeTurnCount=turns;
                SetAgentWorking(turns>0);
                // CheckActivity may have consumed the notice while the scan still saw an open turn.
                if(turns>0 && lastTurnAlertedUtc!=alertedBeforeScan)alertedWhileWorking=true;
                if(noticeUtc!=DateTime.MinValue)AlertForNotice(noticeUtc);
                UpdateBadgeContent();
            }
        }catch(Exception ex){
            ErrorLog.Write("Widget.CheckActiveTurn",ex);
        }finally{checkingActive=false;}
        // Strictly rate-limited multi-window check: only probes other windows when >=2 Antigravity windows exist.
        if(closedForSession || sessionPaused || !shown || checkingMultiSession || lifetime.Elapsed<nextMultiSessionScan)return;
        nextMultiSessionScan=lifetime.Elapsed+TimeSpan.FromSeconds(6);
        checkingMultiSession=true;
        var currentHost=host;
        bool curWaiting=approvalPending;
        string curModel=currentModel;
        try{
            var windows=await Task.Run(()=>{
                try{
                    var all=MultiSession.EnumerateAntigravityWindows(currentHost);
                    if(all.Count<=1)return all;
                    return MultiSession.ScanWindows(currentHost,curWaiting,curModel,true);
                }catch(Exception){return new List<MultiSession.WindowEntry>();}
            });
            if(!closedForSession){
                multiWindows=windows;
                bgWaitingCount=windows.Count(w=>!w.IsCurrent && w.WaitingApproval);
                UpdateBadgeContent();
                RefreshMiniPeek();
            }
        }catch(Exception ex){
            ErrorLog.Write("Widget.CheckMultiSession",ex);
        }finally{checkingMultiSession=false;}
    }
    async void CheckBackgroundApproval(IntPtr window){
        if(checkingApproval || closedForSession || window==IntPtr.Zero)return;
        checkingApproval=true;
        var current=surface;
        try{
            var state=await Task.Run(()=>{try{return ApprovalPrompt.ReadWindow(window);}catch(Exception){return null;}});
            if(closedForSession || current!=surface || !IsWindow(window))return;
            if(state!=null)PromptChanged(state.Kind);
        }catch(Exception ex){
            ErrorLog.Write("Widget.CheckBackgroundApproval",ex);
        }finally{checkingApproval=false;}
    }
    void RememberUsage(){
        if(!usageBubble)return;
        interruptedDeadline=idleDeadline;
        interruptedUsage=message.Text;
    }
    void SuspendBubble(){
        RememberUsage();
        if(approvalBubble)approvalPending=false;
        Collapse();
    }
    void ApprovalChanged(bool waiting){
        PromptChanged(waiting?ApprovalPrompt.PromptKind.Approval:ApprovalPrompt.PromptKind.None);
    }
    void PromptChanged(ApprovalPrompt.PromptKind kind){
        bool waiting=kind!=ApprovalPrompt.PromptKind.None;
        if(!waiting){
            approvalNotified=false;
            activePromptKind=ApprovalPrompt.PromptKind.None;
        }
        if(waiting==approvalPending && kind==activePromptKind)return;
        bool kindSwitched=waiting && approvalPending && kind!=activePromptKind;
        if(kindSwitched)approvalNotified=false;
        approvalPending=waiting;
        activePromptKind=kind;
        RefreshMiniPeek();
        UpdateBreathingVisual();
        if(waiting){
            CancelPendingTurnCompleteAlert();
            RememberUsage();
            bool isQuestion=kind==ApprovalPrompt.PromptKind.Question;
            ShowBubbleNotice(isQuestion?"老大，请选方案...":"请求老大批准中...",
                isQuestion?BalanceCard.BuildQuestion():BalanceCard.BuildApproval());
            approvalBubble=true;
            if(shown && !pressed)ReboundPortrait();
            bool alertEnabled=isQuestion?alerts.QuestionAlert:alerts.ApprovalAlert;
            if(alertEnabled && !approvalNotified && leader){
                approvalNotified=true;
                bool foreground=host!=IntPtr.Zero && GetForegroundWindow()==host;
                SoundClip slotClip=isQuestion?customSounds.Question:customSounds.Approval;
                ChimeKind chimeKind=isQuestion?ChimeKind.Question:ChimeKind.Approval;
                bool hasCustom=customSounds.Enabled && slotClip!=null && File.Exists(slotClip.Path);
                if(foreground){
                    PlayCustomOrChime(slotClip,chimeKind);
                }else{
                    string toastTitle=isQuestion?"Hakimi Plugin · 等你做选择":"Hakimi Plugin · 请求老大批准";
                    string toastBody=isQuestion?"Antigravity 弹出了选择题卡片，等你挑选方案（点击返回窗口）":"Antigravity 有操作正在等待你确认（点击返回窗口）";
                    DesktopAlert.ShowToastAsync(toastTitle,toastBody,logoPath,hasCustom,isQuestion?"question":"approval",ActivateHost,
                        hasCustom?null:(Action)(()=>PlayCustomOrChime(slotClip,chimeKind)));
                    if(hasCustom)PlayCustomOrChime(slotClip,chimeKind);
                }
            }
        }
        else{
            approvalNotified=false;
            if(approvalBubble)Collapse();
        }
    }
    async void CheckActivity(){
        try{
            var elapsed=lifetime.Elapsed;
            if(elapsed<nextCheck || !shown || pressed || sizeMenu.IsOpen)return;
            nextCheck=elapsed+TimeSpan.FromSeconds(1.5);
            if(!approvalPending && (!usageBubble || !bubble.IsMouseOver)){
                var remaining=interruptedDeadline-lifetime.Elapsed;
                if(remaining<=TimeSpan.Zero)interruptedUsage=null;
                bool resuming=!usageBubble && interruptedUsage!=null;
                DateTime noticeUtc=DateTime.MinValue;
                string notice=resuming?interruptedUsage:TurnUsage.NextNotice(turnFolder,out noticeUtc);
                if(notice!=null){
                    interruptedUsage=null;
                    if(!resuming)AlertForNotice(noticeUtc);
                    ShowBubbleNotice(notice,BalanceCard.ForNotice(notice),resuming?remaining:CurrentUsageNoticeTimeout,!resuming);
                    usageBubble=true;
                }
            }
            if(checkingApproval || elapsed<nextUiaCheck)return;
            // Fast UIA polling while an agent turn/approval is live or before initial model discovery;
            // back off to 8s while idle so Chromium isn't continuously crawled over COM IPC.
            bool fastUia=agentWorking || approvalPending || currentModel==null;
            nextUiaCheck=elapsed+TimeSpan.FromSeconds(fastUia?1.5:8.0);
            checkingApproval=true;
            var current=surface;var window=host;
            int ticket=generation,modelTicket=modelRevision;
            try{
                var state=await Task.Run(()=>{try{return ApprovalPrompt.ReadWindow(window);}catch(Exception){return null;}});
                if(current!=surface || ticket!=generation || !shown || pressed || sizeMenu.IsOpen ||
                   GetForegroundWindow()!=window)return;
                if(state!=null){
                    ApplyModelSnapshot(state.Model,modelTicket);
                    PromptChanged(state.Kind);
                }
            }finally{checkingApproval=false;}
        }catch(Exception ex){
            ErrorLog.Write("Widget.CheckActivity",ex);
        }
    }
    bool InvalidateSettledBalance(){
        if(!balanceChanged.WaitOne(0))return false;
        balanceEpoch++;
        inFlight=null;
        nextCheck=TimeSpan.Zero;
        nextActiveCheck=TimeSpan.Zero;
        if(usageWindow!=null)usageWindow.Reload(false);
        return true;
    }
    void UpdateVisibleBalance(bool becameVisible){
        if(InvalidateSettledBalance()){
            if(balanceBubble)LoadBalance();
            else ReadBalance();
        }else if(becameVisible)ReadBalance();
    }
    Task<Quota.Balance> ReadBalance() {
        InvalidateSettledBalance();
        var target=host;
        if(queryHost==target && inFlight!=null){
            if(!inFlight.IsCompleted)return inFlight;
            if(inFlight.Status==TaskStatus.RanToCompletion && inFlight.Result!=null && inFlight.Result.Error==null &&
                queryAge.Elapsed<TimeSpan.FromSeconds(30))return inFlight;
        }
        queryHost=target;
        queryAge.Restart();
        bool includeAll=alerts.ShowAllModels;
        int reqEpoch=balanceEpoch;
        inFlight=Task.Run(()=>{
            try{
                var result=useBuiltInQuotaReader?Quota.Read(target,includeAll):readQuota(target);
                if(result!=null && result.Error==null && result.Groups!=null && result.Groups.Count>0)
                    ObserveQuotaChecked(result.Groups,target,includeAll,reqEpoch);
                return result;
            }
            catch(Exception){return new Quota.Balance{Error="暂时没查到，请点击气泡重试。"};}
        });
        return inFlight;
    }
    void Query() {
        quoteDeadline=TimeSpan.Zero;
        bool opening=!expanded;
        expanded=true;balanceBubble=true;retry=false;
        RefreshMiniPeek();
        ResetBubbleIdle();
        LoadBalance();
        if(media.IsPatrolSkin && shown && surface!=null && !surface.IsDisposed)Place(false);
        if(opening && shown)AnimateBubbleOpen();
    }
    async void LoadBalance() {
        retry=false;bubbleContent.Child=message;
        bubble.Visibility=Visibility.Visible;message.Text="我看看……";
        int ticket=++generation;string error;
        try{
            Quota.Balance balance;
            do{
                balance=await ReadBalance();
                if(ticket!=generation)return;
            }while(InvalidateSettledBalance());
            if(balance!=null && balance.Error==null){
                bubbleContent.Child=BalanceCard.Build(balance.Groups,currentModel,preferredQuotaGroup,g=>preferredQuotaGroup=g);
                message.Text=String.Empty;
                return;
            }
            error=balance!=null && !string.IsNullOrWhiteSpace(balance.Error)?balance.Error:"暂时没查到，请点击气泡重试。";
        }
        catch(Exception){error="暂时没查到，请点击气泡重试。";}
        if(ticket!=generation) return;
        retry=true;
        message.Text=error+(!error.Contains("重试")?"\n点气泡重试":"");
    }
    internal static bool IsMainSurface(string cls,int style,int ex,bool owned,bool menuActive) {
        // Electron main frames are captioned top-level windows. Tray menus can belong
        // to the very same process, including popups created by Chromium itself.
        return !menuActive && !owned && cls=="Chrome_WidgetWin_1" && (style&0x00C00000)==0x00C00000
            && (style&0x40000000)==0 && (ex&0x80)==0;
    }
    internal static bool IsTransientHostMenu(string cls,int style,int ex,bool menuActive) {
        // Native Win32 popup/system menus (#32768), Electron's tray icon host window,
        // active Win32 menu loops on the host UI thread, and Electron/Chromium frameless
        // toolwindow popups (e.g. Antigravity's system tray context menu: Chrome_WidgetWin_1
        // with WS_POPUP + WS_EX_TOOLWINDOW and no WS_CAPTION) should keep the already
        // attached child mascot visible (WS_CHILD always renders below top-level menus).
        if(menuActive || cls=="#32768" || cls=="Electron_NotifyIconHostWindow")return true;
        return cls.StartsWith("Chrome_WidgetWin_",StringComparison.Ordinal)
            && (style&unchecked((int)0x80000000))!=0
            && (style&0x00C00000)==0
            && (ex&0x80)!=0;
    }
    static string WindowClassName(IntPtr hwnd) {
        if(hwnd==IntPtr.Zero)return string.Empty;
        var cls=new StringBuilder(64);
        GetClassName(hwnd,cls,cls.Capacity);
        return cls.ToString();
    }
    bool Eligible(IntPtr front,out int pid,bool allowMenu,out bool menuActive) {
        pid=0;menuActive=false;
        if(front==IntPtr.Zero || IsIconic(front) || !IsWindowVisible(front))return false;
        uint thread=GetWindowThreadProcessId(front,out pid);
        if(thread==0 || pid==0)return false;
        var gui=new GuiThreadInfo{size=Marshal.SizeOf(typeof(GuiThreadInfo))};
        if(!GetGUIThreadInfo(thread,ref gui))return false;
        menuActive=(gui.flags&0x1c)!=0 || gui.menuOwner!=IntPtr.Zero;
        var cls=new StringBuilder(64);GetClassName(front,cls,cls.Capacity);
        if(!IsMainSurface(cls.ToString(),GetWindowLong(front,-16),GetWindowLong(front,-20),
            GetWindow(front,4)!=IntPtr.Zero,allowMenu?false:menuActive))return false;
        // Reuse only the attached frame's verified process identity. Its visibility,
        // popup ownership and menu state can change between ticks and are checked above.
        if(front==host && pid==hostPid)return true;
        var elapsed=lifetime.Elapsed;
        if(pid==lastCheckedPid && elapsed-lastPidCheckAt<TimeSpan.FromSeconds(5))return lastCheckedIsAntigravity;
        bool isAntigravity=false;
        try{using(var p=Process.GetProcessById(pid))isAntigravity=p.ProcessName.Equals("Antigravity",StringComparison.OrdinalIgnoreCase);}
        catch(ArgumentException){}
        catch(InvalidOperationException){}
        catch(System.ComponentModel.Win32Exception){}
        lastCheckedPid=pid;lastCheckedIsAntigravity=isAntigravity;lastPidCheckAt=elapsed;
        return isAntigravity;
    }
    bool Eligible(IntPtr front,out int pid) {
        bool ignored;
        return Eligible(front,out pid,false,out ignored);
    }
    bool Metrics(out Size client,out Matrix scale) {
        client=new Size();scale=Matrix.Identity;
        RECT r;
        if(surface==null || surface.CompositionTarget==null || !GetClientRect(host,out r))return false;
        scale=surface.CompositionTarget.TransformToDevice;
        client=new Size(r.Right/scale.M11,r.Bottom/scale.M22);
        return client.Width>0 && client.Height>0;
    }
    double CurrentRightInset(Size client){
        if(TestRightInsetOverride.HasValue)return Math.Max(0,TestRightInsetOverride.Value);
        if(!alerts.AvoidSidePane || host==IntPtr.Zero)return 0;
        var selfHwnd=surface==null || surface.IsDisposed?IntPtr.Zero:surface.Handle;
        return sidePaneTracker.GetRightInset(host,client,null,0,selfHwnd);
    }
    bool Pointer(out Point pos,out Rect travel) {
        POINT cursor;Size client;Matrix scale;pos=new Point();travel=Rect.Empty;
        if(!Metrics(out client,out scale) || !GetCursorPos(out cursor) || !ScreenToClient(host,ref cursor))return false;
        pos=new Point(cursor.X/scale.M11,cursor.Y/scale.M22);
        travel=EdgeDock.Travel(EdgeDock.UsableClient(client,CurrentRightInset(client)),new Size(button.Width,button.Height));
        return true;
    }
    void AnimatePortrait(DoubleAnimationBase animation) {
        BeginAnimation(PortraitHeightScaleProperty,animation);
    }
    void CompressPortrait() {
        AnimatePortrait(new DoubleAnimation(pressScale.ScaleY,PressedHeight,TimeSpan.FromMilliseconds(75)){
            DecelerationRatio=0.7
        });
    }
    void ReboundPortrait() {
        double current=pressScale.ScaleY;
        // Even a tap released between render frames should still show a short dip.
        var bounce=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        bounce.KeyFrames.Add(new LinearDoubleKeyFrame(current,TimeSpan.Zero));
        bounce.KeyFrames.Add(new LinearDoubleKeyFrame(Math.Min(current,0.90),TimeSpan.FromMilliseconds(25)));
        bounce.KeyFrames.Add(new SplineDoubleKeyFrame(ReboundHeight,TimeSpan.FromMilliseconds(125),new KeySpline(.2,0,.25,1)));
        bounce.KeyFrames.Add(new SplineDoubleKeyFrame(1,TimeSpan.FromMilliseconds(220),new KeySpline(.3,0,.4,1)));
        AnimatePortrait(bounce);
    }
    void Press(object sender,MouseButtonEventArgs e) {
        Rect travel;
        if(!Pointer(out pressAt,out travel))return;
        grab=new Point(pressAt.X-mascotAt.X,pressAt.Y-mascotAt.Y);
        dragging=false;
        if(host!=IntPtr.Zero){
            IntPtr front=GetForegroundWindow();
            if(front!=host){
                int frontPid=0;
                if(front!=IntPtr.Zero)GetWindowThreadProcessId(front,out frontPid);
                if(frontPid!=hostPid)SetForegroundWindow(host);
            }
        }
        pressed=button.CaptureMouse();
        if(!pressed){
            if(Mouse.Captured!=null)Mouse.Capture(null);
            pressed=button.CaptureMouse();
        }
        if(!pressed)return;
        e.Handled=true;
        RefreshMiniPeek();
        NoteActivity(false);
        UpdateBreathingVisual();
        media.SetPressed(true);
        audio.BeginGesture();
        pointerSounds.Down(e.Timestamp);
        CompressPortrait();
    }
    void UpdateDrag(Point pos,Rect travel) {
        if(!dragging){
            if(Math.Abs(pos.X-pressAt.X)<SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(pos.Y-pressAt.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            quoteDeadline=TimeSpan.Zero;
            dragging=true;pointerSounds.StartHold();AnimatePortrait(null);if(expanded)SuspendBubble();
            SyncPatrolWallTransform(button.Width,button.Height);
        }
        mascotAt=EdgeDock.Clamp(new Point(pos.X-grab.X,pos.Y-grab.Y),travel);
    }
    void Move(object sender,MouseEventArgs e) {
        if(!pressed || e.LeftButton!=MouseButtonState.Pressed)return;
        Point pos;Rect travel;if(!Pointer(out pos,out travel))return;
        UpdateDrag(pos,travel);if(dragging)Place(false);
    }
    void Release(object sender,MouseButtonEventArgs e) {
        if(!pressed)return;
        media.SetPressed(false);
        Point pos;Rect travel;int pid;
        bool ok=Pointer(out pos,out travel) && GetForegroundWindow()==host && Eligible(host,out pid) && pid==hostPid;
        if(ok)UpdateDrag(pos,travel);
        bool wasDragging=dragging;
        bool click=ok && !wasDragging;
        if(ok)pointerSounds.Up(e.Timestamp,wasDragging);else pointerSounds.Cancel();
        pressed=false;dragging=false;button.ReleaseMouseCapture();e.Handled=true;
        if(wasDragging){
            if(ok){SnapToEdge(mascotAt,travel);SaveLayout();}
            else SyncPatrolWallTransform(button.Width,button.Height);
        }else{
            SyncPatrolWallTransform(button.Width,button.Height);
        }
        if(click){
            ReboundPortrait();
            ClickMascot();
        }else AnimatePortrait(null);
        UpdateBreathingVisual();
        RefreshMiniPeek();
        Follow();
    }
    void SetPortraitFacing(double target) {
        portraitFacing.BeginAnimation(ScaleTransform.ScaleXProperty,null);
        portraitFacing.ScaleX=target;
    }
    void FlipPortrait(double target) {
        double current=Math.Max(-1.0,Math.Min(1.0,portraitFacing.ScaleX));
        double startTheta=Math.Acos(current);
        double endTheta=target<0?Math.PI:0.0;
        double span=Math.Abs(endTheta-startTheta);
        portraitFacing.BeginAnimation(ScaleTransform.ScaleXProperty,null);
        portraitFacing.ScaleX=target;
        if(span<0.01)return;
        double durationMs=Math.Max(60.0,FlipDurationMs*(span/Math.PI));
        var flip=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        for(int i=0;i<=FlipSteps;i++){
            double t=(double)i/FlipSteps;
            double u=t<0.5?2*t*t:1-2*(1-t)*(1-t);
            double theta=startTheta+(endTheta-startTheta)*u;
            double sx=i==FlipSteps?target:Math.Cos(theta);
            flip.KeyFrames.Add(new LinearDoubleKeyFrame(sx,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(durationMs*t))));
        }
        flip.Freeze();
        portraitFacing.BeginAnimation(ScaleTransform.ScaleXProperty,flip);
    }
    internal void SnapToEdge(Point position,Rect travel,bool animate=true) {
        if(media.IsPatrolSkin){
            dock.Snap(position,travel);
            if(dock.Fraction<=0.05)patrolDir=1;
            else if(dock.Fraction>=0.95)patrolDir=-1;
            placedZoom=0;
            SetPortraitFacing(PatrolFacingScale());
            SyncPatrolWallTransform(button.Width,button.Height);
            SyncPatrolEdgeChecks();
            patrolResumeAt=lifetime.Elapsed+TimeSpan.FromMilliseconds(250);
            return;
        }
        bool wasLeft=dock.IsLeft;
        dock.Snap(position,travel);
        goodGirlEdge=dock.EdgeName;
        goodGirlFraction=dock.Fraction;
        bool flipped=wasLeft!=dock.IsLeft;
        if(flipped)placedZoom=0;
        double target=dock.IsLeft?-1:1;
        if(animate && flipped && shown)FlipPortrait(target);
        else SetPortraitFacing(target);
        SyncPatrolEdgeChecks();
    }
    void FaceBubble(EdgeDock.BubbleTail tail){
        if(tail==bubbleTail)return;
        bubbleTail=tail;
        bool beside=tail==EdgeDock.BubbleTail.Left;
        bool below=tail==EdgeDock.BubbleTail.TopLeft;
        // Transform only the outline in its 224 x 162 design space.
        var matrix=Matrix.Identity;
        if(beside)matrix=new Matrix(0,162.0/224,-224.0/162,0,224,0);
        else if(tail!=EdgeDock.BubbleTail.Original)matrix=new Matrix(-1,0,0,below?-1:1,224,below?162:0);
        bubbleOutline.RenderTransform=new MatrixTransform(matrix);
        textArea.VerticalAlignment=beside?VerticalAlignment.Center:(below?VerticalAlignment.Bottom:VerticalAlignment.Top);
        textArea.Margin=beside?new Thickness(60,0,0,0):new Thickness(0);
        bubbleContent.Width=beside?138:BalanceCard.ContentWidth;
    }
    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr window,int attribute,out int value,int size);

    void ConfigureMenu(){
        if(!SystemParameters.HighContrast)ApplyMenuStyles();
        sizeMenu.Opened+=(s,e)=>{
            RefreshMiniPeek();
            RefreshMenuTheme();
            RebuildCustomSkinMenuItems();
        };
        appearanceMenu.SubmenuOpened+=(s,e)=>RebuildCustomSkinMenuItems();
        // A fresh profile starts with the eight built-ins. LoadAppearance and the
        // first menu opening add the folder action even before the directory exists.
        if(Directory.Exists(skinsDir))RebuildCustomSkinMenuItems();
    }
    void ApplyMenuStyles(){
        using(var stream=typeof(Widget).Assembly.GetManifestResourceStream("WidgetMenu.xaml"))
            sizeMenu.Resources=(ResourceDictionary)System.Windows.Markup.XamlReader.Load(stream);
        sizeMenu.Style=(Style)sizeMenu.Resources["WidgetMenu"];
        var itemStyle=(Style)sizeMenu.Resources["WidgetItem"];
        var sepStyle=(Style)sizeMenu.Resources["WidgetSeparator"];
        foreach(var entry in sizeMenu.Items){
            var item=entry as MenuItem;
            if(item!=null)item.Style=itemStyle;
            var sep=entry as Separator;
            if(sep!=null)sep.Style=sepStyle;
        }
        foreach(MenuItem item in appearanceMenu.Items)item.Style=itemStyle;
        foreach(MenuItem sub in new[]{formMenu,patrolSpeedMenu,patrolEdgeMenu}){
            foreach(var entry in sub.Items){
                var mi=entry as MenuItem;
                if(mi!=null)mi.Style=itemStyle;
                var sep=entry as Separator;
                if(sep!=null)sep.Style=sepStyle;
            }
        }
        zoomSlider.Style=(Style)sizeMenu.Resources["WidgetSlider"];
    }
    bool? previousDark;
    bool RefreshMenuTheme(){
        if(SystemParameters.HighContrast)return false;
        int darkFrame;
        bool dark=host!=IntPtr.Zero && DwmGetWindowAttribute(host,20,out darkFrame,sizeof(int))==0
            ?darkFrame!=0:Equals(Microsoft.Win32.Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1),0);
        ApplyMenuTheme(dark);
        return dark;
    }
    void ApplyMenuTheme(bool dark){
        if(previousDark!=dark){
            previousDark=dark;
            sizeMenu.Resources["MenuSurface"]=ColorOf(dark?"#262930":"#FFFFFF");
            sizeMenu.Resources["MenuOutline"]=ColorOf(dark?"#454A56":"#DADCE0");
            sizeMenu.Resources["MenuSeparator"]=ColorOf(dark?"#383C46":"#E8EAED");
            sizeMenu.Resources["MenuInk"]=ColorOf(dark?"#E3E5E8":"#202124");
            sizeMenu.Resources["MenuCloseInk"]=ColorOf(dark?"#F28B82":"#B3261E");
            sizeMenu.Resources["MenuMuted"]=ColorOf(dark?"#B3B7BC":"#5F6368");
            sizeMenu.Resources["MenuHover"]=ColorOf(dark?"#363B47":"#F1F3F4");
            sizeMenu.Resources["MenuAccent"]=ColorOf(dark?"#8BB9FE":"#1967D2");
            sizeMenu.Resources["MenuRail"]=ColorOf(dark?"#54585E":"#DADCE0");
            sizeMenu.Resources["EditorCanvas"]=ColorOf(dark?"#1E1F20":"#F8F9FA");
            sizeMenu.Resources["EditorSelected"]=ColorOf(dark?"#334357":"#E8F0FE");
            sizeMenu.Resources["EditorOnAccent"]=ColorOf(dark?"#17314F":"#FFFFFF");
            sizeMenu.Resources["UsageSpendInk"]=ColorOf(dark?"#FF7B86":"#D94150");
            sizeMenu.Resources["UsageZeroInk"]=ColorOf(dark?"#57D39B":"#157A4F");
            sizeMenu.Resources["UsageWarnInk"]=ColorOf(dark?"#F6B756":"#B86B00");
            sizeMenu.Resources["UsageSubtleBar"]=ColorOf(dark?"#3F577C":"#B9D2FA");
            sizeMenu.Resources["UsageTrack"]=ColorOf(dark?"#303540":"#E9EEF6");
            var zInk=dark?ZzzInkDark:ZzzInkLight;
            if(zzzLetters!=null)foreach(var z in zzzLetters)z.Foreground=zInk;
        }
    }
    MenuItem CreateZoomMenuItem() {
        var row=new StackPanel{Orientation=Orientation.Horizontal};
        var label=new TextBlock{Text="缩放",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};
        var value=new TextBlock{TextAlignment=TextAlignment.Right,VerticalAlignment=VerticalAlignment.Center,Width=42};
        value.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Value"){Source=zoomSlider,StringFormat="{0:0}%"});
        System.Windows.Automation.AutomationProperties.SetLabeledBy(zoomSlider,label);
        zoomSlider.ValueChanged+=(s,e)=>{if(shown)Place(false);};
        row.Children.Add(label);row.Children.Add(zoomSlider);row.Children.Add(value);
        return new MenuItem{Header=row,StaysOpenOnClick=true};
    }
    void CloseEditorWindows(){
        var q=quoteEditor;if(q!=null)q.Close();
        var snd=soundEditor;if(snd!=null)snd.Close();
        var set=settingsWindow;if(set!=null)set.Close();
        var use=usageWindow;if(use!=null)use.Close();
    }
    internal static double ComputePlacedZoom(double sliderPercent,Size usableClient,double baseHeight,bool reserveStandalonePill){
        double maxW=usableClient.Width/130.0;
        double availH=reserveStandalonePill && usableClient.Height>72.0
            ?Math.Max(48.0,usableClient.Height-MiniQuotaPillRoom-8.0)
            :usableClient.Height;
        double maxH=availH/baseHeight;
        return Math.Max(0.0,Math.Min(sliderPercent/100.0,Math.Min(maxW,maxH)));
    }
    readonly ModelSelectorEvents modelEvents=new ModelSelectorEvents();
    int modelRevision;
    internal void Attach(IntPtr parent,int verifiedPid=0) {
        if(surface!=null){
            preservingEditorsOnReattach=host!=IntPtr.Zero && IsWindow(host);
            try{surface.Dispose();}
            finally{preservingEditorsOnReattach=false;}
        }
        var parameters=new HwndSourceParameters("额度小人"){
            ParentWindow=parent,WindowStyle=0x40000000, // WS_CHILD, initially hidden.
            ExtendedWindowStyle=0x08000000,UsesPerPixelTransparency=true,
            AcquireHwndFocusInMenuMode=false,HwndSourceHook=WndProcHook
        };
        parameters.SetPosition(0,0);parameters.SetSize(1,1);
        surface=new HwndSource(parameters);
        surface.Disposed+=(s,e)=>{
            if(s!=surface)return;
            var oldHost=host;
            if(!preservingEditorsOnReattach || oldHost==IntPtr.Zero || !IsWindow(oldHost))CloseEditorWindows();
            balanceEpoch++;
            surface=null;host=IntPtr.Zero;hostPid=0;shown=false;
            peekRetractTimer.Stop();
            peekHovered=false;
            SetPatrolRenderHook(false);
            SetPortraitFacing(media.IsPatrolSkin?PatrolFacingScale():(dock.IsLeft?-1:1));
            StopMicroAnimations();
            UpdateBreathingVisual();
            modelEvents.Watch(IntPtr.Zero,null);
            approvalPending=false;
            sizeMenu.IsOpen=false;
            inFlight=null;queryHost=IntPtr.Zero;
            SuspendBubble();
        };
        host=parent;hostPid=verifiedPid;
        nextCheck=TimeSpan.Zero;
        nextUiaCheck=TimeSpan.Zero;
        SetSelectedModel(null);
        surface.SizeToContent=SizeToContent.Manual;
        surface.CompositionTarget.BackgroundColor=Colors.Transparent;
        surface.RootVisual=this;
        var attached=surface;
        modelEvents.Watch(parent,model=>{
            Dispatcher.BeginInvoke(new Action(()=>{
                if(surface!=attached)return;
                modelRevision++;
                SetSelectedModel(model);
            }));
        });
    }
    void HideChild(){
        if(!shown)return;
        shown=false;
        approvalPending=false;
        RefreshMiniPeek();
        SetPatrolRenderHook(false);
        SetPortraitFacing(media.IsPatrolSkin?PatrolFacingScale():(dock.IsLeft?-1:1));
        StopMicroAnimations();
        UpdateBreathingVisual();
        if(surface!=null && !surface.IsDisposed)ShowWindow(surface.Handle,0);
        SuspendBubble();
    }
    void Place(bool force) {
        PlaceCore(force,true);
    }
    void PlaceCore(bool force,bool animatePeek) {
        if(placing)return;
        placing=true;
        try{
            Size client;Matrix scale;
            if(!Metrics(out client,out scale)){HideChild();return;}
            if(shown && !IsWindowVisible(surface.Handle))force=true;
            if(!IsWindowEnabled(surface.Handle))EnableWindow(surface.Handle,true);
            double rightInset=CurrentRightInset(client);
            var usableClient=EdgeDock.UsableClient(client,rightInset);
            bool verticalPatrol=IsVerticalPatrolEdge();
            double baseH=verticalPatrol?130:128;
            bool wantCollapsePeek=MiniPeekHelper.ShouldCollapse(alerts.MiniPeek,media.IsPatrolSkin,dock.EdgeName,dock.Fraction,
                true,peekHovered,expanded,pressed,dragging,sizeMenu.IsOpen,approvalPending,bgWaitingCount,closedForSession);
            bool reserveStandalonePill=alerts.MiniQuotaPill && !media.IsPatrolSkin && !wantCollapsePeek;
            double zoom=ComputePlacedZoom(zoomSlider.Value,usableClient.Size,baseH,reserveStandalonePill);
            var mascot=new Size(130*zoom,baseH*zoom);
            var range=EdgeDock.Travel(usableClient,mascot);
            mascotAt=dragging?EdgeDock.Clamp(mascotAt,range):dock.Position(range);
            if(!dragging && media.IsPatrolSkin){
                string edge=dock.EdgeName;
                if(edge=="Top")mascotAt=new Point(mascotAt.X,0);
                else if(edge=="Left")mascotAt=new Point(0,mascotAt.Y);
                else if(edge=="Right")mascotAt=new Point(Math.Max(0,usableClient.Right-mascot.Width),mascotAt.Y);
                else mascotAt=new Point(mascotAt.X,Math.Max(0,usableClient.Bottom-mascot.Height));
            }
            double desiredPatrolAngle=ComputePatrolWallAngle();
            bool reserveBubble=!media.IsPatrolSkin || expanded;
            if(shown && !force && client==placedClient && scale==placedScale && zoom==placedZoom &&
               Math.Abs(rightInset-placedRightInset)<0.5 &&
               placedEdgeName==dock.EdgeName && Math.Abs(desiredPatrolAngle-placedPatrolAngle)<0.01 &&
               placedDragging==dragging && placedReserveBubble==reserveBubble && placedReservePill==reserveStandalonePill &&
               Math.Abs(mascotAt.X-placedAt.X)<0.01 && Math.Abs(mascotAt.Y-placedAt.Y)<0.01){
                if(HasVisibleSiblingAbove(surface.Handle))
                    SetWindowPos(surface.Handle,IntPtr.Zero,0,0,0,0,0x0013); // SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE
                return;
            }
            button.Width=mascot.Width;button.Height=mascot.Height;
            SyncPatrolWallTransform(mascot.Width,mascot.Height);
            Rect bounds=new Rect(mascotAt,mascot);
            // Reserve space for the bulge along the wall and the inward rebound perpendicular to the wall.
            double sideRoom=mascot.Width*(1-PressedHeight)*WidthGainPerHeightLost/2;
            double headRoom=mascot.Height*(ReboundHeight-1);
            if(!dragging && media.IsPatrolSkin){
                string edge=dock.EdgeName;
                if(edge=="Top")bounds=new Rect(bounds.X-sideRoom,bounds.Y,bounds.Width+2*sideRoom,bounds.Height+headRoom);
                else if(edge=="Left")bounds=new Rect(bounds.X,bounds.Y-sideRoom,bounds.Width+headRoom,bounds.Height+2*sideRoom);
                else if(edge=="Right")bounds=new Rect(bounds.X-headRoom,bounds.Y-sideRoom,bounds.Width+headRoom,bounds.Height+2*sideRoom);
                else bounds=new Rect(bounds.X-sideRoom,bounds.Y-headRoom,bounds.Width+2*sideRoom,bounds.Height+headRoom);
            }else{
                bounds=new Rect(bounds.X-sideRoom,bounds.Y-headRoom,bounds.Width+2*sideRoom,bounds.Height+headRoom);
            }
            if(reserveStandalonePill){
                double roomAbove=mascotAt.Y-usableClient.Top;
                double roomBelow=usableClient.Bottom-(mascotAt.Y+mascot.Height);
                if(roomAbove>=MiniQuotaPillRoom)
                    bounds.Union(new Rect(mascotAt.X,mascotAt.Y-MiniQuotaPillRoom,mascot.Width,MiniQuotaPillRoom));
                else if(roomBelow>=MiniQuotaPillRoom)
                    bounds.Union(new Rect(mascotAt.X,mascotAt.Y+mascot.Height,mascot.Width,MiniQuotaPillRoom));
                else if(roomAbove>=roomBelow && roomAbove>0)
                    bounds.Union(new Rect(mascotAt.X,usableClient.Top,mascot.Width,roomAbove));
                else if(roomBelow>0)
                    bounds.Union(new Rect(mascotAt.X,mascotAt.Y+mascot.Height,mascot.Width,roomBelow));
            }
            bounds.Intersect(usableClient);
            // Reserve the hidden bubble area for static portraits (avoiding resize on click).
            // Skip uniting the hidden bubble during active patrol so hidden bubble flips never resize/flicker the HWND.
            var size=new Size(Math.Min(224*zoom,usableClient.Width),Math.Min(162*zoom,usableClient.Height));
            bubble.Width=size.Width;bubble.Height=size.Height;
            EdgeDock.BubbleTail tail;
            var speech=dock.PlaceBubble(mascotAt,usableClient,mascot,size,out tail);
            FaceBubble(tail);
            if(reserveBubble){
                // Keep the portrait clickable where the thought-bubble tail overlaps it.
                Panel.SetZIndex(button,speech.Y<mascotAt.Y && speech.Y+size.Height<=mascotAt.Y+mascot.Height/4+0.001?2:0);
                bounds.Union(new Rect(speech,size));
                Canvas.SetLeft(bubble,speech.X-bounds.X);Canvas.SetTop(bubble,speech.Y-bounds.Y);
            }else{
                Panel.SetZIndex(button,0);
            }
            Canvas.SetLeft(button,mascotAt.X-bounds.X);Canvas.SetTop(button,mascotAt.Y-bounds.Y);
            placedBoundsWidth=bounds.Width;placedBoundsHeight=bounds.Height;
            placedMascotLocalX=mascotAt.X-bounds.X;placedMascotLocalY=mascotAt.Y-bounds.Y;
            placedMascotWidth=mascot.Width;placedMascotHeight=mascot.Height;
            PositionMascotOverlays(zoom,peekCollapsed?MiniPeekHelper.ComputePeekOffsetY(true,button.Height):0.0);
            int x=(int)Math.Round(bounds.X*scale.M11),y=(int)Math.Round(bounds.Y*scale.M22);
            int w=(int)Math.Ceiling(bounds.Width*scale.M11),h=(int)Math.Ceiling(bounds.Height*scale.M22);
            if(!shown || force || x!=lastX || y!=lastY || w!=lastWidth || h!=lastHeight){
                bool sameSize=shown && !force && w==lastWidth && h==lastHeight;
                uint swp=sameSize?0x0051u:0x0050u; // SWP_NOACTIVATE | SWP_SHOWWINDOW (+ SWP_NOSIZE when unchanged)
                if(!SetWindowPos(surface.Handle,IntPtr.Zero,x,y,w,h,swp)){placedZoom=0;return;}
                shown=true;
                lastX=x;lastY=y;lastWidth=w;lastHeight=h;
            }else if(HasVisibleSiblingAbove(surface.Handle)){
                SetWindowPos(surface.Handle,IntPtr.Zero,0,0,0,0,0x0013);
            }
            placedLocalX=x;placedLocalY=y;
            placedClient=client;placedScale=scale;placedAt=mascotAt;placedZoom=zoom;
            placedRightInset=rightInset;
            placedEdgeName=dock.EdgeName;placedPatrolAngle=patrolEdgeRotate.Angle;placedDragging=dragging;
            placedReserveBubble=reserveBubble;placedReservePill=reserveStandalonePill;
            if(media.IsPatrolSkin || media.HasSpriteAnimation)SyncPatrolTimersAndMenu();
            RefreshMiniPeek(animatePeek);
            if(alerts.MiniQuotaPill && latestQuotaGroups==null && inFlight==null && shown && !expanded)ReadBalance();
        }finally{placing=false;}
    }
    TimeSpan nextDiscovery;
    IntPtr SelectHost(IntPtr front,out int pid,out bool hostMenuActive){
        hostMenuActive=false;
        if(Eligible(front,out pid,false,out hostMenuActive))return front;
        int frontPid=pid;
        if(host!=IntPtr.Zero && Eligible(host,out pid,true,out hostMenuActive)){
            if(frontPid!=pid || front==host)return host;
            if(IsTransientHostMenu(WindowClassName(front),GetWindowLong(front,-16),GetWindowLong(front,-20),hostMenuActive))return host;
            return IntPtr.Zero;
        }
        // Discover an already visible main window even when another app has focus.
        // Enumerate in Z order only while no usable attachment is available.
        if(lifetime.Elapsed<nextDiscovery)return IntPtr.Zero;
        nextDiscovery=lifetime.Elapsed+TimeSpan.FromSeconds(2);
        IntPtr found=IntPtr.Zero;int foundPid=0;
        EnumWindows((window,data)=>{
            int candidatePid;bool candidateMenu;
            if(!Eligible(window,out candidatePid,false,out candidateMenu) || (candidatePid==frontPid && window!=front))return true;
            found=window;foundPid=candidatePid;return false;
        },IntPtr.Zero);
        pid=foundPid;return found;
    }
    void Follow() {
        if(!leader){
            try{leader=singleton.WaitOne(0);}catch(AbandonedMutexException){leader=true;}
            if(!leader)return;
            SubscribeEnvironmentEvents();
            LoadAppearance();
            LoadLayout();
            LoadAlerts();
            customSounds.Load();
        }
        FollowWindow(GetForegroundWindow());
    }
    internal void FollowWindow(IntPtr front){
        if(closedForSession)return;
        if(sessionPaused){
            SetPatrolRenderHook(false);
            StopMicroAnimations();
            return;
        }
        if(wakeInvalidationNeeded){
            wakeInvalidationNeeded=false;
            inFlight=null;
            queryHost=IntPtr.Zero;
            balanceEpoch++;
            Quota.InvalidateServerCache();
            lastActivityAt=lifetime.Elapsed;
            nextCheck=TimeSpan.Zero;
            nextUiaCheck=TimeSpan.Zero;
            nextActiveCheck=TimeSpan.Zero;
            nextRefillCheck=TimeSpan.Zero;
            refillMonitor.OnSystemResume(DateTimeOffset.UtcNow);
        }
        if(leader)CheckRefillProbe();
        if(sizeMenu.IsOpen){
            var popup=PresentationSource.FromVisual(sizeMenu) as HwndSource;
            var subPopup=appearanceMenu.IsSubmenuOpen?PresentationSource.FromVisual((MenuItem)appearanceMenu.Items[0]) as HwndSource:null;
            if((surface!=null && front==surface.Handle) || (popup!=null && front==popup.Handle) ||
                (subPopup!=null && front==subPopup.Handle))front=host;
        }
        int pid;bool hostMenuActive;
        var target=SelectHost(front,out pid,out hostMenuActive);
        if(leader){
            // Hidden hosts don't run UpdateVisibleBalance, but Stop must still wake the probe.
            if(!shown || target==IntPtr.Zero)InvalidateSettledBalance();
            var elapsed=lifetime.Elapsed;
            if(!checkingActive && elapsed>=nextActiveCheck){
                nextActiveCheck=elapsed+TimeSpan.FromSeconds(agentWorking?1.5:3.0);
                bool background=!shown || target==IntPtr.Zero || target!=front;
                CheckActiveTurn(background && CanAlertTurnComplete);
            }
        }
        if(front!=target || target==IntPtr.Zero || hostMenuActive){
            if(sizeMenu.IsOpen)sizeMenu.IsOpen=false;
            if(button.IsMouseCaptured)button.ReleaseMouseCapture();
        }
        if(pressed && (!button.IsMouseCaptured || !IsPrimaryButtonDown())){
            if(button.IsMouseCaptured)button.ReleaseMouseCapture();
            CancelPressState();
        }
        if(target==IntPtr.Zero){
            HideChild();
            return;
        }
        bool brokenSurface=surface==null || surface.IsDisposed || !IsWindow(surface.Handle) || GetParent(surface.Handle)!=target;
        uint dpiMismatchTarget=0;
        if(!brokenSurface && surface.CompositionTarget!=null){
            uint targetDpi=EditorWindow.SafeGetDpiForWindow(target);
            double currentDpi=surface.CompositionTarget.TransformToDevice.M11*96.0;
            if(targetDpi>0 && currentDpi>0){
                if(Math.Abs(targetDpi-currentDpi)>=1.0){
                    if(lastDpiReattachHost!=target || lastDpiReattachDpi!=targetDpi){
                        reattachNeeded=true;
                        dpiMismatchTarget=targetDpi;
                    }
                }else if(lastDpiReattachHost==target){
                    lastDpiReattachDpi=0;
                }
            }
        }
        bool refreshSurface=reattachNeeded && !hostMenuActive && !pressed && !sizeMenu.IsOpen && quoteEditor==null && soundEditor==null && usageWindow==null && settingsWindow==null;
        if(refreshSurface){
            reattachNeeded=false;
            if(dpiMismatchTarget>0){lastDpiReattachHost=target;lastDpiReattachDpi=dpiMismatchTarget;}
        }
        bool sameHost=target==host && pid==hostPid;
        bool changed=!sameHost || brokenSurface || refreshSurface;
        if(changed){
            if(hostMenuActive)return;
            string preservedModel=sameHost?currentModel:null;
            if(sizeMenu.IsOpen)sizeMenu.IsOpen=false;
            if(button.IsMouseCaptured)button.ReleaseMouseCapture();
            // The host can close between foreground discovery and child creation.
            try { Attach(target,pid); } catch(System.ComponentModel.Win32Exception) { return; }
            if(preservedModel!=null){currentModel=preservedModel;media.Select(currentModel,pinnedName);}
        }
        bool wasShown=shown;
        if(!hostMenuActive)Place(changed);
        if(shown){
            if((media.IsPatrolSkin || media.HasSpriteAnimation) && !patrolRenderHooked)SyncPatrolTimersAndMenu();
            StepMicroAnimations(lifetime.Elapsed);
            UpdateBreathingVisual();
            UpdateBadgeContent();
            UpdateVisibleBalance(!wasShown);
            if(pendingWeeklyReset!=null && !pressed && !dragging && !approvalPending && !balanceBubble && target==front){
                var weekly=pendingWeeklyReset;
                pendingWeeklyReset=null;
                ShowBubbleNotice(RefillMonitor.FormatWeeklyResetBubbleText(weekly),BalanceCard.BuildWeeklyReset(weekly),TimeSpan.FromSeconds(10));
                ReboundPortrait();
            }
            if(leader && !hostMenuActive && !pressed && !sizeMenu.IsOpen && lifetime.Elapsed>=nextSayCheck){
                nextSayCheck=lifetime.Elapsed+TimeSpan.FromMilliseconds(500);
                var say=TurnUsage.NextSay();
                if(say!=null)SayFromAgent(say);
            }
            var card=bubbleContent.Child as BalanceCard;
            if(card!=null)card.UpdateCountdowns(DateTimeOffset.UtcNow);
        }
        if(hostMenuActive)return;
        if(target==front){
            CheckActivity();
        }else if(leader && (agentWorking || approvalPending) && (alerts.ApprovalAlert || alerts.QuestionAlert) && !checkingApproval && lifetime.Elapsed>=nextBgApprovalCheck){
            nextBgApprovalCheck=lifetime.Elapsed+TimeSpan.FromSeconds(2.5);
            CheckBackgroundApproval(target);
        }
    }
    void CloseForSession(){
        if(closedForSession)return;
        SaveLayout();
        closedForSession=true;
        peekRetractTimer.Stop();
        peekHovered=false;
        SetPatrolRenderHook(false);
        SetPortraitFacing(dock.IsLeft?-1:1);
        StopMicroAnimations();
        UpdateBreathingVisual();
        UnsubscribeEnvironmentEvents();
        CancelPendingTurnCompleteAlert();
        tick.Stop();
        CloseEditorWindows();
        sizeMenu.IsOpen=false;
        if(button.IsMouseCaptured)button.ReleaseMouseCapture();
        pointerSounds.Cancel();
        audio.Dispose();
        Collapse();
        modelEvents.Watch(IntPtr.Zero,null);
        if(surface!=null)surface.Dispose();
    }
    public void Dispose(){
        if(disposed)return;
        disposed=true;
        CloseForSession();
        balanceChanged.Dispose();
        if(leader){
            leader=false;
            try{singleton.ReleaseMutex();}catch(ApplicationException){}catch(ObjectDisposedException){}
        }
        singleton.Dispose();
    }
}
