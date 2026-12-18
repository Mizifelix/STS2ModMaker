using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
namespace Maker.Core;

// Original procedurally drawn sample artwork, also embedded in portable project JSON.
static class Artwork
{
    public static readonly string Card = Draw(false);
    public static readonly string Relic = Draw(true);
    static string Draw(bool relic)
    {
        using var bmp = new Bitmap(relic?256:768,relic?256:540);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color C(string hex) => ColorTranslator.FromHtml("#"+hex);
        void Fill(string hex,params Point[] points) { using var b=new SolidBrush(C(hex)); g.FillPolygon(b,points); }
        void Line(string hex,float w,params Point[] points) { using var p = new Pen(C(hex),w);g.DrawLines(p,points); }
        void Ring(string hex,float w,int x,int y,int radius)
        {
            using var p = new Pen(C(hex),w);
            g.DrawEllipse(p,x-radius,y-radius,radius*2,radius*2);
        }
        void Gem(int x,int y,int r)
        {
            Fill("FFE7A3",new(x,y-r),new(x+r/2,y),new(x,y+r),new(x-r/2,y));
            Fill("E08D44",new(x,y-r),new(x+r/2,y),new(x,y+r));
            Fill("9EF8DB",new(x,y-r/2),new(x+r/4,y),new(x,y+r/2),new(x-r/4,y));
        }
        if(relic)
        {
            Ring("533744",15,128,113,84);Ring("F1B56E",7,128,113,84);
            Ring("FFF7BE",2,128,113,75);
            Fill("1B2C38",new(128,19),new(202,153),new(128,226),new(54,153));
            Fill("278B92",new(128,19),new(202,153),new(128,130),new(54,153));
            Line("F2BC69",8,new(128,19),new(202,153),new(128,226),new(54,153),new(128,19));
            Gem(128,116,73);Gem(128,215,31);Gem(38,113,23);Gem(218,113,23);
        }
        else
        {
            using var sky = new LinearGradientBrush(new Point(0,0),new Point(0,498),C("101833"),C("1AADAB"));
            g.FillRectangle(sky,0,0,768,540);
            var rng = new Random(411);
            for(int j=0;j<160;j++){var r=rng.Next(1,5);g.FillEllipse(Brushes.LemonChiffon,rng.Next(768),rng.Next(345),r,r);}
            for (int j=0;j<80;j++)
            {
                using var glow = new SolidBrush(Color.FromArgb(5,253,213,121));
                g.FillEllipse(glow,144+j,15+j,480-2*j,480-2*j);
            }
            Ring("FFE397",4,384,254,184);Ring("FFE397",1,384,254,199);
            g.FillEllipse(Brushes.LemonChiffon,244,114,280,280);
            g.FillEllipse(Brushes.PaleGoldenrod,275,128,245,245);
            for(int j=0;j<3;j++)
            {
                int y=235+73*j;
                for(int x=-160;x<818;x+=82)
                {
                    int h=rng.Next(30,155);
                    Fill(new[]{"34989B","206579","12344C"}[j],new(x,540),new(x+114,y+145-h),new(x+216,540));
                }
            }
            for (int j=0;j<11;j++)
            {
                int x=rng.Next(30,710),y=rng.Next(275,460);
                Line("6ECDC5",2,new(x-100,y+14),new(x+113,y-14));
            }
            Fill("10283B",new(384,96),new(431,262),new(417,279),new(471,449),new(294,449),new(352,279),new(337,262));
            Fill("23647A",new(384,96),new(383,449),new(294,449),new(352,279),new(337,262));
            Line("FCC464",5,new(323,248),new(384,274),new(445,248));
            for(int i=-1;i<=1;i++) Gem(384+i*34,337,25);
            Gem(384,163,99);
            for(int i=-1;i<=1;i+=2) {
                Line("FFF3B6",4,new(384,163),new(384+i*167,163));
                Gem(384+i*169,163,19);
                int x=384+i*159;
                Fill("0F2336",new(x-28,484),new(x-18,335),new(x,291),new(x+20,335),new(x+32,484));
                Gem(x,359,21);
            }
            Fill("0C192E",new(0,381),new(99,472),new(189,467),new(380,404),new(500,432),new(659,483),new(768,410),new(768,540),new(0,540));
            for(int i=0;i<8;i++) Line("BB8448",4,new(351-i*11,423+i*16),new(412+i*11,423+i*16));
        }
        using var stream = new MemoryStream();
        bmp.Save(stream, ImageFormat.Png);
        return Convert.ToBase64String(stream.ToArray());
    }
}