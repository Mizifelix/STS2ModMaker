using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using static Maker.Core.Workspace;
namespace Maker.Core;

// Media is carried in exported project JSON, never in an assistant request.
sealed class CharacterMotion
{
    public string Mode {get;set;}="frames";
    public Dictionary<string,List<string>> Frames {get;set;}=[];
    public Dictionary<string,string> Images {get;set;}=[];
    public Dictionary<string,string> Spine {get;set;}=[];
    public Dictionary<string,int> Fps {get;set;}=[];
    public double Scale {get;set;}=1;
    public double X {get;set;}
    public double Y {get;set;}
    public double AnchorX {get;set;}=.5;
    public double AnchorY {get;set;}=1;
    public bool Flip {get;set;}
    public double Breath {get;set;}=3;
    public double Speed {get;set;}=1;
    public void Check()
    {
        if(Mode is not ("template" or "frames" or "spine") || Scale is < .1 or > 4 || Math.Abs(X)>600 || Math.Abs(Y)>600
            || AnchorX is <0 or >1 || AnchorY is <0 or >1 || Breath is <0 or >20 || Speed is <0 or >5 ||
            Fps.Any(k=>k.Value is <1 or >60 || !CharacterAssets.Actions.ContainsKey(k.Key)) ||
            Frames.Any(k=>!CharacterAssets.Actions.ContainsKey(k.Key)) || Images.Keys.Any(k=>!CharacterAssets.Parts.ContainsKey(k)) ||
            Spine.Keys.Any(k=>!CharacterAssets.SpineFile(k)))
            throw new InvalidDataException("动作、素材名或播放参数不合法，请检查角色配置。");
    }
}

static class CharacterAssets
{
    internal static readonly Dictionary<string,string> Actions=new(){
        ["idle"]="待机",["attack"]="攻击",["hit"]="受击",["cast"]="施法",["low"]="残血",["dead"]="倒地"};
    internal static readonly Dictionary<string,string> Parts=new(){
        ["portrait"]="选人立绘",["avatar"]="选人头像",["camp"]="营地篝火",["energy"]="能量球"};
    static readonly Dictionary<string,string> Modes=new(){["frames"]="图片帧动画",["template"]="复用原版角色骨骼",["spine"]="导入骨骼"};
    const string Config="角色配置.json";
    static readonly object gate=new();
    internal static bool SpineFile(string s)=>Regex.IsMatch(s,@"\A[\p{L}\d_ -][\p{L}\d_. -]*\.(skel|atlas|png|tres|res|spatlas|spskel)\z",RegexOptions.IgnoreCase)
        && !Regex.IsMatch(s,@"^(con|prn|aux|nul|com\d|lpt\d)\.",RegexOptions.IgnoreCase);
    sealed record Settings(string 驱动方式,Dictionary<string,int> 每秒帧数,double 呼吸幅度,double 呼吸速度,double 缩放,double 水平偏移,double 垂直偏移,double 水平锚点,double 垂直锚点,bool 左右翻转);
    static string Configuration(CharacterMotion m)=>Encode(new Settings(Modes[m.Mode],
        Actions.ToDictionary(k=>k.Value,k=>m.Fps.GetValueOrDefault(k.Key,10)),m.Breath,m.Speed,m.Scale,m.X,m.Y,m.AnchorX,m.AnchorY,m.Flip));
    static string Safe(string path)
    {
        if((File.Exists(path)||Directory.Exists(path)) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("素材文件夹不接受链接："+path);
        return path;
    }
    static string Folder(string parent,params string[] names)
    {
        foreach(var n in names)parent=Directory.CreateDirectory(Safe(Path.Combine(parent,n))).FullName;
        return parent;
    }
    static string Slot(string root,string slot)=>slot=="spine"?Folder(root,"骨骼动画"):
        Actions.TryGetValue(slot,out var dir)?Folder(root,"动画帧",dir):Folder(root,"立绘与界面");
    static string[] FilesFor(string root,string slot)
    {
        string dir=Slot(root,slot);
        if(Parts.TryGetValue(slot,out var name)){
            var path=Safe(Path.Combine(dir,name+".png"));
            return File.Exists(path)?[path]:[];
        }
        if(slot!="spine"&&!Actions.ContainsKey(slot))throw new ArgumentException("未知素材部位");
        return Directory.EnumerateFiles(dir).Where(s=>slot=="spine"?SpineFile(Path.GetFileName(s)):s.EndsWith(".png",StringComparison.OrdinalIgnoreCase))
            .Select(Safe).OrderBy(s=>Regex.Replace(s,@"\d+",m=>m.Value.PadLeft(12,'0')),StringComparer.OrdinalIgnoreCase).ToArray();
    }
    static IEnumerable<string> Slots=>Actions.Keys.Concat(Parts.Keys).Append("spine");
    public static string Ensure(string projectFolder,string project,string hero,CharacterMotion? imported=null)
    {
        lock(gate)
        {
            var path=Folder(Safe(projectFolder),Id(project)+"_assets","characters",Id(hero));
            foreach(string k in Slots)Slot(path,k);
            string cfg=Safe(Path.Combine(path,Config));
            var help=Safe(Path.Combine(path,"放图说明.txt"));
            if(!File.Exists(help))File.WriteAllText(help,"""
                一名角色一个文件夹。放好图片后回到「外观与动画」点「从文件夹同步素材」，再保存工程。
                立绘与界面：选人立绘.png、选人头像.png、营地篝火.png、能量球.png。
                动画帧：待机、攻击、受击、施法、残血、倒地。按 01.png、02.png 顺序放透明图片；单图也能呼吸。
                设置文件中的帧率为 1–60，呼吸幅度为百分比，锚点为 0–1。游戏中的残血线为 30%。
                骨骼动画：可放 skel / atlas / png 和兼容游戏版本、依赖齐全的 SpineSkeletonDataResource 资源。
                原始文件随包导出；优先使用已导入的 .tres 或 .res。游戏未开放原始加载接口时会保留模板。请使用模板同名动作。
                在编辑器中替换、排序、删除帧时，旧素材保存在「替换前」内。文件夹外部的改动需先同步。
                """);
            if(!File.Exists(cfg))
            {
                var m=imported??new();
                m.Check();
                if(imported!=null)foreach(var slot in Slots)if(FilesFor(path,slot).Length==0)Replace(path,m,slot);
                File.WriteAllText(cfg,Configuration(m));
            }
            return path;
        }
    }
    static void Replace(string root,CharacterMotion m,string slot)
    {
        Dictionary<string,string> data=Actions.ContainsKey(slot)?
            (m.Frames.GetValueOrDefault(slot)??[]).Select((v,n)=>(v,n)).ToDictionary(p=>$"{p.n+1:D3}.png",p=>p.v):
            slot=="spine"?m.Spine:m.Images.TryGetValue(slot,out var image)?new(){[Parts[slot]+".png"]=image}:[];
        var old=FilesFor(root,slot);
        var dir=Slot(root,slot);
        var bytes=data.ToDictionary(k=>k.Key,k=>Convert.FromBase64String(k.Value),StringComparer.OrdinalIgnoreCase);
        foreach(var (file,b) in bytes)if(file.EndsWith(".png",StringComparison.OrdinalIgnoreCase))PckArchive.CheckPng(b);
        if(old.Length>0)
        {
            var backup=Folder(root,"替换前",DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff")+"-"+slot);
            foreach(var f in old)File.Move(f,Path.Combine(backup,Path.GetFileName(f)));
        }
        foreach(var (file,b) in bytes)File.WriteAllBytes(Safe(Path.Combine(dir,file)),b);
    }
    public static void Save(string root,CharacterMotion m,string slot)
    {
        lock(gate)
        {
            m.Check();
            if(slot!="settings")Replace(root,m,slot);
            string path=Safe(Path.Combine(root,Config));
            Safe(path+".tmp");
            Write(path,Configuration(m));
        }
    }
    public static CharacterMotion Read(string root)
    {
        lock(gate)
        {
            var cfg=Decode<Settings>(File.ReadAllText(Safe(Path.Combine(root,Config))));
            var m=new CharacterMotion{Mode=Modes.Single(k=>k.Value==cfg.驱动方式).Key,Scale=cfg.缩放,X=cfg.水平偏移,Y=cfg.垂直偏移,
                AnchorX=cfg.水平锚点,AnchorY=cfg.垂直锚点,Flip=cfg.左右翻转,Breath=cfg.呼吸幅度,Speed=cfg.呼吸速度};
            long size=0;
            string Load(string file)
            {
                size+=new FileInfo(file).Length;
                if(size>128L*1024*1024)throw new InvalidDataException("单个角色素材超过 128 MB，请先压缩图片。");
                var b=File.ReadAllBytes(file);
                if(file.EndsWith(".png",StringComparison.OrdinalIgnoreCase))PckArchive.CheckPng(b);
                return Convert.ToBase64String(b);
            }
            foreach(var (key,zh) in Actions)
            {
                m.Fps[key]=cfg.每秒帧数[zh];
                m.Frames[key]=FilesFor(root,key).Select(Load).ToList();
            }
            foreach(var key in Parts.Keys)if(FilesFor(root,key) is [var f])m.Images[key]=Load(f);
            foreach(var f in FilesFor(root,"spine"))m.Spine[Path.GetFileName(f)]=Load(f);
            m.Check();
            return m;
        }
    }
}
