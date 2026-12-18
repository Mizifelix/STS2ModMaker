using static Maker.Core.Workspace;

namespace Maker.Core;

static partial class Smoke
{
    static async Task VariableChecks(GameDecompiler game,Func<string,object,Task<string>> api)
    {
        var legacy=Decode<Project>("""{"id":"VariableCheck","items":[{"kind":"card","id":"Blade","pool":"IroncladCardPool","zh":"刻印","en":"Brand"}]}""");
        Test(legacy.Items.Single().Vars.Count==0&&legacy.Powers.Count==0,"旧工程无 vars / powers 可读");
        var edit=CodexContract.Apply(legacy,"""
            {"reply":"联动","upsertCards":[{"id":"Blade","desc":"造成 {Damage:diff()} 点伤害，获得 {Bonus} 点格挡。","descEn":"Deal {Damage} damage and gain {Bonus:diff()} Block.",
             "vars":[{"name":"Bonus","amount":3,"up":2},{"name":"Damage","amount":7,"up":-1},{"name":"Rate","amount":1.25,"up":-0.5}],
             "effects":[{"op":"damage","amount":9,"up":4},{"op":"block","var":"Bonus"},{"op":"power","ref":"FrostMark","aim":"enemy","amount":2},
              {"op":"spawn","ref":"@IceShard","amount":1}],
             "customOnPlayCode":"DynamicVars[\"Uses\"].BaseValue += 1m;",
             "customExtraMembers":"public int CurrentBonus => DynamicVars[\"Bonus\"].IntValue;"}],
             "upsertRelics":[{"id":"Prism","zh":"棱镜","en":"Prism","desc":"获得 {Shield} 格挡。","descEn":"Gain {Shield} Block.",
              "vars":[{"name":"Shield","amount":4.5,"up":0}],"effects":[{"op":"block","var":"Shield"},{"op":"power","ref":"霜痕","aim":"all","amount":1}]}],
             "upsertMonsters":[{"id":"Crystal","zh":"晶灵","en":"Crystal","moves":[{"zh":"破晶","en":"Shatter","buff":"力量","debuff":"@FrostMark"}]}],
             "focusTarget":{"kind":"card","id":"Blade"}}
            """,game,false);
        var p=edit.Project;
        var blade=p.Items[0];
        Test(legacy.Items.Count==1 && legacy.Items[0].Vars.Count==0 && p.Powers.Single() is {Id:"FrostMark",Type:"Debuff"} &&
            p.Items.Single(i=>i.Id=="IceShard") is {Pool:"TokenCardPool",Rarity:"Token",Cost:0} &&
            p.Items[1].Effects.Last().Ref=="@FrostMark" && p.Items[2].Moves.Single().Buff=="StrengthPower" &&
            blade.Vars.Single(v=>v.Name=="Uses").Amount==0 && edit.Changes.Count(c=>c.Action=="补全")==2 &&
            !ProjectCompletion.Apply(p,game),"缺失引用补全：FrostMark、IceShard、代码变量，多处复用且幂等");
        var alternate=CodexContract.Apply(p,"""
            {"reply":"引用","upsertPowers":[{"id":"FrostMark","zh":"冰霜标记","type":"Debuff"}],
             "upsertCards":[{"id":"NewTarget","cost":2,"vars":[{"name":"Hits","amount":4,"up":1}]}]}
            """,game,false).Project;
        Test(alternate.Items.Last().Id=="NewTarget"&&alternate.Items.Last().Effects[0].Var=="Hits"&&alternate.Powers.Single().Zh=="冰霜标记",
            "工程能力 upsert 与不存在卡牌增量创建");
        try
        {
            CodexContract.Parse("""{"reply":"x","upsertCards":[{"id":"Blade","vars":[{"name":"bad-key","amount":2}]}]}""");
            throw new InvalidDataException("非法变量名未拒绝");
        }
        catch(ArgumentException){Note("PASS 拒绝非法变量名");}
        var fromWords=new Project{Id="InputCheck"};
        foreach(string description in new[]{"加强 寒光 卡 1费 造成9点伤害","新增成长卡 余烬 每次打出伤害+2","新增卡牌 雾雪 1费 施加2层不存在的新状态霜痕 并生成一张冰刺"})
            fromWords=CodexContract.Apply(fromWords,QuickCreation.TryCreate(fromWords,description)??throw new InvalidDataException(description),game,false).Project;
        string symbolic="新增成长卡 晨辉 造成3点伤害 升级+2 每次打出伤害+X";
        var builtIn=CodexContract.Apply(fromWords,QuickCreation.TryCreate(fromWords,symbolic)??throw new InvalidDataException(symbolic),game,false).Project.Items.Last();
        Test(builtIn.Vars.Any(v=>v.Name=="X"&&v.Amount==1)&&builtIn.Vars.Any(v=>v.Name=="Bonus"&&v.Up==2),"成长增量变量 X 与升级增量独立");
        Test(fromWords.Items[0].Zh=="寒光"&&fromWords.Items[0].Effects[0].Amount==9&&fromWords.Items[1].CustomOnPlayCode.Contains("+= 2m")&&
            fromWords.Powers.Single().Zh=="霜痕"&&fromWords.Items.Last().Zh=="冰刺","口语修改不存在的卡、成长、中文状态及衍生牌");
        // Simulate a manually entered reference; save must persist the new definitions, not just compile a transient copy.
        p.Powers.Clear();p.Items.RemoveAll(i=>i.Id=="IceShard");
        await api("save",new{project=p});
        p=Decode<Project>(await api("load",new{id=p.Id}));
        Test(p.Powers.Single().Id=="FrostMark"&&p.Items.Last().Id=="IceShard","手动保存补齐工程引用并回读");
        var result=Decode<BuildResult>(await api("build",new{project=p}));
        string Source(string name)=>File.ReadAllText(Path.Combine(result.Source,name+".cs"));
        string cs=Source("VariableCheck_Blade");
        Test(cs.Contains("new DynamicVar(\"Bonus\", 3m)")&&cs.Contains("DynamicVars[\"Bonus\"].UpgradeValueBy(2m);")&&
            cs.Contains("new DynamicVar(\"Rate\", 1.25m)")&&cs.Contains("UpgradeValueBy(-0.5m)")&&
            cs.Split("Var(\"Damage\",").Length==2&&cs.Contains("new DamageVar(\"Damage\", 7m, ValueProp.Move)")&&
            cs.Contains("DynamicVars[\"Damage\"].UpgradeValueBy(-1m)")&&Source("VariableCheck_Prism").Contains("new DynamicVar(\"Shield\", 4.5m)"),
            "DynamicVar Bonus 3→5、负增量、小数、内置去重与遗物变量");
        var models=GameDecompiler.DiscoverModels(Path.Combine(result.Folder,p.Id+".dll"));
        Test(models.Contains("VariableCheck_FrostMark:PowerModel")&&models.Contains("VariableCheck_IceShard:CardModel")&&
            cs.Contains("PowerCmd.Apply<VariableCheck_FrostMark>")&&cs.Contains("CreateCard<VariableCheck_IceShard>")&&
            Source("VariableCheck_Crystal").Contains("PowerCmd.Apply<VariableCheck_FrostMark>")&&
            Source("ModEntry").Contains("StrengthPower>().PackedIconPath"),"补全模型 DLL 元数据、引用及图标回退 "+string.Join(", ",models));
        var archive=new PckArchive(Path.Combine(result.Folder,p.Id+".pck"));
        foreach(string lang in new[]{"zhs","eng"})
        foreach(var (id,table) in new[]{("FrostMark","powers"),("IceShard","cards")})
        {
            var entries=Decode<Dictionary<string,string>>(archive.Text($"{p.Id}/localization/{lang}/{table}.json"));
            var key=GameDecompiler.Slug(p.Id+"_"+id);
            Test(entries[key+".title"].Length>0&&entries[key+".description"].Length>0,$"补全双语 {lang}/{table}.json · {key}");
        }
        Test(result.Files.Count==3&&result.Log.Contains("0 Warning(s)")&&result.Log.Contains("0 Error(s)")&&result.Deployment==null,
            "VariableCheck 真构建 0 Warning / 0 Error");
        Note(result.Log);
        var local=Cache("checks","install-test");
        var installed=ModBuilder.Install(result,local);
        Test(installed.StartsWith("已部署：",StringComparison.Ordinal)&&result.Files.All(f=>
            Hash(Path.Combine(local,p.Id,f.Name))==f.Sha256),"个人模式：隔离复制三件套 SHA256 相同");
        var wrong=result with {Files=[result.Files[0] with {Sha256="invalid"}]};
        try{ModBuilder.Install(wrong,local);throw new InvalidOperationException("未拒绝变更的产物");}
        catch(InvalidDataException){Note("PASS 直部署仍拦截变更产物");}
    }
}
