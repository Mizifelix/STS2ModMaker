using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using static Maker.Core.Workspace;

namespace Maker.Core;

// Normalize the candidate, never the live editor during a preview. The second pass is a no-op.
static class ProjectCompletion
{
    const string Identifier=@"[_\p{L}][_\p{L}\p{Nd}]*";
    static readonly Regex Placeholder=new(@"(?<!\{)\{("+Identifier+@")(?::diff\(\))?\}(?!\})");
    static readonly Regex Access=new("DynamicVars\\s*\\[\\s*\"("+Identifier+")\"\\s*\\]");
    public static void CheckVar(string name)
    {
        if(!Regex.IsMatch(name,@"\A"+Identifier+@"\z"))
            throw new ArgumentException("变量名应以字母或下划线开头，仅含字母、数字和下划线："+name);
    }

    static bool FillVars(Item item)
    {
        var count=item.Vars.Count;
        var names=item.Vars.Select(v=>v.Name).ToHashSet(StringComparer.Ordinal);
        void Add(string name,int amount=0,int up=0)
        {
            if(names.Add(name))item.Vars.Add(new(){Name=name,Amount=amount,Up=up});
        }
        for(int n=0;n<item.Effects.Count;n++)
        {
            var effect=item.Effects[n];
            if(effect.Op!="code" && effect.Var=="")names.Add(ModCodeGenerator.Var(item,n));
        }
        foreach(var effect in item.Effects.Where(e=>e.Op!="code" && e.Var!=""))
        {
            CheckVar(effect.Var);
            Add(effect.Var,effect.Amount,effect.Up);
        }
        if(item.Kind=="event")
        {
            void Scan(string text,Regex pattern)
            {
                foreach(Match m in pattern.Matches(text))Add(m.Groups[1].Value);
            }
            Scan(item.AfterStartCode,Access);
            foreach(var page in item.Pages)
            {
                Scan(page.Text+"\n"+page.English,Placeholder);
                foreach(var a in page.Choices)
                {
                    Scan(string.Join("\n",a.Text,a.English,a.Zh,a.En,a.LockedZh,a.LockedEn),Placeholder);
                    Scan(string.Join("\n",a.PreConditionExpr,a.NeedExpr,a.PreCode,a.PostCode,a.CustomCode),Access);
                    foreach(var e in a.Effects)
                    {
                        if(e.Var!=""){CheckVar(e.Var);Add(e.Var,e.Amount);}
                        Scan(e.Code,Access);
                    }
                }
            }
        }
        foreach(Match m in Placeholder.Matches(item.Desc+"\n"+item.DescEn))Add(m.Groups[1].Value);
        foreach(string code in item.Effects.Select(e=>e.Code).Append(item.CustomOnPlayCode)
            .Append(item.CustomOnUseCode).Append(item.CustomOnUpgradeCode).Append(item.CustomExtraMembers).Append(item.CustomHookCode)
            .Append(item.PreConditionExpr).Append(item.PreCode).Append(item.PostCode))
            foreach(Match m in Access.Matches(code))Add(m.Groups[1].Value);
        return count!=item.Vars.Count;
    }

    static readonly (string Zh,string En)[] Terms=[
        ("霜痕","FrostMark"),("霜寒","FrostbitePower"),("冰刺","IceShard"),("冰霜","Frost"),
        ("灼印","BurnMark"),("火花","Spark"),("碎冰","IceFragment")
    ];
    static bool Matches(string a,string b)=>a.Equals(b,StringComparison.OrdinalIgnoreCase);

    // Run before Resolve: otherwise a dangling @id can be interpreted as a request to
    // create a new token. Match typed project IDs, never labels, game classes or custom C#.
    internal static void UnlinkRemoved(Project before,Project next)
    {
        static IEnumerable<string> LocalIds(Project p)
        {
            foreach(var i in p.Items)
            {
                yield return i.Id;
                if(i.CustomPower!=null)yield return i.Id+"Power";
            }
            foreach(var power in p.Powers)yield return power.Id;
        }
        var removed=LocalIds(before).Except(LocalIds(next),StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(removed.Count==0)return;
        bool Missing(string value)=>value.TrimStart().StartsWith('@') && removed.Contains(value.TrimStart()[1..].Trim());
        string Keep(string value)=>Missing(value)?"":value;
        foreach(var i in next.Items)
        {
            if(Missing(i.Pool))i.Pool=i.Kind switch{
                "card"=>"ColorlessCardPool","relic"=>"SharedRelicPool","potion"=>"SharedPotionPool",_=>""};
            if(i.StartingDeck.RemoveAll(Missing)!=0 && i.StartingDeck.Count==0)i.StartingDeck=StarterDeck();
            if(i.StartingRelics.RemoveAll(Missing)!=0 && i.StartingRelics.Count==0)i.StartingRelics.Add("BurningBlood");
            if(i.Team.RemoveAll(Missing)!=0 && i.Team.Count==0)i.Team.Add("LeafSlimeS");
            i.Effects.RemoveAll(e=>Missing(e.Ref));
            foreach(var move in i.Moves)
            {
                move.Buff=Keep(move.Buff);
                move.Debuff=Keep(move.Debuff);
            }
            if(i.Kind!="event")continue;
            var rule=i.Spawn;
            rule.RequireRelic=Keep(rule.RequireRelic);
            rule.ForbidRelic=Keep(rule.ForbidRelic);
            rule.RequireCard=Keep(rule.RequireCard);
            rule.RequireCharacter=Keep(rule.RequireCharacter);
            foreach(var choice in i.Pages.SelectMany(page=>page.Choices))
            {
                choice.NeedRelic=Keep(choice.NeedRelic);
                choice.ForbidRelic=Keep(choice.ForbidRelic);
                choice.NeedCard=Keep(choice.NeedCard);
                choice.NeedCharacter=Keep(choice.NeedCharacter);
                choice.Effects.RemoveAll(e=>Missing(e.Ref));
            }
        }
    }

    static List<string> StarterDeck()=>[..Enumerable.Repeat("StrikeIronclad",5),..Enumerable.Repeat("DefendIronclad",4),"Bash"];

    public static bool Apply(Project p,GameDecompiler game)
    {
        ProjectStore.Check(p);
        bool changed=false;
        var reserved=p.Items.Select(i=>i.Id).Concat(p.Items.Where(i=>i.CustomPower!=null).Select(i=>i.Id+"Power"))
            .Concat(p.Items.Where(i=>i.Kind=="character").SelectMany(i=>new[]{i.Id+"CardPool",i.Id+"RelicPool",i.Id+"PotionPool"}))
            .Concat(p.Powers.Select(v=>v.Id)).Select(GameDecompiler.Slug).ToHashSet();
        string Resolve(string kind,string raw,bool debuff)
        {
            var name=raw.Trim();
            bool local=name.StartsWith('@');
            if(local)name=name[1..].Trim();
            if(name.Length==0)throw new ArgumentException(kind=="power"?"请填写状态名":"请填写卡牌名");
            if(!local)
            {
                var original=game.Models.FirstOrDefault(m=>m.Kind==kind&&(Matches(m.Name,name)||m.Full==name))
                    ??game.Models.FirstOrDefault(m=>m.Kind==kind&&(m.Zh==name||Matches(m.En,name)));
                if(original!=null)return original.Name;
            }
            bool power=kind=="power";
            if(power)
            {
                var exact=p.Powers.FirstOrDefault(v=>Matches(v.Id,name));
                if(exact!=null)return "@"+exact.Id;
                var attached=p.Items.FirstOrDefault(i=>i.CustomPower!=null&&Matches(i.Id+"Power",name));
                if(attached!=null)return "@"+attached.Id+"Power";
                var named=p.Powers.FirstOrDefault(v=>v.Zh==name||Matches(v.En,name));
                if(named!=null)return "@"+named.Id;
                attached=p.Items.FirstOrDefault(i=>i.CustomPower is {} cp&&(cp.Zh==name||Matches(cp.En,name)));
                if(attached!=null)return "@"+attached.Id+"Power";
            }
            else
            {
                var card=p.Items.FirstOrDefault(i=>i.Kind==kind&&Matches(i.Id,name))
                    ??p.Items.FirstOrDefault(i=>i.Kind==kind&&(i.Zh==name||Matches(i.En,name)));
                if(card!=null)return "@"+card.Id;
            }
            var term=Terms.FirstOrDefault(t=>t.Zh==name||Matches(t.En,name));
            string seed=term.En??name;
            string prefix=power?"Power":kind=="relic"?"Relic":kind=="character"?"Hero":"Token";
            if(!Regex.IsMatch(seed,@"\A[A-Za-z][A-Za-z0-9_]{0,63}\z")||
                Regex.IsMatch(seed,@"^(con|prn|aux|nul|com[0-9]|lpt[0-9])$",RegexOptions.IgnoreCase))
                seed=prefix+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)))[..12];
            string id=seed;
            for(int n=2;!reserved.Add(GameDecompiler.Slug(id));n++)id=seed[..Math.Min(seed.Length,56)]+n;
            string zh=term.Zh??name;
            string en=Regex.Replace(seed,@"(?<=[a-z])(?=[A-Z])"," ");
            if(power)
            {
                p.Powers.Add(new(){Id=id,Zh=zh,En=en,Type=debuff?"Debuff":"Buff",
                    Desc="可叠加的状态标记。当前层数：{Amount}。",DescEn="Stackable status marker. Stacks: {Amount}."});
            }
            else if(kind=="character")
            {
                p.Items.Add(new(){Kind="character",Id=id,Zh=zh,En=en,Title=zh,TitleEn=en,
                    Desc="使用铁甲战士的基础配置。",DescEn="A traveler with the Ironclad's starting loadout."});
                foreach(string pool in new[]{"CardPool","RelicPool","PotionPool"})reserved.Add(GameDecompiler.Slug(id+pool));
            }
            else if(kind=="relic")
            {
                p.Items.Add(new(){Kind="relic",Id=id,Zh=zh,En=en,Pool="SharedRelicPool",Rarity="Starter",
                    Desc="战斗开始时获得 {Block:diff()} 点格挡。",DescEn="Gain {Block} Block at the start of combat.",
                    Effects=[new(){Op="block",Amount=4}],Art="images/atlases/relic_atlas.sprites/circlet.tres"});
            }
            else
            {
                p.Items.Add(new(){Kind="card",Id=id,Zh=zh,En=en,Pool="TokenCardPool",Rarity="Token",Cost=0,
                    Keywords=["Exhaust"],Effects=[new(){Op="damage",Amount=4,Up=2}],
                    Desc="造成 {Damage:diff()} 点伤害。",DescEn="Deal {Damage:diff()} damage.",
                    Art="images/atlases/card_atlas.sprites/beta.tres"});
            }
            changed=true;
            return "@"+id;
        }

        foreach(var member in p.Items.Where(i=>(i.Kind is "card" or "relic" or "potion") && i.Pool.StartsWith('@')).ToArray())
        {
            string owner=Resolve("character",member.Pool,false);
            changed|=member.Pool!=owner;
            member.Pool=owner;
        }
        // Resolve event references first so a new required character also receives its starting loadout.
        string BindRule(string kind,string raw)
        {
            if(raw=="")return "";
            string name=Resolve(kind,raw,false);
            changed|=name!=raw;
            return name;
        }
        foreach(var item in p.Items.Where(i=>i.Kind=="event").ToArray())
        {
            var rule=item.Spawn;
            rule.RequireRelic=BindRule("relic",rule.RequireRelic);
            rule.ForbidRelic=BindRule("relic",rule.ForbidRelic);
            rule.RequireCard=BindRule("card",rule.RequireCard);
            rule.RequireCharacter=BindRule("character",rule.RequireCharacter);
            foreach(var a in item.Pages.SelectMany(x=>x.Choices))
            {
                a.NeedRelic=BindRule("relic",a.NeedRelic);
                a.ForbidRelic=BindRule("relic",a.ForbidRelic);
                a.NeedCard=BindRule("card",a.NeedCard);
                a.NeedCharacter=BindRule("character",a.NeedCharacter);
            }
        }
        // Appended tokens are complete leaves and require no recursion.
        foreach(var item in p.Items.ToArray())
        {
            if(item.Art=="" && item.Png=="" && (item.Kind is "potion" or "character"))
            {
                item.Art=item.Kind=="potion"?"images/potions/large/fire_potion.png":GameDecompiler.Portrait(item.TemplateCharacter);
                changed=true;
            }
            if(item.Kind=="character")
            {
                if(!GameDecompiler.Playable.Contains(item.TemplateCharacter))throw new ArgumentException("角色模板无效："+item.TemplateCharacter);
                if(item.StartingDeck.Count==0)
                {
                    item.StartingDeck=StarterDeck();
                    changed=true;
                }
                // Selection screen indexes StartingRelics[0] even when locked.
                if(item.StartingRelics.Count==0){item.StartingRelics.Add("BurningBlood");changed=true;}
                void Bind(List<string> names,string kind)
                {
                    for(int n=0;n<names.Count;n++)
                    {
                        string resolved=Resolve(kind,names[n],false);
                        changed|=resolved!=names[n];
                        names[n]=resolved;
                    }
                }
                Bind(item.StartingDeck,"card");Bind(item.StartingRelics,"relic");
            }
            if(item.Kind=="potion" && item.Pool==""){item.Pool="SharedPotionPool";changed=true;}
            foreach(var e in item.Effects.Concat(item.Pages.SelectMany(x=>x.Choices).SelectMany(x=>x.Effects)))
            {
                if(e.Op is not ("power" or "spawn" or "card" or "relic"))continue;
                string next=Resolve(e.Op=="spawn"?"card":e.Op,e.Ref,e.Aim is "enemy" or "all");
                changed|=next!=e.Ref;
                // A label inserted before the first save must still point at the same stack count after alias resolution.
                if(e.Op=="power" && e.Var=="" && (item.Kind is "card" or "relic" or "potion"))
                {
                    string alias=e.Ref.TrimStart('@');
                    if(next.TrimStart('@')!=alias&&Regex.IsMatch(alias,@"\A"+Identifier+@"\z") &&
                       Placeholder.Matches(item.Desc+"\n"+item.DescEn).Any(m=>m.Groups[1].Value==alias))
                        e.Var=alias;
                }
                e.Ref=next;
            }
            foreach(var m in item.Moves)
            {
                if(m.Buff!=""){var v=Resolve("power",m.Buff,false);changed|=v!=m.Buff;m.Buff=v;}
                if(m.Debuff!=""){var v=Resolve("power",m.Debuff,true);changed|=v!=m.Debuff;m.Debuff=v;}
            }
            if(item.Kind is "card" or "relic" or "potion" or "event")changed|=FillVars(item);
        }
        return changed;
    }
}
