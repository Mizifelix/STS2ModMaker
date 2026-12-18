using System.Text.Json;
namespace Maker.Core;

static class TradeEventTests
{
    internal static void Run()
    {
        const string input="""
            新增事件：旅店 事件：看见一间小屋！？
            选项1：拒绝：店主很生气并随机删除了你没升级的随机一张卡
            选项2：成交！：交给店主200金币，获得遗物 旅店 你每次获得卡牌的时候可以花费5金币刷新一次。
            """;
        var project=new Project();
        static void Require(bool value)
        {
            if(!value)throw new InvalidDataException("事件与关联遗物的本地生成自检失败");
        }
        static JsonElement Parse(Project p,string s)
        {
            var value=TradeEvent.TryCreate(p,s)??throw new InvalidDataException("未识别完整的交易事件");
            using var json=JsonDocument.Parse(value);
            return json.RootElement.Clone();
        }
        var single=Parse(project,input.ReplaceLineEndings(" "));
        var evt=single.GetProperty("upsertEvents")[0];
        var relic=single.GetProperty("upsertRelics")[0];
        var options=evt.GetProperty("pages")[0].GetProperty("choices");
        Require(project.Items.Count==0 && evt.GetProperty("id").GetString()!=relic.GetProperty("id").GetString());
        Require(options.GetArrayLength()==2 && options[0].GetProperty("needExpr").GetString()!.Contains("c.IsRemovable && !c.IsUpgraded"));
        Require(options[0].GetProperty("customCode").GetString()!.Contains("Rng.NextItem"));
        var buy=options[1];
        var effects=buy.GetProperty("effects");
        Require(buy.GetProperty("needGold").GetInt32()==200 && effects[0].GetProperty("op").GetString()=="loseGold" &&
            effects[0].GetProperty("amount").GetInt32()==200 && effects[1].GetProperty("op").GetString()=="relic" &&
            effects[1].GetProperty("ref").GetString()=="@"+relic.GetProperty("id").GetString());
        var variant=Parse(project,input.Replace("200金币","45金币").Replace("遗物 旅店","遗物 青铜匙").Replace("5金币刷新","8金币刷新"));
        var alt=variant.GetProperty("upsertRelics")[0];
        Require(alt.GetProperty("zh").GetString()=="青铜匙" && alt.GetProperty("customExtraMembers").GetString()!.Contains("LoseGold(8m"));
        Require(variant.GetProperty("upsertEvents")[0].GetProperty("pages")[0].GetProperty("choices")[1].GetProperty("needGold").GetInt32()==45);
        foreach(var bad in new[]{input+"再抽两张牌",input+"选项3：拒绝",input.Replace("5金币刷新","0金币刷新"),
            input.Replace("没升级","已升级"),input.Replace("店主很生气","获得100金币")})
            Require(TradeEvent.TryCreate(project,bad)==null);
        project.Items.Add(new(){Kind="event",Zh="旅店",Id="AlreadyHere"});
        try {TradeEvent.TryCreate(project,input);}
        catch(ArgumentException e) when(e.Message.Contains("已存在")){return;}
        throw new InvalidDataException("没有拦截重名事件");
    }
}
