namespace Maker.Core;

static partial class AncientEffects
{
    static string? CombatMechanic(string model,string name)=>name switch {
        "奥的火焰瓶"=>Clickable(model)+"\n"+FlameBottle(model),
        "灵魂锁链"=>Clickable(model)+"\n"+SoulChains(model),
        "寄生藤蔓"=>Vines(model),
        _=>null
    };

    static void AttachCombatPower(Item relic)
    {
        if(relic.Zh=="奥的火焰瓶")
            relic.CustomPower=new AttachedPower {
                Zh="日怒",En="Solar Wrath",Type="Debuff",AutoApply=false,
                Desc="每层使来自奥的火焰瓶的伤害增加 1 点。",
                DescEn="Each stack increases damage taken from the Flame Flask by 1."
            };
    }

    // The popup is local. Only an action from the game's normal play-phase queue changes combat.
    static string Clickable(string model)=>$$"""
        private int charges = 1;
        public override bool ShowCounter => true;
        public override int DisplayAmount => charges;
        private void SetCharges(int value)
        {
            charges = value;
            InvokeDisplayAmountChanged();
        }
        private bool CanActivate() => Owner.Creature.IsAlive && Owner.Creature.CombatState != null &&
            !MegaCrit.Sts2.Core.Combat.CombatManager.Instance.IsOverOrEnding &&
            RunManager.Instance.ActionQueueSynchronizer.CombatState ==
                MegaCrit.Sts2.Core.Entities.Multiplayer.ActionSynchronizerCombatState.PlayPhase &&
            !MegaCrit.Sts2.Core.Combat.CombatManager.Instance.IsPlayerReadyToEndTurn(Owner);

        [HarmonyPatch(typeof(MegaCrit.Sts2.Core.Nodes.Relics.NRelicInventory), "OnRelicClicked")]
        private static class ActivateRelic
        {
            [HarmonyPrefix]
            private static bool Prefix(MegaCrit.Sts2.Core.Nodes.Relics.NRelicInventory __instance, RelicModel model)
            {
                if (model is not {{model}} item || !MegaCrit.Sts2.Core.Context.LocalContext.IsMe(item.Owner) ||
                    !item.CanActivate()) return true;
                var state = item.Owner.Creature.CombatState!;
                int round = state.RoundNumber;
                var menu = new Godot.PopupMenu();
                __instance.AddChild(menu);
                var choices = item.Choices().ToList();
                foreach (var option in choices)
                {
                    int index = menu.ItemCount;
                    menu.AddItem(option.label, index);
                    if (item.charges == 0) menu.SetItemDisabled(index, true);
                }
                if (choices.Count == 0) menu.AddSeparator("当前没有可选目标");
                if (item.charges == 0) menu.AddSeparator("本次使用次数已耗尽");
                menu.AddItem("取消", choices.Count);
                menu.IdPressed += id =>
                {
                    if (id < 0 || id >= choices.Count || item.charges == 0 ||
                        state != item.Owner.Creature.CombatState || state.RoundNumber != round || !item.CanActivate()) return;
                    RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(
                        new Activate(item.Owner, choices[(int)id].key, (uint)round));
                };
                menu.PopupHide += menu.QueueFree;
                menu.Popup(new Godot.Rect2I((Godot.Vector2I)__instance.GetGlobalMousePosition(), Godot.Vector2I.One));
                return false;
            }
        }

        public struct {{model}}Input : INetAction
        {
            public uint Key;
            public uint Turn;
            public MegaCrit.Sts2.Core.GameActions.GameAction ToGameAction(Player player) => new Activate(player, Key, Turn);
            public void Serialize(MegaCrit.Sts2.Core.Multiplayer.Serialization.PacketWriter writer)
            {
                writer.WriteUInt(Key);
                writer.WriteUInt(Turn);
            }
            public void Deserialize(MegaCrit.Sts2.Core.Multiplayer.Serialization.PacketReader reader)
            {
                Key = reader.ReadUInt();
                Turn = reader.ReadUInt();
            }
        }
        private sealed class Activate(Player player, uint key, uint turn) : MegaCrit.Sts2.Core.GameActions.GameAction
        {
            public override ulong OwnerId => player.NetId;
            public override MegaCrit.Sts2.Core.Entities.Multiplayer.GameActionType ActionType =>
                MegaCrit.Sts2.Core.Entities.Multiplayer.GameActionType.CombatPlayPhaseOnly;
            public override INetAction ToNetAction() => new {{model}}Input { Key = key, Turn = turn };
            protected override Task ExecuteAction()
            {
                var relic = player.GetRelic<{{model}}>();
                if (relic == null || relic.charges < 1 || player.Creature.CombatState?.RoundNumber != turn ||
                    !relic.CanActivate()) return Task.CompletedTask;
                return relic.ActivateChoice(key);
            }
        }
        """;

    static string FlameBottle(string model)=>$$"""
        public override Task BeforeCombatStart()
        {
            SetCharges(1);
            return Task.CompletedTask;
        }
        public override Task AfterShuffle(PlayerChoiceContext choiceContext, Player shuffler)
        {
            if (shuffler == Owner && MegaCrit.Sts2.Core.Combat.CombatManager.Instance.IsInProgress)
                SetCharges(charges + 1);
            return Task.CompletedTask;
        }
        public override Task AfterCombatEnd(CombatRoom room)
        {
            SetCharges(1);
            return Task.CompletedTask;
        }
        private IEnumerable<(uint key, string label)> Choices()
        {
            foreach (var enemy in Owner.Creature.CombatState!.HittableEnemies)
            {
                int stacks = enemy.GetPowerAmount<{{model}}Power>();
                yield return (enemy.CombatId!.Value, $"{enemy.Name} · {enemy.CurrentHp} 生命 · 基础伤害 {20 + stacks} · 日怒 {stacks} → {stacks + 10}");
            }
        }
        private async Task ActivateChoice(uint key)
        {
            var enemy = Owner.Creature.CombatState!.HittableEnemies.FirstOrDefault(c => c.CombatId == key);
            if (enemy == null) return;
            ModEntry.LastDrink.Remove(Owner);
            SetCharges(charges - 1);
            Flash();
            var ctx = new BlockingPlayerChoiceContext();
            await CreatureCmd.Damage(ctx, enemy, 20m + enemy.GetPowerAmount<{{model}}Power>(), ValueProp.Unpowered, Owner.Creature);
            if (enemy.IsAlive) await PowerCmd.Apply<{{model}}Power>(ctx, enemy, 10m, Owner.Creature, null);
        }
        """;

    static string SoulChains(string model)=>$$"""
        // Only one pool per fight, even if several players have the relic.
        private bool alliesLinked = true;
        private bool enemiesLinked = true;
        private Dictionary<Creature, int> originalCaps = new();
        private static {{model}}? Chain(Creature creature) => creature.CombatState?.Players
            .Select(p => p.GetRelic<{{model}}>()).FirstOrDefault(r => r != null);
        private IEnumerable<(uint key, string label)> Choices()
        {
            var leader = Chain(Owner.Creature)!;
            var state = Owner.Creature.CombatState!;
            int block = state.Allies.Where(c => c.IsAlive).Sum(c => c.Block);
            int hp = leader.enemiesLinked ? leader.originalCaps.Keys.FirstOrDefault(c => c.IsAlive)?.CurrentHp ?? 0 :
                state.Enemies.Sum(c => c.CurrentHp);
            yield return (leader.alliesLinked ? 0u : 1u, (leader.alliesLinked ? "断开" : "连接") + $"我方格挡 · 合计 {block}");
            yield return (leader.enemiesLinked ? 2u : 3u, (leader.enemiesLinked ? "断开" : "连接") + $"敌方生命 · 合计 {hp}");
        }
        private async Task ActivateChoice(uint key)
        {
            var leader = Chain(Owner.Creature)!;
            if (!Choices().Any(c => c.key == key)) return;
            ModEntry.LastDrink.Remove(Owner);
            SetCharges(0);
            Flash();
            if (key < 2) leader.alliesLinked = key == 1;
            else
            {
                leader.enemiesLinked = key == 3;
                if (leader.enemiesLinked) leader.JoinEnemies();
                else await leader.SplitEnemies();
            }
        }
        public override Task BeforeCombatStartLate()
        {
            originalCaps = new();
            alliesLinked = enemiesLinked = true;
            SetCharges(1);
            if (Chain(Owner.Creature) == this) JoinEnemies();
            return Task.CompletedTask;
        }
        public override Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
        {
            if (player == Owner)
            {
                SetCharges(1);
                if (enemiesLinked && Chain(Owner.Creature) == this) JoinEnemies();
            }
            return Task.CompletedTask;
        }
        public override Task AfterCreatureAddedToCombat(Creature creature)
        {
            if (creature.IsEnemy && enemiesLinked && originalCaps.Count > 0 && Chain(creature) == this) JoinEnemies();
            return Task.CompletedTask;
        }
        public override Task AfterCombatEnd(CombatRoom room)
        {
            originalCaps.Clear();
            alliesLinked = enemiesLinked = false;
            SetCharges(1);
            return Task.CompletedTask;
        }

        // Each foe displays the same total. Join only new arrivals; never sum the displayed totals twice.
        private void JoinEnemies()
        {
            var enemies = Owner.Creature.CombatState!.Enemies.Where(c => c.IsAlive).ToList();
            int hp = originalCaps.Keys.FirstOrDefault(c => enemies.Contains(c))?.CurrentHp ?? 0;
            foreach (var old in originalCaps.Keys.Except(enemies).ToList()) originalCaps.Remove(old);
            foreach (var enemy in enemies)
                if (originalCaps.TryAdd(enemy, enemy.MaxHp)) hp += enemy.CurrentHp;
            int cap = originalCaps.Values.Sum();
            foreach (var enemy in enemies)
            {
                enemy.SetMaxHpInternal(cap);
                enemy.SetCurrentHpInternal(hp);
            }
        }

        // Divide the remaining integer HP without rounding the total up on each reconnection.
        private async Task SplitEnemies()
        {
            var enemies = originalCaps.Keys.Where(c => c.IsAlive && c.CombatState == Owner.Creature.CombatState).ToList();
            int hp = enemies.FirstOrDefault()?.CurrentHp ?? 0;
            int cap = enemies.Sum(c => originalCaps[c]);
            int count = enemies.Count;
            var fallen = new List<Creature>();
            foreach (var enemy in enemies)
            {
                int max = originalCaps[enemy];
                int minimum = Math.Max(hp > 0 ? 1 : 0, hp - (cap - max));
                int reserve = Math.Min(Math.Max(0, hp - minimum), count - 1);
                int share = Math.Clamp((int)((long)hp * max / cap), minimum, Math.Min(max, hp - reserve));
                enemy.SetMaxHpInternal(max);
                enemy.SetCurrentHpInternal(share);
                if (share == 0) fallen.Add(enemy);
                hp -= share;
                cap -= max;
                count--;
            }
            originalCaps.Clear();
            if (fallen.Count > 0) await CreatureCmd.Kill(fallen);
        }
        public override Task AfterCurrentHpChanged(Creature creature, decimal delta)
        {
            if (enemiesLinked && originalCaps.ContainsKey(creature) && creature.IsAlive)
                Mirror(creature);
            return Task.CompletedTask;
        }
        private void Mirror(Creature hit)
        {
            foreach (var other in originalCaps.Keys)
                if (other != hit && other.IsAlive) other.SetCurrentHpInternal(hit.CurrentHp);
        }
        [HarmonyPatch(typeof(CreatureCmd), "ApplyDamageResults")]
        private static class EnemyPool
        {
            [HarmonyPostfix]
            private static void Postfix(DamageResults results, ref Task __result)
            {
                var hit = results.original.Receiver;
                if (!hit.IsEnemy || results.original.UnblockedDamage == 0) return;
                var link = Chain(hit);
                if (link != null && link.enemiesLinked && link.originalCaps.ContainsKey(hit))
                    __result = link.WithSharedDamage(__result, hit);
            }
        }
        private async Task WithSharedDamage(Task applied, Creature hit)
        {
            await applied;
            if (hit.IsAlive)
            {
                Mirror(hit);
                return;
            }
            // A lethal hit empties the pool. Let native death hooks resolve independently on each enemy.
            var remaining = originalCaps.Keys.Where(c => c != hit && c.IsAlive).ToList();
            foreach (var (enemy, max) in originalCaps) enemy.SetMaxHpInternal(max);
            originalCaps.Clear();
            if (remaining.Count > 0) await CreatureCmd.Kill(remaining);
        }

        // Keep native block on its owners so expiry, retain-block and unlinking never duplicate it.
        [HarmonyPatch(typeof(Creature), nameof(Creature.DamageBlockInternal))]
        private static class AllyPool
        {
            [HarmonyPrefix]
            private static bool Prefix(Creature __instance, decimal amount, ValueProp props, bool dryRun, ref decimal __result)
            {
                if (__instance.IsEnemy || amount <= 0m || props.HasFlag(ValueProp.Unblockable) ||
                    Chain(__instance)?.alliesLinked != true) return true;
                decimal used = 0m;
                foreach (var ally in __instance.CombatState!.Allies.Where(c => c.IsAlive).OrderBy(c => c != __instance))
                {
                    decimal take = Math.Min(ally.Block, amount - used);
                    if (!dryRun && take >= 1m) ally.LoseBlockInternal((int)take);
                    used += take;
                    if (used >= amount) break;
                }
                __result = used;
                return false;
            }
        }
        """;

    static string Vines(string model)=>$$"""
        // Resolve the complete block calculation once. StretchPower records how much it contributed and
        // consumes the *old* stack in AfterCardPlayed, leaving newly converted stacks intact.
        [HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.GainBlock),
            new Type[] { typeof(Creature), typeof(decimal), typeof(ValueProp), typeof(CardPlay), typeof(bool) })]
        private static class ConvertBlock
        {
            [HarmonyPrefix]
            private static bool Prefix(Creature creature, decimal amount, ValueProp props, CardPlay? cardPlay,
                ref Task<decimal> __result)
            {
                if (creature.Player?.GetRelic<{{model}}>() is not { } vine ||
                    creature.IsDead || MegaCrit.Sts2.Core.Combat.CombatManager.Instance.IsOverOrEnding) return true;
                __result = vine.ConvertToStretch(amount, props, cardPlay);
                return false;
            }
        }
        private async Task<decimal> ConvertToStretch(decimal amount, ValueProp props, CardPlay? play)
        {
            var self = Owner.Creature;
            var combat = self.CombatState!;
            await MegaCrit.Sts2.Core.Hooks.Hook.BeforeBlockGained(combat, self, amount, props, play?.Card);
            decimal final = MegaCrit.Sts2.Core.Hooks.Hook.ModifyBlock(combat, self, amount, props, play?.Card, play, out var modifiers);
            await MegaCrit.Sts2.Core.Hooks.Hook.AfterModifyingBlockAmount(combat, final, play?.Card, play, modifiers);
            int stacks = (int)Math.Floor(final / 2m);
            if (stacks > 0)
            {
                Flash();
                await PowerCmd.Apply<StretchPower>(new BlockingPlayerChoiceContext(), self, stacks, self, play?.Card);
            }
            await MegaCrit.Sts2.Core.Hooks.Hook.AfterBlockGained(combat, self, 0m, props, play?.Card);
            return 0m;
        }

        // Split the holder's own incoming hits, not the entire enemy action (which can target several players).
        private sealed class Split(MegaCrit.Sts2.Core.Commands.Builders.AttackCommand attack)
        {
            internal readonly MegaCrit.Sts2.Core.Commands.Builders.AttackCommand Attack = attack;
            internal int Count = 1;
            internal decimal Total;
            internal decimal Pending;
            internal decimal Delivered;
            internal bool Hit;
        }
        private Split? incoming;
        public override Task BeforeAttack(MegaCrit.Sts2.Core.Commands.Builders.AttackCommand command)
        {
            if (command.Attacker?.IsEnemy == true) incoming = new Split(command);
            return Task.CompletedTask;
        }
        public override int ModifyAttackHitCount(MegaCrit.Sts2.Core.Commands.Builders.AttackCommand attack, int hitCount)
        {
            if (incoming?.Attack == attack) incoming.Count = hitCount;
            return hitCount;
        }
        [HarmonyPatch(typeof(MegaCrit.Sts2.Core.Hooks.Hook), nameof(MegaCrit.Sts2.Core.Hooks.Hook.ModifyDamage))]
        private static class SplitHit
        {
            [HarmonyPostfix]
            private static void Postfix(Creature? target, Creature? dealer, CardPreviewMode previewMode, ValueProp props,
                MegaCrit.Sts2.Core.Hooks.ModifyDamageHookType modifyDamageHookType, ref decimal __result)
            {
                if (previewMode != CardPreviewMode.None || dealer?.IsEnemy != true ||
                    target?.Player?.GetRelic<{{model}}>()?.incoming is not { } split ||
                    split.Attack.Attacker != dealer || props != split.Attack.DamageProps ||
                    modifyDamageHookType != MegaCrit.Sts2.Core.Hooks.ModifyDamageHookType.All) return;
                split.Pending = Math.Floor(Math.Max(0m, __result)) * 0.8m;
                __result = Math.Floor((split.Total + split.Pending) * split.Count / (split.Count + 1)) - split.Delivered;
            }
        }
        public override Task BeforeDamageReceived(PlayerChoiceContext ctx, Creature target, decimal amount,
            ValueProp props, Creature? dealer, CardModel? card)
        {
            if (target == Owner.Creature && incoming is { } split && dealer == split.Attack.Attacker && props == split.Attack.DamageProps)
            {
                split.Hit = true;
                split.Total += split.Pending;
                split.Pending = 0;
                split.Delivered += amount;
            }
            return Task.CompletedTask;
        }
        public override async Task AfterAttack(PlayerChoiceContext ctx, MegaCrit.Sts2.Core.Commands.Builders.AttackCommand command)
        {
            if (incoming is not { } split || split.Attack != command) return;
            incoming = null;
            if (!split.Hit || Owner.Creature.IsDead || command.Attacker?.IsAlive != true) return;
            decimal last = Math.Max(0, Math.Floor(split.Total) - split.Delivered);
            Flash();
            var results = await CreatureCmd.Damage(ctx, new Creature[] { Owner.Creature }, last, command.DamageProps,
                command.Attacker, null, null, MegaCrit.Sts2.Core.Hooks.ModifyDamageHookType.Cap);
            command.AddResultsInternal(results);
        }
        """;
}
