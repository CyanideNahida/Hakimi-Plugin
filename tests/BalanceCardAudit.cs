using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

internal static class BalanceCardAudit {
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}

    static void TestSingleGroup(){
        var card=BalanceCard.Build(Quota.Groups(@"{""response"":{""buckets"":[{""bucketId"":""weekly"",""remainingAmount"":7}]}}"));
        Check(card.Children.Count==2 && card.Children[0] is TextBlock && card.Children[0].Visibility==Visibility.Visible,
            "Single group keeps the classic heading and rows");
        var rows=(StackPanel)card.Children[1];
        Check(rows.Children.Count==1 && rows.Children[0] is DockPanel &&
            ((TextBlock)((DockPanel)rows.Children[0]).Children[0]).Text=="7",
            "Single group keeps the first amount at the BubbleIdleAudit path without a tab strip");
    }

    static StackPanel CheckPage(BalanceCard card,int count,int selected){
        Check(card.Children.Count==2*count && card.SelectedGroupIndex==selected,"Selected quota group "+selected);
        for(int i=0;i<count;i++){
            Check(card.Children[2*i] is TextBlock && card.Children[2*i].Visibility==Visibility.Collapsed,
                "Tabbed group hides its individual heading");
            var page=(StackPanel)card.Children[2*i+1];
            Check(page.Visibility==(i==selected?Visibility.Visible:Visibility.Collapsed),"Only selected quota page is visible");
        }
        var current=(StackPanel)card.Children[2*selected+1];
        var tabs=current.Children.OfType<StackPanel>().Single();
        Check(tabs.Orientation==Orientation.Horizontal && tabs.Children.Count==count,"Horizontal group tabs");
        card.Measure(new Size(BalanceCard.ContentWidth,double.PositiveInfinity));
        card.Arrange(new Rect(card.DesiredSize));
        Check(tabs.ActualHeight>0 && current.Children[0].TranslatePoint(new Point(),current).Y>=tabs.ActualHeight,
            "Capsule strip sits above the selected quota rows");
        return tabs;
    }

    static void Wheel(BalanceCard card,int delta,int count,int expected){
        var args=new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,delta){RoutedEvent=Mouse.PreviewMouseWheelEvent};
        card.RaiseEvent(args);
        Check(args.Handled,"Group tab handles preview wheel");
        CheckPage(card,count,expected);
    }

    static void TestTabs(List<Quota.Group> groups){
        int count=groups.Count;
        var selections=new List<string>();
        var card=BalanceCard.Build(groups,"Claude Sonnet",count==3?groups[2].Name:null,selections.Add);
        var tabs=CheckPage(card,count,count-1);
        Check(selections.Count==0,"Initial tab selection does not notify the caller");
        for(int i=0;i<count;i++){
            var pill=(Border)tabs.Children[i];
            var content=(DockPanel)pill.Child;
            Check(pill.CornerRadius.TopLeft>=pill.Height/2 &&
                content.Children.OfType<TextBlock>().Single().Text==BalanceCard.ShortGroupTabName(groups[i].Name),
                "Rounded capsule with short name for "+groups[i].Name);
            var dots=content.Children.OfType<Ellipse>().ToList();
            Check(i==1?dots.Count==1 && dots[0].Fill.ToString()=="#FFE5484D":dots.Count==0,
                "Only a group with a bucket below 15% has a coral dot");
        }
        var click=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
            RoutedEvent=UIElement.MouseLeftButtonUpEvent
        };
        tabs.Children[0].RaiseEvent(click);
        Check(click.Handled && selections.SequenceEqual(new[]{groups[0].Name}),"Tab click handled and reported by group name");
        CheckPage(card,count,0);
        Wheel(card,120,count,count-1);
        Wheel(card,-120,count,0);
        Check(selections.SequenceEqual(new[]{groups[0].Name,groups[count-1].Name,groups[0].Name}),
            "Wheel wraps in both directions and reports the selected groups");
    }

    static void CheckBreaks(string original,IList<string> lines){
        Check(string.Concat(lines)==original,"Wrapping preserves every quote character");
        foreach(string line in lines){
            Check(line.Length>0 && "，。！？、：；…—～·」』】）》〉”’.,!?;:)]}%".IndexOf(line[0])<0 &&
                "「『【（《〈“‘([{".IndexOf(line[line.Length-1])<0,"Illegal punctuation break in "+line);
            Check(!char.IsLowSurrogate(line[0]) && !char.IsHighSurrogate(line[line.Length-1]),
                "Wrapping split a surrogate pair in "+line);
        }
    }

    static void TestQuoteLines(){
        Check(BalanceCard.SplitQuoteLines("甲\r\n乙\r\r丙\n",6).SequenceEqual(new[]{"甲","乙","","丙",""}),
            "Normalize CRLF and CR, preserving empty and trailing lines");
        Check(BalanceCard.SplitQuoteLines("abｶﾅ漢Ａ🌟",1).SequenceEqual(new[]{"abｶﾅ","漢Ａ","🌟"}),
            "Four-column minimum and half-width, full-width and supplementary characters");
        Check(BalanceCard.SplitQuoteLines("abc🌟de",4).SequenceEqual(new[]{"abc","🌟de"}),
            "A supplementary character occupies two columns");
        Check(BalanceCard.SplitQuoteLines("甲乙，丙丁",4).SequenceEqual(new[]{"甲乙，","丙丁"}),
            "A single full-width comma may hang by two columns");
        Check(BalanceCard.SplitQuoteLines("甲乙！」丙",4).SequenceEqual(new[]{"甲","乙！」","丙"}),
            "Pull a token down when the closing marks exceed the hanging allowance");
        Check(BalanceCard.SplitQuoteLines("甲乙「丙丁」",6).SequenceEqual(new[]{"甲乙","「丙丁」"}),
            "Keep opening quotation marks with the following text");
        const string sample="小猫说：「看，🌟亮了！」『真的？』【星星】（月亮）“晚安……”明天再见。";
        for(int cols=4;cols<=20;cols++)CheckBreaks(sample,BalanceCard.SplitQuoteLines(sample,cols));
    }

    static void CheckUnchanged(string quote,double preferred){
        string wrapped;
        double size=BalanceCard.FitQuoteFontSize(quote,preferred,11.5,166,83,FontWeights.Bold,out wrapped);
        Check(size==preferred && wrapped==quote,"Preserve fitting quote and exact preferred size for "+quote);
    }

    static void CheckLongQuote(string quote){
        const double preferred=19.5;
        string wrapped;
        double size=BalanceCard.FitQuoteFontSize(quote,preferred,11.5,166,83,FontWeights.Bold,out wrapped);
        string[] lines=wrapped.Split('\n');
        Check(quote.Length>=45 && lines.Length>1 && size>=11.5 && size<preferred,"Shrink and wrap a long CJK quote");
        CheckBreaks(quote,lines);
        var face=new Typeface(BalanceCard.BubbleFont,FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
        var measured=lines.Select(line=>new FormattedText(line,CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,face,size,Brushes.Black,1.0)).ToArray();
        double height=measured.Sum(line=>line.Height);
        Check(height<=83,"Quote height exceeds the bubble at "+size);
        double top=(83-height)/2;
        foreach(var line in measured){
            double dy=(top+line.Height/2-41.5)/41.5;
            double chord=166*Math.Sqrt(Math.Max(0.45,1-dy*dy));
            Check(line.Width<=chord+0.001,"Quote width "+line.Width+" exceeds oval chord "+chord);
            top+=line.Height;
        }
    }

    static void TestQuoteFit(){
        CheckUnchanged("降级文字",16.5);
        CheckUnchanged("新的一句！",19.5);
        CheckUnchanged("春风又绿江南岸\r\n明月何时照我还",19.5);
        string wrapped;
        Check(BalanceCard.FitQuoteFontSize("春风又绿江南岸，明月何时照我还？",16.5,11.5,166,83,
            FontWeights.SemiBold,out wrapped)==16.5 && wrapped.Contains("\n"),"Wrap before reducing the preferred size");
        var face=new Typeface(BalanceCard.BubbleFont,FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
        var line=new FormattedText("晚安",CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,face,16.5,Brushes.Black,1.0);
        double size=BalanceCard.FitQuoteFontSize("晚安\r\n晚安",19.5,11.5,166,2*line.Height,FontWeights.Bold,out wrapped);
        Check(size==16.5 && wrapped=="晚安\n晚安","Choose the largest half-step that fits both explicit lines");
        CheckLongQuote("清晨的第一缕阳光落在窗台上，微风翻过书页，带来一阵淡淡的花香。今天也要记得好好照顾自己呀！");
        CheckLongQuote("「先别着急，」小猫抬起头说，「窗外还有好多星星在等你，等你准备好了，我们就一起出发去看星星吧！」");
    }

    internal static void Run(){
        TestQuoteLines();
        TestQuoteFit();
        TestSingleGroup();
        var groups=Quota.Groups(@"{""response"":{""groups"":[
            {""displayName"":""Gemini Models"",""buckets"":[{""bucketId"":""weekly"",""remainingFraction"":0.15}]},
            {""displayName"":""Claude and GPT models"",""buckets"":[{""bucketId"":""5h"",""remainingFraction"":0.9},{""bucketId"":""weekly"",""remainingFraction"":0.14}]},
            {""displayName"":""Extra"",""buckets"":[{""bucketId"":""extra"",""remainingFraction"":0.75}]}
        ]}}",true);
        TestTabs(groups.GetRange(0,2));
        TestTabs(groups);
        Check(BalanceCard.ShortGroupTabName(groups[0].Name)=="Gemini" &&
            BalanceCard.ShortGroupTabName(groups[1].Name)=="Claude/GPT","Short model group labels");
        Check(BalanceCard.ShortGroupTabName("12345678🌟XYZ")=="12345678…","Tab truncation preserves surrogate pairs");
        // Put a different group first so the default index cannot pass either model check.
        groups.Reverse();
        foreach(string model in new[]{"Gemini Neon High","Orchestrator (Gemini Neon)","Gemini Helium"})
            Check(BalanceCard.PickInitialGroupIndex(groups,model)==2,"Select Gemini for "+model);
        foreach(string model in new[]{"Claude Sonnet","GPT-4o"})
            Check(BalanceCard.PickInitialGroupIndex(groups,model)==1,"Select Claude/GPT for "+model);
        Check(BalanceCard.PickInitialGroupIndex(groups,"Gemini Helium",groups[1].Name)==1,"Preferred group overrides active model");
    }
}
