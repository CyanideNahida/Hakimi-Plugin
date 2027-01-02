using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal class EditorWindow : Window {
    const int DwmwaUseImmersiveDarkMode=20;
    const int DwmwaUseImmersiveDarkModeBefore20H1=19;
    const int WmNcActivate=0x0086;
    const uint MonitorDefaultToNearest=2;
    static readonly int OsBuild=Environment.OSVersion.Version.Build;
    [StructLayout(LayoutKind.Sequential)] internal struct Win32Rect { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo {
        public int cbSize;
        public Win32Rect rcMonitor;
        public Win32Rect rcWork;
        public uint dwFlags;
    }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr z,int x,int y,int cx,int cy,uint flags);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Win32Rect rect);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
    static ImageSource cachedIcon;
    static bool iconLoaded,dpiApiUnavailable;
    bool currentDark;
    bool appliedTitleBarSet,appliedTitleBarDark,positionedAfterRender;
    IntPtr ownerHwnd;

    internal struct DialogPlacement {
        internal double Left,Top,Width,Height,MaxHeight;
    }

    internal static uint SafeGetDpiForWindow(IntPtr hwnd){
        if(hwnd==IntPtr.Zero || dpiApiUnavailable)return 0;
        try{return GetDpiForWindow(hwnd);}
        catch(EntryPointNotFoundException){dpiApiUnavailable=true;return 0;}
        catch(DllNotFoundException){dpiApiUnavailable=true;return 0;}
    }

    internal static double GetDpiScaleForWindow(IntPtr hwnd){
        uint dpi=SafeGetDpiForWindow(hwnd);
        return dpi>=48 && dpi<=960?dpi/96.0:1.0;
    }

    internal static double ComputeMaxDialogHeight(double workAreaHeightDip){
        if(double.IsNaN(workAreaHeightDip) || double.IsInfinity(workAreaHeightDip) || workAreaHeightDip<=0)return 540;
        double margin=workAreaHeightDip>232?32:Math.Max(0,workAreaHeightDip*0.1);
        return Math.Max(120,Math.Min(workAreaHeightDip,workAreaHeightDip-margin));
    }

    internal static DialogPlacement ComputeDialogPlacement(Rect ownerDip,Rect workAreaDip,Size dialogSize){
        double maxH=ComputeMaxDialogHeight(workAreaDip.Height);
        double maxW=workAreaDip.Width>32?workAreaDip.Width-16:Math.Max(120,workAreaDip.Width);
        double w=dialogSize.Width>0 && !double.IsNaN(dialogSize.Width) && !double.IsInfinity(dialogSize.Width)
            ?Math.Min(dialogSize.Width,maxW):Math.Min(480,maxW);
        double h=dialogSize.Height>0 && !double.IsNaN(dialogSize.Height) && !double.IsInfinity(dialogSize.Height)
            ?Math.Min(dialogSize.Height,maxH):Math.Min(540,maxH);
        bool hasOwner=!ownerDip.IsEmpty && ownerDip.Width>0 && ownerDip.Height>0;
        double cx=hasOwner?(ownerDip.Left+(ownerDip.Width-w)/2.0):(workAreaDip.Left+(workAreaDip.Width-w)/2.0);
        double cy=hasOwner?(ownerDip.Top+(ownerDip.Height-h)/2.0):(workAreaDip.Top+(workAreaDip.Height-h)/2.0);
        double minX=workAreaDip.Left;
        double maxX=Math.Max(minX,workAreaDip.Right-w);
        double minY=workAreaDip.Top;
        double maxY=Math.Max(minY,workAreaDip.Bottom-h);
        double x=Math.Max(minX,Math.Min(maxX,cx));
        double y=Math.Max(minY,Math.Min(maxY,cy));
        return new DialogPlacement{Left=x,Top=y,Width=w,Height=h,MaxHeight=maxH};
    }

    static bool TryGetOwnerMonitorDip(IntPtr hwnd,out Rect workAreaDip,out Rect ownerDip,out double dpiScale,out Win32Rect workPhys){
        workAreaDip=SystemParameters.WorkArea;
        ownerDip=Rect.Empty;
        dpiScale=1.0;
        workPhys=default(Win32Rect);
        if(hwnd==IntPtr.Zero || !IsWindow(hwnd))return false;
        IntPtr monitor=MonitorFromWindow(hwnd,MonitorDefaultToNearest);
        if(monitor==IntPtr.Zero)return false;
        var info=new MonitorInfo{cbSize=Marshal.SizeOf(typeof(MonitorInfo))};
        if(!GetMonitorInfo(monitor,ref info))return false;
        dpiScale=GetDpiScaleForWindow(hwnd);
        workPhys=info.rcWork;
        double w=(info.rcWork.Right-info.rcWork.Left)/dpiScale;
        double h=(info.rcWork.Bottom-info.rcWork.Top)/dpiScale;
        if(w<=0 || h<=0)return false;
        workAreaDip=new Rect(info.rcWork.Left/dpiScale,info.rcWork.Top/dpiScale,w,h);
        Win32Rect ownerRect;
        if(GetWindowRect(hwnd,out ownerRect) && ownerRect.Right>ownerRect.Left && ownerRect.Bottom>ownerRect.Top){
            ownerDip=new Rect(ownerRect.Left/dpiScale,ownerRect.Top/dpiScale,
                (ownerRect.Right-ownerRect.Left)/dpiScale,(ownerRect.Bottom-ownerRect.Top)/dpiScale);
        }
        return true;
    }

    protected void ApplyWorkAreaClamp(Rect workAreaDip){
        double maxH=ComputeMaxDialogHeight(workAreaDip.Height);
        double maxW=workAreaDip.Width>32?workAreaDip.Width-16:Math.Max(120,workAreaDip.Width);
        MaxHeight=maxH;
        MaxWidth=maxW;
        if(!double.IsNaN(MinHeight) && MinHeight>maxH)MinHeight=maxH;
        if(!double.IsNaN(MinWidth) && MinWidth>maxW)MinWidth=maxW;
        if(!double.IsNaN(Height) && Height>maxH)Height=maxH;
        if(!double.IsNaN(Width) && Width>maxW)Width=maxW;
    }

    protected void ApplyDefaultWorkAreaClamp(){
        ApplyWorkAreaClamp(SystemParameters.WorkArea);
    }

    internal void AttachOwnerAndClamp(IntPtr hostHwnd){
        ownerHwnd=hostHwnd;
        if(hostHwnd==IntPtr.Zero || !IsWindow(hostHwnd)){
            ApplyDefaultWorkAreaClamp();
            return;
        }
        new WindowInteropHelper(this).Owner=hostHwnd;
        WindowStartupLocation=WindowStartupLocation.Manual;
        Rect workDip,ownerDip;double scale;Win32Rect workPhys;
        if(TryGetOwnerMonitorDip(hostHwnd,out workDip,out ownerDip,out scale,out workPhys)){
            ApplyWorkAreaClamp(workDip);
            double estW=!double.IsNaN(Width) && Width>0?Width:480;
            double estH=!double.IsNaN(Height) && Height>0?Height:Math.Min(540,MaxHeight);
            var placed=ComputeDialogPlacement(ownerDip,workDip,new Size(estW,estH));
            Left=placed.Left;
            Top=placed.Top;
        }else{
            ApplyDefaultWorkAreaClamp();
        }
    }

    void PositionToOwnerMonitor(bool useActualSize){
        if(ownerHwnd==IntPtr.Zero || !IsWindow(ownerHwnd))return;
        var selfHwnd=new WindowInteropHelper(this).Handle;
        if(selfHwnd==IntPtr.Zero)return;
        Rect workDip,ownerDip;double scale;Win32Rect workPhys;
        if(!TryGetOwnerMonitorDip(ownerHwnd,out workDip,out ownerDip,out scale,out workPhys))return;
        ApplyWorkAreaClamp(workDip);
        double w=useActualSize && ActualWidth>0?ActualWidth:(!double.IsNaN(Width) && Width>0?Width:480);
        double h=useActualSize && ActualHeight>0?ActualHeight:(!double.IsNaN(Height) && Height>0?Height:Math.Min(540,MaxHeight));
        var placed=ComputeDialogPlacement(ownerDip,workDip,new Size(w,h));
        int physX=(int)Math.Round(placed.Left*scale);
        int physY=(int)Math.Round(placed.Top*scale);
        Win32Rect selfRect;
        if(useActualSize && GetWindowRect(selfHwnd,out selfRect)){
            int physW=Math.Max(0,selfRect.Right-selfRect.Left);
            int physH=Math.Max(0,selfRect.Bottom-selfRect.Top);
            int maxPhysX=Math.Max(workPhys.Left,workPhys.Right-physW);
            int maxPhysY=Math.Max(workPhys.Top,workPhys.Bottom-physH);
            physX=Math.Max(workPhys.Left,Math.Min(maxPhysX,physX));
            physY=Math.Max(workPhys.Top,Math.Min(maxPhysY,physY));
        }
        SetWindowPos(selfHwnd,IntPtr.Zero,physX,physY,0,0,0x0015u);
    }

    static ImageSource LoadAppIcon(){
        if(iconLoaded)return cachedIcon;
        iconLoaded=true;
        try{
            string path=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\assets\logo.png"));
            if(File.Exists(path)){
                var bmp=new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption=BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth=64;
                bmp.UriSource=new Uri(path);
                bmp.EndInit();
                bmp.Freeze();
                cachedIcon=bmp;
            }
        }catch(Exception){}
        return cachedIcon;
    }

    internal static bool NeedsWin10TitleBarRepaint(int osBuild){
        return osBuild>0 && osBuild<22000;
    }

    static void RepaintWin10TitleBar(IntPtr hwnd){
        if(hwnd==IntPtr.Zero || !IsWindowVisible(hwnd) || IsIconic(hwnd))return;
        bool active=GetActiveWindow()==hwnd;
        SendMessage(hwnd,WmNcActivate,active?IntPtr.Zero:new IntPtr(1),IntPtr.Zero);
        SendMessage(hwnd,WmNcActivate,active?new IntPtr(1):IntPtr.Zero,IntPtr.Zero);
        SetWindowPos(hwnd,IntPtr.Zero,0,0,0,0,0x0037); // SWP_NOSIZE|SWP_NOMOVE|SWP_NOZORDER|SWP_NOACTIVATE|SWP_FRAMECHANGED
    }

    internal void RefreshTitleBarTheme(bool dark){
        currentDark=dark;
        if(SystemParameters.HighContrast)return;
        var hwnd=new WindowInteropHelper(this).Handle;
        if(hwnd==IntPtr.Zero)return;
        if(appliedTitleBarSet && appliedTitleBarDark==dark)return;
        int darkFlag=dark?1:0;
        bool applied=DwmSetWindowAttribute(hwnd,DwmwaUseImmersiveDarkMode,ref darkFlag,sizeof(int))==0
            || DwmSetWindowAttribute(hwnd,DwmwaUseImmersiveDarkModeBefore20H1,ref darkFlag,sizeof(int))==0;
        int corner=2;
        DwmSetWindowAttribute(hwnd,33,ref corner,sizeof(int)); // DWMWA_WINDOW_CORNER_PREFERENCE = DWMWCP_ROUND
        int captionColor=dark?0x00201F1E:0x00FAF9F8; // BGR matching EditorCanvas (#1E1F20 / #F8F9FA)
        DwmSetWindowAttribute(hwnd,35,ref captionColor,sizeof(int)); // DWMWA_CAPTION_COLOR
        int textColor=dark?0x00E8E5E3:0x00242120; // BGR matching MenuInk
        DwmSetWindowAttribute(hwnd,36,ref textColor,sizeof(int)); // DWMWA_TEXT_COLOR
        if(applied){
            appliedTitleBarSet=true;
            appliedTitleBarDark=dark;
            if(NeedsWin10TitleBarRepaint(OsBuild))RepaintWin10TitleBar(hwnd);
        }
    }

    protected EditorWindow(ResourceDictionary theme,bool dark){
        currentDark=dark;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        FontFamily=new FontFamily("Noto Sans SC, Microsoft YaHei UI, Segoe UI");FontSize=13;
        UseLayoutRounding=true;
        SnapsToDevicePixels=true;
        var appIcon=LoadAppIcon();
        if(appIcon!=null)Icon=appIcon;
        SourceInitialized+=(s,e)=>{
            RefreshTitleBarTheme(currentDark);
            PositionToOwnerMonitor(false);
        };
        ContentRendered+=(s,e)=>{
            if(!positionedAfterRender){
                positionedAfterRender=true;
                PositionToOwnerMonitor(true);
            }
            if(!SystemParameters.HighContrast && NeedsWin10TitleBarRepaint(OsBuild) && currentDark)
                RepaintWin10TitleBar(new WindowInteropHelper(this).Handle);
        };
        Closed+=(s,e)=>Resources.MergedDictionaries.Clear();
        if(SystemParameters.HighContrast)return;
        Resources.MergedDictionaries.Add(theme);
        SetResourceReference(BackgroundProperty,"EditorCanvas");
        SetResourceReference(ForegroundProperty,"MenuInk");
    }
}
