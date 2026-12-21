using System.Text.RegularExpressions;
using static Maker.Core.Workspace;

namespace Maker.Core;

// Only consume complete framing requests. Named items, generation, discussion and combined
// gameplay instructions continue through the normal model/structured-patch path.
static class FitRequest
{
    static readonly Regex Words=new(
        @"帮我|给我|麻烦|请|直接|把|将|都|一起|并且|并|和|与|也|的|一下|吧|好|到|做|按|切换|调整|设置|设为|改为|改成|为|成|用|让|确认|填充|自动|一键|适配|铺满|填满|占满|全屏|屏幕|画面|画幅|窗口|比例|等比|位置|模式|重心|完整|保留|适应|居中|偏上|偏下|人脸|主体|对齐|"+
        @"当前|这张|这个|这件|这些|本章|这章|本层|选中|勾选|已选|选区|全选|全部|所有|全|整个|工程|项目|批量|每一?[张个件]|第?[123一二三][章层幕]|"+
        @"卡牌?|卡面|事件|遗物|药水|角色|先古|场景|背景|立绘|头像|对话框|插画|图片|素材|图标|图|[，、,。！!：:·/]");
    static readonly (string Kind,string Pattern)[] Kinds=[
        ("card","卡"),("relic","遗物"),("potion","药水"),("character","角色"),("event","事件")];

    internal static StudioAnswer? Try(Project p,StudioTurn turn)
    {
        if(turn.Mode is not ("instant" or "direct" or "review") || turn.Reference!="" || turn.Text.Length>180)return null;
        string text=Regex.Replace(turn.Text,@"\s+","");
        bool Has(string pattern)=>Regex.IsMatch(text,pattern);
        if(!Has("铺满|填满|占满|适配|完整保留|完整适应|偏上|偏下") || Words.Replace(text,"")!="")return null;
        if(!Has("铺满|填满|占满|屏幕|全屏|画幅|插画|图|立绘|头像|背景|对话框|卡面|偏上|偏下|素材"))return null;
        bool full=Has("完整"),up=Has("偏上"),down=Has("偏下");
        if(full && Has("铺满|填满|占满") || up&&down)return null;
        var fit=new ArtFit(full?"contain":"cover",up?"top":down?"bottom":"center");
        var selected=turn.Selected.ToHashSet();
        if(selected.Count==0 && Has("选中|勾选|已选|选区"))return new("请先勾选需要适配的条目。",[]);
        var kinds=Kinds.Where(k=>Has(k.Pattern)).Select(k=>k.Kind).ToHashSet();
        var chapters=Regex.Matches(text,@"第?([一二三123])[章层幕]");
        if(chapters.Count>1)return null;
        int chapter=chapters.Count==0 || Has("(?:全部?|所有)三章")?0:"一二三123".IndexOf(chapters[0].Groups[1].Value,StringComparison.Ordinal)%3+1;
        bool scene=Has("背景|头像|对话框|场景") || Has("立绘")&&!kinds.Contains("character") ||
                   kinds.Count==0&&(chapter!=0 || Has("先古|本章|本层|这章"));
        bool batch=Has("全部|所有|全工程|全项目|整个|批量|这些|每");
        bool current=Has("当前|这张|这个|这件|本章|本层|这章") ||
                     !batch&&selected.Count==0&&turn.Focus!=null&&kinds.Count==0&&!scene;
        int targets=0;
        List<StudioEdit> edits=[];
        void Add(ItemRef item,string field,ArtFit old)
        {
            targets++;
            if(old!=fit)edits.Add(new(item.Kind,item.Id,field,Encode(fit)));
        }
        if(!scene || kinds.Count>0)
        foreach(var i in p.Items)
        {
            if(!Kinds.Any(k=>k.Kind==i.Kind) || kinds.Count>0&&!kinds.Contains(i.Kind))continue;
            if(i.Png=="" && !(i.Kind=="character" && i.Motion?.Images.GetValueOrDefault("portrait") is {Length:>0}))continue;
            var key=new ItemRef(i.Kind,i.Id);
            if(selected.Count!=0&&!selected.Contains(key) || current&&turn.Focus!=key)continue;
            if(i.Kind=="relic" && Has("先古遗物") && !Regex.IsMatch(i.Id,@"^Ancient[123]_"))continue;
            if(chapter!=0 && i.Kind=="relic" && !i.Id.StartsWith($"Ancient{chapter}_",StringComparison.Ordinal))continue;
            Add(key,"artFit",i.ArtFit);
        }

        if(scene || kinds.Count==0)
        foreach(var s in p.AncientScenes)
        {
            var key=new ItemRef("ancient",s.Act.ToString());
            if(chapter!=0&&s.Act!=chapter || current&&chapter==0&&turn.Focus!=key)continue;
            if(selected.Count!=0&&!selected.Contains(key)&&(!scene || selected.Any(r=>r.Kind=="ancient")))continue;
            bool all=!Has("背景|立绘|头像|对话框");
            if(s.Background!="" && (all||Has("背景")))Add(key,"backgroundFit",s.BackgroundFit);
            if(s.Portrait!="" && (all||Has("立绘")))Add(key,"portraitFit",s.PortraitFit);
            if(s.Avatar!="" && (all||Has("头像")))Add(key,"avatarFit",s.AvatarFit);
            if(s.DialogueBox!="" && (all||Has("对话框")))Add(key,"dialogueBoxFit",s.DialogueBoxFit);
        }
        if(targets==0)return new("指定范围没有可适配的自定义图片。请先导入图片或选择目标。",[]);
        var label=(full?"完整保留":"自动铺满")+" · "+(up?"偏上":down?"偏下":"居中");
        return new($"{targets} 张图片{(edits.Count==0?"已适配":"采用")}「{label}」，保留原图。",edits.ToArray());
    }

    internal static void Test(TextWriter log)
    {
        static void Check(bool ok,string name){if(!ok)throw new InvalidDataException("画幅指令："+name);}
        var project=new Project{
            Items=[new(){Kind="card",Id="Arc",Png=Artwork.Card,ArtFit=new("contain","top",120)},
                   new(){Kind="card",Id="Spark",Png=Artwork.Card,ArtFit=new("contain")}],
            AncientScenes=[new(){Act=1,Background=Artwork.Card,BackgroundFit=new("contain")},
                new(){Act=3,Background=Artwork.Card,BackgroundFit=new("contain"),Portrait=Artwork.Relic}]
        };
        var focus=new ItemRef("card","Arc");
        var turn=new StudioTurn("","帮我把先古背景和这些卡牌图片自动适配铺满屏幕","direct","overview",null,[focus],true,"","running","",[]);
        var edits=Try(project,turn)!.Edits;
        Check(edits.Length==3 && edits.Count(e=>e.Field=="backgroundFit")==2,"混合选区");
        var next=StudioPatch.Apply(project,project,edits);
        Check(next.Items[0].ArtFit==new ArtFit() && next.Items[1].ArtFit.Mode=="contain" &&
            next.AncientScenes.All(s=>s.BackgroundFit==new ArtFit()) && Try(next,turn)!.Edits.Length==0,"选区与幂等");
        var changes=StudioPatch.Diff(project,next);
        Check(Encode(StudioPatch.Apply(next,next,StudioPatch.Inverse(project,next,changes)))==Encode(project),"无损撤销");
        var free=turn with{Selected=[]};
        Check(Try(next,free with{Text="第三章先古背景完整保留，重心偏下"})!.Edits is [{Kind:"ancient",Id:"3",Field:"backgroundFit"}],"指定章节");
        Check(Try(next,free with{Text="当前卡牌插画自动铺满偏上",Focus=focus})!.Edits is [{Kind:"card",Id:"Arc"}],"当前卡牌");
        Check(Try(next,free with{Text="把全工程图片切换为完整保留"})!.Edits.Length==4,"全工程");
        Check(Try(project,turn with{Mode="ancient"})==null && Try(project,turn with{Text="新画一张卡牌图片并铺满"})==null &&
            Try(project,turn with{Text="把卡牌改为两费并自动适配屏幕"})==null,"不能拦截混合需求或先古清单预览");
        log.WriteLine("PASS automatic framing request: selected cards with explicit backgrounds, chapter, current, project, idempotence, undo");
    }
}
