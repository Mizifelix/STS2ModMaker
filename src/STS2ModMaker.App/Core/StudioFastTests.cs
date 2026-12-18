using static Maker.Core.Workspace;

namespace Maker.Core;

static class StudioFastTests
{
    public static void Run(GameDecompiler game)
    {
        var p=Defaults.Sample();
        var card=new ItemRef("card","Beacon");
        var story=new ItemRef("event","OldPier");
        StudioTurn Turn(string text,ItemRef? target=null)=>new("fast",text,"instant","",target,[],false,"","running","",[]);
        StudioAnswer Parse(string text,ItemRef? target=null)=>StudioFast.Try(p,Turn(text,target),game)
            ??throw new InvalidOperationException("极速识别失败："+text);
        Project Apply(string text,ItemRef target)=>StudioPatch.Apply(p,p,Parse(text,target).Edits,false);
        static void Check(bool ok,string message)
        {
            if(!ok)throw new InvalidOperationException("极速自检失败："+message);
        }

        const string request="只把当前这张牌的费用 cost 改为 2，其他字段不变，简短答复。";
        Check(Parse(request,card).Edits is [{Kind:"card",Id:"Beacon",Field:"cost",Value:"2"}],"单字段费用");
        var priced=Apply("把这张牌改为2费，升级后1费",card).Items[0];
        Check(priced.Cost==2 && priced.CostUp==-1 && Apply("升级费用改为0费",card).Items[0].CostUp==-1,"升级目标和增量");
        var hit=Apply("伤害改为12点",card).Items[0];
        Check(hit.Effects[0].Amount==12 && hit.Effects[0].Up==3 && hit.Effects[1].Amount==4 &&
            hit.Png==p.Items[0].Png && p.Items[0].Effects[0].Amount==8,"保留格挡、升级与图片");
        Check(Apply("升级后格挡改为8点",card).Items[0].Effects[1].Up==4,"升级格挡");
        var spawn=Apply("第5层起且金币至少80时出现",story).Items.Single(i=>i.Id==story.Id).Spawn;
        Check(spawn.MinFloor==5 && spawn.MinGold==80,"事件前置");

        const string batch="""
            新增卡 霜斩 1费 造成8点伤害 获得4点格挡 抽1张牌
            新增成长卡 逐焰 1费 造成3点伤害 每次打出伤害+2
            新增事件 雨巷 获得30金币或离开
            新增药水 天光 稀有 战斗使用 获得2点能量并抽3张牌
            """;
        var edits=Parse(batch).Edits;
        var created=StudioPatch.Apply(p,p,edits,false);
        var combo=created.Items.Single(i=>i.Zh=="霜斩");
        Check(created.Items.Count==p.Items.Count+4 && combo.Effects.Select(e=>e.Op).SequenceEqual(["damage","block","draw"]) &&
              combo.Effects.Select(e=>e.Amount).SequenceEqual([8,4,1]) && combo.Desc.Contains("{Cards:diff()}") &&
              created.Items.Single(i=>i.Zh=="逐焰").CustomOnPlayCode.Contains("+= 2m") &&
              created.Items.Single(i=>i.Zh=="雨巷").Pages[0].Choices.Count==2 &&
              created.Items.Single(i=>i.Zh=="天光").Effects[1].Amount==3,"四行批量和机制组合");
        var draw=StudioFast.Try(created,Turn("抽牌改为2张",new("card",combo.Id)),game)!;
        Check(StudioPatch.Apply(created,created,draw.Edits,false).Items.Single(i=>i.Id==combo.Id).Effects[2].Amount==2,"抽牌");

        const string deck="""
            批量新增6张卡牌：
            1. 霜刃：一费 造成八点伤害并抽一张牌
            2. 建卡 海啸 2费 对所有敌人造成10点伤害，升级后伤害+3，消耗
            3. 新增卡 余烬 1费 获得4点格挡，回能1，抽1张牌，保留
            4. 新增卡 追击 1费 造成8点伤害，斩杀回1能量并抽2张牌
            5. 新增卡 破绽 1费 造成8点伤害，若目标有易伤，额外获得4点格挡
            6. 新增卡 踏雪 2费 升级后1费 造成7点伤害 升级后伤害改为10点，固有
            """;
        var cards=StudioPatch.Apply(p,p,Parse(deck).Edits,false).Items.Skip(p.Items.Count).ToArray();
        Check(cards.Length==6 && cards[0].Effects is [{Amount:8},{Op:"draw",Amount:1}] &&
            cards[1].Target=="AllEnemies" && cards[1].Effects is [{Op:"aoe",Amount:10,Up:3}] &&
            cards[1].Keywords is ["Exhaust"] && cards[2].Type=="Skill" && cards[2].Keywords is ["Retain"] &&
            cards[2].Effects[1].Op=="energy" && cards[2].Desc.Contains("{Energy:diff()}") &&
            cards[5].CostUp==-1 && cards[5].Effects[0].Up==3 && cards[5].Keywords is ["Innate"],"多行卡组、升级和关键词");
        Check(cards[3].PostCode.Contains("lastDamage?.WasTargetKilled") && cards[3].PostCode.Contains("CardPileCmd.Draw") &&
            cards[3].Vars is [{Name:"KillEnergy",Amount:1},{Name:"KillCards",Amount:2}] && cards[3].Effects.Count==1 &&
            cards[4].PreCode.Contains("HasPower<VulnerablePower>") && cards[4].PostCode.Contains("if (exposed)") &&
            cards[4].Vars is [{Name:"ExposedBlock",Amount:4}] && cards[4].Effects.Count==1,"斩杀、易伤奖励不能无条件执行");
        var hundred=string.Join('\n',Enumerable.Range(1,100).Select(n=>$"新增卡 星刃A{n} 1费 造成8点伤害 获得4点格挡 抽1张牌"));
        var bulk=Parse(hundred).Edits;
        Check(bulk.Length==100 && bulk.All(e=>e.Kind=="card"&&e.Field=="$add") && bulk.Select(e=>e.Id).Distinct().Count()==100 &&
            StudioPatch.Apply(p,p,bulk,false).Items[^1].Zh=="星刃A100","百张独立卡，名称、顺序、标识和整批应用");
        foreach(string text in new[]{"改费用","共用规则","保持运行","追问","测试事件","伤害改为8点且抽一张牌",
            "新增卡 霜斩 1费 造成8点伤害，若是暴击则抽一张","新增卡 霜斩 1费 造成8点伤害\n另做一个框架",batch+"\n"+batch,
            deck.Replace("6张卡牌","7张卡牌"),hundred+"\n无法识别", "新增卡 霜斩 1费 造成8点伤害 2费",
            "落叶：1费 造成8点伤害 升级后伤害+3并抽1张牌","落叶：2费 群伤7，斩杀回1费","当前卡牌：1费 造成9点伤害",
            "新增卡 霜斩 1费 造成8点伤害并获得力量","新增卡 霜斩 1费 造成8点伤害并施加2层中毒后抽牌"})
            Check(StudioFast.Try(p,Turn(text,card),game)==null,"不得截断："+text);
        foreach(var turn in new[]{Turn(request,card) with{Mode="chat"},Turn(request,card) with{Reference="prototype"},
            Turn(request,card) with{AllowDelete=true},Turn(request,card) with{Selected=[story]},Turn(batch) with{Selected=[card]}})
            Check(StudioFast.Try(p,turn,game)==null,"上下文边界");
    }
}
