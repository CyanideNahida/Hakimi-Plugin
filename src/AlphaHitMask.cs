using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal sealed class AlphaHitMask {
    const int MaxSide=64;
    readonly int columns;
    readonly ulong[] rows;
    internal readonly double Width,Height;

    AlphaHitMask(double width,double height,int columns,int rowCount){
        Width=width;
        Height=height;
        this.columns=columns;
        rows=new ulong[rowCount];
    }

    internal static AlphaHitMask FromImageSource(ImageSource source){
        if(source==null || !(source.Width>0 && source.Height>0))return null;
        // Upscaling a small sprite blends opaque neighbors into one-pixel holes.
        // Keep its native grid so hit testing uses the original pixel boundaries.
        var sprite=source as BitmapSource;
        int w=sprite==null?MaxSide:Math.Min(MaxSide,sprite.PixelWidth);
        int h=sprite==null?MaxSide:Math.Min(MaxSide,sprite.PixelHeight);
        // Rasterize the final drawing so sheet clips and opacity masks count as transparency.
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen())dc.DrawImage(source,new Rect(0,0,w,h));
        var bitmap=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixels=new byte[w*h*4];
        bitmap.CopyPixels(pixels,w*4,0);
        var mask=new AlphaHitMask(source.Width,source.Height,w,h);
        int alpha=3;
        for(int y=0;y<h;y++){
            ulong row=0;
            for(int x=0;x<w;x++,alpha+=4)
                if(pixels[alpha]>=16)row|=1UL<<x;
            mask.rows[y]=row;
        }
        return mask;
    }

    // Aligned frames share a grid. A bitmap and a clipped drawing may differ.
    ulong RowAt(int y,int w,int h){
        ulong row=rows[(2*y+1)*rows.Length/(2*h)];
        if(columns==w)return row;
        ulong bits=0;
        for(int x=0;x<w;x++){
            int sx=(2*x+1)*columns/(2*w);
            if(((row>>sx)&1UL)!=0)bits|=1UL<<x;
        }
        return bits;
    }

    internal static AlphaHitMask Union(AlphaHitMask a,AlphaHitMask b){
        if(a==null)return b;
        if(b==null || ReferenceEquals(a,b))return a;
        int w=Math.Max(a.columns,b.columns),h=Math.Max(a.rows.Length,b.rows.Length);
        var mask=new AlphaHitMask(a.Width,a.Height,w,h);
        for(int y=0;y<h;y++)mask.rows[y]=a.RowAt(y,w,h)|b.RowAt(y,w,h);
        return mask;
    }

    internal bool HitTest(Point ptInButton,Size buttonSize,Stretch stretch,double facingScaleX,double patrolAngleDeg){
        double w=buttonSize.Width,h=buttonSize.Height;
        if(!(w>0 && h>0))return false;
        double x=ptInButton.X,y=ptInButton.Y;
        // Undo Widget's wall translation and rotation about (w/2,h), then its facing flip.
        if(patrolAngleDeg==180){
            x=w-x;
            y=h-y;
        }else if(patrolAngleDeg==90){
            x=ptInButton.Y+(w-h)/2;
            y=h-ptInButton.X;
        }else if(patrolAngleDeg==-90){
            x=(w+h)/2-ptInButton.Y;
            y=h-w+ptInButton.X;
        }
        if(facingScaleX<0)x=w-x;
        if(stretch==Stretch.Uniform){
            double scale=Math.Min(w/Width,h/Height);
            double width=Width*scale,height=Height*scale;
            x-=(w-width)/2;
            y-=h-height;
            w=width;
            h=height;
        }
        if(!(x>=0 && x<w && y>=0 && y<h))return false;
        int vx=(int)(x*columns/w),vy=(int)(y*rows.Length/h);
        return ((rows[vy]>>vx)&1UL)!=0;
    }
}
