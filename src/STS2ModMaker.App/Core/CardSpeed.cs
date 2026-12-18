using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using static Maker.Core.Workspace;

namespace Maker.Core;

// Produce one typed creation edit. No full-project clone, code generation or model call here.
static class CardSpeed
{
    internal static readonly Regex Deck=new(@"^(?:请)?(?:批量)?(?:新增|创建|新建|生成|制作|添加|建|造)?(?:以下)?(?:(\d{1,3})张)?(?:卡组|卡牌?|牌组|牌):?$");
    internal static readonly Regex Label=new(@"^(?:(?:卡牌?名称|名称|卡牌?):\s*)?[《「]?(?<title>[一-鿿A-Za-z][一-鿿A-Za-z0-9]{0,23})[》」]?\s*:\s*(?<body>(?:[0-9零一二三四五六七八九两]\s*费|费用).+)$");
    internal static readonly Regex Bullet=new(@"^(?:[-*•]\s+|\d{1,3}[.、)]\s*)");

    const string N=@"(?<n>[1-9][0-9]{0,2})";
    const string Change=@"(?:改为|改成|变成|变为|调整为|变|为|是|=)";
    static readonly Regex Price=new(@"^(?:费用?"+Change+@"?(?<n>[0-9])费?|(?<n>[0-9])费)(?:效果是?)?");
    static readonly Regex PriceUp=new(@"^升级(?:之?后)?(?:费用"+Change+@"?(?<n>[0-9])费?|"+Change+@"?(?<n>[0-9])费)");
    static readonly Regex AmountUp=new(@"^升级(?:之?后)?(?<stat>伤害|群伤|格挡|抽牌|能量|回能)?(?<delta>[+-]|增加|提高|减少|加|减|"+Change+@"|造成|获得|抽)?"+N+@"(?<unit>点|张牌?)?(?<tail>伤害|格挡|能量)?");
    static readonly Regex EffectText=new(
        @"^(?:(?<aoe>对(?:所有|全部|全体)(?:敌人|敌方|敌方单位|敌方目标)?造成"+N+@"点?伤害|(?:造成)?"+N+@"点?(?:群伤|群体伤害)|群伤"+N+@"点?)"+
        @"|(?<damage>(?:对(?:目标|(?:1个)?敌人))?造成"+N+@"点?伤害|伤害"+N+@"点?|"+N+@"点?伤害)"+
        @"|(?<block>(?:获得|增加|加)?"+N+@"点?格挡|格挡"+N+@"点?)"+
        @"|(?<draw>抽取?"+N+@"(?:张牌?|牌)?|抽牌"+N+@"张?)"+
        @"|(?<energy>(?:获得|回复|恢复|回)"+N+@"点?能量?|回"+N+@"费|回能量?\+?"+N+@"点?))");
    static readonly Regex Trigger=new(@"^(?:(?:如果|若|当)?(?:(?<kill>斩杀|击杀|击败)(?:目标|敌人)?|(?<weak>(?:目标|敌人)?(?:带有|拥有|处于|有)?易伤(?:状态)?))(?:时|后)?(?:就|则)?(?:额外)?)");
    static readonly Regex Connector=new(@"^(?:然后|并且|同时|并|且|和)");
    static readonly Regex Keyword=new(@"^(?:关键词(?:为)?)?(?<word>消耗|虚无|固有|保留|狡诈|永恒|不能打出|无法打出|Retain|Exhaust|Innate|Ethereal|Sly|Eternal|Unplayable)");
    static readonly Regex HanNumber=new(@"(?<![零一二两三四五六七八九十])(?:[一二两三四五六七八九]?十[一二三四五六七八九]?|[零一二两三四五六七八九])(?![零一二两三四五六七八九十])");
    static readonly JsonSerializerOptions Compact=new(Json){WriteIndented=false};

    internal static StudioEdit? Parse(string title,string text,Dictionary<string,string> templates)
    {
        if(Regex.IsMatch(title,@"^(?:这张|当前|费用|升级后|修改|改造|调整|把|将|请把|请将)"))return null;
        if(!templates.TryGetValue(text,out var fields))
        {
            fields=ParseFields(Regex.Replace(QuickCreation.Normalize(text),@"[\s,;:。、]",""));
            if(fields==null)return null;
            templates.Add(text,fields);
        }
        string id="Card"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(title)))[..10];
        return new("card",id,"$add","{\"zh\":"+JsonSerializer.Serialize(title,Compact)+","+fields);
    }

    // All fields after the title depend on the recipe alone. Cache only inside this batch.
    static string? ParseFields(string body)
    {
        body=HanNumber.Replace(body,m=>{
            const string digits="零一二三四五六七八九";
            var n=m.Value.Replace('两','二');
            if(!n.Contains('十'))return digits.IndexOf(n[0]).ToString();
            return ((n[0]=='十'?1:digits.IndexOf(n[0]))*10+(n[^1]=='十'?0:digits.IndexOf(n[^1]))).ToString();
        });
        var head=Price.Match(body);
        if(!head.Success)return null;
        int Number(Match m)=>int.Parse(m.Groups["n"].Value);
        int cost=Number(head);
        int? upgradedCost=null;
        List<Effect> effects=[];
        List<string> keywords=[],zh=[],en=[],commands=[];
        List<VarDef> vars=[];
        HashSet<string> upgraded=[];
        string trigger="",preCode="";
        bool attack=false,aoe=false,upgradeTail=false;
        string rest=body[head.Length..];
        while(rest!="")
        {
            var join=Connector.Match(rest);
            if(join.Success)
            {
                if(effects.Count==0 && keywords.Count==0)return null;
                rest=rest[join.Length..];
            }
            var m=Keyword.Match(rest);
            if(m.Success)
            {
                string keyword=m.Groups["word"].Value switch{
                    "消耗"=>"Exhaust","虚无"=>"Ethereal","固有"=>"Innate","保留"=>"Retain",
                    "狡诈"=>"Sly","永恒"=>"Eternal","不能打出" or "无法打出"=>"Unplayable",var key=>key};
                if(keywords.Contains(keyword))return null;
                keywords.Add(keyword);
                rest=rest[m.Length..];
                continue;
            }
            m=PriceUp.Match(rest);
            if(m.Success)
            {
                if(upgradedCost!=null)return null;
                upgradedCost=Number(m);
                upgradeTail=effects.Count>0;
                rest=rest[m.Length..];
                continue;
            }
            m=AmountUp.Match(rest);
            if(m.Success)
            {
                string stat=m.Groups["stat"].Value,tail=m.Groups["tail"].Value,delta=m.Groups["delta"].Value;
                if(trigger!="" || stat!="" && tail!="" && stat!=tail)return null;
                string op=(stat!=""?stat:tail) switch{
                    "伤害"=>aoe?"aoe":"damage","群伤"=>"aoe","格挡"=>"block","能量" or "回能"=>"energy",
                    "抽牌"=>"draw",_=>delta=="抽"?"draw":effects.Count==1?effects[0].Op:""};
                var e=effects.Find(x=>x.Op==op);
                var unit=m.Groups["unit"].Value;
                if(e==null || !upgraded.Add(op) || unit!="" && (unit=="点")== (op=="draw") ||
                    delta=="造成" && op is not ("damage" or "aoe") || delta=="抽" && op!="draw")return null;
                int n=Number(m);
                e.Up=delta switch{"+" or "增加" or "加" or "提高"=>n,"-" or "减少" or "减"=>-n,_=>n-e.Amount};
                if(e.Amount+e.Up<=0)return null;
                upgradeTail=true;
                rest=rest[m.Length..];
                continue;
            }
            // A following effect could belong to the upgrade alone, not the base card.
            if(upgradeTail)return null;
            m=Trigger.Match(rest);
            if(m.Success)
            {
                if(!attack || aoe || trigger!="")return null;
                trigger=m.Groups["kill"].Success?"kill":"weak";
                if(trigger=="weak")preCode="bool exposed = cardPlay.Target?.HasPower<VulnerablePower>() == true;";
                rest=rest[m.Length..];
                continue;
            }
            m=EffectText.Match(rest);
            if(!m.Success)return null;
            rest=rest[m.Length..];
            int amount=Number(m);
            string action=m.Groups["damage"].Success?"damage":m.Groups["aoe"].Success?"aoe":
                m.Groups["block"].Success?"block":m.Groups["draw"].Success?"draw":"energy";
            if(trigger=="")
            {
                if(effects.Any(e=>e.Op==action))return null;
                if(action is "damage" or "aoe")
                {
                    if(attack)return null;
                    attack=true;aoe=action=="aoe";
                }
                effects.Add(new(){Op=action,Amount=amount});
            }
            else if(trigger=="kill"?action is "energy" or "draw":action=="block")
            {
                string key=action switch{"energy"=>"KillEnergy","draw"=>"KillCards",_=>"ExposedBlock"};
                if(vars.Any(v=>v.Name==key))return null;
                vars.Add(new(){Name=key,Amount=amount});
                string value=$"DynamicVars[\"{key}\"].BaseValue";
                commands.Add(action switch{
                    "energy"=>$"await PlayerCmd.GainEnergy({value}, Owner);",
                    "draw"=>$"await CardPileCmd.Draw(choiceContext, {value}, Owner);",
                    _=>$"await CreatureCmd.GainBlock(Owner.Creature, {value}, ValueProp.Move, cardPlay);"});
            }
            else return null;
            string field=trigger!=""?vars[^1].Name:action switch{
                "damage" or "aoe"=>"Damage","block"=>"Block","draw"=>"Cards",_=>"Energy"};
            string valueText="{"+field+":diff()}";
            var (cn,english)=action switch{
                "damage"=>($"造成 {valueText} 点伤害。",$"Deal {valueText} damage."),
                "aoe"=>($"对所有敌人造成 {valueText} 点伤害。",$"Deal {valueText} damage to all enemies."),
                "block"=>($"获得 {valueText} 点格挡。",$"Gain {valueText} Block."),
                "draw"=>($"抽 {valueText} 张牌。",$"Draw {valueText} cards."),
                _=>($"获得 {valueText} 点能量。",$"Gain {valueText} energy.")};
            zh.Add((trigger switch{"kill"=>"若击杀目标，","weak"=>"若目标有易伤，额外",_=>""})+cn);
            en.Add((trigger switch{"kill"=>"On kill: ","weak"=>"If the target was Vulnerable: ",_=>""})+english);
        }
        if(effects.Count==0 || trigger!="" && commands.Count==0)return null;
        string condition=trigger=="kill"?"lastDamage?.WasTargetKilled == true":"exposed";
        string postCode=commands.Count==0?"":$"if ({condition}) {{\n    "+string.Join("\n    ",commands)+"\n}";
        return JsonSerializer.Serialize(new{
            en=attack?"Precise Strike":"Steady Guard",desc=string.Concat(zh),descEn=string.Join(" ",en),
            cost,costUp=(upgradedCost??cost)-cost,pool="IroncladCardPool",type=attack?"Attack":"Skill",
            target=aoe?"AllEnemies":attack?"AnyEnemy":"Self",art="images/atlases/card_atlas.sprites/beta.tres",
            keywords,effects,vars,preCode,postCode,postConditionSummary=trigger switch{
                "kill"=>"击杀目标后结算奖励","weak"=>"打出前目标有易伤则额外格挡",_=>""}},Compact)[1..];
    }
}
