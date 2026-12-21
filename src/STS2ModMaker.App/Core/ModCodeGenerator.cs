using System.Globalization;
using System.Text;
using System.Security;
using static Maker.Core.Workspace;
namespace Maker.Core;

record Generated(Dictionary<string,string> Sources,Dictionary<string,byte[]> Files,string Manifest);
sealed partial class ModCodeGenerator(GameDecompiler game, Project p)
{
    readonly Dictionary<string,string> sources = new();
    readonly Dictionary<string,byte[]> files = new();
    readonly Dictionary<string,Dictionary<string,string>> tables = new();
    string Class(Item i) => Id(p.Id)+"_"+Id(i.Id);
    string Key(Item i) => GameDecompiler.Slug(Class(i));
    string Ref(string kind,string name)
    {
        if(!name.StartsWith('@'))return "global::"+game.Resolve(kind,name).Full;
        if(kind is "cardPool" or "relicPool" or "potionPool")return Ref("character",name)+char.ToUpperInvariant(kind[0])+kind[1..];
        if(kind=="power")return p.Id+"_"+name[1..]; // Already resolved to a registered power or an attached class.
        return Class(p.Items.SingleOrDefault(i=>i.Kind==kind && i.Id==name[1..])??throw new ArgumentException("缺少本地模型："+name));
    }
    const string PowerImports="using MegaCrit.Sts2.Core.Combat;\nusing MegaCrit.Sts2.Core.Combat.History.Entries;\nusing MegaCrit.Sts2.Core.Entities.Powers;\n";
    string EnumValue(string type,string value) => game.Models.Any(x=>x.Kind=="enum" && x.Name==type && x.Values.Contains(value))
        ? type+"."+value : throw new ArgumentException("无效枚举值："+type+"."+value);
    static void Require(bool valid,string message) { if(!valid) throw new ArgumentException(message); }
    string Header => """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading.Tasks;
        using HarmonyLib;
        using MegaCrit.Sts2.Core.Modding;
        using MegaCrit.Sts2.Core.Models;
        using MegaCrit.Sts2.Core.Commands;
        using MegaCrit.Sts2.Core.Entities.Cards;
        using MegaCrit.Sts2.Core.Entities.Relics;
        using MegaCrit.Sts2.Core.Entities.Creatures;
        using MegaCrit.Sts2.Core.Entities.Players;
        using MegaCrit.Sts2.Core.Events;
        using MegaCrit.Sts2.Core.Factories;
        using MegaCrit.Sts2.Core.CardSelection;
        using MegaCrit.Sts2.Core.Rooms;
        using MegaCrit.Sts2.Core.ValueProps;
        using MegaCrit.Sts2.Core.Localization.DynamicVars;
        using MegaCrit.Sts2.Core.GameActions.Multiplayer;
        using MegaCrit.Sts2.Core.MonsterMoves;
        using MegaCrit.Sts2.Core.MonsterMoves.Intents;
        using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
        """ + "\n\nnamespace Mod_"+p.Id+";\n\n";

    public Generated Generate(bool pack)
    {
        ProjectCompletion.Apply(p,game);
        string references = string.Join("\n",new[]{"sts2","GodotSharp","0Harmony"}.Select(n=>
            $"""    <Reference Include="{n}" HintPath="{SecurityElement.Escape(Path.Combine(Data,n+".dll"))}" Private="false" />"""));
        sources[p.Id+".csproj"] = $$"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net9.0</TargetFramework>
                <AssemblyName>{{p.Id}}</AssemblyName>
                <Nullable>enable</Nullable>
                <LangVersion>13</LangVersion>
                <NuGetAudit>false</NuGetAudit>
                <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
                <DebugType>none</DebugType>
              </PropertyGroup>
              <ItemGroup>
                <Compile Include="*.cs" />
            {{references}}
              </ItemGroup>
            </Project>
            """;
        var dependencies=p.Dependencies.Split([',','，','\n'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)
            .Select(d=>d.Split('@',2,StringSplitOptions.TrimEntries)).Select(d=>new{id=d[0],min_version=d.ElementAtOrDefault(1)}).ToArray();
        var manifest=Encode(new{id=p.Id,name=p.Name,author=p.Author,description=p.Description,version=p.Version,
            has_pck=true,has_dll=true,extra_dlls=Array.Empty<string>(),extra_pcks=Array.Empty<string>(),
            dependencies,affects_gameplay=p.AffectsGameplay,min_game_version=p.MinGameVersion});
        var entry=new StringBuilder(Header).AppendLine("[ModInitializer(nameof(Init))]\npublic static partial class ModEntry\n{\n    static partial void Configure();\n    public static void Init()\n    {");
        foreach(var i in p.Items)
        {
            if(AncientPlan.Pending(i))continue;
            string name=Class(i);
            if(i.Kind is "card" or "relic" or "potion")
                entry.AppendLine($"        ModHelper.AddModelToPool<{Ref(i.Kind+"Pool",i.Pool)}, {name}>();");
            if(i.Kind is "event" or "encounter") Require(i.Acts.Count>0,"至少选择一个章节");
            if(i.Kind!="character") Localize(i,"."+(i.Kind=="monster"?"name":"title"),i.Zh,i.En);
            if(i.Kind is "card" or "relic" or "potion" or "character") Localize(i,".description",i.Desc,i.DescEn);
            if(i.Kind=="relic") Localize(i,".flavor",i.Flavor,i.FlavorEn);
            if(pack && i.Png.Length!=0)
            {
                // The sidecar is the editable source. Game paths always point at the fitted CTEX.
                var image=ImageBytes(i.Png,i.Kind,i.Kind is "monster" or "encounter"?null:i.ArtFit);
                files.Add(p.Id+"/art/"+i.Id+".png",image.Raw);
                files.Add(p.Id+"/art/"+i.Id+".ctex",image.Ctex);
            }
            string art=ArtPath(i,pack);
            string code=i.Kind switch {
                "potion"=>Potion(i,art),"character"=>Character(i,art)+Motion(i,pack),
                "card"=>Card(i,art),"relic"=>Relic(i,art),"event"=>Event(i,art),"monster"=>Monster(i,art),"encounter"=>Encounter(i),
                _=>throw new ArgumentException("无效模型类型")};
            if(i.CustomExtraMembers.Length>0)
                code=code.Insert(code.IndexOf('{')+1,"\n    "+AncientEffects.Presentation(i,name).Trim()+"\n");
            string imports=i.CustomUsings.Length==0?"":i.CustomUsings.Trim()+"\n\n";
            if(i.CustomPower is {} power)
            {
                code+="\n\n"+Power(i,power);
                imports=PowerImports+imports;
            }
            sources.Add(name+".cs",Header+LogicImports(i,imports)+code+"\n");
        }
        if(p.Id==AncientPlay.Bundle)
        {
            sources.Add("IroncladTrackLifetime.cs",IroncladTrackLifetime.Source);
            entry.AppendLine("        IroncladTrackLifetime.Install();");
        }
        entry.AppendLine("        Configure();");
        entry.AppendLine($"        new Harmony(\"studio.{p.Id}\").PatchAll(typeof(ModEntry).Assembly);\n    }}");
        if(p.Items.Any(i=>i.CustomExtraMembers.Contains("ModEntry.LastDrink",StringComparison.Ordinal)))
            entry.AppendLine("    internal static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, object> LastDrink = new();");
        entry.AppendLine("}");
        foreach(string act in p.Items.SelectMany(i=>i.Acts).Distinct())
        {
            void Patch(string method,string kind,bool bosses=false)
            {
                var list=p.Items.Where(i=>i.Kind==kind && i.Acts.Contains(act) && (!bosses||i.Room=="Boss")).ToList();
                if(list.Count==0)return;
                string t=kind=="event"?"Event":"Encounter";
                entry.AppendLine($"\n[HarmonyPatch(typeof({Ref("act",act)}), \"{method}\")]\ninternal static class Add_{act}_{method}\n{{");
                entry.AppendLine($"    static void Postfix(ref IEnumerable<{t}Model> __result)\n    {{");
                foreach(var i in list) entry.AppendLine($"        __result = __result.Append(ModelDb.{t}<{Class(i)}>());");
                entry.AppendLine("    }\n}");
            }
            Patch("get_AllEvents","event");
            Patch("GenerateAllEncounters","encounter");
            Patch("get_BossDiscoveryOrder","encounter",true);
        }
        var shared=p.Powers.Select(v=>p.Id+"_"+v.Id).ToArray();
        foreach(var power in p.Powers)
        {
            string name=p.Id+"_"+power.Id;
            sources.Add(name+".cs",Header+PowerImports+PowerSource(name,power)+"\n");
        }
        var powers=p.Items.Where(i=>i.CustomPower!=null && !AncientPlan.Pending(i)).Select(i=>Class(i)+"Power").Concat(shared).ToArray();
        if(powers.Length!=0)
        {
            // PowerModel.Icon uses PackedIconPath directly, not the (also non-virtual) IconPath.
            // Only intercept our own types. The base game's Strength icon is never copied.
            foreach(string property in new[]{"PackedIconPath","ResolvedBigIconPath"})
                entry.AppendLine($$"""

                    [HarmonyPatch(typeof(PowerModel), nameof(PowerModel.{{property}}), MethodType.Getter)]
                    internal static class PowerIcon_{{property}}
                    {
                        static bool Prefix(PowerModel __instance, ref string __result)
                        {
                            if (__instance is not ({{string.Join(" or ",powers)}})) return true;
                            __result = ModelDb.Power<global::MegaCrit.Sts2.Core.Models.Powers.StrengthPower>().{{property}};
                            return false;
                        }
                    }
                    """);
        }
        string ancients=AncientRuntime.Generate(p);
        if(ancients!="")sources.Add("AncientRewards.cs",ancients);
        var visuals=AncientVisuals.Generate(p);
        if(visuals!="")
        {
            sources.Add("AncientVisuals.cs",visuals);
            sources.Add("AncientAnimation.cs",AncientAnimation.Generate(p));
        }
        if(pack)
            foreach(var scene in p.AncientScenes)
            {
                // Map/dialogue fallback icons need a square canvas, not the wide portrait stage.
                if(scene.Avatar.Length==0 && scene.Portrait.Length!=0)
                    files.Add($"{p.Id}/art/AncientScene{scene.Act}Avatar.ctex",
                        ImageBytes(scene.Portrait,"avatar",scene.AvatarFit).Ctex);
                foreach(var (slot,data) in new[]{("Voice",scene.Voice),("FarewellVoice",scene.FarewellVoice)})
                    if(data.Length>0)files.Add($"{p.Id}/art/AncientScene{scene.Act}{slot}.wav",Convert.FromBase64String(data));
                foreach(var (slot,data,fit) in new[]{("background",scene.Background,scene.BackgroundFit),
                    ("portrait",scene.Portrait,scene.PortraitFit),("avatar",scene.Avatar,scene.AvatarFit),
                    ("dialogueBox",scene.DialogueBox,scene.DialogueBoxFit)})
                {
                    if(data.Length==0)continue;
                    var image=ImageBytes(data,slot,fit);
                    string path=$"{p.Id}/art/AncientScene{scene.Act}{char.ToUpperInvariant(slot[0])}{slot[1..]}";
                    files.Add(path+".png",image.Raw);
                    files.Add(path+".ctex",image.Ctex);
                }
            }
        AppendRoster(entry);
        sources.Add("ModEntry.cs",entry.ToString());
        foreach(var (name,source) in p.Framework)sources.Add($"Framework.{name}.cs",source);
        if(tables.Count==0) tables.Add(p.Id+"/localization/eng/cards.json",new());
        foreach(var (name,table) in tables) files.Add(name,Encoding.UTF8.GetBytes(Encode(table)));
        return new(sources,files,manifest);
    }

    string Power(Item item,AttachedPower power)
    {
        Require(item.Kind is "card" or "relic","只有卡牌和遗物可以附带自定义能力");
        if(power.AutoApply)
        {
            Require(power.Amount!=0,"自动施加的能力层数不能为 0");
            Require(item.Kind=="card"?power.Amount+power.AmountUp!=0:item.Hook is "BeforeCombatStart" or "AfterCardPlayed" or "AfterDamageReceived" or "AfterPlayerTurnStart",
                "检查升级后的层数；遗物仅在战斗钩子中支持自动施加");
        }
        return PowerSource(Class(item)+"Power",power);
    }

    string PowerSource(string name,PowerData power)
    {
        Require(!new[]{power.Zh,power.En,power.Desc,power.DescEn}.Any(string.IsNullOrWhiteSpace),"能力标题、描述需中英文齐全："+name);
        Require(power.Type is "Buff" or "Debuff" && power.StackType is "Counter" or "Single","请检查能力类型与叠加模式");
        Localize("powers",GameDecompiler.Slug(name)+".title",power.Zh,power.En);
        Localize("powers",GameDecompiler.Slug(name)+".description",power.Desc,power.DescEn);
        return $$"""
            public sealed class {{name}} : PowerModel
            {
                public override PowerType Type => PowerType.{{power.Type}};
                public override PowerStackType StackType => PowerStackType.{{power.StackType}};
                {{(power.Instanced?"public override PowerInstanceType InstanceType => PowerInstanceType.Instanced;":"")}}
                {{power.Members.Trim()}}
            }
            """;
    }

    void Localize(Item i,string suffix,string zh,string en)=>Localize(i.Kind+"s",Key(i)+suffix,zh,en);
    void Localize(string tableName,string key,string zh,string en)
    {
        foreach(var lang in new[]{"zhs","eng"})
        {
            string path=$"{p.Id}/localization/{lang}/{tableName}.json";
            if(!tables.TryGetValue(path,out var table)) tables.Add(path,table=new());
            table.Add(key,lang=="zhs"?zh:en);
        }
    }
    string ArtPath(Item i,bool pack)
    {
        string custom=$"res://{p.Id}/art/{i.Id}.ctex";
        if(i.Kind=="monster")
        {
            Require(game.Scenes.Contains(i.Art),"须选择已通过节点结构检查的怪物场景");
            if(i.Png.Length==0) return "res://"+i.Art;
            var path=p.Id+"/art/"+i.Id+".tscn";
            if(pack)
            {
                int height=BitConverter.ToUInt16(files[p.Id+"/art/"+i.Id+".ctex"],42);
                string scale=(108.0/height).ToString("0.######",System.Globalization.CultureInfo.InvariantCulture);
                files.Add(path,Encoding.UTF8.GetBytes($$"""
                    [gd_scene load_steps=3 format=3]
                    [ext_resource type="PackedScene" path="res://{{i.Art}}" id="1_base"]
                    [ext_resource type="Texture2D" path="{{custom}}" id="2_layer"]
                    [node name="ModVisual" instance=ExtResource("1_base")]
                    [node name="Overlay" type="Sprite2D" parent="."]
                    position = Vector2(0, -54)
                    scale = Vector2({{scale}}, {{scale}})
                    texture = ExtResource("2_layer")
                    """));
            }
            return "res://"+path;
        }
        if(i.Png.Length!=0) return custom;
        var art=i.Art;
        if(art.Length==0) art=i.Kind switch {
            "card"=>"images/atlases/card_atlas.sprites/beta.tres",
            "relic"=>"images/atlases/relic_atlas.sprites/circlet.tres",
            "potion"=>"images/potions/large/fire_potion.png","character"=>GameDecompiler.Portrait(i.TemplateCharacter),
            "event"=>"images/events/whispering_hollow.png",_=>""};
        if(i.Kind!="encounter") Require((i.Kind=="card"?game.Cards:i.Kind=="relic"?game.Relics:i.Kind=="potion"?game.Potions:i.Kind=="character"?game.Characters:game.Events).Contains(art),"原版资源不存在："+art);
        return "res://"+art;
    }

    static string VarName(Effect e) => e.Op switch {
        "damage" or "aoe"=>"Damage","block"=>"Block","draw"=>"Cards","energy"=>"Energy",
        "power"=>e.Ref.TrimStart('@'),"heal"=>"Heal","loseHp"=>"HpLoss","spawn"=>"Spawn",_=>"Amount"};
    internal static string Var(Item i,int n)
    {
        if(i.Effects[n].Var!="")return i.Effects[n].Var;
        string key=VarName(i.Effects[n]);
        int count=i.Effects.Take(n).Count(e=>e.Op!="code" && e.Var=="" && VarName(e)==key);
        return count==0?key:key+(count+1);
    }
    static string Literal(decimal value)=>value.ToString(CultureInfo.InvariantCulture)+"m";
    static Dictionary<string,(string Type,decimal Amount,decimal Up)> Variables(Item i)
    {
        Dictionary<string,(string,decimal,decimal)> vars=new(StringComparer.Ordinal);
        for(int n=0;n<i.Effects.Count;n++)
        {
            var e=i.Effects[n];
            if(e.Op=="code" || e.Var!="")continue;
            string type=e.Op switch {"damage" or "aoe"=>"DamageVar","block"=>"BlockVar",_=>"DynamicVar"};
            vars.Add(Var(i,n),(type,e.Amount,e.Up));
        }
        // An explicit definition controls its value and upgrade, without losing the built-in preview type.
        foreach(var v in i.Vars)
        {
            string type=vars.TryGetValue(v.Name,out var prior)?prior.Item1:
                v.Name=="Damage"?"DamageVar":v.Name=="Block"?"BlockVar":"DynamicVar";
            vars[v.Name]=(type,v.Amount,v.Up);
        }
        return vars;
    }
    static string Vars(Item i)
    {
        var vars=new List<string>();
        foreach(var (name,v) in Variables(i))
        {
            var prop=v.Type=="DynamicVar"?"":i.Kind=="card"?", ValueProp.Move":", ValueProp.Unpowered";
            vars.Add($"new {v.Type}(\"{name}\", {Literal(v.Amount)}{prop})");
        }
        return "    protected override IEnumerable<DynamicVar> CanonicalVars => ["+string.Join(", ",vars)+"];";
    }
    static string EventValue(Effect e)=>e.Var==""?Literal(e.Amount):$"DynamicVars[\"{e.Var}\"].BaseValue";
    string Effects(Item i,List<Effect> effects,Choice? choice=null)
    {
        var body=new StringBuilder();
        var logic=new Sequence(i,choice);
        if(i.Kind!="relic")logic.Before(body);
        bool card=i.Kind=="card",ev=i.Kind=="event";
        bool potion=i.Kind=="potion";
        var self=ev?"Owner!":potion && i.Target is "AnyPlayer" or "AnyAlly"?"target.Player!":"Owner";
        string c=self+".Creature",state=c+".CombatState!",source=card?"this":"null",play=card?"cardPlay":"null";
        string ctx=potion || card || !ev && i.Hook is "AfterCardPlayed" or "AfterDamageReceived" or "AfterPlayerTurnStart" ? "choiceContext":"new ThrowingPlayerChoiceContext()";
        for(int n=0;n<effects.Count;n++)
        {
            var e=effects[n];
            string v=ev?EventValue(e):$"DynamicVars[\"{Var(i,n)}\"].BaseValue";
            string target=e.Aim switch {"enemy" when potion && i.Target=="AnyEnemy"=>"target","enemy" when card && i.Target is "AnyEnemy" or "AnyPlayer" or "AnyAlly"=>"cardPlay.Target!",
                "enemy" or "all"=>state+".HittableEnemies",_=>c};
            string call=e.Op switch {
                "damage" when potion && i.Target=="AnyEnemy"=>$"CreatureCmd.Damage(choiceContext, target, {v}, ValueProp.Unpowered, Owner.Creature, null, null)",
                "damage" when card && i.Target=="AnyEnemy"=>$"DamageCmd.Attack({v}).FromCard(this, cardPlay).Targeting(cardPlay.Target!).Execute(choiceContext)",
                "damage" when card && i.Target=="RandomEnemy"=>$"DamageCmd.Attack({v}).FromCard(this, cardPlay).TargetingRandomOpponents({state}).Execute(choiceContext)",
                "damage" or "aoe" when card=>$"DamageCmd.Attack({v}).FromCard(this, cardPlay).TargetingAllOpponents({state}).Execute(choiceContext)",
                "damage" or "aoe"=>$"CreatureCmd.Damage({ctx}, {state}.HittableEnemies, {v}, ValueProp.Unpowered, {c})",
                "block"=>$"CreatureCmd.GainBlock({c}, {v}, ValueProp.{(card?"Move":"Unpowered")}, {play})",
                "draw"=>$"CardPileCmd.Draw({ctx}, {v}, {self})",
                "energy"=>$"PlayerCmd.GainEnergy({v}, {self})",
                "power"=>$"PowerCmd.Apply<{Ref("power",e.Ref)}>({ctx}, {target}, {v}, {c}, {source})",
                "heal"=>$"CreatureCmd.Heal({c}, {v})",
                "loseHp"=>$"CreatureCmd.Damage({ctx}, {c}, {v}, ValueProp.Unblockable | ValueProp.Unpowered, null, {source}, {play})",
                "maxHp"=>$"CreatureCmd.GainMaxHp({c}, {v})",
                "loseMaxHp"=>$"CreatureCmd.LoseMaxHp({ctx}, {c}, {v}, {source})",
                "gold"=>$"PlayerCmd.GainGold({v}, {self})",
                "loseGold"=>$"PlayerCmd.LoseGold({v}, {self})",
                "spawn"=>$"CardPileCmd.AddGeneratedCardToCombat({state}.CreateCard<{Ref("card",e.Ref)}>({self}), PileType.Hand, {self})",
                "card"=>$"CardPileCmd.Add({self}.RunState.CreateCard(ModelDb.Card<{Ref("card",e.Ref)}>(), {self}), PileType.Deck)",
                "randomCard"=>$"CardPileCmd.Add({self}.RunState.CreateCard(Rng.NextItem(ModelDb.AllCards.Where(x => x.Rarity is CardRarity.Common or CardRarity.Uncommon or CardRarity.Rare).ToList())!, {self}), PileType.Deck)",
                "relic"=>$"RelicCmd.Obtain<{Ref("relic",e.Ref)}>({self})",
                "randomRelic"=>$"RelicCmd.Obtain(RelicFactory.PullNextRelicFromFront({self}, Rng).ToMutable(), {self})",
                "remove"=>$"CardPileCmd.RemoveFromDeck((await CardSelectCmd.FromDeckForRemoval({self}, new CardSelectorPrefs(CardSelectorPrefs.RemoveSelectionPrompt, {(e.Var==""?e.Amount.ToString():"(int)"+v)}))).ToList())",
                "upgrade"=>$"foreach (var pick in await CardSelectCmd.FromDeckForUpgrade({self}, new CardSelectorPrefs(CardSelectorPrefs.UpgradeSelectionPrompt, {(e.Var==""?e.Amount.ToString():"(int)"+v)}))) CardCmd.Upgrade(pick);",
                "fight"=>$"EnterCombatWithoutExitingEvent<{Ref("encounter",e.Ref)}>([], false);",
                "code"=>e.Code,
                _=>throw new ArgumentException("未知积木："+e.Op)
            };
            if(e.Op is "damage" or "aoe" or "loseHp")call=logic.Damage(call,card && e.Op!="loseHp");
            else if(e.Op is not ("code" or "upgrade" or "fight")) call="await "+call+";";
            if(e.Op=="spawn") call=$"for (int k=0; k<(int){v}; k++) "+call;
            body.AppendLine("        "+call);
        }
        if(i.CustomPower is {AutoApply:true} power)
        {
            string amount=card && power.AmountUp!=0?$"(IsUpgraded ? {power.Amount+power.AmountUp}m : {power.Amount}m)":power.Amount+"m";
            body.AppendLine($"        await PowerCmd.Apply<{Class(i)}Power>({ctx}, {c}, {amount}, {c}, {source});");
        }
        logic.After(body);
        if(potion && i.CustomOnUseCode.Length>0)body.AppendLine("        "+i.CustomOnUseCode);
        if(card && i.CustomOnPlayCode.Length>0) body.AppendLine("        "+i.CustomOnPlayCode);
        if(i.Kind=="relic" && i.CustomHookCode.Length>0) body.AppendLine("        "+i.CustomHookCode);
        string code=body.ToString().TrimEnd();
        return code.Contains("await ",StringComparison.Ordinal)?code:code+"\n        await Task.CompletedTask;";
    }

    string Card(Item i,string art)
    {
        var upgrade=new List<string>();
        if(i.CostUp!=0) upgrade.Add($"EnergyCost.UpgradeBy({i.CostUp});");
        foreach(var (name,v) in Variables(i))
            if(v.Up!=0)upgrade.Add($"DynamicVars[\"{name}\"].UpgradeValueBy({Literal(v.Up)});");
        if(i.CustomOnUpgradeCode.Length>0) upgrade.Add(i.CustomOnUpgradeCode);
        Require(i.Cost>=-1 && i.Cost+i.CostUp>=-1,"费用或升级费用无效");
        return $$"""
            public sealed class {{Class(i)}} : CardModel
            {
                public {{Class(i)}}() : base({{i.Cost}}, {{EnumValue("CardType",i.Type)}}, {{EnumValue("CardRarity",i.Rarity)}}, {{EnumValue("TargetType",i.Target)}}) { }
                public override string PortraitPath => "{{art}}";
                protected override string PortraitPngPath => PortraitPath;
                public override bool GainsBlock => {{(i.Effects.Any(e=>e.Op=="block")?"true":"false")}};
                public override IEnumerable<CardKeyword> CanonicalKeywords => [{{string.Join(", ",i.Keywords.Select(x=>EnumValue("CardKeyword",x)))}}];
            {{Vars(i)}}{{CardConditions(i)}}

                protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
                {
            {{Effects(i,i.Effects)}}
                }
                protected override void OnUpgrade()
                {
                    {{string.Join("\n        ",upgrade)}}
                }
            }
            """;
    }
    string Relic(Item i,string art)
    {
        string hook=i.Hook switch {
            "Custom" when i.CustomExtraMembers.Length>0 && i.Effects.Count==0 && i.CustomHookCode.Length==0 => "",
            "AfterObtained" or "BeforeCombatStart"=>i.Hook+"()",
            "AfterCombatEnd"=>"AfterCombatEnd(CombatRoom room)",
            "AfterRoomEntered"=>"AfterRoomEntered(AbstractRoom room)",
            "AfterPlayerTurnStart"=>"AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)",
            "AfterDamageReceived"=>"AfterDamageReceived(PlayerChoiceContext choiceContext, Creature target, DamageResult result, ValueProp props, Creature? dealer, CardModel? cardSource)",
            "AfterCardPlayed"=>"AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)",
            _=>throw new ArgumentException("无效的遗物触发器")};
        string condition=i.Hook switch {"AfterPlayerTurnStart"=>"if (player != Owner) return;",
            "AfterDamageReceived"=>"if (target != Owner.Creature || result.UnblockedDamage <= 0 || target.CombatState == null) return;",
            "AfterCardPlayed"=>"if (cardPlay.Card.Owner != Owner) return;",_=>""};
        if(i.Hook is "AfterObtained" or "AfterCombatEnd" or "AfterRoomEntered")
            Require(!i.Effects.Any(e=>e.Op is "damage" or "aoe" or "power" or "energy" or "block" or "draw" or "spawn"),"非战斗钩子不可使用战斗积木");
        var outline=art.Replace("/relic_atlas.","/relic_outline_atlas.");
        if(!game.Archive.Entries.ContainsKey(outline[6..])) outline=art;
        var big=art.Replace("atlases/relic_atlas.sprites/","relics/").Replace(".tres",".png");
        if(!game.Archive.Entries.ContainsKey(big[6..]+".import")) big=art;
        var beforeFlash=new StringBuilder();
        new Sequence(i).Before(beforeFlash);
        string callback=hook==""?"":$$"""
                public override async Task {{hook}}
                {
                    {{condition}}
            {{beforeFlash}}        Flash();
                    {{(i.Counter?"count++;\n        InvokeDisplayAmountChanged();":"")}}
            {{Effects(i,i.Effects)}}
                }
            """;
        return $$"""
            public sealed class {{Class(i)}} : RelicModel
            {
                public override RelicRarity Rarity => {{EnumValue("RelicRarity",i.Rarity)}};
                public override string PackedIconPath => "{{art}}";
                protected override string PackedIconOutlinePath => "{{outline}}";
                protected override string BigIconPath => "{{big}}";
            {{Vars(i)}}
                {{(i.Counter?"private int count;\n    public override bool ShowCounter => true;\n    public override int DisplayAmount => count;":"")}}
            {{callback}}
            }
            """;
    }

    string Monster(Item i,string art)
    {
        Require(i.HpMin>0 && i.HpMax>=i.HpMin && i.Moves.Count>0,"请检查怪物生命区间与招式");
        Require(i.Pattern=="cycle"||i.Pattern=="random"||i.Pattern=="opener"&&i.Moves.Count>=2,"起手分支至少需要两招");
        var b=new StringBuilder($"public sealed class {Class(i)} : MonsterModel\n{{\n");
        b.AppendLine($"    protected override string VisualsPath => \"{art}\";\n    public override int MinInitialHp => {i.HpMin};\n    public override int MaxInitialHp => {i.HpMax};");
        var machine=new StringBuilder("    protected override MonsterMoveStateMachine GenerateMoveStateMachine()\n    {\n");
        var states=new List<string>();
        for(int n=0;n<i.Moves.Count;n++)
        {
            var m=i.Moves[n];
            Require(m.Weight>0 && m.Hits>=1 && m.Damage>=0 && m.Block>=0,"招式数值或权重错误");
            Localize(i,$".moves.M{n}.title",m.Zh,m.En);
            var intent=new List<string>();
            states.Add("m"+n);
            b.AppendLine($"    private async Task Act{n}(IReadOnlyList<Creature> targets)\n    {{");
            var logic=new Sequence(i,m);
            logic.Before(b);
            if(m.Damage>0)
            {
                intent.Add(m.Hits==1?$"new SingleAttackIntent({m.Damage})":$"new MultiAttackIntent({m.Damage}, {m.Hits})");
                b.AppendLine("        "+logic.Damage($"DamageCmd.Attack({m.Damage}m).FromMonster(this).WithHitCount({m.Hits}).WithNoAttackerAnim().Execute(null)",true));
            }
            if(m.Block>0)
            {
                intent.Add("new DefendIntent()");
                b.AppendLine($"        await CreatureCmd.GainBlock(Creature, {m.Block}m, ValueProp.Move, null);");
            }
            if(m.Buff!="")
            {
                intent.Add("new BuffIntent()");
                b.AppendLine($"        await PowerCmd.Apply<{Ref("power",m.Buff)}>(new ThrowingPlayerChoiceContext(), Creature, {m.BuffAmount}m, Creature, null);");
            }
            if(m.Debuff!="")
            {
                intent.Add("new DebuffIntent()");
                b.AppendLine($"        await PowerCmd.Apply<{Ref("power",m.Debuff)}>(new ThrowingPlayerChoiceContext(), targets, {m.DebuffAmount}m, Creature, null);");
            }
            foreach(var e in i.Effects.Where(e=>e.Op=="power"))
            {
                bool self=e.Aim=="self";
                intent.Add(self?"new BuffIntent()":"new DebuffIntent()");
                b.AppendLine($"        await PowerCmd.Apply<{Ref("power",e.Ref)}>(new ThrowingPlayerChoiceContext(), {(self?"Creature":"targets")}, {e.Amount}m, Creature, null);");
            }
            logic.After(b);
            if(m.CustomCode.Length>0) b.AppendLine("        "+m.CustomCode);
            if(intent.Count==0) {intent.Add("new UnknownIntent()"); b.AppendLine("        await Task.CompletedTask;");}
            b.AppendLine("    }");
            machine.AppendLine($"        var m{n} = new MoveState(\"M{n}_MOVE\", Act{n}, {string.Join(", ",intent)});");
        }
        if(i.Pattern!="cycle")
        {
            states.Add("roll");
            machine.AppendLine("        var roll = new RandomBranchState(\"ROLL\");");
        }
        for(int n=0;n<i.Moves.Count;n++)
        {
            if(i.Pattern=="cycle") machine.AppendLine($"        m{n}.FollowUpState = m{(n+1)%i.Moves.Count};");
            else
            {
                if(i.Pattern=="random"||n>0) machine.AppendLine($"        roll.AddBranch(m{n}, MoveRepeatType.CanRepeatForever, {i.Moves[n].Weight}f);");
                machine.AppendLine($"        m{n}.FollowUpState = roll;");
            }
        }
        machine.AppendLine($"        return new MonsterMoveStateMachine([{string.Join(", ",states)}], {(i.Pattern=="random"?"roll":"m0")});\n    }}\n}}");
        return b.Append(machine).ToString();
    }

    string Encounter(Item i)
    {
        Require(i.Team.Count is >=1 and <=4 && i.Room is "Elite" or "Monster" or "Boss","编队需 1–4 名敌人，房间限普通、精英或首领");
        Localize(i,".loss","{character} 未能穿过 {encounter}。","{character} fell to {encounter}.");
        var team=i.Team.Select(name=>"ModelDb.Monster<"+Ref("monster",name)+">()").ToList();
        var generate=i.CustomGenerateMonstersCode.Length>0?"{\n        "+i.CustomGenerateMonstersCode+"\n    }":
            "=>\n        ["+string.Join(", ",team.Select(m=>"("+m+".ToMutable(), null)"))+"];";
        return $$"""
            public sealed class {{Class(i)}} : EncounterModel
            {
                public override RoomType RoomType => RoomType.{{i.Room}};
                public override IEnumerable<MonsterModel> AllPossibleMonsters => [{{string.Join(", ",team.Distinct())}}];
                protected override IReadOnlyList<(MonsterModel, string?)> GenerateMonsters() {{generate}}
                {{(i.Room=="Boss"?"public override string BossNodePath => \"res://animations/map/queen_boss/queen_boss_node_skel_data.tres\";":"")}}
            }
            """;
    }
}
