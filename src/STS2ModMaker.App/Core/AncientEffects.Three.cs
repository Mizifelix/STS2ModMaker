namespace Maker.Core;

static partial class AncientEffects
{
    static string? Third(Project p,Item relic,string model,string name)=>name switch
    {
        "不稳定传送门"=>Portal(model),
        "精确核打击"=>StrikeMap(model),
        "天道经"=>Heaven(p,relic,model),
        "海神三叉戟"=>Trident,
        _=>null
    };

    static string Portal(string model)=>$$"""
        public override async Task AfterPlayerTurnStartEarly(PlayerChoiceContext context, Player player)
        {
            if (player != Owner || player.PlayerCombatState!.TurnNumber != 1) return;
            Flash();
            var run = Owner.RunState;
            if (run.CurrentRoom?.RoomType is RoomType.Monster or RoomType.Elite)
            {
                // A linked enemy mirrors HP changes immediately. Freeze every target before changing any HP.
                var targets = Owner.Creature.CombatState!.Enemies.Where(e => e.IsAlive)
                    .Select(e => (Enemy:e, Hp:Math.Max(1m, Math.Floor(e.CurrentHp * 0.8m)))).ToArray();
                foreach (var target in targets)
                    if (target.Enemy.CurrentHp != target.Hp) await CreatureCmd.SetCurrentHp(target.Enemy, target.Hp);
            }
            var pool = Owner.Character.CardPool.GetUnlockedCards(Owner.UnlockState, run.CardMultiplayerConstraint);
            foreach (var type in new[] { CardType.Attack, CardType.Power, CardType.Skill })
            {
                var cards = CardFactory.GetDistinctForCombat(Owner, pool.Where(c => c.Type == type), 1,
                    run.Rng.CombatCardGeneration);
                foreach (var card in cards)
                {
                    CardCmd.ApplyKeyword(card, CardKeyword.Retain);
                    await CardPileCmd.AddGeneratedCardToCombat(card, PileType.Hand, Owner);
                }
            }
        }

        [HarmonyPatch(typeof(MegaCrit.Sts2.Core.Map.MapTravel), "GetTravelablePointsFrom")]
        private static class RandomRoute
        {
            [HarmonyPostfix]
            private static void Postfix(MegaCrit.Sts2.Core.Runs.IRunState runState,
                MegaCrit.Sts2.Core.Map.MapPoint currentPoint, ref IEnumerable<MegaCrit.Sts2.Core.Map.MapPoint> __result)
            {
                var relic = runState.Players.Select(p => p.GetRelic<{{model}}>())
                    .FirstOrDefault(r => r != null && !r.IsMelted);
                if (relic == null || currentPoint.PointType == MegaCrit.Sts2.Core.Map.MapPointType.Boss) return;
                var next = runState.Map.GetPointsInRow(currentPoint.coord.row + 1).OrderBy(p => p.coord.col).ToArray();
                if (next.Length == 0) return;
                // One stable roll per location; opening the map cannot consume RNG or reroll the route.
                ulong location = (ulong)((runState.CurrentActIndex + 1) * 65536 + currentPoint.coord.row * 256 + currentPoint.coord.col);
                var rng = new MegaCrit.Sts2.Core.Random.Rng(relic.Owner, relic.Id, location);
                __result = [next[rng.NextInt(next.Length)]];
            }
        }
        """;

    static string StrikeMap(string model)=>$$"""
        [MegaCrit.Sts2.Core.Saves.Runs.SavedProperty] public int[] StrikeTargets { get; set; } = [];
        private int[]? localTargets;
        private int[] SelectedStrikes => localTargets ?? StrikeTargets;
        public override bool ShowCounter => true;
        public override int DisplayAmount => 3 - SelectedStrikes.Length;
        private int StrikeKey(MegaCrit.Sts2.Core.Map.MapCoord p)
            => (Owner.RunState.CurrentActIndex + 1) * 65536 + p.row * 256 + p.col;
        private void ToggleStrike(MegaCrit.Sts2.Core.Map.MapCoord coord)
        {
            if (coord.row <= (Owner.RunState.CurrentMapCoord?.row ?? -1)) return;
            var picks = SelectedStrikes.ToList();
            int target = StrikeKey(coord);
            if (!picks.Remove(target))
            {
                if (picks.Count >= 3) return;
                picks.Add(target);
            }
            if (MegaCrit.Sts2.Core.Runs.RunManager.Instance.IsSingleplayerOrFakeMultiplayer)
                StrikeTargets = picks.ToArray();
            else localTargets = picks.ToArray();
            InvokeDisplayAmountChanged();
        }

        // Apply one set of coordinates on every client before this room can start combat.
        public override async Task BeforeRoomEntered(AbstractRoom room)
        {
            var manager = MegaCrit.Sts2.Core.Runs.RunManager.Instance;
            if (manager.IsSingleplayerOrFakeMultiplayer) return;
            var sync = manager.PlayerChoiceSynchronizer;
            var id = sync.ReserveChoiceId(Owner);
            if (MegaCrit.Sts2.Core.Context.LocalContext.IsMe(Owner))
            {
                StrikeTargets = SelectedStrikes;
                localTargets = null;
                sync.SyncLocalChoice(Owner, id, MegaCrit.Sts2.Core.GameActions.PlayerChoiceResult.FromIndexes(StrikeTargets.ToList()));
            }
            else StrikeTargets = (await sync.WaitForRemoteChoice(Owner, id)).AsIndexes().ToArray();
            InvokeDisplayAmountChanged();
        }
        public override async Task BeforeCombatStartLate()
        {
            if (Owner.RunState.CurrentMapCoord is not { } p || !StrikeTargets.Contains(StrikeKey(p))) return;
            Flash();
            foreach (var enemy in Owner.Creature.CombatState!.Enemies.Where(e => e.IsAlive).ToArray())
                await CreatureCmd.SetCurrentHp(enemy, 1m);
        }

        [HarmonyPatch(typeof(MegaCrit.Sts2.Core.Nodes.Screens.Map.NMapScreen), "Open")]
        private static class TargetButtons
        {
            [HarmonyPostfix]
            private static void Postfix(MegaCrit.Sts2.Core.Nodes.Screens.Map.NMapScreen __instance,
                MegaCrit.Sts2.Core.Runs.RunState ____runState,
                Dictionary<MegaCrit.Sts2.Core.Map.MapCoord,MegaCrit.Sts2.Core.Nodes.Screens.Map.NMapPoint> ____mapPointDictionary)
            {
                var relic = MegaCrit.Sts2.Core.Context.LocalContext.GetMe(____runState)?.GetRelic<{{model}}>();
                var screen = __instance;
                var points = ____mapPointDictionary;
                var run = ____runState;
                Draw();
                void Draw()
                {
                    foreach (var (coord,node) in points)
                    {
                        const string key = "{{model}}_Target";
                        var button = node.GetNodeOrNull<Godot.Button>(key);
                        if (relic == null || relic.IsMelted || coord.row <= (run.CurrentMapCoord?.row ?? -1)
                            || node.Point.PointType is not (MegaCrit.Sts2.Core.Map.MapPointType.Monster
                                or MegaCrit.Sts2.Core.Map.MapPointType.Elite or MegaCrit.Sts2.Core.Map.MapPointType.Boss))
                        {
                            button?.Hide();
                            continue;
                        }
                        int target = relic.StrikeKey(coord);
                        if (button == null)
                        {
                            button = new Godot.Button {
                                Name = key, ZIndex = 4, MouseFilter = Godot.Control.MouseFilterEnum.Stop,
                                Position = node.PivotOffset + new Godot.Vector2(-35, 34),
                                CustomMinimumSize = new Godot.Vector2(70, 28)
                            };
                            button.AddThemeFontSizeOverride("font_size", 17);
                            node.AddChild(button);
                            button.Pressed += () => {
                                if (screen.IsTraveling) return;
                                relic.ToggleStrike(coord);
                                Draw();
                            };
                        }
                        bool marked = relic.SelectedStrikes.Contains(target);
                        button.Visible = marked || relic.DisplayAmount > 0;
                        button.Text = marked ? "已锁定" : "标记";
                        button.Modulate = marked ? new Godot.Color(1f, 0.52f, 0.42f) : Godot.Colors.White;
                        button.TooltipText = marked ? "精确核打击 · 抵达时所有敌人降至 1 生命。点击取消。" :
                            "精确核打击 · 剩余 " + relic.DisplayAmount + " 次。标记不会移动。";
                    }
                }
            }
        }
        """;

    static string? Heaven(Project p,Item relic,string model)
    {
        string id=relic.Id+"_Heaven";
        if(p.Items.Any(i=>i.Id.Equals(id,StringComparison.OrdinalIgnoreCase)))return null;
        p.Items.Add(new Item
        {
            Id=id,Kind="card",Zh="天人形态",En="Celestial Form",Pool="TokenCardPool",
            Rarity="Token",Type="Power",Cost=0,Target="Self",
            Desc="从下个回合起，每回合开始时获得 1 点能量。",
            DescEn="Starting next turn, gain 1 Energy at the start of each turn.",
            CustomExtraMembers="""
                public override int MaxUpgradeLevel => 0;
                public override bool CanBeGeneratedByModifiers => false;
                public override bool CanBeGeneratedInCombat => false;
                """,
            CustomPower=new()
            {
                Zh="天人形态",En="Celestial Form",Desc="你的回合开始时，获得 {Amount} 点能量。",
                DescEn="At the start of your turn, gain {Amount} Energy.",
                Members="""
                    public override async Task AfterEnergyReset(Player player)
                    {
                        if (player != Owner.Player) return;
                        Flash();
                        await PlayerCmd.GainEnergy(Amount, player);
                    }
                    """
            }
        });
        return $$"""
            public override decimal ModifyHandDraw(Player player, decimal count)
                => player == Owner ? Math.Max(0m, count - 1m) : count;
            public override async Task AfterPlayerTurnStartEarly(PlayerChoiceContext context, Player player)
            {
                if (player != Owner || player.PlayerCombatState!.TurnNumber != 1) return;
                Flash();
                await PlayerCmd.LoseEnergy(1m, Owner);
                var form = Owner.Creature.CombatState!.CreateCard<{{model}}_Heaven>(Owner);
                await CardCmd.AutoPlay(context, form, null);
            }
            """;
    }

    const string Trident="""
        private bool allyHurt;
        private Dictionary<CardModel,int> activeAttacks = [];
        public override Task BeforeCombatStart()
        {
            ModEntry.LastDrink.Remove(Owner);
            allyHurt = false;
            activeAttacks = [];
            return Task.CompletedTask;
        }
        public override Task AfterPlayerTurnStartEarly(PlayerChoiceContext context, Player player)
        {
            if (player == Owner) ModEntry.LastDrink.Remove(Owner);
            return Task.CompletedTask;
        }
        public override Task AfterPotionUsed(PotionModel potion, Creature? target)
        {
            if (potion.Owner == Owner) ModEntry.LastDrink.GetOrCreateValue(Owner);
            return Task.CompletedTask;
        }
        public override Task AfterPotionDiscarded(PotionModel potion)
        {
            if (potion.Owner == Owner) ModEntry.LastDrink.Remove(Owner);
            return Task.CompletedTask;
        }
        public override Task AfterDamageReceived(PlayerChoiceContext context, Creature target, DamageResult result,
            ValueProp props, Creature? dealer, CardModel? cardSource)
        {
            if (result.Receiver.Side == Owner.Creature.Side && result.UnblockedDamage > 0) allyHurt = true;
            return Task.CompletedTask;
        }
        private int Conditions(CardModel card) => (ModEntry.LastDrink.TryGetValue(Owner, out _) ? 1 : 0) + (allyHurt ? 1 : 0)
            + (Owner.PlayerCombatState!.Hand.Cards.Any(c => c != card && c.Type == CardType.Attack) ? 0 : 1);

        public override Task BeforeCardPlayed(CardPlay play)
        {
            if (play.Player != Owner) return Task.CompletedTask;
            if (play.Card.Type == CardType.Attack)
            {
                int n = Conditions(play.Card);
                activeAttacks[play.Card] = n;
                if (n > 0) Flash();
                if (n == 3) Announce();
            }
            ModEntry.LastDrink.Remove(Owner);
            return Task.CompletedTask;
        }
        public override Task AfterCardPlayedLate(PlayerChoiceContext context, CardPlay play)
        {
            if (play.Player == Owner) activeAttacks.Remove(play.Card);
            return Task.CompletedTask;
        }
        private int Bonus(CardModel? card, ValueProp props, Creature? dealer)
        {
            if (card?.Type != CardType.Attack || card.Owner != Owner || !props.IsPoweredAttack() ||
                (dealer != Owner.Creature && dealer != Owner.Osty)) return 0;
            if (activeAttacks.TryGetValue(card, out int value)) return value;
            return card.Pile?.Type == PileType.Hand ? Conditions(card) : 0;
        }
        public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
            Creature? dealer, CardModel? cardSource, CardPlay? cardPlay) => 2m * Bonus(cardSource, props, dealer);
        public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
            Creature? dealer, CardModel? cardSource, CardPlay? cardPlay) => Bonus(cardSource, props, dealer) == 3 ? 3m : 1m;

        private object? speaker;
        private void Announce()
        {
            const string line = "你已有取死之道";
            var bubble = MegaCrit.Sts2.Core.Nodes.Vfx.NSpeechBubbleVfx.Create(line, Owner.Creature, 2.5);
            if (bubble != null) Owner.Creature.GetVfxContainer()?.AddChild(bubble);
            if (Godot.ProjectSettings.GetSetting("audio/general/text_to_speech", false).AsBool())
            {
                var voices = Godot.DisplayServer.TtsGetVoicesForLanguage("zh");
                if (voices.Length > 0)
                {
                    Godot.DisplayServer.TtsSpeak(line, voices[0]);
                    return;
                }
            }
            if (OperatingSystem.IsWindows() && Type.GetTypeFromProgID("SAPI.SpVoice") is { } type)
            {
                try
                {
                    speaker ??= Activator.CreateInstance(type)!;
                    dynamic voice = speaker;
                    var tokens = voice.GetVoices("Language=804");
                    if (tokens.Count > 0)
                    {
                        voice.Voice = tokens.Item(0);
                        voice.Speak(line, 1);
                        return;
                    }
                }
                catch (System.Runtime.InteropServices.COMException error)
                {
                    Godot.GD.PushWarning("海神三叉戟 · 系统语音失败：" + error.Message);
                    return;
                }
            }
            Godot.GD.PushWarning("海神三叉戟 · 未找到本地中文语音，已显示台词。");
        }
        """;
}
