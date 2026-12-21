using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Runtime.CompilerServices;
using static Maker.Core.Workspace;
namespace Maker.Core;

sealed class ProjectStore
{
    readonly string folder;
    public ProjectStore(string folder)
    {
        this.folder = Directory.CreateDirectory(folder).FullName;
        Directory.CreateDirectory(Path.Combine(folder,"backups"));
    }
    string FileFor(string id) => Path.Combine(folder, Id(id)+".json");
    public string[] List() => Directory.GetFiles(folder,"*.json").Select(x=>Path.GetFileNameWithoutExtension(x)).Order().ToArray();
    public Project Load(string id) => ReadLatest(id).Project;
    internal static string Revision(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    // Serialise the compare-and-replace across workbench processes, per project.
    T Access<T>(string id,Func<string,T> action)
    {
        string path=FileFor(id);
        using var gate=new Mutex(false,@"Local\SpireWorkshop.Project."+Revision(Encoding.UTF8.GetBytes(path.ToUpperInvariant())));
        gate.WaitOne();
        try {return action(path);}
        finally {gate.ReleaseMutex();}
    }
    // Only Access touches the per-file history. Stored projects never escape by reference.
    sealed record Versioned(string Revision,Project Project);
    sealed class History
    {
        internal DateTime Written;
        internal long Length;
        internal readonly List<Versioned> Versions=[];
        internal Versioned? Head=>Versions.FirstOrDefault();
        internal Versioned? Find(string revision)=>Versions.Find(v=>v.Revision==revision);
        internal Versioned Remember(FileInfo file,string revision,Project value)
        {
            var saved=Find(revision);
            if(saved!=null)Versions.Remove(saved);
            else
            {
                if(Head!=null)ShareMedia(Head.Project,value);
                saved=new(revision,value);
            }
            Versions.Insert(0,saved);
            if(Versions.Count>13)Versions.RemoveAt(13); // current + 12 old editor bases
            Written=file.LastWriteTimeUtc;
            Length=file.Length;
            return saved;
        }
    }
    readonly ConcurrentDictionary<string,History> histories=new(StringComparer.OrdinalIgnoreCase);
    History CacheFor(string path)=>histories.GetOrAdd(path,static _=>new());

    // Browser saves deserialize fresh strings even when the pixels are unchanged.
    static void ShareMedia(Project prior,Project next)
    {
        static string Share(string old,string value)=>old==value?old:value;
        static void Map(Dictionary<string,string> from,Dictionary<string,string> to)
        {
            foreach(var (key,value) in from)
                if(to.TryGetValue(key,out var other) && other==value)to[key]=value;
        }
        var items=prior.Items.ToDictionary(i=>(i.Kind,i.Id));
        foreach(var item in next.Items)
        {
            if(!items.TryGetValue((item.Kind,item.Id),out var old))continue;
            item.Png=Share(old.Png,item.Png);
            if(item.Motion is not {} motion || old.Motion is not {} prev)continue;
            Map(prev.Images,motion.Images);
            Map(prev.Spine,motion.Spine);
            foreach(var (slot,frames) in motion.Frames)
                if(prev.Frames.TryGetValue(slot,out var earlier))
                    for(int n=0;n<Math.Min(earlier.Count,frames.Count);n++)frames[n]=Share(earlier[n],frames[n]);
        }
        foreach(var scene in next.AncientScenes)
        {
            if(prior.AncientScenes.Find(s=>s.Act==scene.Act) is not {} old)continue;
            scene.Background=Share(old.Background,scene.Background);
            scene.Portrait=Share(old.Portrait,scene.Portrait);
            scene.Avatar=Share(old.Avatar,scene.Avatar);
            scene.DialogueBox=Share(old.DialogueBox,scene.DialogueBox);
            scene.Voice=Share(old.Voice,scene.Voice);
            scene.FarewellVoice=Share(old.FarewellVoice,scene.FarewellVoice);
        }
    }

    Versioned Current(string path)
    {
        var file=new FileInfo(path);
        var history=CacheFor(path);
        if(history.Head is {} head && file.LastWriteTimeUtc==history.Written && file.Length==history.Length)
            return head;
        var bytes=File.ReadAllBytes(path);
        var revision=Revision(bytes);
        var project=history.Find(revision)?.Project??FromSnapshot(bytes);
        if(!string.Equals(project.Id,Path.GetFileNameWithoutExtension(path),StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("工程 ID 不匹配");
        return history.Remember(file,revision,project);
    }

    public (Project Project,string Revision) ReadLatest(string id)=>Access(id,path=>{
        var latest=Current(path);
        return (StudioPatch.DeepCopy(latest.Project),latest.Revision);
    });
    internal (Project Project,string Revision) ReadVersion(string id,string? expected=null)=>ReadLatest(id);
    public (string Revision,Project? Project) Sync(string id,string? known) => Access<(string,Project?)>(id,path=>{
        if(!File.Exists(path))return ("",null);
        var latest=Current(path);
        return (latest.Revision,latest.Revision==known?null:StudioPatch.DeepCopy(latest.Project));
    });

    // StudioPatch copies share immutable strings. Validate each once without decoding the entire image.
    static readonly ConditionalWeakTable<string,object> checkedPng=new();
    static void CheckImage(string png)
    {
        if(png.Length==0)return;
        checkedPng.GetValue(png,static data=>{
            if(data.Length is <32 or >32*1024*1024 || !System.Buffers.Text.Base64.IsValid(data.AsSpan()))
                throw new InvalidDataException("图片不是有效的 PNG Base64，或超过 24 MiB。");
            PckArchive.CheckPng(Convert.FromBase64String(data[..32]));
            return new object();
        });
    }

    internal static void Check(Project p)
    {
        Id(p.Id);
        if(p.HiddenAncientTemplates is null || p.HiddenAncientTemplates.Any(id=>GameDecompiler.PresetName(id)=="") ||
            p.HiddenAncientTemplates.Distinct().Count()!=p.HiddenAncientTemplates.Count)
            throw new ArgumentException("移除的先古模板必须使用不重复的内置模板 ID。");
        if(p.AncientScenes is null || p.AncientScenes.Count>3 || p.AncientScenes.Select(s=>s.Act).Distinct().Count()!=p.AncientScenes.Count)
            throw new ArgumentException("每章只能设置一套先古场景");
        foreach(var scene in p.AncientScenes)
        {
            if(scene.Act is <1 or >3 || scene.Name.Length>24 || scene.Name.Any(char.IsControl))
                throw new ArgumentException("先古章节须为 1–3；名称为单行，最多 24 字");
            if(scene is not {BoxX:>=-80 and <=80,BoxY:>=-85 and <=45,BoxScale:>=40 and <=200})
                throw new ArgumentException($"第{scene.Act}章对话框：横向位置 -80～80%，纵向位置 -85～45%，缩放 40～200%。");
            if(scene is not {BoxWidth:>=240 and <=1500,BoxHeight:>=40 and <=360,
                TextPadX:>=6 and <=180,TextPadY:>=4 and <=120,FontSize:>=14 and <=52})
                throw new ArgumentException($"第{scene.Act}章对话框：宽度 240～1500、最小高度 40～360、左右内距 6～180、上下内距 4～120、字号 14～52 px。");
            if(scene is not {AvatarSize:>=28 and <=320,AvatarGap:>=-160 and <=240,
                AvatarX:>=-360 and <=360,AvatarY:>=-360 and <=360})
                throw new ArgumentException($"第{scene.Act}章对话框头像：大小 28～320、间距 -160～240、横纵偏移 ±360 px。");
            if(scene is not {TitleX:>=-60 and <=60,TitleY:>=-45 and <=65,TitleScale:>=30 and <=180})
                throw new ArgumentException($"第{scene.Act}章大标题：横向位置 -60～60%，纵向位置 -45～65%，缩放 30～180%。");
            AncientAnimation.Check(scene);
            ArtFit.Check(scene.BackgroundFit);
            ArtFit.Check(scene.PortraitFit);
            ArtFit.Check(scene.AvatarFit);
            ArtFit.Check(scene.DialogueBoxFit);
            foreach(string image in new[]{scene.Background,scene.Portrait,scene.Avatar,scene.DialogueBox})CheckImage(image);
        }
        if(p.Framework is null || p.Framework.Count>32)throw new ArgumentException("框架应为文件名和源码的映射，最多 32 个文件。");
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var (name,source) in p.Framework)
        {
            if(!names.Add(Id(name)))throw new ArgumentException("框架文件名重复（不区分大小写）："+name);
            if(source is null || source.Length>131072)throw new ArgumentException($"框架文件 {name} 必须是文本，最多 131072 个字符。");
        }
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var power in p.Powers)
            if(!ids.Add(GameDecompiler.Slug(Id(power.Id))))throw new ArgumentException("工程能力 ID 重复："+power.Id);
        foreach (var i in p.Items)
        {
            ArtFit.Check(i.ArtFit);
            CheckImage(i.Png);
            if(i.Motion!=null)
                foreach(var image in i.Motion.Images.Values.Concat(i.Motion.Frames.Values.SelectMany(f=>f)))CheckImage(image);
            void CheckLogic(Logic logic)
            {
                if(logic.PreConditionMode is not ("none" or "glow" or "require" or "branch") ||
                   logic.PreConditionMode=="glow" && i.Kind!="card")
                    throw new ArgumentException(i.Id+" 前置模式无效，金光仅用于卡牌。");
                if(logic.HasCode && (i.Kind is "character" or "encounter" || i.Kind=="relic" && i.Hook=="Custom"))
                    throw new ArgumentException(i.Id+" 请选择具体触发钩子后再设置前后置逻辑。");
            }
            CheckLogic(i);
            foreach(var m in i.Moves)CheckLogic(m);
            if(i.Kind=="event")
            {
                static bool Range(int lo,int hi)=>lo>=0 && (hi==0||hi>=lo);
                var rule=i.Spawn;
                if(!Range(rule.MinFloor,rule.MaxFloor)||!Range(rule.MinGold,rule.MaxGold)||
                   !Range(rule.MinHpPct,rule.MaxHpPct)||rule.MaxHpPct>100||rule.MinHpPct>100)
                    throw new ArgumentException(i.Zh+" 的出现区间有误，最低值不能超过上限，生命百分比须在 0–100 之间。");
                foreach(var a in i.Pages.SelectMany(page=>page.Choices))
                {
                    CheckLogic(a);
                    if(a.NeedGold<0||a.NeedHp<0||!Range(a.MinHpPct,a.MaxHpPct)||a.MaxHpPct>100||a.MinHpPct>100||
                       a.FailMode is not ("lock" or "hide"))
                        throw new ArgumentException(i.Zh+"「"+a.Zh+"」门槛区间或失败方式有误。");
                }
            }
            var vars=new HashSet<string>(StringComparer.Ordinal);
            foreach(var v in i.Vars)
            {
                ProjectCompletion.CheckVar(v.Name);
                if(!vars.Add(v.Name))throw new ArgumentException(i.Id+" 变量重复："+v.Name);
            }
            if (i.Kind is not ("card" or "relic" or "event" or "potion" or "character" or "monster" or "encounter")) throw new ArgumentException("未知模型类型");
            if (!ids.Add(GameDecompiler.Slug(Id(i.Id)))) throw new ArgumentException("模型 ID 或本地化键重复："+i.Id);
            if(i.Kind=="character")
            {
                i.Motion?.Check();
                if(i.StartingHp<=0||i.StartingGold<0||i.MaxEnergy<=0||i.BaseOrbSlots<0)
                    throw new ArgumentException("角色生命和能量须大于零，金币和充能球槽不能为负。");
                if(!System.Text.RegularExpressions.Regex.IsMatch(i.PoolColor,@"\A#?[0-9a-fA-F]{6}\z"))
                    throw new ArgumentException("卡池主题色须为六位 RGB 颜色。");
                foreach(var pool in new[]{"CardPool","RelicPool","PotionPool"})
                    if(!ids.Add(GameDecompiler.Slug(i.Id+pool)))throw new ArgumentException("专属池 ID 冲突："+i.Id+pool);
            }
            if (i.CustomPower!=null && !ids.Add(GameDecompiler.Slug(i.Id+"Power")))throw new ArgumentException("附属能力 ID 冲突："+i.Id+"Power");
        }
    }
    public static Project Import(string file)
    {
        var p = Decode<Project>(File.ReadAllText(file));
        Check(p);
        return p;
    }
    string BackupFile(string id) => Path.Combine(folder,"backups",$"{id}.{DateTime.UtcNow:yyyyMMdd-HHmmss-fffffff}.json");
    public byte[] Snapshot(string id)=>Access(id,File.ReadAllBytes);
    static ReadOnlySpan<byte> Content(byte[] bytes)=>bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble)?bytes.AsSpan(3):bytes;
    public static Project FromSnapshot(byte[] bytes)=>JsonSerializer.Deserialize<Project>(Content(bytes),Json)??throw new InvalidDataException("空 JSON");

    internal object Result(string id)
    {
        // A later turn may already have saved. Never label its document with an older hash.
        var (project,revision)=ReadLatest(id);
        return new{project,revision};
    }

    // All mutations serialize per project. Readers can still take the last committed
    // version during a long compiler pass. Never await while owning the named Mutex.
    readonly ConcurrentDictionary<string,SemaphoreSlim> writers=new(StringComparer.OrdinalIgnoreCase);
    SemaphoreSlim Writer(string id)=>writers.GetOrAdd(id,static _=>new(1,1));
    T Write<T>(string id,Func<string,T> action)
    {
        var writer=Writer(id);
        writer.Wait();
        try {return Access(id,action);}
        finally {writer.Release();}
    }

    // Caller owns Access. ReplaceFile moves the displaced JSON straight into the
    // turn snapshot (or the normal save backup) without re-encoding the old file.
    string Replace(string path,Project project,string? backup,CancellationToken token,byte[]? raw=null)
    {
        token.ThrowIfCancellationRequested();
        Check(project);
        foreach(var item in project.Items.Where(i=>i.Kind=="character"))
            CharacterAssets.Ensure(folder,project.Id,item.Id,item.Motion);
        var snapshot=StudioPatch.DeepCopy(project);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            string revision;
            if(raw==null)
            {
                using(var stream=File.Create(temp))JsonSerializer.Serialize(stream,project,Json);
                revision=Hash(temp);
            }
            else
            {
                File.WriteAllBytes(temp,raw);
                revision=Revision(raw);
            }
            token.ThrowIfCancellationRequested();
            if(File.Exists(path))File.Replace(temp,path,backup);
            else File.Move(temp,path);
            CacheFor(path).Remember(new FileInfo(path),revision,snapshot);
            return revision;
        }
        finally {File.Delete(temp);}
    }

    internal sealed record Publication(string Before,string After,StudioEdit[] Changes);

    internal async Task<Publication> PublishRebased(Project baseline,string revision,Project candidate,
        StudioEdit[] edits,string? before,CancellationToken token,Func<Project,Task>? verify=null)
    {
        var id=baseline.Id;
        if(candidate.Id!=id)throw new InvalidDataException("工程 ID 不匹配");
        async Task<(Project Project,StudioEdit[] Changes)> Prepare(Versioned latest)
        {
            token.ThrowIfCancellationRequested();
            if(revision==latest.Revision)return (candidate,edits);
            var next=StudioPatch.Apply(baseline,latest.Project,edits,overwrite:true);
            if(verify!=null)await verify(next);
            return (next,StudioPatch.Diff(latest.Project,next));
        }

        // Expensive validation never holds the project mutex. In the normal path
        // manual saves can proceed while the compiler checks a rebased candidate.
        var writer=Writer(id);
        for(int attempt=1;attempt<3;attempt++)
        {
            var latest=Access(id,Current);
            var (next,changes)=await Prepare(latest);
            await writer.WaitAsync(token);
            try
            {
                var saved=Access<Publication?>(id,path=>{
                    if(Current(path).Revision!=latest.Revision)return null;
                    return new(latest.Revision,Replace(path,next,before,token),changes);
                });
                if(saved!=null)return saved;
            }
            finally {writer.Release();}
        }

        // A third attempt reserves this project's writer and pins its on-disk
        // base against external replacement during validation. Reads stay available.
        await writer.WaitAsync(token);
        try
        {
            using var pin=File.OpenRead(FileFor(id));
            var latest=Access(id,Current);
            var (next,changes)=await Prepare(latest);
            return Access(id,path=>{
                pin.Dispose();
                return new Publication(latest.Revision,Replace(path,next,before,token),changes);
            });
        }
        finally {writer.Release();}
    }

    // An intervening save is not an error: the caller switches to field-level inverse.
    internal bool TryRestore(string id,string expected,string before,string pristine,CancellationToken token)=>
        Write(id,path=>{
            if(Current(path).Revision!=expected)return false;
            var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                token.ThrowIfCancellationRequested();
                File.Copy(before,temp);
                if(Hash(temp)!=pristine)throw new InvalidDataException("撤销快照校验失败。");
                var history=CacheFor(path);
                var restored=history.Find(pristine)?.Project??FromSnapshot(File.ReadAllBytes(temp));
                if(restored.Id!=id)throw new InvalidDataException("工程 ID 不匹配");
                token.ThrowIfCancellationRequested();
                File.Replace(temp,path,null);
                history.Remember(new FileInfo(path),pristine,restored);
                return true;
            }
            finally {File.Delete(temp);}
        });

    internal void UndoLegacy(string id,string file,ChatMessage turn,CancellationToken token)=>Write(id,path=>{
        var latest=Current(path);
        var bytes=File.ReadAllBytes(file);
        if(turn.BeforeHash!=null && Revision(bytes)!=turn.BeforeHash)throw new InvalidDataException("撤销快照校验失败。");
        var before=FromSnapshot(bytes);
        if(before.Id!=id)throw new InvalidDataException("工程 ID 不匹配");
        var changes=turn.AppliedEdits;
        if(changes==null && turn.AppliedHash is {} hash && CacheFor(path).Find(hash) is {} prior)
            changes=StudioPatch.Diff(before,prior.Project);
        // Pre-upgrade messages without a diff or a known after-image are snapshot restores.
        if(changes==null)return Replace(path,before,BackupFile(id),token,bytes);
        var inverse=StudioPatch.Inverse(before,latest.Project,changes);
        var merged=StudioPatch.Apply(latest.Project,latest.Project,inverse,overwrite:true);
        return Replace(path,merged,BackupFile(id),token);
    });

    public void Commit(string id,byte[] expected,byte[] replacement)
    {
        Project next=FromSnapshot(replacement);
        if(next.Id!=id)throw new InvalidDataException("工程 ID 不匹配");
        Write(id,path=>{
            var latest=Current(path);
            if(Revision(expected)==latest.Revision)
                return Replace(path,next,BackupFile(id),default,replacement);
            var basis=FromSnapshot(expected);
            var merged=StudioPatch.Apply(basis,latest.Project,StudioPatch.Diff(basis,next),overwrite:true);
            return Replace(path,merged,BackupFile(id),default);
        });
    }

    public string[] Save(Project p)=>Save(p,null).Ids;
    public (string[] Ids,string Revision,Project? Merged) Save(Project candidate,string? expectedRevision,
        GameDecompiler? completeWith=null)=>Write<(string[],string,Project?)>(candidate.Id,path=>{
        var next=candidate;
        bool merged=false;
        if(expectedRevision!=null && File.Exists(path))
        {
            var latest=Current(path);
            if(latest.Revision!=expectedRevision)
            {
                merged=true;
                if(CacheFor(path).Find(expectedRevision) is {} basis)
                {
                    var userEdits=StudioPatch.Diff(basis.Project,candidate);
                    if(userEdits.Length==0)return (List(),latest.Revision,StudioPatch.DeepCopy(latest.Project));
                    next=StudioPatch.Apply(basis.Project,latest.Project,userEdits,overwrite:true);
                }
                // Missing base: the editor wins, but File.Replace retains the old disk bytes.
            }
        }
        bool changed=completeWith!=null && ProjectCompletion.Apply(next,completeWith);
        var revision=Replace(path,next,BackupFile(candidate.Id),default);
        return (List(),revision,merged || changed?next:null);
    });

    public string[] Delete(string id,string? revision=null)=>Write(id,path=>{
        if(File.Exists(path))File.Move(path,BackupFile(id));
        histories.TryRemove(path,out _);
        return List();
    });
}
