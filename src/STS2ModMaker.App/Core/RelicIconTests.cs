using System.Buffers.Binary;
using System.Collections.Concurrent;
using static Maker.Core.Workspace;

namespace Maker.Core;

static class RelicIconTests
{
    sealed class Painter(CancellationTokenSource? stop=null) : IIconGenerator
    {
        internal readonly ConcurrentBag<ImageBrief> Briefs=[];
        public Task<string> GeneratePng(CodexSettings settings,ImageBrief brief,Action<string> activity,CancellationToken token)
        {
            Briefs.Add(brief);
            activity("收到图像数据");
            stop?.Cancel();
            token.ThrowIfCancellationRequested();
            return Task.FromResult(Artwork.Card);
        }
    }

    static void Check(bool ok,string what)
    {
        if(!ok)throw new InvalidOperationException("生图自检失败："+what);
    }

    static (int Width,int Height) FittedSize(string png,string kind)
    {
        Check(png==Artwork.Card,"保留模型生成的未裁切源图："+kind);
        var bytes=ArtFitter.Fit(Convert.FromBase64String(png),kind,new());
        PckArchive.CheckPng(bytes);
        return (BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)),BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20)));
    }

    static void Reversible(Project before,Project after)
    {
        var changes=StudioPatch.Diff(before,after);
        Check(!Encode(changes).Contains("iVBOR"),"差异摘要不含图片");
        var applied=StudioPatch.Apply(before,before,changes);
        Check(Encode(applied)==Encode(after),"快照重新合并");
        var undo=StudioPatch.Inverse(before,applied,changes);
        Check(Encode(StudioPatch.Apply(applied,applied,undo))==Encode(before),"无损撤销");
    }

    internal static void Run(Project template)
    {
        var p=Decode<Project>(Encode(template));
        var first=p.Items.First(i=>i.Kind=="relic");
        var second=p.Items.Where(i=>i.Kind=="relic").Skip(1).First();
        first.Png=Artwork.Relic;
        ItemRef focus=new("relic",first.Id),other=new("relic",second.Id);
        const string request="给我把每一个遗物图做好换好喽";
        const string follow="拿你给我绘制 开始直接修改";
        IconPlan? Plan(string text,params ItemRef[] selected)=>RelicIcons.Plan(p,text,focus,selected,false,new AiProfile());
        var batch=Plan(request)!;
        Check(batch.Items.Length==27 && batch.Items.All(i=>i.Kind=="relic"),"聚焦不等于限定");
        foreach(var text in new[]{"请为全部遗物分别生成原创图标","把27个先古遗物图标重做，不要改机制","把当前遗物按杀戮尖塔画风各自生成图片","这些遗物都给我做好对应的图标替换"})
            Check(Plan(text)!.Items.Length==27 && RelicIcons.Plan(p,text,null,[],false,new())!.Items.Length==27,text);
        var holy=p.Items.Single(i=>i.Kind=="relic" && i.Zh=="圣水");
        Check(RelicIcons.Plan(p,"给圣水画个图标",null,[],false,new(),[request])!.Items.Single().Id==holy.Id,
            "明确点名圣水时不沿用上轮批量范围");
        Check(Plan(request,other)!.Items.Single().Id==second.Id && Plan("第二章所有遗物生成图标")!.Items.Length==9,"所选与章节");
        Check(Plan("给全部卡牌画图")!.Items.Length==4 && Plan("给当前遗物画图")!.Items.Single().Id==first.Id,"卡牌批量与单项定位");
        Check(Plan("如何重做图标？")==null && Plan("改名称，不要换图标")==null &&
            Plan("新建遗物并画图")==null && Plan("给所有遗物画图并把数值调高")==null &&
            Plan("把剧情改成：为所有遗物生成图标")==null,"非执行语境及混合任务分流");
        var resumed=RelicIcons.Plan(p,follow,null,[],false,new(),[request])!;
        Check(resumed.Items.Select(i=>i.Id).SequenceEqual(batch.Items.Select(i=>i.Id)),"无焦点追问");
        Check(RelicIcons.Plan(p,"把这些全画了换上",null,[],false,new(),["看看第二章所有遗物","好"])!.Items.Length==9,"跨轮章节指代");
        Check(RelicIcons.Plan(p,follow,null,[other],false,new(),[request])!.Items.Single().Id==second.Id,"追问尊重勾选");
        Check(RelicIcons.Plan(p,"把这些全画了换上",null,[],false,new(),[RelicIcons.Context("看看这几个",[focus,other])])!
            .Items.Select(i=>i.Id).SequenceEqual([first.Id,second.Id]),"跨页面承接上轮所选");
        Check(RelicIcons.Plan(p,"开始直接修改",null,[],false,new(),[request])!.Items.Length==27 &&
            RelicIcons.Plan(p,"开始直接修改",null,[],false,new(),["修改全部卡牌机制"])==null,"只承接明确的生图请求");
        Check(Plan("给第一章先古生成背景图")!.Items.Single().Field=="ancientScenes.1.background","先古背景定位");
        var turn=new StudioTurn("",request,"review","home",focus,[],true,"","running","",[]);
        var prompt=StudioPrompt.Compose(p,turn,[]);
        Check(batch.Items.All(i=>prompt.Contains(i.Id)) && !prompt.Contains("iVBOR") && prompt.Contains("iconJobs") && !prompt.Contains("禁止调用生图工具"),"图标上下文");
        var original=Encode(p);
        var game=new GameDecompiler(new ChildRunner(CancellationToken.None));
        var edits=RelicIcons.Resolve(p,turn with{Text="复制遗物图标"},[new("relic",second.Id,"png",Encode("@"+first.Id))],game);
        var updated=StudioPatch.Apply(p,p,edits,false);
        Check(updated.Items.Single(i=>i.Id==second.Id).Png==first.Png && !Encode(edits).Contains("iVBOR"),"本地引用");
        Reversible(p,updated);

        var painter=new Painter();
        var phases=new ConcurrentBag<string>();
        var answer=new IconJob(resumed,painter,new()).Generate(phases.Add,CancellationToken.None).GetAwaiter().GetResult();
        var painted=resumed.Result(p,answer);
        Check(painter.Briefs.Count==27 && phases.Any(s=>s.StartsWith("已绘制 27/27")) && !Encode(answer).Contains("iVBOR"),"逐张进度、图片不进聊天");
        for(int n=0;n<resumed.Items.Length;n++)
            Check(phases.Contains($"正在绘制 {n+1}/27：{resumed.Items[n].Title} · 收到图像数据"),"绘图回调保留条目序号和名称");
        Check(painted.Changes.Count==27 && painted.Project.Items.Where(i=>i.Kind=="relic").All(i=>FittedSize(i.Png,i.Kind)==(256,256)),"27 张校验后整批提交");
        Reversible(p,painted.Project);
        using var stop=new CancellationTokenSource();
        try
        {
            new IconJob(resumed,new Painter(stop),new()).Generate(_=>{},stop.Token).GetAwaiter().GetResult();
            throw new InvalidOperationException("未响应停止");
        }
        catch(OperationCanceledException) when(stop.IsCancellationRequested){}
        Check(Encode(p)==original,"取消与生成均不修改原始工程");
        ModelJobs();
    }

    static void ModelJobs()
    {
        var p=Defaults.Showcase();
        p.Items.Single(i=>i.Id=="Beacon").Png="";
        p.Items.Single(i=>i.Id=="OldPier").Png="";
        Check(RelicIcons.Plan(p,"给所有事件生成插画",null,[],false,new())!.Items.Single().Id=="OldPier","事件插画目标");
        p.Items.Single(i=>i.Id=="Keeper").Motion=new(){Images={["portrait"]=Artwork.Relic,["avatar"]=Artwork.Card}};
        IconRequest[] jobs=[
            new("relic","Chime","青铜风铃"),new("card","Beacon","月色下的灯塔"),
            new("event","OldPier","潮汐中的古老栈桥"),
            new("character","Keeper","守灯人站姿"),new("potion","Stardew","深蓝色星光药剂瓶"),
            new("ancient","1","立绘：雾海引路人"),new("ancient","1","背景：云层"),new("ancient","1","头像：灯火")
        ];
        var parsed=StudioPrompt.ReadAnswer(Encode(new{reply="绘图",edits=Array.Empty<StudioEdit>(),iconJobs=jobs}));
        var assistant=CodexContract.Apply(p,Encode(new{reply="绘图",iconJobs=jobs}),GameDecompiler.ForCheck());
        Check(parsed.IconJobs.SequenceEqual(jobs) && assistant.IconJobs.SequenceEqual(jobs),"两种助手的生图协议");
        var plan=RelicIcons.FromJobs(p,parsed.IconJobs,[],new(){Protocol="openai-responses",ImageModel="test"});
        var painter=new Painter();
        var answer=plan.Generate(painter,new(),_=>{},CancellationToken.None).GetAwaiter().GetResult();
        var result=plan.Result(p,answer);
        var hero=result.Project.Items.Single(i=>i.Id=="Keeper");
        var scene=result.Project.AncientScenes.Single();
        Check(result.Changes.Count==jobs.Length && painter.Briefs.Any(b=>b.Prompt.Contains("月色下的灯塔") && !b.Transparent && b.Size=="1536x1024"),"结构化生图清单与逐项提示");
        Check(FittedSize(scene.Background,"background")==(1920,1080) && FittedSize(scene.Portrait,"portrait")==(1280,700) &&
            FittedSize(scene.Avatar,"avatar")==(256,256),"先古图层与尺寸");
        Check(FittedSize(hero.Motion!.Images["portrait"],"character")==(1024,1536) && hero.Motion.Images["avatar"]==Artwork.Card,"角色立绘与原有素材");
        Check(FittedSize(result.Project.Items.Single(i=>i.Id=="Beacon").Png,"card")==(500,380) &&
            FittedSize(result.Project.Items.Single(i=>i.Id=="OldPier").Png,"event")==(1024,576) &&
            FittedSize(result.Project.Items.Single(i=>i.Id=="Stardew").Png,"potion")==(256,256),"卡牌、事件与药水");
        Reversible(p,result.Project);
        void Reject(IconRequest[] invalid,params ItemRef[] selected)
        {
            try {RelicIcons.FromJobs(p,invalid,selected,new());}
            catch(InvalidDataException){return;}
            throw new InvalidOperationException("错误的生图任务被接受");
        }
        Reject([jobs[0],jobs[0]]);
        Reject([jobs[0]],new ItemRef("card","Beacon"));
        Reject([new("relic","Beacon","类型不符")]);
        Reject([new("ancient","4","越界")]);
        Reject([new("relic","Chime"," ")]);
    }
}
