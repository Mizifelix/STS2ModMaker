using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using static Maker.Core.Workspace;

namespace Maker.Core;

record OutputFile(string Name,long Size,string Sha256);
record BuildResult(string Id,string Log,List<OutputFile> Files,string Folder,string Source,long Milliseconds,string[] Types,string? Deployment=null);

sealed class ModBuilder(GameDecompiler game, ChildRunner child,string? checkFolder=null)
{
    readonly SemaphoreSlim busy=new(1);
    readonly Dictionary<string,(string snapshot, BuildResult result)> builds=[];
    public string Log { get; private set; } = "等待首次构建";
    static string Fingerprint(string value)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)));
    static string Stamp(string project)=>Fingerprint(project+Hash(Local("NuGet.Config"))+string.Join("|",
        new[]{"sts2","GodotSharp","0Harmony"}.Select(name=>{
            var f=new FileInfo(Path.Combine(Data,name+".dll"));return $"{f.FullName}:{f.Length}:{f.LastWriteTimeUtc.Ticks}:{Hash(f.FullName)}";
        })));
    static void Update(string path,string value)
    {
        if(!File.Exists(path)||File.ReadAllText(path)!=value)File.WriteAllText(path,value);
    }
    public async Task Warm(CancellationToken ct)
    {
        var p=Defaults.Showcase();
        var cwd=Directory.CreateDirectory(Cache("warm-restore")).FullName;
        var file=p.Id+".csproj";
        var project=new ModCodeGenerator(game,p).Generate(false).Sources[file];
        string stamp=Stamp(project),marker=Path.Combine(cwd,"restore.sha");
        if(File.Exists(marker)&&File.ReadAllText(marker)==stamp&&File.Exists(Path.Combine(cwd,"obj","project.assets.json")))return;
        Update(Path.Combine(cwd,file),project);
        await child.Run(ct,"dotnet.exe",cwd,"restore",file,"--configfile",Local("NuGet.Config"),"--disable-build-servers");
        File.WriteAllText(marker,stamp);
    }
    public async Task<BuildResult> Build(Project p,bool testOnly=false,CancellationToken token=default,bool sharedCompiler=false)
    {
        if(!await busy.WaitAsync(0)) throw new InvalidOperationException("已有编译任务");
        var timer=Stopwatch.StartNew();
        try
        {
            var id=Id(p.Id);
            Log="正在生成 "+id+"…";
            var generator=new ModCodeGenerator(game,p);
            var output=generator.Generate(true);
            var root=testOnly?checkFolder??Cache("checks"):Root;
            var work=Directory.CreateDirectory(Path.Combine(root,"generated",id)).FullName;
            // This folder contains only generated models. Leave unchanged source timestamps intact.
            foreach(var path in Directory.EnumerateFiles(work,"*.cs"))
                if(!output.Sources.ContainsKey(Path.GetFileName(path)))File.Delete(path);
            foreach(var (name,src) in output.Sources) Update(Path.Combine(work,name),src);
            var stage=Directory.CreateDirectory(Path.Combine(work,"bin","bundle")).FullName;
            string stamp=Stamp(output.Sources[id+".csproj"]),marker=Path.Combine(work,"obj","restore.sha");
            bool restored=File.Exists(marker)&&File.ReadAllText(marker)==stamp&&File.Exists(Path.Combine(work,"obj","project.assets.json"));
            string[] args=["build",id+".csproj","-c","Release","-o",stage,
                ..(testOnly&&!sharedCompiler?new[]{"--disable-build-servers","-p:UseSharedCompilation=false"}:new[]{"-p:UseSharedCompilation=true"}),
                ..(restored?new[]{"--no-restore"}:Array.Empty<string>()),
                "-p:RestoreConfigFile="+Local("NuGet.Config"),"-warnaserror","--nologo"];
            Log="> dotnet "+string.Join(" ",args.Select(x=>x.Contains(' ')?'"'+x+'"':x))+"\n";
            var stdout=await child.Run(token,"dotnet.exe",work,args);
            Log+=stdout;
            if(!restored)File.WriteAllText(marker,stamp);
            Log+=$"\n纹理缓存：命中 {generator.TextureHits} / 新编码 {generator.TextureMisses}\n";
            var types=CheckAssembly(Path.Combine(stage,id+".dll"),p);
            Log+=$"\n元数据：ModInitializer + {p.Items.Count(i=>!AncientPlan.Pending(i))} 个主模型、{p.Items.Count(i=>i.CustomPower!=null)} 个附属能力、{p.Powers.Count} 个工程能力\n";
            int pending=p.Items.Count(AncientPlan.Pending);
            if(pending!=0)Log+=$"先古草稿 {pending} 项未实现，未编入本次模组。\n";
            File.WriteAllText(Path.Combine(stage,id+".json"), output.Manifest);
            string pack=Path.Combine(stage,id+".pck"),packKey=Path.Combine(work,"obj","pack.sha");
            string digest=Fingerprint(string.Join("\n",output.Files.OrderBy(k=>k.Key).Select(k=>
                k.Key+":"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(k.Value)))));
            PckArchive archive;
            if(File.Exists(pack)&&File.Exists(packKey)&&File.ReadAllText(packKey)==digest+Hash(pack))
            {
                archive=new PckArchive(pack);
                foreach(var key in archive.Entries.Keys)archive.Read(key);
                Log+="复用已校验资源包\n";
            }
            else
            {
                archive=PckArchive.Pack(pack,output.Files);
                File.WriteAllText(packKey,digest+Hash(pack));
            }
            Log+=$"PCK v3 4.5.1 · flags=2 · {archive.Entries.Count} 项 · 16 字节对齐 · MD5 回读通过\n";
            token.ThrowIfCancellationRequested();
            var dist=Directory.CreateDirectory(Path.Combine(root,"dist",id)).FullName;
            List<OutputFile> files=[];
            foreach(string ext in new[]{".json",".dll",".pck"})
            {
                var dest=Path.Combine(dist,id+ext);
                File.Copy(Path.Combine(stage,id+ext),dest,true);
                files.Add(new(id+ext,new FileInfo(dest).Length,Hash(dest)));
                Log+=$"{id+ext}   {files[^1].Size:N0} bytes   SHA256 {files[^1].Sha256}\n";
            }
            Log+="完成："+dist;
            var result=new BuildResult(id,Log,files,dist,work,timer.ElapsedMilliseconds,types);
            if(!testOnly) builds[id]=(Encode(p),result);
            return result;
        }
        catch(Exception e) { Log+="\n"+e.Message; throw; }
        finally { busy.Release(); }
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
        if(!builds.TryGetValue(Id(p.Id),out var b)||b.snapshot!=Encode(p))throw new InvalidOperationException("请先构建当前版本，再部署");
        if(p.Id.Equals(AncientPlay.Bundle,StringComparison.OrdinalIgnoreCase))
            throw new IOException("SpireWorkshopAncients 是先古专包保留 ID。请使用先古殿堂的「替换并验证 · Steam」。");
        return (b.result,AncientPlay.ReplacesAncients(Path.Combine(b.result.Folder,p.Id+".dll"),p.Id));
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
        string dest=Path.Combine(mods,Id(bundle.Id));
        if(bundle.Id!=AncientPlay.Bundle && File.Exists(Path.Combine(mods,AncientPlay.Bundle,AncientPlay.Bundle+".json")) &&
           AncientPlay.ReplacesAncients(Path.Combine(bundle.Folder,bundle.Id+".dll"),bundle.Id))
            throw new IOException("先古专包已启用，新包也会替换先古。请改用先古殿堂的「替换并验证 · Steam」，避免加载两套规则。");
        foreach(var d in new[]{mods,dest})
        {
            if(Directory.Exists(d) && File.GetAttributes(d).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("拒绝链接目录："+d);
            Directory.CreateDirectory(d);
        }
        if(File.Exists(Path.Combine(dest,bundle.Id+".json"+AncientPlay.PausedSuffix)))
            throw new IOException("该模组已暂停。请在先古殿堂点「替换并验证 · Steam」→「恢复原包」，再部署。");
        string backup=Cache("deploy-backups",bundle.Id,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-ffff"));
        foreach(var f in bundle.Files)
        {
            string to=Path.Combine(dest,f.Name);
            if(File.Exists(to))
            {
                if(File.GetAttributes(to).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("拒绝链接文件："+to);
                Directory.CreateDirectory(backup);
                File.Copy(to,Path.Combine(backup,f.Name));
            }
            File.Copy(Path.Combine(bundle.Folder,f.Name),to,true);
        }
        return "已部署："+dest;
    }
}
