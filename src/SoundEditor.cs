using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

internal sealed class SoundEditor : EditorWindow {
    readonly CustomSounds settings;
    readonly CancellationTokenSource closing=new CancellationTokenSource();
    readonly DockPanel root=new DockPanel{Margin=new Thickness(18,14,18,16)};
    readonly TextBlock status=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,3,0,0)};
    readonly MediaPlayer previewPlayer=new MediaPlayer();
    readonly Action<int> onVolumeChanged,onVolumeCommit;
    readonly string defaultPressWav,defaultReleaseWav;
    int volumePercent,lastCommittedVolume;
    SoundClip press,release,turnComplete,approval,question;
    bool closed,committing;
    internal SoundEditor(CustomSounds settings,ResourceDictionary theme,bool dark,int initialVolume=100,Action<int> onVolumeChanged=null,Action<int> onVolumeCommit=null,string defaultPressWav=null,string defaultReleaseWav=null):base(theme,dark){
        this.settings=settings;
        this.onVolumeChanged=onVolumeChanged;
        this.onVolumeCommit=onVolumeCommit;
        this.defaultPressWav=defaultPressWav;
        this.defaultReleaseWav=defaultReleaseWav;
        volumePercent=Math.Max(0,Math.Min(100,initialVolume));
        lastCommittedVolume=volumePercent;
        press=settings.Press;
        release=settings.Release;
        turnComplete=settings.TurnComplete;
        approval=settings.Approval;
        question=settings.Question;
        Title="自定义音效与语音";Width=472;MinWidth=390;SizeToContent=SizeToContent.Height;ResizeMode=ResizeMode.CanMinimize;
        ApplyDefaultWorkAreaClamp();

        var header=new StackPanel{Margin=new Thickness(2,0,2,14)};
        header.Children.Add(new TextBlock{Text="音效与语音",FontSize=16,FontWeight=FontWeights.Bold});
        status.Text=(settings.Enabled?"当前已启用自定义配置 · ":"当前使用默认音效 · ")+"只换语音时，按下与松开留空自动保留默认点按声。";
        if(!SystemParameters.HighContrast)status.SetResourceReference(TextBlock.ForegroundProperty,"MenuMuted");
        header.Children.Add(status);
        DockPanel.SetDock(header,Dock.Top);
        root.Children.Add(header);

        var actions=new DockPanel{LastChildFill=false,Margin=new Thickness(0,12,0,0)};
        var save=MakeButton("保存自定义","QuoteAdd",new Thickness(16,6,16,6));
        var reset=MakeButton("恢复默认","GhostButton",new Thickness(4,6,10,6));
        DockPanel.SetDock(save,Dock.Right);actions.Children.Add(save);actions.Children.Add(reset);
        save.Click+=async(s,e)=>await Commit(true);
        reset.Click+=async(s,e)=>await Commit(false);
        DockPanel.SetDock(actions,Dock.Bottom);
        root.Children.Add(actions);

        var cards=new StackPanel();
        cards.Children.Add(Slot("按下时","默认小黄鸭按下声",press,clip=>press=clip,null,defaultPressWav));
        cards.Children.Add(Slot("松开时","默认小黄鸭松开声",release,clip=>release=clip,null,defaultReleaseWav));
        cards.Children.Add(Slot("任务完成语音","默认叮咚提示音",turnComplete,clip=>turnComplete=clip,ChimeKind.TurnComplete,null));
        cards.Children.Add(Slot("等待审批语音","默认轻柔提醒音",approval,clip=>approval=clip,ChimeKind.Approval,null));
        cards.Children.Add(Slot("选择题提问语音","默认提问提醒音",question,clip=>question=clip,ChimeKind.Question,null));
        cards.Children.Add(BuildVolumeCard());
        root.Children.Add(new ScrollViewer{
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            Content=cards
        });
        Content=root;
        previewPlayer.MediaOpened+=(s,e)=>{
            if(closed)return;
            try{previewPlayer.Volume=volumePercent/100.0;previewPlayer.Position=TimeSpan.Zero;previewPlayer.Play();}catch(Exception){}
        };
        Closed+=(s,e)=>{
            closed=true;
            CommitVolumeIfDirty();
            try{previewPlayer.Stop();previewPlayer.Close();}catch(Exception){}
            closing.Cancel();
            if(!committing)closing.Dispose();
        };
    }
    void CommitVolumeIfDirty(){
        if(volumePercent==lastCommittedVolume)return;
        lastCommittedVolume=volumePercent;
        if(onVolumeCommit!=null)onVolumeCommit(volumePercent);
    }
    Button MakeButton(string text,string styleKey,Thickness padding){
        var button=new Button{Content=text,Padding=padding};
        if(!SystemParameters.HighContrast)button.SetResourceReference(StyleProperty,styleKey);
        return button;
    }
    static UIElement BuildSpeakerIcon(bool muted){
        var g=new StreamGeometry();
        using(var ctx=g.Open()){
            ctx.BeginFigure(new Point(2,6),true,true);
            ctx.LineTo(new Point(5.5,6),true,false);
            ctx.LineTo(new Point(9.5,2.5),true,false);
            ctx.LineTo(new Point(9.5,13.5),true,false);
            ctx.LineTo(new Point(5.5,10),true,false);
            ctx.LineTo(new Point(2,10),true,false);
        }
        g.Freeze();
        var canvas=new Grid{Width=16,Height=16,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};
        var body=new System.Windows.Shapes.Path{Data=g};
        if(!SystemParameters.HighContrast)body.SetResourceReference(Shape.FillProperty,muted?"MenuMuted":"MenuAccent");
        else body.Fill=SystemColors.WindowTextBrush;
        canvas.Children.Add(body);
        if(!muted){
            var wave=new System.Windows.Shapes.Path{
                Data=Geometry.Parse("M 11.6,5.2 A 3.4,3.4 0 0 1 11.6,10.8 M 13.5,3.2 A 6.2,6.2 0 0 1 13.5,12.8"),
                StrokeThickness=1.4,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round
            };
            if(!SystemParameters.HighContrast)wave.SetResourceReference(Shape.StrokeProperty,"MenuAccent");
            else wave.Stroke=SystemColors.WindowTextBrush;
            canvas.Children.Add(wave);
        }else{
            var slash=new System.Windows.Shapes.Path{
                Data=Geometry.Parse("M 11.5,5.5 L 15,10.5 M 15,5.5 L 11.5,10.5"),
                StrokeThickness=1.5,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round
            };
            if(!SystemParameters.HighContrast)slash.SetResourceReference(Shape.StrokeProperty,"MenuCloseInk");
            else slash.Stroke=SystemColors.WindowTextBrush;
            canvas.Children.Add(slash);
        }
        return canvas;
    }
    Border BuildVolumeCard(){
        var frame=new Border{Margin=new Thickness(0,2,0,10),Padding=new Thickness(14,11,14,11)};
        if(!SystemParameters.HighContrast)frame.SetResourceReference(StyleProperty,"EditorCard");
        var row=new DockPanel();
        var iconHost=new ContentControl{VerticalAlignment=VerticalAlignment.Center,Content=BuildSpeakerIcon(volumePercent<=0)};
        var title=new TextBlock{Text="主音量",FontSize=13,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)};
        var readout=new TextBlock{Text=volumePercent+"%",Width=44,FontFamily=BalanceCard.NumberFont,FontSize=13,FontWeight=FontWeights.SemiBold,TextAlignment=TextAlignment.Right,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0)};
        if(!SystemParameters.HighContrast)readout.SetResourceReference(TextBlock.ForegroundProperty,"MenuInk");
        var slider=new Slider{Minimum=0,Maximum=100,Value=volumePercent,TickFrequency=5,SmallChange=5,LargeChange=10,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,VerticalAlignment=VerticalAlignment.Center};
        if(!SystemParameters.HighContrast)slider.SetResourceReference(StyleProperty,"WidgetSlider");
        AutomationProperties.SetName(slider,"主音量");
        slider.ValueChanged+=(s,e)=>{
            int prev=volumePercent;
            volumePercent=(int)Math.Round(slider.Value);
            readout.Text=volumePercent==0?"静音":(volumePercent+"%");
            if((prev==0)!=(volumePercent==0))iconHost.Content=BuildSpeakerIcon(volumePercent<=0);
            previewPlayer.Volume=volumePercent/100.0;
            if(onVolumeChanged!=null)onVolumeChanged(volumePercent);
        };
        slider.AddHandler(System.Windows.Controls.Primitives.Thumb.DragCompletedEvent,
            new System.Windows.Controls.Primitives.DragCompletedEventHandler((s,e)=>CommitVolumeIfDirty()));
        slider.PreviewMouseLeftButtonUp+=(s,e)=>CommitVolumeIfDirty();
        slider.PreviewKeyUp+=(s,e)=>CommitVolumeIfDirty();
        readout.Text=volumePercent==0?"静音":(volumePercent+"%");
        DockPanel.SetDock(iconHost,Dock.Left);
        DockPanel.SetDock(title,Dock.Left);
        DockPanel.SetDock(readout,Dock.Right);
        row.Children.Add(iconHost);
        row.Children.Add(title);
        row.Children.Add(readout);
        row.Children.Add(slider);
        frame.Child=row;
        return frame;
    }
    void PreviewClip(SoundClip clip,ChimeKind? defaultChime,string fallbackWav){
        try{
            previewPlayer.Stop();
            previewPlayer.Close();
        }catch(Exception){}
        if(volumePercent<=0)return;
        string path=null;
        if(clip!=null && !string.IsNullOrWhiteSpace(clip.Path) && File.Exists(clip.Path))path=clip.Path;
        else if(!string.IsNullOrWhiteSpace(fallbackWav) && File.Exists(fallbackWav))path=fallbackWav;
        if(path!=null){
            string ext=System.IO.Path.GetExtension(path);
            if(string.Equals(ext,".wav",StringComparison.OrdinalIgnoreCase)){
                // Use low-latency PCM SoundPlayer path for WAVs; WPF MediaPlayer (wmp.dll) often swallows short (<0.5s) WAVs during sink warm-up.
                DesktopAlert.GlobalVolumePercent=volumePercent;
                DesktopAlert.PlayWavFile(path,defaultChime??ChimeKind.TurnComplete);
                return;
            }
            try{
                previewPlayer.Volume=volumePercent/100.0;
                previewPlayer.Open(new Uri(System.IO.Path.GetFullPath(path)));
                return;
            }catch(Exception){}
        }
        if(defaultChime.HasValue)DesktopAlert.PlayChime(defaultChime.Value);
    }
    Border Slot(string title,string defaultHint,SoundClip original,Action<SoundClip> set,ChimeKind? defaultChime,string fallbackWav){
        var frame=new Border{Margin=new Thickness(0,0,0,10),Padding=new Thickness(14,11,14,11)};
        if(!SystemParameters.HighContrast)frame.SetResourceReference(StyleProperty,"EditorCard");
        var stack=new StackPanel();

        // Top row: slot title + status pill
        var head=new DockPanel();
        var badgeText=new TextBlock{FontSize=10.5,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
        var badge=new Border{CornerRadius=new CornerRadius(5),Padding=new Thickness(6,1.5,6,1.5),VerticalAlignment=VerticalAlignment.Center,Child=badgeText};
        DockPanel.SetDock(badge,Dock.Right);
        head.Children.Add(badge);
        head.Children.Add(new TextBlock{Text=title,FontSize=13.5,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
        stack.Children.Add(head);

        // Action row (must remain stack.Children[1] as DockPanel with Button("清空") for SoundAudit)
        var row=new DockPanel{Margin=new Thickness(0,7,0,0)};
        var clear=MakeButton("清空","GhostButton",new Thickness(8,4,8,4));
        if(!SystemParameters.HighContrast)clear.SetResourceReference(ForegroundProperty,"MenuCloseInk");
        var preview=MakeButton("试听","TintedButton",new Thickness(11,4,11,4));
        var choose=MakeButton("选择文件","QuoteButton",new Thickness(10,4,10,4));
        choose.MinHeight=28;
        AutomationProperties.SetName(choose,title+"选择音频文件");
        AutomationProperties.SetName(preview,"试听"+title);
        AutomationProperties.SetName(clear,"清空"+title+"的音效");
        clear.Margin=new Thickness(4,0,0,0);
        preview.Margin=new Thickness(6,0,0,0);
        DockPanel.SetDock(clear,Dock.Right);row.Children.Add(clear);
        DockPanel.SetDock(preview,Dock.Right);row.Children.Add(preview);
        DockPanel.SetDock(choose,Dock.Right);row.Children.Add(choose);

        var label=new TextBlock{TextTrimming=TextTrimming.CharacterEllipsis,FontSize=12,Margin=new Thickness(0,0,10,0),VerticalAlignment=VerticalAlignment.Center};
        row.Children.Add(label);stack.Children.Add(row);frame.Child=stack;

        bool hasDefaultAudio=defaultChime.HasValue || (!string.IsNullOrWhiteSpace(fallbackWav) && File.Exists(fallbackWav));
        SoundClip current=original;
        Action<SoundClip> select=clip=>{
            current=clip;set(clip);
            bool custom=clip!=null;
            label.Text=custom?clip.Name:defaultHint;
            label.ToolTip=custom?clip.Path:defaultHint;
            if(!SystemParameters.HighContrast){
                label.SetResourceReference(TextBlock.ForegroundProperty,custom?"MenuInk":"MenuMuted");
                badge.SetResourceReference(Border.BackgroundProperty,custom?"EditorSelected":"UsageTrack");
                badgeText.SetResourceReference(TextBlock.ForegroundProperty,custom?"MenuAccent":"MenuMuted");
            }
            badgeText.Text=custom?"已自定义":"默认";
            clear.IsEnabled=custom;
            clear.Visibility=custom?Visibility.Visible:Visibility.Collapsed;
            preview.IsEnabled=custom || hasDefaultAudio;
        };
        select(original);
        clear.Click+=(s,e)=>select(null);
        preview.Click+=(s,e)=>PreviewClip(current,defaultChime,fallbackWav);
        choose.Click+=(s,e)=>{
            var dialog=new OpenFileDialog{Title="选择"+title+"的音频",Filter="音频文件 (*.wav;*.mp3;*.m4a)|*.wav;*.mp3;*.m4a"};
            if(dialog.ShowDialog(this)==true)select(new SoundClip(dialog.FileName,System.IO.Path.GetFileName(dialog.FileName)));
        };
        return frame;
    }
    async Task Commit(bool enabled){
        if(closed)return;
        committing=true;root.IsEnabled=false;status.Text="正在保存音效…";
        try{previewPlayer.Stop();previewPlayer.Close();}catch(Exception){}
        try{
            await settings.SaveAsync(enabled,press,release,turnComplete,approval,question,closing.Token);
            if(!closed && !closing.IsCancellationRequested)Close();
        }catch(Exception e){
            if(!closed && !closing.IsCancellationRequested){
                status.Text="保存失败，请检查音频文件后重试。";status.ToolTip=e.Message;
            }
        }finally{
            committing=false;
            root.IsEnabled=true;
            if(closed)closing.Dispose();
        }
    }
}
