namespace Maker.Core;

static class AncientRuntime
{
    internal static IEnumerable<Item> Pool(Project p,int act)
    {
        string prefix=$"Ancient{act}_";
        return p.Items.Where(i=>i.Kind=="relic" && i.Rarity=="Ancient" && i.Id.StartsWith(prefix,StringComparison.Ordinal) &&
            !i.PreConditionSummary.StartsWith("待实现：",StringComparison.Ordinal) &&
            !(i.Hook=="Custom" && string.IsNullOrWhiteSpace(i.CustomExtraMembers) && string.IsNullOrWhiteSpace(i.CustomHookCode)));
    }

    public static string Generate(Project p)
    {
        var pools=new List<string>();
        for(int act=1;act<=3;act++)
        {
            var ids=Pool(p,act).Select(i=>i.Id).Order(StringComparer.Ordinal).ToArray();
            if(ids.Length<3)continue;
            var entries=ids.Select(id=>$"                ModelDb.Relic<{p.Id}_{id}>()");
            pools.Add($"            {act} => [\n{string.Join(",\n",entries)}\n            ],");
        }
        if(pools.Count==0)return "";
        return $$"""
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using HarmonyLib;
            using MegaCrit.Sts2.Core.Events;
            using MegaCrit.Sts2.Core.Models;
            using MegaCrit.Sts2.Core.Models.Events;
            using MegaCrit.Sts2.Core.Random;

            namespace Mod_{{p.Id}};

            [HarmonyPatch(typeof(AncientEventModel), "GenerateInitialOptionsWrapper")]
            internal static class WorkshopAncientRewards
            {
                // Native option binds owner, tooltip and RelicCmd.Obtain + Done (including history).
                private static readonly Func<AncientEventModel, RelicModel, string, EventOption> Offer =
                    AccessTools.DeclaredMethod(typeof(AncientEventModel), "RelicOption",
                        [typeof(RelicModel), typeof(string)])
                    .CreateDelegate<Func<AncientEventModel, RelicModel, string, EventOption>>();

                [HarmonyPostfix]
                private static void Replace(AncientEventModel __instance, IReadOnlyList<EventOption> __result)
                {
                    // Leave blocked encounters, Blitz/modifier menus, debug overrides and other mods alone.
                    if (__instance.GetType().Assembly != typeof(AncientEventModel).Assembly ||
                        __instance.DebugOption != null || __result is not List<EventOption> options ||
                        !options.Any(option => option.Relic != null)) return;

                    var owner = __instance.Owner!;
                    {{(p.Id==AncientPlay.Bundle?"if (owner.RunState.Players.Count != 1) return;":"")}}
                    int act = owner.RunState.CurrentActIndex + 1;
                    RelicModel[] pool = act switch
                    {
            {{string.Join("\n",pools)}}
                        _ => []
                    };
                    var available = pool.Where(r => !owner.Relics.Any(held => held.Id == r.Id) &&
                        (__instance is Neow ? r.IsAllowedAtNeow(owner) : r.IsAllowed(owner.RunState))).ToList();
                    if (available.Count < 3) return;

                    // A separate stream per run, player slot, ancient and chapter; never consume other RNGs.
                    var rng = new Rng(owner, __instance.Id, (ulong)act << 32);
                    var rewards = new EventOption[3];
                    for (int n = 0; n < rewards.Length; n++)
                    {
                        int index = rng.NextInt(available.Count);
                        rewards[n] = Offer(__instance, available[index].ToMutable(), "INITIAL");
                        available.RemoveAt(index);
                    }

                    // The same list is kept by AncientEventModel.GeneratedOptions for run history.
                    options.Clear();
                    options.AddRange(rewards);
                }
            }
            """;
    }
}
