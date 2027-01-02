using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

internal sealed class BalanceCard : StackPanel {
    internal const double ContentWidth=166;
    internal static readonly FontFamily BubbleFont=new FontFamily("Noto Sans SC, Microsoft YaHei UI, Segoe UI");
    internal static readonly FontFamily CardFont=new FontFamily("Noto Sans SC, Microsoft YaHei UI, Segoe UI");
    internal static readonly FontFamily NumberFont=new FontFamily("Bahnschrift, Segoe UI Variable Display, Noto Sans, Segoe UI");
    internal static readonly Brush Indigo=BrushOf("#283870");
    static readonly Brush TitleInk=BrushOf("#1E2452");
    static readonly Brush BodyInk=BrushOf("#2D3A64");
    static readonly Brush MutedInk=BrushOf("#6E7B9E");
    static readonly Brush TrackInk=BrushOf("#E4E9F4");
    static readonly Brush HighRing=BrushOf("#22A06B");
    static readonly Brush HighText=BrushOf("#1A7F54");
    static readonly Brush MidRing=BrushOf("#E59400");
    static readonly Brush MidText=BrushOf("#C87A00");
    static readonly Brush LowRing=BrushOf("#E5484D");
    static readonly Brush LowText=BrushOf("#D9383E");
    static readonly Brush LowPillBg=BrushOf("#FFE8E8");
    static readonly Brush ApprovePillBg=BrushOf("#F2EBFF");
    static readonly Brush ApproveAccent=BrushOf("#8C5BFF");
    static readonly Brush ApproveText=BrushOf("#6938DB");
    static readonly Brush UsagePillBg=BrushOf("#EDF4FF");
    static readonly Brush UsagePillBorder=BrushOf("#BFD8FF");
    static readonly Brush UsageDeltaInk=BrushOf("#1D5FD6");
    static readonly Brush CoralSpendRing=BrushOf("#F05A66");
    static readonly Brush CoralSpendLowRing=BrushOf("#FF8A93");
    static readonly Brush CoralSpendInk=BrushOf("#D94150");
    static readonly Brush HairlineInk=BrushOf("#E6ECF7");
    static readonly Brush WarnText=BrushOf("#B86B00");
    static readonly Brush SharedPillBg=BrushOf("#FFF4E5");
    static readonly Brush SharedPillBorder=BrushOf("#F0C27B");
    static readonly Brush RefillPillBg=BrushOf("#E7F8F0");
    static readonly Brush RefillPillBorder=BrushOf("#5BC893");
    static readonly Brush RefillText=BrushOf("#157A4F");
    static readonly Brush WeeklyDot=BrushOf("#D97706");
    static readonly Brush WeeklyPillBg=BrushOf("#FEF7E0");
    static readonly Brush WeeklyPillBorder=BrushOf("#F5C35B");
    static readonly Brush WeeklyPillText=BrushOf("#B45309");
    static readonly Brush WarnSurfaceBg=BrushOf("#FFF8E8");
    static readonly Brush NeutralPillBg=BrushOf("#EEF2FA");
    static readonly Brush InactiveTabInk=BrushOf("#5A658A");
    static readonly Brush CardSurfaceBg=BrushOf("#F7F9FE");
    static readonly Brush GeminiSparkBrush=CreateGeminiGradient();

    static Brush CreateGeminiGradient(){
        var g=new LinearGradientBrush(
            (Color)ColorConverter.ConvertFromString("#4285F4"),
            (Color)ColorConverter.ConvertFromString("#8E63F3"),
            new Point(0,0),new Point(1,1));
        g.Freeze();
        return g;
    }

    sealed class Countdown {
        internal TextBlock Block;
        internal DateTimeOffset Reset;
        internal string Prefix;
        internal bool CompactClock;
    }

    readonly List<Countdown> countdowns=new List<Countdown>();
    DateTimeOffset nextUpdate;

    static Brush BrushOf(string hex){
        var b=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);
        b.Freeze();
        return b;
    }

    BalanceCard(){
        Width=ContentWidth;
        TextElement.SetFontFamily(this,CardFont);
        TextElement.SetFontSize(this,12);
        TextElement.SetForeground(this,BodyInk);
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this,TextRenderingMode.ClearType);
    }

    internal static string Remaining(TimeSpan span){
        if(span<=TimeSpan.Zero)return "已到重置时间，待同步";
        if(span.TotalMinutes<1)return "不到1分钟后重置";
        var minutes=(long)Math.Ceiling(span.TotalMinutes);
        long hours=minutes/60,days=hours/24;
        string duration;
        if(days>0)duration=days+"天"+(hours%24>0?(hours%24)+"小时":"");
        else if(hours>0)duration=hours+"小时"+(minutes%60>0?(minutes%60)+"分钟":"");
        else duration=minutes+"分钟";
        return duration+"后重置";
    }

    internal static string RemainingWithClock(DateTimeOffset reset,DateTimeOffset now){
        string rel=Remaining(reset-now);
        if(reset<=now)return rel;
        var localNow=now.ToLocalTime();
        var localReset=reset.ToLocalTime();
        string clock;
        if(localReset.Date==localNow.Date)clock=localReset.ToString("HH:mm");
        else if(localReset.Date==localNow.Date.AddDays(1))clock="明日 "+localReset.ToString("HH:mm");
        else clock=localReset.ToString("M/d HH:mm");
        return rel+" · "+clock;
    }

    internal static string RemainingCompactWithClock(DateTimeOffset reset,DateTimeOffset now){
        var span=reset-now;
        if(span<=TimeSpan.Zero)return "已到点，待同步";
        string rel;
        if(span.TotalMinutes<1){
            rel="<1m";
        }else{
            var minutes=(long)Math.Ceiling(span.TotalMinutes);
            long hours=minutes/60,days=hours/24;
            if(days>0)rel=days+"天"+(hours%24>0?(hours%24)+"h":"");
            else if(hours>0)rel=hours+"h"+(minutes%60>0?(minutes%60).ToString("00")+"m":"");
            else rel=minutes+"m";
        }
        var localNow=now.ToLocalTime();
        var localReset=reset.ToLocalTime();
        string clock;
        if(localReset.Date==localNow.Date)clock=localReset.ToString("HH:mm");
        else if(localReset.Date==localNow.Date.AddDays(1))clock="明"+localReset.ToString("HH:mm");
        else clock=localReset.ToString("M/d HH:mm");
        return rel+" · "+clock;
    }

    static bool IsLow(decimal? fraction){return fraction.HasValue && fraction.Value<0.15m;}
    static Brush RingBrush(decimal fraction){return fraction<0.15m?LowRing:(fraction<0.40m?MidRing:HighRing);}
    static Brush ValueBrush(decimal? fraction){return !fraction.HasValue?TitleInk:(fraction.Value<0.15m?LowText:(fraction.Value<0.40m?MidText:HighText));}

    void AddReset(Panel parent,DateTimeOffset reset,TextAlignment alignment,string prefix="",bool low=false,double fontSize=10.5,double lineHeight=13,bool singleLine=false,double bottomMargin=1,bool compactClock=false,double? leftMargin=null,double rightMargin=2){
        double leftInset=leftMargin.HasValue?leftMargin.Value:(alignment==TextAlignment.Left?2:1);
        var caption=new TextBlock{
            FontSize=fontSize,
            LineHeight=lineHeight,
            LineStackingStrategy=LineStackingStrategy.BlockLineHeight,
            FontWeight=low?FontWeights.SemiBold:FontWeights.Normal,
            Foreground=low?LowText:MutedInk,
            Margin=new Thickness(leftInset,0,rightMargin,bottomMargin),
            TextAlignment=alignment,
            TextWrapping=singleLine?TextWrapping.NoWrap:TextWrapping.Wrap,
            TextTrimming=singleLine?TextTrimming.CharacterEllipsis:TextTrimming.None,
            ToolTip=reset.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
        };
        Typography.SetNumeralAlignment(caption,FontNumeralAlignment.Tabular);
        countdowns.Add(new Countdown{Block=caption,Reset=reset,Prefix=prefix??"",CompactClock=compactClock});
        parent.Children.Add(caption);
    }

    internal void UpdateCountdowns(DateTimeOffset now){
        if(countdowns.Count==0)return;
        if(now<nextUpdate && nextUpdate-now<=TimeSpan.FromSeconds(2))return;
        nextUpdate=now.AddSeconds(1);
        foreach(var item in countdowns){
            var text=item.Prefix+(item.CompactClock?RemainingCompactWithClock(item.Reset,now):RemainingWithClock(item.Reset,now));
            if(item.Block.Text!=text)item.Block.Text=text;
        }
    }

    internal static BalanceCard BuildApproval(){
        var card=new BalanceCard();
        var badgeRow=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        badgeRow.Children.Add(new Ellipse{Width=6,Height=6,Fill=ApproveAccent,Margin=new Thickness(0,0,5,0),VerticalAlignment=VerticalAlignment.Center});
        badgeRow.Children.Add(new TextBlock{Text="等待确认",FontSize=10.5,FontWeight=FontWeights.Bold,Foreground=ApproveText,VerticalAlignment=VerticalAlignment.Center});
        card.Children.Add(new Border{
            Background=ApprovePillBg,BorderBrush=ApproveAccent,BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(8),Padding=new Thickness(8,1.5,9,1.5),
            HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,4),Child=badgeRow
        });
        card.Children.Add(new TextBlock{
            Text="请求老大批准中...",FontSize=15.5,FontWeight=FontWeights.Bold,Foreground=TitleInk,
            TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,3)
        });
        card.Children.Add(new TextBlock{
            Text="请在主窗口点击 Allow / Deny",FontSize=10.5,Foreground=MutedInk,
            TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap
        });
        return card;
    }

    internal static BalanceCard BuildQuestion(){
        var card=new BalanceCard();
        var badgeRow=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        badgeRow.Children.Add(new Ellipse{Width=6,Height=6,Fill=ApproveAccent,Margin=new Thickness(0,0,5,0),VerticalAlignment=VerticalAlignment.Center});
        badgeRow.Children.Add(new TextBlock{Text="等你选择",FontSize=10.5,FontWeight=FontWeights.Bold,Foreground=ApproveText,VerticalAlignment=VerticalAlignment.Center});
        card.Children.Add(new Border{
            Background=ApprovePillBg,BorderBrush=ApproveAccent,BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(8),Padding=new Thickness(8,1.5,9,1.5),
            HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,4),Child=badgeRow
        });
        card.Children.Add(new TextBlock{
            Text="老大，请选方案...",FontSize=15.5,FontWeight=FontWeights.Bold,Foreground=TitleInk,
            TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,3)
        });
        card.Children.Add(new TextBlock{
            Text="请在对话卡片中选择选项",FontSize=10.5,Foreground=MutedInk,
            TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap
        });
        return card;
    }

    internal static BalanceCard BuildAgentMessage(string text){
        var card=new BalanceCard();
        var badgeRow=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        badgeRow.Children.Add(new Ellipse{Width=6,Height=6,Fill=UsageDeltaInk,Margin=new Thickness(0,0,5,0),VerticalAlignment=VerticalAlignment.Center});
        badgeRow.Children.Add(new TextBlock{Text="搭档播报",FontSize=10.5,FontWeight=FontWeights.Bold,Foreground=UsageDeltaInk,VerticalAlignment=VerticalAlignment.Center});
        card.Children.Add(new Border{
            Background=UsagePillBg,BorderBrush=UsagePillBorder,BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(8),Padding=new Thickness(8,1.5,9,1.5),
            HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,5),Child=badgeRow
        });
        card.Children.Add(new TextBlock{
            Text=text??"",FontSize=13.5,FontWeight=FontWeights.SemiBold,Foreground=TitleInk,
            TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,
            LineHeight=18,LineStackingStrategy=LineStackingStrategy.BlockLineHeight
        });
        return card;
    }

    internal static BalanceCard BuildRefill(List<RefillEvent> events){
        var card=new BalanceCard();
        var badgeRow=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        badgeRow.Children.Add(new Ellipse{Width=6,Height=6,Fill=HighRing,Margin=new Thickness(0,0,5,0),VerticalAlignment=VerticalAlignment.Center});
        badgeRow.Children.Add(new TextBlock{Text="满血复活",FontSize=10.5,FontWeight=FontWeights.Bold,Foreground=RefillText,VerticalAlignment=VerticalAlignment.Center});
        card.Children.Add(new Border{
            Background=RefillPillBg,BorderBrush=RefillPillBorder,BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(8),Padding=new Thickness(8,1.5,9,1.5),
            HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,4),Child=badgeRow
        });
        card.Children.Add(new TextBlock{
            Text="额度回满啦！",FontSize=16,FontWeight=FontWeights.Bold,Foreground=TitleInk,
            TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,3)
        });
        string names=events!=null && events.Count>0
            ?string.Join("、",events.Select(e=>e.Label).Distinct().ToArray())
            :"套餐额度";
        card.Children.Add(new TextBlock{
            Text=names+"已恢复至 100%",FontSize=11.5,Foreground=RefillText,FontWeight=FontWeights.SemiBold,
            TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap
        });
        return card;
    }

    internal static BalanceCard BuildWeeklyReset(List<RefillEvent> events){
        var card=new BalanceCard();
        bool early=events!=null && events.Any(e=>e.IsEarlyReset);
        var badgeRow=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        badgeRow.Children.Add(new Ellipse{Width=6,Height=6,Fill=WeeklyDot,Margin=new Thickness(0,0,5,0),VerticalAlignment=VerticalAlignment.Center});
        badgeRow.Children.Add(new TextBlock{
            Text=early?"官方提前重置":"每周额度重置",
            FontSize=10.5,FontWeight=FontWeights.Bold,Foreground=WeeklyPillText,VerticalAlignment=VerticalAlignment.Center
        });
        card.Children.Add(new Border{
            Background=WeeklyPillBg,BorderBrush=WeeklyPillBorder,BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(8),Padding=new Thickness(8,1.5,9,1.5),
            HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,3.5),Child=badgeRow
        });
        card.Children.Add(new TextBlock{
            Text=early?"收到每周额度重置！":"每周额度已重置！",
            FontSize=14.5,FontWeight=FontWeights.Bold,Foreground=TitleInk,
            TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,2.5)
        });
        string detail;
        if(events!=null && events.Count==1){
            var e=events[0];
            detail=e.Label+" "+RefillMonitor.FormatPercentValue(e.PreviousFraction)+" → "+RefillMonitor.FormatPercentValue(e.NewFraction);
        }else if(events!=null && events.Count>1){
            detail=string.Join("、",events.Select(e=>e.Label).Distinct().ToArray())+"已恢复";
        }else{
            detail="每周额度已恢复至 100%";
        }
        card.Children.Add(new TextBlock{
            Text=detail,FontSize=11.5,Foreground=WeeklyPillText,FontWeight=FontWeights.SemiBold,
            TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap
        });
        if(early && events!=null){
            var maxSaved=events.Where(e=>e.IsEarlyReset).Select(e=>e.SavedTime).DefaultIfEmpty(TimeSpan.Zero).Max();
            string savedText=RefillMonitor.FormatSavedSpan(maxSaved);
            if(savedText!=""){
                card.Children.Add(new TextBlock{
                    Text="比原计划提前 "+savedText,FontSize=10,Foreground=MutedInk,
                    TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.NoWrap,
                    TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,1.5,0,0)
                });
            }
        }
        return card;
    }

    internal static BalanceCard BuildSessionBoard(int activeTurns,List<MultiSession.WindowEntry> windows,Action<IntPtr> onActivate){
        var card=new BalanceCard();
        int waitingCount=windows==null?0:windows.Count(w=>w.WaitingApproval);
        string header=waitingCount>0
            ?string.Format("多任务聚合 · 待批 {0}",waitingCount)
            :(activeTurns>1?string.Format("并行运行中 · {0} 任务",activeTurns):"多窗口状态");
        var badgeRow=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        badgeRow.Children.Add(new Ellipse{
            Width=5.5,Height=5.5,Fill=waitingCount>0?MidRing:UsageDeltaInk,
            Margin=new Thickness(0,0,4,0),VerticalAlignment=VerticalAlignment.Center
        });
        badgeRow.Children.Add(new TextBlock{
            Text=header,FontSize=10,FontWeight=FontWeights.Bold,
            Foreground=waitingCount>0?WarnText:UsageDeltaInk,VerticalAlignment=VerticalAlignment.Center
        });
        card.Children.Add(new Border{
            Background=waitingCount>0?WarnSurfaceBg:UsagePillBg,
            BorderBrush=waitingCount>0?MidRing:UsagePillBorder,
            BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(7),
            Padding=new Thickness(7,1,8,1),HorizontalAlignment=HorizontalAlignment.Center,
            Margin=new Thickness(0,0,0,4),Child=badgeRow
        });
        if(windows!=null && windows.Count>0){
            int shown=0;
            foreach(var win in windows){
                if(shown>=3)break;
                shown++;
                var row=new DockPanel{LastChildFill=true};
                var actionTag=new Border{
                    Background=win.WaitingApproval?UsageDeltaInk:NeutralPillBg,
                    CornerRadius=new CornerRadius(4),Padding=new Thickness(5,1,5,1),
                    Margin=new Thickness(4,0,0,0),VerticalAlignment=VerticalAlignment.Center,
                    Child=new TextBlock{
                        Text=win.IsCurrent?"当前":"切窗",
                        FontSize=9.5,FontWeight=FontWeights.Bold,
                        Foreground=win.WaitingApproval?Brushes.White:TitleInk
                    }
                };
                DockPanel.SetDock(actionTag,Dock.Right);
                row.Children.Add(actionTag);
                var dot=new Ellipse{
                    Width=5,Height=5,
                    Fill=win.WaitingApproval?LowRing:(win.IsCurrent?HighRing:MutedInk),
                    Margin=new Thickness(0,0,4,0),VerticalAlignment=VerticalAlignment.Center
                };
                DockPanel.SetDock(dot,Dock.Left);
                row.Children.Add(dot);
                row.Children.Add(new TextBlock{
                    Text=string.IsNullOrWhiteSpace(win.Title)?"Antigravity 窗口":win.Title,
                    FontSize=10.5,FontWeight=win.WaitingApproval?FontWeights.Bold:FontWeights.SemiBold,
                    Foreground=TitleInk,TextTrimming=TextTrimming.CharacterEllipsis,
                    VerticalAlignment=VerticalAlignment.Center
                });
                var itemBorder=new Border{
                    Background=win.WaitingApproval?WarnSurfaceBg:CardSurfaceBg,
                    BorderBrush=win.WaitingApproval?MidRing:HairlineInk,
                    BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),
                    Padding=new Thickness(5,2.5,5,2.5),Margin=new Thickness(0,0,0,2.5),
                    Cursor=System.Windows.Input.Cursors.Hand,Child=row
                };
                IntPtr targetHwnd=win.Handle;
                itemBorder.MouseLeftButtonUp+=(s,e)=>{
                    e.Handled=true;
                    if(onActivate!=null)onActivate(targetHwnd);
                };
                card.Children.Add(itemBorder);
            }
            if(windows.Count>shown){
                card.Children.Add(new TextBlock{
                    Text=string.Format("另有 {0} 个窗口运行中",windows.Count-shown),
                    FontSize=9.5,Foreground=MutedInk,TextAlignment=TextAlignment.Center
                });
            }
        }else{
            card.Children.Add(new TextBlock{
                Text=activeTurns>1?string.Format("检测到 {0} 个并发对话正在运行",activeTurns):"暂无其他活跃窗口",
                FontSize=10.5,Foreground=MutedInk,TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap
            });
        }
        return card;
    }

    static UIElement BuildSparkle(double size,Brush fill){
        double c=size/2.0,r=size*0.48,k=0.24;
        var g=new StreamGeometry();
        using(var ctx=g.Open()){
            ctx.BeginFigure(new Point(c,c-r),true,true);
            ctx.QuadraticBezierTo(new Point(c+r*k,c-r*k),new Point(c+r,c),true,true);
            ctx.QuadraticBezierTo(new Point(c+r*k,c+r*k),new Point(c,c+r),true,true);
            ctx.QuadraticBezierTo(new Point(c-r*k,c+r*k),new Point(c-r,c),true,true);
            ctx.QuadraticBezierTo(new Point(c-r*k,c-r*k),new Point(c,c-r),true,true);
        }
        g.Freeze();
        return new Path{Data=g,Fill=fill,Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};
    }

    static bool TryParsePercentFraction(string text,out double fraction){
        fraction=0;
        if(string.IsNullOrWhiteSpace(text))return false;
        string s=text.Trim();
        if(s.StartsWith(TurnUsage.RemainingPrefix,StringComparison.Ordinal))
            s=s.Substring(TurnUsage.RemainingPrefix.Length).Trim();
        if(!s.EndsWith("%",StringComparison.Ordinal))return false;
        s=s.Substring(0,s.Length-1).Trim();
        bool less=s.StartsWith("<",StringComparison.Ordinal);
        bool greater=s.StartsWith(">",StringComparison.Ordinal);
        if(less || greater)s=s.Substring(1).Trim();
        decimal pct;
        if(!decimal.TryParse(s,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out pct))return false;
        if(less)pct=Math.Max(0.005m,pct*0.5m);
        else if(greater)pct=Math.Min(99.995m,pct);
        fraction=Math.Max(0.0,Math.Min(1.0,(double)(pct/100m)));
        return true;
    }

    static Path MakeArc(double size,double strokeWidth,double startFrac,double sweepFrac,Brush stroke,PenLineCap startCap,PenLineCap endCap){
        double c=size/2.0;
        double r=c-strokeWidth/2.0-0.3;
        double s=Math.Max(0.0,Math.Min(1.0,startFrac));
        double w=Math.Max(0.0,Math.Min(0.998,sweepFrac));
        double a0=s*2.0*Math.PI;
        double a1=(s+w)*2.0*Math.PI;
        var g=new StreamGeometry();
        using(var ctx=g.Open()){
            ctx.BeginFigure(new Point(c+r*Math.Sin(a0),c-r*Math.Cos(a0)),false,false);
            ctx.ArcTo(new Point(c+r*Math.Sin(a1),c-r*Math.Cos(a1)),new Size(r,r),0,w>0.5,SweepDirection.Clockwise,true,false);
        }
        g.Freeze();
        return new Path{
            Data=g,Stroke=stroke,StrokeThickness=strokeWidth,
            StrokeStartLineCap=startCap,StrokeEndLineCap=endCap
        };
    }

    static Grid BuildDualRing(double remFrac,double usedFrac,bool compact){
        double sz=compact?16.5:18.0;
        double strokeW=compact?2.6:2.8;
        var grid=new Grid{Width=sz,Height=sz,VerticalAlignment=VerticalAlignment.Center};
        grid.Children.Add(new Ellipse{Stroke=TrackInk,StrokeThickness=strokeW});
        Brush remBrush=RingBrush((decimal)remFrac);
        Brush spentBrush=remFrac<0.15?CoralSpendLowRing:CoralSpendRing;
        double clampedRem=Math.Max(0.0,Math.Min(1.0,remFrac));
        // Flat caps avoid inflating tiny arcs; keep a ~1px (~2.2%) minimum only so sub-1% spends stay visible.
        double visualUsed=usedFrac>0?Math.Max(usedFrac,0.022):0.0;
        if(clampedRem+visualUsed>0.995)clampedRem=Math.Max(0.0,0.995-visualUsed);
        if(clampedRem>0.005){
            grid.Children.Add(MakeArc(sz,strokeW,0.0,clampedRem,remBrush,PenLineCap.Flat,PenLineCap.Flat));
        }
        if(visualUsed>0.005){
            grid.Children.Add(MakeArc(sz,strokeW,clampedRem,visualUsed,spentBrush,PenLineCap.Flat,PenLineCap.Flat));
        }
        return grid;
    }

    static string ShortUsageLabel(string label){
        if(label=="五小时额度")return "五小时";
        if(label=="每周额度")return "每周";
        if(label=="Claude/GPT 五小时")return "Claude/GPT 5h";
        if(label=="Claude/GPT 每周")return "Claude/GPT 周";
        return label;
    }

    static UIElement BuildUsageHeader(string title,bool compact,string badgeText=null){
        var header=new StackPanel{
            Orientation=Orientation.Horizontal,
            HorizontalAlignment=HorizontalAlignment.Center,
            Margin=new Thickness(0,0,0,compact?3:5)
        };
        header.Children.Add(BuildSparkle(11.5,GeminiSparkBrush));
        header.Children.Add(new TextBlock{
            Text=title,FontSize=compact?12.5:13,FontWeight=FontWeights.Bold,
            LineHeight=14.5,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,
            Foreground=TitleInk,Margin=new Thickness(4,0,0,0),VerticalAlignment=VerticalAlignment.Center
        });
        if(!string.IsNullOrEmpty(badgeText)){
            header.Children.Add(new Border{
                Background=SharedPillBg,BorderBrush=SharedPillBorder,BorderThickness=new Thickness(0.8),
                CornerRadius=new CornerRadius(4),Padding=new Thickness(4,0.5,4,0.5),
                Margin=new Thickness(5,0,0,0),VerticalAlignment=VerticalAlignment.Center,
                Child=new TextBlock{
                    Text=badgeText,FontSize=9,FontWeight=FontWeights.SemiBold,Foreground=WarnText,
                    LineHeight=11,LineStackingStrategy=LineStackingStrategy.BlockLineHeight
                }
            });
        }
        return header;
    }

    static Border BuildUsageRow(string label,string amount,string remainingText,bool compact){
        string delta=amount.StartsWith("<",StringComparison.Ordinal)||amount.StartsWith("-",StringComparison.Ordinal)?amount:"-"+amount;
        var row=new DockPanel();
        double remFrac,usedFrac=0;
        bool hasRing=TryParsePercentFraction(remainingText,out remFrac) && TryParsePercentFraction(amount,out usedFrac);
        if(hasRing){
            var ring=BuildDualRing(remFrac,usedFrac,compact);
            DockPanel.SetDock(ring,Dock.Right);
            row.Children.Add(ring);
        }
        var right=new TextBlock{
            Text=delta,FontFamily=NumberFont,FontSize=compact?14:15.5,FontWeight=FontWeights.Bold,
            LineHeight=compact?16.5:18.5,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,
            Foreground=CoralSpendInk,VerticalAlignment=VerticalAlignment.Center,
            TextAlignment=TextAlignment.Right,
            Margin=new Thickness(4,0,hasRing?5.5:0,0)
        };
        Typography.SetNumeralAlignment(right,FontNumeralAlignment.Tabular);
        DockPanel.SetDock(right,Dock.Right);
        row.Children.Add(right);
        row.Children.Add(new TextBlock{
            Text=ShortUsageLabel(label),FontSize=compact?12.5:13.5,FontWeight=FontWeights.SemiBold,Foreground=BodyInk,
            LineHeight=compact?16.5:18.5,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,
            VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis
        });
        return new Border{
            Background=Brushes.Transparent,BorderThickness=new Thickness(0),
            Margin=new Thickness(3,0,3,0),Child=row
        };
    }

    static BalanceCard BuildStatusNotice(string[] lines,string sessionLine){
        var card=new BalanceCard();
        if(!string.IsNullOrEmpty(sessionLine))card.ToolTip=sessionLine;
        string primary=lines.FirstOrDefault(l=>!string.IsNullOrWhiteSpace(l) && !l.StartsWith("会话 ",StringComparison.Ordinal))??"";
        string title="本轮结算";
        Brush titleInk=TitleInk,sparkFill=GeminiSparkBrush;
        string displayPrimary=primary;
        if(primary.Contains("暂未观察到扣减")){
            title="本轮无扣减";titleInk=RefillText;sparkFill=HighRing;
            displayPrimary="本轮暂未观察到额度变动";
        }else if(primary.Contains("并行")){
            title="并行对话中";titleInk=WarnText;sparkFill=MidRing;
            displayPrimary="多条对话并行\n无法单独计算本轮消耗";
        }else if(primary.Contains("已刷新") || primary.Contains("分组有变化")){
            title="窗口已刷新";titleInk=UsageDeltaInk;
            displayPrimary="额度已刷新或分组变化\n无法计算本轮消耗";
        }else if(primary.Contains("缺少可比较的余额")){
            title="暂无对比基线";titleInk=UsageDeltaInk;
            displayPrimary="缺少起始快照\n暂无法计算本轮消耗";
        }
        var header=new StackPanel{
            Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,
            Margin=new Thickness(0,0,0,4)
        };
        header.Children.Add(BuildSparkle(12,sparkFill));
        header.Children.Add(new TextBlock{
            Text=title,FontSize=13.5,FontWeight=FontWeights.Bold,Foreground=titleInk,
            Margin=new Thickness(4,0,0,0),VerticalAlignment=VerticalAlignment.Center
        });
        card.Children.Add(header);
        card.Children.Add(new TextBlock{
            Text=displayPrimary,FontSize=11.5,FontWeight=FontWeights.Normal,Foreground=BodyInk,
            LineHeight=16,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,
            TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6,0,6,0)
        });
        foreach(string line in lines.Skip(1)){
            if(string.IsNullOrWhiteSpace(line) || line.StartsWith("会话 ",StringComparison.Ordinal))continue;
            card.Children.Add(new TextBlock{
                Text=line,FontSize=9.5,Foreground=WarnText,FontWeight=FontWeights.SemiBold,
                LineHeight=12.5,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,
                TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(10,2.5,10,0)
            });
        }
        return card;
    }

    internal static BalanceCard ForNotice(string text){
        if(string.IsNullOrEmpty(text))return null;
        var lines=text.Split('\n');
        string sessionLine=lines.FirstOrDefault(l=>l.StartsWith("会话 ",StringComparison.Ordinal));
        bool isSharedUsage=text.StartsWith(TurnUsage.SharedHeader+"\n",StringComparison.Ordinal);
        if(!text.StartsWith("本轮消耗\n",StringComparison.Ordinal) && !isSharedUsage){
            return sessionLine!=null?BuildStatusNotice(lines,sessionLine):null;
        }
        int entryCount=0;
        for(int i=1;i<lines.Length;i++){
            string line=lines[i];
            if(line.IndexOf(" · ",StringComparison.Ordinal)>0 &&
               !line.StartsWith(TurnUsage.ResetPrefix,StringComparison.Ordinal) &&
               !line.StartsWith(TurnUsage.RemainingPrefix,StringComparison.Ordinal) &&
               !line.StartsWith("会话 ",StringComparison.Ordinal))entryCount++;
        }
        bool compact=entryCount>1;
        var card=new BalanceCard();
        if(!string.IsNullOrEmpty(sessionLine))card.ToolTip=sessionLine;
        card.Children.Add(BuildUsageHeader("本轮消耗",compact,isSharedUsage?"含并发":null));
        int renderedEntries=0;
        for(int i=1;i<lines.Length;i++){
            string line=lines[i];
            if(line.StartsWith("会话 ",StringComparison.Ordinal))continue;
            int sep=line.IndexOf(" · ",StringComparison.Ordinal);
            if(sep>0 && !line.StartsWith(TurnUsage.ResetPrefix,StringComparison.Ordinal) &&
               !line.StartsWith(TurnUsage.RemainingPrefix,StringComparison.Ordinal)){
                renderedEntries++;
                string label=line.Substring(0,sep);
                string amount=line.Substring(sep+3);
                string remainingText=null;
                if(i+1<lines.Length && lines[i+1].StartsWith(TurnUsage.RemainingPrefix,StringComparison.Ordinal)){
                    remainingText=lines[++i];
                }
                card.Children.Add(BuildUsageRow(label,amount,remainingText,compact));
                bool hasNextEntry=renderedEntries<entryCount;
                double metaFont=compact?9.5:9.8;
                double metaLine=compact?12.0:13.0;
                double metaBottom=compact?(hasNextEntry?1.5:0.0):1.0;
                DateTimeOffset reset;
                if(i+1<lines.Length && lines[i+1].StartsWith(TurnUsage.ResetPrefix,StringComparison.Ordinal) &&
                   Quota.TryReset(lines[i+1].Substring(TurnUsage.ResetPrefix.Length),out reset)){
                    i++;
                    string shortRem=remainingText!=null?remainingText.Replace("剩余 ","余"):null;
                    card.AddReset(card,reset,TextAlignment.Left,shortRem!=null?shortRem+" · ":"",false,metaFont,metaLine,true,metaBottom,true,3,3);
                }else if(remainingText!=null){
                    var remBlock=new TextBlock{
                        Text=remainingText.Replace("剩余 ","余"),FontSize=metaFont,LineHeight=metaLine,
                        LineStackingStrategy=LineStackingStrategy.BlockLineHeight,
                        Foreground=MutedInk,
                        TextAlignment=TextAlignment.Left,TextWrapping=TextWrapping.NoWrap,
                        TextTrimming=TextTrimming.CharacterEllipsis,
                        Margin=new Thickness(3,0.5,3,metaBottom)
                    };
                    Typography.SetNumeralAlignment(remBlock,FontNumeralAlignment.Tabular);
                    card.Children.Add(remBlock);
                }
                if(compact && hasNextEntry){
                    card.Children.Add(new Border{Height=0.8,Background=HairlineInk,Margin=new Thickness(16,0.5,16,2)});
                }
                continue;
            }
            DateTimeOffset standaloneReset;
            if(line.StartsWith(TurnUsage.ResetPrefix,StringComparison.Ordinal) &&
               Quota.TryReset(line.Substring(TurnUsage.ResetPrefix.Length),out standaloneReset)){
                card.AddReset(card,standaloneReset,TextAlignment.Center,"",false,compact?9.5:9.8,compact?12.0:13.0,true,0);
            }else if(!string.IsNullOrWhiteSpace(line)){
                bool isPending=line.Contains("待结算");
                card.Children.Add(new TextBlock{
                    Text=line,TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,
                    FontSize=9.5,LineHeight=12,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,
                    Foreground=isPending?WarnText:MutedInk,
                    FontWeight=isPending?FontWeights.SemiBold:FontWeights.Normal,
                    Margin=new Thickness(6,1.5,6,0)
                });
            }
        }
        card.UpdateCountdowns(DateTimeOffset.UtcNow);
        return card;
    }

    static FrameworkElement Ring(decimal fraction){
        var ring=new Grid{Width=17,Height=17,Margin=new Thickness(5,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        ring.Children.Add(new Ellipse{Stroke=TrackInk,StrokeThickness=2.5});
        var color=RingBrush(fraction);
        if(fraction>=RefillMonitor.FullThreshold){
            ring.Children.Add(new Ellipse{Stroke=color,StrokeThickness=2.5});
        }else if(fraction>0m){
            double angle=(double)fraction*2*Math.PI,r=7.0;
            var arc=new StreamGeometry();
            using(var c=arc.Open()){
                c.BeginFigure(new Point(8.5,8.5-r),false,false);
                c.ArcTo(new Point(8.5+r*Math.Sin(angle),8.5-r*Math.Cos(angle)),new Size(r,r),0,fraction>.5m,SweepDirection.Clockwise,true,false);
            }
            arc.Freeze();
            ring.Children.Add(new Path{
                Data=arc,Stroke=color,StrokeThickness=2.5,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round
            });
        }
        return ring;
    }

    const string NoLineStart="，。！？、：；…—～·」』】）》〉”’.,!?;:)]}%";
    const string NoLineEnd="「『【（《〈“‘([{";

    struct QuoteBreak {
        internal int Offset,Columns,Hanging;
    }

    // Legal boundaries are independent of font size. Keep opening marks with
    // what follows and closing marks with the preceding text element.
    sealed class QuoteParagraph {
        readonly string text;
        readonly List<QuoteBreak> breaks=new List<QuoteBreak>{new QuoteBreak()};

        internal QuoteParagraph(string text){
            this.text=text;
            var starts=StringInfo.ParseCombiningCharacters(text);
            int columns=0,hanging=0;
            for(int i=0;i<starts.Length;i++){
                char c=text[starts[i]];
                bool narrow=c<128 || (c>='\uFF61' && c<='\uFFDC') || (c>='\uFFE8' && c<='\uFFEE');
                int width=narrow?1:2;
                columns+=width;
                hanging=NoLineStart.IndexOf(c)>=0?Math.Min(2,hanging+width):0;
                int next=i+1<starts.Length?starts[i+1]:text.Length;
                if(next==text.Length || (NoLineEnd.IndexOf(c)<0 && NoLineStart.IndexOf(text[next])<0))
                    breaks.Add(new QuoteBreak{Offset=next,Columns=columns,Hanging=hanging});
            }
        }

        string Slice(int first,int end){
            int start=breaks[first].Offset;
            return text.Substring(start,breaks[end].Offset-start);
        }

        internal bool AppendLines(List<string> lines,int budget,Func<int,string,bool> fits){
            if(text.Length==0)lines.Add("");
            for(int first=0;first<breaks.Count-1;){
                int end=first+1;
                while(end+1<breaks.Count && breaks[end+1].Columns-breaks[first].Columns-breaks[end+1].Hanging<=budget)
                    end++;
                // Weighted columns estimate the break. Real glyphs can be wider
                // or narrower, and the outside rows have a shorter chord.
                if(fits!=null){
                    while(end>first && !fits(lines.Count,Slice(first,end)))end--;
                    if(end==first)return false;
                    while(end+1<breaks.Count && fits(lines.Count,Slice(first,end+1)))end++;
                }
                lines.Add(Slice(first,end));
                first=end;
            }
            return true;
        }
    }

    static string[] QuoteParagraphs(string text){
        return (text??"").Replace("\r\n","\n").Replace('\r','\n').Split('\n');
    }

    internal static List<string> SplitQuoteLines(string text,int maxWeightedCols){
        return SplitQuoteLines(QuoteParagraphs(text).Select(p=>new QuoteParagraph(p)),maxWeightedCols,null);
    }

    static List<string> SplitQuoteLines(IEnumerable<QuoteParagraph> paragraphs,int maxWeightedCols,Func<int,string,bool> fits){
        var lines=new List<string>();
        int budget=Math.Max(4,maxWeightedCols);
        foreach(var paragraph in paragraphs)
            if(!paragraph.AppendLines(lines,budget,fits))return null;
        return lines;
    }

    static double QuoteChord(double maxWidth,double dy){
        return maxWidth*Math.Sqrt(Math.Max(0.45,1-dy*dy));
    }

    static bool FitsQuote(IEnumerable<string> lines,Func<string,FormattedText> measure,double maxWidth,double maxHeight){
        var metrics=lines.Select(measure).ToArray();
        double height=metrics.Sum(m=>m.Height);
        if(height>maxHeight)return false;
        double y=-height/2;
        foreach(var line in metrics){
            double dy=(2*y+line.Height)/maxHeight;
            if(line.Width>QuoteChord(maxWidth,dy))return false;
            y+=line.Height;
        }
        return true;
    }

    internal static double FitQuoteFontSize(string text,double preferredFontSize,double minFontSize,
            double maxWidth,double maxHeight,FontWeight weight,out string wrappedText){
        var face=new Typeface(BubbleFont,FontStyles.Normal,weight,FontStretches.Normal);
        var paragraphs=QuoteParagraphs(text);
        QuoteParagraph[] layout=null;
        for(double size=Math.Max(preferredFontSize,minFontSize);;size=Math.Max(minFontSize,size-0.5)){
            // A blank line still occupies one line box in the message TextBlock.
            Func<string,FormattedText> measure=line=>new FormattedText(line.Length==0?" ":line,
                CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,face,size,Brushes.Black,1.0);
            if(FitsQuote(paragraphs,measure,maxWidth,maxHeight)){
                wrappedText=size==preferredFontSize?text:string.Join("\n",paragraphs);
                return size;
            }
            if(layout==null)layout=paragraphs.Select(p=>new QuoteParagraph(p)).ToArray();
            int columns=(int)(maxWidth/(size*0.55));
            double lineHeight=measure("国").Height;
            // The unwrapped case was checked above. Try each taller centered
            // block, then verify its actual line heights including font fallback.
            for(int count=paragraphs.Length+1;count*lineHeight<=maxHeight;count++){
                var lines=SplitQuoteLines(layout,columns,(row,line)=>{
                    double dy=(2*row+1-count)*lineHeight/maxHeight;
                    return row<count && measure(line).Width<=QuoteChord(maxWidth,dy);
                });
                if(lines!=null && FitsQuote(lines,measure,maxWidth,maxHeight)){
                    wrappedText=string.Join("\n",lines);
                    return size;
                }
            }
            if(size==minFontSize){
                // An overfull quote at the minimum size must still retain every character.
                wrappedText=string.Join("\n",SplitQuoteLines(layout,columns,null));
                return size;
            }
        }
    }

    internal static string ShortGroupTabName(string name){
        if(string.IsNullOrWhiteSpace(name))return "套餐额度";
        string label=name.Trim();
        string lower=label.ToLowerInvariant();
        bool claude=lower.Contains("claude"),gpt=lower.Contains("gpt") || lower.Contains("openai");
        if(claude)return gpt?"Claude/GPT":"Claude";
        if(gpt)return "GPT";
        if(lower.Contains("gemini"))return "Gemini";
        foreach(string suffix in new[]{" Models"," Quota"," 额度"," 模型"}){
            if(label.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))
                label=label.Substring(0,label.Length-suffix.Length).TrimEnd();
        }
        if(label.Length<=10)return label;
        int end=9;
        if(char.IsHighSurrogate(label[end-1]) && char.IsLowSurrogate(label[end]))end--;
        return label.Substring(0,end).TrimEnd()+"…";
    }

    static bool IsThirdParty(Quota.Group group){
        return Quota.IsThirdPartyBucket(group.Name,null,null) ||
               (group.Name??"").IndexOf("openai",StringComparison.OrdinalIgnoreCase)>=0 ||
               group.Entries.Any(e=>Quota.IsThirdPartyBucket(e.GroupName,e.Id,e.Label) ||
                   ((e.Id??"")+" "+e.Label).IndexOf("openai",StringComparison.OrdinalIgnoreCase)>=0);
    }

    internal static int PickInitialGroupIndex(List<Quota.Group> groups,string activeModel,string preferredGroupName=null){
        if(groups==null || groups.Count<2)return 0;
        if(!string.IsNullOrWhiteSpace(preferredGroupName)){
            int preferred=groups.FindIndex(g=>g.Name==preferredGroupName);
            if(preferred>=0)return preferred;
        }
        string model=(activeModel??"").ToLowerInvariant();
        bool thirdParty=model.Contains("claude") || model.Contains("gpt") || model.Contains("openai");
        if(!thirdParty && !model.Contains("gemini") && !model.Contains("argon") && QuoteBook.NormalizeModelTag(model)==null)return 0;
        string target=thirdParty?(model.Contains("claude")?"Claude":"GPT"):"Gemini";
        int fallback=-1;
        for(int i=0;i<groups.Count;i++){
            if(IsThirdParty(groups[i])!=thirdParty)continue;
            if(ShortGroupTabName(groups[i].Name).Contains(target))return i;
            if(fallback<0)fallback=i;
        }
        return Math.Max(0,fallback);
    }

    // Keep the original heading/rows pairs and stable bucket indices for card
    // consumers. StackPanel measures the sum, while the visual order puts the
    // shared strip first and each optional caption under its own bucket.
    sealed class GroupPage : StackPanel {
        internal string GroupName;
        internal Border Pill;
        internal UIElement Header;
        internal readonly List<UIElement> Lines=new List<UIElement>();

        protected override Size ArrangeOverride(Size size){
            double y=0;
            if(Header!=null){
                y=Header.DesiredSize.Height;
                Header.Arrange(new Rect(0,0,size.Width,y));
            }
            foreach(var line in Lines){
                double h=line.DesiredSize.Height;
                line.Arrange(new Rect(0,y,size.Width,h));
                y+=h;
            }
            return size;
        }
    }

    List<GroupPage> tabGroups;
    StackPanel tabBar;
    Action<string> groupSelected;
    internal int SelectedGroupIndex {get;private set;}

    internal void SelectGroup(int index){
        if(tabGroups==null)return;
        index%=tabGroups.Count;
        if(index<0)index+=tabGroups.Count;
        var previous=tabGroups[SelectedGroupIndex];
        if(previous.Header!=null){
            if(index==SelectedGroupIndex)return;
            previous.Children.Remove(tabBar);
            previous.Header=null;
        }
        SelectedGroupIndex=index;
        var current=tabGroups[index];
        current.Header=tabBar;
        current.Children.Add(tabBar);
        foreach(var page in tabGroups){
            bool active=page==current;
            page.Visibility=active?Visibility.Visible:Visibility.Collapsed;
            page.Pill.Background=active?TitleInk:NeutralPillBg;
            TextElement.SetForeground(page.Pill,active?Brushes.White:InactiveTabInk);
            TextElement.SetFontWeight(page.Pill,active?FontWeights.Bold:FontWeights.SemiBold);
        }
        if(groupSelected!=null)groupSelected(current.GroupName);
    }

    Border MakeTab(Quota.Group group,int index,int count){
        bool compact=count>2;
        var content=new DockPanel{LastChildFill=true,VerticalAlignment=VerticalAlignment.Center};
        if(group.Entries.Any(e=>IsLow(e.Fraction))){
            var dot=new Ellipse{Width=4.8,Height=4.8,Fill=LowRing,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(3,0,0,0)};
            DockPanel.SetDock(dot,Dock.Right);
            content.Children.Add(dot);
        }
        content.Children.Add(new TextBlock{
            Text=ShortGroupTabName(group.Name),FontSize=compact?10.5:11.5,
            TextWrapping=TextWrapping.NoWrap,TextTrimming=TextTrimming.CharacterEllipsis,
            TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center
        });
        var pill=new Border{
            CornerRadius=new CornerRadius(10),Height=19,Padding=new Thickness(compact?4:8,0,compact?4:8,0),
            Margin=new Thickness(1.5,0,1.5,0),Cursor=System.Windows.Input.Cursors.Hand,
            ToolTip=group.Name,Child=content
        };
        pill.MouseLeftButtonDown+=(s,e)=>e.Handled=true;
        pill.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;SelectGroup(index);};
        return pill;
    }

    internal static BalanceCard Build(List<Quota.Group> groups){
        return Build(groups,null,null,null);
    }

    internal static BalanceCard Build(List<Quota.Group> groups,string activeModel,string preferredGroupName=null,Action<string> onGroupSelected=null){
        var list=new BalanceCard();
        if(groups==null || groups.Count==0)return list;
        bool multi=groups.Count>=2;
        if(multi){
            list.Background=Brushes.Transparent;
            list.tabGroups=new List<GroupPage>();
            list.tabBar=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,2)};
            list.PreviewMouseWheel+=(s,e)=>{
                e.Handled=true;
                list.SelectGroup(list.SelectedGroupIndex+(e.Delta<0?1:-1));
            };
        }
        for(int gi=0;gi<groups.Count;gi++){
            var group=groups[gi];
            var heading=new TextBlock{
                Text=string.IsNullOrWhiteSpace(group.Name)?"套餐额度":group.Name,
                FontFamily=NumberFont,FontWeight=FontWeights.Bold,FontSize=15.5,
                LineHeight=17.5,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,
                Foreground=TitleInk,TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,
                Margin=new Thickness(0,0,0,1)
            };
            list.Children.Add(heading);
            var page=multi?new GroupPage{GroupName=group.Name,Pill=list.MakeTab(group,gi,groups.Count)}:null;
            if(multi){
                heading.Visibility=Visibility.Collapsed;
                System.Windows.Automation.AutomationProperties.SetLabeledBy(page.Pill,heading);
                list.tabGroups.Add(page);
                list.tabBar.Children.Add(page.Pill);
            }
            StackPanel rows=page??new StackPanel();
            int bucketIndex=0;
            foreach(var item in group.Entries.Select(e=>new {Entry=e, Cycle=Quota.PeriodOf(e.Window,e.Label,e.Id)}).OrderBy(x=>x.Cycle)){
                var entry=item.Entry;
                bool low=IsLow(entry.Fraction);
                var row=new DockPanel{Margin=new Thickness(2,0,2,0)};
                if(entry.Fraction.HasValue){
                    var ring=Ring(entry.Fraction.Value);
                    DockPanel.SetDock(ring,Dock.Right);
                    row.Children.Add(ring);
                }
                var valueText=new TextBlock{
                    Text=entry.Value,FontFamily=NumberFont,FontSize=multi?(low?13:13.5):(low?14:15),FontWeight=FontWeights.Bold,
                    LineHeight=multi?15.5:17,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,
                    Foreground=ValueBrush(entry.Fraction),VerticalAlignment=VerticalAlignment.Center,
                    TextAlignment=TextAlignment.Right
                };
                Typography.SetNumeralAlignment(valueText,FontNumeralAlignment.Tabular);
                UIElement valueElement;
                if(low){
                    valueElement=new Border{
                        Background=LowPillBg,CornerRadius=new CornerRadius(4),
                        Padding=new Thickness(4,0,4,0),Margin=new Thickness(4,0,0,0),
                        VerticalAlignment=VerticalAlignment.Center,Child=valueText
                    };
                }else{
                    valueText.Margin=new Thickness(4,0,0,0);
                    valueElement=valueText;
                }
                DockPanel.SetDock(valueElement,Dock.Right);
                row.Children.Add(valueElement);
                string label=item.Cycle==Quota.Period.FiveHours?"五小时剩余":item.Cycle==Quota.Period.Weekly?"每周总剩余":entry.Label;
                row.Children.Add(new TextBlock{
                    Text=label,FontSize=multi?12.5:13.5,FontWeight=FontWeights.SemiBold,Foreground=BodyInk,
                    LineHeight=multi?15.5:17,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,
                    TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center
                });
                if(multi){
                    rows.Children.Insert(bucketIndex++,row);
                    page.Lines.Add(row);
                }else rows.Children.Add(row);
                DateTimeOffset reset;
                double metaFont=multi?10.0:10.5,metaLine=multi?12.0:13.0,metaBottom=multi?0.5:1.5;
                if(Quota.TryReset(entry.RawReset,out reset))
                    list.AddReset(rows,reset,TextAlignment.Left,"",low,metaFont,metaLine,true,metaBottom);
                else if(entry.Fraction>=0.9995m && string.IsNullOrWhiteSpace(entry.RawReset) &&
                        (item.Cycle==Quota.Period.FiveHours || item.Cycle==Quota.Period.Weekly)){
                    rows.Children.Add(new TextBlock{
                        Text="满额 · 使用后开始计时",FontSize=metaFont,LineHeight=metaLine,
                        LineStackingStrategy=LineStackingStrategy.BlockLineHeight,Foreground=MutedInk,
                        Margin=new Thickness(2,0,2,metaBottom)
                    });
                }else continue;
                if(multi)page.Lines.Add(rows.Children[rows.Children.Count-1]);
            }
            list.Children.Add(rows);
        }
        if(multi){
            list.SelectGroup(PickInitialGroupIndex(groups,activeModel,preferredGroupName));
            list.groupSelected=onGroupSelected;
        }
        list.UpdateCountdowns(DateTimeOffset.UtcNow);
        return list;
    }
}
