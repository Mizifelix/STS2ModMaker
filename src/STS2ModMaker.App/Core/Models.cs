using System.Text.Json.Serialization;
namespace Maker.Core;

sealed record ArtFit(string Mode="cover",string Focus="center",double Scale=100,double X=0,double Y=0)
{
    public static void Check(ArtFit? fit)
    {
        if(fit is not {Mode:"cover" or "contain",Focus:"center" or "top" or "bottom",
            Scale:>=25 and <=300,X:>=-100 and <=100,Y:>=-100 and <=100})
            throw new ArgumentException("画幅设置无效：缩放范围 25–300%，横纵偏移范围 ±100%。");
    }
}

sealed class AncientScene
{
    public ArtFit BackgroundFit { get; set; } = new();
    public ArtFit PortraitFit { get; set; } = new();
    public ArtFit AvatarFit { get; set; } = new();
    public ArtFit DialogueBoxFit { get; set; } = new();
    public int Act { get; set; }
    public string Name { get; set; } = "";
    public string Background { get; set; } = "";
    public string Portrait { get; set; } = "";
    public bool ReplaceOriginal { get; set; } = true;
    public string Subtitle { get; set; } = "";
    public string Avatar { get; set; } = "";
    public bool ShowAvatar { get; set; }
    public string DialogueBox { get; set; } = "";
    public string BoxColor { get; set; } = "#264653";
    public string TextColor { get; set; } = "#FFFFFF";
    public int BoxOpacity { get; set; } = 100;
    // Displacement is relative to the stage, not the dialogue texture's crop.
    public double BoxX { get; set; }
    public double BoxY { get; set; }
    public double BoxScale { get; set; } = 100;
    public int BoxWidth { get; set; } = 680;
    public int BoxHeight { get; set; } = 76;
    public int TextPadX { get; set; } = 26;
    public int TextPadY { get; set; } = 14;
    public int FontSize { get; set; } = 24;
    public int AvatarSize { get; set; } = 76;
    public int AvatarGap { get; set; } = 12;
    public double AvatarX { get; set; }
    public double AvatarY { get; set; }
    public bool ShowTitle { get; set; } = true;
    public double TitleX { get; set; }
    public double TitleY { get; set; }
    public double TitleScale { get; set; } = 100;
    public string Dialogue { get; set; } = "";
    public string Farewell { get; set; } = "";
    public string Voice { get; set; } = "";
    public string FarewellVoice { get; set; } = "";
    public int Volume { get; set; } = 100;
    public SceneTrack PortraitMotion { get; set; } = new();
    public SceneTrack BackgroundMotion { get; set; } = new();
}

sealed class SceneTrack
{
    public double Duration { get; set; } = 4;
    public bool Loop { get; set; } = true;
    public List<SceneKey> Frames { get; set; } = [];
}

sealed class SceneKey
{
    // Time is % of track duration; displacement is % of the stage, not the texture.
    public double Time { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Scale { get; set; } = 100;
    public double Angle { get; set; }
    public double Opacity { get; set; } = 100;
    public string Ease { get; set; } = "smooth";
}

sealed class Project
{
    public List<string> HiddenAncientTemplates { get; set; } = [];
    public List<AncientScene> AncientScenes { get; set; } = [];
    public string Id { get; set; } = "NewMod";
    public string Name { get; set; } = "未命名模组";
    public string Author { get; set; } = "";
    public string Version { get; set; } = "1.0.0";
    public string Description { get; set; } = "";
    public bool AffectsGameplay { get; set; } = true;
    public string MinGameVersion { get; set; } = "0.115.0";
    public string Dependencies { get; set; } = "";
    public List<Item> Items { get; set; } = [];
    public List<ProjectPower> Powers { get; set; } = [];
    public Dictionary<string,string> Framework { get; set; } = [];
}

abstract class Logic
{
    public string PreConditionSummary { get; set; } = "";
    public string PreConditionMode { get; set; } = "none";
    public string PreConditionExpr { get; set; } = "";
    public string PreCode { get; set; } = "";
    public string PostConditionSummary { get; set; } = "";
    public string PostCode { get; set; } = "";

    internal bool HasCode => PreConditionMode!="none" || PreCode.Length>0 || PostCode.Length>0;
    internal bool HasCondition => PreConditionMode!="none" && !string.IsNullOrWhiteSpace(PreConditionExpr);
}

sealed class Item : Logic
{
    public string Kind { get; set; } = "";
    public string Id { get; set; } = "";
    public string Zh { get; set; } = "";
    public string En { get; set; } = "";
    public string Desc { get; set; } = "";
    public string DescEn { get; set; } = "";
    public string Flavor { get; set; } = "";
    public string FlavorEn { get; set; } = "";
    public string Pool { get; set; } = "";
    public string Usage { get; set; } = "CombatOnly";
    public string CustomOnUseCode { get; set; } = "";
    public string Title { get; set; } = "";
    public string TitleEn { get; set; } = "";
    public int StartingHp { get; set; } = 80;
    public int StartingGold { get; set; } = 99;
    public int MaxEnergy { get; set; } = 3;
    public int BaseOrbSlots { get; set; }
    public string TemplateCharacter { get; set; } = "Ironclad";
    public string PoolColor { get; set; } = "#CE775B";
    public List<string> StartingDeck { get; set; } = [];
    public List<string> StartingRelics { get; set; } = [];
    public string Rarity { get; set; } = "Common";
    public string Type { get; set; } = "Attack";
    public string Target { get; set; } = "AnyEnemy";
    public int Cost { get; set; } = 1;
    public int CostUp { get; set; }
    public List<string> Keywords { get; set; } = [];
    public List<VarDef> Vars { get; set; } = [];
    public List<Effect> Effects { get; set; } = [];
    public string Art { get; set; } = "";
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public CharacterMotion? Motion { get; set; }
    public ArtFit ArtFit { get; set; } = new();
    public string Png { get; set; } = "";
    // The desktop format has one PNG field. Normalize the earlier kind-specific spellings on import.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? CustomArtBase64 { get=>null; set { if(Png.Length==0 && value!=null) Png=value; } }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? CustomIconBase64 { get=>null; set=>CustomArtBase64=value; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? CustomImageBase64 { get=>null; set=>CustomArtBase64=value; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public AttachedPower? CustomPower { get; set; }
    public string CustomUsings { get; set; } = "";
    public string CustomExtraMembers { get; set; } = "";
    public string CustomOnPlayCode { get; set; } = "";
    public string CustomOnUpgradeCode { get; set; } = "";
    public string CustomHookCode { get; set; } = "";
    public string CustomGenerateMonstersCode { get; set; } = "";
    public string Hook { get; set; } = "BeforeCombatStart";
    public bool Counter { get; set; }
    public List<string> Acts { get; set; } = ["Overgrowth"];
    public bool IsShared { get; set; }
    public EventSpawnRule Spawn { get; set; } = new();
    public string AfterStartCode { get; set; } = "";
    public List<Page> Pages { get; set; } = [];
    public int HpMin { get; set; } = 24;
    public int HpMax { get; set; } = 28;
    public string Pattern { get; set; } = "cycle";
    public List<Move> Moves { get; set; } = [];
    public string Room { get; set; } = "Monster";
    public List<string> Team { get; set; } = [];
    public string Source { get; set; } = "";
    public string Notes { get; set; } = "";
}

sealed class VarDef
{
    public string Name { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal Up { get; set; }
}

// Shared definition; only an attached power has an automatic application policy.
abstract class PowerData
{
    public string Zh { get; set; } = "";
    public string En { get; set; } = "";
    public string Desc { get; set; } = "";
    public string DescEn { get; set; } = "";
    public string Type { get; set; } = "Buff";
    public string StackType { get; set; } = "Counter";
    public bool Instanced { get; set; }
    public string Members { get; set; } = "";
}

sealed class ProjectPower : PowerData
{
    public string Id { get; set; } = "";
}

sealed class AttachedPower : PowerData
{
    public int Amount { get; set; } = 1;
    public int AmountUp { get; set; }
    public bool AutoApply { get; set; } = true;
}

sealed class Effect
{
    public string Op { get; set; } = "damage";
    public string Var { get; set; } = "";
    public int Amount { get; set; } = 6;
    public int Up { get; set; }
    public string Ref { get; set; } = "";
    public string Aim { get; set; } = "self";
    public string Code { get; set; } = "";
}

sealed class EventSpawnRule
{
    public string Summary { get; set; } = "";
    public int MinFloor { get; set; }
    public int MaxFloor { get; set; }
    public int MinGold { get; set; }
    public int MaxGold { get; set; }
    public int MinHpPct { get; set; }
    public int MaxHpPct { get; set; }
    public string RequireRelic { get; set; } = "";
    public string ForbidRelic { get; set; } = "";
    public string RequireCard { get; set; } = "";
    public bool RequireUpgradable { get; set; }
    public bool RequireRemovable { get; set; }
    public string RequireCharacter { get; set; } = "";
    public bool RequirePotionSlot { get; set; }
    public bool RequireHasPotion { get; set; }
    public string Expr { get; set; } = "";
}

sealed class Page
{
    public string Text { get; set; } = "";
    public string English { get; set; } = "";
    public List<Choice> Choices { get; set; } = [];
}
sealed class Choice : Logic
{
    public string CustomCode { get; set; } = "";
    public string Zh { get; set; } = "离开";
    public string En { get; set; } = "Leave";
    public string Text { get; set; } = "";
    public string English { get; set; } = "";
    public int NeedGold { get; set; }
    public int NeedHp { get; set; }
    public int MinHpPct { get; set; }
    public int MaxHpPct { get; set; }
    public string NeedRelic { get; set; } = "";
    public string ForbidRelic { get; set; } = "";
    public string NeedCard { get; set; } = "";
    public bool NeedUpgradable { get; set; }
    public bool NeedRemovable { get; set; }
    public string NeedCharacter { get; set; } = "";
    public bool NeedPotionSlot { get; set; }
    public bool NeedHasPotion { get; set; }
    public string NeedExpr { get; set; } = "";
    public string FailMode { get; set; } = "lock";
    public string LockedZh { get; set; } = "";
    public string LockedEn { get; set; } = "";
    public int Next { get; set; } = -1;
    public List<Effect> Effects { get; set; } = [];
}
sealed class Move : Logic
{
    public string CustomCode { get; set; } = "";
    public string Zh { get; set; } = "突袭";
    public string En { get; set; } = "Rush";
    public int Damage { get; set; } = 5;
    public int Hits { get; set; } = 1;
    public int Block { get; set; }
    public string Buff { get; set; } = "";
    public int BuffAmount { get; set; } = 1;
    public string Debuff { get; set; } = "";
    public int DebuffAmount { get; set; } = 1;
    public int Weight { get; set; } = 1;
}
static class Defaults
{
    public static Project Showcase()
    {
        var sample=Sample();
        sample.Items.Add(new(){Kind="potion",Id="Stardew",Zh="液态星辉",En="Liquid Starlight",Pool="SharedPotionPool",
            Rarity="Rare",Target="AnyPlayer",Art="images/potions/large/energy_potion.png",
            Vars=[new(){Name="Radiance",Amount=2}],Effects=[new(){Op="energy",Var="Radiance",Amount=2},new(){Op="draw",Amount=3}],
            Desc="获得 {Radiance:diff()} 点能量，抽 {Cards:diff()} 张牌。",DescEn="Gain {Radiance} energy. Draw {Cards} cards."});
        sample.Items.Add(new(){Kind="character",Id="Keeper",Zh="守灯人",En="Lightkeeper",Title="雾海守灯人",TitleEn="Keeper of the Beacon",
            Desc="手持星芒斩，在雾海中守护最后的灯火。",DescEn="A lone keeper, lighting the fog with Starlit Arc.",
            StartingHp=74,StartingGold=108,PoolColor="#56CDB5",TemplateCharacter="Silent",
            Art="images/packed/character_select/char_select_silent.png",
            StartingDeck=[..Enumerable.Repeat("StrikeSilent",4),..Enumerable.Repeat("DefendSilent",4),"@Beacon","Neutralize"],
            StartingRelics=["@Chime"]});
        return sample;
    }

    public static Project Sample() => new()
    {
        Id="StarterShowcaseMod",Name="暮光航标",Author="尖塔工坊",Description="循着风中铜铃，探访一座沉入云海的灯塔。",
        Items = [
            new() {Kind="card",Id="Beacon",Zh="星芒斩",En="Starlit Arc", Pool="IroncladCardPool", Rarity="Uncommon",
                Desc="造成 {Damage:diff()} 点伤害。\n获得 {Block:diff()} 点格挡。",DescEn="Deal {Damage:diff()} damage.\nGain {Block:diff()} Block.",
                Png=Artwork.Card,Effects=[new(){Amount=8,Up=3},new(){Op="block",Amount=4,Up=1}]},
            new() {Kind="relic",Id="Chime",Zh="雾海风铃",En="Fog Chime",Pool="SharedRelicPool",Counter=true,
                Desc="战斗开始时，获得 {Block:diff()} 点格挡。",DescEn="At the start of combat, gain {Block:diff()} Block.",
                Flavor="风先于光抵达。",FlavorEn="The wind arrives before the light.",Png=Artwork.Relic,Effects=[new(){Op="block",Amount=7}]},
            new() {Kind="event",Id="OldPier",Zh="遗落的栈桥", En="Forgotten Pier",Png=Artwork.Card,
                Pages=[
                    new(){Text="你在雾里的旧栈桥上发现了一只铜匣。",English="You find a brass case at the end of a misty pier.",
                        Choices=[
                            new(){Zh="打开铜匣",En="Open the case",Text="获得 25 金币。",English="Gain 25 gold.",Next=1,Effects=[new(){Op="gold",Amount=25}]},
                            new(){Zh="向灯塔祈愿",En="Make a wish",Text="支付 15 金币，回复 8 生命。",English="Pay 15 gold to heal 8 HP.",NeedGold=15,Next=2,Effects=[new(){Op="loseGold",Amount=15},new(){Op="heal",Amount=8}]}]},
                    new(){Text="海风吹走了铜锈，露出一点金光。",English="A fleck of gold gleams under the rust."},
                    new(){Text="塔顶的光短暂地照亮了你。",English="Warm light reaches you from the tower."}]},
            new() {Kind="monster",Id="Mistling",Zh="雾团",En="Mistling",Art="scenes/creature_visuals/leaf_slime_s.tscn",
                Moves=[new(){Zh="潮汐",En="Tide",Hits=2,Damage=3},new(){Zh="结晶",En="Crystallize",Damage=0,Block=5,Buff="StrengthPower"}]},
            new() {Kind="encounter",Id="NightWatch",Zh="海雾守望",En="Mist Watch",Team=["@Mistling"]}
        ]
    };
}
