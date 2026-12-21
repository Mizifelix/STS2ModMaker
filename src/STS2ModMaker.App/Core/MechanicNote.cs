using System.Text.RegularExpressions;
using static Maker.Core.Workspace;
namespace Maker.Core;

static class MechanicNote
{
    internal const string Guide="涉及新机制或改效果，必须同时提交可执行逻辑，不只改描述。reply 逐项写清：在哪个界面、手动点哪个控件还是自动触发、条件/费用/次数/重置、实际收益与限制、怎么复测。未实测不得称游戏验证通过。";
    static string Entry(Item i)
    {
        string code=i.CustomExtraMembers+"\n"+i.CustomHookCode;
        if(code.Contains("relic.RefreshStock(inventory)")&&code.Contains("PactLockedFloor")&&code.Contains("button.Pressed +=")
            &&code.Contains("inventory.IsBlitzShop")&&code.Contains("刷新商品（1 次）"))
            return "单人普通商店顶部点「刷新商品（1 次）」，不是点遗物。购买前免费刷新卡牌、遗物、药水，不刷新删牌服务。本层一次，购买或刷新后锁定，下一层普通商店重新判定。验证：先刷新再重开商店，另一次先购买，均不应再次出现按钮。";
        string entry=i.Kind switch{
            "card"=>"打出卡牌","potion"=>"使用药水","event"=>"进入事件并选择选项",
            "relic"=>i.Hook switch {
                "AfterObtained"=>"获得时自动触发","BeforeCombatStart"=>"战斗开始前自动触发","AfterPlayerTurnStart"=>"玩家回合开始后自动触发",
                "AfterCardPlayed"=>"出牌后自动触发","AfterDamageReceived"=>"受到伤害后自动触发",_=>i.Hook},
            _=>i.Kind};
        string effects=string.Join("、",i.Effects.Select(e=>e.Op=="code"?"自定义脚本":$"{e.Op} {e.Amount} {e.Ref}".Trim()));
        var hooks=Regex.Matches(code,@"\boverride\s+[\w<>.]+\s+(\w+)\s*\(").Select(m=>m.Groups[1].Value).Distinct();
        var buttons=Regex.Matches(code,"\\bText\\s*=\\s*\"([^\"\\r\\n]{1,48})\"").Select(m=>"点击「"+m.Groups[1].Value+"」");
        if(code.Contains(".Pressed +="))entry=buttons.Any()?string.Join("、",buttons):"界面按钮触发（请核对按钮位置）";
        else if(i.Hook=="Custom"&&hooks.Any())entry=string.Join("、",hooks);
        return entry+(effects==""?"":" · "+effects)+(i.Desc==""?"":"；说明："+i.Desc);
    }

    internal static string Report(Project before,Project after,string request,string reply,bool compiled,StudioEdit[]? edits=null)
    {
        var changes=edits??StudioPatch.Diff(before,after);
        var rows=new List<string>();
        foreach(var item in after.Items.Where(i=>i.Kind is "relic" or "card" or "event" or "potion"))
        {
            var fields=changes.Where(e=>e.Id==item.Id&&e.Kind==item.Kind).Select(e=>e.Field).ToArray();
            if(fields.Length==0)continue;
            bool logic=fields.Any(f=>f is "$add" or "hook" or "effects" or "vars" or "pages" or "cost" or "customPower" or "counter" or "spawn" or "afterStartCode" || f.StartsWith("custom"));
            if(!logic && !fields.Contains("desc") && !fields.Contains("descEn"))continue;
            if(!logic && Regex.IsMatch(request,"刷新商店|刷新商品|商店刷新|改.*效果|实装|机制改|实现") &&
                !Regex.IsMatch(request,"只改.*(文案|文字|描述)|不改.*(机制|效果)")&&!changes.Any(e=>e.Kind is "framework" or "power"))
                throw new InvalidDataException($"{item.Zh} 只改了说明，未检测到对应机制改动；未写入，请补充触发或执行逻辑。");
            rows.Add($"{item.Zh}：{(logic?Entry(item):"仅更新说明，本项执行逻辑未变。")}");
        }
        if(rows.Count==0)return reply;
        return reply+"\n\n实现核对 · "+(compiled?"隔离编译通过":"未编译")+" · 未进游戏实测\n"+string.Join("\n",rows);
    }
}
