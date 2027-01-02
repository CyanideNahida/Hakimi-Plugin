using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal sealed class CustomSkinInfo {
    internal string Id {get;private set;}
    internal string Key {get;private set;}
    internal string DisplayName {get;private set;}
    internal string IdlePath {get;private set;}
    internal string PressedPath {get;private set;}

    internal CustomSkinInfo(string id,string idlePath,string pressedPath){
        Id=DisplayName=id;
        Key=CustomSkins.IdPrefix+id;
        IdlePath=idlePath;
        PressedPath=pressedPath;
    }

    internal bool Load(out BitmapSource idle,out BitmapSource pressed){
        return CustomSkins.LoadPairAligned(IdlePath,PressedPath,out idle,out pressed);
    }
}

internal static class CustomSkins {
    internal const string IdPrefix="skin:";
    const int MaxSide=1024;
    static readonly char[] InvalidChars=Path.GetInvalidFileNameChars();
    static readonly HashSet<string> DeviceNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase){
        "CON","PRN","AUX","NUL",
        "COM0","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9",
        "LPT0","LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9"
    };
    static readonly HashSet<string> Variants=new HashSet<string>(StringComparer.OrdinalIgnoreCase){
        ".pressed",".low",".blink",".doze",".crawler",".working"
    };

    internal static bool IsSafeSkinName(string name){
        if(string.IsNullOrWhiteSpace(name) || name.Length>80 || name!=name.Trim() ||
           name.EndsWith(".",StringComparison.Ordinal) || name.IndexOfAny(InvalidChars)>=0)return false;
        foreach(char c in name)if(c=='/' || c=='\\' || c==':' || char.IsControl(c))return false;
        int dot=name.IndexOf('.');
        return !DeviceNames.Contains(name) && (dot<0 || !DeviceNames.Contains(name.Substring(0,dot).TrimEnd()));
    }

    static string RegularFile(string path){
        if(!File.Exists(path))return null;
        try{
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0)return path;
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return null;
    }

    internal static List<CustomSkinInfo> LoadAll(string skinsDir){
        var skins=new List<CustomSkinInfo>();
        if(!Directory.Exists(skinsDir))return skins;
        try{
            var root=new DirectoryInfo(skinsDir);
            if((root.Attributes&FileAttributes.ReparsePoint)!=0)return skins;
            foreach(var file in root.GetFiles("*.png")){
                if(!file.Extension.Equals(".png",StringComparison.OrdinalIgnoreCase))continue;
                string id=Path.GetFileNameWithoutExtension(file.Name);
                if(!IsSafeSkinName(id) || Variants.Contains(Path.GetExtension(id)))continue;
                if(ReadPng(file.FullName,headerOnly:true)==null)continue;
                string pressed=RegularFile(Path.Combine(root.FullName,id+".pressed.png"));
                skins.Add(new CustomSkinInfo(id,file.FullName,pressed));
            }
            foreach(var dir in root.GetDirectories()){
                string id=dir.Name;
                if(!IsSafeSkinName(id) || (dir.Attributes&FileAttributes.ReparsePoint)!=0)continue;
                string idle=Path.Combine(dir.FullName,"idle.png");
                if(ReadPng(idle,headerOnly:true)==null){
                    idle=Path.Combine(dir.FullName,id+".png");
                    if(ReadPng(idle,headerOnly:true)==null)continue;
                }
                string pressed=RegularFile(Path.Combine(dir.FullName,"pressed.png")) ??
                               RegularFile(Path.Combine(dir.FullName,id+".pressed.png"));
                skins.Add(new CustomSkinInfo(id,idle,pressed));
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        // Prefer a top-level PNG when a folder has the same ID.
        return skins.GroupBy(s=>s.Id,StringComparer.OrdinalIgnoreCase).Select(g=>g.First())
            .OrderBy(s=>s.Id,StringComparer.OrdinalIgnoreCase).ThenBy(s=>s.Id,StringComparer.Ordinal).ToList();
    }

    sealed class Frame {
        internal int Width,Height;
        internal byte[] Pixels;
    }

    static Frame ReadPng(string path,Frame match=null,bool headerOnly=false){
        if(RegularFile(path)==null)return null;
        try{
            using(var stream=File.OpenRead(path)){
                if(stream.Length<=0 || stream.Length>20*1024*1024)return null;
                // Defer pixel decoding until the size limits and optional alignment check pass.
                var decoder=new PngBitmapDecoder(stream,BitmapCreateOptions.IgnoreColorProfile |
                    BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.None);
                if(decoder.Frames.Count==0)return null;
                BitmapSource source=decoder.Frames[0];
                int w=source.PixelWidth,h=source.PixelHeight;
                if(w<=0 || h<=0 || w>16384 || h>16384 || (long)w*h>64*1024*1024)return null;
                if(match!=null && (match.Width!=w || match.Height!=h))return null;
                var frame=new Frame{Width=w,Height=h};
                if(headerOnly)return frame;
                if(source.Format!=PixelFormats.Bgra32)source=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
                frame.Pixels=new byte[w*h*4];
                source.CopyPixels(frame.Pixels,w*4,0);
                return frame;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(FormatException){}catch(NotSupportedException){}
        catch(ArgumentException){}catch(InvalidOperationException){}catch(OverflowException){}
        catch(System.Runtime.InteropServices.COMException){}
        return null;
    }

    static Int32Rect AlphaBounds(Frame idle,Frame pressed){
        int left=idle.Width,top=idle.Height,right=-1,bottom=-1;
        int alpha=3;
        for(int y=0;y<idle.Height;y++){
            for(int x=0;x<idle.Width;x++,alpha+=4){
                if(idle.Pixels[alpha]==0 && (pressed==null || pressed.Pixels[alpha]==0))continue;
                if(x<left)left=x;
                if(x>right)right=x;
                if(y<top)top=y;
                bottom=y;
            }
        }
        if(right<0)return new Int32Rect(0,0,idle.Width,idle.Height);
        return new Int32Rect(left,top,right-left+1,bottom-top+1);
    }

    static BitmapSource Crop(Frame frame,Int32Rect rect){
        int w=rect.Width,h=rect.Height,stride=w*4;
        // Pack the cropped rows in place. Each frame is consumed only once.
        if(rect.X!=0 || rect.Y!=0 || w!=frame.Width){
            for(int y=0;y<h;y++){
                int offset=((rect.Y+y)*frame.Width+rect.X)*4;
                Buffer.BlockCopy(frame.Pixels,offset,frame.Pixels,y*stride,stride);
            }
        }
        var image=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,frame.Pixels,stride);
        image.Freeze();
        if(w<=MaxSide && h<=MaxSide)return image;
        double scale=(double)MaxSide/Math.Max(w,h);
        int targetW=Math.Max(1,(int)Math.Round(w*scale));
        int targetH=Math.Max(1,(int)Math.Round(h*scale));
        var visual=new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.HighQuality);
        using(var dc=visual.RenderOpen())dc.DrawImage(image,new Rect(0,0,targetW,targetH));
        var scaled=new RenderTargetBitmap(targetW,targetH,96,96,PixelFormats.Pbgra32);
        scaled.Render(visual);
        scaled.Freeze();
        return scaled;
    }

    internal static bool LoadPairAligned(string idlePath,string pressedPath,out BitmapSource idle,out BitmapSource pressed){
        idle=pressed=null;
        var first=ReadPng(idlePath);
        if(first==null)return false;
        var second=ReadPng(pressedPath,first);
        var bounds=AlphaBounds(first,second);
        idle=Crop(first,bounds);
        if(second!=null)pressed=Crop(second,bounds);
        return true;
    }

    static T Freeze<T>(T obj) where T : Freezable { obj.Freeze(); return obj; }
    static readonly SolidColorBrush AvatarBg=Freeze(new SolidColorBrush(Color.FromRgb(0xE6,0xF1,0xFF)));
    static readonly Pen AvatarRing=Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0x5A,0xA9,0xFF))),1.3));
    static readonly EllipseGeometry AvatarClip=Freeze(new EllipseGeometry(new Point(9,9),7.8,7.8));

    internal static string ComputeFingerprint(string skinsDir){
        if(string.IsNullOrWhiteSpace(skinsDir) || !Directory.Exists(skinsDir))return "";
        try{
            var root=new DirectoryInfo(skinsDir);
            if((root.Attributes&FileAttributes.ReparsePoint)!=0)return "reparse";
            var entries=new List<string>();
            entries.Add("R|"+root.FullName);
            foreach(var file in root.GetFiles("*.png")){
                if(!file.Extension.Equals(".png",StringComparison.OrdinalIgnoreCase))continue;
                entries.Add("F|"+file.Name+"|"+file.Length+"|"+file.LastWriteTimeUtc.Ticks+"|"+file.CreationTimeUtc.Ticks+"|"+(int)file.Attributes);
            }
            foreach(var dir in root.GetDirectories()){
                if((dir.Attributes&FileAttributes.ReparsePoint)!=0)continue;
                entries.Add("D|"+dir.Name+"|"+dir.LastWriteTimeUtc.Ticks);
                foreach(string candidate in new[]{"idle.png",dir.Name+".png","pressed.png",dir.Name+".pressed.png"}){
                    string full=Path.Combine(dir.FullName,candidate);
                    if(!File.Exists(full))continue;
                    var fi=new FileInfo(full);
                    entries.Add("S|"+dir.Name+"/"+fi.Name+"|"+fi.Length+"|"+fi.LastWriteTimeUtc.Ticks+"|"+fi.CreationTimeUtc.Ticks+"|"+(int)fi.Attributes);
                }
            }
            entries.Sort(StringComparer.Ordinal);
            return string.Join("\n",entries);
        }catch(IOException){return Guid.NewGuid().ToString("N");}
        catch(UnauthorizedAccessException){return Guid.NewGuid().ToString("N");}
    }

    internal static BitmapSource BuildMenuAvatar(BitmapSource idle){
        const double radius=8.2;
        var center=new Point(9,9);
        var visual=new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.HighQuality);
        using(var dc=visual.RenderOpen()){
            dc.DrawEllipse(AvatarBg,null,center,radius,radius);
            if(idle!=null){
                dc.PushClip(AvatarClip);
                double scale=2*radius/Math.Min(idle.PixelWidth,idle.PixelHeight);
                double w=idle.PixelWidth*scale,h=idle.PixelHeight*scale;
                dc.DrawImage(idle,new Rect(center.X-w/2,center.Y-h/2,w,h));
                dc.Pop();
            }
            dc.DrawEllipse(null,AvatarRing,center,radius,radius);
        }
        var avatar=new RenderTargetBitmap(36,36,192,192,PixelFormats.Pbgra32);
        avatar.Render(visual);
        avatar.Freeze();
        return avatar;
    }
}
