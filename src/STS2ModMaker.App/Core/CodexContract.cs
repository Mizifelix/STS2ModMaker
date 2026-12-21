using System.Text.Json;
using System.Text.Json.Nodes;
using static Maker.Core.Workspace;
namespace Maker.Core;

record ItemRef(string Kind,string Id);
record Change(string Kind,string Id,string Name,string Action,string Summary="");
record PatchResult(Project Project,string Reply,List<Change> Changes,ItemRef? Focus)
{
    internal IconRequest[] IconJobs {get;init;}=[];
}

// One vocabulary for both the CLI output schema and the strict local reader.
// Nullable wire members represent omitted fields, never a request to clear an old value.
static class CodexContract
{
    public static readonly Dictionary<string,string> Sections=new() {
        ["upsertCards"]="card",["upsertRelics"]="relic",["upsertEvents"]="event",
        ["upsertPotions"]="potion",["upsertCharacters"]="character",["upsertMonsters"]="monster",["upsertEncounters"]="encounter"
    };
    static readonly string common="!id zh en customUsings customExtraMembers changeSummary artFit:fit";
    const string logic=" preConditionSummary preConditionMode preConditionExpr preCode postConditionSummary postCode";
    // !required, #integer, %decimal, ?boolean, []list, :definition. Relic png is a symbolic reference only, never image bytes.
    static readonly Dictionary<string,string> Shapes=new()
    {
        ["root"]="!reply modMetaPatch:meta upsertCards:card[] upsertPowers:sharedPower[] upsertRelics:relic[] upsertEvents:event[] upsertPotions:potion[] upsertCharacters:character[] upsertMonsters:monster[] upsertEncounters:encounter[] upsertFramework:framework[] upsertAncients:ancient[] deleteItems:target[] focusTarget:target iconJobs:icon[]",
        ["framework"]="!id !code",
        ["track"]="%duration ?loop frames:frame[]",
        ["frame"]="%time %x %y %scale %angle %opacity ease",
        ["ancient"]="!id name subtitle dialogue farewell ?replaceOriginal ?showAvatar boxColor textColor #boxOpacity %boxX %boxY %boxScale "+
            "#boxWidth #boxHeight #textPadX #textPadY #fontSize #avatarSize #avatarGap %avatarX %avatarY ?showTitle %titleX %titleY %titleScale "+
            "#volume portraitMotion:track backgroundMotion:track backgroundFit:fit portraitFit:fit avatarFit:fit dialogueBoxFit:fit",
        ["fit"]="mode focus %scale %x %y",
        ["icon"]="!kind !id !prompt",
        ["meta"]="name author version description ?affectsGameplay minGameVersion dependencies hiddenAncientTemplates[]",
        ["target"]="!kind !id",
        ["card"]=common+logic+" desc descEn pool rarity type target #cost #costUp #upgradedCost keywords[] vars:variable[] effects:effect[] art ?replaceArt customOnPlayCode customOnUpgradeCode customPower:power",
        ["relic"]=common+logic+" desc descEn flavor flavorEn pool rarity hook ?counter vars:variable[] effects:effect[] art png ?replaceArt customHookCode customPower:power",
        ["potion"]=common+logic+" desc descEn pool rarity usage target vars:variable[] effects:effect[] art ?replaceArt customOnUseCode",
        ["character"]=common+" desc descEn title titleEn #startingHp #startingGold #maxEnergy #baseOrbSlots templateCharacter startingDeck[] startingRelics[] poolColor art ?replaceArt",
        ["variable"]="!name %amount %up",
        ["sharedPower"]="!id zh en desc descEn type stackType ?instanced members",
        ["power"]="zh en desc descEn type stackType #amount #amountUp ?instanced ?autoApply members",
        ["event"]=common+logic+" acts[] ?isShared spawn:spawn vars:variable[] afterStartCode pages:page[] art ?replaceArt",
        ["spawn"]="summary #minFloor #maxFloor #minGold #maxGold #minHpPct #maxHpPct requireRelic forbidRelic requireCard ?requireUpgradable ?requireRemovable requireCharacter ?requirePotionSlot ?requireHasPotion expr",
        ["monster"]=common+logic+" #hpMin #hpMax pattern moves:move[] effects:effect[] art ?replaceArt",
        ["encounter"]=common+" acts[] room team[] customGenerateMonstersCode",
        ["effect"]="!op #amount #up ref aim code var",
        ["page"]="text english choices:choice[]",
        ["choice"]="zh en text english #needGold #needHp #minHpPct #maxHpPct needRelic forbidRelic needCard ?needUpgradable ?needRemovable ?needPotionSlot ?needHasPotion needCharacter needExpr failMode lockedZh lockedEn #next effects:effect[] customCode"+logic,
        ["move"]="zh en #damage #hits #block buff #buffAmount debuff #debuffAmount #weight customCode"+logic
    };
    internal static string WireGuide(HashSet<string> domains)=>string.Join("\n",Selected(domains).Select(s=>s.Key+": "+s.Value));
    static Dictionary<string,string> Selected(HashSet<string> domains)
    {
        // Only include object definitions reachable from the requested mutation sections.
        var names=new HashSet<string>{"root","meta","target"};
        string root=string.Join(" ",Shapes["root"].Split(' ').Where(field=>!field.StartsWith("upsert") ||
            field.StartsWith("upsertFramework:") || field.StartsWith("upsertAncients:") ||
            field.StartsWith("upsertPowers:") && domains.Contains("power") || Sections.Any(k=>field.StartsWith(k.Key+":")&&domains.Contains(k.Value))));
        void Visit(string shape)
        {
            foreach(var f in shape.Split(' ').Where(f=>f.Contains(':')))
            {
                string name=f.Split(':')[1].TrimEnd('[',']');
                if(names.Add(name))Visit(Shapes[name]);
            }
        }
        Visit(root);
        return Shapes.Where(s=>names.Contains(s.Key)).ToDictionary(s=>s.Key,s=>s.Key=="root"?root:s.Value);
    }
    record Field(string Name,string Type,bool Required,bool Array);
    static Dictionary<string,Field> Fields(string shape,string? layout=null) => (layout??Shapes[shape]).Split(' ').Select(part=>{
        string[] pair=part.TrimStart('!','#','?','%').Replace("[]","").Split(':');
        return new Field(pair[0],pair.Length==2?pair[1]:part[0] switch{'#'=>"integer",'%'=>"number",'?'=>"boolean",_=>"string"},
            part.StartsWith('!'),part.EndsWith("[]",StringComparison.Ordinal));
    }).ToDictionary(f=>f.Name);

    public static string Schema(HashSet<string>? domains=null)
    {
        var layouts=domains==null?Shapes:Selected(domains);
        JsonObject Build(string shape)
        {
            var props=new JsonObject();
            var keys=new JsonArray();
            foreach(var f in Fields(shape,layouts[shape]).Values)
            {
                JsonObject rule=Shapes.ContainsKey(f.Type)?new(){["$ref"]="#/$defs/"+f.Type}:new(){["type"]=f.Type};
                if(f.Name=="failMode")rule["enum"]=new JsonArray("lock","hide");
                if(f.Name=="preConditionMode")rule["enum"]=shape=="card"?new JsonArray("none","glow","require","branch"):new JsonArray("none","require","branch");
                if(f.Array) rule=new(){["type"]="array",["items"]=rule};
                props[f.Name]=f.Required?rule:new JsonObject{["anyOf"]=new JsonArray(rule,new JsonObject{["type"]="null"})};
                keys.Add(f.Name);
            }
            return new(){["type"]="object",["properties"]=props,["additionalProperties"]=false,["required"]=keys};
        }
        var root=Build("root");
        var defs=new JsonObject();
        foreach(var k in layouts.Keys.Where(k=>k!="root"))defs[k]=Build(k);
        root["$defs"]=defs;
        return root.ToJsonString();
    }

    static InvalidDataException Bad(string reason)=>new("Codex 变更无效："+reason);
    static bool Whole(JsonElement e,out int n)
    {
        if(e.TryGetInt32(out n))return true;
        if(!e.TryGetDecimal(out var d) || d<int.MinValue || d>int.MaxValue || decimal.Truncate(d)!=d)return false;
        n=(int)d;
        return true;
    }

    static JsonObject Validate(JsonElement value,string shape,string path)
    {
        if(value.ValueKind!=JsonValueKind.Object)throw Bad(path+" 应为对象");
        var fields=Fields(shape);
        var node=new JsonObject();
        foreach(var prop in value.EnumerateObject())
        {
            string at=path+"."+prop.Name;
            if(!fields.TryGetValue(prop.Name,out var f)) throw Bad(at+" 未定义");
            if(prop.Value.ValueKind==JsonValueKind.Null && !f.Required)continue;
            JsonNode Read(JsonElement e)
            {
                if(Shapes.ContainsKey(f.Type))return Validate(e,f.Type,at);
                return f.Type switch {
                    "integer" when e.ValueKind==JsonValueKind.Number && Whole(e,out var n)=>JsonValue.Create(n),
                    "number" when e.ValueKind==JsonValueKind.Number && e.TryGetDecimal(out var d)=>JsonValue.Create(d),
                    "boolean" when e.ValueKind is JsonValueKind.True or JsonValueKind.False=>JsonValue.Create(e.GetBoolean()),
                    "string" when e.ValueKind==JsonValueKind.String=>JsonValue.Create(e.GetString()!)!,
                    _=>throw Bad(at+" 类型错误，需要 "+f.Type)
                };
            }
            if(f.Array)
            {
                if(prop.Value.ValueKind!=JsonValueKind.Array)throw Bad(at+" 应为数组");
                JsonArray array=[];
                foreach(var entry in prop.Value.EnumerateArray())array.Add(Read(entry));
                node[prop.Name]=array;
            }
            else node[prop.Name]=Read(prop.Value);
        }
        foreach(var f in fields.Values.Where(x=>x.Required))
            if(!node.ContainsKey(f.Name)||string.IsNullOrWhiteSpace(node[f.Name]!.GetValue<string>()))throw Bad(path+" 缺少 "+f.Name);
        if(node["preConditionMode"] is {} mode && (mode.GetValue<string>() is not ("none" or "glow" or "require" or "branch")
            || shape!="card" && mode.GetValue<string>()=="glow"))throw Bad(path+" 前置模式错误，金光仅限卡牌");
        if(node["failMode"] is {} fail && fail.GetValue<string>() is not ("lock" or "hide"))throw Bad(path+" 未满足时请选择锁定或隐藏");
        if(shape=="variable")ProjectCompletion.CheckVar(node["name"]!.GetValue<string>());
        return node;
    }

    public static JsonObject Parse(string text)
    {
        if(text.Length>2_000_000)throw Bad("答复超过 2 MB");
        int start=text.IndexOf('{'), end=text.LastIndexOf('}');
        if(start<0||end<=start)throw Bad("没有找到 JSON 对象");
        // Tolerate a UTF-8 BOM, explanatory text or a Markdown fence, never two payloads.
        using var doc=JsonDocument.Parse(text[start..(end+1)],new JsonDocumentOptions{AllowDuplicateProperties=false,MaxDepth=30});
        return Validate(doc.RootElement,"root","response");
    }

    static void Merge(JsonObject original,JsonObject patch)
    {
        foreach(var (key,value) in patch)
        {
            // Arrays explicitly provided replace the sequence. Preserve omitted subfields of
            // corresponding entries, e.g. hand-edited customCode on an existing move.
            if(value is JsonObject fields && original[key] is JsonObject obj) Merge(obj,fields);
            else if(value is JsonArray list && original[key] is JsonArray old)
            {
                var result=new JsonArray();
                for(int n=0;n<list.Count;n++)
                {
                    var previous=key=="vars"?old.FirstOrDefault(v=>JsonNode.DeepEquals(v!["name"],list[n]!["name"])):old.ElementAtOrDefault(n);
                    if(list[n] is JsonObject delta && previous is JsonObject before &&
                       JsonNode.DeepEquals(before["op"],delta["op"]))
                    {
                        var next=before.DeepClone().AsObject();
                        Merge(next,delta);
                        result.Add(next);
                    }
                    else result.Add(list[n]!.DeepClone());
                }
                original[key]=result;
            }
            else original[key]=value!.DeepClone();
        }
    }
    static Item Blank(string kind,string id)=>new(){
        Kind=kind,Id=id,Pool=kind=="card"?"IroncladCardPool":kind=="relic"?"SharedRelicPool":kind=="potion"?"SharedPotionPool":"",
        Target=kind=="potion"?"Self":"AnyEnemy",
        Art=kind switch {
            "card"=>"images/atlases/card_atlas.sprites/beta.tres",
            "relic"=>"images/atlases/relic_atlas.sprites/circlet.tres",
            "event"=>"images/events/whispering_hollow.png",
            "monster"=>"scenes/creature_visuals/leaf_slime_s.tscn",_=>""
        }
    };

    // A patch for a card not yet in the project can contain only the requested deltas.
    static void FillCard(Item card)
    {
        if(card.Zh=="")card.Zh=card.Id;
        if(card.En=="")card.En=card.Id;
        if(card.Effects.Count==0&&card.Type=="Attack"&&card.CustomOnPlayCode==""&&card.CustomPower==null&&card.Desc==""&&card.DescEn=="")
            card.Effects.Add(new(){Op="damage",Amount=6,Var=card.Vars.FirstOrDefault()?.Name??""});
        if(card.Desc!=""&&card.DescEn!="")return;
        var zh=new List<string>();
        var en=new List<string>();
        for(int n=0;n<card.Effects.Count;n++)
        {
            var effect=card.Effects[n];
            var value="{"+ModCodeGenerator.Var(card,n)+":diff()}";
            var name=effect.Ref.TrimStart('@');
            var pair=effect.Op switch {
                "damage" => ($"造成 {value} 点伤害。",$"Deal {value} damage."),
                "aoe" => ($"对所有敌人造成 {value} 点伤害。",$"Deal {value} damage to all enemies."),
                "block" => ($"获得 {value} 点格挡。",$"Gain {value} Block."),
                "draw" => ($"抽 {value} 张牌。",$"Draw {value} cards."),
                "power" => ($"施加 {value} 层{name}。",$"Apply {value} {name}."),
                "spawn" => ($"生成 {value} 张{name}。",$"Create {value} {name}."),
                _ => (card.Zh+"。",card.En+".")
            };
            zh.Add(pair.Item1);en.Add(pair.Item2);
        }
        if(card.Desc=="")card.Desc=zh.Count>0?string.Join(" ",zh):card.CustomPower?.Desc??card.Zh;
        if(card.DescEn=="")card.DescEn=en.Count>0?string.Join(" ",en):card.CustomPower?.DescEn??card.En;
    }

    static string Describe(Item before,Item after)
    {
        var parts=new List<string>();
        if((before.PreConditionMode,before.PreConditionExpr,before.PreCode,before.PreConditionSummary)!=
           (after.PreConditionMode,after.PreConditionExpr,after.PreCode,after.PreConditionSummary))
        {
            string mode=after.PreConditionMode switch {"glow"=>"金光","require"=>"准入","branch"=>"分支",_=>"前置"};
            parts.Add(mode+(after.PreConditionSummary==""?"调整":"："+after.PreConditionSummary));
        }
        if((before.PostCode,before.PostConditionSummary)!=(after.PostCode,after.PostConditionSummary))
            parts.Add(after.PostConditionSummary==""?"后置调整":"后置："+after.PostConditionSummary);
        if(before.Png!=after.Png || before.Art!=after.Art)parts.Add("图标");
        if(before.Cost!=after.Cost)parts.Add($"费用 {before.Cost}→{after.Cost}");
        if(Encode(before.Effects)!=Encode(after.Effects))parts.Add("效果积木");
        if(Encode(before.Vars)!=Encode(after.Vars))parts.Add("动态变量");
        if(Encode(before.Moves)!=Encode(after.Moves))parts.Add("招式逻辑");
        if(Encode(before.Spawn)!=Encode(after.Spawn)||before.IsShared!=after.IsShared)parts.Add("出现条件");
        if(Encode(before.Pages)!=Encode(after.Pages))parts.Add("事件选项");
        if(parts.Count==0)parts.Add("调整属性或文案");
        string summary=string.Join(" · ",parts);
        return summary.Length>80?summary[..79]+"…":summary;
    }

    // The hidden set is re-checked by ID after applying the patch. A selected template can
    // become a real relic but cannot grant the model write access to other installed items.
    internal static bool SelectedEdit(IEnumerable<ItemRef> selected,StudioEdit edit)=>
        edit.Field=="$add" || edit.Kind=="template" || edit.Kind=="project" && edit.Field=="hiddenAncientTemplates" ||
        edit.Kind=="project" && edit.LocalValue!=null && edit.Field.StartsWith("ancientScenes.") && selected.Contains(new ItemRef("ancient",edit.Field.Split('.')[1])) ||
        selected.Contains(new ItemRef(edit.Kind,edit.Id));

    // Existing objects outside a selection are read-only. New powers/tokens must be dependencies.
    internal static void CheckSelection(Project before,Project after,ISet<ItemRef> selected,List<Change> changes)
    {
        var templates=GameDecompiler.VisibleTemplates(before).Where(t=>selected.Contains(new("template",t.Id))).ToArray();
        var hidden=before.HiddenAncientTemplates.ToHashSet();
        hidden.SymmetricExceptWith(after.HiddenAncientTemplates);
        foreach(string id in hidden)
        {
            var template=GameDecompiler.Presets.Single(t=>t.Id==id);
            if(!selected.Contains(new("template",id)) &&
               !before.Items.Any(i=>template.Matches(i) && selected.Contains(new("relic",i.Id))))
                throw Bad("未勾选的先古模板发生变化："+id);
        }
        foreach(var old in before.Items.Where(i=>!selected.Contains(new(i.Kind,i.Id))))
            if(Encode(old)!=Encode(after.Items.SingleOrDefault(i=>i.Id==old.Id)))throw Bad("未勾选的条目发生变化："+old.Id);
        foreach(var old in before.Powers.Where(i=>!selected.Contains(new("power",i.Id))))
            if(Encode(old)!=Encode(after.Powers.SingleOrDefault(i=>i.Id==old.Id)))throw Bad("未勾选的能力发生变化："+old.Id);
        var refs=new HashSet<string>(StringComparer.Ordinal);
        var promoted=after.Items.Where(i=>templates.Any(t=>t.Matches(i))).ToHashSet();
        if(templates.Any(t=>promoted.Count(t.Matches)>1))throw Bad("同一个内置模板不能重复加入。");
        foreach(var i in after.Items.Where(i=>selected.Contains(new(i.Kind,i.Id)) || promoted.Contains(i)))
        {
            foreach(var e in i.Effects.Concat(i.Pages.SelectMany(pg=>pg.Choices).SelectMany(c=>c.Effects)))refs.Add(e.Ref);
            foreach(var m in i.Moves){refs.Add(m.Buff);refs.Add(m.Debuff);}
            refs.UnionWith([i.Spawn.RequireRelic,i.Spawn.ForbidRelic,i.Spawn.RequireCard,i.Spawn.RequireCharacter]);
            foreach(var a in i.Pages.SelectMany(x=>x.Choices))refs.UnionWith([a.NeedRelic,a.ForbidRelic,a.NeedCard,a.NeedCharacter]);
            refs.UnionWith(i.StartingDeck);refs.UnionWith(i.StartingRelics);
        }
        foreach(var change in changes.Where(c=>c.Action=="新增"))
        {
            if(promoted.Any(i=>i.Id==change.Id && i.Kind==change.Kind))continue;
            if(change.Kind is not ("card" or "power" or "relic" or "character") || !refs.Contains("@"+change.Id))
                throw Bad("勾选范围外的新增项："+change.Id);
        }
    }

    // A single literal damage/block clause can safely follow the corresponding variable.
    // Never rewrite multi-hit, conditional, or manually scripted text.
    static void AlignText(Item i)
    {
        if(i.CustomOnPlayCode!=""||i.PreCode!=""||i.PostCode!=""||i.CustomPower!=null)return;
        for(int n=0;n<i.Effects.Count;n++)
        {
            var e=i.Effects[n];
            if(e.Op is not ("damage" or "block" or "aoe") || i.Effects.Count(x=>x.Op==e.Op)!=1)continue;
            string verb=e.Op=="block"?"获得":"造成",noun=e.Op=="block"?"格挡":"伤害";
            var m=System.Text.RegularExpressions.Regex.Match(i.Desc,
                "^"+verb+@"\s*(\d+)\s*点"+noun+@"(?:[，,（( ]*升级后?(?:为|变为)?\s*\d+\s*(?:点"+noun+@")?[）)]?)?[。！.]?$");
            if(m.Success)i.Desc=verb+" {"+ModCodeGenerator.Var(i,n)+":diff()} 点"+noun+"。";
        }
    }

    public static PatchResult Apply(Project original,string text,GameDecompiler game,bool allowDelete=true,ISet<ItemRef>? repairScope=null,ISet<ItemRef>? selected=null,string? request=null,StudioEdit[]? fileEdits=null)
    {
        var root=Parse(text);
        var project=StudioPatch.DeepCopy(original);
        var changes=new List<Change>();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ItemRef Target(JsonNode n)
        {
            var key=n.Deserialize<ItemRef>(Json)!;
            if(key.Kind=="ancient")StudioPatch.Act(key.Id);
            else
            {
                if(key.Kind is not ("power" or "framework" or "template")&&!Sections.ContainsValue(key.Kind))throw Bad("未知目标 "+key.Kind);
                Id(key.Id);
            }
            return key;
        }
        var jobs=root["iconJobs"]?.Deserialize<IconRequest[]>(Json)??[];
        if(jobs.Length!=0 && repairScope!=null)throw Bad("编译修复不能重新生成图片。");
        if(fileEdits is {Length:>0})
        {
            if(root.Any(k=>k.Key is not ("reply" or "focusTarget" or "iconJobs") && k.Value is not JsonArray {Count:0}))
                throw Bad("请只编辑工程副本或只返回补丁，不能重复写入。");
            if(repairScope!=null && fileEdits.Any(e=>e.Field is "$add" or "$delete" || !repairScope.Contains(new(e.Kind,e.Id))))
                throw Bad("工程副本包含修复范围之外的变更。");
            if(selected!=null && fileEdits.Any(e=>!SelectedEdit(selected,e)))
                throw Bad("工程副本包含勾选范围之外的变更。");
            project=StudioPatch.Apply(original,original,fileEdits,allowDelete);
            foreach(var g in fileEdits.GroupBy(e=>new ItemRef(e.Kind,e.Id)))
            {
                var key=g.Key;
                string name=project.Items.Concat(original.Items).FirstOrDefault(i=>i.Id==key.Id&&i.Kind==key.Kind)?.Zh??key.Id;
                string action=g.First().Field switch{"$add"=>"新增","$delete"=>"删除",_=>"修改"};
                if(action=="删除")seen.Add(key.Id);
                changes.Add(new(key.Kind,key.Id,name,action,"工作区回读"));
            }
        }
        var special=new HashSet<ItemRef>();
        foreach(string kind in new[]{"framework","ancient"})
        {
            if(root[kind=="framework"?"upsertFramework":"upsertAncients"] is not JsonArray rows)continue;
            foreach(var row in rows)
            {
                string id=row!["id"]!.GetValue<string>();
                var key=new ItemRef(kind,id);
                if(!special.Add(key) || selected!=null&&!selected.Contains(key) || repairScope!=null&&!repairScope.Contains(key))
                    throw Bad("重复或超出范围的补丁："+id);
                bool exists;
                if(kind=="framework")
                {
                    string code=row["code"]!.GetValue<string>();
                    exists=project.Framework.TryGetValue(Id(id),out var old);
                    if(old==code)continue;
                    project.Framework[id]=code;
                }
                else
                {
                    int act=StudioPatch.Act(id);
                    var old=project.AncientScenes.SingleOrDefault(s=>s.Act==act);
                    exists=old!=null;
                    var fields=row.AsObject();
                    fields.Remove("id");
                    var data=JsonSerializer.SerializeToNode(old??new AncientScene{Act=act},Json)!.AsObject();
                    Merge(data,fields);
                    var next=data.Deserialize<AncientScene>(Json)!;
                    if(old!=null)
                    {
                        if(Encode(old)==Encode(next))continue;
                        project.AncientScenes[project.AncientScenes.IndexOf(old)]=next;
                    }
                    else project.AncientScenes.Add(next);
                }
                if(!exists && repairScope!=null)throw Bad("修复不可新增："+id);
                changes.Add(new(kind,id,kind=="ancient"?$"第{id}章先古":id+".cs",exists?"修改":"新增"));
            }
        }
        if(root["modMetaPatch"] is JsonObject meta && meta.Count>0)
        {
            if(repairScope!=null || selected!=null && meta.Any(k=>k.Key!="hiddenAncientTemplates"))throw Bad("限定范围内不能改工程元数据");
            if(!allowDelete && meta.ContainsKey("hiddenAncientTemplates"))throw Bad("本轮未授权移除模板");
            var data=JsonSerializer.SerializeToNode(project,Json)!.AsObject();
            Merge(data,meta);
            project=data.Deserialize<Project>(Json)!;
            if(Encode(project)!=Encode(original))changes.Add(new("settings",project.Id,project.Name,"修改"));
        }
        if(root["upsertPowers"] is JsonArray powers)
        foreach(var n in powers)
        {
            var patch=n!.AsObject();
            var id=Id(patch["id"]!.GetValue<string>());
            if(!seen.Add(id))throw Bad("重复或冲突的 ID "+id);
            int index=project.Powers.FindIndex(x=>x.Id==id);
            if(repairScope!=null && (index<0||!repairScope.Contains(new("power",id))))throw Bad("修复范围外的能力 "+id);
            if(selected!=null && index>=0 && !selected.Contains(new("power",id)))throw Bad("未勾选的能力："+id);
            var prior=index<0?new ProjectPower{Id=id,Zh=id,En=id,Desc="可叠加的状态标记。",DescEn="A stackable status marker."}:project.Powers[index];
            var data=JsonSerializer.SerializeToNode(prior,Json)!.AsObject();
            Merge(data,patch);
            var next=data.Deserialize<ProjectPower>(Json)!;
            if(index>=0&&Encode(prior)==Encode(next))continue;
            if(index<0)project.Powers.Add(next);else project.Powers[index]=next;
            changes.Add(new("power",id,next.Zh,index<0?"新增":"修改"));
        }
        foreach(var (section,kind) in Sections)
        {
            if(root[section] is not JsonArray rows)continue;
            foreach(var n in rows)
            {
                var patch=n!.AsObject();
                string id=Id(patch["id"]!.GetValue<string>());
                if(!seen.Add(id))throw Bad("重复或冲突的 ID "+id);
                int index=project.Items.FindIndex(i=>i.Id.Equals(id,StringComparison.OrdinalIgnoreCase));
                var item=index<0?Blank(kind,id):project.Items[index];
                if(item.Kind!=kind||item.Id!=id)throw Bad("类型或 ID 大小写冲突："+id);
                if(repairScope!=null && (index<0||!repairScope.Contains(new(kind,id))))throw Bad("修复范围外的条目 "+id);
                if(selected!=null && index>=0 && !selected.Contains(new(kind,id)))throw Bad("未勾选的条目："+id);
                bool replace=patch["replaceArt"]?.GetValue<bool>()==true;
                bool explicitArt=selected==null && replace;
                bool icon=kind=="relic" && (patch.ContainsKey("png") || index>=0 && replace && patch.ContainsKey("art"));
                if(icon)
                {
                    if(repairScope!=null || index<0 || request==null || patch.ContainsKey("png") && patch.ContainsKey("art"))
                        throw Bad("本轮只能对已有遗物指定一种图标来源。");
                    string field=patch.ContainsKey("png")?"png":"art";
                    string value=patch[field]!.GetValue<string>();
                    patch.Remove(field);
                    foreach(var e in RelicIcons.Reference(original,id,field,value,game,request))
                        if(e.Field=="art")patch["art"]=Decode<string>(e.Value);
                        else patch["png"]=e.LocalValue;
                    explicitArt=true;
                }
                else if(kind=="relic" && index>=0)patch.Remove("art");
                patch.Remove("replaceArt");
                string? summary=patch["changeSummary"]?.GetValue<string>().Trim();
                patch.Remove("changeSummary");
                if((index>=0 && (item.Art.Length>0||item.Png.Length>0) && !explicitArt)||
                    repairScope!=null || string.IsNullOrWhiteSpace(patch["art"]?.GetValue<string>())) patch.Remove("art");
                if(kind=="card")
                {
                    int cost=patch["cost"]?.GetValue<int>()??item.Cost;
                    if(patch["upgradedCost"] is {} target)
                    {
                        int delta=checked(target.GetValue<int>()-cost);
                        if(patch["costUp"] is {} explicitDelta && explicitDelta.GetValue<int>()!=delta)
                            throw Bad(id+" 的升级后费用与增量矛盾：升级后费用应等于基础费用加增量");
                        patch["costUp"]=delta;
                        patch.Remove("upgradedCost");
                    }
                    if(request!=null && rows.Count==1 && System.Text.RegularExpressions.Regex.IsMatch(request,
                        @"升级后?(?:的)?(?:费用|能耗|费)(?:保持)?不变|费用升级后?(?:保持)?不变|\d+\s*费[，, ]*升级后?不变"))
                        patch["costUp"]=0;
                    if(cost< -1 || (long)cost+(patch["costUp"]?.GetValue<int>()??item.CostUp) is < -1 or > int.MaxValue)
                        throw Bad(id+" 的升级后费用不合法");
                }
                var obj=JsonSerializer.SerializeToNode(item,Json)!.AsObject();
                Merge(obj,patch);
                var next=obj.Deserialize<Item>(Json)!;
                if(index<0&&kind=="card")FillCard(next);
                if(kind=="event"&&patch.ContainsKey("pages"))
                {
                    if(next.Pages.Count==0)throw Bad(next.Zh+" 缺少开场剧情");
                    if(next.Pages[0].Choices.Count==0)next.Pages[0].Choices.Add(new(){Zh="离开",En="Leave",Next=-1});
                    foreach(var option in next.Pages.SelectMany(page=>page.Choices))
                        if(option.Next < -1 || option.Next>=next.Pages.Count)throw Bad(next.Zh+" 的「"+option.Zh+"」跳转目标不存在");
                }
                if(kind=="card" && (patch.ContainsKey("desc")||patch.ContainsKey("effects")))
                    AlignText(next);
                if(index<0 && (string.IsNullOrWhiteSpace(next.Zh)||string.IsNullOrWhiteSpace(next.En)))throw Bad(id+" 必须同时提供中英文名称");
                if(index<0)
                {
                    static bool Missing(string zh,string en)=>string.IsNullOrWhiteSpace(zh)||string.IsNullOrWhiteSpace(en);
                    if((kind is "card" or "relic" or "potion" or "character" && Missing(next.Desc,next.DescEn)) ||
                        next.Pages.Any(page=>Missing(page.Text,page.English)||page.Choices.Any(c=>Missing(c.Zh,c.En))) ||
                        next.Moves.Any(m=>Missing(m.Zh,m.En)))throw Bad(id+" 缺少必要的双语文案");
                }
                if(System.Text.RegularExpressions.Regex.IsMatch(next.CustomExtraMembers,@"\bclass\s+\w+\s*:\s*[\w.:]*PowerModel\b"))
                    throw Bad("请使用 customPower.members，不能在卡牌或遗物中嵌套 PowerModel");
                if(!icon && next.Png!=item.Png)throw Bad("请在换图时指定有效的遗物图片来源。");
                if(patch.ContainsKey("art") && !(kind switch{
                    "card"=>game.Cards,"relic"=>game.Relics,"monster"=>game.Scenes,"event"=>game.Events,"potion"=>game.Potions,"character"=>game.Characters,_=>Array.Empty<string>()
                }).Contains(next.Art))throw Bad("资源不在原版索引："+next.Art);
                if(index>=0 && Encode(item)==Encode(next))continue;
                if(index<0)project.Items.Add(next);else project.Items[index]=next;
                changes.Add(new(kind,id,next.Zh,index<0?"新增":"修改",summary is {Length:>0 and <=80}?summary:Describe(item,next)));
            }
        }
        if(root["deleteItems"] is JsonArray deletes)
        foreach(var n in deletes)
        {
            if(!allowDelete||repairScope!=null)throw Bad("本轮未授权删除，未提交任何变更");
            var key=Target(n!);
            if(selected!=null && !selected.Contains(key))throw Bad("不能删除未选项："+key.Id);
            if(key.Kind=="template")
            {
                string title=GameDecompiler.PresetName(key.Id);
                if(title=="" || !special.Add(key))throw Bad("未知或重复的先古模板："+key.Id);
                if(!project.HiddenAncientTemplates.Contains(key.Id))
                {
                    project.HiddenAncientTemplates.Add(key.Id);
                    changes.Add(new("template",key.Id,title,"隐藏"));
                }
                continue;
            }
            if(key.Kind is "framework" or "ancient")
            {
                if(!special.Add(key) || !(key.Kind=="framework"?project.Framework.Remove(key.Id):
                    project.AncientScenes.RemoveAll(s=>s.Act==StudioPatch.Act(key.Id))==1))
                    throw Bad("删除目标不存在或冲突："+key.Id);
                changes.Add(new(key.Kind,key.Id,key.Kind=="ancient"?$"第{key.Id}章先古":key.Id+".cs","删除"));
                continue;
            }
            if(key.Kind=="power")
            {
                var power=project.Powers.SingleOrDefault(w=>w.Id==key.Id);
                if(power==null||!seen.Add(key.Id))throw Bad("删除目标不存在或冲突："+key.Id);
                project.Powers.Remove(power);
                changes.Add(new("power",key.Id,power.Zh,"删除"));
                continue;
            }
            var old=project.Items.SingleOrDefault(i=>i.Id==key.Id&&i.Kind==key.Kind);
            if(old==null||!seen.Add(key.Id))throw Bad("删除目标不存在或冲突："+key.Id);
            project.Items.Remove(old);
            changes.Add(new(key.Kind,key.Id,old.Zh,"删除"));
        }
        ItemRef? focus=root["focusTarget"] is JsonNode dest?Target(dest):null;
        if(focus!=null && changes.Any(c=>c.Action=="删除" && c.Kind==focus.Kind && c.Id==focus.Id))focus=null;
        GameDecompiler.RememberReplacements(original,project);
        if(changes.Count>0)
        {
            ProjectCompletion.UnlinkRemoved(original,project);
            int cardsBefore=project.Items.Count,powersBefore=project.Powers.Count;
            ProjectCompletion.Apply(project,game);
            foreach(var card in project.Items.Skip(cardsBefore))changes.Add(new(card.Kind,card.Id,card.Zh,"补全"));
            foreach(var power in project.Powers.Skip(powersBefore))changes.Add(new("power",power.Id,power.Zh,"补全"));
            if(repairScope!=null && changes.Any(c=>c.Action=="补全"))
                throw Bad("补全项超出编译修复范围");
        }
        if(selected!=null)CheckSelection(original,project,selected,changes);
        if(focus!=null && !(focus.Kind switch{
            "power"=>project.Powers.Any(v=>v.Id==focus.Id),
            "framework"=>project.Framework.ContainsKey(focus.Id),
            "ancient"=>project.AncientScenes.Any(s=>s.Act==StudioPatch.Act(focus.Id)),
            _=>project.Items.Any(i=>i.Id==focus.Id&&i.Kind==focus.Kind)}))throw Bad("跳转目标不存在");
        ProjectStore.Check(project);
        if(changes.Count>0)_=new ModCodeGenerator(game,project).Generate(false);
        var reply=root["reply"]!.GetValue<string>();
        if(changes.Any(c=>c.Kind=="power"&&c.Action=="补全"))reply+=" 已补为可叠层标记，可在工程能力里添加触发效果。";
        return new(project,reply,changes,focus){IconJobs=jobs};
    }
}
