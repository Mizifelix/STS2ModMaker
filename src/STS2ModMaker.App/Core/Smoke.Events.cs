using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using static Maker.Core.Workspace;
namespace Maker.Core;

static partial class Smoke
{
    internal static string EventReply(string prompt)
    {
        if(!new[]{"范围=已勾选","IsAllowed(IRunState","EventOption(this,null","lockedZh","\"spawn\":","\"OldPier\"","\"LowTide\"","中文成果界面"}.All(prompt.Contains))
            throw new InvalidDataException("事件提示词缺少范围、中文要求或速查表");
        return Encode(new{reply="已调整两处海雾事件的出现条件、奖励与隐藏路线。",upsertEvents=new object[]{
            new{id="OldPier",isShared=true,acts=new[]{"Overgrowth","Hive"},
                spawn=new{summary="雾海风铃在低潮时才会响起。",minFloor=4,maxFloor=15,minGold=50,maxHpPct=75,requireRelic="@Chime",expr="runState.TotalFloor != 8"},
                preConditionSummary="进场时记下金币数量",postConditionSummary="离开时清除记录",
                customExtraMembers="private int openingGold;",preCode="openingGold = Owner!.Gold;",
                afterStartCode="_ = openingGold;",postCode="openingGold = 0;",
                vars=new[]{new{name="Toll",amount=6}},pages=new object[]{
                    new{text="雾海中传来铃声。栈桥尽头，一只铜匣正泛着微光。",english="A bell rings. A brass case gleams at the end of the pier.",
                        choices=new object[]{
                            new{zh="撬开铜匣",en="Open the case",text="失去 {Toll} 点生命，获得星芒斩。",english="Lose {Toll} HP. Gain Starlit Arc.",
                                needGold=80,needHp=7,failMode="lock",lockedZh="需要至少 80 金币和 7 点生命。",lockedEn="Requires 80 gold and 7 HP.",
                                preCode="var hp = Owner!.Creature.CurrentHp;",postCode="if (hp > Owner!.Creature.CurrentHp) await PlayerCmd.GainGold(1m, Owner);",
                                postConditionSummary="受伤后再获得 1 金币",next=1,effects=new object[]{new{op="loseHp",@var="Toll",amount=6},new{op="card",@ref="@Beacon"}}},
                            new{zh="敲响归途之铃",en="Ring the bell",text="降低 2 点生命上限，获得雾海风铃。",english="Lose 2 Max HP. Gain Fog Chime.",
                                needGold=0,needCharacter="@Keeper",failMode="hide",next=2,effects=new object[]{new{op="loseMaxHp",amount=2},new{op="relic",@ref="@Chime"}}}
                        }},
                    new{text="匣中的星光落在你的掌心。",english="Starlight fills your palm."},
                    new{text="远处的灯塔回应了你。",english="The lighthouse answers."}}},
            new{id="LowTide",spawn=new{minHpPct=10,requireCard="@TideToken",forbidRelic="Anchor",requireCharacter="Silent",requireUpgradable=true,
                    requireRemovable=true,requireHasPotion=true,requirePotionSlot=true,maxGold=300},
                pages=new[]{new{choices=new object[]{
                    new{needRelic="@TideSeal",needCard="@Beacon",forbidRelic="BurningBlood",needUpgradable=true,needRemovable=true,
                        needHasPotion=true,needPotionSlot=true,minHpPct=10,maxHpPct=90,needExpr="Owner!.Gold >= 2",failMode="lock",
                        effects=new object[]{new{op="loseHp",amount=2},new{op="loseMaxHp",amount=1}}},
                    new{zh="迎战",en="Fight",effects=new[]{new{op="fight",@ref="@NightWatch"}}}}}}}
        }});
    }

    static async Task EventChecks(Func<string,object,Task<string>> api,bool http)
    {
        var project=Defaults.Showcase();
        var id=project.Id=http?"EventHttp":"EventCheck";
        var oldPier=project.Items.Single(x=>x.Id=="OldPier");
        var tide=new Item{Kind="event",Id="LowTide",Zh="落潮时分",En="Low Tide",
            Pages=[new(){Text="潮水退去。",English="The tide recedes.",Choices=[new(),new()]}]};
        project.Items.Add(tide);
        await api("save",new{project});
        await api("codex/clear",new{id});
        string Hash()=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Cache("checks","projects",id+".json"))));
        string before=Hash();
        var job=Decode<AssistantProgress>(await api("codex/start",new{id,text="海雾双事件体检：批量添加出现门槛、选项锁定与隐藏分支",scopeMode="selected",
            selectedItems=new[]{new ItemRef("event","OldPier"),new ItemRef("event","LowTide")},gptAutonomy=false}));
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(75));
        while(job.Running)
        {
            await Task.Delay(80,limit.Token);
            job=Decode<AssistantProgress>(await api("codex/poll",new{job.TaskId}));
        }
        var msg=Decode<Chat>(File.ReadAllText(Path.Combine(OfflineCodex.Folder,"codex_chats",id+".json"))).Messages.Last();
        if(job.Error!=null)throw new InvalidDataException(job.Error+" "+msg.Details);
        var changed=Decode<Project>(await api("load",new{id}));
        var build=job.Build!;
        Note(build.Log);
        Test(job.Applied&&build.Files.Count==3&&build.Log.Contains("0 Warning(s)")&&build.Log.Contains("0 Error(s)"),id+" 真构建 0 Warning / 0 Error");
        var pier=changed.Items.Single(i=>i.Id=="OldPier");
        Test(!msg.Local&&msg.ProfileName==(http?"星桥测试":"本机 Codex CLI")&&pier.IsShared&&pier.Png==oldPier.Png&&
             changed.Items.Any(i=>i.Kind=="relic"&&i.Id=="TideSeal")&&changed.Items.Any(i=>i.Kind=="card"&&i.Id=="TideToken")&&before!=Hash(),
             id+" 双事件批量、护图与缺失卡牌遗物自动补全");
        string Src(string name)=>File.ReadAllText(Path.Combine(build.Source,id+"_"+name+".cs"));
        var src=Src("OldPier");
        Test(new[]{"base.IsAllowed(runState)","runState.Players.All","TotalFloor >= 4","MaxHp * 75m","TotalFloor != 8","new EventOption(this, null",
            ".ThatDoesDamage(",".ThatDecreasesMaxHp(",".WithRelic<","HoverTipFactory.FromRelic","options.All(option => option.IsLocked)","LeaveSafely",
            "DynamicVar(\"Toll\", 6m)","base.BeforeEventStarted","base.AfterEventStarted","base.OnEventFinished"}.All(src.Contains)
            &&!src.Contains("OPT1_LOCKED")&&Src("LowTide").Contains(".ThatWillKillPlayerIf("),id+" 原生锁定、隐藏、变量、危险提示与离开兜底");
        using(var pe=new PEReader(File.OpenRead(Path.Combine(build.Folder,id+".dll"))))
        {
            var md=pe.GetMetadataReader();
            var type=md.TypeDefinitions.Select(md.GetTypeDefinition).Single(t=>md.GetString(t.Name)==id+"_OldPier");
            var virtuals=type.GetMethods().Select(md.GetMethodDefinition)
                .Where(m=>(m.Attributes&(MethodAttributes.Virtual|MethodAttributes.NewSlot))==MethodAttributes.Virtual)
                .Select(m=>md.GetString(m.Name)).ToHashSet();
            Test(virtuals.IsSupersetOf(["IsAllowed","get_IsShared","BeforeEventStarted","AfterEventStarted","OnEventFinished","GenerateInitialOptions"]),id+" 事件重写元数据");
        }
        var pck=new PckArchive(Path.Combine(build.Folder,id+".pck"));
        foreach(string lang in new[]{"zhs","eng"})
        {
            var loc=Decode<Dictionary<string,string>>(pck.Text($"{id}/localization/{lang}/events.json"));
            bool zh=lang=="zhs";
            var prefix=GameDecompiler.Slug(id+"_OldPier")+".pages.";
            Test(loc[prefix+"INITIAL.options.OPT0_LOCKED.description"]==(zh?"需要至少 80 金币和 7 点生命。":"Requires 80 gold and 7 HP.")&&
                 loc[prefix+"ALL.options.LEAVE.title"]==(zh?"离开":"Leave")&&loc[GameDecompiler.Slug(id+"_LowTide")+".pages.INITIAL.options.OPT0_LOCKED.description"].Contains(zh?"持有遗物":"relic:"),
                 id+" 双语锁定原因与出口 "+lang);
        }
        if(!http)
        {
            changed.Id="EventRoutes";changed.Name="雾海航标";
            changed.Items.Single(i=>i.Id=="TideSeal").Zh="潮汐印章";
            changed.Items.Single(i=>i.Id=="TideToken").Zh="潮汐信笺";
            var card=changed.Items.Single(x=>x.Id=="Beacon");
            card.Pool="@Keeper";
            card.PreConditionSummary="有敌人陷入易伤时，卡牌发出金光。";
            card.PreConditionMode="glow";card.PreConditionExpr="CombatState?.HittableEnemies.Any(e => e.HasPower<VulnerablePower>()) == true";
            card.PostConditionSummary="击败目标后，抽一张牌。";
            card.PostCode="if(lastDamage?.WasTargetKilled==true) await CardPileCmd.Draw(choiceContext, 1m, Owner);";
            changed.Items.Single(i=>i.Kind=="potion").Pool="@Keeper";
            changed.Items.Single(i=>i.Kind=="potion").Effects.Add(new(){Op="power",Ref="@Starlight",Amount=1});
            changed.Powers.Add(new(){Id="Starlight",Zh="星辉",En="Starlight",Desc="记录获得的星辉层数。",DescEn="Tracks stacks of Starlight."});
            changed.Items.Single(i=>i.Kind=="monster").Moves[0].Buff="@Starlight";
            changed.Items.Single(i=>i.Id=="TideToken").Effects.Add(new(){Op="spawn",Ref="@Beacon",Amount=1});
            await api("save",new{project=changed});
        }
        await api("codex/undo",new{id,snapshot=msg.Snapshot,onlyUnchanged=true});
        Test(Hash()==before,id+" 事件整批撤销 SHA256 一致："+before);
    }
}
