using static Maker.Core.Workspace;
namespace Maker.Core;

static class DesignTests
{
    sealed class Paint:IIconGenerator
    {
        public Task<string> GeneratePng(CodexSettings settings,string prompt,Action<string> activity,CancellationToken token)
        {
            if(prompt.Contains("对话框"))Check(prompt.Contains("4:1"),"wrong dialogue brief");
            return Task.FromResult(Artwork.Card);
        }
    }
    static void Check(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
    static Project Round(Project p,StudioEdit[] edits)
    {
        var next=StudioPatch.Apply(p,p,edits,false);
        var delta=StudioPatch.Diff(p,next);
        Check(!Encode(delta).Contains("iVBOR"),"media in diff");
        Check(Encode(next)==Encode(StudioPatch.Apply(p,p,delta,false)),"reapply");
        var undo=StudioPatch.Inverse(p,next,delta);
        Check(Encode(StudioPatch.Apply(next,next,undo,true))==Encode(p),"undo "+edits[0].Field);
        return next;
    }
    internal static void Run(TextWriter log)
    {
        var p=Defaults.Showcase();
        var keeper=p.Items.Single(i=>i.Id=="Keeper");
        keeper.Motion=new(){Images={["portrait"]=Artwork.Relic}};
        p.AncientScenes.Add(new(){Act=1,Portrait=Artwork.Relic,Background=Artwork.Relic,DialogueBox=Artwork.Relic});
        IconPlan? Plan(string request)=>RelicIcons.Plan(p,request,null,[],false,new());
        StudioEdit[] Generate(string request)
        {
            var plan=Plan(request)??throw new Exception("no plan: "+request);
            return plan.Generate(new Paint(),new(),_=>{},CancellationToken.None).GetAwaiter().GetResult().Edits;
        }
        var box=Generate("给第一章生成并替换对话框 PNG，暗金色");
        var scene=Round(p,box).AncientScenes.Single();
        Check(scene.DialogueBox==Artwork.Card && scene.Portrait==Artwork.Relic && scene.Background==Artwork.Relic,"wrong layer");
        Check(Plan("如何生成第一章对话框？")==null && Plan("不要生成第一章对话框")==null && Plan("给第一章先古立绘生成9帧动画")==null,"unexpected image request");
        var scenes=Generate("给所有先古生成所有图层 PNG");
        Check(scenes.Length==12 && Round(p,scenes).AncientScenes.Count==3,"all scenes");
        Check(Generate("给角色 @Keeper 生成所有部件 PNG").Length==4,"all character assets");
        foreach(var item in p.Items.Where(i=>Material.Types.ContainsKey(i.Kind)))
        {
            var art=Generate($"给 @{item.Id} 生成并替换原创图片 PNG");
            Check(art.Length==1&&art[0].Id==item.Id,"wrong item "+item.Id);
            Round(p,art);
        }
        var photo=new StudioTurn("","@Beacon 图标换成图1","review","card",null,[],false,"","running","",[]);
        var attachment=Material.Attach(p,photo,[Artwork.Relic])!;
        Check(Round(p,attachment.Edits).Items.Single(i=>i.Id=="Beacon").Png==Artwork.Relic,"attachment");
        var copied=SceneDesign.Copy(p,"第二章对话框复用第一章",[])!;
        Check(Round(p,copied.Edits).AncientScenes.Single(s=>s.Act==2).DialogueBox==Artwork.Relic,"reuse");
        const string mixed="给第一章先古生成背景图和推镜动画，9帧";
        var multi=SceneDesign.Finish(p,new("",Generate(mixed)),mixed,null,[]);
        Check(Round(p,multi.Edits).AncientScenes.Single().BackgroundMotion.Frames.Count==9,"mixed motion");
        var design=SceneDesign.Motion(p,"给第一章先古生成立绘悬浮、背景推镜动画，6秒，11帧",null,[])!;
        var tracks=Round(p,design.Edits).AncientScenes.Single();
        Check(tracks.PortraitMotion.Frames.Count==11&&tracks.BackgroundMotion.Duration==6&&tracks.PortraitMotion.Frames[5].Y<0&&
            tracks.BackgroundMotion.Frames[5].Scale>100,"tracks");
        var changed=StudioPatch.Apply(p,p,[new("ancient","1","volume","20")],false);
        var merged=StudioPatch.Apply(p,changed,design.Edits,false);
        Check(merged.AncientScenes.Single().Volume==20,"track merge");
        try{StudioPatch.Apply(p,merged,design.Edits,false);throw new Exception("overwrote concurrent change");}
        catch(InvalidOperationException ex) when(ex.Message.Contains("冲突")){}
        foreach(var style in new[]{"悬浮","呼吸","摇摆","推镜","横移","震动","登场"})
        {
            var track=SceneDesign.Track("portrait",style,64,2,true,1);
            Check(track.Frames[0].Time==0 && track.Frames[^1].Time==100,"endpoints");
        }
        var motion=SceneDesign.Motion(p,"给角色 @Keeper 生成全部动作 7帧",null,[])!;
        var poses=Round(p,motion.Edits).Items.Single(i=>i.Id==keeper.Id).Motion!;
        Check(poses.Frames.Count==6&&poses.Frames.Values.All(a=>a.Count==7&&a.Distinct().Count()>2),"sprite motion");
        Check(poses.Images["portrait"]==Artwork.Relic,"overwrote motion source");
        Round(p,[new("ancient","2","boxOpacity","80"),new("ancient","2","boxColor",Encode("#010203")),new("ancient","2","showAvatar","true")]);
        var itemBefore=p.Items.Single(i=>i.Id=="Chime");
        var descOnly=StudioPatch.Apply(p,p,[new("relic",itemBefore.Id,"desc",Encode("刷新商店"))],false);
        try{MechanicNote.Report(p,descOnly,"改效果为刷新商店","",false);throw new Exception("text-only implementation");}
        catch(InvalidDataException ex) when(ex.Message.Contains("说明")){}
        var pact=Decode<Project>(Encode(p));
        var itemAfter=pact.Items.Single(i=>i.Id==itemBefore.Id);
        itemAfter.Zh="盟约信物";
        itemAfter.Desc="在没有购买任何商品的情况下，可以刷新一次商人所售卖的物品";
        Check(AncientEffects.Fill(pact,itemAfter,1),"shop template");
        Check(MechanicNote.Report(p,pact,"刷新商店","",false).Contains("不是点遗物"),"shop report");
        log.WriteLine("PASS scene design: 12 layers, item PNGs, four parts, attachment, reuse, mixed tracks, 6x7 sprite frames, field merge, undo, shop note and description-only rejection");
    }
}
