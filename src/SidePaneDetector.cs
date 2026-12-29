using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;

internal static class SidePaneDetector {
    internal static bool ValidViewport(Size size) {
        return size.Width>0 && size.Width<double.PositiveInfinity &&
               size.Height>0 && size.Height<double.PositiveInfinity;
    }
    static bool Finite(double value) {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
    internal static bool IsSidePaneCandidate(Rect candidateDip,Size viewportDip,Rect? inputBoxDip) {
        if(!ValidViewport(viewportDip) || candidateDip.IsEmpty ||
           !Finite(candidateDip.Left) || !Finite(candidateDip.Top) ||
           !Finite(candidateDip.Right) || !Finite(candidateDip.Bottom))return false;
        if(candidateDip.Width<160 || candidateDip.Height<Math.Max(180,viewportDip.Height*0.35) ||
           candidateDip.Right<viewportDip.Width-56 || candidateDip.Width>viewportDip.Width-180)return false;
        if(inputBoxDip.HasValue && inputBoxDip.Value.Width>0)
            return candidateDip.Left>=120 && candidateDip.Left>=inputBoxDip.Value.Right-24;
        return candidateDip.Left>=Math.Max(380,viewportDip.Width*0.32) && candidateDip.Width<=viewportDip.Width*0.68;
    }
    internal static double ComputeRightInset(Size viewportDip,IEnumerable<Rect> candidatesDip,Rect? inputBoxDip,
                                            double manualSafeMarginDip=0) {
        if(!ValidViewport(viewportDip))return 0;
        double minLeft=viewportDip.Width;
        if(candidatesDip!=null){
            foreach(var candidate in candidatesDip)
                if(candidate.Left<minLeft && IsSidePaneCandidate(candidate,viewportDip,inputBoxDip))minLeft=candidate.Left;
        }
        double margin=manualSafeMarginDip>0?Math.Min(300,manualSafeMarginDip):0;
        return Math.Min(viewportDip.Width-minLeft+margin,Math.Max(0,viewportDip.Width-180));
    }
}

internal sealed class HostSidePaneTracker {
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X,Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left,Top,Right,Bottom; }
    delegate bool EnumProc(IntPtr hwnd,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr host,EnumProc callback,IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd,StringBuilder name,int capacity);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out RECT rect);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out RECT rect);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd,ref POINT point);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);

    static readonly int CurrentPid=Process.GetCurrentProcess().Id;
    readonly Stopwatch cooldown=new Stopwatch();
    IntPtr lastHost;
    Size lastClient;
    Task<List<Rect>> pending;
    List<Rect> candidates;

    internal static bool ShouldIgnoreElement(int processId,int selfPid,IntPtr nativeHandle,IntPtr selfHwnd) {
        return processId==selfPid || (selfHwnd!=IntPtr.Zero && nativeHandle==selfHwnd);
    }

    // Called by the dispatcher. Only the worker touches UIA, and at most one probe is in flight.
    internal double GetRightInset(IntPtr host,Size clientDip,Rect? inputBoxDip=null,double manualSafeMarginDip=0,IntPtr selfHwnd=default(IntPtr)) {
        bool changed=host!=lastHost || Math.Abs(clientDip.Width-lastClient.Width)>1 ||
                                      Math.Abs(clientDip.Height-lastClient.Height)>1;
        if(changed)candidates=null;
        if(pending!=null && pending.IsCompleted){
            if(!changed && pending.Status==TaskStatus.RanToCompletion)candidates=pending.Result;
            pending=null;
        }
        if(pending==null && host!=IntPtr.Zero && SidePaneDetector.ValidViewport(clientDip) &&
           (changed || cooldown.Elapsed.TotalSeconds>=2.0)){
            lastHost=host;
            lastClient=clientDip;
            cooldown.Restart();
            pending=Task.Run(()=>Probe(host,clientDip,selfHwnd));
        }
        return SidePaneDetector.ComputeRightInset(clientDip,candidates,inputBoxDip,manualSafeMarginDip);
    }

    // HWND and UIA bounds are both screen pixels. The host may be on a negative-origin monitor.
    internal static Rect ToClientDip(Rect screenPx,Rect clientPx,Size clientDip) {
        if(screenPx.IsEmpty)return Rect.Empty;
        screenPx.Offset(-clientPx.X,-clientPx.Y);
        screenPx.Scale(clientDip.Width/clientPx.Width,clientDip.Height/clientPx.Height);
        return screenPx;
    }
    internal static List<Rect> Probe(IntPtr host,Size clientDip,IntPtr selfHwnd=default(IntPtr)) {
        var result=new List<Rect>();
        RECT client;
        var origin=new POINT();
        if(!IsWindowVisible(host) || !GetClientRect(host,out client) || client.Right<=0 || client.Bottom<=0 ||
           !ClientToScreen(host,ref origin))return result;
        var clientPx=new Rect(origin.X,origin.Y,client.Right,client.Bottom);
        var name=new StringBuilder(64);
        EnumChildWindows(host,(child,data)=>{
            int childPid;
            GetWindowThreadProcessId(child,out childPid);
            if(ShouldIgnoreElement(childPid,CurrentPid,child,selfHwnd))return true;
            if(!IsWindowVisible(child) || GetClassName(child,name,name.Capacity)==0)return true;
            string kind=name.ToString();
            if(kind!="WebContentsView" && kind!="Chrome_RenderWidgetHostHWND")return true;
            RECT r;
            if(GetWindowRect(child,out r) && r.Right>r.Left && r.Bottom>r.Top)
                result.Add(ToClientDip(new Rect(r.Left,r.Top,r.Right-r.Left,r.Bottom-r.Top),clientPx,clientDip));
            return true;
        },IntPtr.Zero);
        // A disappearing provider must not discard native candidates.
        try{ReadAutomation(host,clientPx,clientDip,selfHwnd,result);}catch(Exception){}
        return result;
    }
    static void ReadAutomation(IntPtr host,Rect clientPx,Size clientDip,IntPtr selfHwnd,List<Rect> result) {
        var root=AutomationElement.FromHandle(host);
        if(root==null)return;
        var containers=new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Pane),
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Document),
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Group));
        var cache=new CacheRequest();
        cache.Add(AutomationElement.BoundingRectangleProperty);
        cache.Add(AutomationElement.ControlTypeProperty);
        cache.Add(AutomationElement.IsOffscreenProperty);
        cache.Add(AutomationElement.ProcessIdProperty);
        cache.Add(AutomationElement.NativeWindowHandleProperty);
        // Walk layout wrappers breadth first. Groups are traversal nodes only.
        var parents=new Queue<AutomationElement>();
        parents.Enqueue(root);
        int queries=12,nodes=64;
        using(cache.Activate()){
            for(int depth=0;depth<4 && parents.Count>0;depth++){
                for(int count=parents.Count;count>0;count--){
                    if(queries--==0)break;
                    var parent=parents.Dequeue();
                    try{
                        foreach(AutomationElement child in parent.FindAll(TreeScope.Children,containers)){
                            if(nodes--==0)break;
                            var props=child.Cached;
                            if(props.IsOffscreen || ShouldIgnoreElement(props.ProcessId,CurrentPid,new IntPtr(props.NativeWindowHandle),selfHwnd))
                                continue;
                            if(props.ControlType==ControlType.Pane || props.ControlType==ControlType.Document)
                                result.Add(ToClientDip(props.BoundingRectangle,clientPx,clientDip));
                            parents.Enqueue(child);
                        }
                    }catch(Exception){} // Continue with other branches if this element vanished.
                }
                if(queries<=0 || nodes<=0)break;
            }
            // Embedded Electron sidebars (webview/iframe panes) appear as Document descendants beyond depth 4.
            try{
                var docCond=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Document);
                int docs=16;
                foreach(AutomationElement doc in root.FindAll(TreeScope.Descendants,docCond)){
                    if(docs--==0)break;
                    var props=doc.Cached;
                    if(props.IsOffscreen || ShouldIgnoreElement(props.ProcessId,CurrentPid,new IntPtr(props.NativeWindowHandle),selfHwnd))
                        continue;
                    result.Add(ToClientDip(props.BoundingRectangle,clientPx,clientDip));
                }
            }catch(Exception){}
        }
    }
}

internal static class MiniPeekHelper {
    internal static bool IsBottomDockedForPeek(string edgeName,double fraction) {
        return edgeName=="Bottom" || ((edgeName=="Left" || edgeName=="Right") && fraction>=0.80);
    }
    internal static bool ShouldCollapse(bool enabled,bool isPatrolSkin,string edgeName,double fraction,bool shown,
                                        bool hovered,bool expanded,bool pressed,bool dragging,bool menuOpen,
                                        bool approvalPending,int bgWaitingCount,bool closed) {
        return enabled && !isPatrolSkin && IsBottomDockedForPeek(edgeName,fraction) && shown && !closed &&
               !hovered && !expanded && !pressed && !dragging && !menuOpen && !approvalPending && bgWaitingCount==0;
    }
    internal static double ComputePeekOffsetY(bool collapsed,double buttonHeight) {
        return collapsed?Math.Round(buttonHeight*0.58):0.0;
    }
    static string Percent(decimal fraction) {
        return (fraction*100m).ToString("0",CultureInfo.InvariantCulture)+"%";
    }
    internal static string FormatMiniQuotaLabel(List<Quota.Group> groups,out decimal primaryFraction) {
        primaryFraction=1m;
        if(groups==null)return "";
        var primary=groups.Find(g=>g!=null && !Quota.IsThirdPartyBucket(g.Name,null,null)) ?? groups.Find(g=>g!=null);
        if(primary==null)return "";
        decimal? five=null,weekly=null;
        foreach(var entry in primary.Entries){
            if(entry==null || !entry.Fraction.HasValue)continue;
            var period=Quota.PeriodOf(entry.Window,entry.Label,entry.Id);
            if(period==Quota.Period.FiveHours && !five.HasValue)five=entry.Fraction;
            if(period==Quota.Period.Weekly && !weekly.HasValue)weekly=entry.Fraction;
            if(five.HasValue && weekly.HasValue)break;
        }
        if(!five.HasValue && !weekly.HasValue)return "";
        primaryFraction=five ?? weekly.Value;
        string label=Percent(primaryFraction);
        return five.HasValue && weekly.HasValue?label+" | "+Percent(weekly.Value):label;
    }
}
