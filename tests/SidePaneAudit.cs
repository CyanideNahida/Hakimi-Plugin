using System;
using System.Collections.Generic;
using System.Windows;

internal static class SidePaneAudit {
    static void Check(bool value,string message){
        if(!value)throw new Exception(message);
    }
    internal static void Run(){
        TestCandidates();
        TestDock();
        TestMiniPeek();
        TestMiniQuota();
    }
    static void TestCandidates(){
        foreach(var client in new[]{new Size(1280,720),new Size(1920,1080)}){
            double w=client.Width,h=client.Height,minHeight=h*.35;
            var pane=new Rect(w-460,32,460,h-64);
            var input=new Rect(240,h-120,pane.Left-240+24,80);
            Check(SidePaneDetector.IsSidePaneCandidate(pane,client,null),"right sidecar without an input box");
            Check(SidePaneDetector.IsSidePaneCandidate(pane,client,input),"24 DIP input overlap is allowed");
            input.Width++;
            Check(!SidePaneDetector.IsSidePaneCandidate(pane,client,input),"pane overlaps the input box");
            Check(SidePaneDetector.IsSidePaneCandidate(new Rect(w-216,0,160,minHeight),client,null),
                "minimum pane size and 56 DIP right gap are inclusive");
            foreach(var invalid in new[]{
                new Rect(client),new Rect(240,0,w-240,h),new Rect(0,0,260,h),new Rect(w-12,0,12,h),
                new Rect(w-159,0,159,h),new Rect(w-460,0,460,minHeight-1),new Rect(w-217,0,160,h),
                Rect.Empty,new Rect(w-460,double.NaN,460,h),new Rect(double.PositiveInfinity,0,460,h),
                new Rect(w-460,0,460,double.PositiveInfinity)})
                Check(!SidePaneDetector.IsSidePaneCandidate(invalid,client,null),"invalid pane "+invalid+" in "+client);
        }
        var small=new Size(1000,400);
        var narrowInput=new Rect(20,300,300,70);
        Check(SidePaneDetector.IsSidePaneCandidate(new Rect(380,0,620,180),small,null),"absolute pane thresholds");
        Check(!SidePaneDetector.IsSidePaneCandidate(new Rect(379,0,621,180),small,Rect.Empty),"empty input uses Welcome guard");
        Check(!SidePaneDetector.IsSidePaneCandidate(new Rect(380,0,620,179),small,null),"absolute minimum pane height");
        Check(SidePaneDetector.IsSidePaneCandidate(new Rect(320,0,680,400),small,narrowInput),"input permits a wider sidecar");
        Check(!SidePaneDetector.IsSidePaneCandidate(new Rect(179,0,821,400),small,new Rect(0,0,170,80)),"reserve 180 DIPs");
        Check(HostSidePaneTracker.ShouldIgnoreElement(4242,4242,IntPtr.Zero,IntPtr.Zero),"ignore own QuotaBuddy process elements");
        Check(HostSidePaneTracker.ShouldIgnoreElement(1000,4242,new IntPtr(0xBEEF),new IntPtr(0xBEEF)),"ignore own child HWND");
        Check(!HostSidePaneTracker.ShouldIgnoreElement(1000,4242,new IntPtr(0xCAFE),new IntPtr(0xBEEF)),"allow foreign host pane elements");
    }
    static void TestDock(){
        var client=new Size(1280,720);
        var pane=new Rect(820,0,460,720);
        var candidates=new[]{new Rect(960,40,300,640),new Rect(client),pane};
        double inset=SidePaneDetector.ComputeRightInset(client,candidates,null);
        Check(inset==460 && SidePaneDetector.ComputeRightInset(client,candidates,null,16)==476,"margin adds to leftmost pane");
        Check(SidePaneDetector.ComputeRightInset(client,new[]{new Rect(client)},null,500)==300,"manual margin capped without pane");
        Check(SidePaneDetector.ComputeRightInset(client,candidates,null,-50)==460,"negative margin ignored");
        Check(SidePaneDetector.ComputeRightInset(client,new[]{new Rect(420,0,860,720)},null,300)==1100,"inset leaves 180 DIPs");
        Check(SidePaneDetector.ComputeRightInset(new Size(130,90),candidates,null,300)==0,"tiny client keeps its full width");
        Check(EdgeDock.UsableClient(client,2000).Width==160 && EdgeDock.UsableClient(new Size(120,90),100).Width==120 &&
            EdgeDock.UsableClient(client,-20)==new Rect(client),"usable width clamps independently of pane detection");

        var mascot=new Size(130,128);
        var bubble=new Size(224,162);
        var dock=new EdgeDock();
        Check(dock.Restore("Right",.625),"restore saved right dock");
        var full=EdgeDock.Travel(client,mascot);
        Check(full==EdgeDock.Travel(new Rect(client),mascot),"uninset travel matches legacy geometry");
        var original=dock.Position(full);
        var usable=EdgeDock.UsableClient(client,inset);
        var shifted=dock.Position(EdgeDock.Travel(usable,mascot));
        Check(shifted.X+mascot.Width==pane.Left-8 && shifted.Y==original.Y,"right dock follows pane without vertical movement");
        EdgeDock.BubbleTail tail;
        var speech=dock.PlaceBubble(shifted,usable,mascot,bubble,out tail);
        Check(tail==EdgeDock.BubbleTail.Original && usable.Contains(new Rect(speech,bubble)) &&
            speech==EdgeDock.Bubble(shifted,usable,mascot,bubble),"right bubble stays clear of pane");
        Check(dock.EdgeName=="Right" && dock.Fraction==.625,"temporary inset preserves saved dock");
        Check(dock.Position(EdgeDock.Travel(EdgeDock.UsableClient(client,0),mascot))==original &&
            original.X+mascot.Width==client.Width-8,"closing pane restores the right window edge");

        var translated=new Rect(90,200,820,720);
        var travel=EdgeDock.Travel(translated,mascot);
        Check(travel==new Rect(98,208,674,576),"travel honors usable origin");
        dock.Restore("Top",1);
        var top=dock.Position(travel);
        speech=dock.PlaceBubble(top,translated,mascot,bubble,out tail);
        Check(tail==EdgeDock.BubbleTail.TopLeft && speech.Y==top.Y+mascot.Height &&
            translated.Contains(new Rect(speech,bubble)),"top bubble points up in translated client");
        dock.PlaceBubble(dock.Position(full),client,mascot,bubble,out tail);
        Check(tail==EdgeDock.BubbleTail.Original,"legacy top tail remains unchanged");
        dock.Restore("Left",0);
        speech=dock.PlaceBubble(travel.TopLeft,translated,mascot,bubble,out tail);
        Check(tail==EdgeDock.BubbleTail.TopLeft && translated.Contains(new Rect(speech,bubble)),"translated left bubble");
    }
    static bool Collapse(bool enabled=true,bool patrol=false,string edge="Bottom",double fraction=0,bool shown=true,
        bool hovered=false,bool expanded=false,bool pressed=false,bool dragging=false,bool menu=false,
        bool approval=false,int waiting=0,bool closed=false){
        return MiniPeekHelper.ShouldCollapse(enabled,patrol,edge,fraction,shown,hovered,expanded,pressed,dragging,menu,approval,waiting,closed);
    }
    static void TestMiniPeek(){
        Check(Collapse() && !Collapse(edge:"Top",fraction:1),"only bottom-facing docks retract");
        foreach(string side in new[]{"Left","Right"})
            Check(Collapse(edge:side,fraction:.8) && !Collapse(edge:side,fraction:.799),"80 percent threshold on "+side);
        Check(!Collapse(enabled:false) && !Collapse(patrol:true) && !Collapse(shown:false) && !Collapse(closed:true),"inactive mini-peek");
        Check(!Collapse(hovered:true) && !Collapse(expanded:true) && !Collapse(pressed:true) &&
            !Collapse(dragging:true) && !Collapse(menu:true),"interaction keeps mascot visible");
        Check(!Collapse(approval:true) && !Collapse(waiting:1),"pending approvals keep mascot visible");
        Check(MiniPeekHelper.ComputePeekOffsetY(true,128)==74 && MiniPeekHelper.ComputePeekOffsetY(true,132)==77 &&
            MiniPeekHelper.ComputePeekOffsetY(false,128)==0,"58 percent retraction rounds to nearest DIP");
    }
    static void TestMiniQuota(){
        decimal fraction;
        Check(MiniPeekHelper.FormatMiniQuotaLabel(null,out fraction)=="" && fraction==1m,"no quota fallback");
        var primary=new Quota.Group{Name="Gemini Models"};
        var groups=new List<Quota.Group>{new Quota.Group{Name="Claude",Entries={new Quota.Entry{Id="5h",Fraction=.1m}}},primary};
        primary.Entries.Add(new Quota.Entry{Label="Weekly",Fraction=.92m});
        Check(MiniPeekHelper.FormatMiniQuotaLabel(groups,out fraction)=="92%" && fraction==.92m,"weekly-only primary group");
        primary.Entries.Add(new Quota.Entry{Window="QUOTA_WINDOW_5_HOURS",Fraction=.85m});
        Check(MiniPeekHelper.FormatMiniQuotaLabel(groups,out fraction)=="85% | 92%" && fraction==.85m,"five hours precedes weekly");
        primary.Entries.RemoveAt(0);
        primary.Entries[0].Fraction=0m;
        Check(MiniPeekHelper.FormatMiniQuotaLabel(groups,out fraction)=="0%" && fraction==0m,"zero balance remains visible");
    }
}
