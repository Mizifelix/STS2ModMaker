using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using static Maker.Core.Workspace;

namespace Maker.Core;

// A list is design data, not a command to execute embedded code.
static class AncientPlan
{
    static readonly Regex Header=new(@"^(?:第)?([123一二三])(?:层|章|幕)(?:的?先古(?:事件|奖励)?)?\s*[：:]?$");
    static readonly Regex Row=new(@"^([^:：\r\n]{1,40})[：:]\s*(.+)$");
    static int Number(string digit)=>digit switch {"1" or "一"=>1,"2" or "二"=>2,_=>3};
    internal static string TemplateId(int act,string zh)=>
        $"Ancient{act}_"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(zh)))[..12];
    public static bool IsList(string request)=>request.Split('\n').Any(s=>Header.IsMatch(s.Trim())) && request.IndexOfAny([':','：'])>=0;

    public static bool Pending(Item i)=>i.Kind=="relic" && i.Id.StartsWith("Ancient",StringComparison.Ordinal) &&
        i.PreConditionSummary.StartsWith("待实现：",StringComparison.Ordinal);

    static bool Basic(Item item)
    {
        string desc=Regex.Replace(item.Desc,@"[\s，,。]","");
        var m=Regex.Match(desc,@"^(获得时|拾取时|立即|立刻|战斗开始时?|战斗结束时?|每回合开始时?)?(获得|恢复|回复|抽)([1-9][0-9]{0,3})(?:点|枚|张)?(金币|生命值?|最大生命值?|格挡|能量|牌)$");
        if(!m.Success)return false;
        string op=m.Groups[4].Value switch {"金币"=>"gold","能量"=>"energy","格挡"=>"block","牌"=>"draw","生命" or "生命值"=>"heal",_=>"maxHp"};
        if(op=="draw" && m.Groups[2].Value!="抽" || op!="draw" && m.Groups[2].Value=="抽")return false;
        string hook=m.Groups[1].Value switch {
            "战斗开始" or "战斗开始时"=>"BeforeCombatStart","战斗结束" or "战斗结束时"=>"AfterCombatEnd",
            "每回合开始" or "每回合开始时"=>"AfterPlayerTurnStart",_=>"AfterObtained"};
        if(hook is "AfterObtained" or "AfterCombatEnd" && op is "energy" or "block" or "draw")return false;
        item.Hook=hook;
        item.Effects=[new(){Op=op,Amount=int.Parse(m.Groups[3].Value)}];
        return true;
    }

    // Resolve a single, explicit request to drop an old built-in. Never delete the similarly
    // named installed reward. Leave open-ended mechanism changes and mixed requests to the model.
    static StudioAnswer? Dismiss(Project p,StudioTurn turn)
    {
        string text=Regex.Replace(turn.Text,@"[\s「」“”《》]","").TrimEnd('。','！','!');
        if(text.Length>160 || !turn.AllowDelete)return null;
        if(turn.Selected.Length!=0)
        {
            if(turn.Selected.Any(k=>k.Kind!="template") ||
               !Regex.IsMatch(text,@"^(?:请|帮我|把|给我)*(?:删除|删掉|隐藏|移除)(?:这些|选中|勾选|所选|的|全部|内置|模板|先古|奖励|遗物)*$"))return null;
            return new("已移除所选内置模板，工程遗物不变。",
                turn.Selected.Select(t=>new StudioEdit("template",t.Id,"$delete","null")).ToArray());
        }
        var named=GameDecompiler.Presets.Where(t=>text.Contains(t.Zh)).ToArray();
        if(named.Length!=1)return null;
        var template=named[0];
        string name=Regex.Escape(template.Zh);
        string chapter=$"第?[{template.Act}{"一二三"[template.Act-1]}](?:层|章|幕)";
        string target=chapter+@"(?:的|先古|奖励|原来|原本|中|里)*(?:带[\p{L}\d]{1,15}效果的?)?(?:旧版?|内置(?:模板)?)的?"+name;
        bool remove=Regex.IsMatch(text,@"^(?:请|帮我|给我|把)*(?:删除|删掉|隐藏|移除)"+target+"$");
        bool replace=Regex.IsMatch(text,@"^(?:请|帮我|给我)*用新版?"+name+"替换"+target+
            "(?:[，,](?:最终)?只保留一[件个]"+name+")?$");
        var installed=p.Items.Where(template.Matches).ToArray();
        if(!remove && !replace || replace && installed.Length!=1 || installed.Any(i=>i.Id==template.Id))return null;
        string reply=installed.Length==1?$"保留新版「{installed[0].Zh}」({installed[0].Id})，只移除旧模板。":$"移除内置模板「{template.Zh}」。";
        return new(reply,[new("template",template.Id,"$delete","null")]);
    }

    public static StudioAnswer? Try(Project p,StudioTurn turn,IEnumerable<StudioTurn> history)
    {
        if(turn.Reference!="")return null;
        string input=turn.Text;
        bool list=IsList(input);
        if(!list && Dismiss(p,turn) is {} dismissed)return dismissed;
        if(turn.Selected.Length!=0)return null;
        if(!list && Regex.IsMatch(input,@"^(?:是|按|把|改成|改为)?(?:一二三层|三层|上面|刚才|这份|上一条|上次|之前|的|清单|奖励|独立|先古|事件|替换|每层|选择|导入|生成|做成|[，。！\s])+$") && input.Contains("先古"))
        {
            var last=history.LastOrDefault(h=>IsList(h.Text));
            if(last!=null){input=last.Text;list=true;}
        }
        if(!list)return null;
        if(turn.Mode!="ancient" && !turn.Text.Contains("先古") && !input.Contains("先古") &&
            !input.Contains("三层") && !input.Contains("第三章"))return null;
        var next=StudioPatch.DeepCopy(p);
        HashSet<(int,string)> seen=[];
        List<string> drafts=[];
        int act=0;
        var lines=input.Split(['\n','\r'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        foreach(string line in lines)
        {
            var head=Header.Match(line);
            if(head.Success){act=Number(head.Groups[1].Value);continue;}
            if(Regex.IsMatch(line,@"^[!！\s]*(?:三层独立先古事件\s*每层独立选择替换|这三种啊|(?:替换|修改|导入|新增)?[123一二三]*层?先古(?:事件|奖励|遗物)?(?:替换)?[：:]?|每层(?:随机)?(?:抽|选)3(?:件|个)?(?:供选择)?)?[！!。]*$"))continue;
            var pair=Row.Match(line);
            if(act==0 || !pair.Success)throw new ArgumentException($"第 {Array.IndexOf(lines,line)+1} 行未识别：{line[..Math.Min(35,line.Length)]}。按「一层：」和「名称：机制」分行，整批未写入。");
            string zh=pair.Groups[1].Value.Trim(),desc=pair.Groups[2].Value.Trim();
            if(zh.Length==0||desc.Length==0||!seen.Add((act,zh)))throw new ArgumentException($"第 {act} 层名称重复或为空：{zh}。未写入。");
            string id=TemplateId(act,zh);
            // A pasted old design sheet must not re-create a dismissed or replaced built-in.
            if(p.HiddenAncientTemplates.Contains(id) ||
                GameDecompiler.Presets.Any(t=>t.Id==id && p.Items.Any(t.Matches)))continue;
            var existing=next.Items.SingleOrDefault(i=>i.Id==id);
            if(existing!=null)
            {
                if(existing.Kind!="relic"||existing.Zh!=zh)throw new ArgumentException("先古 ID 已占用："+id);
                if(existing.Desc==desc && !Pending(existing))continue;
                if(!Pending(existing))throw new ArgumentException($"「{zh}」已有生效机制，请单独编辑，未用新描述覆盖代码。");
            }
            var relic=existing??new Item{Id=id,Kind="relic",Zh=zh,En=zh,Hook="AfterObtained",Pool="SharedRelicPool",Rarity="Ancient"};
            if(existing==null)next.Items.Add(relic);
            relic.Desc=relic.DescEn=desc;
            relic.PreConditionSummary="";
            if(!AncientEffects.Fill(next,relic,act) && !AncientExtras.Fill(next,relic,act) && !Basic(relic))
            {
                relic.PreConditionSummary="待实现：仅保存设计，不进奖励池";
                drafts.Add(zh);
            }
        }
        if(seen.Count==0)throw new ArgumentException("未找到「名称：机制」行。");
        string[] counts=Enumerable.Range(1,3).Select(n=>{
            var rows=next.Items.Where(i=>i.Kind=="relic" && i.Id.StartsWith($"Ancient{n}_") && i.Rarity=="Ancient").ToArray();
            int ready=rows.Count(i=>!Pending(i));
            return $"第{n}章 {ready}/{rows.Length} "+(ready>=3?"可抽选":"保留原版");
        }).ToArray();
        var reply=$"本地解析 {seen.Count} 件 · "+string.Join("，",counts)+"。每章从可用遗物中无放回抽 3 件，候选不足时保留原版。";
        if(drafts.Count>0)reply+=$"\n待实现 {drafts.Count} 件（仅保存设计，不进入游戏）："+string.Join("、",drafts)+"。";
        var edits=StudioPatch.Diff(p,next);
        return new(reply+(edits.Length==0?"\n工程中已存在，没有重复添加。":""),edits);
    }
}
