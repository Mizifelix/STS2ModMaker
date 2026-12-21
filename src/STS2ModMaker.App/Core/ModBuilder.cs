using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using static Maker.Core.Workspace;

namespace Maker.Core;

record OutputFile(string Name,long Size,string Sha256);
record BuildResult(string Id,string Log,List<OutputFile> Files,string Folder,string Source,long Milliseconds,string[] Types,string? Deployment=null)
{
    internal string? ProjectSnapshot {get;init;}
}
record QuickReplaceResult(bool Locked,string Message,long Milliseconds,bool PackSkipped,BuildResult Build);

sealed class ModBuilder(GameDecompiler game, ChildRunner child,string? checkFolder=null)
{
    readonly SemaphoreSlim busy=new(1);
    readonly Dictionary<string,BuildResult> builds=[];
    public string Log { get; private set; } = "等待首次构建";
    static string Fingerprint(string value)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)));
    static string Stamp(string project,string work)=>Fingerprint(work+"|"+Environment.GetEnvironmentVariable("NUGET_PACKAGES")+"|"+project+Hash(Local("NuGet.Config"))+string.Join("|",
        new[]{"sts2","GodotSharp","0Harmony"}.Where(name=>project.Contains($"Include=\"{name}\"")).Select(name=>{
            var f=new FileInfo(Path.Combine(Data,name+".dll"));return $"{f.FullName}:{f.Length}:{f.LastWriteTimeUtc.Ticks}:{Hash(f.FullName)}";
        })));
    static void Update(string path,string value)
    {
        if(!File.Exists(path)||File.ReadAllText(path)!=value)File.WriteAllText(path,value);
    }
    public async Task Warm(CancellationToken ct)
    {
        if(SetupEnvironment.SdkHost() is not {} dotnet)return;
        var p=Defaults.Showcase();
        var cwd=Directory.CreateDirectory(Cache("warm-restore")).FullName;
        var file=p.Id+".csproj";
        var project=new ModCodeGenerator(game,p).Generate(false).Sources[file];
        string stamp=Stamp(project,cwd),marker=Path.Combine(cwd,"restore.sha");
        if(File.Exists(marker)&&File.ReadAllText(marker)==stamp&&File.Exists(Path.Combine(cwd,"obj","project.assets.json")))return;
        Update(Path.Combine(cwd,file),project);
        await child.Run(ct,dotnet,cwd,"restore",file,"--configfile",Local("NuGet.Config"),"--disable-build-servers");
        File.WriteAllText(marker,stamp);
    }
    internal static bool NeedsCompile(GameDecompiler game,Project before,Generated after)
    {
        // Generate(false) completes variables and references; never mutate the undo base.
        var prior=new ModCodeGenerator(game,StudioPatch.DeepCopy(before)).Generate(false).Sources;
        return prior.Count!=after.Sources.Count || after.Sources.Any(s=>prior.GetValueOrDefault(s.Key)!=s.Value);
    }

    public async Task<BuildResult> Build(Project p,bool testOnly=false,CancellationToken token=default,bool sharedCompiler=false,
        bool compileOnly=false,Generated? generated=null)
    {
        if(!await busy.WaitAsync(0)) throw new InvalidOperationException("已有编译任务");
        try{return await BuildLocked(p,testOnly,token,sharedCompiler,compileOnly,generated);}
        finally{busy.Release();}
    }

    async Task<BuildResult> BuildLocked(Project p,bool testOnly,CancellationToken token,bool sharedCompiler,
        bool compileOnly,Generated? generated)
    {
        var timer=Stopwatch.StartNew();
        try
        {
            var id=Id(p.Id);
            Log="正在生成 "+id+"…";
            var dotnet=testOnly && Game=="" ? "dotnet.exe" : SetupEnvironment.SdkHost() ?? throw new InvalidOperationException(
                "编译 Mod 需要 .NET 10 SDK x64。请打开左上角「路径与环境」安装后重试。未安装时仍可浏览和编辑工程。");
            var generator=new ModCodeGenerator(game,p);
            if(!testOnly && (compileOnly || generated!=null))throw new ArgumentException("校验输入不能用于发布。");
            var output=generated??generator.Generate(!compileOnly);
            var root=testOnly?checkFolder??Cache("checks"):Root;
            var work=Directory.CreateDirectory(Path.Combine(root,"generated",id)).FullName;
            string stamp=Stamp(output.Sources[id+".csproj"],work),marker=Path.Combine(work,"obj","restore.sha");
            string compileMarker=Path.Combine(work,"obj","compile.sha");
            string inputs=Fingerprint(stamp+string.Join("\n",output.Sources.OrderBy(s=>s.Key,StringComparer.Ordinal)
                .Select(s=>s.Key+":"+Fingerprint(s.Value))));
            // A source save can share a timestamp with the previous DLL. Until a
            // successful metadata check, never trust an incremental compiler hit on
            // different inputs (including a removed model or an interrupted build).
            bool changed=Directory.Exists(Path.Combine(work,"obj")) &&
                (!File.Exists(compileMarker) || File.ReadAllText(compileMarker)!=inputs);
            if(changed)File.Delete(compileMarker);
            // This folder contains only generated models. Leave unchanged source timestamps intact.
            foreach(var path in Directory.EnumerateFiles(work,"*.cs"))
                if(!output.Sources.ContainsKey(Path.GetFileName(path)))File.Delete(path);
            foreach(var (name,src) in output.Sources) Update(Path.Combine(work,name),src);
            var stage=Directory.CreateDirectory(Path.Combine(work,"bin","bundle")).FullName;
            bool restored=File.Exists(marker)&&File.ReadAllText(marker)==stamp&&File.Exists(Path.Combine(work,"obj","project.assets.json"));
            if(compileOnly && !restored)
            {
                await child.Run(token,dotnet,work,"restore",id+".csproj","--configfile",Local("NuGet.Config"),"--disable-build-servers");
                File.WriteAllText(marker,stamp);
                restored=true;
            }
            string[] args=["build",id+".csproj","-c","Release","-o",stage,
                ..(testOnly&&!sharedCompiler?new[]{"--disable-build-servers","-p:UseSharedCompilation=false"}:new[]{"-p:UseSharedCompilation=true"}),
                ..(restored?new[]{"--no-restore"}:Array.Empty<string>()),
                ..(changed?new[]{"--no-incremental"}:Array.Empty<string>()),
                "-p:RestoreConfigFile="+Local("NuGet.Config"),"-warnaserror","--nologo"];
            Log="> dotnet "+string.Join(" ",args.Select(x=>x.Contains(' ')?'"'+x+'"':x))+"\n";
            var stdout=await child.Run(token,dotnet,work,args);
            Log+=stdout;
            if(!restored)File.WriteAllText(marker,stamp);
            Log+=$"\n纹理缓存：命中 {generator.TextureHits}（内存 {generator.MemoryHits}）/ 新编码 {generator.TextureMisses} · {generator.TextureElapsed.TotalMilliseconds:F1} ms\n";
            var types=CheckAssembly(Path.Combine(stage,id+".dll"),p);
            Update(compileMarker,inputs);
            Log+=$"\n元数据：ModInitializer + {p.Items.Count(i=>!AncientPlan.Pending(i))} 个主模型、{p.Items.Count(i=>i.CustomPower!=null)} 个附属能力、{p.Powers.Count} 个工程能力\n";
            int pending=p.Items.Count(AncientPlan.Pending);
            if(pending!=0)Log+=$"先古草稿 {pending} 项未实现，未编入本次模组。\n";
            if(compileOnly)
            {
                string dll=Path.Combine(stage,id+".dll");
                Log+="仅验证 DLL，未生成 PCK。";
                return new(id,Log,[new(id+".dll",new FileInfo(dll).Length,Hash(dll))],stage,work,timer.ElapsedMilliseconds,types);
            }
            File.WriteAllText(Path.Combine(stage,id+".json"), output.Manifest);
            string pack=Path.Combine(stage,id+".pck"),packKey=Path.Combine(work,"obj","pack.sha");
            string digest=Fingerprint(string.Join("\n",output.Files.OrderBy(k=>k.Key).Select(k=>
                k.Key+":"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(k.Value)))));
            string packHash=File.Exists(pack)&&File.Exists(packKey)?Hash(pack):"";
            if(packHash!="" && File.ReadAllText(packKey)==digest+packHash)
            {
                // The stamp is written only after Pack verified each entry. A matching SHA-256
                // authenticates the entire file, without another allocation/read per texture.
                Log+="复用已校验资源包 · SHA256 一致\n";
            }
            else
            {
                var archive=PckArchive.Pack(pack,output.Files);
                packHash=Hash(pack);
                File.WriteAllText(packKey,digest+packHash);
                Log+=$"PCK v3 4.5.1 · flags=2 · {archive.Entries.Count} 项 · 16 字节对齐 · MD5 回读通过\n";
            }
            token.ThrowIfCancellationRequested();
            var dist=Directory.CreateDirectory(Path.Combine(root,"dist",id)).FullName;
            List<OutputFile> files=[];
            foreach(string ext in new[]{".json",".dll",".pck"})
            {
                var dest=Path.Combine(dist,id+ext);
                var src=Path.Combine(stage,id+ext);
                var file=new OutputFile(id+ext,new FileInfo(src).Length,ext==".pck"?packHash:Hash(src));
                if(!SamePack(dest,file))
                {
                    File.Copy(src,dest,true);
                    if(Hash(dest)!=file.Sha256)throw new IOException("分发包校验失败："+file.Name);
                }
                files.Add(file);
                Log+=$"{id+ext}   {files[^1].Size:N0} bytes   SHA256 {files[^1].Sha256}\n";
            }
            Log+="完成："+dist;
            string? snapshot=testOnly?null:Fingerprint(Encode(p));
            var result=new BuildResult(id,Log,files,dist,work,timer.ElapsedMilliseconds,types){ProjectSnapshot=snapshot};
            if(!testOnly)builds[id]=result;
            return result;
        }
        catch(Exception e) { Log+="\n"+e.Message; throw; }
    }

    internal static bool SamePack(string path,OutputFile file)=>
        file.Name.EndsWith(".pck",StringComparison.OrdinalIgnoreCase) && File.Exists(path) &&
        new FileInfo(path).Length==file.Size && Hash(path)==file.Sha256;

    // Hold the build gate through installation: the next queued AI edit must never
    // overwrite this revision's dist files while they are being staged.
    public async Task<QuickReplaceResult> QuickReplace(Project project,bool closeGame=false,bool launchGame=false,CancellationToken token=default)
    {
        if(checkFolder!=null || Game=="")throw new InvalidOperationException("离线检查不允许部署到游戏。");
        if(project.Id.Equals(AncientPlay.Bundle,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("SpireWorkshopAncients 为历史专包保留 ID，请使用普通工程 ID。");
        await busy.WaitAsync(token);
        try
        {
            var timer=Stopwatch.StartNew();
            var build=await BuildLocked(project,false,token,true,false,null);
            token.ThrowIfCancellationRequested();
            using var lease=AncientPlay.DeploymentLock();
            var result=await AncientPlay.QuickInstall(build,Path.Combine(Game,"mods"),Cache("deploy-backups"),closeGame);
            if(!result.Locked && launchGame)AncientPlay.LaunchGame();
            return result with{Milliseconds=timer.ElapsedMilliseconds};
        }
        finally{busy.Release();}
    }

    public static string[] CheckAssembly(string path, Project p)
    {
        using var input=File.OpenRead(path);
        using var pe=new PEReader(input);
        var md=pe.GetMetadataReader();
        var types=md.TypeDefinitions.Select(h=>md.GetTypeDefinition(h)).Where(t=>!t.IsNested).ToDictionary(t=>md.GetString(t.Name));
        string TypeName(EntityHandle h) => md.GetString(md.GetTypeReference((TypeReferenceHandle)h).Name);
        var entry=types["ModEntry"];
        if(!entry.GetCustomAttributes().Select(h=>md.GetCustomAttribute(h)).Any(a=>
            a.Constructor.Kind==HandleKind.MemberReference && TypeName(md.GetMemberReference((MemberReferenceHandle)a.Constructor).Parent)=="ModInitializerAttribute")
            || !entry.GetMethods().Any(m=>md.GetString(md.GetMethodDefinition(m).Name)=="Init"))
            throw new InvalidDataException("缺少 ModInitializer / Init");
        void RequireModel(string name,string kind)
        {
            const TypeAttributes flags=TypeAttributes.Public|TypeAttributes.Sealed;
            if(!types.TryGetValue(name,out var model) || md.GetString(model.Namespace)!="Mod_"+p.Id ||
                (model.Attributes & flags)!=flags || model.BaseType.Kind!=HandleKind.TypeReference ||
                !TypeName(model.BaseType).Equals(kind+"Model",StringComparison.OrdinalIgnoreCase) ||
                !model.GetMethods().Select(h=>md.GetMethodDefinition(h)).Any(m=>md.GetString(m.Name)==".ctor" &&
                    (m.Attributes & MethodAttributes.MemberAccessMask)==MethodAttributes.Public &&
                    !m.GetParameters().Any(h=>md.GetParameter(h).SequenceNumber!=0)))
                throw new InvalidDataException("未找到可由 ModelDb 构造的顶级模型："+name);
        }
        foreach(var i in p.Items)
        {
            if(AncientPlan.Pending(i))continue;
            var name=p.Id+"_"+i.Id;
            RequireModel(name,i.Kind);
            if(i.Kind=="character")
                foreach(string pool in new[]{"CardPool","RelicPool","PotionPool"})RequireModel(name+pool,pool);
            if(i.CustomPower!=null)RequireModel(name+"Power","Power");
        }
        foreach(var power in p.Powers)RequireModel(p.Id+"_"+power.Id,"Power");
        return types.Keys.Where(k=>k.StartsWith(p.Id+"_")||k=="ModEntry").ToArray();
    }

    // Only desktop builds enter builds[]; the isolated host also rejects deployment at the API boundary.
    (BuildResult Build,bool Ancients) Ready(Project p)
    {
        if(!builds.TryGetValue(Id(p.Id),out var b)||b.ProjectSnapshot!=Fingerprint(Encode(p)))throw new InvalidOperationException("请先构建当前版本，再部署");
        if(p.Id.Equals(AncientPlay.Bundle,StringComparison.OrdinalIgnoreCase))
            throw new IOException("SpireWorkshopAncients 为历史专包保留 ID，请使用普通工程 ID。");
        return (b,AncientPlay.ReplacesAncients(Path.Combine(b.Folder,p.Id+".dll"),p.Id));
    }

    public async Task<AncientPlay.InstallReview> Review(Project p)
    {
        await busy.WaitAsync();
        try{return AncientPlay.ReviewInstall(Path.Combine(Game,"mods"),p.Id,Ready(p).Ancients);}
        finally{busy.Release();}
    }

    public async Task<string> Deploy(Project p,string stamp)
    {
        await busy.WaitAsync();
        try
        {
            var (build,replaces)=Ready(p);
            using var lease=AncientPlay.DeploymentLock();
            AncientPlay.StopIfRunning();
            return await AncientPlay.SwitchInstall(Path.Combine(Game,"mods"),build,replaces,stamp,
                Cache("deploy-backups",p.Id,Guid.NewGuid().ToString("N")),AncientPlay.StopIfRunning);
        }
        finally {busy.Release();}
    }

    // Only the desktop branch supplies the real mods path; tests exercise this exact copy step in cache.
    internal static string Install(BuildResult bundle,string mods)
    {
        foreach(var f in bundle.Files)
            if(Hash(Path.Combine(bundle.Folder,f.Name))!=f.Sha256) throw new InvalidDataException("构建产物已变化，请重新构建");
        if(bundle.Id!=AncientPlay.Bundle)
        {
            var result=AncientPlay.QuickInstall(bundle,mods,Cache("deploy-backups"),false).GetAwaiter().GetResult();
            if(result.Locked)throw new IOException(result.Message);
            return result.Message;
        }
        string dest=Path.Combine(mods,Id(bundle.Id));
        foreach(var d in new[]{mods,dest})
        {
            if(Directory.Exists(d) && File.GetAttributes(d).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("拒绝链接目录："+d);
            Directory.CreateDirectory(d);
        }
        string backup=Cache("deploy-backups",bundle.Id,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-ffff"));
        AncientPlay.ReplaceAndVerify(bundle,dest,backup,()=>Task.CompletedTask).GetAwaiter().GetResult();
        return "已部署："+dest;
    }
}
