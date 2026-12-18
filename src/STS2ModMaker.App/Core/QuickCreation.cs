using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using static Maker.Core.Workspace;

namespace Maker.Core;

// Only complete, unambiguous sentences are eligible. Anything left over belongs to Codex.
static class QuickCreation
{
    const string Number=@"[1-9][0-9]{0,2}";
    const string Name=@"[一-鿿A-Za-z][一-鿿A-Za-z0-9]{0,23}?";
    const string New=@"^(?:新增|新建|添加|做|制作|创建|生成)(?:一个|一张|个|张)?";
    const string Card=New+@"(?:卡牌|能力牌|卡|牌)("+Name+@")(?:费用?([0-9])|([0-9])费)";
    const string Upgrade=@"升级(?:之)?后?(?:费用)?(?:变成|变为|变|是|为|改成)?";
    const string Salvo=@"(?:每次|每|自己|我的)?(?:回合开始|开局)(?:时)?对?随机(?:一[个名只]|1[个名只])?(?:敌人|对手|敌方)(?:造成|打)("+Number+@")x("+Number+@")点?伤害";
    const string Armor=@"回合结束时?(?:为自己|给自己)?(?:增加|获得|加)(?:自己|自身)?(?:(?:当|本)回合)?造成(?:的)?伤害次数x("+Number+@")(?:点|的)?格挡";
    const string Action=@"(造成|获得|加)("+Number+@")点?(伤害|格挡)$";
    static readonly Regex Storm=new(Card+Upgrade+@"([0-9])费?(?:效果是?)?"+Salvo+Armor+Upgrade+Salvo+Armor+"$",RegexOptions.NonBacktracking);
    static readonly Regex BasicCard=new(Card+@"(?:效果是?)?"+Action,RegexOptions.NonBacktracking);
    static readonly Regex BasicRelic=new(New+@"(?:遗物|宝物)("+Name+@")(战斗开始|每回合开始)时?(?:自己)?(?:获得|加)("+Number+@")点?格挡$",RegexOptions.NonBacktracking);
    static readonly Regex BasicEnemy=new(New+@"(?:怪物|敌人)("+Name+@")(?:生命值?|血量)("+Number+@")每回合(?:攻击造成|造成)("+Number+@")点?伤害$",RegexOptions.NonBacktracking);
    static readonly Regex BasicEvent=new(New+@"事件("+Name+@")(?:选择)?(?:获得|拿走)("+Number+@")(?:枚)?金币或离开$",RegexOptions.NonBacktracking);

    public static string Normalize(string text)=>Regex.Replace(text
        .Replace("护甲","格挡").Replace("堆随机","对随机").Replace("堆一个","对一个"),@"(?<=\d)\s*[×X*乘]\s*(?=\d)","x");

    public static string? TryCreate(Project p,string request)
    {
        if(request.Length>320)return null;
        string text=Regex.Replace(Normalize(request.Normalize(NormalizationForm.FormKC)),@"[\s，,。；;:：《》「」]","");
        var m=Storm.Match(text);
        string Get(int n)=>m.Groups[n].Value;
        int N(int n)=>int.Parse(Get(n));
        int Cost()=>Get(2)==""?N(3):N(2);
        string? Patch(string kind,string en,object data,string explain)
        {
            string zh=Get(1);
            string id=kind[0].ToString().ToUpperInvariant()+kind[1..]+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(zh)))[..10];
            if(p.Items.Any(i=>i.Zh==zh || i.Id.Equals(id,StringComparison.OrdinalIgnoreCase)))return null;
            var item=System.Text.Json.JsonSerializer.SerializeToNode(data,Json)!.AsObject();
            item["id"]=id;item["zh"]=zh;item["en"]=en;
            string key=CodexContract.Sections.Single(e=>e.Value==kind).Key;
            return Encode(new Dictionary<string,object> {
                ["reply"]="已生成「"+zh+"」。"+explain, [key]=new[]{item}, ["focusTarget"]=new ItemRef(kind,id)
            });
        }
        if(m.Success)
        {
            int cost=Cost(),up=N(4),d=N(5),hits=N(6),armor=N(7),du=N(8),hu=N(9),au=N(10);
            if(hits>30 || hu>30 || up>cost)return null;
            string title=Get(1)=="雪殿之怒"?"Wrath of the Snow Palace":"Echoing Barrage";
            string zh=$"回合开始时，对随机一个敌人造成 {d}×{hits} 点伤害。回合结束时，你本回合每次使敌人损失生命，获得 {armor} 点格挡。升级：{du}×{hu}，每次 {au} 点格挡。";
            string en=$"At the start of your turn, deal {d} damage {hits} times to one random enemy. At the end of your turn, gain {armor} Block per hit that dealt unblocked damage to an enemy this turn. Upgraded: {du}×{hu} damage and {au} Block per hit.";
            return Patch("card",title,new{cost,costUp=up-cost,type="Power",target="Self",rarity="Rare",desc=zh,descEn=en,
                customPower=new { zh=Get(1),en=title,desc=zh,descEn=en,amount=1,amountUp=1,instanced=true,
                    members=SalvoMembers(d,hits,armor,du,hu,au)}},$"{cost} 费，升级后 {up} 费。"+zh+" 每份能力独立结算，点击徽章可换图。");
        }
        m=BasicCard.Match(text);
        if(m.Success && (Get(4)=="造成")== (Get(6)=="伤害"))
        {
            bool damage=Get(6)=="伤害";
            return Patch("card",damage?"Precise Strike":"Steady Guard",new {
                cost=Cost(),type=damage?"Attack":"Skill",target=damage?"AnyEnemy":"Self",
                desc=damage?"造成 {Damage:diff()} 点伤害。":"获得 {Block:diff()} 点格挡。",
                descEn=damage?"Deal {Damage:diff()} damage.":"Gain {Block:diff()} Block.",
                effects=new[]{new { op=damage?"damage":"block",amount=N(5)}}},$"{Cost()} 费，{Get(4)} {N(5)} 点{Get(6)}。");
        }
        m=Regex.Match(text,New+@"(?:一瓶)?(?:药水|药剂)("+Name+@")(普通|罕见|稀有)?(战斗中?使用|仅战斗|随时使用|任意时间)?(?:效果是?)?((?:并?(?:获得|回复|恢复|造成|抽取?|加)?[1-9]\d{0,2}[点张]?(?:能量|牌|格挡|生命|伤害))+)$");
        if(m.Success)
        {
            string rarity=Get(2) switch {"稀有"=>"Rare","罕见"=>"Uncommon",_=>"Common"};
            bool any=Get(3) is "随时使用" or "任意时间";
            List<Effect> effects=[];
            foreach(Match part in Regex.Matches(Get(4),@"(\d+)[点张]?(能量|牌|格挡|生命|伤害)"))
            {
                string op=part.Groups[2].Value switch{"能量"=>"energy","格挡"=>"block","牌"=>"draw","生命"=>"heal",_=>"damage"};
                if(any&&op!="heal"||effects.Any(x=>x.Op==op))return null;
                effects.Add(new(){Op=op,Amount=int.Parse(part.Groups[1].Value)});
            }
            var zh=new List<string>();var en=new List<string>();
            foreach(var e in effects)
            {
                (string a,string b)=e.Op switch {
                    "energy"=>("获得 {Energy:diff()} 点能量","Gain {Energy} energy"),
                    "block"=>("获得 {Block:diff()} 点格挡","Gain {Block} Block"),
                    "draw"=>("抽 {Cards:diff()} 张牌","Draw {Cards} cards"),
                    "heal"=>("回复 {Heal:diff()} 点生命","Heal {Heal} HP"),
                    _=>("造成 {Damage:diff()} 点伤害","Deal {Damage} damage")};
                zh.Add(a);en.Add(b);
            }
            return Patch("potion",Get(1)=="液态星辉"?"Liquid Starlight":"Astral Tonic",new{
                rarity,usage=any?"AnyTime":"CombatOnly",target=effects.Any(x=>x.Op=="damage")?"AnyEnemy":"AnyPlayer",
                effects,desc=string.Join("，",zh)+"。",descEn=string.Join(". ",en)+".",
                art="images/potions/large/energy_potion.png"},Get(2)+Get(3)+"，"+Get(4)+"。");
        }
        m=Regex.Match(text,New+@"(?:一位|一名)?(?:角色|英雄)("+Name+@")(?:(?:初始|基础)?(?:生命值?|血量|HP)(\d{1,4}))?(?:(?:初始)?金币(\d{1,5}))?(?:(?:初始|基础)?能量([1-9]\d?))?(?:(?:视觉)?模板(?:为|使用)?(铁甲战士|静默猎手|Ironclad|Silent))?$");
        if(m.Success && (Get(2)+Get(3)+Get(4)+Get(5)).Length!=0)
        {
            bool silent=Get(5) is "静默猎手" or "Silent";
            string templateCharacter=silent?"Silent":"Ironclad";
            int startingHp=Get(2)==""?(silent?70:80):N(2),startingGold=Get(3)==""?99:N(3),maxEnergy=Get(4)==""?3:N(4);
            string[] startingDeck=[..Enumerable.Repeat("Strike"+templateCharacter,5),..Enumerable.Repeat("Defend"+templateCharacter,silent?5:4),..(silent?new[]{"Neutralize","Survivor"}:new[]{"Bash"})];
            string[] startingRelics=[silent?"RingOfTheSnake":"BurningBlood"];
            string desc=$"初始生命 {startingHp}，金币 {startingGold}，每回合 {maxEnergy} 点能量。";
            return Patch("character","Wayfarer",new{startingHp,startingGold,maxEnergy,templateCharacter,startingDeck,startingRelics,
                title=Get(1),titleEn="The Wayfarer",desc,descEn=$"Start with {startingHp} HP, {startingGold} gold and {maxEnergy} energy."},desc+"已配套三种专属池。");
        }
        if(DirectCard(p,text) is {} direct)return direct;
        m=BasicRelic.Match(text);
        if(m.Success)
        {
            bool each=Get(2)=="每回合开始";
            string desc=Get(2)+"时获得 {Block:diff()} 点格挡。";
            return Patch("relic","Watchful Charm",new {hook=each?"AfterPlayerTurnStart":"BeforeCombatStart",desc,
                descEn=(each?"At the start of each turn":"At the start of combat")+", gain {Block:diff()} Block.",
                effects=new[]{new{op="block",amount=N(3)}}},Get(2)+$"时获得 {N(3)} 点格挡。");
        }
        m=BasicEnemy.Match(text);
        if(m.Success)return Patch("monster","Relentless One",new{hpMin=N(2),hpMax=N(2),moves=new[]{new{zh="突击",en="Strike",damage=N(3)}}},
            $"{N(2)} 点生命，每回合攻击造成 {N(3)} 点伤害。可加入遭遇战编队。");
        m=BasicEvent.Match(text);
        if(m.Success)return Patch("event","Unclaimed Gold",new{pages=new[]{new{text=$"地上有 {N(2)} 枚金币。",english=$"There are {N(2)} gold coins on the ground.",
            choices=new object[]{new{zh="拿走",en="Take",effects=new[]{new{op="gold",amount=N(2)}}},new{zh="离开",en="Leave"}}}}},
            $"可获得 {N(2)} 金币或离开。");
        return null;
    }

    // Parse complete, simple clauses only. Never discard an unrecognized condition or overwrite an existing card.
    static string? DirectCard(Project p,string text)
    {
        var head=Regex.Match(text,@"^(?<verb>新增|新建|添加|做|制作|创建|生成|修改|改造|加强|增强|强化)(?:一张|张)?(?<kind>自定义变量卡牌?|变量卡牌?|成长卡牌?|卡牌|卡|牌)?(?<name>"+Name+@")(?:这张卡牌?|卡牌|卡)?(?=费用?|[0-9]费|效果|造成|每次|每当|基础|初始|自定义变量|变量|施加|给予|生成|获得|加入|改成|改为|$)");
        if(!head.Success)return null;
        bool edit=head.Groups["verb"].Value is "修改" or "改造" or "加强" or "增强" or "强化";
        var kind=head.Groups["kind"].Value;
        string zh=head.Groups["name"].Value;
        if((!edit&&kind=="")||zh is "这张" or "刚才那张" or "当前" or "它" or "这个" or "卡牌" or "一张" ||
            p.Items.Any(i=>i.Kind=="card"&&(i.Zh==zh||i.Id.Equals(zh,StringComparison.OrdinalIgnoreCase)||i.En.Equals(zh,StringComparison.OrdinalIgnoreCase))))return null;
        var rest=text[head.Length..];
        if(edit&&kind==""&&!head.Value.Contains('卡')&&!head.Value.Contains('牌')&&rest=="")return null;
        if(zh is "这张牌" or "当前牌" or "刚才那张牌" || zh.Contains("遗物") || zh.Contains("宝物") || zh.Contains("怪物") || zh.Contains("事件"))return null;
        const string number=@"\d{1,5}(?:\.\d{1,6})?";
        const string key=@"[A-Za-z_][A-Za-z_0-9]{0,48}";
        const string status=@"(?:不存在的?|没有的?)?(?:自定义|全新|新)?(?:状态|能力|减益|增益|[Pp]ower|[Bb]uff|[Dd]ebuff)?";
        string? variable=null,damageKey=null;
        int cost=1;
        decimal? hit=null,growth=null,upgrade=null;
        string? incrementKey=null;
        var vars=new List<VarDef>();
        var effects=new List<Effect>();
        var cn=new List<string>();
        var en=new List<string>();
        var match=Match.Empty;
        bool Take(string pattern)
        {
            match=Regex.Match(rest,"^"+pattern);
            if(!match.Success)return false;
            rest=rest[match.Length..];
            return true;
        }
        string G(string name)=>match.Groups[name].Value;
        decimal D(string name)=>decimal.Parse(G(name),System.Globalization.CultureInfo.InvariantCulture);
        while(rest.Length>0)
        {
            if(Take(@"(?:并且?|然后|且|同时|效果是?)"))
            {
                if(rest.Length==0)return null;
                continue;
            }
            if(Take(@"(?:(?:费用?|改为|改成)(?<cost>[0-9])费?|(?<cost>[0-9])费)"))
            {
                cost=int.Parse(G("cost"));
                continue;
            }
            if(Take(@"(?:自定义变量|变量)(?<name>"+key+@")(?:(?:的)?基础(?:值)?|初始(?:值)?|=|为|是)(?:为|是|=)?(?<val>"+number+@")(?:升级(?:增量|后)?(?<up>[-+]?"+number+@"))?"))
            {
                variable=G("name");
                if(vars.Any(v=>v.Name==variable))return null;
                vars.Add(new(){Name=variable,Amount=D("val"),Up=G("up")==""?0:D("up")});
                continue;
            }
            if(Take(@"(?:造成|基础伤害(?:为)?|初始伤害(?:为)?)(?:(?<d>"+number+@")|\{?(?<v>"+key+@")\}?)(?:点)?(?:伤害)?"))
            {
                if(damageKey!=null||hit!=null)return null;
                if(G("v")!="")damageKey=G("v");else hit=D("d");
                continue;
            }
            if(Take(@"升级(?:后)?(?:伤害)?(?<up>[+-]"+number+@")点?"))
            {
                if(upgrade!=null)return null;
                upgrade=D("up");
                continue;
            }
            if(Take(@"(?:每次|每当)打出(?:这张牌|此牌|本卡)?(?:时|后)?(?:伤害|(?<v>"+key+@"))(?:增加|提高|加|\+)(?:(?<g>"+number+@")|(?<inc>"+key+@"))点?"))
            {
                if(growth!=null||incrementKey!=null)return null;
                if(G("v")!="")damageKey=G("v");
                if(G("inc")!="")incrementKey=G("inc");else growth=D("g");
                continue;
            }
            if(Take(@"(?:向目标|对敌人|给敌人)?(?:施加|给予)(?:(?<n>"+Number+@")层)?"+status+@"(?<r>@?"+Name+@")(?:(?<n>"+Number+@")层)?(?=并|然后|且|同时|生成|加入|$)"))
            {
                int count=G("n")==""?1:int.Parse(G("n"));
                var name=G("r").TrimStart('@');
                bool force=match.Value.Contains("新")||match.Value.Contains("自定义")||match.Value.Contains("不存在");
                effects.Add(new(){Op="power",Ref=force?"@"+name:G("r"),Aim="enemy",Amount=count});
                cn.Add($"施加 {count} 层{name}。");en.Add($"Apply {count} {name}.");
                continue;
            }
            if(Take(@"(?:生成|获得|加入)(?:(?:一|(?<n>"+Number+@"))张)?(?:不存在的?)?(?:衍生卡牌?|衍生牌|[Tt]oken卡?)?(?<r>@?"+Name+@")(?:到手牌)?(?=并|然后|且|同时|施加|$)"))
            {
                int count=G("n")==""?1:int.Parse(G("n"));
                if(count>20||G("r").Contains("格挡")||G("r").Contains("金币")||G("r").Contains("能量"))return null;
                effects.Add(new(){Op="spawn",Ref=G("r"),Amount=count});
                cn.Add($"生成 {count} 张{G("r").TrimStart('@')}。");en.Add($"Create {count} {G("r").TrimStart('@')}.");
                continue;
            }
            return null;
        }
        bool growing=growth!=null||incrementKey!=null;
        if(kind.Contains("成长") && !growing)return null;
        bool damage=hit!=null||damageKey!=null||growing||effects.Count==0;
        if(!damage&&(variable!=null||upgrade!=null))return null;
        string code="";
        if(damage)
        {
            if(damageKey==null && (growing||upgrade!=null||kind.Contains("变量")||variable!=null||hit is decimal d && d%1!=0))
                damageKey=variable!=null&&variable!=incrementKey?variable:"Bonus";
            string name=damageKey??"Damage";
            decimal amount=hit??(edit?8:3);
            if(damageKey!=null)
            {
                var v=vars.Find(x=>x.Name==name);
                if(v==null)vars.Add(new(){Name=name,Amount=amount,Up=upgrade??0});
                else
                {
                    if(hit!=null&&hit!=v.Amount)return null;
                    if(upgrade!=null)v.Up=upgrade.Value;
                }
            }
            effects.Insert(0,new(){Op="damage",Var=damageKey??"",Amount=(int)amount,Up=edit&&damageKey==null?3:0});
            cn.Insert(0,"造成 {"+name+":diff()} 点伤害。");en.Insert(0,"Deal {"+name+":diff()} damage.");
            if(incrementKey!=null)
            {
                if(!vars.Any(v=>v.Name==incrementKey))vars.Add(new(){Name=incrementKey,Amount=1});
                code=$"DynamicVars[\"{name}\"].BaseValue += DynamicVars[\"{incrementKey}\"].BaseValue;";
                cn.Add("每次打出后，此牌的伤害增加 {"+incrementKey+":diff()}。");
                en.Add("After each play, this card gains {"+incrementKey+":diff()} damage.");
            }
            else if(growth is decimal add)
            {
                string literal=add.ToString(System.Globalization.CultureInfo.InvariantCulture);
                code=$"DynamicVars[\"{name}\"].BaseValue += {literal}m;";
                cn.Add($"每次打出后，此牌的伤害增加 {literal}。");en.Add($"After each play, this card gains {literal} damage.");
            }
        }
        var id="Card"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(zh)))[..10];
        if(p.Items.Any(i=>i.Id==id)||p.Powers.Any(v=>v.Id==id))return null;
        var card=new {id,zh,en=growing?"Growing Strike":damage?"Arc Strike":"Invocation",cost,
            type=damage?"Attack":"Skill",target=damage||effects.Any(e=>e.Op=="power")?"AnyEnemy":"Self",
            vars,effects,desc=string.Join("",cn),descEn=string.Join(" ",en),customOnPlayCode=code};
        string summary=card.desc;
        foreach(var v in vars)summary=summary.Replace("{"+v.Name+":diff()}",v.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if(damageKey==null)summary=summary.Replace("{Damage:diff()}",effects[0].Amount.ToString());
        return Encode(new {reply=(edit?"已补建":"已创建")+"「"+zh+"」，"+cost+" 费。"+summary,
            upsertCards=new[]{card},focusTarget=new ItemRef("card",id)});
    }

    // Instanced keeps upgraded and ordinary copies independent; history includes earlier hits on the play turn.
    internal static string SalvoMembers(int damage,int hits,int block,int damagePlus,int hitsPlus,int blockPlus)=>$$"""
        public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
        {
            if (player.Creature != Owner) return;
            var enemies = CombatState.HittableEnemies;
            if (enemies.Count == 0) return;
            var target = player.RunState.Rng.CombatTargets.NextItem(enemies)!;
            int hits = Amount >= 2 ? {{hitsPlus}} : {{hits}};
            for (int n = 0; n < hits && target.IsAlive; n++)
                await CreatureCmd.Damage(choiceContext, target, Amount >= 2 ? {{damagePlus}}m : {{damage}}m, ValueProp.Unpowered, Owner);
        }

        public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
        {
            if (side != Owner.Side || !participants.Contains(Owner)) return;
            int hits = CombatManager.Instance.History.Entries.OfType<DamageReceivedEntry>()
                .Count(e => e.Dealer == Owner && e.Receiver.Side != side && e.Result.UnblockedDamage > 0 && e.HappenedThisTurn(CombatState));
            if (hits > 0)
                await CreatureCmd.GainBlock(Owner, hits * (Amount >= 2 ? {{blockPlus}}m : {{block}}m), ValueProp.Unpowered, null);
        }
        """;
}
