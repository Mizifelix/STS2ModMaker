using System.Text.Json;
using static Maker.Core.StudioPatch;
using static Maker.Core.Workspace;

namespace Maker.Core;

static class StudioPatchTests
{
    public static void Run()
    {
        static void Require(bool ok,string step)
        {
            if(!ok)throw new InvalidOperationException("工作台补丁自检失败："+step);
        }
        var p=new Project {
            Items=[
                new(){Kind="card",Id="Arc",Zh="星芒",Png=Artwork.Relic},
                new(){Kind="character",Id="Hero",Motion=new(){Frames=new(){["idle"]=[Artwork.Card]},Spine=new(){["idle.skel"]="AQ=="}}},
                new(){Kind="relic",Id="Wind"}
            ],
            Framework=new(){["Library"]="class Library {}",["Rules"]="class Rules {}"}
        };
        var cost=new StudioEdit("card","Arc","cost","2");
        var name=new StudioEdit("card","Arc","zh",Encode("新星"));
        var first=Apply(p,p,[cost],false);
        var both=Apply(p,first,[name],false);
        var undone=Apply(first,both,Inverse(p,first,[cost]),true);
        Require(first.Items[0].Zh=="星芒" && both.Items[0].Cost==2 && both.Items[0].Zh=="新星" &&
            undone.Items[0].Cost==1 && undone.Items[0].Zh=="新星" && undone.Items[0].Png==Artwork.Relic,"字段合并与独立撤销");

        StudioEdit[] edits=[
            new("project","","author",Encode("测试")),
            new("power","Glow","$add","""{"zh":"光"}"""),
            new("potion","Dew","$add","""{"zh":"露","effects":[{"op":"draw","amount":2}]}"""),
            new("card","Arc","customPower","""{"zh":"灼印"}"""),
            new("framework","Rules","code",Encode("class Rules { const int N = 2; }")),
            new("framework","Library","$delete","null"),
            new("framework","Helpers","code",Encode("class Helpers {}")),
            new("character","Hero","$delete","null")
        ];
        var next=Apply(p,p,edits,true);
        var diff=Diff(p,next);
        Require(diff.Length==edits.Length && Encode(Apply(p,p,diff,true))==Encode(next),"增删、框架和字段重放");
        Require(!Encode(diff).Contains("AQ==") && !Encode(diff).Contains("iVBOR") &&
            !Encode(Inverse(p,next,diff)).Contains("iVBOR"),"差异和撤销记录不得包含图片");
        Require(Encode(Apply(next,next,Inverse(p,next,diff),true))==Encode(p),"撤销恢复原位、图片、动画和框架");

        void Reject(Project live,StudioEdit edit,bool conflict=false,bool allowDelete=false)
        {
            try {Apply(p,live,[edit],allowDelete);}
            catch(InvalidOperationException e) when(conflict && e.Message.Contains("冲突")) {return;}
            catch(Exception e) when(!conflict && e is ArgumentException or JsonException) {return;}
            throw new InvalidOperationException("未阻止无效变更："+edit.Kind+"/"+edit.Id+"."+edit.Field);
        }
        Reject(first,cost with{Value="3"},true);
        Reject(first,new("card","Arc","$delete","null"),true,true);
        Reject(next,new("framework","Rules","code",Encode("")),true);
        Reject(p,new("project","","id",Encode("Other")));
        Reject(p,new("project","","items","[]"));
        Reject(p,new("card","Arc","$delete","null"));
        Reject(p,new("framework","Rules","$delete","null"));
        Reject(p,new("card","Arc","kind",Encode("relic")));
        Reject(p,new("card","Arc","png",Encode("")));
        Reject(p,new("character","Hero","motion","{}"));
        Reject(p,new("card","B","$add","""{"customIconBase64":"AA=="}"""));
        Reject(p,new("card","B","$add","""{"kind":"relic"}"""));
        Reject(p,new("card","Arc","effects","""[{"typo":1}]"""));
        Reject(p,new("card","Arc","effects","""[{"amount":1,"amount":2}]"""));
        Reject(p,new("card","Arc","cost",Encode("3")));
        Reject(p,new("card","Arc","zh","null"));
        Reject(p,new("card","Arc","effects","[null]"));
        Reject(p,new("framework","../A","code",Encode("")));

        p.AncientScenes.Add(new(){Act=1,Avatar=Artwork.Relic,Background=Artwork.Card,Voice="UklGRiYAAABXQVZFZm10IBAAAAABAAEAQB8AAIA+AAACABAAZGF0YQIAAAAAAA=="});
        var copy=DeepCopy(p);
        Require(Encode(copy)==Encode(p)&&ReferenceEquals(copy.Items[0].Png,p.Items[0].Png)&&
            ReferenceEquals(copy.AncientScenes[0].Background,p.AncientScenes[0].Background)&&
            ReferenceEquals(copy.Items[1].Motion!.Frames["idle"][0],p.Items[1].Motion!.Frames["idle"][0]),"媒体投影无损且不复制大字符串");
        copy.Items[1].Motion!.Frames["idle"].Clear();
        copy.Items[1].Motion!.Spine.Clear();
        copy.AncientScenes[0].Voice="";
        Require(p.Items[1].Motion!.Frames["idle"].Count==1&&p.Items[1].Motion!.Spine.Count==1&&p.AncientScenes[0].Voice=="UklGRiYAAABXQVZFZm10IBAAAAABAAEAQB8AAIA+AAACABAAZGF0YQIAAAAAAA==","副本不可修改原图或动画");
        var media=Apply(p,p,[
            new("card","Flare","$add","""{"zh":"耀光"}"""),
            new StudioEdit("card","Flare","png",Encode("图1")){LocalValue=Artwork.Card},
            new StudioEdit("character","Pilot","motion.images.avatar",Encode("图2")){LocalValue=Artwork.Relic},
            new("character","Pilot","$add","""{"zh":"引路人"}"""),
            new StudioEdit("character","Pilot","motion.frames.attack",Encode("图1")){LocalValue=Encode(new[]{Artwork.Card})},
            new("ancient","1","$delete","null")]);
        var mediaDelta=Diff(p,media);
        Require(!Encode(mediaDelta).Contains("iVBOR")&&Encode(Apply(p,p,mediaDelta))==Encode(media)&&
            Encode(Apply(media,media,Inverse(p,media,mediaDelta)))==Encode(p),"新增卡面及角色动作媒体、还原先古图片");
        var rig=DeepCopy(p);
        rig.Items[1].Motion!.Mode="spine";
        var pose=Apply(rig,rig,[new StudioEdit("character","Hero","motion.frames.attack",Encode("图1")){LocalValue=Encode(new[]{Artwork.Relic})}]);
        var poses=Diff(rig,pose);
        Require(pose.Items[1].Motion!.Mode=="frames"&&pose.Items[1].Motion!.Spine.Count==1&&
            Encode(Apply(pose,pose,Inverse(rig,pose,poses)))==Encode(rig),"附图切到帧动画后仍保留骨骼，支持撤销");

        var linked=new Project{
            Powers=[new(){Id="Glow"}],
            Items=[
                new(){Kind="card",Id="Spark",Png=Artwork.Card,CustomPower=new()},
                new(){Kind="relic",Id="Sun"},
                new(){Kind="monster",Id="Wisp"},
                new(){Kind="character",Id="Pilot",StartingDeck=["@Spark","@Spark"],StartingRelics=["@Sun"],Png=Artwork.Relic},
                new(){Kind="character",Id="Guide",StartingDeck=["@Spark","StrikeIronclad"],StartingRelics=["BurningBlood","@Sun"],Png=Artwork.Card},
                new(){Kind="encounter",Id="Pass",Team=["@Wisp"]},
                new(){Kind="event",Id="Seal",Spawn=new(){RequireRelic="@Sun",ForbidRelic="@Sun",RequireCard="@Spark",RequireCharacter="@Pilot"},
                    Pages=[new(){Choices=[new(){NeedCard="@Spark",NeedRelic="@Sun",ForbidRelic="@Sun",NeedCharacter="@Pilot",
                        Effects=[new(){Op="card",Ref="@Spark"},new(){Op="relic",Ref="@Sun"},new(){Op="gold"}]}]}]},
                new(){Kind="monster",Id="Fog",Moves=[new(){Buff="@Glow",Debuff="@SparkPower"}],
                    Effects=[new(){Op="power",Ref="@Glow"}]},
                new(){Kind="card",Id="Bow",Pool="@Pilot",Effects=[new(){Op="spawn",Ref="@Spark"},new(){Op="power",Ref="@SparkPower"}]}
            ]};
        var clean=Apply(linked,linked,[new("card","Spark","$delete","null"),new("relic","Sun","$delete","null"),
            new("power","Glow","$delete","null"),new("monster","Wisp","$delete","null")]);
        var gate=clean.Items[3].Spawn;
        var choice=clean.Items[3].Pages[0].Choices[0];
        Require(clean.Items[0].StartingDeck.Count==10&&clean.Items[0].StartingRelics is ["BurningBlood"]&&
            clean.Items[1].StartingDeck is ["StrikeIronclad"]&&clean.Items[1].StartingRelics is ["BurningBlood"]&&
            clean.Items[2].Team is ["LeafSlimeS"]&&gate.RequireRelic+gate.ForbidRelic+gate.RequireCard==""&&
            choice.NeedCard+choice.NeedRelic+choice.ForbidRelic==""&&choice.Effects is [{Op:"gold"}]&&
            clean.Items[4].Moves is [{Buff:"",Debuff:""}]&&clean.Items[4].Effects.Count+clean.Items[5].Effects.Count==0,
            "级联清理起始卡组、遗物、事件、敌人、遭遇及能力");
        var cleared=Apply(clean,clean,[new("character","Pilot","$delete","null")]);
        Require(cleared.Items[^1].Pool=="ColorlessCardPool"&&cleared.Items[2].Spawn.RequireCharacter==""&&
            cleared.Items[2].Pages[0].Choices[0].NeedCharacter=="","移除角色后重置专属池和出场条件");
        var delta=Diff(linked,clean);
        Require(Encode(Apply(clean,clean,Inverse(linked,clean,delta)))==Encode(linked),"删除级联可原位撤销");
        var game=GameDecompiler.ForCheck();
        foreach(var model in new[]{"StrikeIronclad","DefendIronclad","Bash","BurningBlood"})
            game.Models.Add(new(model=="BurningBlood"?"relic":"card",model,model,model,"","","",[]));
        ProjectCompletion.Apply(clean,game);
        Require(clean.Items.Count==6&&clean.Powers.Count==0&&!ProjectCompletion.Apply(clean,game),"补全不得复活已删项目");
        var legacy=new Project{Items=[new(){Kind="encounter",Id="Pass",Team=["@Wisp"]},new(){Kind="monster",Id="Wisp"}]};
        game.Models.Add(new("act","Overgrowth","Overgrowth","","","","",[]));
        game.Models.Add(new("monster","LeafSlimeS","LeafSlimeS","","","","",[]));
        var result=CodexContract.Apply(legacy,"""{"reply":"移除","deleteItems":[{"kind":"monster","id":"Wisp"}]}""",game);
        Require(result.Project.Items.Single().Team is ["LeafSlimeS"],"兼容接口删除最后一只敌人");
        Overwrite(Require);
    }

    static void Overwrite(Action<bool,string> require)
    {
        var original=new Project {
            Items=[
                new(){Kind="card",Id="Arc",Png=Artwork.Relic},
                new(){Kind="character",Id="Keeper",StartingDeck=["@Arc","StrikeIronclad"],Motion=new(){
                    Images=new(){["portrait"]=Artwork.Relic},Spine=new(){["hero.idle.skel"]="AQ=="}}},
                new(){Kind="event",Id="Visit",Pages=[new(){Choices=[new(){Zh="选项",NeedGold=5}]}]}],
            AncientScenes=[new(){Act=1,Avatar=Artwork.Relic}],
            Framework=new(){["Rules"]="class A {}"}
        };
        var live=DeepCopy(original);
        live.Items[0].Zh="手改";
        live.Items[0].Cost=3;
        live.Items[0].ArtFit=new(X:12);
        live.Items[0].Png="";
        live.Items[1].Motion!.Scale=1.25;
        live.Items[1].Motion!.Fps["idle"]=6;
        live.Items[1].Motion!.Images.Clear();
        live.Items[2].Pages[0].Choices[0].Zh="另一选项";
        live.AncientScenes[0].BoxX=5;
        live.AncientScenes[0].BoxY=4;
        live.AncientScenes[0].Avatar="";
        live.AncientScenes[0].AvatarFit=new(Y:-10);
        live.Framework["Rules"]="class B {}";
        live.Framework["Other"]="class D {}";
        var candidate=DeepCopy(original);
        candidate.Items[0].Cost=2;
        candidate.Items[0].ArtFit=new(Scale:130);
        candidate.Items[0].Png=Artwork.Card;
        candidate.Items[1].Motion!.Images["portrait"]=Artwork.Card;
        candidate.Items[1].Motion!.Spine["hero.idle.skel"]="Ag==";
        candidate.Items[1].Motion!.Fps["attack"]=8;
        candidate.Items[1].Motion!.Frames["attack"]=[Artwork.Card];
        candidate.Items[2].Pages[0].Choices[0].NeedGold=10;
        candidate.AncientScenes[0].BoxX=7;
        candidate.AncientScenes[0].Avatar=Artwork.Card;
        candidate.AncientScenes[0].AvatarFit=new(Focus:"top");
        candidate.Framework["Rules"]="class C {}";
        var edits=Diff(original,candidate);
        var merged=Apply(original,live,edits,overwrite:true);
        var motion=merged.Items[1].Motion!;
        require(merged.Items[0] is {Zh:"手改",Cost:2,ArtFit:{Scale:130,X:12}} && merged.Items[0].Png==Artwork.Card &&
            merged.Items[2].Pages[0].Choices[0] is {Zh:"另一选项",NeedGold:10} &&
            merged.AncientScenes[0] is {BoxX:7,BoxY:4,AvatarFit:{Focus:"top",Y:-10}} &&
            merged.AncientScenes[0].Avatar==Artwork.Card && merged.Framework["Rules"]=="class C {}" &&
            merged.Framework["Other"]=="class D {}","重复槽位覆盖，嵌套手改、先古图层和框架独立合并");
        require(motion.Scale==1.25 && motion.Fps["attack"]==8 && motion.Fps["idle"]==6 &&
            motion.Images["portrait"]==Artwork.Card && motion.Spine["hero.idle.skel"]=="Ag==" &&
            motion.Frames["attack"][0]==Artwork.Card && !Encode(edits).Contains("iVBOR") &&
            !Encode(edits).Contains("Ag=="),"角色素材和轨道局部合并，不持久化二进制");

        // Persisted history only has summaries, not LocalValue/RestoreData.
        var summaries=Decode<StudioEdit[]>(Encode(Diff(live,merged)));
        var later=DeepCopy(merged);
        later.Items[0].ArtFit=later.Items[0].ArtFit with{X=38};
        later.Items[2].Pages[0].Choices[0].NeedHp=4;
        later.AncientScenes[0].AvatarFit=later.AncientScenes[0].AvatarFit with{Y=17};
        later.AncientScenes[0].BoxX=11;
        later.Items[1].Motion!.Fps["idle"]=10;
        var undone=Apply(later,later,Inverse(live,later,summaries),overwrite:true);
        var expected=DeepCopy(live);
        expected.Items[0].ArtFit=new(X:38);
        expected.Items[2].Pages[0].Choices[0].NeedHp=4;
        expected.AncientScenes[0].AvatarFit=new(Y:17);
        expected.Items[1].Motion!.Fps["idle"]=10;
        require(Encode(undone)==Encode(expected),"仅凭原始快照、当前版本和摘要跨轮撤销，并保留嵌套变化");

        var collision=Apply(new(),original,[new("card","Arc","$add","""{"zh":"新名","cost":1}""")],overwrite:true);
        var again=Apply(new(),merged,[new("card","Arc","$add","""{"zh":"新名","cost":1}""")],overwrite:true);
        require(collision.Items.Count==3 && again.Items[0] is {Zh:"新名",Cost:2} &&
            again.Items[0].Png==Artwork.Card,"同键新增就地更新非默认字段");
        StudioEdit[] remove=[new("card","Arc","$delete","null"),new("ancient","1","$delete","null"),
            new("framework","Rules","$delete","null")];
        var deleted=Apply(original,merged,remove,overwrite:true);
        require(deleted.Items[0].StartingDeck is ["StrikeIronclad"] && deleted.AncientScenes.Count==0 &&
            !deleted.Framework.ContainsKey("Rules") && Encode(Apply(original,deleted,remove,overwrite:true))==Encode(deleted),
            "删除已修改条目时仍级联清理，重复删除无副作用");
        var cascade=Diff(original,Apply(original,original,remove));
        deleted.Items[0].StartingDeck.Add("Bash");
        var replay=Apply(original,deleted,cascade,overwrite:true);
        require(replay.Items[0].StartingDeck is ["StrikeIronclad","Bash"],"并发重复级联不得按旧位置误删后移的牌");
    }
}
