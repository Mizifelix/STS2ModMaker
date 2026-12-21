using System.Diagnostics;
using System.Text;
using System.Text.Json;
using static Maker.Core.Workspace;
namespace Maker.Core;

// Injected ONLY into the smoke-test host, with isolated projects/settings. No provider requests.
sealed class OfflineCodex : ICodexClient
{
    public const string First="做一张潮声牌并把当前牌改成 2 费";
    public const string Follow="刚才的牌叫什么？";
    public const string Hold="停止测试";
    public static string Folder=>Cache("checks","assistant");
    public Task<CliStatus> Status(CodexSettings settings,CancellationToken token)=>Task.FromResult(new CliStatus(true,"离线模拟"));
    public Task<CodexReply> Ask(CodexSettings settings,string prompt,Action<string> activity,CancellationToken token)
    {
        if(settings.OutputSchema==StudioPrompt.Schema)return Smoke.TaskAnswer(prompt,activity,token);
        string path=Path.Combine(Folder,Guid.NewGuid().ToString("N")+".json");
        string[] args=["--codex-offline-probe",..CodexCli.Arguments(settings,Path.Combine(Folder,"codex_schema.json"),path)];
        if(prompt.Length<900 || args.Any(x=>x.Length>1024))throw new Exception("提示管道检查失败");
        return CodexCli.Exchange(CodexCli.Command(Environment.ProcessPath!,args),prompt,path,activity,settings.TimeoutSeconds,token);
    }
    public static int Probe(string[] args)
    {
        if(args is [_,var scenario,var key] && Guid.TryParseExact(key,"N",out var run))return CliProcessTests.Probe(scenario,run);
        // Exercise the real child-process UTF-8, JSONL, -o and cancellation paths without a login.
        if(args.Length<9 || args[^1]!="-"||args[^3]!="-o"||!args.Contains("read-only")||!args.Contains("--skip-git-repo-check")||
            !args.Contains("--output-schema")||!args.Contains("--json")||!args.Contains("--ephemeral"))return 20;
        string file=args[^2];
        if(Path.GetDirectoryName(file)!=Folder || !Guid.TryParseExact(Path.GetFileNameWithoutExtension(file),"N",out _)||Path.GetExtension(file)!=".json")return 21;
        using var buffer=new MemoryStream();
        Console.OpenStandardInput().CopyTo(buffer);
        var prompt=new UTF8Encoding(false,true).GetString(buffer.ToArray());
        if(prompt.StartsWith('\uFEFF')||prompt.Contains("iVBORw0KGgo")||prompt.Contains("customArtBase64")||
            !prompt.Contains("\"catalog\":")||!prompt.Contains("StrengthPower")||prompt.Contains("ilspycmd.cmd")||
            !args.Contains("shell_tool")||!args.Contains("unified_exec"))return 22;
        using var output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true};
        output.WriteLine(JsonSerializer.Serialize(new{type="thread.started",thread_id=Guid.NewGuid()}));
        output.WriteLine("{\"type\":\"item.started\",\"item\":{\"type\":\"command_execution\"}}");
        if(prompt.Contains(Hold)){Thread.Sleep(40000);return 23;}
        const string code="if (cardPlay.Target?.HasPower<VulnerablePower>() == true) { await PlayerCmd.GainEnergy(Refund, Owner); await CardPileCmd.Draw(choiceContext, 2m, Owner); }";
        string result;
        if(prompt.Contains("海雾双事件体检"))result=Smoke.EventReply(prompt);
        else if(prompt.Contains("范围=已勾选") || prompt.Contains("BatchCheck_Beacon.cs("))
        {
            bool repairing=prompt.Contains("本次为编译修复");
            if(repairing)
            {
                if(!prompt.Contains("GainEnergyWrong") || !prompt.Contains("PlayerCmd: public static Task GainEnergy(") ||
                    !prompt.Contains("Chime") || !prompt.Contains("Lantern") || !args.Contains("model_reasoning_effort=\"medium\""))return 32;
            }
            else if(!prompt.Contains("自由判断")||!prompt.Contains("ShouldGlowGoldInternal")||!prompt.Contains("WasTargetKilled")||
                    !prompt.Contains("\"id\":\"Chime\"")||!prompt.Contains("\"id\":\"Beacon\"")||!prompt.Contains("\"effects\":[")||
                    !prompt.Contains("\"preCode\":")||!prompt.Contains("\"customOnPlayCode\":")||!prompt.Contains("\"vars\":"))return 31;
            result=Smoke.BatchReply(prompt.Contains("\"id\":\"BatchCheck\""),repairing);
        }
        else if(prompt.Contains("范围=全工程自由判断"))
        {
            if(!prompt.Contains("\"startingDeck\":") || !prompt.Contains("\"moves\":") || !prompt.Contains("\"pages\":"))return 33;
            result=Encode(new{reply="全工程检查完成"});
        }
        else if(prompt.Contains("新增卡牌 逐光 1费 造成6点伤害")||prompt.Contains("新增卡牌 你来决定 1费 造成6点伤害"))
            result=Encode(new{reply="经 ICodexClient 判断"});
        else if(prompt.Contains("雪殿之怒"))
        {
            const string zh="回合开始时，对随机一个敌人造成 4×2 点伤害。回合结束时，每次造成伤害获得 1 点格挡。升级：3×2，格挡翻倍。";
            const string en="Deal 4x2 damage to one random enemy at turn start. Gain 1 Block per hit at turn end.";
            result=Encode(new{reply="已创建「雪殿之怒」。3 费，升级 2 费。",upsertCards=new[]{new{id="SnowWrath",zh="雪殿之怒",en="Wrath of the Snow Palace",cost=3,costUp=-1,type="Power",target="Self",rarity="Rare",desc=zh,descEn=en,
                customPower=new{zh="雪殿之怒",en="Snow Wrath",desc=zh,descEn=en,amount=1,amountUp=1,instanced=true,members=QuickCreation.SalvoMembers(4,2,1,3,2,2)}}},focusTarget=new ItemRef("card","SnowWrath")});
        }
        else if(prompt.Contains("新增变量卡 晶锋"))
            result=Encode(new{reply="已生成晶锋",upsertCards=new[]{new{id="Glint",zh="晶锋",en="Glint",vars=new[]{new{name="Bonus",amount=3,up=2}},effects=new[]{new{op="damage",var="Bonus"}},customOnPlayCode="DynamicVars[\"Bonus\"].BaseValue += 1m;"}}});
        else if(prompt.Contains("钩子签名专项"))
        {
            const string valid="public override Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants) => Task.CompletedTask;";
            const string wrong="public override Task BeforeTurnEnd(PlayerChoiceContext choiceContext, CombatSide side) => Task.CompletedTask;";
            if(prompt.Contains("本次为编译修复"))
            {
                string evidence=prompt[prompt.IndexOf("本次为编译修复",StringComparison.Ordinal)..];
                if(!evidence.Contains("error CS0115:")||!evidence.Contains("AbstractModel: public virtual Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)")||
                    !args.Contains("model_reasoning_effort=\"medium\""))return 27;
                result=Encode(new{reply="修正回合结束钩子",upsertCards=new[]{new{id="TurnGuard",customPower=new{members=valid}}}});
            }
            else
            {
                if(!args.Contains("model_reasoning_effort=\"low\""))return 28;
                result=Encode(new{reply="钩子测试",upsertCards=new[]{new{id="TurnGuard",type="Power",target="Self",zh="轮转",en="Turn Guard",desc="测试能力。",descEn="Test Power.",
                    customPower=new{zh="轮转",en="Turn Guard",desc="回合结束。",descEn="At end of turn.",members=wrong}}}});
            }
        }
        else if(prompt.Contains("诊断展示测试") && args.Contains("model_reasoning_effort=\"low\""))
            result=Encode(new{reply="无效内容",upsertCards=new[]{new{id="Beacon",cost=1.25}}});
        else if(prompt.Contains("诊断展示测试") && args.Contains("model_reasoning_effort=\"medium\""))
            result=Encode(new{reply="已按均衡档重试。"});
        else if(prompt.Contains("助手徽章测试"))
            result=Encode(new{reply="完成徽章测试。",upsertCards=new[]{new{id="Beacon",cost=2}},focusTarget=new ItemRef("card","Beacon")});
        else if(prompt.Contains(Follow))
        {
            if(!prompt.Contains(First)||!prompt.Contains("EchoCurrent")||!prompt.Contains("已创建潮声"))return 24;
            result=Encode(new{reply="刚才创建的是潮声。"});
        }
        else if(prompt.Contains("本次为编译修复"))
        {
            if(!prompt.Contains("error CS0117:")||!prompt.Contains("EchoCurrent.cs(")||
                !prompt.Contains("await PlayerCmd.GainEnergyWrong(Refund, Owner)"))return 25;
            result=Encode(new{reply="修正指令签名。",upsertCards=new[]{new{id="EchoCurrent",customOnPlayCode=code}}});
        }
        else
        {
            if(!prompt.Contains(First)||!prompt.Contains("当前关联: {\"kind\":\"card\",\"id\":\"Beacon\"}"))return 26;
            result=Encode(new{
                reply="已创建潮声，命中易伤目标时返还能量并抽牌。建议搭配海浪插画。",
                modMetaPatch=new{name="潮声试验"},
                upsertCards=new object[]{
                    new{id="Beacon",cost=2,art="images/atlases/card_atlas.sprites/beta.tres"},
                    new{id="EchoCurrent",zh="潮声",en="Echo Current",cost=1,rarity="Rare",
                        desc="造成 {Damage:diff()} 点伤害。目标有易伤时返还 1 点能量，抽 2 张牌。",
                        descEn="Deal {Damage:diff()} damage. If Vulnerable, regain 1 Energy and draw 2.",
                        effects=new[]{new{op="damage",amount=11,up=3}},
                        customUsings="using MegaCrit.Sts2.Core.Models.Powers;",
                        customExtraMembers="private const int Refund = 1;",
                        customOnPlayCode=code.Replace("GainEnergy","GainEnergyWrong"),
                        customOnUpgradeCode="EnergyCost.UpgradeBy(-1);"}
                },
                upsertRelics=new[]{new{id="Chime",customHookCode="await CreatureCmd.Heal(Owner.Creature, 1m);",
                    customExtraMembers="public override Task AfterObtained() => Task.CompletedTask;"}},
                upsertEvents=new[]{new{id="OldPier",pages=new object[]{
                    new{choices=new object[]{new{customCode="await PlayerCmd.GainGold(1m, Owner!);"},new{}}},new{},new{}}}},
                upsertMonsters=new[]{new{id="Mistling",art="scenes/creature_visuals/fallback.tscn",moves=new object[]{
                    new{customCode="await CreatureCmd.Heal(Creature, 1m);"},new{}}}},
                upsertEncounters=new[]{new{id="NightWatch",customGenerateMonstersCode="return [(ModelDb.Monster<CodexWorkshopCheck_Mistling>().ToMutable(), null)];"}},
                focusTarget=new{kind="card",id="EchoCurrent"}
            });
        }
        File.WriteAllText(file,"```json\n"+result+"\n```");
        output.WriteLine("{\"type\":\"turn.completed\"}");
        return 0;
    }
}

static class CodexSmoke
{
    static void Assert(bool ok,string detail)
    {
        if(!ok)throw new InvalidDataException(detail);
        Smoke.Note("PASS Codex "+detail);
    }
    public static async Task Run(GameDecompiler game,Func<string,object,Task<string>> api)
    {
        var dir=OfflineCodex.Folder;
        var settings=CodexSettings.Load(Path.Combine(dir,"probe-home"));
        settings.Check();
        Assert(File.Exists(settings.CodexPath),"自动发现 "+Path.GetFileName(settings.CodexPath));
        var probeHome=Directory.CreateDirectory(Path.Combine(dir,"probe-home")).FullName;
        var start=CodexCli.Command(settings.CodexPath,["--version"]);
        start.Environment["CODEX_HOME"]=probeHome;
        start.Environment["CODEX_SQLITE_HOME"]=probeHome;
        string version="";
        var versionResult=await CodexCli.Pipe(start,"",s=>version=s,CancellationToken.None);
        Assert(versionResult.Code==0&&version.Contains("codex"),"本机 CLI "+version);
        var isolated=CodexCli.Command(settings.CodexPath,["login","status"]);
        isolated.Environment["CODEX_HOME"]=probeHome;
        isolated.Environment["CODEX_SQLITE_HOME"]=probeHome;
        var auth=await CodexCli.LoginStatus(isolated,CancellationToken.None);
        Assert(!auth.Ready && auth.Label==CodexCli.LoginHint,"隔离目录 login status 与未登录提示（不探测个人凭据）");
        AiProfile.Default(settings).Check();
        var defaults=CodexCli.Arguments(settings,"contract.json","response.json");
        Assert(settings.ReasoningEffort=="low" && !settings.FastMode && settings.Model=="" &&
            !defaults.Contains("-m") && !defaults.Contains("") && !defaults.Contains("fast_mode") &&
            !defaults.Any(arg=>arg.StartsWith("service_tier=")),"默认使用 CLI 内置模型，不请求加速服务");
        var chosen=settings with {Model="workshop-test-model",AutoDeploy=false,AutoBuild=true,AutoFixRounds=2,ReasoningEffort="high",FastMode=true,TimeoutSeconds=180};
        await api("codex/settings",new{settings=chosen});
        Assert(CodexSettings.Load(dir)==chosen,"设置持久化 / 禁止部署");
        var cli=CodexCli.Arguments(chosen,"contract.json","response.json");
        Assert(cli.Contains("model_reasoning_effort=\"high\"") && cli.Contains("service_tier=\"fast\"") && cli.Contains("fast_mode") &&
            cli.Contains("read-only") && cli.Contains("-m") && cli[Array.IndexOf(cli,"-m")+1]==chosen.Model && cli.Last()=="-","只读参数、快速模式、模型与推理档位");
        using var schema=JsonDocument.Parse(File.ReadAllText(Path.Combine(dir,"codex_schema.json")));
        Assert(!schema.RootElement.GetProperty("additionalProperties").GetBoolean()&&
            schema.RootElement.GetProperty("$defs").GetProperty("card").GetProperty("properties").TryGetProperty("customOnPlayCode",out _) &&
            CodexContract.Parse("说明\n```json\n{\"reply\":\"通过\"}\n```")["reply"]!.GetValue<string>()=="通过","Schema 与围栏提取");
        int rejected=0;
        foreach(string bad in new[]{
            """{"reply":"x","unknown":1}""","""{"reply":"x","reply":"y"}""","""{"reply":"x","upsertCards":[{"id":"Beacon","cost":"1"}]}""",
            """{"reply":"x","upsertCards":[{"id":"Beacon","png":"x"}]}""","""{"reply":"x","deleteItems":[{"kind":"card","id":"Beacon"}]}""",
            """{"reply":"x","upsertCards":[{"id":"../bad"}]}""","""{"reply":"1"}{"reply":"2"}"""})
        {
            try {CodexContract.Apply(Defaults.Sample(),bad,game,false);}
            catch(Exception ex) when(ex is InvalidDataException or JsonException or ArgumentException){rejected++;}
        }
        Assert(rejected==7,"拒绝未知字段、重复键、类型错误、换图数据、未授权删除、越界 ID 与多对象");
        var aliases=new[]{"customArtBase64","customIconBase64","customImageBase64"};
        Assert(aliases.All(key=>Decode<Item>("{\""+key+"\":\"YWJj\"}").Png=="YWJj"),"旧工程三种 PNG 字段兼容");
        var legacy=Defaults.Sample();
        var guarded=CodexContract.Apply(legacy,"""
            {"reply":"只改数值","modMetaPatch":null,"upsertCards":[{"id":"Beacon","cost":2,"zh":null,"effects":null}],
             "upsertRelics":null,"upsertEvents":null,"upsertMonsters":null,"upsertEncounters":null,"deleteItems":null,"focusTarget":null}
            """,game,false).Project;
        Assert(guarded.Items[0].Effects.Count==2 && guarded.Items[0].Zh=="星芒斩" && legacy.Items[0].Cost==1,"null 字段保留与原对象隔离");
        var art=game.Cards.First();
        var changedArt=CodexContract.Apply(guarded,Encode(new {reply="按要求更换原版引用",upsertCards=new[]{new{id="Beacon",art,replaceArt=true}}}),game,false).Project;
        Assert(changedArt.Items[0].Art==art && changedArt.Items[0].Png==legacy.Items[0].Png,"显式替换原版引用仍保留自定义 PNG");
        var limited=CodexContract.Apply(legacy,"""{"reply":"删除","deleteItems":[{"kind":"card","id":"Beacon"}]}""",game,true);
        Assert(limited.Project.Items.Count==4 && limited.Project.Items.All(i=>i.Id!="Beacon"),"授权后只删除指定 ID");
        var p=Defaults.Sample();
        p.Id="CodexWorkshopCheck";
        p.Items[0].Art="images/atlases/card_atlas.sprites/ironclad/strike_ironclad.tres";
        p.Items[0].Keywords=["Retain"];
        var id=p.Id;
        var path=Cache("checks","projects",id+".json");
        await api("save",new{project=p});
        await api("codex/clear",new{id});
        string pristine=Hash(path);
        async Task<AssistantProgress> Start(string text)=>Decode<AssistantProgress>(await api("codex/start",new{id,text,active=new ItemRef("card","Beacon")}));
        async Task<AssistantProgress> Wait(AssistantProgress job)
        {
            using var time=new CancellationTokenSource(TimeSpan.FromSeconds(90));
            while(job.Running)
            {
                await Task.Delay(120,time.Token);
                job=Decode<AssistantProgress>(await api("codex/poll",new{job.TaskId}));
            }
            return job;
        }
        await api("codex/settings",new{settings=chosen with{AutoFixRounds=0}});
        var unhealed=await Wait(await Start(OfflineCodex.First));
        var failure=Decode<Chat>(File.ReadAllText(Path.Combine(dir,"codex_chats",id+".json"))).Messages.Last();
        Assert(failure.Details?.Contains("error CS0117:")==true && failure.CanRetry && unhealed.Error?.Contains("不存在的成员")==true &&
            !unhealed.Applied && Hash(path)==pristine,"修复上限为零时编译失败不提交，中文摘要与技术诊断分离");
        await api("codex/settings",new{settings=chosen});
        await api("codex/clear",new{id});
        var done=await Wait(await Start(OfflineCodex.First));
        if(done.Error!=null)throw new Exception(done.Error);
        var updated=Decode<Project>(await api("load",new{id}));
        var chat=Decode<Chat>(File.ReadAllText(Path.Combine(dir,"codex_chats",id+".json")));
        var message=chat.Messages.Last();
        var build=done.Build??throw new InvalidDataException("缺少助手构建结果");
        Assert(build.Log.Contains("error CS0117:") && build.Log.Contains("await PlayerCmd.GainEnergyWrong(Refund, Owner)") && build.Log.Contains("PlayerCmd: public static") && build.Log.Contains(" GainEnergy("),"真实错误行与失败片段回传");
        Assert(done.Applied && message.Repairs==1 && message.Built && build.Files.Count==3 && build.Log.Contains("0 Warning(s)") &&
            build.Log.Contains("0 Error(s)") && done.Deployment==null,"UTF-8 stdin → CS0117 + 源码片段 → 第 1 轮自动修复 → 真实三件套 0 Warning / 0 Error");
        int offset=build.Log.IndexOf("> dotnet build",StringComparison.Ordinal);
        Write(Path.Combine(dir,"repair-diagnostics.txt"),build.Log[..offset]);
        Smoke.Note(build.Log[offset..]);
        var added=updated.Items.Single(i=>i.Id=="EchoCurrent");
        Assert(added.Art!="" && added.CustomOnPlayCode.Contains("GainEnergy(Refund") && updated.Items.Count==6 && message.FocusTarget?.Id==added.Id &&
            message.Changes?.Count==7 && updated.Items[0].Cost==2 && updated.Items[0].Keywords.SequenceEqual(p.Items[0].Keywords),"五类更新、复杂新卡、焦点与用户微调");
        Assert(p.Items.All(i=>updated.Items.Single(x=>x.Id==i.Id) is var a && a.Png==i.Png && a.Art==i.Art),"PNG 字节、已有贴图与场景完整保留");
        Assert(chat.SessionId!=null && !chat.Messages.Any(m=>m.Text.Contains("iVBORw0K")),"会话 ID 与无图历史");
        var follow=await Wait(await Start(OfflineCodex.Follow));
        Assert(follow.Error==null&&!follow.Applied && (await api("codex/chat",new{id})).Contains("刚才创建的是潮声"),"按工程多轮追问");
        await api("codex/undo",new{id,snapshot=message.Snapshot});
        Assert(Hash(path)==pristine,"撤销原始文件 SHA256 一致："+pristine);
        await api("codex/clear",new{id});
        var waiting=await Start(OfflineCodex.Hold);
        for(int n=0;n<50 && waiting.Activity=="";n++)
        {
            await Task.Delay(100);
            waiting=Decode<AssistantProgress>(await api("codex/poll",new{waiting.TaskId}));
        }
        Assert(waiting.Running&&waiting.Activity!="","子进程 JSONL 活动与轮询");
        await api("codex/stop",new{waiting.TaskId});
        var stopped=await Wait(waiting);
        Assert(stopped.Error?.Contains("停止")==true&&Hash(path)==pristine,"取消子进程且不落盘");
        await api("codex/clear",new{id});
        await api("delete",new{id});
    }
}
