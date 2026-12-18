using System.Security.Cryptography;
using static Maker.Core.Workspace;
namespace Maker.Core;

static partial class Smoke
{
    internal static string BatchReply(bool testRepair,bool repair)
    {
        const string post="if (lastDamage?.WasTargetKilled == true) {\n    await PlayerCmd.GainEnergy(1m, Owner);\n    await CardPileCmd.Draw(choiceContext, 1m, Owner);\n}";
        if(repair)return Encode(new{reply="修复命令名",upsertCards=new[]{new{id="Beacon",postCode="if (exposed) DynamicVars[\"Damage\"].BaseValue -= 2m;\n"+post}}});
        var cards=new List<object>{
            new{id="Beacon",preConditionMode="glow",preConditionSummary="场上有易伤敌人时发出金光",
                preConditionExpr="CombatState?.HittableEnemies.Any(e => e.HasPower<VulnerablePower>()) == true",
                preCode="bool exposed = cardPlay.Target?.HasPower<VulnerablePower>() == true;\nif (exposed) DynamicVars[\"Damage\"].BaseValue += 2m;",
                postConditionSummary="斩杀后回复 1 点能量并抽 1 张牌",
                postCode="if (exposed) DynamicVars[\"Damage\"].BaseValue -= 2m;\n"+(testRepair?post.Replace("GainEnergy","GainEnergyWrong"):post),
                desc="造成 {Damage:diff()} 点伤害，易伤目标额外受到 2 点。获得 {Block:diff()} 点格挡。斩杀时回 1 费抽 1 张。",
                descEn="Deal {Damage} damage (+2 vs Vulnerable). Gain {Block} Block. Gain 1 Energy and draw 1 on kill."}
        };
        if(testRepair)cards.Add(new{id="Lantern",preConditionMode="require",preConditionSummary="仅手牌不超过 3 张时可打出",
            preConditionExpr="PileType.Hand.GetPile(Owner).Cards.Count <= 3",
            preCode="int prior = DynamicVars[\"Bonus\"].IntValue;",
            postCode="if (lastAttack?.Results.SelectMany(h => h).Any(d => d.WasBlockBroken) == true) DynamicVars[\"Bonus\"].BaseValue = prior + 1;",
            postConditionSummary="破甲时累计次数",effects=new object[]{new{op="damage",amount=8},new{op="power",aim="self",amount=1,@ref="@DawnMark"}}});
        return Encode(new{reply="星芒斩对易伤目标增伤，斩杀回能并抽牌。风铃在缺少格挡时守护你。",upsertCards=cards,
            upsertRelics=new[]{new{id="Chime",preConditionMode="branch",preConditionExpr="Owner.Creature.Block == 0",
                preConditionSummary="没有格挡时触发",preCode="int hp = Owner.Creature.CurrentHp;",postConditionSummary="半血以下再回复 1 点生命",
                postCode="if (hp * 2 < Owner.Creature.MaxHp) await CreatureCmd.Heal(Owner.Creature, 1m);",
                desc="战斗开始没有格挡时获得 {Block:diff()} 点格挡，低于半血再回复 1 点生命。",descEn="If unblocked at combat start, gain {Block} Block and heal 1 below half HP."}},
            focusTarget=new ItemRef("card","Beacon")});
    }

    static async Task BatchChecks(GameDecompiler game,Func<string,object,Task<string>> api)
    {
        var p=Defaults.Showcase();
        p.Id="BatchCheck";
        var id=p.Id;
        p.Items.Add(new(){Kind="card",Id="Lantern",Zh="引路灯",En="Lantern",Pool="IroncladCardPool",Png=Artwork.Card,Effects=[new(){Amount=6}]});
        var potion=p.Items.Single(i=>i.Kind=="potion");
        potion.Usage="AnyTime";potion.Target="AnyEnemy";potion.Effects=[new(){Op="damage",Amount=4}];
        potion.PreConditionMode="require";potion.PreConditionExpr="Owner.Creature.CurrentHp > 0";
        potion.PreCode="int hp = target!.CurrentHp;";potion.PostCode="if (lastDamage?.WasTargetKilled == true && hp > 0) await PlayerCmd.GainEnergy(1m, Owner);";
        var opt=p.Items[2].Pages[0].Choices[0];
        opt.PreConditionMode="require";opt.PreConditionExpr="Owner!.Gold < 500";
        opt.PreCode="var start = Owner!.Gold;";opt.PostCode="if (Owner.Gold > start) await CreatureCmd.Heal(Owner.Creature, 1m);";
        var monster=p.Items[3];
        monster.PreCode="int blockBefore = Creature.Block;";
        monster.Moves[0].PostCode="if (lastAttack != null && blockBefore == 0) await CreatureCmd.GainBlock(Creature, 1m, ValueProp.Move, null);";
        await api("save",new{project=p});
        await api("codex/clear",new{id});
        string file=Cache("checks","projects",id+".json");
        string Hash()=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
        string old=Hash();
        ItemRef[] selected=[new("card","Beacon"),new("card","Lantern"),new("relic","Chime")];
        try
        {
            _=CodexContract.Apply(p,"""{"reply":"x","upsertPotions":[{"id":"Stardew","target":"Self"}]}""",game,false,selected:selected.ToHashSet());
            throw new Exception("越界写入未拦截");
        }
        catch(InvalidDataException ex) when(ex.Message.Contains("未勾选")){Note("PASS 批量范围外修改被拒绝");}
        Test(new CodexSettings().GptAutonomy && new[]{"批量","全部","所有","统一","分别","给这些","每张","如果","当受伤时","前置","后置","禁止打出","斩杀","自由判断"}.All(CodexPrompt.RequiresJudgment),
            "批量与条件语义强制 GPT，默认自主判断");
        async Task<(AssistantProgress Job,ChatMessage Message)> Run(object request)
        {
            var job=Decode<AssistantProgress>(await api("codex/start",request));
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(90));
            while(job.Running)
            {
                await Task.Delay(100,timeout.Token);
                job=Decode<AssistantProgress>(await api("codex/poll",new{job.TaskId}));
            }
            var messages=Decode<Chat>(File.ReadAllText(Path.Combine(OfflineCodex.Folder,"codex_chats",id+".json"))).Messages;
            if(job.Error!=null)throw new InvalidDataException(job.Error+" "+messages.Last().Details);
            return(job,messages.Last());
        }
        const string simple="新增卡牌 逐光 1费 造成6点伤害";
        var basic=await Run(new{id,text=simple});
        var all=await Run(new{id,text=simple,scopeMode="all",gptAutonomy=false});
        Test(QuickCreation.TryCreate(p,simple)!=null && !basic.Message.Local && basic.Message.Text.Contains("ICodexClient") &&
            all.Message.Text=="全工程检查完成" && !all.Message.Local && Hash()==old,"全工程与默认模式绕过可命中的本地快模");
        var complex=await Run(new{id,text="新增卡牌 你来决定 1费 造成6点伤害",gptAutonomy=false});
        Test(!complex.Message.Local && complex.Message.Text=="经 ICodexClient 判断","复杂指令即使允许本地快模仍走 GPT");
        await api("codex/clear",new{id});
        var (job,msg)=await Run(new{id,text="统一批量增加前后置与金光，斩杀奖励由你自由判断",scopeMode="selected",selectedItems=selected,gptAutonomy=false});
        var build=job.Build!;
        var next=Decode<Project>(await api("load",new{id}));
        Test(!msg.Local && msg.Repairs==1 && build.Log.Contains("error CS0117:") && build.Log.Contains("PlayerCmd: public static Task GainEnergy(")
            && msg.Changes!.Count(c=>c.Summary.Length>0)==3,"多选 GPT 上下文与单文件精确自愈，其他项保留");
        Test(job.Applied && build.Files.Count==3 && build.Log.Contains("0 Warning(s)") && build.Log.Contains("0 Error(s)"),"BatchCheck 真构建 0 Warning / 0 Error");
        Note(build.Log);
        Test(next.Items.Last().Vars.Any(v=>v.Name=="Bonus") && next.Powers.Single().Id=="DawnMark"
            && p.Items.All(i=>i.Png==next.Items.Single(j=>i.Id==j.Id).Png),"批量补全变量和状态，所有 PNG 无损");
        string Src(string name)=>File.ReadAllText(Path.Combine(build.Source,id+"_"+name+".cs"));
        var card=Src("Beacon");
        Test(card.Contains("protected override bool ShouldGlowGoldInternal") && Src("Lantern").Contains("protected override bool IsPlayable") &&
            card.IndexOf("bool exposed") < card.IndexOf("lastAttack = await") && card.IndexOf("lastAttack = await") < card.IndexOf("lastDamage?.WasTargetKilled") &&
            Src("Chime").IndexOf("if (!(Owner.Creature.Block") < Src("Chime").IndexOf("Flash();") &&
            Src("Stardew").Contains("lastDamage = (await CreatureCmd.Damage") && Src("Mistling").Contains("lastAttack = await") && Src("OldPier").Contains("var start ="),
            "金光与打出限制、Pre 攻击 Post、遗物药水事件怪物真编译");
        Test(old!=Hash(),"批量提交改变工程哈希");
        await api("codex/undo",new{id,snapshot=msg.Snapshot,onlyUnchanged=true});
        Test(old==Hash(),"批量整批撤销 SHA256 一致："+old);
    }
}
