using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using static Maker.Core.Workspace;

namespace Maker.Core;

record Model(string Kind, string Name, string Full, string Key, string Zh, string En, string Doc, string[] Values,string Art="");
record Loc(string Table,string Key,string Zh,string En);
record IndexFile(string Stamp,List<Model> Models,Dictionary<string,string> Sources);
sealed partial class GameDecompiler(ChildRunner child)
{
    public PckArchive Archive { get; private set; } = null!;
    public List<Model> Models => index.Models;
    public string[] Scenes { get; private set; } = [];
    public string[] Cards { get; private set; } = [];
    public string[] Relics { get; private set; } = [];
    public string[] Potions { get; private set; } = [];
    public string[] Characters { get; private set; } = [];
    public static readonly string[] Playable=["Ironclad","Silent","Defect","Regent","Necrobinder","Fool"];
    public static string Portrait(string name)=>"images/packed/character_select/char_select_"+name.ToLowerInvariant()+".png";
    public string[] Events { get; private set; } = [];
    public List<Loc> Locales { get; private set; } = [];
    IndexFile index = null!;
    internal static GameDecompiler ForCheck()=>new(new ChildRunner(CancellationToken.None)){index=new("offline",[],[])};
    readonly SemaphoreSlim mutex = new(1);
    static readonly string file = Cache("game_index.json");
    static readonly Dictionary<string,string> kinds = new() {
        ["CardModel"]="card",["RelicModel"]="relic",["EventModel"]="event",["MonsterModel"]="monster",
        ["PotionModel"]="potion",["CharacterModel"]="character",["EncounterModel"]="encounter",["PowerModel"]="power",["ActModel"]="act",
        ["CardPoolModel"]="cardPool",["RelicPoolModel"]="relicPool",["PotionPoolModel"]="potionPool"
    };
    public static string Slug(string raw) => Regex.Replace(Regex.Replace(raw.Trim(),@"([A-Za-z0-9]|\G(?!^))([A-Z])","$1_$2")
        .ToUpperInvariant(),@"[^A-Z0-9_]","");
    public async Task Scan(bool force=false)
    {
        await mutex.WaitAsync();
        try
        {
            signatures=new(ReadSignatures);
            Archive = new(Pck);
            string[] Paths(string prefix,string suffix) => Archive.Entries.Keys.Where(k=>k.StartsWith(prefix,StringComparison.Ordinal) && k.EndsWith(suffix,StringComparison.Ordinal)).Order().ToArray();
            Cards = Paths("images/atlases/card_atlas.sprites/",".tres");
            Relics = Paths("images/atlases/relic_atlas.sprites/",".tres");
            Potions=Paths("images/potions/large/",".png.import").Select(k=>k[..^7]).ToArray();
            Characters=Playable.Select(Portrait).Where(k=>Archive.Entries.ContainsKey(k+".import")).ToArray();
            Events = Paths("images/events/",".png.import").Select(k=>k[..^7]).ToArray();
            Scenes = Paths("scenes/creature_visuals/",".tscn").Where(k=>{
                var scene = Archive.Text(k);
                return scene.Contains("NCreatureVisuals.cs") && new[]{"Visuals","Bounds","CenterPos","IntentPos"}.All(n=>
                    Regex.IsMatch(scene,@"(?s)\[node name="""+n+@"""[^\]]*\][^\[]*unique_name_in_owner = true"));
            }).ToArray();
            var map = new Dictionary<(string,string),Loc>();
            foreach(var lang in new[]{"zhs","eng"})
            foreach(var path in Paths("localization/"+lang+"/",".json"))
            {
                var table = Path.GetFileNameWithoutExtension(path);
                using var doc = JsonDocument.Parse(Archive.Text(path),new JsonDocumentOptions { AllowTrailingCommas=true });
                if (doc.RootElement.ValueKind!=JsonValueKind.Object) continue;
                foreach(var p in doc.RootElement.EnumerateObject())
                {
                    if(p.Value.ValueKind!=JsonValueKind.String) continue;
                    string value=p.Value.GetString()!;
                    var key=(table,p.Name);
                    map[key]=lang=="zhs"?new(table,p.Name,value,""):new(table,p.Name,map.GetValueOrDefault(key)?.Zh??"",value);
                }
            }
            Locales = [..map.Values];
            var xml = Path.Combine(Data,"sts2.xml");
            string stamp = $"v6:{Hash(Dll)}:{Hash(xml)}:{File.GetLastWriteTimeUtc(Pck).Ticks}:{Archive.DirectoryOffset}";
            if(!force && File.Exists(file))
            {
                index=Decode<IndexFile>(File.ReadAllText(file));
                if(index.Stamp==stamp) return;
            }
            var docs = XDocument.Load(xml).Descendants("member").Where(x=>x.Attribute("name")!.Value.StartsWith("T:"))
                .ToDictionary(x=>x.Attribute("name")!.Value[2..],x=>Regex.Replace(x.Element("summary")?.Value??"",@"\s+"," ").Trim());
            var models = new List<Model>();
            using var dll = File.OpenRead(Dll);
            using var pe = new PEReader(dll);
            var md = pe.GetMetadataReader();
            string Name(StringHandle h) => md.GetString(h);
            foreach(var h in md.TypeDefinitions)
            {
                var t=md.GetTypeDefinition(h);
                string name=Name(t.Name), ns=Name(t.Namespace), full=ns+"."+name;
                var enclosing=t;
                while(enclosing.IsNested)
                {
                    enclosing=md.GetTypeDefinition(enclosing.GetDeclaringType());
                    ns=Name(enclosing.Namespace);
                    full=ns+"."+Name(enclosing.Name)+"+"+full[(full.IndexOf('.')+1)..];
                }
                if(!ns.StartsWith("MegaCrit.Sts2.",StringComparison.Ordinal) || name.Contains('`') || name.Contains('<')) continue;
                var parent=t.BaseType;
                string? kind=null;
                if (parent.Kind==HandleKind.TypeReference && Name(md.GetTypeReference((TypeReferenceHandle)parent).Name)=="Enum") kind="enum";
                else if((t.Attributes & TypeAttributes.Abstract)==0)
                {
                    while(!parent.IsNil && parent.Kind==HandleKind.TypeDefinition)
                    {
                        var b=md.GetTypeDefinition((TypeDefinitionHandle)parent);
                        if(kinds.TryGetValue(Name(b.Name),out kind)) break;
                        parent=b.BaseType;
                    }
                }
                if(t.IsNested && kind==null) continue;
                kind ??= "class";
                string[] values = kind=="enum"?t.GetFields().Select(x=>md.GetFieldDefinition(x)).Where(x=>x.Attributes.HasFlag(FieldAttributes.Literal)).Select(x=>Name(x.Name)).ToArray():[];
                string key=Slug(name);
                map.TryGetValue((kind+"s",key+(kind=="monster"?".name":".title")),out Loc? loc);
                if(loc==null && kind=="event")map.TryGetValue(("ancients",key+".title"),out loc);
                string art=kind switch {
                    "potion"=>Potions.FirstOrDefault(s=>Path.GetFileNameWithoutExtension(s)==key.ToLowerInvariant())??"",
                    "character" when Characters.Contains(Portrait(name))=>Portrait(name),
                    "character" when name is "RotatingCharacter" or "RandomCharacter"=>Portrait(name[..^9]),_=>""};
                if(kind=="potionPool" && name.EndsWith("PotionPool"))
                {
                    string who=name[..^10];
                    if(map.TryGetValue(("characters",Slug(who)+".title"),out var hero))
                        loc=new("potionPools",key,hero.Zh+"药水池",hero.En+" Potions");
                    else
                    {
                        string title=who switch {"Shared"=>"通用","Event"=>"事件","Token"=>"衍生","Mock"=>"测试","Deprecated"=>"已弃用",_=>who};
                        loc=new("potionPools",key,title+"药水池",who+" Potions");
                    }
                }
                models.Add(new(kind,name,full,key,loc?.Zh??"",loc?.En??"",docs.GetValueOrDefault(full,""),values,art));
            }
            index = new(stamp,models.OrderBy(m=>m.Name).ToList(),new());
            Write(file,Encode(index));
        }
        finally { mutex.Release(); }
    }

    string? CachedSource(Model m)
    {
        var type=m.Full.Split('+')[0];
        int separator=type.LastIndexOf('.');
        var path=Cache("decompiled",index.Stamp.Split(':')[1],type[..separator],type[(separator+1)..]+".cs");
        return File.Exists(path)?File.ReadAllText(path):null;
    }

    static string Decompiler()
    {
        string tools=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".dotnet","tools");
        foreach(string dir in new[]{tools}.Concat((Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator)))
        {
            if(!Path.IsPathFullyQualified(dir))continue;
            string file=Path.Combine(dir,"ilspycmd.exe");
            if(File.Exists(file))return file;
        }
        // Some global tool versions install a .cmd shim. Run the installed native apphost directly.
        string store=Path.Combine(tools,".store","ilspycmd");
        if(Directory.Exists(store))
        {
            var versions=Directory.EnumerateDirectories(store)
                .Where(dir=>Version.TryParse(Path.GetFileName(dir),out _))
                .OrderByDescending(dir=>Version.Parse(Path.GetFileName(dir)));
            foreach(string dir in versions)
            {
                var exe=Directory.EnumerateFiles(dir,"ilspycmd.exe",SearchOption.AllDirectories)
                    .FirstOrDefault(path=>!path.Contains(@"\win-arm64\",StringComparison.OrdinalIgnoreCase));
                if(exe!=null)return exe;
            }
        }
        throw new FileNotFoundException("查看原型源码需要 ILSpy。请在终端运行 dotnet tool install --global ilspycmd，安装后重开工坊。");
    }

    public async Task RefreshSources()
    {
        await Scan(true);
        var hash=index.Stamp.Split(':')[1];
        var destination=Cache("decompiled",hash);
        if(Directory.Exists(destination))return;
        var temp=Directory.CreateDirectory(Cache("decompiled","work-"+Guid.NewGuid().ToString("N"))).FullName;
        await child.Run(Decompiler(),Root,"--disable-updatecheck","-p","-o",temp,Dll);
        if(Hash(Dll)!=hash)throw new InvalidOperationException("游戏已更新，请重新索引。");
        Directory.Move(temp,destination);
    }

    public async Task<string> Source(string full)
    {
        await mutex.WaitAsync();
        try
        {
            var model = Models.Single(x=>x.Full==full);
            if(CachedSource(model) is {} cached)return cached;
            if(index.Sources.TryGetValue(full,out string? src))return src;
            src=await child.Run(Decompiler(),Root,"--disable-updatecheck","-t",model.Full,Dll);
            index.Sources[full]=src;
            Write(file,Encode(index));
            return src;
        }
        finally {mutex.Release();}
    }

    public Model Resolve(string kind,string name) => Models.SingleOrDefault(x=>x.Kind==kind && x.Name==name)
        ?? throw new ArgumentException($"索引中没有 {kind} / {name}");
    public object Catalog() => new {
        ancientTemplates=Presets.Select(t=>new{t.Id,t.Zh}),
        models=Models.Select(m=> new{m.Kind,m.Name,m.Full,m.Zh,m.En,m.Doc,m.Values,m.Art,eventInfo=Describe(m)}),
        potions=Potions,characters=Characters,templates=Playable,scenes=Scenes,cards=Cards,relics=Relics,events=Events,paths=Archive.Entries.Count,locales=Locales.Count,
        counts=Models.GroupBy(m=>m.Kind).ToDictionary(x=>x.Key,x=>x.Count())
    };
    public object Search(string kind,string query,int offset)
    {
        bool Has(string s) => s.Contains(query,StringComparison.OrdinalIgnoreCase);
        if(kind=="path") return Archive.Entries.Where(x=>Has(x.Key)).Skip(offset).Take(150).Select(x=>new{key=x.Key,size=x.Value.Length});
        return Locales.Where(x=>Has(x.Key)||Has(x.Table)||Has(x.Zh)||Has(x.En)).Skip(offset).Take(150);
    }

    // Structural import only: never emit original methods, illustrations or story text.
    public async Task<Item> Clone(string full)
    {
        var m=Models.Single(x=>x.Full==full);
        var src=await Source(full);
        string Get(string re,string otherwise="") => Regex.Match(src,re) is {Success:true} match ? match.Groups[1].Value : otherwise;
        int Num(string re,int otherwise=0) => int.TryParse(Get(re), out var v)?v:otherwise;
        string Art(IEnumerable<string> paths) => paths.FirstOrDefault(p=>Path.GetFileNameWithoutExtension(p)==m.Key.ToLowerInvariant())??"";
        var i=new Item {Kind=m.Kind,Id="My"+m.Name,Zh="新作 · "+(m.Zh.Length>0?m.Zh:m.Name),En="New "+m.Name,Source=full,
            Notes="仅导入可识别的参数与结构，无法静态确定的字段使用模板值。请对照原型源码核对数值、池、章节、分支和特殊逻辑，另写原创文案。"};
        if(Describe(m) is {Acts.Length:>0} info)i.Acts=[..info.Acts];
        else if(m.Kind is "encounter" or "event")
        {
            var acts=new List<string>();
            foreach(var act in Models.Where(t=>t.Kind=="act" && t.Name!="DeprecatedAct"))
                if((await Source(act.Full)).Contains($"ModelDb.{(m.Kind=="event"?"Event":"Encounter")}<{m.Name}>()")) acts.Add(act.Name);
            if(acts.Count>0) i.Acts=acts;
        }
        switch (m.Kind)
        {
            case "character":
                if(!Playable.Contains(m.Name))throw new ArgumentException("请选择可游玩的角色模板。");
                i.TemplateCharacter=m.Name;i.Art=m.Art;
                i.StartingHp=Num(@"StartingHp => (\d+)",80);
                i.StartingGold=Num(@"StartingGold => (\d+)",99);
                i.MaxEnergy=Num(@"MaxEnergy => (\d+)",3);
                i.BaseOrbSlots=Num(@"BaseOrbSlotCount => (\d+)");
                List<string> Picks(string field,string kind)=>Regex.Matches(Get(field+@" => ([^;]+)"),@"ModelDb\."+kind+@"<(\w+)>").Select(x=>x.Groups[1].Value).ToList();
                i.StartingDeck=Picks("StartingDeck","Card");i.StartingRelics=Picks("StartingRelics","Relic");
                i.Title=i.Zh;i.TitleEn=i.En;
                i.Desc="以"+m.Zh+"为模板的旅人。";i.DescEn="A traveler inspired by "+m.En+".";
                i.PoolColor=m.Name switch{"Silent"=>"#4FBD7B","Defect"=>"#55B2EF","Regent"=>"#E4A755","Necrobinder"=>"#B088E0","Fool"=>"#93AC63",_=>"#D62000"};
                break;
            case "potion":
            case "card":
            case "relic":
                bool card=i.Kind=="card";
                i.Art=Art(card?Cards:Relics);
                i.Rarity=Get(@"(?:Card|Relic|Potion)Rarity\.(\w+)","Common");
                if(m.Kind=="potion")
                {
                    i.Art=m.Art;
                    i.Target=Get(@"TargetType\.(\w+)","Self");
                    i.Usage=Get(@"PotionUsage\.(\w+)","CombatOnly");
                    i.Pool="SharedPotionPool";
                    foreach(var pool in Models.Where(x=>x.Kind=="potionPool"&&x.Name is not ("DeprecatedPotionPool" or "MockPotionPool")).OrderBy(x=>x.Name!="SharedPotionPool"))
                        if((await Source(pool.Full)).Contains($"ModelDb.Potion<{m.Name}>()")){i.Pool=pool.Name;break;}
                    if(i.Usage=="Automatic"){i.Usage="CombatOnly";i.Notes+=" 原型为被动药水，已切至战斗主动使用，须手动补充特殊触发器。";}
                }
                else if(card)
                {
                    i.Type=Get(@"CardType\.(\w+)","Skill");
                    i.Cost=Num(@": base\((-?\d+)",1);
                    i.CostUp=Num(@"EnergyCost\.UpgradeBy\((-?\d+)");
                    i.Target=Get(@"TargetType\.(\w+)","Self");
                    i.Keywords=Regex.Matches(Get(@"CanonicalKeywords => ([^;]+)"),@"CardKeyword\.(\w+)").Select(x=>x.Groups[1].Value).Distinct().ToList();
                    var prefix=i.Art.Split('/').Reverse().Skip(1).FirstOrDefault();
                    i.Pool=Models.FirstOrDefault(x=>x.Kind=="cardPool" && x.Name.Equals(prefix+"CardPool",StringComparison.OrdinalIgnoreCase))?.Name??"ColorlessCardPool";
                }
                else
                {
                    i.Pool="SharedRelicPool";
                    i.Counter=src.Contains("ShowCounter => true");
                    i.Hook=Get(@"override (?:async )?Task (AfterObtained|BeforeCombatStart|AfterCombatEnd|AfterRoomEntered|AfterCardPlayed|AfterPlayerTurnStart)\(","BeforeCombatStart");
                }
                foreach(Match v in Regex.Matches(src,@"new (Damage|Block|Cards|Heal|HpLoss|Energy|Power)Var(?:<(\w+)>)?\((-?\d+)m?\b"))
                {
                    string varName=v.Groups[1].Value, power=v.Groups[2].Value;
                    string op=varName switch { "Damage"=>i.Target=="AllEnemies"?"aoe":"damage","Cards"=>"draw","HpLoss"=>"loseHp",_=>varName.ToLowerInvariant() };
                    string prop=power.Length>0?power.Replace("Power",""):varName;
                    i.Effects.Add(new(){Op=op,Amount=int.Parse(v.Groups[3].Value),Ref=power,Up=Num(@"DynamicVars\."+prop+@"\.UpgradeValueBy\((-?\d+)"),Aim=i.Kind=="potion" && i.Target=="AnyEnemy" || src.Contains("cardPlay.Target")&&Regex.IsMatch(src,@"Apply<"+power+@">\([^;]*cardPlay.Target")?"enemy":"self"});
                }
                string Description(bool zh) => string.Join("\n",i.Effects.Select((e,n)=>{
                    var key=ModCodeGenerator.Var(i,n);
                    string amount="{"+key+":diff()}";
                    return e.Op switch {
                        "damage"=>zh?$"造成 {amount} 点伤害。":$"Deal {amount} damage.",
                        "aoe"=>zh?$"对所有敌人造成 {amount} 点伤害。":$"Deal {amount} damage to all enemies.",
                        "block"=>zh?$"获得 {amount} 点格挡。":$"Gain {amount} Block.",
                        "draw"=>zh?$"抽 {amount} 张牌。":$"Draw {amount} cards.",
                        "energy"=>zh?$"获得 {amount} 点能量。":$"Gain {amount} energy.",
                        "heal"=>zh?$"回复 {amount} 点生命。":$"Heal {amount} HP.",
                        "loseHp"=>zh?$"失去 {amount} 点生命。":$"Lose {amount} HP.",
                        _=>zh?$"施加 {amount} 层{Resolve("power",e.Ref).Zh}。":$"Apply {amount} {e.Ref}."
                    };
                }));
                i.Desc=Description(true);i.DescEn=Description(false);
                break;
            case "monster":
                i.Art=Art(Scenes);
                if(i.Art.Length==0) i.Art=Scenes.First(k=>k.EndsWith("/leaf_slime_s.tscn"));
                int Stat(string name,int fallback) => Num(@"\b"+name+@" => (?:AscensionHelper\.[^;]+, )?(\d+)",fallback);
                i.HpMin=Stat("MinInitialHp",24);
                i.HpMax=Stat("MaxInitialHp",i.HpMin);
                i.Pattern=src.Contains("RandomBranchState")?"random":"cycle";
                foreach(Match v in Regex.Matches(src,"new MoveState\\(\"([^\"]+)\"([^;]*)"))
                {
                    var def=v.Groups[2].Value;
                    string attack=Regex.Match(def,@"AttackIntent\((\w+)").Groups[1].Value;
                    int dmg=int.TryParse(attack,out int n)?n:attack.Length==0?0:Stat(attack,5);
                    i.Moves.Add(new(){Zh="招式 "+(i.Moves.Count+1),En=v.Groups[1].Value,Damage=dmg,
                        Hits=int.TryParse(Regex.Match(def,@"MultiAttackIntent\(\w+, (\d+)").Groups[1].Value,out int hits)?hits:1,
                        Block=def.Contains("DefendIntent")?5:0, Buff=def.Contains("BuffIntent")?"StrengthPower":"",Debuff=def.Contains("DebuffIntent")?"WeakPower":""});
                }
                if(i.Moves.Count==0) i.Moves.Add(new());
                break;
            case "event":
                i.Art=Art(Events);
                var pages=Locales.Where(l=>l.Table=="events" && l.Key.StartsWith(m.Key+".pages.") && l.Key.EndsWith(".description")).ToList();
                var groups=pages.GroupBy(l=>l.Key.Split('.')[2]).OrderBy(g=>g.Key!="INITIAL").ToList();
                foreach(var group in groups)
                {
                    var p=new Page { Text="页面 · "+group.Key,English=group.Key };
                    foreach (var option in group.Where(l=>l.Key.Contains(".options.")))
                    {
                        string key=option.Key[..^12];
                        string method=Get("new EventOption\\(this, (\\w+), \""+Regex.Escape(key)+"\"");
                        var choice=new Choice{Zh="分支 "+(p.Choices.Count+1),En=option.Key.Split('.')[4]};
                        if(method!="")
                        {
                            string body=Get(@"(?ms)Task "+method+@"\(\)\s*\{(.*?)^\t\}");
                            string next=Regex.Match(body,@"SetEvent(?:Finished|State).*?\.pages\.(\w+)\.description").Groups[1].Value;
                            choice.Next=groups.FindIndex(g=>g.Key==next);
                            foreach(Match call in Regex.Matches(body,@"(?:Player|Creature)Cmd\.(LoseGold|GainGold|Heal|Damage|GainMaxHp|LoseMaxHp)\([^;]*?DynamicVars\.(\w+)\."))
                            {
                                string op=call.Groups[1].Value switch {"LoseGold"=>"loseGold","GainGold"=>"gold","Heal"=>"heal","Damage"=>"loseHp","GainMaxHp"=>"maxHp",_=>"loseMaxHp"};
                                int amount=Num(@"new "+call.Groups[2].Value+@"Var\((\d+)");
                                if(amount==0 || op=="loseHp"&&!body.Contains("ValueProp.Unblockable"))continue;
                                choice.Effects.Add(new(){Op=op,Amount=amount});
                                if(op=="loseGold") choice.NeedGold=amount;
                            }
                        }
                        p.Choices.Add(choice);
                    }
                    i.Pages.Add(p);
                }
                if(i.Pages.Count==0) i.Pages.Add(new());
                if(i.Pages[0].Choices.Count==0) i.Pages[0].Choices.Add(new());
                break;
            case "encounter":
                i.Room=Get(@"RoomType\.(\w+)","Monster");
                i.Team=Regex.Matches(src,@"ModelDb\.Monster<(\w+)>\(\)\.ToMutable").Select(x=>x.Groups[1].Value).Take(4).ToList();
                if(i.Team.Count==0) i.Team=Regex.Matches(src,@"ModelDb\.Monster<(\w+)>").Select(x=>x.Groups[1].Value).Distinct().Take(4).ToList();
                break;
            default:throw new ArgumentException("仅支持七类可编辑模型");
        }
        return i;
    }
}
