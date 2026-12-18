using System.Text;
namespace Maker.Core;

sealed partial class ModCodeGenerator
{
    static string CardConditions(Item i)
    {
        if(!i.HasCondition)return "";
        return i.PreConditionMode switch
        {
            "glow"=>"\n    protected override bool ShouldGlowGoldInternal => "+i.PreConditionExpr+";",
            "require"=>"\n    protected override bool IsPlayable => "+i.PreConditionExpr+";\n    protected override bool ShouldGlowGoldInternal => IsPlayable;",
            _=>""
        };
    }

    static string PotionCheck(Item i,bool needsCombat)
    {
        string guard=needsCombat?"Owner.Creature.CombatState != null":"";
        if(i.PreConditionMode=="require" && i.HasCondition)
            guard+=(needsCombat?" && ":"")+"("+i.PreConditionExpr+")";
        return guard==""?"":"public override bool PassesCustomUsabilityCheck => "+guard+";";
    }

    static string LogicImports(Item i,string imports)
    {
        if(i.Kind=="event")
            foreach(var ns in new[]{"Runs","HoverTips"})
            {
                var line="using MegaCrit.Sts2.Core."+ns+";";
                if(!imports.Contains(line,StringComparison.Ordinal))imports=line+"\n"+imports;
            }
        if(!i.HasCode && !i.Moves.Any(m=>m.HasCode) && !i.Pages.SelectMany(p=>p.Choices).Any(c=>c.HasCode))return imports;
        foreach(string ns in new[]{"Combat","Models.Powers","Commands.Builders"})
        {
            string directive="using MegaCrit.Sts2.Core."+ns+";";
            if(!imports.Contains(directive,StringComparison.Ordinal))imports=directive+"\n"+imports;
        }
        return imports;
    }

    // The item's outer scope surrounds an option/move. Keep all snippets in the same C# block.
    sealed class Sequence(Item item,Logic? inner=null)
    {
        readonly bool capture=item.Kind!="event" && item.PostCode.Length>0 || inner is {PostCode.Length:>0};
        static void Emit(StringBuilder b,string code)
        {
            if(code.Length>0)b.AppendLine("        "+code.ReplaceLineEndings("\n        "));
        }

        public void Before(StringBuilder b)
        {
            // Card and potion admission use model properties. Event eligibility locks the button
            // instead of returning from OnChosen, which would strand the player on the page.
            void Guard(Logic logic)
            {
                if(logic.HasCondition && item.Kind!="event" &&
                   (logic.PreConditionMode=="branch" || item.Kind is "monster" or "relic"))
                    Emit(b,$"if (!({logic.PreConditionExpr})) return;");
            }
            Guard(item);
            if(item.Kind!="event")Emit(b,item.PreCode);
            if(inner!=null)
            {
                Guard(inner);
                Emit(b,inner.PreCode);
            }
            if(capture)
            {
                Emit(b,"AttackCommand? lastAttack = null;");
                Emit(b,"DamageResult? lastDamage = null;");
            }
        }

        public string Damage(string command,bool attack)
        {
            if(!capture)return "await "+command+";";
            return attack
                ? "lastAttack = await "+command+";\n        lastDamage = lastAttack.Results.SelectMany(hit => hit).LastOrDefault();"
                : "lastDamage = (await "+command+").LastOrDefault();";
        }

        public void After(StringBuilder b)
        {
            if(capture)
            {
                Emit(b,"_ = lastAttack; _ = lastDamage;");
                if(inner!=null)Emit(b,inner.PostCode);
                if(item.Kind!="event")Emit(b,item.PostCode);
            }
        }
    }
}
