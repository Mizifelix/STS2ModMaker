using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Maker.Core;

// Always compose from the original PNG. Preview and CTEX export use this same rasterizer.
internal static class ArtFitter
{
    internal static (int Width,int Height) Size(string kind)=>kind switch
    {
        "background"=>(1920,1080),
        "card"=>(500,380),
        "event"=>(1024,576),
        "relic" or "potion" or "avatar"=>(256,256),
        // The portrait node spans 72% x 70% of a 16:9 stage.
        "portrait"=>(1280,700),
        "character"=>(1024,1536),
        "dialogueBox"=>(1024,256),
        _=>throw new ArgumentException("未知画幅："+kind)
    };

    static Rectangle Subject(Bitmap image)
    {
        int w=image.Width,h=image.Height,left=w,top=h,right=-1,bottom=-1;
        var pixels=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        var row=new int[w];
        try
        {
            for(int y=0;y<h;y++)
            {
                Marshal.Copy(pixels.Scan0+y*pixels.Stride,row,0,w);
                int x=0;
                while(x<w && (row[x]>>>24)==0)x++;
                if(x==w)continue;
                left=Math.Min(x,left);
                top=Math.Min(y,top);
                bottom=y;
                x=w-1;
                while((row[x]>>>24)==0)x--;
                right=Math.Max(x,right);
            }
        }
        finally {image.UnlockBits(pixels);}
        return right<0?Rectangle.Empty:Rectangle.FromLTRB(left,top,right+1,bottom+1);
    }

    // Draw only the visible source window. Even a 1 x 4096 strip must not produce
    // a multi-million pixel intermediate bitmap. Mirror the edge samples for bicubic filtering.
    static void Draw(Graphics canvas,Bitmap source,Rectangle bounds,int w,int h,bool cover,double fraction,ArtFit fit,bool stretch=false)
    {
        double sx=(double)w/bounds.Width,sy=(double)h/bounds.Height;
        double zoom=fit.Scale/100;
        double scale=cover?Math.Max(sx,sy)*Math.Max(1,zoom):Math.Min(sx,sy)*fraction*zoom;
        // A bubble is a resizable skin, not a photo. Stretch its trimmed frame first;
        // then zoom and translate in canvas coordinates without painting over its alpha.
        double scaleX=stretch?sx*zoom:scale,scaleY=stretch?sy*zoom:scale;
        double width=scaleX*bounds.Width,height=scaleY*bounds.Height;
        double focus=fit.Focus switch {"top"=>0,"bottom"=>1,_=>.5};
        double x=(w-width)*.5+w*fit.X/100,y=(h-height)*focus+h*fit.Y/100;
        if(cover)
        {
            x=Math.Clamp(x,Math.Min(0,w-width),0);
            y=Math.Clamp(y,Math.Min(0,h-height),0);
        }
        int l=Math.Max(0,(int)Math.Round(x)),t=Math.Max(0,(int)Math.Round(y));
        int r=Math.Min(w,(int)Math.Round(x+width)),b=Math.Min(h,(int)Math.Round(y+height));
        if(r<=l||b<=t)return;
        // TileFlip mirrors the bitmap boundary, not a DrawImage source rectangle.
        // Otherwise upscaling samples the discarded transparent margin at the feet.
        using var cropped=bounds.Size==source.Size?null:source.Clone(bounds,PixelFormat.Format32bppArgb);
        using var edges=new ImageAttributes();
        edges.SetWrapMode(WrapMode.TileFlipXY);
        canvas.InterpolationMode=InterpolationMode.HighQualityBicubic;
        canvas.PixelOffsetMode=PixelOffsetMode.Half;
        canvas.DrawImage(cropped??source,Rectangle.FromLTRB(l,t,r,b),
            (float)((l-x)/scaleX),(float)((t-y)/scaleY),
            (float)((r-l)/scaleX),(float)((b-t)/scaleY),GraphicsUnit.Pixel,edges);
    }

    public static byte[] Fit(byte[] png,string kind,ArtFit fit)
    {
        ArtFit.Check(fit);
        var (w,h)=Size(kind);
        PckArchive.CheckPng(png);
        using var input=new MemoryStream(png,false);
        using var source=new Bitmap(input);
        bool full=kind is "background" or "card" or "event";
        bool bubble=kind=="dialogueBox";
        bool cover=fit.Mode=="cover";
        var subject=Subject(source);
        if(subject.IsEmpty && !bubble)throw new InvalidDataException("图片完全透明，没有可适配的主体。");
        var bounds=cover||bubble?subject:new Rectangle(0,0,source.Width,source.Height);
        using var result=new Bitmap(w,h,PixelFormat.Format32bppArgb);
        using(var canvas=Graphics.FromImage(result))
        {
            if(full)
            {
                canvas.Clear(Color.FromArgb(32,42,57));
                if(!cover)
                {
                    // Contain leaves the foreground intact; fill its margins with a
                    // defocused full-bleed copy rather than black or transparent bars.
                    using var plate=new Bitmap(32,18);
                    using(var g=Graphics.FromImage(plate))Draw(g,source,subject,32,18,true,1,new());
                    Draw(canvas,plate,new(0,0,32,18),w,h,true,1,new());
                }
            }
            double fraction=!cover?1:kind switch
            {
                "relic" or "potion"=>.86,
                "portrait" or "avatar" or "character"=>.96,
                _=>1
            };
            if(cover && fit.Focus=="center" && kind is "portrait" or "character")
                fit=fit with {Focus="bottom"};
            if(!bounds.IsEmpty)Draw(canvas,source,bounds,w,h,full&&cover,fraction,fit,bubble&&cover);
        }
        using var output=new MemoryStream();
        result.Save(output,ImageFormat.Png);
        return output.ToArray();
    }
}
