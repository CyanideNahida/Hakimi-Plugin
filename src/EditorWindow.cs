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
    static readonly int OsBuild=Environment.OSVersion.Version.Build;
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr z,int x,int y,int cx,int cy,uint flags);
    static ImageSource cachedIcon;
    static bool iconLoaded;
    bool currentDark;
    bool appliedTitleBarSet,appliedTitleBarDark;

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
        if(SystemParameters.HighContrast)return;
        Resources.MergedDictionaries.Add(theme);
        SetResourceReference(BackgroundProperty,"EditorCanvas");
        SetResourceReference(ForegroundProperty,"MenuInk");
        SourceInitialized+=(s,e)=>RefreshTitleBarTheme(currentDark);
        ContentRendered+=(s,e)=>{
            if(!SystemParameters.HighContrast && NeedsWin10TitleBarRepaint(OsBuild) && currentDark)
                RepaintWin10TitleBar(new WindowInteropHelper(this).Handle);
        };
    }
}
