using System.Drawing.Imaging;
using static Maker.Core.Workspace;

namespace Maker.Core;

static class ArtFitTests
{
    static void Check(bool condition,string message)
    {
        if(!condition)throw new InvalidDataException("画幅自检："+message);
    }

    static byte[] Sample(int w,int h,bool alpha=false)
    {
        using var image=new Bitmap(w,h,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(image))
        {
            if(alpha)
                g.FillRectangle(Brushes.Blue,w/10,h/4,w*2/5,h*2/5);
            else
            {
                g.Clear(Color.Gold);
                g.FillRectangle(Brushes.Lime,0,0,w,h/8);
                g.FillRectangle(Brushes.Red,0,h-h/8,w,h/8);
                int size=Math.Min(w,h)/4;
                g.FillRectangle(Brushes.Blue,(w-size)/2,(h-size)/2,size,size);
            }
        }
        using var png=new MemoryStream();
        image.Save(png,ImageFormat.Png);
        return png.ToArray();
    }

    static void FullBleed(byte[] source,string kind,int width,int height)
    {
        using var output=new MemoryStream(ArtFitter.Fit(source,kind,new()));
        using var bitmap=new Bitmap(output);
        Check(bitmap.Width==width && bitmap.Height==height,kind+" 输出尺寸");
        foreach(int x in new[]{0,width-1})
            foreach(int y in new[]{0,height-1})
            {
                var corner=bitmap.GetPixel(x,y);
                Check(corner.A==255 && Math.Max(corner.R,corner.G)>200,kind+" 四角出现透明或暗边");
            }
        int w=Enumerable.Range(0,width).Count(x=>bitmap.GetPixel(x,height/2).B>128);
        int h=Enumerable.Range(0,height).Count(y=>bitmap.GetPixel(width/2,y).B>128);
        Check(w>0 && Math.Abs(w-h)<=2,$"{kind} 中心方块变形：{w} × {h}");
    }

    static void DialogueSkin()
    {
        using var source=new Bitmap(800,500,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(source))
        {
            using var tint=new SolidBrush(Color.FromArgb(128,20,60,100));
            g.FillRectangle(tint,250,200,300,100);
            g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            g.FillRectangle(Brushes.Transparent,370,240,60,20);
        }
        using var png=new MemoryStream();
        source.Save(png,ImageFormat.Png);
        using var fitted=new MemoryStream(ArtFitter.Fit(png.ToArray(),"dialogueBox",new()));
        using var skin=new Bitmap(fitted);
        Check(skin.Size==new Size(1024,256) && skin.GetPixel(512,128).A==0,"对话框画幅或透明镂空");
        foreach(int x in new[]{0,1023})
            foreach(int y in new[]{0,255})
                Check(skin.GetPixel(x,y).A==128,"对话框未铺满，或半透明边框丢失");
        using var shifted=new MemoryStream(ArtFitter.Fit(png.ToArray(),"dialogueBox",new(Scale:50,X:25,Y:-25)));
        using var manual=new Bitmap(shifted);
        Check(manual.GetPixel(0,0).A==0 && manual.GetPixel(1023,0).A==128 &&
            manual.GetPixel(768,64).A==0 && manual.GetPixel(1023,255).A==0,"对话框手动缩放与偏移");
    }

    static void Controls(byte[] narrow,byte[] icon)
    {
        Color At(ArtFit fit,int x,int y)
        {
            using var png=new MemoryStream(ArtFitter.Fit(narrow,"card",fit));
            using var image=new Bitmap(png);
            return image.GetPixel(x,y);
        }
        Check(At(new(Focus:"top"),250,5).G>240 && At(new(Focus:"bottom"),250,5).G<240,
            "上、下重心未改变取景");
        Check(At(new("contain"),250,5).G>240 && At(new("contain"),250,370).G<20 &&
            At(new("contain"),0,0).A==255,"完整模式裁掉画面或边角漏底");
        Check(At(new(Scale:25,X:80,Y:-80),499,0).G>200,"背景手动偏移露底");
        foreach(string kind in new[]{"relic","potion","avatar"})
        {
            using var source=new MemoryStream(ArtFitter.Fit(icon,kind,new()));
            using var picture=new Bitmap(source);
            Check(picture.Size==new Size(256,256),kind+" 图标尺寸");
            var row=Enumerable.Range(0,256).Where(x=>picture.GetPixel(x,128).A>127).ToArray();
            int count=Enumerable.Range(0,256).Count(y=>picture.GetPixel(128,y).A>127);
            Check(row.Length==count && Math.Abs(row[0]+row[^1]-255)<=1,kind+" 主体偏离中心或比例不符");
            Check(kind=="avatar"?row.Length>=230:row.Length is >=215 and <=225,kind+" 主体宽度 "+row.Length);
        }
        foreach(string kind in new[]{"portrait","character"})
        {
            using var actor=new MemoryStream(ArtFitter.Fit(icon,kind,new()));
            using var frame=new Bitmap(actor);
            int middle=frame.Width/2;
            int head=frame.GetPixel(middle,0).A,feet=frame.GetPixel(middle,frame.Height-1).A;
            Check(head==0 && feet>200,$"{kind} 立绘没有贴底或超出安全区，首尾 alpha={head}/{feet}");
        }
    }

    // Use an in-memory model index; no Steam installation or provider is consulted.
    static void Package(byte[] wide,byte[] narrow,byte[] icon)
    {
        var game=GameDecompiler.ForCheck();
        game.Models.Add(new("cardPool","DemoPool","DemoPool","","","","",[]));
        foreach(string key in new[]{"CardType","CardRarity","TargetType"})
            game.Models.Add(new("enum",key,key,key,"","","",["Attack","Common","AnyEnemy"]));
        var scene=new AncientScene{Act=1,Background=Convert.ToBase64String(wide),Portrait=Convert.ToBase64String(icon),
            DialogueBox=Convert.ToBase64String(icon),PortraitFit=new(Scale:85,X:10)};
        var card=new Item{Id="Trial",Kind="card",Pool="DemoPool",Png=Convert.ToBase64String(narrow),ArtFit=new(Focus:"top")};
        var project=new Project{Id="CanvasCheck",AncientScenes=[scene],Items=[card]};
        var generated=new ModCodeGenerator(game,project).Generate(true);
        var code=generated.Sources["AncientVisuals.cs"];
        Check(code.Contains("SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect)") &&
              code.Contains("TextureRect.ExpandModeEnum.IgnoreSize") && code.Contains("TextureRect.StretchModeEnum.KeepAspectCovered") &&
              code.Contains("WorkshopDialogueArt") && code.Contains("StretchMode = TextureRect.StretchModeEnum.Scale") &&
              generated.Sources["AncientAnimation.cs"].Contains("Mathf.Max(x,y)"),
            "先古全屏、动态覆盖或对话框铺满设置缺失");
        string path=Cache("checks","fit-"+Guid.NewGuid().ToString("N")+".pck");
        try
        {
            var pack=PckArchive.Pack(path,generated.Files);
            void Texture(string name,string kind,byte[] png,ArtFit fit)
            {
                var tex=pack.Read($"CanvasCheck/art/{name}.ctex");
                Check(tex.AsSpan().SequenceEqual(PckArchive.Texture(ArtFitter.Fit(png,kind,fit))),name+" PCK 纹理与预览不一致");
            }
            Texture("Trial","card",narrow,card.ArtFit);
            Texture("AncientScene1Background","background",wide,scene.BackgroundFit);
            Texture("AncientScene1Portrait","portrait",icon,scene.PortraitFit);
            Texture("AncientScene1Avatar","avatar",icon,scene.AvatarFit);
            Texture("AncientScene1DialogueBox","dialogueBox",icon,scene.DialogueBoxFit);
            Check(pack.Read("CanvasCheck/art/Trial.png").AsSpan().SequenceEqual(narrow),"源图发生不可逆裁切");
        }
        finally {File.Delete(path);}
    }

    internal static void Run(TextWriter log)
    {
        var wide=Sample(2400,600);
        var narrow=Sample(400,1200);
        foreach(var png in new[]{wide,narrow})
        {
            FullBleed(png,"background",1920,1080);
            FullBleed(png,"card",500,380);
            FullBleed(png,"event",1024,576);
        }
        log.WriteLine("PASS autofit: 2400x600 / 400x1200 -> background, card, event, opaque corners and undistorted square");
        var icon=Sample(500,500,true);
        Controls(narrow,icon);
        log.WriteLine("PASS autofit: focus, contain, manual offsets, 84-88% icon coverage, avatar and bottom-aligned portrait");
        DialogueSkin();
        log.WriteLine("PASS dialogueBox: trimmed padded 3:1 skin fills 1024x256, alpha borders and hole retained, manual zoom and pan");
        Package(wide,narrow,icon);
        log.WriteLine("PASS autofit: generated Godot FullRect/KeepAspectCovered, fitted CTEX/PCK round-trip, original PNG preserved");
    }
}
