using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using static Maker.Core.Workspace;

namespace Maker.Core;

// One complete instruction per line. Only creations may be batched; never execute a partial match.
static class StudioFast
{
    const string Set=@"(?:改为|改成|改到|设为|设置为|调整为|调为|变成|变为|为|=)";
    static string Price(string key)=>$@"(?:(?:费用(?:cost)?|cost){Set}?(?<{key}>[0-9])费?|{Set}?(?<{key}>[0-9])费)";
    static readonly string Cost=Price("cost"),Up=@"升级(?:之?后)?的?"+Price("up");
    static readonly Regex Prices=new("^(?:"+Cost+"(?:(?:,|并|且)?"+Up+")?|"+Up+")$");
    static readonly Regex Value=new(@"^(?<up>升级后?的?)?(?<what>伤害|格挡|抽牌(?:数|数量)?)"+Set+@"(?<n>[0-9]{1,3})(?<unit>点|张牌?)?$");
    static readonly Regex NewItem=new(@"^(?:新增|新建|添加|做|制作|创建|生成|建|造)\s*(?:一张|一个|一瓶|一位|一名|个|张)?\s*"+
        @"(?<kind>成长卡牌?|自定义变量卡牌?|变量卡牌?|能力牌|卡牌?|牌|遗物|宝物|事件|药水|药剂|角色|英雄|怪物|敌人)\s*:?\s*[《「]?"+
        @"(?<title>[一-鿿A-Za-z][一-鿿A-Za-z0-9]{0,23}?)[》」]?(?:[\s,:]+|(?=[0-9]费|费用|造成|获得|每次|每当|战斗开始|每回合|生命值?|血量|选择|拿走|稀有|普通|罕见))(?<body>.+)$");

    public static StudioAnswer? Try(Project p,StudioTurn turn,GameDecompiler game)
    {
        if(turn.Mode is not ("instant" or "direct" or "review") || turn.AllowDelete || turn.Reference!="")return null;
        if(turn.Selected.Length==0 && TradeEvent.TryCreate(p,turn.Text) is {} trade)
        {
            var patch=CodexContract.Apply(p,trade,game,false);
            return new(patch.Reply,StudioPatch.Diff(p,patch.Project));
        }
        string[] lines=turn.Text.Normalize(NormalizationForm.FormKC).Split(['\n','\r'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        if(lines.Length==0 || lines.Any(line=>line.Length>320))return null;
        var deck=CardSpeed.Deck.Match(lines[0]);
        if(deck.Success)
        {
            if(lines.Length<2 || deck.Groups[1].Success && int.Parse(deck.Groups[1].Value)!=lines.Length-1)return null;
            lines=lines[1..];
        }
        if(lines.Length>1 || deck.Success || NewItem.IsMatch(lines[0]) || CardSpeed.Label.IsMatch(lines[0]))
            return turn.Selected.Length==0?Create(p,lines,game,deck.Success):null;
        if(turn.Selected.Length>1)return null;
        var focus=turn.Focus??turn.Selected.FirstOrDefault();
        if(focus==null || turn.Selected.Length==1 && turn.Selected[0]!=focus)return null;
        var item=p.Items.SingleOrDefault(i=>i.Kind==focus.Kind && i.Id==focus.Id);
        if(item==null)return null;
        string text=Regex.Replace(lines[0],@"\s+","").TrimEnd('。','.');
        text=Regex.Replace(text,@"^(?:请)?(?:只)?(?:把|将)?","");
        text=Regex.Replace(text,@"(?:,?其他字段不变)?(?:,?简短答复)?$","");
        return item.Kind switch {"card"=>Card(item,text),"event"=>Event(item,text),_=>null};
    }

    static StudioAnswer? Card(Item item,string text)
    {
        text=Regex.Replace(text,@"^(?:当前)?(?:这张|这|此|本)?(?:卡牌|卡|牌)的?","");
        var price=Prices.Match(text);
        if(price.Success)
        {
            int cost=price.Groups["cost"].Success?int.Parse(price.Groups["cost"].Value):item.Cost;
            bool changeUp=price.Groups["up"].Success;
            int delta=changeUp?int.Parse(price.Groups["up"].Value)-cost:item.CostUp;
            if(cost<0 || cost+delta<0 || changeUp && item.CustomOnUpgradeCode!="")return null;
            List<StudioEdit> edits=[];
            if(cost!=item.Cost)edits.Add(new("card",item.Id,"cost",Encode(cost)));
            if(delta!=item.CostUp)edits.Add(new("card",item.Id,"costUp",Encode(delta)));
            return new($"「{item.Zh}」{cost} 费"+(changeUp?$"，升级后 {cost+delta} 费":"")+"。",edits.ToArray());
        }

        var m=Value.Match(text);
        if(!m.Success)return null;
        string what=m.Groups["what"].Value,unit=m.Groups["unit"].Value;
        string op=what switch {"伤害"=>"damage","格挡"=>"block",_=>"draw"};
        if(unit!="" && (unit=="点")== (op=="draw"))return null;
        var indices=item.Effects.Select((e,n)=>(e.Op,n)).Where(x=>x.Op==op || op=="damage" && x.Op=="aoe").ToArray();
        if(indices.Length!=1 || item.Effects.Any(x=>x.Op=="code"))return null;
        int n=indices[0].n;
        string key=ModCodeGenerator.Var(item,n);
        if(item.Effects.Where((_,k)=>ModCodeGenerator.Var(item,k)==key).Count()!=1 ||
           item.Desc!="" && !item.Desc.Contains("{"+key+":") && !item.Desc.Contains("{"+key+"}"))return null;
        bool upgraded=m.Groups["up"].Success;
        if(upgraded && item.CustomOnUpgradeCode!="")return null;
        int value=int.Parse(m.Groups["n"].Value);
        // An explicit DynamicVar overrides the amount stored on the effect.
        int index=item.Vars.FindIndex(v=>v.Name==key);
        if(index<0 && item.Effects[n].Var!="")return null;
        var list=index>=0?JsonSerializer.SerializeToNode(item.Vars,Json)!:JsonSerializer.SerializeToNode(item.Effects,Json)!;
        var row=list[index>=0?index:n]!;
        if(upgraded)row["up"]=value-row["amount"]!.GetValue<decimal>();
        else row["amount"]=value;
        return new($"「{item.Zh}」{m.Groups["up"].Value}{what}：{value}。",
            [new("card",item.Id,index>=0?"vars":"effects",list.ToJsonString())]);
    }

    static StudioAnswer? Event(Item item,string text)
    {
        text=Regex.Replace(text,@"^(?:当前|这个|此|本)?(?:事件)?的?(?:出现条件|出现前置|前置条件)?(?:"+Set+@"|:)?","")
            .Replace("≥",">=").Replace("≤","<=");
        text=Regex.Replace(text,@"(?:时)?(?:才)?(?:出现|刷出)$","");
        var spawn=JsonSerializer.SerializeToNode(item.Spawn,Json)!;
        HashSet<string> fields=[];
        foreach(var clause in Regex.Split(text,@",(?:并且|且)?|并且|且|同时"))
        {
            string key;
            int value;
            var floor=Regex.Match(clause,@"^(?:从)?第?([1-9][0-9]{0,3})层(起|开始|及以后|以后|后|前|及以前)$");
            if(floor.Success)
            {
                string when=floor.Groups[2].Value;
                key=when is "前" or "及以前"?"maxFloor":"minFloor";
                value=int.Parse(floor.Groups[1].Value)+(when switch {"前"=>-1,"后"=>1,_=>0});
            }
            else
            {
                var m=Regex.Match(clause,@"^(楼层|层数|金币|生命值?|血量)(至少|不少于|不低于|最多|不超过|不高于|低于|少于|高于|超过|>=|<=|>|<)([0-9]{1,5})(%|层|枚)?$");
                if(!m.Success)return null;
                string field=m.Groups[1].Value switch {"楼层" or "层数"=>"Floor","金币"=>"Gold",_=>"HpPct"};
                string unit=m.Groups[4].Value;
                if((field=="HpPct")!=(unit=="%") || unit=="层" && field!="Floor" || unit=="枚" && field!="Gold")return null;
                string compare=m.Groups[2].Value;
                bool lower=compare is "至少" or "不少于" or "不低于" or "高于" or "超过" or ">=" or ">";
                key=(lower?"min":"max")+field;
                value=int.Parse(m.Groups[3].Value)+(compare switch {"低于" or "少于" or "<"=>-1,"高于" or "超过" or ">"=>1,_=>0});
                if(field=="HpPct" && value>100)return null;
            }
            if(value<1 || !fields.Add(key))return null;
            spawn[key]=value;
        }
        foreach(string field in new[]{"Floor","Gold","HpPct"})
        {
            int max=spawn["max"+field]!.GetValue<int>();
            if(max!=0 && max<spawn["min"+field]!.GetValue<int>())return null;
        }
        return new($"「{item.Zh}」出现条件：{text}。",[new("event",item.Id,"spawn",spawn.ToJsonString())]);
    }

    static StudioAnswer? Create(Project p,string[] lines,GameDecompiler game,bool deck)
    {
        var batch=new JsonObject();
        var occupied=p.Items.Select(i=>i.Zh).ToHashSet();
        var ids=p.Items.Select(i=>i.Id).Concat(p.Powers.Select(i=>i.Id)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<StudioEdit> cards=[];
        Dictionary<string,string> templates=[];
        List<string> titles=[];
        foreach(string input in lines)
        {
            string line=CardSpeed.Bullet.Replace(input,"");
            var m=NewItem.Match(line);
            if(!m.Success)m=CardSpeed.Label.Match(line);
            if(!m.Success && deck)m=NewItem.Match("新增卡 "+line);
            if(!m.Success)return null;
            string kind=m.Groups["kind"].Value,title=m.Groups["title"].Value;
            if(deck && kind!="" && !kind.Contains('卡') && !kind.Contains('牌'))return null;
            string raw=m.Groups["body"].Value;
            if(!occupied.Add(title))return null;
            titles.Add(title);
            if(kind is "" or "卡牌" or "卡" or "牌")
            {
                var card=CardSpeed.Parse(title,raw,templates);
                if(card!=null)
                {
                    if(!ids.Add(card.Id))return null;
                    cards.Add(card);
                    continue;
                }
            }
            string body=Regex.Replace(QuickCreation.Normalize(raw),@"[\s,;:。、]","");
            if(Regex.IsMatch(body,@"删除|移除|参考|仿照|原型|然后再|并且还"))return null;
            if(kind is "" or "卡牌" or "卡" or "牌")
            {
                // Do not let a failed structured card be reinterpreted as a simpler one.
                if(!Regex.IsMatch(body,@"基础伤害|初始伤害|每次打出|每当打出|变量|施加|回合开始|开局|(?:生成|获得|加入)(?:一|[1-9]\d{0,2})张|造成(?:[A-Za-z{]|\d+\.)|^造成"))return null;
            }
            if(kind=="" || Regex.IsMatch(body,@"如果|若是|否则|除非") ||
               (kind.Contains('卡') || kind.Contains('牌')) &&
               !Regex.IsMatch(body,@"造成|基础伤害|初始伤害|每次打出|每当打出|变量|施加|回合开始|开局"))return null;
            string? result=QuickCreation.TryCreate(p,line);
            if(result==null)return null;
            var draft=JsonNode.Parse(result)!;
            string section=CodexContract.Sections.Keys.Single(k=>draft[k]!=null);
            var row=draft[section]![0]!;
            if(row["zh"]!.GetValue<string>()!=title || !ids.Add(row["id"]!.GetValue<string>()))return null;
            // The legacy parser can read “获得力量” as generating a card called 力量.
            if(section=="upsertCards" && row["effects"] is JsonArray effects)
                foreach(var effect in effects)
                {
                    string op=effect!["op"]!.GetValue<string>();
                    if(op is not ("spawn" or "power"))continue;
                    string name=effect["ref"]!.GetValue<string>().TrimStart('@');
                    if(Regex.IsMatch(name,@"后|并|且|如果|然后|获得|抽牌|生成|造成|伤害|触发|升级|回合|再次"))return null;
                    if(op=="spawn" && !Regex.IsMatch(body,@"(?:生成|获得|加入)(?:一|[1-9]\d{0,2})张"))return null;
                    if(op=="power" && !Regex.IsMatch(body,@"施加[1-9]\d{0,2}层"))return null;
                }
            batch[section]??=new JsonArray();
            batch[section]!.AsArray().Add(row.DeepClone());
        }
        string reply="新增 "+titles.Count+" 项："+string.Join("、",titles)+"。";
        // The caller validates and generates the complete candidate once. Only mixed
        // templates need the legacy normalizer to resolve implicit models.
        if(batch.Count==0)return new(reply,cards.ToArray());
        if(cards.Count>0)
        {
            var rows=batch["upsertCards"]?.AsArray()??new JsonArray();
            foreach(var card in cards)
            {
                var row=JsonNode.Parse(card.Value)!;
                row["id"]=card.Id;
                rows.Add(row);
            }
            var order=titles.Select((name,n)=>(name,n)).ToDictionary(x=>x.name,x=>x.n);
            batch["upsertCards"]=new JsonArray(rows.OrderBy(r=>order[r!["zh"]!.GetValue<string>()]).Select(r=>r!.DeepClone()).ToArray());
        }
        batch["reply"]=reply;
        var patch=CodexContract.Apply(p,batch.ToJsonString(),game,false);
        return new(patch.Reply,StudioPatch.Diff(p,patch.Project));
    }
}
