using System.Diagnostics;
using System.Text.Json;
using static Maker.Core.Workspace;
namespace Maker.Core;

static partial class Smoke
{
    const string SnowRequest="新增卡牌 雪殿之怒 费用3 升级之后是2 效果是每次回合开始时对随机一个敌人造成4x2点伤害 回合结束时为自己增加自己当回合造成伤害次数x1的护甲 升级之后变成开局堆随机一个敌人造成3x2伤害，回合结束获得造成伤害次数x2的护甲";
    static async Task AbilityChecks(GameDecompiler game,ModBuilder builder,Func<string,object,Task<string>> api)
    {
        var dir=OfflineCodex.Folder;
        var settings=CodexSettings.Load(dir) with {ReasoningEffort="low",AutoFixRounds=2,AutoBuild=true,AutoDeploy=false};
        await api("codex/settings",new{settings});
        var p=Defaults.Sample();
        string Prompt(string text,ItemRef? focus=null)=>CodexPrompt.Compose(game,p,focus,new Chat(),text,false);
        string compact=Prompt("新增一张攻击牌"),match=Prompt("附加倒数计时"),scene=Prompt("编辑怪物场景");
        Test(p.Items.All(i=>compact.Contains("\"id\":\""+i.Id+"\"")) && !compact.Contains("Scenes:") && !compact.Contains("CountdownPower") &&
            compact.Contains("StrengthPower") && match.Contains("CountdownPower") && scene.Contains(game.Scenes[0]) &&
            Prompt("加强它",new("monster","Mistling")).Contains("Scenes:") &&
            Prompt(SnowRequest).Contains("BeforeSideTurnEnd") && !compact.Contains("iVBOR"),"全工程上下文、动态 Power、场景按需注入；常规请求 "+compact.Length+" 字符");
        Test(CodexContract.Apply(p,"""{"reply":"ok","upsertCards":[{"id":"Beacon","cost":4.0}]}""",game,false).Project.Items[0].Cost==4,
            "整数型 4.0 无损接受");
        try{CodexContract.Parse("""{"reply":"x","upsertCards":[{"id":"Beacon","cost":4.5}]}""");throw new Exception("分数被错误截断");}
        catch(InvalidDataException){Note("PASS 非整数 4.5 仍拒绝");}
        var templates=new Project{Id="LocalTemplateCheck"};
        foreach(string input in new[]{"新增卡牌 碎冰 1费 造成8点伤害","做一个遗物 残灯 每回合开始获得3点护甲","新增敌人 冰灵 生命值25 每回合造成5点伤害","新增事件 遗金 获得12金币或离开"})
            templates=CodexContract.Apply(templates,QuickCreation.TryCreate(templates,input)??throw new Exception(input),game,false).Project;
        Test(templates.Items.Count==4 && QuickCreation.TryCreate(p,"做一张卡牌 寒焰 2费 造成8点伤害并抽2张")==null &&
            QuickCreation.TryCreate(p,SnowRequest.Replace("雪殿之怒","冰霜风暴").Replace("4x2","8×3"))!.Contains("8×3"),
            "本地模板四类口语与可变数值，未覆盖复合条件交给模型");
        foreach(string id in templates.Items.Take(2).Select(i=>i.Id))
        {
            var owner=templates.Items.Single(i=>i.Id==id);
            owner.CustomPower=new(){Zh="余晖",En="Afterglow",Desc="战斗中生效。",DescEn="Active in combat.",
                Members="public override Task AfterCombatEnd(CombatRoom room) => Task.CompletedTask;"};
        }
        var templateBuild=await builder.Build(templates,true);
        Test(templateBuild.Types.Length==7 && templateBuild.Log.Contains("0 Warning(s)") && templateBuild.Log.Contains("0 Error(s)"),
            "本地卡牌、遗物、事件、敌人及两个附属 PowerModel 真实编译通过");
        foreach(var (error,src,expected) in new[]{
            ("CS1061: 'Creature' does not contain a definition for 'IsAliv'","if (target.IsAliv)","IsAlive"),
            ("CS1501: No overload for method 'GainBlock' takes 1 arguments","CreatureCmd.GainBlock(Owner);","ValueProp props"),
            ("CS7036: no argument for 'player' of 'PlayerCmd.GainEnergy(decimal, Player)'","PlayerCmd.GainEnergy(1m);","GainEnergy(")})
            Test(game.SignatureHints(error,src,"").Any(s=>s.Contains(expected)),"真实签名 "+error[..6]+" "+expected);
        async Task<(BuildResult Build, Project Project, ChatMessage Message)> Create(string id,string text)
        {
            var project=new Project{Id=id,Name=id,Author="工坊离线测试"};
            await api("save",new{project});
            await api("codex/clear",new{id});
            var clock=Stopwatch.StartNew();
            var job=Decode<AssistantProgress>(await api("codex/start",new{id,text}));
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(90));
            while(job.Running)
            {
                await Task.Delay(100,timeout.Token);
                job=Decode<AssistantProgress>(await api("codex/poll",new{job.TaskId}));
            }
            var message=Decode<Chat>(File.ReadAllText(Path.Combine(dir,"codex_chats",id+".json"))).Messages.Last();
            if(job.Error!=null)throw new InvalidDataException(job.Error+" "+message.Details);
            var build=job.Build??throw new InvalidDataException("缺少构建 "+id);
            Test(job.Applied && job.Deployment==null && build.Files.Count==3 && build.Log.Contains("0 Warning(s)") && build.Log.Contains("0 Error(s)") &&
                 message.ElapsedMs>0 && message.Built,id+" 真构建 0 Warning / 0 Error；从请求到回填 "+clock.ElapsedMilliseconds+" ms，构建 "+build.Milliseconds+" ms");
            return(build,Decode<Project>(await api("load",new{id})),message);
        }
        var snow=await Create("SnowPowerCheck",SnowRequest);
        var card=snow.Project.Items.Single();
        var power=card.CustomPower!;
        string cls=snow.Project.Id+"_"+card.Id;
        var source=File.ReadAllText(Path.Combine(snow.Build.Source,cls+".cs"));
        Test(!snow.Message.Local && snow.Message.Effort=="low" && snow.Message.Repairs==0 && card.Zh=="雪殿之怒" &&
            card.Cost==3 && card.CostUp==-1 && card.Type=="Power" && card.Target=="Self" && power.Instanced &&
            source.Contains("IsUpgraded ? 2m : 1m") && source.Contains("Amount >= 2 ? 3m : 4m") && source.Contains("Amount >= 2 ? 2 : 2") &&
            source.Contains("Amount >= 2 ? 2m : 1m") && source.Contains("NextItem(enemies)") &&
            source.Contains("e.HappenedThisTurn(CombatState)") && source.Contains("e.Dealer == Owner") &&
            source.Contains("e.Result.UnblockedDamage > 0") && source.Contains("BeforeSideTurnEnd("),
            "雪殿之怒原话，离线 ICodexClient，3→2费、单一随机目标4×2→3×2、按本回合伤害次数×1→×2");
        var models=GameDecompiler.DiscoverModels(Path.Combine(snow.Build.Folder,"SnowPowerCheck.dll"));
        Test(models.Contains(cls+":CardModel")&&models.Contains(cls+"Power:PowerModel")&&snow.Build.Types.Contains(cls+"Power"),
            "ModelDb 发现条件与元数据："+string.Join(", ",models));
        string key=GameDecompiler.Slug(cls+"Power");
        var pack=new PckArchive(Path.Combine(snow.Build.Folder,"SnowPowerCheck.pck"));
        foreach(string lang in new[]{"zhs","eng"})
        {
            var table=Decode<Dictionary<string,string>>(pack.Text($"SnowPowerCheck/localization/{lang}/powers.json"));
            Test(table[key+".title"]==(lang=="zhs"?power.Zh:power.En)&&table[key+".description"]==(lang=="zhs"?power.Desc:power.DescEn),
                lang+" powers.json 标题与描述");
        }
        Test(game.Archive.Entries.ContainsKey("images/atlases/power_atlas.sprites/strength_power.tres") &&
            File.ReadAllText(Path.Combine(snow.Build.Source,"ModEntry.cs")).Contains("StrengthPower>().PackedIconPath"),
            "能力图标真实原版路径与专属回退");
        Note(snow.Build.Log);
        await api("codex/settings",new{settings=settings with {AutoDeploy=true}});
        var growth=await Create("GrowthCheck","新增变量卡 晶锋 1费 自定义变量 Bonus 基础3 升级+2，造成Bonus点伤害，每次打出伤害+1");
        var growing=growth.Project.Items.Single();
        Test(!growth.Message.Local&&growing.Vars.Single() is {Name:"Bonus",Amount:3,Up:2}&&growing.Effects.Single().Var=="Bonus"&&
            growing.CustomOnPlayCode.Contains("BaseValue += 1m")&&growth.Build.Deployment==null,"成长卡复杂请求经 ICodexClient、持久化与自动部署隔离");
        Note(growth.Build.Log);
        await api("codex/settings",new{settings});
        var heal=await Create("HookRecovery","钩子签名专项：新建回合结束能力牌");
        Test(heal.Message.Repairs==1 && heal.Message.Effort=="medium" && heal.Build.Log.Contains("error CS0115:") &&
            heal.Build.Log.Contains("AbstractModel: public virtual Task BeforeSideTurnEnd(") &&
            heal.Project.Items[0].CustomPower!.Members.Contains("BeforeSideTurnEnd(") && heal.Project.Items[0].CustomPower!.Zh=="轮转",
            "真实 CS0115 → 本机 BeforeSideTurnEnd → low 升 medium → 首轮自愈通过");
        Write(Path.Combine(dir,"hook-diagnostics.txt"),heal.Build.Log);
        Note(heal.Build.Log[heal.Build.Log.IndexOf("> dotnet build",StringComparison.Ordinal)..]);
    }
}
