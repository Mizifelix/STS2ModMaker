using System.Diagnostics;
using static Maker.Core.Workspace;

namespace Maker.Core;

static partial class AncientPlay
{
    internal const string Bundle="SpireWorkshopAncients";

    public static Project Create()
    {
        var p=GameDecompiler.Templates(Bundle);
        p.Name="尖塔工坊 · 先古三章";
        p.Author="Spire Workshop";
        p.Version="5.0.0";
        p.Description="单人模式，每章独立九件，随机三选一。含四张关联卡。";
        for(int i=1;i<=3;i++)
        {
            var chapter=p.Items.Where(r=>r.Kind=="relic" && r.Id.StartsWith($"Ancient{i}_",StringComparison.Ordinal)).ToArray();
            if(chapter.Length!=9 || chapter.Any(AncientPlan.Pending))throw new InvalidDataException($"第 {i} 章有未完成的奖励，无法替换。");
        }
        if(p.Items.Count(c=>c.Kind=="card")!=4)throw new InvalidDataException("关联卡缺失");
        return p;
    }

    // Work on a detached snapshot. Only ancient rewards and their cards belong in this package.
    public static Project Compose(Project source)
    {
        ProjectStore.Check(source);
        var result=Create();
        var relics=source.Items.Where(i=>i.Kind=="relic" &&
            System.Text.RegularExpressions.Regex.IsMatch(i.Id,@"^Ancient[123]_")).ToArray();
        // Start only with what the hall actually offers. An installed design supplies its own
        // related cards; a hidden/replaced preset must never resurrect a default card or hook.
        var visible=GameDecompiler.VisibleTemplates(source).Select(t=>t.Id).ToHashSet();
        result.Items.RemoveAll(i=>i.Kind=="relic"?!visible.Contains(i.Id):
            !visible.Any(id=>i.Id.StartsWith(id+"_",StringComparison.Ordinal)));
        result.HiddenAncientTemplates=[..source.HiddenAncientTemplates];
        var ids=result.Items.Where(i=>i.Kind=="relic").Concat(relics).Select(i=>i.Id).Distinct().ToArray();
        string Bind(string s)=>s.Replace(source.Id+"_Ancient",Bundle+"_Ancient",StringComparison.Ordinal)
            .Replace("Mod_"+source.Id+".","Mod_"+Bundle+".",StringComparison.Ordinal);
        foreach(var original in source.Items.Where(i=>relics.Contains(i) ||
            i.Kind=="card" && ids.Any(id=>i.Id.StartsWith(id+"_",StringComparison.Ordinal))))
        {
            if(original.Kind=="relic" && (AncientPlan.Pending(original) || original.Rarity!="Ancient" ||
                original.Hook=="Custom" && string.IsNullOrWhiteSpace(original.CustomExtraMembers+original.CustomHookCode)))
                throw new InvalidDataException("「"+original.Zh+"」没有可执行的先古机制，未部署。");
            var item=Decode<Item>(Encode(original));
            item.CustomExtraMembers=AncientEffects.UpgradeStarMap(Bundle+"_"+item.Id,Bind(item.CustomExtraMembers));
            item.CustomHookCode=Bind(item.CustomHookCode);
            item.CustomOnPlayCode=Bind(item.CustomOnPlayCode);
            item.CustomOnUpgradeCode=Bind(item.CustomOnUpgradeCode);
            item.CustomUsings=Bind(item.CustomUsings);
            if(item.CustomPower is {} power)power.Members=Bind(power.Members);
            item.PreCode=Bind(item.PreCode);
            item.PostCode=Bind(item.PostCode);
            foreach(var e in item.Effects)e.Code=Bind(e.Code);
            int index=result.Items.FindIndex(i=>i.Id==item.Id);
            if(index<0)result.Items.Add(item);
            else result.Items[index]=item;
        }
        result.AncientScenes=Decode<List<AncientScene>>(Encode(source.AncientScenes));
        int count=result.Items.Count(i=>i.Kind=="relic");
        result.Description=$"单人模式，三章独立，共 {count} 件，随机三选一。含 {result.Items.Count-count} 张关联卡。";
        ProjectStore.Check(result);
        return result;
    }

    // Local build only, with isolated output. The scene fixture is never deployed.
    public static async Task<int> Package(bool sceneCheck=false)
    {
        Init(true);
        var child=new ChildRunner(CancellationToken.None);
        var game=new GameDecompiler(child);
        string output=sceneCheck?"scene-checks":"checks";
        var builder=new ModBuilder(game,child,Cache(output));
        string log=Cache(sceneCheck?"scene-build.txt":"ancient-build.txt");
        try
        {
            await game.Scan();
            var p=sceneCheck?Compose(Smoke.AncientFixture()):Compose(new Project());
            ProjectStore.Check(p);
            var bundle=await builder.Build(p,true);
            Write(Cache(output,Bundle+".json"),Encode(p));
            Write(log,bundle.Log+"\nREADY 3x9 / 4 cards\n");
            return 0;
        }
        catch(Exception e)
        {
            Write(log,builder.Log+"\n"+e);
            return 1;
        }
    }

    internal sealed record Receipt(string Snapshot,string Runtime,OutputFile[] Files)
    {
        public DateTimeOffset? Verified { get; init; }
    }
    static string Snapshot(Project project)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes(Encode(project))));
    internal static Receipt Capture(Project project,BuildResult build)=>new(build.ProjectSnapshot??Snapshot(project),Hash(Dll),[..build.Files]);

    internal static string Inspect(Project project,Receipt receipt,string folder,string log,DateTime? started)
    {
        if(receipt.Snapshot!=Snapshot(project))return "当前先古设计与上次部署不同，需重新替换。";
        if(receipt.Runtime!=Hash(Dll))return "游戏运行库已变化，请重新构建。";
        DateTime last=DateTime.MinValue;
        foreach(string ext in new[]{".json",".dll",".pck"})
        {
            string name=Bundle+ext;
            string path=Path.Combine(folder,name);
            if(!File.Exists(path)||Hash(path)!=receipt.Files.Single(f=>f.Name==name).Sha256)
                return name+" 缺失或已被替换，请重新部署。";
            last=DateTime.Compare(last,File.GetLastWriteTimeUtc(path))>0?last:File.GetLastWriteTimeUtc(path);
        }
        const string ready="当前设计与已部署的三件套一致";
        if(!started.HasValue)return ready+(receipt.Verified is {} time
            ? $" · {time.ToLocalTime():MM-dd HH:mm} Steam 载入通过 · 游戏未运行" : " · 游戏未运行");
        // Steam can round package mtimes up past process start. The receipt follows a second
        // full hash check in this session, so use it together with the current game's own log.
        if(receipt.Verified is {} verified && verified.UtcDateTime>=started.Value && verified.UtcDateTime>=last &&
           File.Exists(log) && ConfirmSteam(Lines(log),Path.Combine(Game,"mods",Bundle),started.Value.ToLocalTime()))
            return ready+" · 本次启动已加载，单人新局生效";
        if(started.Value>=last && File.Exists(log) && File.GetLastWriteTimeUtc(log)>=started.Value)
        {
            using var input=new StreamReader(new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete));
            while(input.ReadLine() is {} line)
                if(line.Contains("Finished mod initialization for ") && line.Contains("("+Bundle+")"))
                    return ready+" · 本次启动已加载，单人新局生效";
        }
        return ready+" · 尚未确认加载，请检查模组开关或稍后再查";
    }

    public static string Verify(Project source)
    {
        string id=Id(source.Id);
        string quick=Cache("quick-"+id+".json");
        if(File.Exists(quick))
        {
            var record=Decode<Receipt>(File.ReadAllText(quick));
            if(record.Snapshot!=Snapshot(source)||record.Runtime!=Hash(Dll))return "工程或游戏版本已变化，请重新极速编译替换。";
            foreach(var ext in new[]{".dll",".json",".pck"})
            {
                string file=Path.Combine(Game,"mods",id,id+ext);
                if(!File.Exists(file)||Hash(file)!=record.Files.Single(f=>f.Name==id+ext).Sha256)
                    return id+ext+" 缺失或已变化，请重新极速编译替换。";
            }
            return "当前工程与 mods/"+id+" 的 DLL、清单和资源包一致 · 尚未核实游戏内加载";
        }
        string path=Cache("ancient-install.json");
        if(!File.Exists(path))return "还没有部署记录，请使用「极速编译替换」。";
        var receipt=Decode<Receipt>(File.ReadAllText(path));
        DateTime? started=null;
        foreach(var game in Process.GetProcessesByName("SlayTheSpire2"))
            using(game)
                if(string.Equals(game.MainModule!.FileName,Path.Combine(Game,"SlayTheSpire2.exe"),StringComparison.OrdinalIgnoreCase))
                    started=game.StartTime.ToUniversalTime();
        string log=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"SlayTheSpire2","logs","godot.log");
        return Inspect(Compose(source),receipt,Path.Combine(Game,"mods",Bundle),log,started);
    }

    public static async Task<string> Play(ModBuilder builder,Project source,Func<object?> launch)
    {
        using var lease=DeploymentLock();
        StopIfRunning();
        var p=Compose(source);
        var build=await builder.Build(p);
        StopIfRunning();
        string mods=Path.Combine(Game,"mods");
        var check=InspectMods(mods,source.Id);
        if(check.Mods.Length!=0||check.Conflicts.Length!=0||check.Paused!="")
            throw new IOException("请使用先古殿堂的「替换并验证 · Steam」确认模组列表。");
        ModBuilder.Install(build,mods);
        foreach(var f in build.Files)
            if(Hash(Path.Combine(Game,"mods",Bundle,f.Name))!=f.Sha256)
                throw new IOException("安装文件回读不符，未启动："+f.Name);
        Write(Cache("ancient-install.json"),Encode(Capture(p,build)));
        var stamp=string.Join("/",build.Files.Where(f=>!f.Name.EndsWith(".json")).Select(f=>f.Sha256[..8]));
        return $"已部署并回读 {p.Items.Count(i=>i.Kind=="relic")} 件 · DLL/PCK {stamp} · {launch()}";
    }

    internal static void StopIfRunning()
    {
        var running=Process.GetProcessesByName("SlayTheSpire2");
        foreach(var process in running)process.Dispose();
        if(running.Length>0)throw new InvalidOperationException("游戏正在运行。请先保存并退出游戏，再替换先古奖励。");
    }
}
