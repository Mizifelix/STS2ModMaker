using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using static Maker.Core.Workspace;

namespace Maker.Core;

// A complete two-option trade is one atomic event + relic edit. Story and option text
// remain localization data; only validated integers enter the generated effect code.
static class TradeEvent
{
    static readonly Regex Layout=new(
        @"\A(?:新增|新建|添加|创建|制作)(?:一个)?事件\s*[:：]?\s*(?<name>[\p{L}\d]+?)\s*(?:事件|剧情|描述)\s*[:：]\s*" +
        @"(?<story>.+?)\s*选项\s*[1一１]\s*[:：]\s*(?<first>[^:：]+?)\s*[:：]\s*(?<remove>.+?)\s*" +
        @"选项\s*[2二２]\s*[:：]\s*(?<second>[^:：]+?)\s*[:：]\s*(?<buy>.+)\z",
        RegexOptions.Singleline|RegexOptions.NonBacktracking);
    static readonly Regex Removal=new(
        @"\A(?<flavor>.*?(?:并|然后|于是|[，,。]))?随机(?:删除|移除)(?:了)?(?:你|自己)?(?:的)?(?:牌组中|卡组中)?(?:的)?" +
        @"(?:没(?:有)?|未)升级的?(?:随机)?(?:一|1)张卡(?:牌)?[。.!！]?\z",RegexOptions.NonBacktracking);
    static readonly Regex Purchase=new(
        @"\A(?:交给[\p{L}]+|支付|花费|消耗)(?<price>[1-9][0-9]{0,3})枚?金币[,。]?(?:并)?(?:获得|得到)遗物:?[《「]?" +
        @"(?<relic>[\p{L}\d]+?)[》」]?[,。:，]?(?:你)?(?:每次|每当)(?:获得|获取|选择)?卡牌(?:奖励)?(?:的?时候|时|中)?" +
        @"(?:都)?(?:可以|可)(?:花费|消耗|支付)(?<cost>[1-9][0-9]{0,3})枚?金币(?:刷新|重掷)(?:一|1)次[。.!！]?\z",
        RegexOptions.NonBacktracking);

    static string Compact(string s)=>Regex.Replace(s.Normalize(NormalizationForm.FormKC),@"\s+","");
    static string Key(string type,string name)=>type+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)))[..10];

    internal static string? TryCreate(Project project,string text)
    {
        if(text.Length>1200)return null;
        var parts=Layout.Match(text.Trim());
        if(!parts.Success)return null;
        string Part(string key)=>parts.Groups[key].Value.Trim();
        string name=Part("name"), story=Part("story"),first=Part("first"),second=Part("second");
        if(name.Length is <1 or >32 || story.Length==0 || first.Length==0 || second.Length==0 ||
            Regex.Count(text,@"选项\s*[0-9０-９一二三四]")!=2)return null;
        var remove=Removal.Match(Compact(Part("remove")));
        var buy=Purchase.Match(Compact(Part("buy")));
        if(!remove.Success || !buy.Success)return null;
        // Don't swallow a second effect or a condition inside a narrative prefix.
        if(Regex.IsMatch(remove.Groups["flavor"].Value,@"[0-9]|金币|生命|获得|移除|删除|升级|失去|回复|增加|如果|若|需要|消耗|造成|伤害|遗物|卡牌|随机"))return null;
        string relic=buy.Groups["relic"].Value;
        if(relic.Length is <1 or >32)return null;
        int price=int.Parse(buy.Groups["price"].Value),cost=int.Parse(buy.Groups["cost"].Value);
        string eventId=Key("Event",name),relicId=Key("Relic",relic);
        if(project.Items.Any(i=>i.Kind=="event"&&i.Zh==name || i.Kind=="relic"&&i.Zh==relic ||
            i.Id.Equals(eventId,StringComparison.OrdinalIgnoreCase)||i.Id.Equals(relicId,StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("同名事件或遗物已存在。请先查看已有条目，或换名后再新增；没有覆盖原内容。");

        string desc=$"每次获得卡牌奖励时，可以花费 {cost} 金币刷新一次。";
        string english=$"Once per eligible card reward, you may pay {cost} gold to reroll.";
        const string eligible="c => c.IsRemovable && !c.IsUpgraded";
        var choices=new object[]{
            new {
                zh=first,en="Taunt",text=Part("remove"),english="Remove a random removable card that has not been upgraded.",
                needExpr=$"player.Deck.Cards.Any({eligible})",failMode="lock",
                lockedZh="没有可移除的未升级卡牌。",lockedEn="No eligible unupgraded card.",
                customCode=$$"""
                    var cards = Owner!.Deck.Cards.Where({{eligible}}).ToList();
                    if (cards.Count > 0)
                        await CardPileCmd.RemoveFromDeck(new List<CardModel> { Rng.NextItem(cards)! });
                    """
            },
            new {
                zh=second,en="Pay for the relic",text=Part("buy"),english=$"Pay {price} gold to obtain the relic. {english}",
                needGold=price,forbidRelic="@"+relicId,failMode="lock",
                effects=new object[]{new{op="loseGold",amount=price},new{op="relic",@ref="@"+relicId}}
            }
        };
        return Encode(new {
            reply=$"已在本地生成事件「{name}」和遗物「{relic}」。选项一随机移除一张可移除的未升级卡；选项二支付 {price} 金币获得遗物，每份可刷新的卡牌奖励可花 {cost} 金币刷新一次。",
            upsertEvents=new[]{new{id=eventId,zh=name,en=name,pages=new[]{new{text=story,english=story,choices}}}},
            upsertRelics=new[]{new{id=relicId,zh=relic,en=relic,desc,descEn=english,rarity="Event",hook="Custom",
                customUsings="""
                    using MegaCrit.Sts2.Core.Entities.CardRewardAlternatives;
                    using MegaCrit.Sts2.Core.Entities.Rewards;
                    using MegaCrit.Sts2.Core.Rewards;
                    using MegaCrit.Sts2.Core.Localization;
                    """,
                customExtraMembers=PaidCardReroll.Members(cost)}},
            focusTarget=new ItemRef("event",eventId)
        });
    }
}
