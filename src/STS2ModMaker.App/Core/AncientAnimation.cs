using System.Buffers.Binary;
using System.Globalization;
namespace Maker.Core;

static class AncientAnimation
{
    public static void Check(AncientScene scene)
    {
        if(scene.Subtitle.Length>48 || scene.Subtitle.Any(char.IsControl) ||
           scene.Dialogue.Length>500 || scene.Farewell.Length>180 ||
           (scene.Dialogue+scene.Farewell).Any(c=>char.IsControl(c)&&c!='\n'&&c!='\r'))
            throw new ArgumentException("称号限一行 48 字；开场与告别分别最多 500、180 字。");
        static bool ColorCode(string s)=>s.Length==7 && s[0]=='#' && s.AsSpan(1).IndexOfAnyExcept("0123456789abcdefABCDEF")<0;
        if(!ColorCode(scene.BoxColor)||!ColorCode(scene.TextColor)||scene.BoxOpacity is <0 or >100)
            throw new ArgumentException("对话框和文字颜色须为 #RRGGBB，底图不透明度为 0–100。");
        if(scene.Volume is <0 or >100)throw new ArgumentException("语音音量必须在 0–100 之间。");
        foreach(string sound in new[]{scene.Voice,scene.FarewellVoice})
        {
            if(sound.Length==0)continue;
            if(sound.Length>5592408)throw new ArgumentException("语音不能超过 4 MiB。");
            var b=Convert.FromBase64String(sound);
            int U16(int i)=>BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(i));
            int I32(int i)=>BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(i));
            if(b.Length is <=44 or >4194304 || !b.AsSpan(0,4).SequenceEqual("RIFF"u8) ||
               !b.AsSpan(8,8).SequenceEqual("WAVEfmt "u8)|| I32(4)!=b.Length-8 || I32(16)!=16 ||
               U16(20)!=1 || U16(22) is <1 or >2 || I32(24) is <8000 or >48000 ||
               U16(32)!=2*U16(22)||I32(28)!=I32(24)*U16(32)||U16(34)!=16 ||
               !b.AsSpan(36,4).SequenceEqual("data"u8) || I32(40)!=b.Length-44 || I32(40)%U16(32)!=0)
                throw new ArgumentException("请选择标准 PCM16 WAV（8–48 kHz，单声道或立体声），或在先古制作台重新导入。");
        }
        foreach(var track in new[]{scene.PortraitMotion,scene.BackgroundMotion})
        {
            if(track?.Frames==null || track.Frames.Count>64 || track.Duration is <0.2 or >60 || !double.IsFinite(track.Duration))
                throw new ArgumentException("动画时长 0.2–60 秒，每层最多 64 帧。");
            double at=-1;
            foreach(var f in track.Frames)
            {
                if(f==null || !(f.Time>at && f.Time is >=0 and <=100 && f.X is >=-125 and <=125 &&
                    f.Y is >=-125 and <=125 && f.Scale is >=5 and <=300 && f.Angle is >=-720 and <=720 &&
                    f.Opacity is >=0 and <=100 && f.Ease is "smooth" or "in" or "out" or "linear" or "hold"))
                    throw new ArgumentException("关键帧时间必须递增且不可重叠，请检查位移、缩放、旋转、透明度和缓动。");
                at=f.Time;
            }
        }
    }

    public static string Generate(Project project)
    {
        static string Num(double n)=>n.ToString("R",CultureInfo.InvariantCulture)+"f";
        static string Bool(bool b)=>b?"true":"false";
        var branches=new List<string>();
        foreach(var s in project.AncientScenes)
        {
            Check(s);
            foreach(var (actor,track) in new[]{(true,s.PortraitMotion),(false,s.BackgroundMotion)})
            {
                if(track.Frames.Count==0)continue;
                var frames=track.Frames.Select(f=>$"new Key({Num(f.Time)},{Num(f.X)},{Num(f.Y)},{Num(f.Scale)},{Num(f.Angle)},{Num(f.Opacity)},\"{f.Ease}\")");
                branches.Add($"        if(act=={s.Act} && portrait=={Bool(actor)}) Animate(node, portrait, {Num(track.Duration)}, {Bool(track.Loop)}, [{string.Join(",",frames)}]);");
            }
        }
        return $$"""
            using Godot;
            namespace Mod_{{project.Id}};

            internal static class WorkshopAncientAnimation
            {
                private readonly record struct Key(float At,float X,float Y,float Scale,float Angle,float Opacity,string Ease);
                public static void Bind(TextureRect node,int act,bool portrait)
                {
            {{string.Join("\n",branches)}}
                }

                private static void Animate(TextureRect node,bool portrait,float seconds,bool loop,Key[] keys)
                {
                    var parent=node.GetParent<Control>();
                    var origin=new Vector2(node.AnchorLeft,node.AnchorTop);
                    float last=0;
                    void Paint(float now)
                    {
                        last=now;
                        int j=0;
                        while(j<keys.Length-1 && keys[j+1].At<=now)j++;
                        Key a=keys[j], b=keys[System.Math.Min(j+1,keys.Length-1)];
                        float t=a.At==b.At?0f:Mathf.Clamp((now-a.At)/(b.At-a.At),0f,1f);
                        t=a.Ease switch { "smooth"=>t*t*(3f-2f*t), "in"=>t*t, "out"=>t*(2f-t), "hold"=>0f, _=>t };
                        node.PivotOffset=node.Size*0.5f;
                        var shift=parent.Size*new Vector2(Mathf.Lerp(a.X,b.X,t),Mathf.Lerp(a.Y,b.Y,t))*0.01f;
                        node.Position=parent.Size*origin+shift;
                        node.RotationDegrees=Mathf.Lerp(a.Angle,b.Angle,t);
                        float scale=Mathf.Lerp(a.Scale,b.Scale,t)*0.01f;
                        if(!portrait && node.Size.X>0f && node.Size.Y>0f)
                        {
                            // Bound all four viewport corners in the rotated layer's local space.
                            float w=node.Size.X,h=node.Size.Y,c=Mathf.Cos(node.Rotation),s=Mathf.Sin(node.Rotation);
                            float x=(Mathf.Abs(c)*w+Mathf.Abs(s)*h+2f*Mathf.Abs(c*shift.X+s*shift.Y))/w;
                            float y=(Mathf.Abs(s)*w+Mathf.Abs(c)*h+2f*Mathf.Abs(c*shift.Y-s*shift.X))/h;
                            scale=Mathf.Max(scale,Mathf.Max(x,y));
                        }
                        node.Scale=Vector2.One*scale;
                        node.SelfModulate=new Color(1f,1f,1f,Mathf.Lerp(a.Opacity,b.Opacity,t)*0.01f);
                    }
                    node.Resized+=()=>Paint(last);
                    Paint(0f);
                    if(keys.Length<2)return;
                    var tween=node.CreateTween();
                    if(loop)tween.SetLoops();
                    tween.TweenMethod(Callable.From<float>(Paint),0f,100f,seconds);
                }
            }
            """;
    }
}
