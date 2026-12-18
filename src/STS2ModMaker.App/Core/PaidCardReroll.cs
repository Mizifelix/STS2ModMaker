namespace Maker.Core;

static class PaidCardReroll
{
    public static string Members(int cost) => $$"""
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<CardReward, object> paidRerolls = new();

        public override bool TryModifyCardRewardAlternatives(Player player, CardReward reward, List<CardRewardAlternative> options)
        {
            bool Available() => player == Owner && player.Gold >= {{cost}} &&
                reward.IsPopulated && !reward.SuccessfullySelected && reward.Cards.Any() &&
                reward.RerollOptions.CardPools.Count > 0 && !paidRerolls.TryGetValue(reward, out _);

            if (options.Count >= 2 || !Available()) return false;
            string key = Id.Entry + "_PAID_REROLL";
            var loc = LocManager.Instance;
            loc.GetTable("card_reward_ui").MergeWith(new() {
                ["OPTION_" + key + ".name"] = loc.Language == "zhs" ? "刷新（支付 {{cost}} 金币）" : "Reroll (-{{cost}} gold)"
            });
            options.Add(new CardRewardAlternative(key, async () => {
                // Claim this reward before the first await, including clicks from a previously built button.
                lock (paidRerolls)
                {
                    if (!Available()) return;
                    paidRerolls.Add(reward, new object());
                }
                await PlayerCmd.LoseGold({{cost}}m, Owner);
                Flash();
                reward.Reroll();
            }, PostAlternateCardRewardAction.DoNothing));
            return true;
        }
        """;
}
