using System.Text;
using System.Text.RegularExpressions;

namespace Maker.Core;

static class AncientExtras
{
    static string Signature(string text)=>Regex.Replace(text.Normalize(NormalizationForm.FormKC),@"[\s,。;!()]+","");

    public static bool Fill(Project p,Item relic,int act)
    {
        if(act!=2)return false;
        string description=Signature(relic.Desc);
        switch(relic.Zh)
        {
            case "丰壤挂坠" when description==Signature("回合开始时获得1C，卡牌奖励必须做出选择"):
                relic.CustomUsings="""
                    using MegaCrit.Sts2.Core.Context;
                    using MegaCrit.Sts2.Core.Entities.CardRewardAlternatives;
                    using MegaCrit.Sts2.Core.Entities.Rewards;
                    using MegaCrit.Sts2.Core.Rewards;
                    """;
                relic.CustomExtraMembers=Energy+"\n"+MandatoryChoice;
                break;
            case "染血圣物" when description==Signature("回合开始时获得1C，将一张血契加入你的卡组（2C，诅咒，回合结束时扣除当前手牌数量的生命，保留，永恒，无法在战斗内变化，消耗，丢弃。）"):
                string id=relic.Id+"_BloodPact";
                if(p.Items.Any(i=>i.Id.Equals(id,StringComparison.OrdinalIgnoreCase)))return false;
                string model=p.Id+"_"+id;
                p.Items.Add(new Item {
                    Kind="card",Id=id,Zh="血契",En="Blood Pact",Type="Curse",Target="Self",Pool="CurseCardPool",
                    Rarity="Curse",Cost=2,Keywords=["Retain","Eternal"],
                    Desc="回合结束时，若此牌在手中，失去等同于手牌数量的生命。战斗中不能被变化、消耗或弃置。",
                    DescEn="At the end of your turn, if this is in your hand, lose HP equal to your hand size. Cannot be transformed, exhausted or discarded in combat.",
                    CustomUsings="""
                        using MegaCrit.Sts2.Core.Combat;
                        using MegaCrit.Sts2.Core.Nodes.CommonUi;
                        using MegaCrit.Sts2.Core.Random;
                        """,
                    CustomExtraMembers=BloodPact(model)
                });
                relic.CustomExtraMembers=Energy+"\n"+$"public override async Task AfterObtained() {{ await CardPileCmd.AddCurseToDeck<{model}>(Owner); }}";
                break;
            default:return false;
        }
        relic.Hook="Custom";
        return true;
    }

    const string Energy="""
        public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
        {
            if (player != Owner) return;
            Flash();
            await PlayerCmd.GainEnergy(1m, Owner);
        }
        """;

    const string MandatoryChoice="""
        private List<Reward> offered = [];
        public override bool TryModifyRewardsLate(Player player, List<Reward> rewards, AbstractRoom? room)
        {
            if (player == Owner) offered = rewards;
            return false;
        }
        public override bool TryModifyCardRewardAlternatives(Player player, CardReward reward, List<CardRewardAlternative> options)
            => player == Owner && reward.IsPopulated &&
               options.RemoveAll(o => o.AfterSelected == PostAlternateCardRewardAction.EndSelectionAndDoNotCompleteReward) > 0;
        public override bool ShouldProceedToNextMapPoint()
            => !LocalContext.IsMe(Owner) || !offered.OfType<CardReward>().Any(r => r.IsPopulated && !r.SuccessfullySelected);
        public override Task AfterRoomEntered(AbstractRoom room)
        {
            offered = [];
            return Task.CompletedTask;
        }
        """;

    static string BloodPact(string model)=>$$"""
        public override int MaxUpgradeLevel => 0;
        public override bool CanBeGeneratedByModifiers => false;
        public override bool CanBeGeneratedInCombat => false;
        public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
        {
            var hand = Pile;
            if (!participants.Contains(Owner.Creature) || hand?.Type != PileType.Hand) return;
            await CreatureCmd.Damage(choiceContext, Owner.Creature, hand.Cards.Count,
                ValueProp.Unblockable | ValueProp.Unpowered | ValueProp.Move, this, null);
        }

        [HarmonyPatch(typeof(CardCmd), nameof(CardCmd.Exhaust))]
        private static class ProtectFromExhaust
        {
            [HarmonyPrefix]
            private static bool Prefix(CardModel card, ref Task<CardPileAddResult?> __result)
            {
                if (card is not {{model}}) return true;
                __result = Task.FromResult<CardPileAddResult?>(null);
                return false;
            }
        }

        [HarmonyPatch(typeof(CardCmd), nameof(CardCmd.DiscardAndDraw))]
        private static class ProtectFromDiscard
        {
            [HarmonyPrefix]
            private static void Prefix(PlayerChoiceContext choiceContext, ref IEnumerable<CardModel> cardsToDiscard, ref int cardsToDraw)
            {
                var cards = cardsToDiscard.ToList();
                cardsToDiscard = cards;
                int protectedCount = cards.RemoveAll(c => c is {{model}});
                if (protectedCount > 0 && cardsToDraw > 0 &&
                    choiceContext.LastInvolvedModel is MegaCrit.Sts2.Core.Models.Cards.CalculatedGamble)
                    cardsToDraw = cards.Count;
            }
        }

        [HarmonyPatch(typeof(CardCmd), nameof(CardCmd.Transform), new Type[] { typeof(IEnumerable<CardTransformation>), typeof(Rng), typeof(CardPreviewStyle) })]
        private static class ProtectFromTransform
        {
            [HarmonyPrefix]
            private static void Prefix(ref IEnumerable<CardTransformation> transformations)
                => transformations = transformations.Where(t => t.Original is not {{model}});
        }

        [HarmonyPatch(typeof(CardCmd), nameof(CardCmd.TransformToRandom))]
        private static class ProtectFromRandomTransform
        {
            [HarmonyPrefix]
            private static bool Prefix(CardModel original, ref Task<CardPileAddResult> __result)
            {
                if (original is not {{model}}) return true;
                __result = Task.FromResult(new CardPileAddResult { cardAdded = original, success = false });
                return false;
            }
        }
        """;
}
