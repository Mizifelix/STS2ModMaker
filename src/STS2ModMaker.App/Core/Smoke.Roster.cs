using static Maker.Core.Workspace;
namespace Maker.Core;

static partial class Smoke
{
    static async Task RosterChecks(GameDecompiler game,ModBuilder builder,Func<string,object,Task<string>> call)
    {
        var hero=game.Resolve("character","Silent");
        var fire=game.Resolve("potion","FirePotion");
        Test(game.Characters.Length==6 && game.Potions.Contains(fire.Art) && game.Characters.Contains(hero.Art) &&
            new[]{hero,fire}.All(x=>x.Zh!="" && x.En!="") && game.Resolve("potionPool","SharedPotionPool").Zh!="","药水角色图像与双语索引");
        foreach(var m in new[]{hero,fire})
            Test((await call("texture",new{art=m.Art})).Contains("data"),"原版纹理 "+m.Name);
        var clone=Decode<Item>(await call("clone",new{full=hero.Full}));
        var potion=Decode<Item>(await call("clone",new{full=fire.Full}));
        Test(clone.StartingHp==70 && clone.StartingGold==99 && clone.StartingDeck.Count==12 && clone.StartingDeck.Count(s=>s=="StrikeSilent")==5 &&
            clone.StartingRelics.Single()=="RingOfTheSnake" && potion.Pool=="SharedPotionPool" && potion.Effects.Single().Amount==20 &&
            potion.Target=="AnyEnemy" && potion.Usage=="CombatOnly","原版药水与角色结构克隆");
        var auto=CodexContract.Apply(new Project{Id="RosterAuto"},"""
            {"reply":"配套角色","upsertPotions":[{"id":"Spark","zh":"星辉","en":"Spark","desc":"回复生命","descEn":"Heal","usage":"AnyTime","target":"Self","pool":"@Dawn","effects":[{"op":"heal","amount":3}]}]}
            """,game,false).Project;
        var generated=auto.Items.Single(i=>i.Kind=="character");
        Test(generated.Id=="Dawn" && generated.StartingRelics.Count>0 && generated.StartingDeck.Count>0 &&
            !ProjectCompletion.Apply(auto,game),"缺失专属池自动创建角色");
        var p=new Project{Id="RosterCheck"};
        foreach(string text in new[]{"新增药水 液态星辉 稀有 战斗使用 获得2点能量抽3张牌","新增角色 星行者 生命82 金币112 能量4 模板静默猎手"})
        {
            var response=CodexContract.Apply(p,QuickCreation.TryCreate(p,text)??throw new InvalidDataException(text),game,false);
            p=response.Project;
            Test(response.Focus?.Kind==p.Items.Last().Kind,"本地模板焦点 "+p.Items.Last().Kind);
        }
        Test(p.Items[0].Zh=="液态星辉" && p.Items[0].Rarity=="Rare" && p.Items[0].Effects.Select(e=>e.Amount).SequenceEqual([2,3]) &&
            p.Items[1].StartingHp==82 && p.Items[1].StartingGold==112 && p.Items[1].MaxEnergy==4 && p.Items[1].TemplateCharacter=="Silent","药水角色口语模板");
        var deleted=CodexContract.Apply(p,Encode(new{reply="删除",deleteItems=p.Items.Select(i=>new{i.Kind,i.Id})}),game,true);
        Test(deleted.Project.Items.Count==0,"药水角色授权删除");
        p.Items.AddRange([potion,clone]);
        potion.Png=Artwork.Relic;clone.Png=Artwork.Card;
        var edited=CodexContract.Apply(p,"""
            {"reply":"编队","upsertCharacters":[{"id":"MySilent","startingDeck":["StrikeSilent","@Blade","@Blade"],"startingRelics":["@Locket"]}],
            "upsertPotions":[{"id":"MyFirePotion","pool":"@MySilent","vars":[{"name":"Spark","amount":3}],"effects":[{"op":"damage","var":"Spark"},{"op":"power","aim":"enemy","ref":"@Haze","amount":2},{"op":"spawn","amount":1,"ref":"@Blade"}],"customOnUseCode":"await PlayerCmd.GainEnergy(1m, Owner);"}]}
            """,game,false);
        p=edited.Project;
        foreach(var item in p.Items.Where(x=>x.Kind is "card" or "relic"))item.Pool="@MySilent";
        Test(p.Items[2].Png==potion.Png && p.Items[3].Png==clone.Png && p.Items.Count==6 && p.Powers.Single().Id=="Haze","药水角色护图与卡牌遗物能力补全");
        var b=await builder.Build(p,true);
        Note(b.Log);
        Test(b.Files.Count==3 && b.Log.Contains("0 Warning(s)") && b.Log.Contains("0 Error(s)"),"RosterCheck 真构建 0 Warning / 0 Error");
        var types=GameDecompiler.DiscoverModels(Path.Combine(b.Folder,p.Id+".dll"));
        foreach(string name in new[]{"MyFirePotion:PotionModel","MySilent:CharacterModel","MySilentCardPool:CardPoolModel","MySilentRelicPool:RelicPoolModel","MySilentPotionPool:PotionPoolModel","Blade:CardModel","Locket:RelicModel"})
            Test(types.Contains("RosterCheck_"+name),"药水角色元数据 "+name);
        string Read(string file)=>File.ReadAllText(Path.Combine(b.Source,file+".cs"));
        string entry=Read("ModEntry");
        Test(entry.Contains("nameof(ModelDb.AllCharacters)") && new[]{"Card","Relic","Potion"}.All(n=>entry.Contains("AddModelToPool<RosterCheck_MySilent"+n+"Pool,")) &&
            Read("RosterCheck_MySilent").Contains("ModelDb.Card<RosterCheck_Blade>()") && Read("RosterCheck_MyFirePotion").Contains("new DynamicVar(\"Spark\", 3m)"),
            "专属三池注册、选人注入、初始牌组和药水变量");
        var archive=new PckArchive(Path.Combine(b.Folder,p.Id+".pck"));
        foreach(string lang in new[]{"zhs","eng"})
        foreach(var i in p.Items.Skip(2).Take(2))
        {
            string table=i.Kind+"s.json",key=GameDecompiler.Slug(p.Id+"_"+i.Id);
            var data=Decode<Dictionary<string,string>>(archive.Text(p.Id+"/localization/"+lang+"/"+table));
            Test(data[key+".title"].Length>0 && data[key+".description"].Length>0 &&
                archive.Read(p.Id+"/art/"+i.Id+".png").SequenceEqual(Convert.FromBase64String(i.Png)) &&
                archive.Read(p.Id+"/art/"+i.Id+".ctex").AsSpan(0,4).SequenceEqual("GST2"u8),"药水角色双语与贴图 "+lang+"/"+table);
        }
        Test(archive.Text("RosterCheck/art/MySilent_select.tscn").Contains("char_select_bg_silent.tscn"),"立绘复用角色场景");
    }
}
