namespace Maker.Core;

static partial class AncientEffects
{
    const string Compass="""
        [SavedProperty] public int Fights { get; set; }
        [SavedProperty] public int Questions { get; set; }
        [SavedProperty] public int Elites { get; set; }
        private CardRarity due;
        private CardReward Bonus(CardRarity rarity) => new(CardCreationOptions.ForNonCombatWithUniformOdds(
            [Owner.Character.CardPool], card => card.Rarity == rarity), 3, Owner);
        public override async Task AfterRoomEntered(AbstractRoom room)
        {
            if (Owner.RunState.CurrentRoomCount > 1) return;
            var point = Owner.RunState.CurrentMapPoint?.PointType;
            var rank = point switch {
                MegaCrit.Sts2.Core.Map.MapPointType.Monster when ++Fights % 3 == 0 => CardRarity.Common,
                MegaCrit.Sts2.Core.Map.MapPointType.Unknown when ++Questions % 3 == 0 => CardRarity.Uncommon,
                MegaCrit.Sts2.Core.Map.MapPointType.Elite when ++Elites % 2 == 0 => CardRarity.Rare,
                _ => CardRarity.None
            };
            if (rank == CardRarity.None) return;
            Flash();
            if (room is CombatRoom) due = rank;
            else await RewardsCmd.OfferCustom(Owner, [Bonus(rank)]);
        }
        public override bool TryModifyRewards(Player player, List<Reward> rewards, AbstractRoom? room)
        {
            if (player != Owner || room is not CombatRoom || due == CardRarity.None) return false;
            rewards.Add(Bonus(due));
            due = CardRarity.None;
            return true;
        }
        """;

    const string Loan="""
        private bool issuing;
        public override async Task AfterObtained()
        {
            issuing = true;
            await PlayerCmd.GainGold(999m, Owner);
            issuing = false;
        }
        public override decimal ModifyGoldGained(Player player, decimal amount) =>
            player == Owner && !issuing ? 0m : amount;
        """;

    const string Wand="""
        private int played;
        public override Task AfterPlayerTurnStartEarly(PlayerChoiceContext context, Player player)
        {
            if (player == Owner) played = 0;
            return Task.CompletedTask;
        }
        public override async Task AfterCardPlayed(PlayerChoiceContext context, CardPlay play)
        {
            if (play.Card.Owner != Owner || played == 7 || Owner.Creature.CombatState?.CurrentSide != Owner.Creature.Side) return;
            played |= play.Card.Type switch { CardType.Attack => 1, CardType.Skill => 2, CardType.Power => 4, _ => 0 };
            if (played is not (3 or 5 or 6)) return;
            var missing = played switch { 3 => CardType.Power, 5 => CardType.Skill, _ => CardType.Attack };
            played = 7;
            var pool = Owner.Character.CardPool.GetUnlockedCards(Owner.UnlockState, Owner.RunState.CardMultiplayerConstraint);
            var cards = CardFactory.GetDistinctForCombat(Owner, pool.Where(c => c.Type == missing), 1,
                Owner.RunState.Rng.CombatCardGeneration);
            foreach (var card in cards)
            {
                Flash();
                card.AddKeyword(CardKeyword.Ethereal);
                await CardPileCmd.AddGeneratedCardToCombat(card, PileType.Hand, Owner);
            }
        }
        """;

    const string Wheat="""
        [SavedProperty] public bool NoCardChosen { get; set; }
        [SavedProperty] public bool ShopUnspent { get; set; }
        private CardReward[] offers = [];
        public override Task BeforeCombatRewardOffered(RewardsSet rewards, CombatRoom room)
        {
            if (rewards.Player == Owner)
            {
                offers = rewards.Rewards.OfType<CardReward>().ToArray();
                NoCardChosen = offers.Length > 0;
            }
            return Task.CompletedTask;
        }
        public override Task AfterRewardTaken(Player player, Reward reward)
        {
            if (player == Owner && reward is CardReward card && offers.Contains(card)) NoCardChosen = false;
            return Task.CompletedTask;
        }
        public override bool TryModifyRewards(Player player, List<Reward> rewards, AbstractRoom? room)
        {
            if (player != Owner || !NoCardChosen || room is not CombatRoom) return false;
            NoCardChosen = false;
            rewards.Add(new CardReward(CardCreationOptions.ForRoom(Owner, RoomType.Monster), 3, Owner));
            Flash();
            return true;
        }
        public override async Task AfterRoomEntered(AbstractRoom room)
        {
            if (room is not MerchantRoom) return;
            if (ShopUnspent)
            {
                Flash();
                await PlayerCmd.GainGold(300m, Owner);
            }
            ShopUnspent = true;
        }
        public override Task AfterItemPurchased(Player player, MegaCrit.Sts2.Core.Entities.Merchant.MerchantEntry entry, int goldSpent)
        {
            if (player == Owner && goldSpent > 0) ShopUnspent = false;
            return Task.CompletedTask;
        }
        """;

    const string Chime="""
        [SavedProperty] public int Ticks { get; set; }
        public override bool ShowCounter => true;
        public override int DisplayAmount => Ticks;
        public override async Task AfterObtained() => await CardPileCmd.AddCurseToDeck<Enthralled>(Owner);
        public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
        {
            if (player != Owner) return;
            Ticks++;
            InvokeDisplayAmountChanged();
            Flash();
            var self = player.Creature;
            await PowerCmd.Apply<ThornsPower>(context, self, 1, self, null);
            if (Ticks % 7 == 0) await PowerCmd.Apply<IntangiblePower>(context, self, 1, self, null);
            if (Ticks % 5 == 0) await PowerCmd.Apply<DoubleDamagePower>(context, self, 1, self, null);
            if (Ticks % 3 != 0) return;
            await CardPileCmd.Draw(context, 3, player);
            var prefs = new CardSelectorPrefs(CardSelectorPrefs.DiscardSelectionPrompt, 1);
            var picks = await CardSelectCmd.FromHandForDiscard(context, player, prefs, null, this);
            await CardCmd.Discard(context, picks);
        }
        """;

    static string Gear(string model)=>$$"""
        public sealed class {{model}}Ink : EnchantmentModel
        {
            public override bool CanEnchant(CardModel card) => base.CanEnchant(card) && !card.Keywords.Contains(CardKeyword.Innate);
            protected override void OnEnchant()
            {
                Label();
                Card.AddKeyword(CardKeyword.Innate);
            }
            public void Label()
            {
                var loc = LocManager.Instance;
                bool zh = loc.Language == "zhs";
                loc.GetTable("enchantments").MergeWith(new() {
                    [Id.Entry + ".title"] = zh ? "固有" : "Innate",
                    [Id.Entry + ".description"] = zh ? "起手时抽到此牌。" : "Start combat with this card in hand."
                });
            }
        }
        public override async Task AfterObtained()
        {
            var stamp = ModelDb.Enchantment<{{model}}Ink>();
            stamp.Label();
            var prefs = new CardSelectorPrefs(CardSelectorPrefs.EnchantSelectionPrompt, 3);
            var picks = await CardSelectCmd.FromDeckForEnchantment(Owner, stamp, 1, prefs);
            foreach (var card in picks) CardCmd.Enchant<{{model}}Ink>(card, 1);
        }
        public override bool TryModifyCardRewardOptionsLate(Player player, List<CardCreationResult> cards, CardCreationOptions options)
        {
            if (player != Owner || !options.Flags.HasFlag(CardCreationFlags.IsCardReward)) return false;
            bool changed = false;
            var stamp = ModelDb.Enchantment<{{model}}Ink>();
            foreach (var offer in cards)
            {
                if (!stamp.CanEnchant(offer.Card)) continue;
                var copy = player.RunState.CloneCard(offer.Card);
                CardCmd.Enchant<{{model}}Ink>(copy, 1);
                offer.ModifyCard(copy, this);
                changed = true;
            }
            return changed;
        }
        """;

    const string Box="""
        private CardModel[] offered = [];
        private HashSet<CardModel>? reduced;
        private int[] indices = [];
        // Serialize current deck positions, not model names: identical copies can have different origins.
        [SavedProperty] public int[] ReducedSlots
        {
            get => reduced == null ? indices : Owner.Deck.Cards.Select((c,n) => reduced.Contains(c) ? n : -1).Where(n => n >= 0).ToArray();
            set { indices = value; reduced = null; }
        }
        private HashSet<CardModel> Marked => reduced ??= indices.Select(n => Owner.Deck.Cards[n]).ToHashSet();
        public override CardCreationOptions ModifyCardRewardCreationOptions(Player player, CardCreationOptions options)
        {
            if (player != Owner || !options.Flags.HasFlag(CardCreationFlags.IsCardReward) ||
                options.Flags.HasFlag(CardCreationFlags.NoCardPoolModifications)) return options;
            return options.WithCardPools(options.CardPools.Union(player.UnlockState.CharacterCardPools)
                .Union([ModelDb.CardPool<ColorlessCardPool>()]));
        }
        public override bool TryModifyCardRewardAlternatives(Player player, CardReward reward, List<CardRewardAlternative> options)
        {
            if (player == Owner) offered = reward.Cards.Where(c => c.Pool is ColorlessCardPool ||
                (!c.Pool.IsColorless && c.Pool != player.Character.CardPool)).ToArray();
            return false;
        }
        public override Task BeforeCardRemoved(CardModel card)
        {
            if (card.Owner == Owner) Marked.Remove(card);
            return Task.CompletedTask;
        }
        public override Task AfterCardChangedPiles(CardModel card, PileType from, AbstractModel? clonedBy)
        {
            if (card.Owner == Owner && card.Pile?.Type == PileType.Deck && offered.Contains(card)) Marked.Add(card);
            return Task.CompletedTask;
        }
        public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
        {
            modifiedCost = originalCost;
            if (card.Owner != Owner || card.EnergyCost.CostsX || originalCost <= 0 ||
                card.DeckVersion is not {} original || !Marked.Contains(original)) return false;
            modifiedCost = Math.Max(0m, originalCost - 1m);
            return true;
        }
        """;
}
