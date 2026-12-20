using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text.RegularExpressions;
using static Maker.Core.Workspace;
namespace Maker.Core;

// Local sprite poses, not a new drawing. Work from one unchanged source for the whole sequence.
static class ActionFrames
{
    internal static string[] Render(string png,string action,int count)
    {
        if(!CharacterAssets.Actions.ContainsKey(action)||count is <3 or >24)
            throw new ArgumentException("请选择角色动作和 3–24 帧。");
        if(png.Length==0)throw new ArgumentException("请先生成或导入选人立绘、角色图或待机帧。");
        var bytes=Convert.FromBase64String(png);
        PckArchive.CheckPng(bytes);
        using var input=new MemoryStream(bytes);
        using var src=Image.FromStream(input,false,true);
        double fit=Math.Min(1,512.0/Math.Max(src.Width,src.Height));
        int w=(int)Math.Ceiling(src.Width*fit),h=(int)Math.Ceiling(src.Height*fit);
        var frames=new string[count];
        using var target=new Bitmap(w,h,PixelFormat.Format32bppArgb);
        using var g=Graphics.FromImage(target);
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        for(int n=0;n<count;n++)
        {
            double t=(double)n/(action is "idle" or "low"?count:count-1);
            double pulse=(1-Math.Cos(t*Math.Tau))/2;
            double hit=Math.Sin(Math.PI*Math.Pow(t,.65));
            double strike=pulse*(1-2*Math.Sin(t*Math.Tau));
            double down=t*t*(3-2*t);
            (double x,double y,double angle,double stretch)=action switch {
                "idle"=>(0d,0d,1.6*pulse,1+.045*pulse),
                "attack"=>(.055*strike,.02*pulse,3.5*strike,1-.07*pulse),
                "hit"=>(-.09*hit,0d,-6*hit,1-.14*hit),
                "cast"=>(0d,.09*pulse,-4*pulse,1+.02*pulse),
                "low"=>(0d,0d,-2-3*pulse,.87+.035*pulse),
                _=>(0d,0d,10*down,1-.75*down)
            };
            g.ResetTransform();
            g.Clear(Color.Transparent);
            g.TranslateTransform((float)(w*(.5+x)),(float)(h*(.98-y)));
            g.ScaleTransform(w,h);
            g.RotateTransform((float)angle);
            g.ScaleTransform(.72f,(float)(.72*stretch));
            g.DrawImage(src,new RectangleF(-.5f,-1,1,1));
            using var output=new MemoryStream();
            target.Save(output,ImageFormat.Png);
            frames[n]=Convert.ToBase64String(output.ToArray());
        }
        return frames;
    }

    internal static StudioAnswer? Compose(Project p,string text,ItemRef? focus,ItemRef[] selected,int count)
    {
        var actions=CharacterAssets.Actions.Where(a=>text.Contains(a.Value)).ToArray();
        if(Regex.IsMatch(text,"全部动作|所有动作|全套动作|全套动画|所有动画"))actions=CharacterAssets.Actions.ToArray();
        if(actions.Length==0 && !text.Contains("角色") && focus?.Kind!="character")return null;
        if(actions.Length==0)actions=[new("idle","待机")];
        var heroes=p.Items.Where(i=>i.Kind=="character" && (selected.Length==0||selected.Contains(new("character",i.Id)))).ToArray();
        var named=heroes.Where(i=>text.Contains("@"+i.Id) || i.Zh!=""&&text.Contains(i.Zh)).ToArray();
        if(named.Length>0)heroes=named;
        else if(text.Contains('@'))throw new ArgumentException("请检查角色 @ID 与所选范围。");
        else if(selected.Length==0&&focus?.Kind=="character")heroes=heroes.Where(i=>i.Id==focus.Id).ToArray();
        if(heroes.Length!=1)throw new ArgumentException("请选择一名角色，或指定角色 @ID。");
        var hero=heroes[0];
        if(hero.Motion is {Mode:not "frames"})throw new ArgumentException("请先切换到图片帧动画，保留现有骨骼配置。");
        var edits=new List<StudioEdit>();
        foreach(var (slot,name) in actions)
        {
            var source=hero.Motion?.Images.GetValueOrDefault("portrait")??(hero.Png!=""?hero.Png:
                hero.Motion?.Frames.GetValueOrDefault("idle")?.FirstOrDefault()??hero.Motion?.Frames.GetValueOrDefault(slot)?.FirstOrDefault()??"");
            var frames=Render(source,slot,count);
            edits.Add(new StudioEdit("character",hero.Id,"motion.frames."+slot,Encode($"{name} · {count} 帧")){LocalValue=Encode(frames)});
        }
        return new($"{hero.Zh} · 已从现有原图生成{string.Join("、",actions.Select(a=>a.Value))}，每组 {count} 帧。可在角色动作栏调速、排序或换帧。",edits.ToArray());
    }
}
