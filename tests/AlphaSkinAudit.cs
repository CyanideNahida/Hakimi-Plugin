using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static class AlphaSkinAudit {
    static void Check(bool value,string message){if(!value)throw new Exception(message);}

    static BitmapSource Sprite(int width,int height,Func<int,int,int> alpha){
        var pixels=new byte[width*height*4];
        for(int y=0;y<height;y++)
            for(int x=0;x<width;x++)pixels[4*(y*width+x)+3]=(byte)alpha(x,y);
        return BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,pixels,width*4);
    }
    static void WritePng(string path,BitmapSource image){
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using(var stream=File.Create(path))encoder.Save(stream);
    }
    static void CheckTransforms(){
        var size=new Size(160,128);
        var mask=AlphaHitMask.FromImageSource(Sprite(64,64,(x,y)=>y==40 && x==11?16:15));
        // Project texel centers through Widget's forward transforms independently of HitTest.
        foreach(int face in new[]{1,-1})foreach(int angle in new[]{0,180,90,-90}){
            double w=size.Width,h=size.Height;
            var transform=Matrix.Identity;
            transform.ScaleAt(face,1,w/2,h);
            transform.RotateAt(angle,w/2,h);
            if(angle==180)transform.Translate(0,-h);
            if(angle==90)transform.Translate(-w/2,-h/2);
            if(angle==-90)transform.Translate(w/2,-h/2);
            foreach(int x in new[]{11,12}){
                var point=transform.Transform(new Point((x+0.5)*w/64,40.5*h/64));
                Check(mask.HitTest(point,size,Stretch.Fill,face,angle)==(x==11),
                    "Alpha threshold or inverse transform failed for angle "+angle+", facing "+face);
            }
        }
        var wide=AlphaHitMask.FromImageSource(Sprite(64,32,(x,y)=>255));
        Check(!wide.HitTest(new Point(80,47),size,Stretch.Uniform,1,0) &&
              wide.HitTest(new Point(80,48),size,Stretch.Uniform,1,0) &&
              wide.HitTest(new Point(80,1),size,Stretch.Fill,1,0),"Uniform aligns the image to the bottom");
        var square=AlphaHitMask.FromImageSource(Sprite(64,64,(x,y)=>255));
        Check(!square.HitTest(new Point(15,60),size,Stretch.Uniform,1,0) &&
              square.HitTest(new Point(16,60),size,Stretch.Uniform,1,0) &&
              !square.HitTest(new Point(145,60),size,Stretch.Uniform,1,0),"Uniform centers the image horizontally");
    }
    static int FrameAlpha(int x,int y,bool pressed){
        if(x>=6 && x<=13 && y>=4 && y<=11 && !(x==9 && y==7))return 255;
        return pressed && (x==5 || x==14) && y==5?255:0;
    }
    static void CheckFrame(BitmapSource frame,bool pressed){
        Check(frame!=null && frame.IsFrozen && frame.PixelWidth==10 && frame.PixelHeight==8,"Shared frozen crop");
        var pixels=new byte[10*8*4];
        new FormatConvertedBitmap(frame,PixelFormats.Bgra32,null,0).CopyPixels(pixels,40,0);
        for(int i=0;i<80;i++)
            Check(pixels[4*i+3]==FrameAlpha(5+i%10,4+i/10,pressed),"Union crop shifted pixel "+i);
    }
    static void CheckJunction(string root,string skins,string idlePath){
        var outside=Directory.CreateDirectory(Path.Combine(root,"outside"));
        File.Copy(idlePath,Path.Combine(outside.FullName,"idle.png"));
        string link=Path.Combine(skins,"linked");
        var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"cmd.exe"),@"/d /c mklink /J linked ..\outside"){
            WorkingDirectory=skins,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true
        };
        using(var process=Process.Start(info)){
            process.WaitForExit();
            if(process.ExitCode!=0){Console.WriteLine("SKIP skin junction check (junction creation unavailable)");return;}
        }
        try{
            Check(File.Exists(Path.Combine(link,"idle.png")),"Junction test needs a valid PNG target");
            Check(CustomSkins.LoadAll(link).Count==0 && !CustomSkins.LoadAll(skins).Any(s=>s.Id=="linked"),
                "Reject junctions both as skins root and as a skin subfolder");
        }finally{Directory.Delete(link,false);}
    }
    static void CheckSkins(string root,MascotMedia media,Image portrait){
        foreach(string name in new[]{"",".","..","../cat",@"cat\ear","C:cat","con","PRN","AuX","NUL","COM1","com9","lpt1","LPT9"})
            Check(!CustomSkins.IsSafeSkinName(name),"Unsafe skin name accepted "+name);
        string skins=Directory.CreateDirectory(Path.Combine(root,"skins")).FullName;
        string path=Path.Combine(skins,"Cat.png"),pressedPath=Path.Combine(skins,"Cat.pressed.png");
        WritePng(path,Sprite(20,16,(x,y)=>FrameAlpha(x,y,false)));
        WritePng(pressedPath,Sprite(20,16,(x,y)=>FrameAlpha(x,y,true)));
        BitmapSource idle,pressed;
        Check(CustomSkins.LoadPairAligned(path,pressedPath,out idle,out pressed),"Load a two-frame PNG skin");
        CheckFrame(idle,false);CheckFrame(pressed,true);
        foreach(string suffix in new[]{"low","blink","doze","crawler","working"})
            File.Copy(path,Path.Combine(skins,"Cat."+suffix+".png"));
        string large=Path.Combine(skins,"oversized.png");
        WritePng(large,Sprite(16385,1,(x,y)=>255));
        Check(!CustomSkins.LoadPairAligned(large,null,out idle,out pressed),"Reject oversized PNG dimensions");
        string folder=Directory.CreateDirectory(Path.Combine(skins,"Zebra")).FullName;
        string wide=Path.Combine(folder,"idle.png");
        WritePng(wide,Sprite(2048,16,(x,y)=>255));
        File.Copy(pressedPath,Path.Combine(folder,"pressed.png"));
        Check(CustomSkins.LoadPairAligned(wide,Path.Combine(folder,"pressed.png"),out idle,out pressed) &&
              idle.PixelWidth==1024 && idle.PixelHeight==8 && pressed==null,"Downscale and ignore mismatched press");
        folder=Directory.CreateDirectory(Path.Combine(skins,"Bear")).FullName;
        File.Copy(path,Path.Combine(folder,"Bear.png"));
        CheckJunction(root,skins,path);
        media.ReloadCustomSkins(skins);
        Check(media.CustomSkinList.Select(s=>s.Key).SequenceEqual(new[]{"skin:Bear","skin:Cat","skin:Zebra"}) &&
              media.HasCustomSkin("SKIN:cat"),"Sorted custom skin discovery excludes variants");
        media.Select("Gemini Neon");
        var neon=portrait.Source;
        media.Select("Gemini Neon","skin:Cat");
        CheckFrame(portrait.Source as BitmapSource,false);
        var size=new Size(100,80);
        Check(media.HitTestPortrait(new Point(5,15),size) && !media.HitTestPortrait(new Point(45,35),size),
            "Idle mask includes the pressed cheek and preserves the transparent hole");
        media.SetPressed(true);
        CheckFrame(portrait.Source as BitmapSource,true);
        Check(media.HitTestPortrait(new Point(5,15),size),"Press preserves the hit region");
        media.SetPressed(false);
        var avatar=media.GetCustomSkinAvatar("skin:Cat");
        Check(avatar!=null && avatar.IsFrozen && avatar.PixelWidth==36 && avatar.PixelHeight==36 &&
              avatar.DpiX==192 && avatar.DpiY==192,"Frozen high-DPI skin avatar");
        media.SetCrawlerMode(true);media.Select("Gemini Neon","skin:Cat");
        Check(media.IsPatrolSkin && media.HasSpriteAnimation,"Custom static skins leave the built-in crawler available");
        media.SetCrawlerMode(false);media.Select("Gemini Neon","skin:Cat");
        CheckFrame(portrait.Source as BitmapSource,false);
        media.Select("Gemini Neon");
        Check(portrait.Source==neon,"Switch back to the built-in model");
        File.WriteAllBytes(path,new byte[]{1,2,3});
        media.ReloadCustomSkins(skins);
        media.Select("Gemini Neon","skin:Cat");
        Check(portrait.Source==neon,"A corrupt skin cannot reuse cached artwork after reload");
    }
    internal static void Run(){
        CheckTransforms();
        var portrait=new Image();
        var media=new MascotMedia(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\assets"),portrait);
        foreach(string model in new[]{"Neon","Helium","Hydrogen"}){
            media.Select("Gemini "+model);
            Check(model!="Hydrogen" || portrait.Source is DrawingImage,"Hydrogen must exercise the clipped sheet");
            var size=new Size(130,128);
            Check(!media.HitTestPortrait(new Point(2,2),size) && media.HitTestPortrait(new Point(65,95),size),
                model+" needs a transparent corner and a clickable chest");
        }
        var root=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"qb-skins-"+Guid.NewGuid().ToString("N")));
        try{CheckSkins(root.FullName,media,portrait);}
        finally{root.Delete(true);}
    }
}
