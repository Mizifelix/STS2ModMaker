using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Maker.Core;

record EventInfo(string[] Acts,int Pages,int Choices,string[] Tags);

sealed partial class GameDecompiler
{
    // Scan replaces Locales. Index the keys and read each local source once per scan.
    readonly ConditionalWeakTable<List<Loc>,Dictionary<string,EventInfo>> eventIndex=new();
    internal EventInfo? Describe(Model m)=>m.Kind=="event"?eventIndex.GetValue(Locales,ReadEvents)[m.Key]:null;

    static readonly (string Tag,string[] Calls)[] EventSignals=[
        ("失血",["CreatureCmd.Damage(","CreatureCmd.Kill(",".ThatDoesDamage("]),
        ("治疗",["CreatureCmd.Heal(","PlayerCmd.MimicRestSiteHeal("]),
        ("生命上限",["CreatureCmd.GainMaxHp(","CreatureCmd.LoseMaxHp("]),
        ("金币",["PlayerCmd.GainGold(","PlayerCmd.LoseGold(","GoldReward("]),
        ("战斗",["EnterCombatWithoutExitingEvent","CanonicalEncounter =>"]),
        ("卡牌",["CardCmd.","CardPileCmd.","CardSelectCmd.","CardReward(","ModelDb.Card<","CardFactory."]),
        ("升级",["CardCmd.Upgrade","FromDeckForUpgrade("]),
        ("移除",["CardPileCmd.RemoveFromDeck(","FromDeckForRemoval("]),
        ("转化",["CardCmd.TransformTo","FromDeckForTransformation("]),
        ("附魔",["CardCmd.Enchant","FromDeckForEnchantment("]),
        ("诅咒",["CardPileCmd.AddCurse"]),
        ("遗物",["RelicCmd.","RelicOption<","ModelDb.Relic<","RelicReward(","RelicFactory."]),
        ("药水",["PotionCmd.","ModelDb.Potion<","PotionReward(","PotionFactory."]),
        ("多人共享",["IsShared => true"]),
        ("前置条件",["override bool IsAllowed("]),
        ("远古之民",[": AncientEventModel"])
    ];

    Dictionary<string,EventInfo> ReadEvents(List<Loc> locales)
    {
        // Count distinct page descriptions and option IDs, not title + description twice.
        var keys=locales.Where(l=>l.Table=="events" && l.Key.Contains(".pages."))
            .Select(l=>l.Key.Split('.')).ToLookup(k=>k[0]);
        var acts=(from m in Models where m.Kind=="act" && m.Name!="DeprecatedAct"
                  let source=CachedSource(m) where source!=null
                  let n=Regex.Match(source,@"\bIndex => (\d+)") where n.Success
                  orderby int.Parse(n.Groups[1].Value)
                  select (m.Name,Index:int.Parse(n.Groups[1].Value),Source:source)).ToArray();
        var db=Models.FirstOrDefault(m=>m.Full=="MegaCrit.Sts2.Core.Models.ModelDb");
        var shared=new HashSet<string>();
        if(db!=null && CachedSource(db) is string registry)
            foreach(Match pool in Regex.Matches(registry,@"\bAllShared(?:Events|Ancients)\s*=>[^;]+"))
                foreach(Match ev in Regex.Matches(pool.Value,@"Event<(\w+)>"))shared.Add(ev.Groups[1].Value);

        EventInfo Read(Model m)
        {
            var rows=keys[m.Key];
            int pages=rows.Count(k=>k.Length==4 && k[3]=="description");
            int choices=rows.Where(k=>k.Length==6 && k[3]=="options" && k[5] is "title" or "description")
                .DistinctBy(k=>(k[2],k[4])).Count();
            if(CachedSource(m) is not string src)return new([],pages,choices,["待解析"]);
            var tags=EventSignals.Where(s=>s.Calls.Any(src.Contains)).Select(s=>s.Tag).ToList();
            bool ancient=tags.Contains("远古之民");
            var matches=acts.Where(a=>a.Source.Contains($"ModelDb.Event<{m.Name}>()") ||
                a.Source.Contains($"ModelDb.AncientEvent<{m.Name}>()") ||
                shared.Contains(m.Name) && (ancient?a.Index>0:AllowsAct(src,a.Index))).ToArray();
            if(matches.DistinctBy(a=>a.Index).Count()>1)tags.Add("跨幕");
            if(choices==0 && src.Contains("GenerateInitialOptions("))tags.Add("动态选项");
            return new(matches.Select(a=>a.Name).ToArray(),pages,choices,tags.ToArray());
        }
        return Models.Where(m=>m.Kind=="event").ToDictionary(m=>m.Key,Read);
    }

    // Only the static chapter guard of shared events; other run-state gates still apply.
    static bool AllowsAct(string source,int index)
    {
        string body=Regex.Match(source,@"(?s)bool IsAllowed\([^)]*\)\s*\{(.*?)\n\t\}").Groups[1].Value.Trim();
        if(body=="return false;")return false;
        var check=Regex.Match(body,@"runState\.CurrentActIndex (==|<|>) (\d+)");
        if(!check.Success)return true;
        int n=int.Parse(check.Groups[2].Value);
        bool matches=check.Groups[1].Value switch {"<"=>index<n,">"=>index>n,_=>index==n};
        return Regex.IsMatch(body,@"if \(runState\.CurrentActIndex [^)]+\)\s*\{\s*return false;")?!matches:matches;
    }
}
