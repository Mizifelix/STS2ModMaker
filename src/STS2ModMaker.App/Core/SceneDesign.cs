using System.Globalization;
using System.Text.RegularExpressions;
using static Maker.Core.Workspace;
namespace Maker.Core;

static class SceneDesign
{
    internal const string Guide="先古 id 为章节字符串 1/2/3。可改 name/subtitle/dialogue/farewell、布尔 replaceOriginal/showAvatar、#RRGGBB 的 boxColor/textColor、0~100 的 boxOpacity/volume、portraitMotion/backgroundMotion。"+
        "替换场景按 1920×1080 舞台排版，X负左正右、Y负上正下。对话行 boxX(-80~80%舞台宽)、boxY(-85~45%舞台高)、boxScale(40~200%中心缩放)，默认 0/0/100。"+
        "整数像素：对话框宽 boxWidth(240~1500)、最小高 boxHeight(40~360)、文字左右内距 textPadX(6~180)、上下内距 textPadY(4~120)、字号 fontSize(14~52)。"+
        "头像边长 avatarSize(28~320)、间距 avatarGap(-160~240，负值可叠框)均为整数像素，独立微调 avatarX/avatarY(各±360px)。"+
        "大标题默认中上方，showTitle 为布尔，titleX(-60~60%舞台宽)、titleY(-45~65%舞台高)、titleScale(30~180%)，默认 true/0/0/100。排版不改 avatarFit/dialogueBoxFit，不重绘素材。"+
        "轨道 {duration:0.2~60秒,loop:布尔,frames:[{time:0~100递增百分比,x,y,scale:100,angle,opacity:100,ease:smooth/linear/in/out/hold}]} 最多64帧，循环首尾一致。图片、语音、动作帧由工坊素材通道处理，勿写入二进制。";
    internal static readonly string[] Fields=["replaceOriginal","showAvatar","boxColor","textColor","boxOpacity","boxX","boxY","boxScale",
        "boxWidth","boxHeight","textPadX","textPadY","fontSize","avatarSize","avatarGap","avatarX","avatarY","showTitle","titleX","titleY","titleScale",
        "volume","portraitMotion","backgroundMotion"];
    internal static readonly Dictionary<string,string> Layers=new(){
        ["portrait"]="立绘",["background"]="背景",["avatar"]="头像",["dialogueBox"]="对话框"};
    internal const string Box="原创游戏对话框底图，仅画居中的 4:1 横长面板，完整四角与细边纹饰，面板外透明，中间 80% 纯净深底留给台词，不要文字、头像、按钮或场景";
    const string Chapter=@"第?\s*([一二三123])\s*[章层幕]";
    const string All=@"(?:所有|全部|每一?|各)(?:的)?(?:章|层|幕|先古|远古)|(?:先古|这|前|全)[三3][章层幕]";
    const string Draw=@"改图|改成|换成|换为|生成|绘制|重绘|画出|画一|画个|配图|生图|重画|设计|制作|换一?张|换个|替换|重做";
    const string BoxName="对话框|对白框|对话气泡|台词框|说话框|聊天框";
    // “头像改成 128px” is a layout edit, not permission to redraw a PNG.
    internal static bool Layout(string text)=>Regex.IsMatch(text,BoxName+"|头像|标题|横幅") &&
        Regex.IsMatch(text,@"排版|间距|内距|边距|字号|宽度|高度|尺寸|大小|位置|偏移|移开|挡脸|[上下左右]移|贴[框边紧]|叠[框在]|缩放|放大|缩小|隐藏|显示|(?:改成|改为|设为|换成|调到|调为|宽|高)\s*-?\d");
    internal static bool Animation(string s)=>Regex.IsMatch(s,@"动画|动效|关键帧|帧序列|序列帧|\d+\s*帧|动作帧");
    static bool Ask(string s)=>Regex.IsMatch(s,@"[?？]|(?:先别|不要|别)(?:给我|帮我|再)?(?:替换|生成|重绘|画|做|换)|能否|可以吗|如何|为什么|怎么|只问|只讨论|方案|提示词|不要(?:再)?(?:生成|绘制|替换|修改|重画)|别(?:动|改|画|换|生成)|禁止|不许|不准");
    internal static bool SceneIntent(string text,ItemRef? focus)=>
        Regex.IsMatch(text,BoxName+"|先古|远古|"+Chapter+"|"+All) || focus?.Kind=="ancient";

    static int[] Acts(Project p,string s,ItemRef? focus,ItemRef[] selected)
    {
        int[] ids=Regex.Matches(s,Chapter).Select(m=>"一二三123".IndexOf(m.Groups[1].Value,StringComparison.Ordinal)%3+1).Distinct().ToArray();
        var allowed=selected.Where(x=>x.Kind=="ancient").Select(x=>int.Parse(x.Id)).ToArray();
        if(Regex.IsMatch(s,All))ids=selected.Length>0?allowed:[1,2,3];
        if(ids.Length==0 && selected.Length>0)ids=allowed;
        if(ids.Length==0 && focus is {Kind:"ancient",Id:"1" or "2" or "3"})ids=[int.Parse(focus.Id)];
        if(ids.Length==0 && p.AncientScenes.Count==1)ids=[p.AncientScenes[0].Act];
        if(ids.Length==0 || selected.Length>0 && ids.Except(allowed).Any())
            throw new ArgumentException("请指定先古章节并检查所选范围，例如「给第一章先古生成对话框」。");
        return ids;
    }

    internal static string Layer(string prompt)
    {
        var token=Regex.Match(prompt,BoxName+"|立绘|头像|图标|(?<!透明)背景").Value;
        return token switch {"头像" or "图标"=>"avatar","背景"=>"background","" or "立绘"=>"portrait",_=>"dialogueBox"};
    }

    internal static (int Act,string Slot)[] Pictures(Project p,string text,ItemRef? focus,ItemRef[] selected)
    {
        if(Ask(text)||Layout(text)||!SceneIntent(text,focus)||!Regex.IsMatch(text,Draw)||
           Regex.IsMatch(text,@"遗物|饰品|卡牌|药水|修改文字|字体|文案|音量|字号|位置|[上下左右]移|(?:框|气泡)的?大小|复制|复用|恢复|还原|已有|附件|图[1234]|保留原图|不(?:要|用)?[画改换]|不变|不动|只改|改名|颜色|透明度|缩放|对齐|裁剪|移[到动]"))return [];
        if(Animation(text)&&!Regex.IsMatch(text,@"(?i)png|底图|配图|生图|图片|重绘|绘制|背景图|画一"))return [];
        string cleaned=Regex.Replace(text,@"(?:不?透明|纯色|无|去除|去掉|白色|黑色)背景|背景透明","");
        if(text.Contains("对话框背景"))cleaned=cleaned.Replace("对话框背景","对话框");
        var slots=Regex.Matches(cleaned,BoxName+"|立绘|头像|背景").Select(m=>Layer(m.Value)).Distinct().ToArray();
        if(Regex.IsMatch(text,@"整套场景|全套场景|全部图层|所有图层"))slots=Layers.Keys.ToArray();
        if(slots.Length==0)return [];
        var acts=Acts(p,text,focus,selected);
        if(acts.Length>1 && slots.Length>1 && Regex.Matches(text,Chapter).Count>1)
            throw new ArgumentException("不同章节用不同图层时请分次指定，避免多生成或错换。");
        return acts.SelectMany(n=>slots.Select(slot=>(n,slot))).ToArray();
    }

    internal static SceneTrack Track(string layer,string style,int count,double seconds,bool loop,double strength)
    {
        if(layer is not ("portrait" or "background") || count is <3 or >64 || strength is <0.1 or >3)
            throw new ArgumentException("请选立绘或背景、3–64 个关键帧、强度 0.1–3。");
        if(style=="自动")style=layer=="background"?"推镜":"悬浮";
        var track=new SceneTrack{Duration=seconds,Loop=loop};
        for(int n=0;n<count;n++)
        {
            double u=(double)n/(count-1),t=u*Math.Tau,w=(1-Math.Cos(t))/2,drift=Math.Sin(t);
            double k=loop?w:u*u*(3-2*u);
            double R(double v)=>Math.Round(v*strength,2);
            var f=new SceneKey{Time=Math.Round(100*u,2),Ease=count>5?"linear":"smooth"};
            switch(style)
            {
                case "悬浮":f.Y=R(-3*w);f.Angle=R(1.8*drift);f.Scale+=R(w);break;
                case "呼吸":f.Scale+=R(3*w);f.Y=R(-.6*w);break;
                case "摇摆":f.Angle=R(4*(2*w-1));f.X=R(1.5*drift);break;
                case "推镜":f.Scale+=R(12*k);f.X=R(2*k);break;
                case "横移":f.Scale+=R(10);f.X=R(4*(2*k-1));break;
                case "登场":f.Y=R(7*(1-k));f.Scale-=R(14*(1-k));f.Opacity=Math.Round(100*k,2);break;
                case "震动":f.X=R(2.2*Math.Sin(3*t)*w);f.Y=R(-1.3*Math.Cos(4*t)*w);break;
                default:throw new ArgumentException("未知动画："+style);
            }
            track.Frames.Add(f);
        }
        AncientAnimation.Check(new AncientScene{PortraitMotion=track});
        return track;
    }

    internal static StudioAnswer Finish(Project p,StudioAnswer answer,string text,ItemRef? focus,ItemRef[] selected)
    {
        var scenes=answer.Edits.Where(e=>e.Field.StartsWith("ancientScenes.")).GroupBy(e=>e.Field.Split('.')[1]).ToArray();
        if(scenes.Length==0)return answer;
        var edits=answer.Edits.ToList();
        var reply=answer.Reply;
        foreach(var group in scenes)
        {
            var row=p.AncientScenes.SingleOrDefault(s=>s.Act.ToString()==group.Key);
            if(group.Any(e=>e.Field.EndsWith(".avatar")) && row?.ShowAvatar!=true)
            {
                edits.Add(new("ancient",group.Key,"showAvatar","true"));
                reply+=$" 第{group.Key}章已显示头像。";
            }
            if(row?.ReplaceOriginal==false && group.Any(e=>e.Field.EndsWith(".dialogueBox") || e.Field.EndsWith(".avatar")))
            {
                edits.Add(new("ancient",group.Key,"replaceOriginal","true"));
                reply+=$" 第{group.Key}章已开启整套替换。";
            }
        }
        if(Motion(p,text,focus,selected) is {} motion)
        {
            edits.AddRange(motion.Edits);
            reply+=" "+motion.Reply;
        }
        return new(reply,edits.ToArray());
    }

    internal static StudioAnswer? Copy(Project p,string text,ItemRef[] selected)
    {
        var match=Regex.Match(text,@"^第?([一二三123])章(?:先古)?(开场语音|告别语音|对话框|背景|立绘|头像)(?:复用|复制自|用)第?([一二三123])章(?:的\2)?[。！]?$");
        if(!match.Success)return null;
        int Act(int i)=>"一二三123".IndexOf(match.Groups[i].Value,StringComparison.Ordinal)%3+1;
        int act=Act(1),source=Act(3);
        if(selected.Length!=0&&!selected.Contains(new("ancient",act.ToString())))throw new ArgumentException("目标章节未选中。");
        var origin=p.AncientScenes.SingleOrDefault(s=>s.Act==source)??throw new ArgumentException("来源章节尚未配置。");
        string name=match.Groups[2].Value;
        string slot=name switch{"开场语音"=>"voice","告别语音"=>"farewellVoice",_=>Layer(name)};
        string media=slot switch{"voice"=>origin.Voice,"farewellVoice"=>origin.FarewellVoice,_=>Material.Scene(p,source,slot).Previous};
        if(media=="")throw new ArgumentException($"第{source}章没有{name}，未替换。");
        return new($"第{act}章{name} ← 第{source}章",[new StudioEdit("project",p.Id,$"ancientScenes.{act}.{slot}",Encode(name)){LocalValue=media}]);
    }

    internal static StudioAnswer? Motion(Project p,string text,ItemRef? focus,ItemRef[] selected)
    {
        if(!Animation(text)||Ask(text)||Layout(text)||!Regex.IsMatch(text,Draw+"|做|添加|加上|补齐|安排|创建|来一|自动|改成|改为"))return null;
        if(Regex.IsMatch(text,@"改名|台词(?!框)|透明度|音量|颜色|效果改|代码|机制|第\s*\d+\s*帧|[XYxy][轴：:]|坐标|保持不变|不要改"))return null;
        var countMatch=Regex.Match(text,@"(\d+)\s*(?:个)?(?:关键)?帧(?!率|每秒|/秒)");
        int count=countMatch.Success?int.Parse(countMatch.Groups[1].Value):9;
        if(!SceneIntent(text,focus))return ActionFrames.Compose(p,text,focus,selected,count);
        var acts=Acts(p,text,focus,selected);
        var time=Regex.Match(text,@"(\d+(?:\.\d+)?)\s*秒");
        var edits=new List<StudioEdit>();
        var notes=new List<string>();
        bool bg=text.Contains("背景"),fg=Regex.IsMatch(text,"角色|立绘|人物");
        foreach(int act in acts)
        foreach(string layer in new[]{"portrait","background"})
        {
            bool back=layer=="background";
            if(bg!=fg && back!=bg)continue;
            string style=Regex.Match(text,"悬浮|漂浮|呼吸|摇摆|推镜|横移|登场|入场|震动|抖动").Value;
            if(bg&&fg&&back&&Regex.IsMatch(text,"推镜|横移"))style=Regex.Match(text,"推镜|横移").Value;
            style=style switch{""=>back?"推镜":"悬浮","入场"=>"登场","漂浮"=>"悬浮","抖动"=>"震动",_=>style};
            bool loop=!Regex.IsMatch(text,"不循环|单次|只播一次") && (style!="登场" || text.Contains("循环"));
            double seconds=time.Success?double.Parse(time.Groups[1].Value,CultureInfo.InvariantCulture):style=="登场"?1.2:style=="震动"?.6:back?8:4;
            var track=Track(layer,style,count,seconds,loop,Regex.IsMatch(text,"轻微|轻柔|缓慢")?.55:text.Contains("大幅")?1.6:1);
            edits.Add(new("ancient",act.ToString(),layer+"Motion",Encode(track)));
            notes.Add($"第{act}章{Layers[layer]} · {style} {seconds}秒 {count}帧");
        }
        return new("已生成可编辑轨道："+string.Join("；",notes),edits.ToArray());
    }
}
