using System.Text;
using System.Text.RegularExpressions;

namespace Maker.Core;

// A name alone never opts a changed design into an old mechanic.
static partial class AncientEffects
{
    static string Signature(string text)=>Regex.Replace(text.Normalize(NormalizationForm.FormKC),@"[\s,。;!()]+","");

    public static bool Fill(Project p,Item relic,int act)
    {
        string description=Signature(relic.Desc);
        bool Is(string expected)=>description==Signature(expected);
        string model=p.Id+"_"+relic.Id;
        string? body=(act,relic.Zh) switch
        {
            (1,"圣水") when Is("立即回复至满血，进入二层后再次恢复至满血")=>HolyWater,
            (1,"染血骨骰") when Is("卡牌奖励有一次机会可以消耗2点生命来重掷")=>Dice,
            (1,"团队之手") when Is("每3场战斗，获得50金币，将一张愧疚置入你的卡组")=>TeamHand,
            (1,"幸运硬币") when Is("你现在可以在卡牌奖励中随机选择，并且随机选择会使你获得25金币")=>Coin,
            (1,"金环") when Is("每次获得的卡牌奖励如果与上次卡牌奖励获得的卡牌类型相同：获得5金币，稀有度相同：获得5金币，二者都相同：获得30金币")=>Ring,
            (1,"神圣的D") when Is("卡牌奖励中拥有第四个选择（稀有度不会超过前三个）")=>Fourth,
            (2,"罗盘") when Is("每经过3次普通怪物，获得一次白卡奖励，3次？，获得一次蓝卡奖励，2次精英，获得一次金卡奖励")=>Compass,
            (2,"高利贷") when Is("立刻获得999金币，但此后无法再获得金币")=>Loan,
            (2,"圣盾") when Is("将一张暂避锋芒置入你的卡组（3C，技能，获得一层无实体，一层缓冲，10点护甲，在本回合保留手牌，结束你的回合，固有，保留，消耗）")=>Shield(p,relic),
            (2,"奇妙权杖") when Is("在你一回合内使用过攻击，技能，能力牌三种类型中的两种后，将剩下一种类型的一张随机卡牌置入你的手牌，该卡牌带有虚无")=>Wand,
            (2,"神圣麦穗") when Is("当你跳过一次战斗的所有卡牌奖励后，下次战斗结束额外获得一次卡牌奖励，当你在一个商店内没有消耗金币后，下次进入商店获得300金币")=>Wheat,
            (3,"风铃") when Is("每7回合获得一层无实体，每5回合攻击伤害翻倍一回合，每3回合抽3张牌并弃置一张，每回合开始时，获得一层荆棘，将一张执迷添加进你的卡组")=>Chime,
            (3,"古旧保险箱") when Is("将一张保险箱置入你的卡组（状态，保留，无效果），当保险箱被移除后，获得当前角色先古卡，冷光，涅奥之怒，并升级初始遗物")=>Safe(p,relic),
            (3,"精密齿轮") when Is("选择三张牌附魔固有，为之后所有的卡牌奖励附魔固有")=>Gear(model),
            (3,"禁忌魔盒") when Is("卡牌奖励会包括无色与其他角色的卡，这些卡消耗降低1C")=>Box,
            (1,"盟约信物") when Is("在没有购买任何商品的情况下，可以刷新一次商人所售卖的物品")=>First(model,relic.Zh),
            (1,"星空球") when Is("得知卡组排序，一层一次，可以得知第一个精英是谁")=>First(model,relic.Zh),
            (1,"紧急逃生协议") when Is("非boss战斗中失败会保留一点血并跳转至最近的商店（楼层大于等于当前楼层），跳转后获得100金币，回复15生命。（若没有商店，则将一个非boss房间变为商店，优先顺序：？>小怪>精英>火堆）")=>First(model,relic.Zh),
            (2,"奥的火焰瓶") when Is("点击此遗物以使用（单体，20伤害，施加10层日怒buff，负面，每层日怒使受到来自奥的火焰瓶的伤害+1），战斗内初始可用次数一次，抽牌堆洗牌后，增加一次使用次数，战斗结束后次数重置为一")=>CombatMechanic(model,relic.Zh),
            (2,"灵魂锁链") when Is("所有友方角色共享格挡条，所有敌方角色共享血条，战斗内可主动使用遗物来断开，连接我方或敌方的锁链，每回合限一次")=>CombatMechanic(model,relic.Zh),
            (3,"不稳定传送门") when Is("每次战斗首个回合开始时所有小怪，精英的血量降低20%，并将攻击，能力，技能三种类型的牌各随机一张置入你的手牌，这些牌获得保留，但你的路线会完全随机（可以跳跃）")=>Third(p,relic,model,relic.Zh),
            (3,"精确核打击") when Is("主动标记地图上三处敌人，他们的血量降为1")=>Third(p,relic,model,relic.Zh),
            (3,"天道经") when Is("每个回合少抽一张牌，战斗的首个回合失去1C，并使用天人形态")=>Third(p,relic,model,relic.Zh),
            (3,"海神三叉戟") when Is("当你使用一张攻击牌时，若你上一个操作为喝药水，该卡牌造成的伤害+2，手牌中没有其他攻击牌，该卡牌造成的伤害+2，友方角色受到过伤害，该卡牌造成的伤害+2，全部满足：本次攻击伤害x3，并播放：你已有取死之道")=>Third(p,relic,model,relic.Zh),
            (3,"寄生藤蔓") when Is("你获得的所有格挡变为一半层数的柔韧，你收到的所有攻击伤害降低20%但段数+1（例：20x1伤变为8x2）")=>CombatMechanic(model,relic.Zh),
            _=>null
        };
        if(body==null)return false;
        relic.Hook=relic.Effects.Count>0?"AfterObtained":"Custom";
        relic.CustomUsings="""
            using MegaCrit.Sts2.Core.Runs;
            using MegaCrit.Sts2.Core.Saves.Runs;
            using MegaCrit.Sts2.Core.Models.Cards;
            using MegaCrit.Sts2.Core.Models.CardPools;
            using MegaCrit.Sts2.Core.Models.Powers;
            using MegaCrit.Sts2.Core.Entities.CardRewardAlternatives;
            using MegaCrit.Sts2.Core.Entities.Rewards;
            using MegaCrit.Sts2.Core.Rewards;
            using MegaCrit.Sts2.Core.Localization;
            """;
        AttachCombatPower(relic);
        relic.CustomExtraMembers=body;
        return true;
    }

    const string HolyWater="""
        public override Task AfterObtained() => Restore();
        public override Task AfterActEntered() => Owner.RunState.CurrentActIndex == 1 ? Restore() : Task.CompletedTask;
        private Task Restore()
        {
            Flash();
            return CreatureCmd.Heal(Owner.Creature, Owner.Creature.MaxHp - Owner.Creature.CurrentHp);
        }
        """;

    const string TeamHand="""
        [SavedProperty] public int Victories { get; set; }
        public override bool ShowCounter => true;
        public override int DisplayAmount => Victories;
        public override async Task AfterCombatVictory(CombatRoom room)
        {
            Victories = (Victories + 1) % 3;
            InvokeDisplayAmountChanged();
            if (Victories != 0) return;
            Flash();
            await PlayerCmd.GainGold(50m, Owner);
            await CardPileCmd.AddCurseToDeck<Guilty>(Owner);
        }
        """;

    const string Dice="""
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<CardReward,object> spent = new();
        public override bool TryModifyCardRewardAlternatives(Player player, CardReward reward, List<CardRewardAlternative> options)
        {
            if (player != Owner || player.Creature.CurrentHp <= 2 || options.Count >= 2 ||
                spent.TryGetValue(reward, out _) || reward.RerollOptions.CardPools.Count == 0) return false;
            string key = Id.Entry + "_REROLL";
            var loc = LocManager.Instance;
            loc.GetTable("card_reward_ui").MergeWith(new() {
                ["OPTION_" + key + ".name"] = loc.Language == "zhs" ? "重掷（失去 2 生命）" : "Reroll (-2 HP)"
            });
            options.Add(new CardRewardAlternative(key, async () => {
                spent.Add(reward, new object());
                Flash();
                await CreatureCmd.Damage(new ThrowingPlayerChoiceContext(), Owner.Creature, 2m,
                    ValueProp.Unblockable | ValueProp.Unpowered, null, null, null);
                reward.Reroll();
            }, PostAlternateCardRewardAction.DoNothing));
            return true;
        }
        """;

    const string Coin="""
        public override bool TryModifyCardRewardAlternatives(Player player, CardReward reward, List<CardRewardAlternative> options)
        {
            if (player != Owner || options.Count >= 2 || !reward.Cards.Any()) return false;
            string key = Id.Entry + "_RANDOM";
            var loc = LocManager.Instance;
            loc.GetTable("card_reward_ui").MergeWith(new() {
                ["OPTION_" + key + ".name"] = loc.Language == "zhs" ? "随机选牌（+25 金币）" : "Random card (+25 gold)"
            });
            options.Add(new CardRewardAlternative(key, async () => {
                var pick = Owner.PlayerRng.Rewards.NextItem(reward.Cards)!;
                Flash();
                await CardPileCmd.Add(pick, PileType.Deck);
                await PlayerCmd.GainGold(25m, Owner);
            }, PostAlternateCardRewardAction.EndSelectionAndCompleteReward));
            return true;
        }
        """;

    const string Ring="""
        [SavedProperty] public int PreviousKind { get; set; } = -1;
        [SavedProperty] public int PreviousRank { get; set; } = -1;
        private CardModel[] offered = [];
        public override bool TryModifyCardRewardAlternatives(Player player, CardReward reward, List<CardRewardAlternative> options)
        {
            if (player == Owner) offered = reward.Cards.ToArray();
            return false;
        }
        public override async Task AfterCardChangedPiles(CardModel card, PileType from, AbstractModel? clonedBy)
        {
            if (card.Owner != Owner || card.Pile?.Type != PileType.Deck || !offered.Contains(card)) return;
            bool sameType = PreviousKind == (int)card.Type;
            bool sameRarity = PreviousRank == (int)card.Rarity;
            PreviousKind = (int)card.Type;
            PreviousRank = (int)card.Rarity;
            if (!sameType && !sameRarity) return;
            Flash();
            await PlayerCmd.GainGold(sameType && sameRarity ? 30m : 5m, Owner);
        }
        """;

    const string Fourth="""
        public override bool TryModifyCardRewardOptions(Player player, List<CardCreationResult> cards, CardCreationOptions options)
        {
            if (player != Owner || cards.Count != 3 || !options.Flags.HasFlag(CardCreationFlags.IsCardReward)) return false;
            int highest = cards.Max(entry => (int)entry.Card.Rarity);
            var pool = options.GetPossibleCards(player).Where(c =>
                c.Rarity is CardRarity.Common or CardRarity.Uncommon or CardRarity.Rare &&
                (int)c.Rarity <= highest && cards.All(other => other.Card.Id != c.Id)).ToList();
            if (pool.Count == 0) return false;
            CardModel choice = (options.RngOverride ?? player.PlayerRng.Rewards).NextItem(pool)!;
            cards.Add(new CardCreationResult(player.RunState.CreateCard(choice, player)));
            return true;
        }
        """;
}
