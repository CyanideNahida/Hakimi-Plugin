using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

internal sealed class SettingsWindow : EditorWindow {
    readonly AlertSettings settings;
    readonly Action<bool> onApply;
    readonly Action onTestToast;
    readonly CheckBox chkShowAll,chkWorkingPulse,chkMicroAnim,chkCrawlerMode,chkSoulSync,chkTurnSound,chkTurnToast,chkApproval,chkQuestion,chkRefill;
    readonly CheckBox chkAvoidSidePane,chkMiniPeek,chkMiniQuotaPill,chkRecordSnapshots;
    readonly Slider sldUsageSec,sldIdleSec,sldVolume,sldDebounce;
    readonly TextBlock valUsageSec,valIdleSec,valVolume,valDebounce;
    bool syncing;

    internal SettingsWindow(AlertSettings settings,ResourceDictionary theme,bool dark,Action<bool> onApply,Action onTestToast):base(theme,dark){
        this.settings=settings;
        this.onApply=onApply;
        this.onTestToast=onTestToast;
        Title="挂件设置";
        Width=472;MinWidth=400;SizeToContent=SizeToContent.Height;ResizeMode=ResizeMode.CanMinimize;
        MaxHeight=Math.Max(540,SystemParameters.WorkArea.Height-40);

        var root=new DockPanel{Margin=new Thickness(18,14,18,16)};
        var cards=new StackPanel();

        // Header
        var header=new StackPanel{Margin=new Thickness(2,0,2,14)};
        header.Children.Add(new TextBlock{Text="挂件设置",FontSize=16,FontWeight=FontWeights.Bold});
        var sub=new TextBlock{Text="调整气泡停留时长、提醒偏好与模型显示，修改即时生效。",FontSize=12,Margin=new Thickness(0,3,0,0)};
        if(!SystemParameters.HighContrast)sub.SetResourceReference(TextBlock.ForegroundProperty,"MenuMuted");
        header.Children.Add(sub);
        DockPanel.SetDock(header,Dock.Top);
        root.Children.Add(header);

        // Card 1: Bubble & Display
        var bubbleStack=new StackPanel();
        bubbleStack.Children.Add(MakeSectionTitle("气泡与显示"));
        bubbleStack.Children.Add(MakeSliderRow("本轮消耗停留",4,20,1,settings.UsageBubbleSeconds,out sldUsageSec,out valUsageSec,v=>((int)Math.Round(v))+" 秒"));
        bubbleStack.Children.Add(MakeSliderRow("余额/语录停留",3,15,1,settings.IdleBubbleSeconds,out sldIdleSec,out valIdleSec,v=>((int)Math.Round(v))+" 秒"));
        bubbleStack.Children.Add(MakeDivider());
        bubbleStack.Children.Add(MakeToggleRow("显示全部模型额度","同时展示与统计 Claude / GPT 模型分组余量",settings.ShowAllModels,out chkShowAll));
        bubbleStack.Children.Add(MakeToggleRow("右侧面板自动避让","检测右侧侧边栏/面板时自动左移避让，不覆盖原记忆位置",settings.AvoidSidePane,out chkAvoidSidePane));
        bubbleStack.Children.Add(MakeToggleRow("边缘半身探头模式","靠底边待机时收起半身仅露猫耳，悬停或交互时平滑滑出",settings.MiniPeek,out chkMiniPeek));
        bubbleStack.Children.Add(MakeToggleRow("常驻迷你额度胶囊","在猫猫头顶常驻五小时 / 每周余量小胶囊，独立于半身探头开关",settings.MiniQuotaPill,out chkMiniQuotaPill));
        bubbleStack.Children.Add(MakeToggleRow("多账号配额快照","纯本地脱敏记录最近 4 个账号余量与重置倒计时（仅存哈希与脱敏邮箱）",settings.RecordAccountSnapshots,out chkRecordSnapshots));
        bubbleStack.Children.Add(MakeToggleRow("呼吸动效与干活角标","AI 运行期间展示轻呼吸动画与三点状态角标",settings.WorkingPulse,out chkWorkingPulse));
        bubbleStack.Children.Add(MakeToggleRow("活人感微动画","待机轻眨眼、干活轻抖耳、5 分钟打瞌睡飘 Zzz 与低周额表情",settings.MicroAnim,out chkMicroAnim));
        bubbleStack.Children.Add(MakeToggleRow("！？区区？！区形态 (Beta)","四壁贴墙爬行巡逻形态，干活期间触发专属狂爬动画",settings.CrawlerMode,out chkCrawlerMode));
        bubbleStack.Children.Add(MakeToggleRow("随模型切换 Soul 人格","切换 Hydrogen / Helium / Neon / Carbon 时自动同步 agy-soul 全局角色卡",settings.SyncSoulPersona,out chkSoulSync));
        cards.Children.Add(WrapCard(bubbleStack,new Thickness(0,0,0,12)));

        // Card 2: Sound & Alerts
        var alertStack=new StackPanel();
        alertStack.Children.Add(MakeSectionTitle("提醒与声音"));
        alertStack.Children.Add(MakeSliderRow("主音量",0,100,5,settings.SoundVolume,out sldVolume,out valVolume,v=>((int)Math.Round(v))==0?"静音":((int)Math.Round(v))+"%"));
        alertStack.Children.Add(MakeSliderRow("完成音防抖",1.0,5.0,0.5,settings.TurnDebounceMs/1000.0,out sldDebounce,out valDebounce,v=>v.ToString("0.0",CultureInfo.InvariantCulture)+" 秒"));
        alertStack.Children.Add(MakeDivider());
        alertStack.Children.Add(MakeToggleRow("任务完成提示音","本轮彻底收工并空闲后播放完成提示音/语音",settings.TurnCompleteSound,out chkTurnSound));
        alertStack.Children.Add(MakeToggleRow("后台完成弹窗通知","切屏后台时在右下角弹出任务完成通知",settings.TurnCompleteToast,out chkTurnToast));
        alertStack.Children.Add(MakeToggleRow("等待审批提醒","命令或工具弹出 Allow / Deny 权限审批时提醒",settings.ApprovalAlert,out chkApproval));
        alertStack.Children.Add(MakeToggleRow("选择题提问提醒","Agent 弹出选择题卡片等你选方案时提醒",settings.QuestionAlert,out chkQuestion));
        alertStack.Children.Add(MakeToggleRow("额度回满弹窗提醒","五小时或每周额度恢复 100% 时通知",settings.RefillToast,out chkRefill));
        cards.Children.Add(WrapCard(alertStack,new Thickness(0)));

        // Footer
        var footer=new DockPanel{LastChildFill=false,Margin=new Thickness(0,14,0,0)};
        var testBtn=new Button{Content="测试右下角提醒",Padding=new Thickness(11,5,11,5),MinHeight=30};
        var resetBtn=new Button{Content="恢复默认",Padding=new Thickness(10,5,10,5),MinHeight=30,Margin=new Thickness(0,0,6,0)};
        var doneBtn=new Button{Content="完成",Padding=new Thickness(16,5,16,5),MinHeight=30};
        if(!SystemParameters.HighContrast){
            testBtn.SetResourceReference(StyleProperty,"TintedButton");
            resetBtn.SetResourceReference(StyleProperty,"GhostButton");
            doneBtn.SetResourceReference(StyleProperty,"QuoteAdd");
        }
        DockPanel.SetDock(testBtn,Dock.Left);
        DockPanel.SetDock(doneBtn,Dock.Right);
        DockPanel.SetDock(resetBtn,Dock.Right);
        footer.Children.Add(testBtn);
        footer.Children.Add(doneBtn);
        footer.Children.Add(resetBtn);
        DockPanel.SetDock(footer,Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(new ScrollViewer{
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            Content=cards
        });

        Content=root;

        // Wire live updates (sliders commit to disk on drag release / close; toggles save immediately)
        WireSlider(sldUsageSec,valUsageSec,v=>((int)Math.Round(v))+" 秒",v=>{settings.UsageBubbleSeconds=(int)Math.Round(v);});
        WireSlider(sldIdleSec,valIdleSec,v=>((int)Math.Round(v))+" 秒",v=>{settings.IdleBubbleSeconds=(int)Math.Round(v);});
        WireSlider(sldVolume,valVolume,v=>((int)Math.Round(v))==0?"静音":((int)Math.Round(v))+"%",v=>{settings.SoundVolume=(int)Math.Round(v);});
        WireSlider(sldDebounce,valDebounce,v=>v.ToString("0.0",CultureInfo.InvariantCulture)+" 秒",v=>{settings.TurnDebounceMs=(int)Math.Round(v*1000.0);});

        WireToggle(chkShowAll,v=>{settings.ShowAllModels=v;});
        WireToggle(chkAvoidSidePane,v=>{settings.AvoidSidePane=v;});
        WireToggle(chkMiniPeek,v=>{settings.MiniPeek=v;});
        WireToggle(chkMiniQuotaPill,v=>{settings.MiniQuotaPill=v;});
        WireToggle(chkRecordSnapshots,v=>{settings.RecordAccountSnapshots=v;});
        WireToggle(chkWorkingPulse,v=>{settings.WorkingPulse=v;});
        WireToggle(chkMicroAnim,v=>{settings.MicroAnim=v;});
        WireToggle(chkCrawlerMode,v=>{settings.CrawlerMode=v;});
        WireToggle(chkSoulSync,v=>{settings.SyncSoulPersona=v;});
        WireToggle(chkTurnSound,v=>{settings.TurnCompleteSound=v;});
        WireToggle(chkTurnToast,v=>{settings.TurnCompleteToast=v;});
        WireToggle(chkApproval,v=>{settings.ApprovalAlert=v;});
        WireToggle(chkQuestion,v=>{settings.QuestionAlert=v;});
        WireToggle(chkRefill,v=>{settings.RefillToast=v;});

        testBtn.Click+=(s,e)=>{if(onTestToast!=null)onTestToast();};
        resetBtn.Click+=(s,e)=>ResetDefaults();
        doneBtn.Click+=(s,e)=>Close();
        Closed+=(s,e)=>{if(onApply!=null)onApply(true);};
    }

    Border WrapCard(UIElement child,Thickness margin){
        var card=new Border{Margin=margin,Padding=new Thickness(14,12,14,10),Child=child};
        if(!SystemParameters.HighContrast)card.SetResourceReference(StyleProperty,"EditorCard");
        else{card.BorderBrush=SystemColors.WindowTextBrush;card.BorderThickness=new Thickness(1);}
        return card;
    }

    TextBlock MakeSectionTitle(string text){
        var tb=new TextBlock{Text=text,FontSize=12,FontWeight=FontWeights.Bold,Margin=new Thickness(0,0,0,8)};
        if(!SystemParameters.HighContrast)tb.SetResourceReference(TextBlock.ForegroundProperty,"MenuAccent");
        return tb;
    }

    Border MakeDivider(){
        var sep=new Border{Height=1,Margin=new Thickness(0,6,0,8)};
        if(!SystemParameters.HighContrast)sep.SetResourceReference(Border.BackgroundProperty,"MenuSeparator");
        else sep.Background=SystemColors.GrayTextBrush;
        return sep;
    }

    DockPanel MakeSliderRow(string label,double min,double max,double step,double initial,out Slider slider,out TextBlock readout,Func<double,string> format){
        var row=new DockPanel{Margin=new Thickness(0,0,0,6)};
        var title=new TextBlock{Text=label,FontSize=13,Width=94,VerticalAlignment=VerticalAlignment.Center};
        readout=new TextBlock{
            Text=format(initial),Width=46,FontSize=12.5,FontFamily=BalanceCard.NumberFont,FontWeight=FontWeights.SemiBold,
            TextAlignment=TextAlignment.Right,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)
        };
        slider=new Slider{
            Minimum=min,Maximum=max,Value=Math.Max(min,Math.Min(max,initial)),
            TickFrequency=step,SmallChange=step,LargeChange=step*2,
            IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,VerticalAlignment=VerticalAlignment.Center
        };
        if(!SystemParameters.HighContrast)slider.SetResourceReference(StyleProperty,"WidgetSlider");
        AutomationProperties.SetName(slider,label);
        DockPanel.SetDock(title,Dock.Left);
        DockPanel.SetDock(readout,Dock.Right);
        row.Children.Add(title);
        row.Children.Add(readout);
        row.Children.Add(slider);
        return row;
    }

    DockPanel MakeToggleRow(string title,string desc,bool initial,out CheckBox toggle){
        var row=new DockPanel{Margin=new Thickness(0,0,0,8)};
        toggle=new CheckBox{IsChecked=initial,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0)};
        if(!SystemParameters.HighContrast)toggle.SetResourceReference(StyleProperty,"WidgetToggle");
        AutomationProperties.SetName(toggle,title);
        DockPanel.SetDock(toggle,Dock.Right);
        var textStack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        textStack.Children.Add(new TextBlock{Text=title,FontSize=13,FontWeight=FontWeights.SemiBold});
        var descBlock=new TextBlock{Text=desc,FontSize=11,Margin=new Thickness(0,1,0,0),TextWrapping=TextWrapping.Wrap};
        if(!SystemParameters.HighContrast)descBlock.SetResourceReference(TextBlock.ForegroundProperty,"MenuMuted");
        textStack.Children.Add(descBlock);
        row.Children.Add(toggle);
        row.Children.Add(textStack);
        return row;
    }

    void WireSlider(Slider slider,TextBlock readout,Func<double,string> format,Action<double> apply){
        slider.ValueChanged+=(s,e)=>{
            if(syncing)return;
            readout.Text=format(slider.Value);
            apply(slider.Value);
            if(onApply!=null)onApply(false);
        };
        slider.AddHandler(Thumb.DragCompletedEvent,new DragCompletedEventHandler((s,e)=>{if(!syncing && onApply!=null)onApply(true);}));
        slider.PreviewMouseLeftButtonUp+=(s,e)=>{if(!syncing && onApply!=null)onApply(true);};
        slider.PreviewKeyUp+=(s,e)=>{if(!syncing && onApply!=null)onApply(true);};
    }

    void WireToggle(CheckBox toggle,Action<bool> apply){
        RoutedEventHandler handler=(s,e)=>{
            if(syncing)return;
            apply(toggle.IsChecked==true);
            if(onApply!=null)onApply(true);
        };
        toggle.Checked+=handler;
        toggle.Unchecked+=handler;
    }

    void ResetDefaults(){
        var def=new AlertSettings();
        syncing=true;
        try{
            settings.RefillToast=def.RefillToast;
            settings.ApprovalAlert=def.ApprovalAlert;
            settings.QuestionAlert=def.QuestionAlert;
            settings.TurnCompleteSound=def.TurnCompleteSound;
            settings.TurnCompleteToast=def.TurnCompleteToast;
            settings.WorkingPulse=def.WorkingPulse;
            settings.MicroAnim=def.MicroAnim;
            settings.CrawlerMode=def.CrawlerMode;
            settings.PatrolLoop=def.PatrolLoop;
            settings.ShowAllModels=def.ShowAllModels;
            settings.AvoidSidePane=def.AvoidSidePane;
            settings.MiniPeek=def.MiniPeek;
            settings.MiniQuotaPill=def.MiniQuotaPill;
            settings.RecordAccountSnapshots=def.RecordAccountSnapshots;
            settings.SyncSoulPersona=def.SyncSoulPersona;
            settings.SoundVolume=def.SoundVolume;
            settings.UsageBubbleSeconds=def.UsageBubbleSeconds;
            settings.IdleBubbleSeconds=def.IdleBubbleSeconds;
            settings.TurnDebounceMs=def.TurnDebounceMs;

            sldUsageSec.Value=settings.UsageBubbleSeconds;valUsageSec.Text=settings.UsageBubbleSeconds+" 秒";
            sldIdleSec.Value=settings.IdleBubbleSeconds;valIdleSec.Text=settings.IdleBubbleSeconds+" 秒";
            sldVolume.Value=settings.SoundVolume;valVolume.Text=settings.SoundVolume+"%";
            sldDebounce.Value=settings.TurnDebounceMs/1000.0;valDebounce.Text=(settings.TurnDebounceMs/1000.0).ToString("0.0",CultureInfo.InvariantCulture)+" 秒";
            chkShowAll.IsChecked=settings.ShowAllModels;
            chkAvoidSidePane.IsChecked=settings.AvoidSidePane;
            chkMiniPeek.IsChecked=settings.MiniPeek;
            chkMiniQuotaPill.IsChecked=settings.MiniQuotaPill;
            chkRecordSnapshots.IsChecked=settings.RecordAccountSnapshots;
            chkWorkingPulse.IsChecked=settings.WorkingPulse;
            chkMicroAnim.IsChecked=settings.MicroAnim;
            chkCrawlerMode.IsChecked=settings.CrawlerMode;
            chkSoulSync.IsChecked=settings.SyncSoulPersona;
            chkTurnSound.IsChecked=settings.TurnCompleteSound;
            chkTurnToast.IsChecked=settings.TurnCompleteToast;
            chkApproval.IsChecked=settings.ApprovalAlert;
            chkQuestion.IsChecked=settings.QuestionAlert;
            chkRefill.IsChecked=settings.RefillToast;
        }finally{syncing=false;}
        if(onApply!=null)onApply(true);
    }
}
