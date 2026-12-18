using static Maker.Core.Workspace;
namespace Maker.Core;

static partial class Smoke
{
    // Deliberately change the effect, both labels and the art on the very same ID.
    internal static Project AncientFixture()
    {
        var project=GameDecompiler.Templates("CanvasCheck");
        var coin=project.Items.Single(i=>i.Zh=="幸运硬币");
        coin.Png=Artwork.Relic;
        coin.Desc=coin.DescEn=coin.Desc.Replace("25金币","35金币");
        coin.CustomExtraMembers=coin.CustomExtraMembers.Replace("+25","+35").Replace("GainGold(25m","GainGold(35m");
        project.AncientScenes.Add(new(){Act=1,Name="测试引路人",Background=Artwork.Card,Portrait=Artwork.Relic});
        project.AncientScenes.Add(new(){Act=2,Name="潮汐旅人"});
        return project;
    }

    static async Task VerifyAncientEdits(GameDecompiler game,BuildResult baseline)
    {
        var source=AncientFixture();
        var store=new ProjectStore(Cache("checks","scene-projects"));
        store.Save(source);
        var saved=store.Load(source.Id);
        Test(Encode(saved)==Encode(source),"工作台 分章场景、图标、机制保存再打开完全一致");
        var input=Encode(saved);
        var updated=AncientPlay.Compose(saved);
        Test(Encode(saved)==input && updated.Items.Single(i=>i.Zh=="幸运硬币").CustomExtraMembers.Contains("GainGold(35m"),
            "工作台 先古使用工程快照而非内置 25 金币，不改原工程");
        var builder=new ModBuilder(game,new ChildRunner(CancellationToken.None),Cache("scene-checks"));
        var edited=await builder.Build(updated,true);
        var mods=Cache("scene-checks","mods");
        ModBuilder.Install(baseline,mods);
        ModBuilder.Install(edited,mods);
        var target=Path.Combine(mods,edited.Id);
        Test(edited.Files.All(f=>Hash(Path.Combine(target,f.Name))==f.Sha256) &&
             edited.Files.Count(f=>baseline.Files.Single(b=>b.Name==f.Name).Sha256!=f.Sha256)==2,
             "工作台 隔离替换 DLL/PCK 确有变化，三文件部署回读一致");
        var receipt=AncientPlay.Capture(updated,edited);
        var log=Cache("scene-checks","test-load.log");
        Test(AncientPlay.Inspect(updated,receipt,target,log,null).EndsWith("游戏未运行") &&
             AncientPlay.Inspect(AncientPlay.Compose(new Project()),receipt,target,log,null).Contains("重新替换"),
             "工作台 生效检查区分已部署和工程又变更");
        var start=Directory.GetFiles(target).Max(File.GetLastWriteTimeUtc).AddSeconds(1);
        File.WriteAllText(log,"[INFO] Finished mod initialization for '尖塔工坊 · 先古三章' (SpireWorkshopAncients).");
        File.SetLastWriteTimeUtc(log,start.AddSeconds(2));
        string actual=AncientPlay.Inspect(updated,receipt,target,log,start);
        Note("模拟载入回读："+actual);
        Test(actual.Contains("本次启动已加载") &&
             !AncientPlay.Inspect(updated,receipt,target,log,start.AddMinutes(1)).Contains("本次启动已加载"),
             "工作台 模拟日志只有匹配当前游戏进程与部署时间才确认加载");
        var pack=new PckArchive(Path.Combine(target,edited.Id+".pck"));
        string prefix=edited.Id+"/art/";
        var coin=updated.Items.Single(i=>i.Zh=="幸运硬币");
        Test(pack.Read(prefix+coin.Id+".png").SequenceEqual(Convert.FromBase64String(Artwork.Relic)) &&
            pack.Read(prefix+"AncientScene1Background.png").SequenceEqual(Convert.FromBase64String(Artwork.Card)) &&
            BitConverter.ToInt32(pack.Read(prefix+"AncientScene1Portrait.ctex"),48)==5 &&
            !pack.Entries.Keys.Any(k=>k.StartsWith(prefix+"AncientScene2")),
            "工作台 先古图标、背景、透明立绘回读，第二章仅改名不串图");
    }
}
