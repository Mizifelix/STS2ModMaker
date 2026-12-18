using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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
    public Project Load(string id) => FromSnapshot(Snapshot(id));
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
    public (string Revision,Project? Project) Sync(string id,string? known) => Access<(string,Project?)>(id,path=>{
        if(!File.Exists(path))return ("",null);
        using var stream=File.OpenRead(path);
        string revision=Convert.ToHexString(SHA256.HashData(stream));
        if(revision==known)return (revision,null); // No deserialisation or image transfer on unchanged polls.
        stream.Position=0;
        var project=JsonSerializer.Deserialize<Project>(stream,Json)??throw new InvalidDataException("空 JSON");
        if(!string.Equals(project.Id,id,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("工程 ID 不匹配");
        return (revision,project);
    });
    static void CheckRevision(string expected,string current)
    {
        if(expected!=current)throw new InvalidOperationException("工程已在其他位置发生变化，本轮未覆盖。请重新载入后重试。");
    }
    internal static void Check(Project p)
    {
        Id(p.Id);
        if(p.AncientScenes is null || p.AncientScenes.Count>3 || p.AncientScenes.Select(s=>s.Act).Distinct().Count()!=p.AncientScenes.Count)
            throw new ArgumentException("每章只能设置一套先古场景");
        foreach(var scene in p.AncientScenes)
        {
            if(scene.Act is <1 or >3 || scene.Name.Length>24 || scene.Name.Any(char.IsControl))
                throw new ArgumentException("先古章节须为 1–3；名称为单行，最多 24 字");
            AncientAnimation.Check(scene);
            foreach(string image in new[]{scene.Background,scene.Portrait,scene.Avatar,scene.DialogueBox})
            {
                if(image.Length==0)continue;
                if(image.Length>32*1024*1024)throw new ArgumentException("每张先古插图最多 24 MiB");
                PckArchive.CheckPng(Convert.FromBase64String(image));
            }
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
    public byte[] Snapshot(string id,string? revision=null) => Access(id,path=>{
        var bytes=File.ReadAllBytes(path);
        if(revision!=null)CheckRevision(revision,Revision(bytes));
        return bytes;
    });
    public static Project FromSnapshot(byte[] bytes) => Decode<Project>(System.Text.Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'));
    public void Commit(string id,byte[] expected,byte[] replacement)
    {
        Project next=FromSnapshot(replacement);
        Check(next);
        if(next.Id!=id)throw new InvalidDataException("工程 ID 不匹配");
        Access(id,path=>{
            if(!File.ReadAllBytes(path).AsSpan().SequenceEqual(expected))
                throw new InvalidOperationException("工程已在其他位置发生变化，本轮未覆盖。请重新载入后重试。");
            WriteProject(path,next,replacement);
            return true;
        });
    }
    void WriteProject(string path,Project p,byte[] bytes)
    {
        foreach(var i in p.Items.Where(i=>i.Kind=="character"))
            CharacterAssets.Ensure(folder,p.Id,i.Id,i.Motion);
        File.WriteAllBytes(path+".tmp",bytes);
        if(File.Exists(path))File.Replace(path+".tmp",path,BackupFile(p.Id));
        else File.Move(path+".tmp",path);
    }
    public string[] Save(Project p) => Save(p,null).Ids;
    public (string[] Ids,string Revision) Save(Project p,string? revision)
    {
        Check(p);
        var bytes=Encoding.UTF8.GetBytes(Encode(p));
        return Access(p.Id,path=>{
            if(revision!=null)CheckRevision(revision,File.Exists(path)?Hash(path):"");
            WriteProject(path,p,bytes);
            return (List(),Revision(bytes));
        });
    }
    public string[] Delete(string id,string? revision=null) => Access(id,path=>{
        if(revision!=null)CheckRevision(revision,File.Exists(path)?Hash(path):"");
        File.Move(path,BackupFile(id));
        return List();
    });
}
