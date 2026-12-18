using System.Text;
namespace Maker.Core;

sealed partial class ModCodeGenerator
{
    // Both levels use the same exact, inclusive player predicates. Names are localization data, not source.
    sealed record EventGate(string Test,string Zh,string En);

    List<EventGate> PlayerGates(int gold,int low,int high,string relic,string forbidden,string card,
        string character,bool upgrade,bool remove,bool slot,bool potion)
    {
        List<EventGate> result=[];
        void Named(string kind,string name,string test,string zh,string en)
        {
            if(name=="")return;
            string cn,eng;
            if(name.StartsWith('@'))
            {
                var target=p.Items.Single(x=>x.Kind==kind&&x.Id==name[1..]);
                cn=target.Zh;eng=target.En;
            }
            else
            {
                var target=game.Resolve(kind,name);
                cn=target.Zh;eng=target.En;
            }
            result.Add(new(test.Replace("$",Ref(kind,name)),zh+(cn==""?name:cn),en+(eng==""?name:eng)));
        }
        if(gold>0)result.Add(new($"player.Gold >= {gold}",$"至少 {gold} 金币",$"at least {gold} gold"));
        if(low>0)result.Add(new($"player.Creature.CurrentHp * 100m >= player.Creature.MaxHp * {low}m",$"生命不低于 {low}%",$"HP at least {low}%"));
        if(high>0)result.Add(new($"player.Creature.CurrentHp * 100m <= player.Creature.MaxHp * {high}m",$"生命不高于 {high}%",$"HP at most {high}%"));
        Named("relic",relic,"player.Relics.Any(x => x is $)","持有遗物：","relic: ");
        Named("relic",forbidden,"!player.Relics.Any(x => x is $)","未持有遗物：","without relic: ");
        Named("card",card,"player.Deck.Cards.Any(x => x is $)","牌组含有：","card in deck: ");
        Named("character",character,"player.Character is $","角色为","character: ");
        if(upgrade)result.Add(new("player.Deck.Cards.Any(x => x.IsUpgradable)","有可升级的牌","an upgradable card"));
        if(remove)result.Add(new("player.Deck.Cards.Any(x => x.IsRemovable)","有可移除的牌","a removable card"));
        if(slot)result.Add(new("player.HasOpenPotionSlots","有空药水栏","a free potion slot"));
        if(potion)result.Add(new("player.Potions.Any()","持有药水","a potion"));
        return result;
    }

    static string And(IEnumerable<string> tests)=>string.Join("\n            && ",tests.Select(t=>"("+t+")"));

    void EventLifecycle(StringBuilder b,Item i)
    {
        var r=i.Spawn;
        var tests=PlayerGates(r.MinGold,r.MinHpPct,r.MaxHpPct,r.RequireRelic,r.ForbidRelic,r.RequireCard,r.RequireCharacter,
            r.RequireUpgradable,r.RequireRemovable,r.RequirePotionSlot,r.RequireHasPotion).Select(x=>x.Test).ToList();
        if(r.MinFloor>0)tests.Add("runState.TotalFloor >= "+r.MinFloor);
        if(r.MaxFloor>0)tests.Add("runState.TotalFloor <= "+r.MaxFloor);
        if(r.MaxGold>0)tests.Add("player.Gold <= "+r.MaxGold);
        foreach(var expr in new[]{r.Expr,i.PreConditionExpr})
            if(!string.IsNullOrWhiteSpace(expr))tests.Add(expr);
        if(tests.Count!=0)
            b.AppendLine($$"""
                public override bool IsAllowed(IRunState runState)
                {
                    if (runState is null || !base.IsAllowed(runState) || runState.Players is not { Count: > 0 }) return false;
                    return runState.Players.All(player =>
                    {
                        if (player is null) return false;
                        var Owner = player; _ = Owner;
                        return {{And(tests)}};
                    });
                }
            """);
        if(i.Vars.Count!=0)b.AppendLine(Vars(i));
        if(i.PreCode.Length>0)b.AppendLine($$"""
                protected override async Task BeforeEventStarted(bool isPreFinished)
                {
                    await base.BeforeEventStarted(isPreFinished);
                    if (isPreFinished) return;
                    {{i.PreCode}}
                }
            """);
        if(i.AfterStartCode.Length>0)b.AppendLine($$"""
                public override async Task AfterEventStarted()
                {
                    await base.AfterEventStarted();
                    {{i.AfterStartCode}}
                }
            """);
        if(i.PostCode.Length>0)b.AppendLine($$"""
                protected override void OnEventFinished()
                {
                    base.OnEventFinished();
                    {{i.PostCode}}
                }
            """);
    }

    string OpenOption(Choice a,string action,string key)
    {
        var relics=a.Effects.Where(e=>e.Op=="relic").Select(e=>Ref("relic",e.Ref)).Distinct().ToArray();
        string tips=relics.Length==0?"":", "+string.Join("",relics.Select((r,n)=>
            n==0?$"HoverTipFactory.FromRelic<{r}>()":$".Concat(HoverTipFactory.FromRelic<{r}>())"));
        string result=$"new EventOption(this, {action}, \"{key}\"{tips})";
        if(relics.Length>0)result+=$".WithRelic<{relics[0]}>(Owner)";
        var health=a.Effects.Where(e=>e.Op is "loseHp" or "loseMaxHp" or "heal" or "maxHp").ToArray();
        if(health.Length==1 && health[0].Op is "loseHp" or "loseMaxHp")
            return result+(health[0].Op=="loseHp"?".ThatDoesDamage(":".ThatDecreasesMaxHp(")+EventValue(health[0])+")";
        // Each native modifier replaces WillKillPlayer. Compose one predicate for mixed costs.
        if(health.Any(e=>e.Op is "loseHp" or "loseMaxHp"))
        {
            result+=".ThatWillKillPlayerIf(p => { decimal hp = p.Creature.CurrentHp, max = p.Creature.MaxHp; ";
            foreach(var e in health)
            {
                var v=EventValue(e);
                result+=e.Op switch {
                    "loseHp"=>$"hp -= {v}; if (hp <= 0) return true; ",
                    "loseMaxHp"=>$"max -= {v}; if (max <= 0) return true; hp = Math.Min(hp, max); ",
                    "maxHp"=>$"max += {v}; hp += {v}; ",
                    _=>$"hp = Math.Min(max, hp + {v}); "};
            }
            result+="_ = hp; _ = max; return false; })";
        }
        return result;
    }

    string Event(Item i,string art)
    {
        Require(i.Pages.Count>0 && i.Pages[0].Choices.Count>0,"事件首页至少需要一个选项");
        string PageKey(int n)=>Key(i)+".pages."+(n==0?"INITIAL":"P"+n);
        var b=new StringBuilder($"public sealed class {Class(i)} : EventModel\n{{\n");
        var fights=i.Pages.SelectMany(e=>e.Choices).SelectMany(c=>c.Effects).Where(e=>e.Op=="fight").ToArray();
        bool shared=i.IsShared || fights.Length!=0;
        if(shared)b.AppendLine("    public override bool IsShared => true;");
        if(fights.Length!=0)b.AppendLine($"    public override EncounterModel CanonicalEncounter => ModelDb.Encounter<{Ref("encounter",fights[0].Ref)}>();");
        EventLifecycle(b,i);
        b.AppendLine("    protected override IReadOnlyList<EventOption> GenerateInitialOptions() => Options0();");
        Localize(i,".pages.END.description","你继续前行。","You move on.");
        Localize(i,".pages.ALL.options.LEAVE.title","离开","Leave");
        Localize(i,".pages.ALL.options.LEAVE.description","继续前行。","Move on.");
        b.AppendLine($"    private Task LeaveSafely() {{ SetEventFinished(L10NLookup(\"{Key(i)}.pages.END.description\")); return Task.CompletedTask; }}");
        // Compute which pages have at least one route to an end, even in cyclic graphs.
        var exits=new HashSet<int>{-1};
        bool Terminal(Choice c)=>c.Effects.Any(e=>e.Op=="fight");
        int previous;
        do
        {
            previous=exits.Count;
            for(int n=0;n<i.Pages.Count;n++)
                if(i.Pages[n].Choices.Count==0 || i.Pages[n].Choices.Any(c=>Terminal(c)||exits.Contains(c.Next)))exits.Add(n);
        }while(exits.Count!=previous);
        for(int n=0;n<i.Pages.Count;n++)
        {
            var page=i.Pages[n];
            string key=PageKey(n);
            Localize(i,key[Key(i).Length..]+".description",page.Text,page.English);
            if(page.Choices.Count==0)continue;
            var ops=new StringBuilder();
            for(int j=0;j<page.Choices.Count;j++)
            {
                var a=page.Choices[j];
                string opt=key+".options.OPT"+j, action=$"Choose{n}_{j}";
                Localize(i,opt[Key(i).Length..]+".title",a.Zh,a.En);
                Localize(i,opt[Key(i).Length..]+".description",a.Text,a.English);
                Require(a.Next>=-1&&a.Next<i.Pages.Count,$"第 {n+1} 屏「{a.Zh}」的去向不存在");
                Require(!Terminal(a)||a.Effects[^1].Op=="fight" && a.Effects.Count(e=>e.Op=="fight")==1,"进入战斗须为选项的最后一个积木");
                var gates=PlayerGates(a.NeedGold,a.MinHpPct,a.MaxHpPct,a.NeedRelic,a.ForbidRelic,a.NeedCard,a.NeedCharacter,
                    a.NeedUpgradable,a.NeedRemovable,a.NeedPotionSlot,a.NeedHasPotion);
                if(a.NeedHp>0)gates.Add(new($"player.Creature.CurrentHp >= {a.NeedHp}",$"至少 {a.NeedHp} 点生命",$"at least {a.NeedHp} HP"));
                foreach(var expr in new[]{a.NeedExpr,a.HasCondition?a.PreConditionExpr:""})
                    if(!string.IsNullOrWhiteSpace(expr))gates.Add(new(expr,a.PreConditionSummary==""?"满足特殊条件":a.PreConditionSummary,"special condition met"));
                string add=$"options.Add({OpenOption(a,action,opt)});";
                if(gates.Count==0)ops.AppendLine("        "+add);
                else
                {
                    string test=$"Allows{n}_{j}";
                    b.AppendLine($$"""
                            private bool {{test}}(Player Owner)
                            {
                                var player = Owner; var runState = player.RunState; _ = runState;
                                return {{And(gates.Select(x=>x.Test))}};
                            }
                        """);
                    string pass=shared?$"Owner!.RunState.Players.Where(x => x.Creature.IsAlive).All({test})":$"{test}(Owner!)";
                    ops.AppendLine($"        if ({pass}) {add}");
                    if(a.FailMode=="lock")
                    {
                        string locked=opt+"_LOCKED";
                        var zh=string.IsNullOrWhiteSpace(a.LockedZh)?(shared?"全队需要":"需要")+string.Join("，",gates.Select(x=>x.Zh)):a.LockedZh;
                        var en=string.IsNullOrWhiteSpace(a.LockedEn)?(shared?"All players require: ":"Requires: ")+string.Join(", ",gates.Select(x=>x.En)):a.LockedEn;
                        Localize(i,locked[Key(i).Length..]+".title","锁定 · "+a.Zh,"Locked · "+a.En);
                        Localize(i,locked[Key(i).Length..]+".description",zh,en);
                        ops.AppendLine($"        else options.Add(new EventOption(this, null, \"{locked}\"));");
                    }
                }
                b.AppendLine($"    private async Task {action}()\n    {{");
                b.AppendLine(Effects(i,a.Effects,a));
                if(a.CustomCode.Length>0)b.AppendLine("        "+a.CustomCode);
                if(!Terminal(a))
                {
                    string dest=a.Next<0?Key(i)+".pages.END":PageKey(a.Next);
                    string loc=$"L10NLookup(\"{dest}.description\")";
                    b.AppendLine(a.Next<0 || i.Pages[a.Next].Choices.Count==0 ? $"        SetEventFinished({loc});":$"        SetEventState({loc}, Options{a.Next}());");
                }
                b.AppendLine("    }");
            }
            b.AppendLine($"    private IReadOnlyList<EventOption> Options{n}()\n    {{\n        var options = new List<EventOption>();");
            b.Append(ops);
            if(exits.Contains(n))b.AppendLine("        if (options.All(option => option.IsLocked))");
            b.AppendLine($"            options.Add(new EventOption(this, LeaveSafely, \"{Key(i)}.pages.ALL.options.LEAVE\"));");
            b.AppendLine("        return options;\n    }");
        }
        b.AppendLine("}\n");
        b.AppendLine("[HarmonyPatch(typeof(EventModel), \"get_InitialPortraitPath\")]");
        b.AppendLine($"internal static class Art_{Class(i)}\n{{\n    static void Postfix(EventModel __instance, ref string __result)\n    {{\n        if (__instance is {Class(i)}) __result = \"{art}\";\n    }}\n}}");
        return b.ToString();
    }
}
