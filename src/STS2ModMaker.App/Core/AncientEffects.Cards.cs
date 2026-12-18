namespace Maker.Core;

static partial class AncientEffects
{
    static string? Shield(Project p,Item relic)
    {
        string id=relic.Id+"_Ward";
        if(p.Items.Any(i=>i.Id==id))return null;
        p.Items.Add(new Item {
            Kind="card",Id=id,Zh="暂避锋芒",En="Take Cover",Type="Skill",Target="Self",Pool="TokenCardPool",
            Rarity="Token",Cost=3,Keywords=["Innate","Retain","Exhaust"],
            Desc="获得 1 层无实体、1 层缓冲和 {Block:diff()} 点格挡。保留本回合的手牌。结束回合。",
            DescEn="Gain 1 Intangible, 1 Buffer and {Block:diff()} Block. Retain your hand this turn. End your turn.",
            Effects=[new(){Op="power",Ref="IntangiblePower",Amount=1},new(){Op="power",Ref="BufferPower",Amount=1},
                new(){Op="block",Amount=10},new(){Op="power",Ref="RetainHandPower",Amount=1}],
            CustomOnPlayCode="PlayerCmd.EndTurn(Owner, false);",CustomExtraMembers="public override int MaxUpgradeLevel => 0;"
        });
        relic.Effects.Add(new(){Op="card",Ref="@"+id,Amount=1});
        return "";
    }

    static string? Safe(Project p,Item relic)
    {
        string id=relic.Id+"_Vault";
        if(p.Items.Any(i=>i.Id==id))return null;
        p.Items.Add(new Item {
            Kind="card",Id=id,Zh="保险箱",En="Sealed Vault",Type="Status",Target="None",Pool="TokenCardPool",
            Rarity="Status",Cost=-1,Keywords=["Retain","Unplayable"],Desc="没有效果。",DescEn="No effect.",
            CustomExtraMembers="public override int MaxUpgradeLevel => 0;"
        });
        relic.Effects.Add(new(){Op="card",Ref="@"+id,Amount=1});
        return """
            [SavedProperty] public bool Opened { get; set; }
            public override bool IsUsedUp => Opened;
            public override async Task BeforeCardRemoved(CardModel card)
            {
                if (Opened || card.Owner != Owner || card.GetType().Name != GetType().Name + "_Vault") return;
                Opened = true;
                Flash();
                var pool = Owner.Character.CardPool.GetUnlockedCards(Owner.UnlockState, Owner.RunState.CardMultiplayerConstraint);
                var ancient = Owner.PlayerRng.Rewards.NextItem(pool.Where(c => c.Rarity == CardRarity.Ancient &&
                    !MegaCrit.Sts2.Core.Models.Relics.ArchaicTooth.TranscendenceCards.Contains(c)));
                if (ancient != null) await CardPileCmd.Add(Owner.RunState.CreateCard(ancient, Owner), PileType.Deck);
                await CardPileCmd.Add(Owner.RunState.CreateCard<Luminesce>(Owner), PileType.Deck);
                await CardPileCmd.Add(Owner.RunState.CreateCard<NeowsFury>(Owner), PileType.Deck);
                var first = Owner.Relics.FirstOrDefault(r => r.Rarity == RelicRarity.Starter);
                if (first == null) return;
                var next = ModelDb.Relic<MegaCrit.Sts2.Core.Models.Relics.TouchOfOrobas>().GetUpgradedStarterRelic(first);
                if (next is not MegaCrit.Sts2.Core.Models.Relics.Circlet) await RelicCmd.Replace(first, next.ToMutable());
            }
            """;
    }
}
