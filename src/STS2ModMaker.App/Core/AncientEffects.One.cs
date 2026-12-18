namespace Maker.Core;

static partial class AncientEffects
{
    // Late-bind just the built-in labels. The project's user scripts and saved IDs are not rewritten.
    internal static string Presentation(Item item,string model)
    {
        string body=UpgradeStarMap(model,item.CustomExtraMembers);
        if(item.Kind!="relic" || !item.Id.StartsWith("Ancient",StringComparison.Ordinal))return body;
        string title=$"ModelDb.Relic<{model}>().Title.GetFormattedText()";
        return GameDecompiler.PresetName(item.Id) switch
        {
            "星空球"=>body.Replace("\"[center]星空球 · 按抽取顺序排列，左上角为下一张牌\"",
                         "\"[center]\" + "+title+" + \" · 按抽取顺序排列，左上角为下一张牌\"")
                        .Replace("\"星空球 · 预知首个精英\"",title+" + \" · 预知首个精英\""),
            "盟约信物"=>body.Replace("\"盟约信物 · 刷新商品（1 次）\"",title+" + \" · 刷新商品（1 次）\""),
            "精确核打击"=>body.Replace("\"精确核打击 · 抵达时",title+" + \" · 抵达时")
                             .Replace("\"精确核打击 · 剩余 \"",title+" + \" · 剩余 \""),
            _=>body
        };
    }

    // Only upgrade the verbatim V7 StarMap tail. Never replace user-edited hooks or write the source project.
    internal static string UpgradeStarMap(string model,string body)
    {
        int start=body.IndexOf("private static class StarMap",StringComparison.Ordinal);
        if(start<0)return body;
        string old=body[start..].TrimEnd().ReplaceLineEndings("\n").Replace(model,"{model}",StringComparison.Ordinal);
        var hash=System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(old));
        return Convert.ToHexString(hash)=="C5D5BBB147CEF6873BAD4A0176A33B1D70A9FA1D5D9FCDFA6C530777E6B0B7E4"
            ? body[..start]+StarMap(model) : body;
    }

    static string StarMap(string model)=>$$"""
        private static class StarMap
        {
            private static void Postfix(MegaCrit.Sts2.Core.Nodes.Screens.Map.NMapScreen __instance, RunState ____runState)
            {
                const string key = "{{model}}_FirstElite";
                var button = __instance.GetNodeOrNull<Godot.Button>(key);
                var player = MegaCrit.Sts2.Core.Context.LocalContext.GetMe(____runState);
                if (player?.GetRelic<{{model}}>() is not {} relic ||
                    ____runState.Act.GetRoomsDebug().eliteEncounters.FirstOrDefault() is not {} first)
                {
                    button?.Hide();
                    return;
                }

                // The map owns one child and one signal for its lifetime, including repeated Open calls.
                if (button == null)
                {
                    button = new Godot.Button
                    {
                        Name = key, Position = new Godot.Vector2(32, 142), CustomMinimumSize = new Godot.Vector2(300, 56)
                    };
                    button.AddThemeFontSizeOverride("font_size", 24);
                    __instance.AddChild(button);
                    button.Pressed += () =>
                    {
                        var owner = MegaCrit.Sts2.Core.Context.LocalContext.GetMe(____runState);
                        if (owner?.GetRelic<{{model}}>()?.RevealElite() is {} elite)
                        {
                            button.Text = "首个精英 · " + elite.Title.GetFormattedText();
                            button.Disabled = true;
                        }
                    };
                }
                button.Disabled = relic.RevealedAct == ____runState.CurrentActIndex + 1;
                button.Text = button.Disabled ? "首个精英 · " + first.Title.GetFormattedText() : "星空球 · 预知首个精英";
                button.Show();
            }
        }
        """;

    static string? First(string model,string name)=>name switch
    {
        "盟约信物"=>$$"""
            [SavedProperty] public int PactLockedFloor { get; set; } = -1;
            public override Task AfterItemPurchased(Player player, MegaCrit.Sts2.Core.Entities.Merchant.MerchantEntry entry, int goldSpent)
            {
                if (player == Owner && player.RunState.CurrentRoom is MerchantRoom)
                    PactLockedFloor = player.RunState.TotalFloor;
                return Task.CompletedTask;
            }

            private bool RefreshStock(MegaCrit.Sts2.Core.Entities.Merchant.MerchantInventory inventory)
            {
                var run = Owner.RunState;
                if (run.CurrentRoom is not MerchantRoom || PactLockedFloor == run.TotalFloor || !inventory.TryBeginPurchase())
                    return false;
                try
                {
                    PactLockedFloor = run.TotalFloor;
                    Flash();
                    // Preserve the inventory IDs, discount slot, removal service and purchase subscriptions.
                    foreach (var card in inventory.CardEntries) card.Populate(inventory);
                    foreach (var entry in inventory.AllEntries)
                    {
                        if (entry is MegaCrit.Sts2.Core.Entities.Merchant.MerchantRelicEntry or MegaCrit.Sts2.Core.Entities.Merchant.MerchantPotionEntry)
                            AccessTools.Method(entry.GetType(), "RestockAfterPurchase").Invoke(entry, [inventory]);
                        entry.OnMerchantInventoryUpdated();
                    }
                    return true;
                }
                finally { inventory.EndPurchase(); }
            }

            [HarmonyPatch(typeof(MegaCrit.Sts2.Core.Nodes.Screens.Shops.NMerchantInventory), "Initialize")]
            private static class PactShop
            {
                private static void Postfix(MegaCrit.Sts2.Core.Nodes.Screens.Shops.NMerchantInventory __instance,
                    MegaCrit.Sts2.Core.Entities.Merchant.MerchantInventory inventory)
                {
                    var player = inventory.Player;
                    if (inventory.IsBlitzShop || player.RunState.CurrentRoom is not MerchantRoom ||
                        player.RunState.Players.Count != 1 || player.GetRelic<{{model}}>() is not {} relic) return;
                    if (relic.PactLockedFloor == player.RunState.TotalFloor) return;
                    var button = new Godot.Button
                    {
                        Name = "{{model}}_Refresh", Text = "盟约信物 · 刷新商品（1 次）",
                        TooltipText = "免费刷新卡牌、遗物和药水。购买后不可使用。",
                        AnchorLeft = .5f, AnchorRight = .5f, OffsetLeft = -166, OffsetRight = 166,
                        OffsetTop = 8, OffsetBottom = 62
                    };
                    button.AddThemeFontSizeOverride("font_size", 23);
                    __instance.GetNode<Godot.Control>("%SlotsContainer").AddChild(button);
                    foreach (var item in inventory.AllEntries)
                        item.PurchaseCompleted += (_, _) => button.Visible = false;
                    button.Pressed += () =>
                    {
                        if (!__instance.IsOpen || !relic.RefreshStock(inventory)) return;
                        button.Visible = false;
                        // Purchase animations cache models separately from the visible icons.
                        foreach (var slot in __instance.GetAllSlots())
                        {
                            if (slot.Entry is MegaCrit.Sts2.Core.Entities.Merchant.MerchantRelicEntry reward)
                                AccessTools.Field(slot.GetType(), "_relic").SetValue(slot, reward.Model);
                            else if (slot.Entry is MegaCrit.Sts2.Core.Entities.Merchant.MerchantPotionEntry potion)
                                AccessTools.Field(slot.GetType(), "_potion").SetValue(slot, potion.Model);
                        }
                    };
                }
            }
            """,

        "星空球"=>$$"""
            [SavedProperty] public int StarRevealedAct { get; set; }
            private int localRevealedAct;
            private int RevealedAct => Owner.RunState.Players.Count == 1 ? StarRevealedAct : localRevealedAct;
            private static IReadOnlyList<CardModel>? DrawOrder(CardPile pile) =>
                pile.Type == PileType.Draw && pile.Cards.FirstOrDefault()?.Owner.GetRelic<{{model}}>() != null ? pile.Cards : null;

            private EncounterModel? RevealElite()
            {
                var run = Owner.RunState;
                int act = run.CurrentActIndex + 1;
                if (RevealedAct == act || run.Act.GetRoomsDebug().eliteEncounters.FirstOrDefault() is not {} first) return null;
                if (run.Players.Count == 1) StarRevealedAct = act;
                else localRevealedAct = act;
                Flash();
                return first;
            }

            [HarmonyPatch(typeof(MegaCrit.Sts2.Core.Nodes.Screens.NCardPileScreen), "OnPileContentsChanged")]
            private static class StarDrawOrder
            {
                private static bool Prefix(MegaCrit.Sts2.Core.Nodes.Screens.NCardPileScreen __instance)
                {
                    if (DrawOrder(__instance.Pile) is not {} cards) return true;
                    __instance.GetNode<Godot.RichTextLabel>("%BottomLabel").Text = "[center]星空球 · 按抽取顺序排列，左上角为下一张牌";
                    __instance.GetNode<MegaCrit.Sts2.Core.Nodes.Cards.NCardGrid>("CardGrid").SetCards(cards,
                        PileType.Draw, [MegaCrit.Sts2.Core.Nodes.Screens.CardLibrary.SortingOrders.Ascending]);
                    return false;
                }
            }

            [HarmonyPatch(typeof(MegaCrit.Sts2.Core.Nodes.Screens.Map.NMapScreen), "Open")]
            {{StarMap(model)}}
            """,

        "紧急逃生协议"=>$$"""
            [SavedProperty] public bool EscapeArrivalDue { get; set; }
            private MegaCrit.Sts2.Core.Map.MapPoint? destination;
            private static int Priority(MegaCrit.Sts2.Core.Map.MapPoint point) => point.PointType switch
            {
                MegaCrit.Sts2.Core.Map.MapPointType.Shop => 0,
                MegaCrit.Sts2.Core.Map.MapPointType.Unknown => 1,
                MegaCrit.Sts2.Core.Map.MapPointType.Monster => 2,
                MegaCrit.Sts2.Core.Map.MapPointType.Elite => 3,
                MegaCrit.Sts2.Core.Map.MapPointType.RestSite => 4,
                _ => -1
            };
            private static MegaCrit.Sts2.Core.Map.MapPoint? FindShop(IEnumerable<MegaCrit.Sts2.Core.Map.MapPoint> points,
                MegaCrit.Sts2.Core.Map.MapCoord from, IReadOnlyList<MegaCrit.Sts2.Core.Map.MapCoord> visited) =>
                points.Where(p => p.coord.row >= from.row && !visited.Contains(p.coord) && Priority(p) >= 0)
                    .OrderBy(Priority).ThenBy(p => p.coord.row).ThenBy(p => Math.Abs(p.coord.col - from.col))
                    .ThenBy(p => p.coord.col).FirstOrDefault();

            public override bool ShouldDieLate(Creature creature)
            {
                var run = Owner.RunState;
                if (creature != Owner.Creature || run.CurrentRoom is not CombatRoom { RoomType: not RoomType.Boss } ||
                    !MegaCrit.Sts2.Core.Combat.CombatManager.Instance.IsInProgress || run.CurrentMapCoord is not {} from ||
                    run.Players.Any(p => p.Creature.IsAlive)) return true;
                return FindShop(run.Map.GetAllMapPoints(), from, run.VisitedMapCoords) == null;
            }

            public override async Task AfterPreventingDeath(Creature creature)
            {
                await CreatureCmd.SetCurrentHp(creature, 1);
                if (destination != null) return;
                var run = Owner.RunState;
                destination = FindShop(run.Map.GetAllMapPoints(), run.CurrentMapCoord!.Value, run.VisitedMapCoords);
                Flash();
                // Let the engine drain the current action and fire CombatEnded, not CombatWon.
                MegaCrit.Sts2.Core.Combat.CombatManager.Instance.LoseCombat();
            }

            [HarmonyPatch]
            private static class EscapeAtSafePoint
            {
                private static System.Reflection.MethodBase TargetMethod() =>
                    typeof(MegaCrit.Sts2.Core.Combat.CombatManager).GetMethod("CheckWinCondition",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;

                private static void Postfix(object __0, object? ____turnState, ref Task<bool> __result)
                {
                    if (!ReferenceEquals(__0, ____turnState) || !__result.IsCompletedSuccessfully || !__result.Result) return;
                    var combat = (MegaCrit.Sts2.Core.Combat.CombatState)AccessTools.Property(__0.GetType(), "State").GetValue(__0)!;
                    foreach (var player in combat.Players)
                    {
                        var relic = player.GetRelic<{{model}}>();
                        if (relic?.destination is not {} target) continue;
                        relic.destination = null;
                        __result = relic.Travel(combat, target);
                        return;
                    }
                }
            }

            private async Task<bool> Travel(MegaCrit.Sts2.Core.Combat.CombatState combat, MegaCrit.Sts2.Core.Map.MapPoint target)
            {
                var manager = RunManager.Instance;
                var run = combat.RunState;
                await manager.FadeOut();
                foreach (var player in combat.Players) await player.ReviveBeforeCombatEnd();
                await MegaCrit.Sts2.Core.Hooks.Hook.AfterCombatEnd(run, combat, (CombatRoom)run.CurrentRoom!);
                foreach (var player in combat.Players) player.AfterCombatEnd();
                foreach (var runModel in combat.RunModels) runModel.OnCombatFinished();
                if (PrepareArrival(target)) manager.InvokeMapChanged(clearDrawings: false);
                await manager.EnterMapCoord(target.coord);
                MegaCrit.Sts2.Core.Nodes.Screens.Map.NMapScreen.Instance?.InitMarker(target.coord);
                await manager.FadeIn();
                return true;
            }

            private bool PrepareArrival(MegaCrit.Sts2.Core.Map.MapPoint target)
            {
                // EnterMapCoord saves *before* entering the room. A reload must still pay this one arrival.
                EscapeArrivalDue = true;
                if (target.PointType == MegaCrit.Sts2.Core.Map.MapPointType.Shop) return false;
                target.PointType = MegaCrit.Sts2.Core.Map.MapPointType.Shop;
                return true;
            }

            public override async Task AfterRoomEntered(AbstractRoom room)
            {
                if (!EscapeArrivalDue || room is not MerchantRoom) return;
                EscapeArrivalDue = false;
                await PlayerCmd.GainGold(100m, Owner);
                await CreatureCmd.Heal(Owner.Creature, 15m);
            }
            """,
        _=>null
    };
}
