using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;
using static Maker.Core.Workspace;

namespace Maker.Core;

// One model-facing view for both editors. Read scope never grants or restricts write scope.
static class ProjectContext
{
    // Exclude media *before* serialization. Keep animation parameters, logic and complete source.
    static readonly JsonSerializerOptions Compact=new(Json)
    {
        WriteIndented=false,
        TypeInfoResolver=new DefaultJsonTypeInfoResolver
        {
            Modifiers={ info=>{
                foreach(var field in info.Properties)
                    if(info.Type==typeof(Item) && field.Name=="png" ||
                       info.Type==typeof(CharacterMotion) && field.Name is "images" or "frames" or "spine" ||
                       info.Type==typeof(AncientScene) && field.Name is "portrait" or "avatar" or "background" or "dialogueBox" or "voice" or "farewellVoice")
                        field.ShouldSerialize=(_,_)=>false;
            } }
        }
    };

    internal static string Serialize(object? value)=>JsonSerializer.Serialize(value,Compact);
    internal static string Short(string text,int limit)
    {
        if(text.Length<=limit)return text;
        if(char.IsHighSurrogate(text[limit-1]))limit--;
        return text[..limit]+"…";
    }

    // Keep the directory independent of focus, selection, page, intent and previous turns.
    static IEnumerable<object> Catalog(Project p)
    {
        foreach(var i in p.Items)
        {
            var amounts=i.Effects.Select(e=>new{e.Op,e.Amount,e.Up,e.Ref,e.Var});
            object core=i.Kind switch {
                "card"=>new{i.Cost,i.CostUp,i.Type,i.Rarity,i.Target,amounts,i.Vars},
                "relic"=>new{i.Rarity,i.Hook,i.Counter,amounts,i.Vars},
                "potion"=>new{i.Rarity,i.Usage,i.Target,amounts,i.Vars},
                "character"=>new{i.StartingHp,i.StartingGold,i.MaxEnergy,i.TemplateCharacter},
                "event"=>new{i.Acts,pages=i.Pages.Count,i.Spawn.MinFloor,i.Spawn.MaxFloor},
                "monster"=>new{i.HpMin,i.HpMax,i.Pattern,moves=i.Moves.Select(m=>new{m.Damage,m.Hits,m.Block})},
                _=>new{i.Room,i.Team,i.Acts}
            };
            string description=i.Desc!=""?i.Desc:i.Pages.FirstOrDefault()?.Text??i.DescEn;
            yield return new{i.Kind,i.Id,i.Zh,core,desc=Short(description,100)};
        }
        foreach(var v in p.Powers)
            yield return new{kind="power",v.Id,v.Zh,core=new{v.Type,v.StackType,v.Instanced},desc=Short(v.Desc,100)};
        foreach(var (id,code) in p.Framework)
            yield return new{kind="framework",id,zh=id+".cs",core=code.Length,desc=Short(code,100)};
        foreach(var scene in p.AncientScenes)
            yield return new{kind="ancient",id=scene.Act.ToString(),zh=scene.Name,core=new{scene.Act,scene.ReplaceOriginal},desc=Short(scene.Subtitle+" "+scene.Dialogue,100)};
    }

    static JsonObject Detail(Item item)
    {
        var row=JsonSerializer.SerializeToNode(item,Compact)!.AsObject();
        // Drop unrelated editor defaults (e.g. monster HP on cards), never abbreviate a patchable field.
        string fields=item.Kind switch {
            "card"=>"cost costUp type rarity target keywords pool customOnPlayCode customOnUpgradeCode customPower",
            "relic"=>"rarity hook counter pool flavor flavorEn customHookCode customPower",
            "potion"=>"pool rarity usage target customOnUseCode",
            "character"=>"title titleEn startingHp startingGold maxEnergy baseOrbSlots templateCharacter startingDeck startingRelics poolColor motion",
            "event"=>"acts isShared spawn afterStartCode pages",
            "monster"=>"hpMin hpMax pattern moves",
            _=>"team room acts customGenerateMonstersCode"
        };
        const string common=" kind id zh en desc descEn art artFit source notes customExtraMembers customUsings vars effects"+
            " preConditionSummary preConditionMode preConditionExpr preCode postConditionSummary postCode";
        var allowed=(fields+common).Split(' ').ToHashSet();
        foreach(string key in row.Select(f=>f.Key).Where(k=>!allowed.Contains(k)).ToArray())row.Remove(key);
        row["hasCustomPng"]=item.Png.Length!=0;
        return row;
    }

    internal static bool Broad(string request)=>Regex.IsMatch(request,
        @"全工程|全项目|全模组|整个|整体|全局|全[部套体量改都]|所有|统一|批量|一并|分别|同时|一起|多[个张件项]|先古|实装|实现|落地|[运应]用到|用到尖塔|每一?[个张件项]|逐[一个张件项]|这[批些几]|它们|展开|改好|直接修改|刚才|继续|接着|追问|上述|上[轮次条]|联动|\b(all|every|each|batch|whole)\b",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);

    // Keep the game API cheat sheet specific even though every edit section is available.
    internal static HashSet<string> Domains(Project p,string request,IEnumerable<ItemRef> scope)
    {
        var kinds=scope.Select(t=>t.Kind).ToHashSet();
        if(kinds.Contains("template"))kinds.Add("relic");
        void Add(string kind,string pattern)
        {
            if(Regex.IsMatch(request,pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))kinds.Add(kind);
        }
        Add("card","卡牌|卡组|牌组|卡片|抽牌|[张个改造做]卡|[张击御力长]牌|衍生|手牌|费|card|token");
        Add("relic","遗物|饰品|宝物|先古|relic");
        Add("potion","药水|药剂|potion");
        Add("character","角色|英雄|选人|character");
        Add("monster","怪物|敌方单位|场景|怪兽|招式|(?:制作|新建|新增|设计|编辑|修改|做一个).{0,4}敌人|monster|scene");
        Add("encounter","遭遇|编队|encounter");
        Add("event","事件|分支|选项|开场|锁定|隐藏|刷出|event");
        Add("power","能力|状态|增益|减益|power");
        if(Broad(request))kinds.UnionWith(p.Items.Select(i=>i.Kind));
        return kinds;
    }

    internal static object Snapshot(Project p,string request,IEnumerable<ItemRef> targets)
    {
        var scope=targets.ToHashSet();
        bool all=p.Items.Count<=60 || Broad(request);
        if(!all)
        {
            var ids=Regex.Matches(request,@"[A-Za-z][A-Za-z0-9_]*").Select(m=>m.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
            bool Named(string name)=>name.Length>0 && request.Contains(name,StringComparison.OrdinalIgnoreCase);
            foreach(var i in p.Items)
                if(ids.Contains(i.Id)||Named(i.Zh)||Named(i.En))scope.Add(new(i.Kind,i.Id));
            foreach(var kind in Domains(p,request,[]))
                if(!scope.Any(key=>key.Kind==kind))
                    foreach(var item in p.Items.Where(i=>i.Kind==kind))scope.Add(new(kind,item.Id));
        }
        var rows=p.Items.Where(i=>all||scope.Contains(new(i.Kind,i.Id))).Select(Detail).ToList();
        if(!all)
        {
            // Resolve generated class references and @ID dependencies, including linked ancient reward cards.
            var text=Serialize(rows)+"\n"+string.Join('\n',p.Framework.Values);
            var links=Regex.Matches(text,@"(?:@|"+Regex.Escape(p.Id)+@"_)([a-zA-Z][a-zA-Z0-9_]*)")
                .Select(m=>m.Groups[1].Value).ToHashSet();
            foreach(var i in p.Items)
                if(links.Contains(i.Id)&&scope.Add(new(i.Kind,i.Id)))rows.Add(Detail(i));
        }
        var ancientTemplates=GameDecompiler.VisibleTemplates(p).Select(t=>new{
            kind="template",status="内置模板(未加入工程)",t.Act,t.Id,t.Zh,t.Desc});
        var replacedAncientTemplates=GameDecompiler.Presets
            .Where(t=>!p.HiddenAncientTemplates.Contains(t.Id))
            .Select(t=>(preset:t,item:p.Items.FirstOrDefault(t.Matches)))
            .Where(r=>r.item!=null && r.item.Id!=r.preset.Id)
            .Select(r=>new{r.preset.Act,r.preset.Id,r.preset.Zh,r.preset.Desc,replacedBy=r.item!.Id});
        return new{p.Id,p.Name,p.Author,p.Version,p.Description,p.AffectsGameplay,p.MinGameVersion,p.Dependencies,
            catalog=Catalog(p),items=rows,p.Powers,p.Framework,p.AncientScenes,
            ancientTemplates,replacedAncientTemplates,p.HiddenAncientTemplates};
    }
}
