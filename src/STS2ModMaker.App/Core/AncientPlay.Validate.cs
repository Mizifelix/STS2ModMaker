using System.Diagnostics;
using System.Text;
using System.Text.Json;
using static Maker.Core.Workspace;

namespace Maker.Core;

static partial class AncientPlay
{
    internal static FileStream DeploymentLock()=>new(Cache("ancient-install.lock"),FileMode.OpenOrCreate,
        FileAccess.ReadWrite,FileShare.None,1,FileOptions.DeleteOnClose);

    // Unlike the quick play button, verified deployment must not silently substitute templates.
    internal static Project SavedDesign(ProjectStore store,string id)
    {
        // Pin one saved revision for the whole validation. Subsequent edits belong
        // to the next build, not to the package being verified against its receipt.
        var source=store.ReadLatest(id).Project;
        var package=Compose(source);
        var ids=source.Items.Select(i=>(i.Kind,i.Id)).ToHashSet();
        var missing=package.Items.Where(i=>!ids.Contains((i.Kind,i.Id))).Select(i=>i.Zh).ToList();
        if(missing.Count>0)throw new InvalidDataException("请先将三章奖励及关联卡完整加入工程，缺少："+string.Join("、",missing));
        return package;
    }

    internal static int CheckPackage(Project package,BuildResult build,string directory)
    {
        foreach(var file in build.Files)
            if(Hash(Path.Combine(directory,file.Name))!=file.Sha256)
                throw new IOException("构建包回读不符："+Path.Combine(directory,file.Name));
        var pack=new PckArchive(Path.Combine(directory,Bundle+".pck"));
        int images=0;
        void Image(string stem,string png,string kind,ArtFit fit)
        {
            if(png.Length==0)return;
            string path=$"{Bundle}/art/{stem}";
            var bytes=Convert.FromBase64String(png);
            if(!pack.Read(path+".png").AsSpan().SequenceEqual(bytes) ||
               !pack.Read(path+".ctex").AsSpan().SequenceEqual(PckArchive.Texture(ArtFitter.Fit(bytes,kind,fit))))
                throw new InvalidDataException("工程图片与游戏纹理不符："+stem);
            images++;
        }
        foreach(var group in package.Items.GroupBy(i=>i.Kind))
        {
            var table=Decode<Dictionary<string,string>>(pack.Text($"{Bundle}/localization/zhs/{group.Key}s.json"));
            var english=Decode<Dictionary<string,string>>(pack.Text($"{Bundle}/localization/eng/{group.Key}s.json"));
            foreach(var i in group)
            {
                string key=GameDecompiler.Slug(Bundle+"_"+i.Id);
                if(table[key+".title"]!=i.Zh || table[key+".description"]!=i.Desc || english[key+".title"]!=i.En)
                    throw new InvalidDataException("工程名称、说明与资源包不符："+i.Zh);
                Image(i.Id,i.Png,i.Kind,i.ArtFit);
            }
        }
        foreach(var scene in package.AncientScenes)
        {
            Image($"AncientScene{scene.Act}Background",scene.Background,"background",scene.BackgroundFit);
            Image($"AncientScene{scene.Act}Portrait",scene.Portrait,"portrait",scene.PortraitFit);
            Image($"AncientScene{scene.Act}Avatar",scene.Avatar,"avatar",scene.AvatarFit);
            Image($"AncientScene{scene.Act}DialogueBox",scene.DialogueBox,"dialogueBox",scene.DialogueBoxFit);
            foreach(var (slot,audio) in new[]{("Voice",scene.Voice),("FarewellVoice",scene.FarewellVoice)})
                if(audio.Length>0 && !pack.Read($"{Bundle}/art/AncientScene{scene.Act}{slot}.wav").AsSpan().SequenceEqual(Convert.FromBase64String(audio)))
                    throw new IOException($"第{scene.Act}章 {slot} 语音回读不符。");
        }
        return images;
    }

    static void CheckModApproval()
    {
        string steam=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"SlayTheSpire2","steam");
        var files=Directory.Exists(steam)?Directory.EnumerateDirectories(steam)
            .Select(dir=>Path.Combine(dir,"settings.save")).Where(File.Exists).ToArray():[];
        if(files.Length!=1)throw new InvalidOperationException("未找到唯一的 Steam 模组许可设置，无法自动验证。");
        using var data=JsonDocument.Parse(File.ReadAllBytes(files[0]));
        if(!data.RootElement.TryGetProperty("mod_settings",out var mods) ||
           !mods.TryGetProperty("mods_enabled",out var allowed) || allowed.ValueKind!=JsonValueKind.True)
            throw new InvalidOperationException("请先在正式游戏中确认启用模组后退出。");
    }

    internal const string SteamApp="2868840";
    static string SteamClient()
    {
        string exe=(string?)Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamExe",null)
            ?? throw new InvalidOperationException("请通过 Steam 客户端登录。");
        string manifest=Path.Combine(Game,"..","..","appmanifest_"+SteamApp+".acf");
        if(!File.Exists(exe)||!File.Exists(manifest))
            throw new InvalidOperationException("没有找到 Steam 客户端或当前游戏目录对应的 Steam 清单。");
        return Path.GetFullPath(exe);
    }
    public static void LaunchSteam()
    {
        StopIfRunning();
        var start=new ProcessStartInfo(SteamClient()){
            UseShellExecute=false,ArgumentList={"-applaunch",SteamApp}};
        using var request=Process.Start(start);
    }
    internal static bool ConfirmSteam(string[] lines,string dest,DateTime started)
    {
        string stem=Path.Combine(dest,Bundle);
        var stamp=lines.FirstOrDefault(x=>x.StartsWith("Timestamp: "));
        return stamp!=null && DateTime.TryParse(stamp[11..],System.Globalization.CultureInfo.InvariantCulture,
               System.Globalization.DateTimeStyles.AllowWhiteSpaces,out var at) && at>=started.AddSeconds(-1) &&
               lines.Contains("[INFO] Steamworks initialization succeeded!") &&
               lines.Contains("Executable Path: "+Path.Combine(Game,"SlayTheSpire2.exe").Replace('\\','/'),StringComparer.OrdinalIgnoreCase) &&
               lines.Contains("[INFO] Loading assembly DLL "+stem+".dll",StringComparer.OrdinalIgnoreCase) &&
               lines.Contains("[INFO] Loading Godot PCK "+stem+".pck",StringComparer.OrdinalIgnoreCase) &&
               lines.Any(s=>s.StartsWith("[INFO] Finished mod initialization for ") && s.EndsWith("("+Bundle+").")) &&
               lines.Any(s=>s.Contains("--- RUNNING MODDED! --- Loaded "));
    }
    static string[] Lines(string path,long offset=0)
    {
        using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        if(offset<=input.Length)input.Position=offset;
        using var reader=new StreamReader(input);
        return reader.ReadToEnd().Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries);
    }
    static async Task<int> ProbeSteam(string run,string dest)
    {
        string tracker=Path.Combine(Path.GetDirectoryName(SteamClient())!,"logs","gameprocess_log.txt");
        string log=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"SlayTheSpire2","logs","godot.log");
        long offset=File.Exists(tracker)?new FileInfo(tracker).Length:0;
        DateTime request=DateTime.Now;
        LaunchSteam();
        var watch=Stopwatch.StartNew();
        while(watch.Elapsed<TimeSpan.FromSeconds(100))
        {
            await Task.Delay(800);
            foreach(var child in Process.GetProcessesByName("SlayTheSpire2"))
            using(child)
            {
                if(child.HasExited||child.StartTime<request.AddSeconds(-1)||!File.Exists(tracker)||!File.Exists(log))continue;
                var line=Lines(tracker,offset).FirstOrDefault(x=>x.Contains($"AppID {SteamApp} adding PID {child.Id} as a tracked process ")
                    && x.Contains(Path.Combine(Game,"SlayTheSpire2.exe"),StringComparison.OrdinalIgnoreCase));
                if(line==null)continue;
                string[] lines=Lines(log);
                if(!ConfirmSteam(lines,dest,child.StartTime))continue;
                var proof=lines.Where(x=>x.StartsWith("Timestamp: ")||x.StartsWith("Executable Path: ")||
                    x.Contains("Steamworks initialization succeeded!")||x.Contains("--- RUNNING MODDED!")||
                    x.Contains(Bundle)&& (x.Contains("Loading assembly DLL")||x.Contains("Loading Godot PCK")||x.Contains("Finished mod initialization")));
                File.WriteAllLines(Path.Combine(run,"Steam.txt"),proof.Prepend($"Steam AppID {SteamApp} PID {child.Id} {child.StartTime:O}"));
                return child.Id;
            }
        }
        throw new TimeoutException("已部署，但未在 100 秒内确认 Steam 本次启动并载入先古模组。请检查 Steam 提示、模组开关和日志，再点「检查生效」。如需恢复暂停的原包，请退出游戏后在同一工程点「替换并验证 · Steam」→「恢复原包」。");
    }

    // Install only the three known files, never replace a user's entire mods folder.
    // Staged names do not end in .json and cannot be discovered as another mod.
    internal static async Task<bool> ReplaceAndVerify(BuildResult build,string dest,string run,Func<Task> verify)
    {
        Directory.CreateDirectory(dest);
        string backup=Directory.CreateDirectory(Path.Combine(run,"previous")).FullName;
        string suffix="."+Guid.NewGuid().ToString("N")+".tmp";
        var staged=new List<OutputFile>();
        var installed=new List<OutputFile>();
        FileStream? unchangedPack=null;
        try
        {
            foreach(var file in build.Files)
            {
                string to=Path.Combine(dest,file.Name);
                if(File.Exists(to) && File.GetAttributes(to).HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException("拒绝链接文件："+to);
                if(file.Name.EndsWith(".pck",StringComparison.OrdinalIgnoreCase) && File.Exists(to))
                {
                    // Keep a read-only share until commit. The exact bytes verified by
                    // SamePack cannot be rewritten or swapped while DLL/JSON are staged.
                    unchangedPack=File.OpenRead(to);
                    if(ModBuilder.SamePack(to,file))continue;
                    unchangedPack.Dispose();
                    unchangedPack=null;
                }
                File.Copy(Path.Combine(build.Folder,file.Name),to+suffix);
                if(Hash(to+suffix)!=file.Sha256)throw new IOException("分发包已更改："+file.Name);
                if(File.Exists(to))File.Copy(to,Path.Combine(backup,file.Name));
                staged.Add(file);
            }
            // Stage alongside the destination for atomic renames, activate the manifest last.
            foreach(var file in staged.OrderBy(f=>f.Name.EndsWith(".json",StringComparison.OrdinalIgnoreCase)))
            {
                string to=Path.Combine(dest,file.Name);
                MoveGameFile(to+suffix,to,true);
                installed.Add(file);
            }
            foreach(var file in installed)
                if(Hash(Path.Combine(dest,file.Name))!=file.Sha256)throw new IOException("替换校验失败："+file.Name);
            await verify();
            return staged.Count!=build.Files.Count;
        }
        catch(Exception failure)
        {
            foreach(var file in installed)
            {
                string path=Path.Combine(dest,file.Name),old=Path.Combine(backup,file.Name);
                if(!File.Exists(path) || Hash(path)!=file.Sha256)
                    throw new IOException($"验证失败且文件已被外部修改，已停止回滚。旧文件：{backup}。{failure.Message}",failure);
                if(File.Exists(old))
                {
                    File.Copy(old,path+suffix);
                    File.Move(path+suffix,path,true);
                }
                else File.Delete(path);
            }
            throw new InvalidOperationException($"验证未通过，已还原部署前状态：{failure.Message} 日志：{run}",failure);
        }
        finally
        {
            unchangedPack?.Dispose();
            foreach(var file in build.Files)File.Delete(Path.Combine(dest,file.Name)+suffix);
        }
    }

    public static async Task<string> Validate(ModBuilder builder,Project source,ProjectStore store,string modStamp,bool pauseProject)
    {
        using var lease=DeploymentLock();
        StopIfRunning();
        CheckModApproval();
        SteamClient();
        string mods=Path.Combine(Game,"mods"),dest=Path.Combine(mods,Bundle);
        var approved=ConfirmMods(mods,source.Id,modStamp);
        var package=SavedDesign(store,source.Id);
        string snapshot=Snapshot(package);
        var build=await builder.Build(package);
        if(Snapshot(package)!=snapshot)throw new InvalidOperationException("构建补全了未保存字段，请先保存并重新验证。");
        string stage=Path.Combine(build.Source,"bin","bundle");
        foreach(var file in build.Files)
            if(Hash(Path.Combine(stage,file.Name))!=file.Sha256)throw new IOException("生成文件与分发包不同："+file.Name);
        var receipt=Capture(package,build);
        string run=Directory.CreateDirectory(Cache("deploy-backups",Bundle+"-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff"))).FullName;
        StopIfRunning();
        int images=0;
        await PauseProject(mods,source.Id,modStamp,pauseProject,()=>ReplaceAndVerify(build,dest,run,()=>{
            images=CheckPackage(package,build,dest);
            var after=InspectMods(mods,source.Id);
            if(after.Conflicts.Length>0 || after.Pause!="" || after.OtherStamp!=approved.OtherStamp)
                throw new IOException("替换期间其他本地模组已变化，请重新检查。");
            StopIfRunning();
            Write(Cache("ancient-install.json"),Encode(receipt));
            return Task.CompletedTask;
        }));
        // Steam owns the visible game. Never replace files or terminate that process after launch.
        int pid=await ProbeSteam(run,dest);
        if(receipt.Runtime!=Hash(Dll) || build.Files.Any(f=>Hash(Path.Combine(dest,f.Name))!=f.Sha256))
            throw new IOException("验证期间游戏或模组已变化。");
        var verified=Encode(receipt with {Verified=DateTimeOffset.Now});
        Write(Path.Combine(run,"receipt.json"),verified);
        Write(Cache("ancient-install.json"),verified);
        string stamp=string.Join("/",build.Files.Select(f=>f.Sha256[..8]));
        return $"Steam 本次载入通过 · PID {pid} · {package.Items.Count(i=>i.Kind=="relic")} 件先古、{package.Items.Count(i=>i.Kind=="card")} 张关联卡、{images} 张自定义图片、{package.AncientScenes.Sum(s=>(s.Voice.Length>0?1:0)+(s.FarewellVoice.Length>0?1:0))} 段语音 · 资源核对一致 · JSON/DLL/PCK {stamp} · 日志：{run}";
    }
}
