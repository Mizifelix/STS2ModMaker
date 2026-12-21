using static Maker.Core.Workspace;
namespace Maker.Core;

static class DesignTests
{
    sealed class Paint:IIconGenerator
    {
        public Task<string> GeneratePng(CodexSettings settings,ImageBrief brief,Action<string> activity,CancellationToken token)
        {
            if(brief.Prompt.Contains("对话框"))Check(brief.Prompt.Contains("4:1"),"wrong dialogue brief");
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

    static void Dialogue(TextWriter log)
    {
        var p=Decode<Project>("""{"id":"DialogueTest","ancientScenes":[{"act":1,"dialogue":"欢迎。"}]}""");
        Check(p.AncientScenes.Single() is {BoxX:0,BoxY:0,BoxScale:100,BoxWidth:680,BoxHeight:76,TextPadX:26,TextPadY:14,
            FontSize:24,AvatarSize:76,AvatarGap:12,AvatarX:0,AvatarY:0,ShowTitle:true,TitleX:0,TitleY:0,TitleScale:100},
            "legacy dialogue defaults");
        foreach(var (field,min,max) in new[]{("boxX",-80,80),("boxY",-85,45),("boxScale",40,200),
            ("boxWidth",240,1500),("boxHeight",40,360),("textPadX",6,180),("textPadY",4,120),("fontSize",14,52),
            ("avatarSize",28,320),("avatarGap",-160,240),("avatarX",-360,360),("avatarY",-360,360),
            ("titleX",-60,60),("titleY",-45,65),("titleScale",30,180)})
        {
            StudioEdit Edit(int n)=>new("ancient","1",field,Encode(n));
            var moved=Round(p,[Edit(min)]);
            Round(p,[Edit(max)]);
            try{StudioPatch.Apply(p,moved,[Edit(max)]);throw new Exception("overwrote "+field);}
            catch(InvalidOperationException ex) when(ex.Message.Contains("冲突")){}
            foreach(int invalid in new[]{min-1,max+1})
            {
                try{StudioPatch.Apply(p,p,[Edit(invalid)]);throw new Exception("accepted invalid "+field);}
                catch(ArgumentException ex) when(ex.Message.Contains(field.StartsWith("title")?"大标题":"对话框")){}
            }
        }
        var turn=new StudioTurn("","调整优化对话框位置 头像的话是这个图给我做这个角色头像","direct",
            "ancients",new("ancient","1"),[],true,"","running","",[],HadPhoto:true,ImageCount:1);
        string[] photos=[Artwork.Relic];
        Check(ImageEdits.Direct(p,turn,photos)==null &&
            SceneDesign.Pictures(p,"第一章生成独立头像并调整对话框位置",turn.Focus,[]).Length==0,"mixed edit became a picture-only job");
        var fit=new ArtFit("cover","top",135);
        var edits=ImageEdits.Resolve(p,[
            new("ancient","1","boxX","-6.25"),new("ancient","1","boxY","4.5"),new("ancient","1","boxScale","88"),
            new("project",p.Id,"ancientScenes.1.avatar",Encode("@img1")),
            new("ancient","1","showAvatar","true"),new("ancient","1","avatarFit",Encode(fit))],photos);
        var result=Round(p,edits);
        var scene=result.AncientScenes.Single();
        Check(scene is {BoxX:-6.25,BoxY:4.5,BoxScale:88,ShowAvatar:true} && scene.Avatar==photos[0] &&
            scene.AvatarFit==fit && scene.DialogueBoxFit==new ArtFit(),"independent dialogue geometry and face crop");
        var prompt=StudioPrompt.Compose(result,turn,[]);
        Check(prompt.Contains("\"boxX\":-6.25")&&prompt.Contains("\"boxY\":4.5")&&prompt.Contains("\"boxScale\":88")&&
            prompt.Contains("avatarFit")&&prompt.Contains("@img1")&&!prompt.Contains("iVBOR"),"dialogue context");
        var newer=StudioPatch.Apply(p,p,[new("ancient","1","boxY","-12")]);
        var merged=StudioPatch.Apply(p,newer,[edits[0]]);
        Check(merged.AncientScenes.Single() is {BoxX:-6.25,BoxY:-12},"independent dialogue field merge");
        var legacy=CodexContract.Apply(p,"""
            {"reply":"调整","upsertAncients":[{"id":"1","boxX":-6.25,"boxY":4.5,"boxScale":88,
            "boxWidth":900,"boxHeight":112,"textPadX":34,"textPadY":16,"fontSize":28,
            "avatarSize":128,"avatarGap":-24,"avatarX":-3.5,"avatarY":2.75,
            "showTitle":false,"titleX":3,"titleY":-21,"titleScale":75}]}
            """,GameDecompiler.ForCheck());
        var delta=StudioPatch.Diff(p,legacy.Project);
        var layout=Round(p,delta);
        Check(delta.Length==16 && Encode(layout)==Encode(legacy.Project),"upsertAncients geometry");
        var restoreTitle=StudioPatch.Inverse(p,layout,delta.Where(e=>e.Field=="showTitle").ToArray());
        var changed=StudioPatch.Apply(layout,layout,[new("ancient","1","avatarX","23.5")]);
        Check(StudioPatch.Apply(layout,changed,restoreTitle).AncientScenes.Single() is
            {ShowTitle:true,TitleScale:75,AvatarX:23.5,AvatarGap:-24},"title undo changed independent geometry");
        var stageTurn=turn with{Text="把头像放大贴紧对话框左侧，把标题移开别挡脸",HadPhoto=false,ImageCount=0};
        Check(FitRequest.Try(p,stageTurn)==null && AncientChat.Try(p,stageTurn,[])==null,"layout consumed as crop or attachment");
        foreach(var request in new[]{stageTurn.Text,"第一章先古头像改成128px","修改头像间距为-24","把对话框改成900像素宽"})
            Check(RelicIcons.Plan(p,request,stageTurn.Focus,[],false,new())==null,"layout became image job: "+request);
        var context=StudioPrompt.Compose(layout,stageTurn,[]);
        foreach(var e in delta)
            Check(context.Contains("\""+e.Field+"\":"+e.Value) && SceneDesign.Guide.Contains(e.Field),"missing AI layout "+e.Field);
        string source=AncientVisuals.Generate(layout);
        foreach(string token in new[]{
            "WorkshopAncientVisuals","[1] = new(","-6.25, 4.5, 88, 900, 112, 34, 16, 28, 128, -24, -3.5, 2.75, false, 3, -21, 75,",
            "WorkshopDialogueArt","TextureRect.StretchModeEnum.Scale","holder.ClipContents = false","Container.SignalName.SortChildren",
            "if (!box.HasMeta(originKey))","ApplyDialogueTransform(____dialogueContainer, design)","box.Position = origin + stage *",
            "box.Scale = Vector2.One *","box.GetMeta(key).AsVector4()","CallDeferred()","design.AvatarSize, design.AvatarSize",
            "avatar.ZIndex = 2","\"separation\", design.AvatarGap","icon.OffsetLeft = (float)design.AvatarX","icon.OffsetBottom = (float)design.AvatarY",
            "design.BoxWidth, design.BoxHeight","design.TextPadX + 16","\"margin_bottom\", design.TextPadY","normal_font_size",
            "mono_font_size","AddThemeFontSizeOverride(font, design.FontSize)","ShowNameBanner","____ancientNameBanner.Visible = false",
            "ShowTitle: false","design.TitleX, (float)design.TitleY","design.TitleScale / 100.0"})
            Check(source.Contains(token),"missing scene-only visual: "+token);
        log.WriteLine("PASS dialogue: 16 layout defaults, bounds, merge/conflict, AI round-trip + single-field undo, avatar/photo, scene-only Godot scale/sort/padding/title generation");
    }

    internal static void Run(TextWriter log)
    {
        Dialogue(log);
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
