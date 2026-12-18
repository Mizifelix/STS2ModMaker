using System.Text;
namespace Maker.Core;

sealed partial class ModCodeGenerator
{
    string Potion(Item i,string art)
    {
        Require(i.Usage is "CombatOnly" or "AnyTime","仅支持主动药水：CombatOnly 或 AnyTime");
        Require(i.Target is "Self" or "AnyPlayer" or "AnyAlly" or "AnyEnemy" or "AllEnemies","请选择合法的药水目标。");
        bool targeted=i.Target is "AnyPlayer" or "AnyAlly" or "AnyEnemy";
        bool combat=i.Effects.Any(e=>e.Op is "draw" or "energy" or "damage" or "aoe" or "block" or "power" or "spawn");
        string small=art.Replace("/potions/large/","/atlases/potion_atlas.sprites/").Replace(".png",".tres");
        if(!game.Archive.Entries.ContainsKey(small[6..]))small=art;
        string outline=small.Replace("/potion_atlas.sprites/","/potion_outline_atlas.sprites/");
        return $$"""
            public sealed class {{Class(i)}} : PotionModel
            {
                public override MegaCrit.Sts2.Core.Entities.Potions.PotionRarity Rarity => MegaCrit.Sts2.Core.Entities.Potions.{{EnumValue("PotionRarity",i.Rarity)}};
                public override MegaCrit.Sts2.Core.Entities.Potions.PotionUsage Usage => MegaCrit.Sts2.Core.Entities.Potions.{{EnumValue("PotionUsage",i.Usage)}};
                public override TargetType TargetType => {{EnumValue("TargetType",i.Target)}};
                {{PotionCheck(i,combat && i.Usage=="AnyTime")}}
            {{Vars(i)}}
                protected override async Task OnUse(PlayerChoiceContext choiceContext, Creature? target)
                {
                    {{(targeted?"AssertValidForTargetedPotion(target);":"")}}
            {{Effects(i,i.Effects)}}
                }
            }

            [HarmonyPatch]
            internal static class Image_{{Class(i)}}
            {
                static IEnumerable<System.Reflection.MethodBase> TargetMethods()
                {
                    foreach (var key in new[]{"PackedImagePath","LargeImagePath","PackedOutlinePath"})
                        yield return AccessTools.PropertyGetter(typeof(PotionModel),key);
                }
                static bool Prefix(PotionModel __instance, System.Reflection.MethodBase __originalMethod, ref string __result)
                {
                    if (__instance is not {{Class(i)}}) return true;
                    __result = __originalMethod.Name switch {
                        "get_LargeImagePath" => "{{art}}",
                        "get_PackedOutlinePath" => "{{outline}}",
                        _ => "{{small}}"
                    };
                    return false;
                }
            }
            """;
    }

    string Character(Item i,string art)
    {
        string name=Class(i),template=Ref("character",i.TemplateCharacter),slug=i.TemplateCharacter.ToLowerInvariant();
        string zh=i.Title.Length>0?i.Title:i.Zh,en=i.TitleEn.Length>0?i.TitleEn:i.En;
        Localize(i,".shortTitle",i.Zh,i.En);
        Localize(i,".title",zh,en);
        Localize(i,".titleObject",zh,en);
        Localize(i,".cardsModifierTitle",zh+"的卡牌",en+"'s cards");
        Localize(i,".cardsModifierDescription",i.Desc,i.DescEn);
        Localize(i,".pronounSubject","他们","they"); Localize(i,".pronounObject","他们","them");
        Localize(i,".pronounPossessive","他们的","theirs"); Localize(i,".possessiveAdjective","他们的","their");
        foreach(var k in new[]{"bestiaryQuote","eventDeathPrevention","goldMonologue","aromaPrinciple","banter.alive.endTurnPing","banter.dead.endTurnPing"})
            Localize(i,"."+k,i.Zh+"。",i.En+".");
        string deck=string.Join(", ",i.StartingDeck.Select(c=>$"ModelDb.Card<{Ref("card",c)}>()"));
        string relics=string.Join(", ",i.StartingRelics.Select(r=>$"ModelDb.Relic<{Ref("relic",r)}>()"));
        string color=i.PoolColor.TrimStart('#');
        string bg="res://scenes/screens/char_select/char_select_bg_"+slug+".tscn";
        Require(game.Archive.Entries.ContainsKey(bg[6..]) && game.Archive.Entries.ContainsKey("scenes/creature_visuals/"+slug+".tscn"),"模板缺少原版场景");
        var portrait=i.Motion?.Images.ContainsKey("portrait")==true?CharacterPath(i)+"portrait.ctex":art;
        if(i.Motion?.Images.ContainsKey("avatar")==true)art=CharacterPath(i)+"avatar.ctex";
        if(i.Png.Length>0 || i.Motion?.Images.ContainsKey("portrait")==true)
        {
            // Inherit the live background and its script; only add a non-interactive portrait layer.
            var path=p.Id+"/art/"+i.Id+"_select.tscn";
            files.Add(path,Encoding.UTF8.GetBytes($$"""
                [gd_scene load_steps=3 format=3]
                [ext_resource type="PackedScene" path="{{bg}}" id="1_scene"]
                [ext_resource type="Texture2D" path="{{portrait}}" id="2_portrait"]
                [node name="CharacterBackground" instance=ExtResource("1_scene")]
                [node name="CustomPortrait" type="TextureRect" parent="."]
                layout_mode = 1
                anchor_left = 0.35
                anchor_top = 0.04
                anchor_right = 0.92
                anchor_bottom = 0.83
                mouse_filter = 2
                texture = ExtResource("2_portrait")
                expand_mode = 1
                stretch_mode = 5
                """));
            bg="res://"+path;
        }
        return $$"""
            public sealed class {{name}} : CharacterModel
            {
                internal static CharacterModel Template => ModelDb.Character<{{template}}>();
                public override Godot.Color NameColor => new Godot.Color("{{color}}");
                public override MegaCrit.Sts2.Core.Entities.Characters.CharacterGender Gender => MegaCrit.Sts2.Core.Entities.Characters.CharacterGender.Neutral;
                protected override CharacterModel? UnlocksAfterRunAs => null;
                public override int StartingHp => {{i.StartingHp}};
                public override int StartingGold => {{i.StartingGold}};
                public override int MaxEnergy => {{i.MaxEnergy}};
                public override int BaseOrbSlotCount => {{i.BaseOrbSlots}};
                public override int BaseArrowSlotCount => Template.BaseArrowSlotCount;
                public override bool ShouldAlwaysShowStarCounter => Template.ShouldAlwaysShowStarCounter;
                public override CardPoolModel CardPool => ModelDb.CardPool<{{name}}CardPool>();
                public override RelicPoolModel RelicPool => ModelDb.RelicPool<{{name}}RelicPool>();
                public override PotionPoolModel PotionPool => ModelDb.PotionPool<{{name}}PotionPool>();
                public override IEnumerable<CardModel> StartingDeck => [{{deck}}];
                public override IReadOnlyList<RelicModel> StartingRelics => [{{relics}}];
                protected override string CharacterSelectIconPath => "{{art}}";
                protected override string CharacterSelectLockedIconPath => "{{art}}";
                protected override string IconPath => "res://scenes/ui/character_icons/{{slug}}_icon.tscn";
                protected override string MapMarkerPath => "res://images/packed/map/icons/map_marker_{{slug}}.png";
                protected override IEnumerable<string> ExtraAssetPaths => Template.AssetPaths;
                public override float AttackAnimDelay => Template.AttackAnimDelay;
                public override float CastAnimDelay => Template.CastAnimDelay;
                public override float PowerUpAnimDelay => Template.PowerUpAnimDelay;
                public override string CharacterSelectSfx => Template.CharacterSelectSfx;
                public override string CharacterTransitionSfx => Template.CharacterTransitionSfx;
                public override string DeathSfx => Template.DeathSfx;
                public override List<string> GetArchitectAttackVfx() => Template.GetArchitectAttackVfx();
                public override MegaCrit.Sts2.Core.Animation.CreatureAnimator GenerateAnimator(MegaCrit.Sts2.Core.Bindings.MegaSpine.MegaSprite controller, Creature creature)
                    => Template.GenerateAnimator(controller,creature);
            }

            public sealed class {{name}}CardPool : CardPoolModel
            {
                private static CardPoolModel BasePool => {{name}}.Template.CardPool;
                public override string Title => BasePool.Title;
                public override string EnergyColorName => BasePool.EnergyColorName;
                public override string CardFrameMaterialPath => BasePool.CardFrameMaterialPath;
                public override Godot.Color DeckEntryCardColor => new Godot.Color("{{color}}");
                public override Godot.Color EnergyOutlineColor => DeckEntryCardColor.Darkened(0.5f);
                public override bool IsColorless => false;
                protected override CardModel[] GenerateAllCards() => BasePool.AllCards.ToArray();
            }

            public sealed class {{name}}RelicPool : RelicPoolModel
            {
                public override string EnergyColorName => {{name}}.Template.RelicPool.EnergyColorName;
                protected override IEnumerable<RelicModel> GenerateAllRelics() => {{name}}.Template.RelicPool.AllRelics;
            }

            public sealed class {{name}}PotionPool : PotionPoolModel
            {
                public override string EnergyColorName => {{name}}.Template.PotionPool.EnergyColorName;
                protected override IEnumerable<PotionModel> GenerateAllPotions() => {{name}}.Template.PotionPool.AllPotions;
            }

            [HarmonyPatch]
            internal static class Paths_{{name}}
            {
                static IEnumerable<System.Reflection.MethodBase> TargetMethods()
                {
                    foreach (var key in new[]{"VisualsPath","TrailPath","IconTexturePath","IconOutlineTexturePath","EnergyCounterPath","MerchantAnimPath",
                        "RestSiteAnimPath","ArmPointingTexturePath","ArmRockTexturePath","ArmPaperTexturePath","ArmScissorsTexturePath",
                        "CharacterSelectBg","CharacterSelectTransitionPath","AttackSfx","CastSfx"})
                        yield return AccessTools.PropertyGetter(typeof(CharacterModel),key);
                }
                static bool Prefix(CharacterModel __instance, System.Reflection.MethodBase __originalMethod, ref string __result)
                {
                    if (__instance is not {{name}}) return true;
                    __result = __originalMethod.Name switch {
                        "get_CharacterSelectBg" => "{{bg}}",
                        "get_IconTexturePath" => "{{art}}",
                        _ => (string)__originalMethod.Invoke({{name}}.Template,null)!
                    };
                    return false;
                }
            }
            """;
    }

    void AppendRoster(StringBuilder entry)
    {
        var heroes=p.Items.Where(i=>i.Kind=="character").Select(i=>"ModelDb.Character<"+Class(i)+">()").ToArray();
        if(heroes.Length==0)return;
        entry.AppendLine($$"""

            [HarmonyPatch(typeof(ModelDb), nameof(ModelDb.AllCharacters), MethodType.Getter)]
            internal static class AddCharacters
            {
                static void Postfix(ref IEnumerable<CharacterModel> __result)
                {
                    __result = __result.Concat(new CharacterModel[]{ {{string.Join(", ",heroes)}} }).Distinct();
                }
            }
            """);
    }
}
