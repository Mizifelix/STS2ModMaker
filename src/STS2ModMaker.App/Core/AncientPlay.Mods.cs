using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static Maker.Core.Workspace;

namespace Maker.Core;

static partial class AncientPlay
{
    internal const string PausedSuffix=".sts2maker-paused";
    internal sealed record ModCheck(string Stamp,string[] Mods,string[] Conflicts,string Pause,string Paused)
    {
        // Excludes the three files we replace. A consented rename keeps the same logical path.
        internal string[] Copies {get;init;}=[];
        internal required string OtherStamp {get;init;}
    }

    // Never load or invoke a mod to check it. These are the two generated Harmony patch classes.
    internal static bool ReplacesAncients(string dll,string id)=>WorkshopModule(dll,id).Replaces;
    static (bool Generated,bool Replaces) WorkshopModule(string dll,string id)
    {
        using var file=File.OpenRead(dll);
        using var pe=new PEReader(file);
        if(!pe.HasMetadata)return default;
        var md=pe.GetMetadataReader();
        if(!md.IsAssembly || !md.GetString(md.GetAssemblyDefinition().Name).Equals(id,StringComparison.OrdinalIgnoreCase))return default;
        bool entry=false,patch=false;
        foreach(var h in md.TypeDefinitions)
        {
            var type=md.GetTypeDefinition(h);
            if(type.IsNested || !md.StringComparer.Equals(type.Namespace,"Mod_"+id))continue;
            switch(md.GetString(type.Name))
            {
                case "ModEntry":entry=true;break;
                case "WorkshopAncientRewards":case "WorkshopAncientVisuals":patch=true;break;
            }
        }
        return (entry,entry && patch);
    }

    // Read-only, including when mods does not yet exist. Only canonical paths can be switched.
    internal static ModCheck InspectMods(string mods,string projectId)=>Scan(mods,projectId,false,true);

    static ModCheck Scan(string mods,string projectId,bool installing,bool replaces,bool quick=false)
    {
        List<string> copies=[];
        bool owner=false,special=false;
        List<string> extra=[];
        Id(projectId);
        var cmp=StringComparer.OrdinalIgnoreCase;
        string own=Path.Combine(Bundle,Bundle+".json");
        string current=Path.Combine(projectId,projectId+".json");
        List<string> manifests=[],others=[],problems=[],versions=[];
        Dictionary<string,string> ids=new(cmp);
        string pause="",paused="",ownVersion="";
        void Visit(DirectoryInfo dir)
        {
            if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint)){problems.Add("不跟随模组目录链接："+dir.FullName);return;}
            foreach(var entry in dir.EnumerateFileSystemInfos())
            {
                string rel=Path.GetRelativePath(mods,entry.FullName);
                if(entry.Attributes.HasFlag(FileAttributes.ReparsePoint))problems.Add("请移出模组链接："+rel);
                else if(entry is DirectoryInfo sub)Visit(sub);
                else if(cmp.Equals(entry.Extension,".json")||cmp.Equals(rel,current+PausedSuffix))manifests.Add(rel);
            }
        }
        if(Directory.Exists(mods))Visit(new DirectoryInfo(mods));
        if(problems.Count>0)return new("",[],[..problems],"",""){OtherStamp=""};

        foreach(string rel in manifests.Order(cmp))
        {
            bool off=cmp.Equals(rel,current+PausedSuffix);
            string logical=off?rel[..^PausedSuffix.Length]:rel;
            bool target=cmp.Equals(logical,own);
            string path=Path.Combine(mods,rel),baseFile=Path.Combine(mods,logical);
            string stem=Path.GetFileNameWithoutExtension(logical);
            string dll=Path.ChangeExtension(baseFile,".dll"),pack=Path.ChangeExtension(baseFile,".pck");
            bool conventional=target||off||cmp.Equals(stem,Path.GetFileName(Path.GetDirectoryName(logical)))||File.Exists(dll)||File.Exists(pack);
            if(new FileInfo(path).Length>2*1024*1024)
            {
                if(conventional)problems.Add("模组清单超过 2 MiB，无法核对："+rel);
                continue;
            }
            string id;
            bool usesDll;
            var bytes=File.ReadAllBytes(path);
            try
            {
                using var doc=JsonDocument.Parse(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'));
                var node=doc.RootElement;
                if(node.ValueKind!=JsonValueKind.Object || !node.TryGetProperty("id",out var field) ||
                   field.ValueKind!=JsonValueKind.String || string.IsNullOrWhiteSpace(field.GetString()))
                {
                    if(target||off||installing&&cmp.Equals(logical,current)||File.Exists(dll)||File.Exists(pack))problems.Add("清单缺少有效 id："+rel);
                    continue;
                }
                id=field.GetString()!;
                usesDll=!node.TryGetProperty("has_dll",out var flag)||flag.ValueKind!=JsonValueKind.False;
                if(!conventional && !cmp.Equals(id,stem) && !cmp.Equals(id,Bundle) &&
                    !node.TryGetProperty("has_dll",out _) && !node.TryGetProperty("has_pck",out _))continue;
                if(id.Any(char.IsControl)){problems.Add("模组 id 包含控制字符："+rel);continue;}
            }
            catch(JsonException)
            {
                if(conventional)problems.Add("模组清单 JSON 格式损坏，请修复："+rel);
                continue;
            }

            // A quick replacement backs up the paused manifest instead of reactivating
            // the old DLL. It can therefore repair an incomplete or already resumed install.
            if(quick && off)
            {
                if(!cmp.Equals(projectId,id))problems.Add("暂停的包与当前工程不匹配："+rel);
                else paused=rel;
                continue;
            }
            var resource=new FileInfo(pack);
            // A quick install never reuses an approval stamp. Do not hash unrelated DLLs.
            var version=quick?"":Encode(new{logical,json=Convert.ToHexString(SHA256.HashData(bytes)),
                code=File.Exists(dll)?Hash(dll):"",size=resource.Exists?resource.Length:-1,time=resource.LastWriteTimeUtc.Ticks});
            if(target)
            {
                if(!cmp.Equals(id,Bundle))problems.Add($"专包位置属于其他模组 {id}，拒绝覆盖：{rel}");
                special=cmp.Equals(id,Bundle);
                ownVersion=version;
                continue;
            }
            versions.Add(version);
            if(cmp.Equals(id,Bundle))
            {
                if(!installing)copies.Add(rel);
                problems.Add($"先古专包 ID 重复：{rel}。只保留 {own}，请把副本移到 mods 之外。");
                continue;
            }
            if(!installing && cmp.Equals(id,projectId))
            {
                if(cmp.Equals(logical,current))owner=true;
                else extra.Add(rel);
            }
            if(installing && cmp.Equals(current,logical) && !cmp.Equals(projectId,id))
                problems.Add($"目标目录属于 {id}，不能用 {projectId} 覆盖：{rel}");
            if(installing && cmp.Equals(projectId,id) && !cmp.Equals(logical,current))
            {
                copies.Add(rel);
                continue;
            }
            if(!ids.TryAdd(id,rel))problems.Add($"模组 ID 重复：{id}（{ids[id]} 和 {rel}）。请将多余版本移到 mods 外。");
            if(!off)others.Add($"{id} · {rel}");
            if(off && File.Exists(baseFile)){problems.Add($"原清单与暂停副本同时存在，拒绝覆盖：{current}");continue;}
            if(installing && !off && (!replaces || cmp.Equals(projectId,id)))continue;
            bool hooks;
            try{hooks=usesDll && File.Exists(dll) && ReplacesAncients(dll,id);}
            catch(BadImageFormatException){problems.Add($"无法读取模组 DLL 元数据，请检查：{Path.ChangeExtension(rel,".dll")}");continue;}
            if(off && (!hooks||!cmp.Equals(id,projectId)))problems.Add("暂停的包与当前工程不匹配，请核对："+rel);
            else if(hooks)
            {
                if(!cmp.Equals(id,projectId)||!cmp.Equals(logical,current))
                    problems.Add($"另一份工坊模组也会替换先古：{rel}。请先停用它，或切换到对应工程。");
                else if(off)paused=rel;
                else pause=rel;
            }
        }
        if(!installing)
        {
            if(!special)copies.Clear();
            if(owner)copies.AddRange(extra);
        }
        static string Digest(string text)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        string external=Digest(Encode(versions.Order(StringComparer.Ordinal)));
        return new(Digest(Encode(new{projectId,ownVersion,external,pause,paused})),[..others],[..problems],pause,paused){OtherStamp=external,Copies=[..copies]};
    }

    internal static string[] ParkCopies(string mods,string projectId,string stamp)
    {
        var check=InspectMods(mods,projectId);
        if(check.Stamp!=stamp || check.Copies.Length==0)throw new IOException("清单已变化，请重新检查。");
        var moved=new Stack<(string From,string To)>();
        try
        {
            foreach(var name in check.Copies)
            {
                var path=Path.Combine(mods,name);
                string backup=Path.Combine(Directory.CreateDirectory(Cache("deploy-backups",projectId+"-"+Guid.NewGuid().ToString("N"))).FullName,Path.GetFileName(path)+".off");
                File.Move(path,backup);
                moved.Push((path,backup));
            }
            if(InspectMods(mods,projectId).Conflicts.Length!=0)
                throw new IOException("仍有其他冲突，已取消本次清单切换。");
        }
        catch
        {
            foreach(var pair in moved)File.Move(pair.To,pair.From);
            throw;
        }
        return moved.Select(m=>m.To).ToArray();
    }

    internal static string[] ParkDesktop(string projectId,string stamp)
    {
        using var lease=DeploymentLock();
        StopIfRunning();
        return ParkCopies(Path.Combine(Game,"mods"),projectId,stamp);
    }

    internal sealed record InstallReview(string Stamp,string[] Conflicts,string[] Pause,string Resume);
    internal static InstallReview ReviewInstall(string mods,string id,bool replaces)
    {
        var check=Scan(mods,id,true,replaces);
        var pause=check.Copies.ToList();
        if(replaces && File.Exists(Path.Combine(mods,Bundle,Bundle+".json")))pause.Add(Path.Combine(Bundle,Bundle+".json"));
        string stamp=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Encode(new{check.Stamp,id,replaces,pause,check.Paused}))));
        return new(stamp,check.Conflicts,[..pause],check.Paused);
    }

    // Only names from a fresh scan are used; a client cannot supply paths to pause.
    internal static async Task<string> SwitchInstall(string mods,BuildResult build,bool replaces,string stamp,string run,Action verify)
    {
        var id=Id(build.Id);
        var review=ReviewInstall(mods,id,replaces);
        if(review.Conflicts.Length!=0)throw new IOException(string.Join("\n",review.Conflicts));
        if(stamp!=review.Stamp)throw new IOException("模组清单在确认后已变化，请重新部署。");
        string dest=Path.Combine(mods,id);
        var changes=new Stack<(string From,string To)>();
        void Move(string from,string to)
        {
            File.Move(from,to);
            changes.Push((from,to));
        }
        try
        {
            foreach(var rel in review.Pause)
            {
                string file=Path.Combine(mods,rel);
                string backup=Path.Combine(run,"disabled",rel+".off");
                Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                Move(file,backup);
            }
            if(review.Resume!="")
            {
                string file=Path.Combine(mods,review.Resume);
                Move(file,file[..^PausedSuffix.Length]);
            }
            await ReplaceAndVerify(build,dest,run,()=>{
                verify();
                var after=ReviewInstall(mods,id,replaces);
                if(after.Conflicts.Length!=0 || after.Pause.Length!=0 || after.Resume!="")
                    throw new IOException("部署后仍发现冲突，请重新检查。");
                return Task.CompletedTask;
            });
        }
        catch
        {
            foreach(var (from,to) in changes)File.Move(to,from);
            throw;
        }
        return "已核验并部署："+dest+(review.Pause.Length==0?"":"；已备份并停用清单（勿同时启用同 ID）："+
            string.Join("、",changes.Where(c=>c.To.EndsWith(".off")).Select(c=>c.To)));
    }

    static ModCheck ConfirmMods(string mods,string projectId,string stamp)
    {
        var check=InspectMods(mods,projectId);
        if(check.Conflicts.Length!=0)throw new IOException(string.Join("\n",check.Conflicts));
        if(check.Stamp!=stamp)throw new IOException("模组在确认后发生变化。请重新检查后再继续。");
        return check;
    }

    internal static async Task PauseProject(string mods,string projectId,string stamp,bool pauseProject,Func<Task> install)
    {
        var check=ConfirmMods(mods,projectId,stamp);
        if(pauseProject!=(check.Pause!=""))throw new InvalidOperationException("请重新检查，并确认是否暂停本工程旧包。");
        if(!pauseProject){await install();return;}
        string manifest=Path.Combine(mods,check.Pause);
        File.Move(manifest,manifest+PausedSuffix);
        try{await install();}
        catch
        {
            File.Move(manifest+PausedSuffix,manifest);
            throw;
        }
    }

    internal static void RestoreProject(string mods,string projectId,string stamp)
    {
        var check=ConfirmMods(mods,projectId,stamp);
        if(check.Paused=="")throw new InvalidOperationException("本工程没有已暂停的原包。");
        string saved=Path.Combine(mods,check.Paused);
        string active=Path.Combine(mods,Bundle,Bundle+".json");
        string backup=Cache("deploy-backups",Bundle+"-"+Guid.NewGuid().ToString("N"),Bundle+".json.off");
        bool swap=File.Exists(active);
        if(swap)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
            File.Move(active,backup);
        }
        try{File.Move(saved,saved[..^PausedSuffix.Length]);}
        catch
        {
            if(swap)File.Move(backup,active);
            throw;
        }
    }

    public static string Restore(string projectId,string stamp)
    {
        using var lease=DeploymentLock();
        StopIfRunning();
        RestoreProject(Path.Combine(Game,"mods"),projectId,stamp);
        return $"已恢复 {projectId}，先古专包已停用。没有启动游戏。";
    }
}
