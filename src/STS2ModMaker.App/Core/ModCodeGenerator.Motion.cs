using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using static Maker.Core.Workspace;
namespace Maker.Core;

sealed partial class ModCodeGenerator
{
    public int TextureHits {get;private set;}
    public int TextureMisses {get;private set;}
    internal int MemoryHits {get;private set;}
    internal TimeSpan TextureElapsed {get;private set;}
    // ProjectStore shares immutable base64 strings across revisions. Equal strings from a
    // fresh request hit the same digest, without retaining the original project in memory.
    readonly record struct ImageKey(string Digest,string Kind,ArtFit? Fit);
    static readonly ConditionalWeakTable<string,string> digests=new();
    static readonly Dictionary<ImageKey,(byte[] Raw,byte[] Ctex)> images=[];
    static readonly Queue<ImageKey> order=[];
    static long cachedBytes;

    (byte[] Raw,byte[] Ctex) ImageBytes(string png,string kind,ArtFit? fit)
    {
        long start=Stopwatch.GetTimestamp();
        var digest=digests.GetValue(png,static s=>Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(s.AsSpan()))));
        var key=new ImageKey(digest,kind,fit);
        lock(images)
        {
            if(images.TryGetValue(key,out var image))
            {
                MemoryHits++;
                TextureHits++;
            }
            else
            {
                var raw=Convert.FromBase64String(png);
                image=(raw,Texture(fit==null?raw:ArtFitter.Fit(raw,kind,fit)));
                images.Add(key,image);
                order.Enqueue(key);
                cachedBytes+=raw.Length+image.Ctex.Length;
                while(images.Count>128 || cachedBytes>256L*1024*1024)
                {
                    images.Remove(order.Dequeue(),out var old);
                    cachedBytes-=old.Raw.Length+old.Ctex.Length;
                }
            }
            TextureElapsed+=Stopwatch.GetElapsedTime(start);
            return image;
        }
    }

    // The cache key describes the source, the sidecar authenticates the encoded bytes.
    readonly Dictionary<string,byte[]> converted=[];
    byte[] Texture(byte[] png)
    {
        var key=Convert.ToHexString(SHA256.HashData(png));
        if(converted.TryGetValue(key,out var known)){TextureHits++;return known;}
        string path=Path.Combine(Directory.CreateDirectory(Cache("ctex-rgba8-v2")).FullName,key+".ctex");
        if(File.Exists(path)&&File.Exists(path+".sha256"))
        {
            var cached=File.ReadAllBytes(path);
            if(Convert.ToHexString(SHA256.HashData(cached))==File.ReadAllText(path+".sha256"))
            {TextureHits++;return converted[key]=cached;}
        }
        var bytes=PckArchive.Texture(png);
        string tmp=path+"."+Guid.NewGuid().ToString("N");
        File.WriteAllBytes(tmp,bytes);
        File.Move(tmp,path,true);
        File.WriteAllText(path+".sha256",Convert.ToHexString(SHA256.HashData(bytes)));
        TextureMisses++;
        return converted[key]=bytes;
    }

    string CharacterPath(Item i)=>"res://"+p.Id+"/characters/"+i.Id+"/";
    string Motion(Item i,bool pack)
    {
        if(i.Motion is not {} m)return "";
        m.Check();
        string root=CharacterPath(i),name=Class(i);
        string Image(string id,string png)
        {
            if(pack)
            {
                // Never recenter animation frames or atlas pages: their pivots/UVs are authored.
                var image=id switch
                {
                    "portrait"=>ImageBytes(png,"character",i.ArtFit),
                    "avatar"=>ImageBytes(png,"avatar",new()),
                    _=>ImageBytes(png,"frame",null)
                };
                files.Add(root[6..]+id+".png",image.Raw);
                files.Add(root[6..]+id+".ctex",image.Ctex);
            }
            return root+id+".ctex";
        }
        var parts=m.Images.ToDictionary(a=>a.Key,a=>Image(a.Key,a.Value));
        if(pack)foreach(var (key,data) in m.Spine)
        {
            var path=root[6..]+"spine/"+key;
            if(key.EndsWith(".png",StringComparison.OrdinalIgnoreCase))
            {
                var image=ImageBytes(data,"atlas",null);
                files.Add(path,image.Raw);
                files.Add(path+".ctex",image.Ctex);
                files.Add(path+".import",System.Text.Encoding.UTF8.GetBytes($"[remap]\nimporter=\"texture\"\ntype=\"CompressedTexture2D\"\npath=\"res://{path}.ctex\"\n"));
            }
            else files.Add(path,Convert.FromBase64String(data));
        }
        string Resource(params string[] extensions)=>m.Spine.Keys.FirstOrDefault(k=>extensions.Contains(Path.GetExtension(k),StringComparer.OrdinalIgnoreCase)) is {} file?root+"spine/"+file:"";
        string rig=Resource(".tres",".res"),atlas=Resource(".spatlas",".atlas"),skeleton=Resource(".spskel",".skel");
        if(m.Mode=="spine" && pack && rig=="" && (atlas=="" || skeleton==""))
            throw new InvalidDataException("请先同步完整的骨骼与图集，或改用原版角色骨骼。");
        var groups=m.Frames.Where(a=>a.Value.Count>0).Select(a=>{
            var paths=a.Value.Select((png,n)=>"\""+Image($"{a.Key}/{n+1:D3}",png)+"\"");
            return $"[\"{a.Key}\"]=({m.Fps.GetValueOrDefault(a.Key,10)},new string[]{{{string.Join(",",paths)}}})";
        });
        string frames=string.Join(",\n        ",groups);
        static string F(double x)=>x.ToString("R",CultureInfo.InvariantCulture)+"f";
        return "\n\n"+$$"""
            [HarmonyPatch]
            internal sealed class {{name}}Motion
            {
                static readonly string mode="{{m.Mode}}", rig="{{rig}}", camp="{{parts.GetValueOrDefault("camp")}}", energy="{{parts.GetValueOrDefault("energy")}}";
                static readonly string atlas="{{atlas}}", skeleton="{{skeleton}}";
                static readonly Dictionary<string,(int rate,string[] paths)> clips=new(){
                    {{frames}}
                };
                static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MegaCrit.Sts2.Core.Nodes.Combat.NCreature,{{name}}Motion> live=new();
                readonly Dictionary<string,Godot.Texture2D> textures=new();
                readonly Godot.Sprite2D sprite=new(){Name="WorkshopFrames",FlipH={{m.Flip.ToString().ToLowerInvariant()}}};
                readonly MegaCrit.Sts2.Core.Nodes.Combat.NCreature actor;
                readonly Godot.Node2D body;
                readonly Godot.Color original;
                string state="idle";
                double start;
                static double Now=>Godot.Time.GetTicksMsec()/1000d;
                {{name}}Motion(MegaCrit.Sts2.Core.Nodes.Combat.NCreature owner)
                {
                    actor=owner;
                    body=owner.Body;
                    original=body.Modulate;
                    body.GetParent().AddChild(sprite);
                    var tree=owner.GetTree();
                    if(actor.Entity.IsDead)state="dead";
                    start=Now;
                    tree.ProcessFrame+=Draw;
                    owner.TreeExiting+=()=>{tree.ProcessFrame-=Draw;live.Remove(owner);};
                    Draw();
                }
                void Play(string key)
                {
                    if(state=="dead" && key!="revive")return;
                    state=key=="revive"?"idle":key;
                    start=Now;
                }
                void Draw()
                {
                    var t=Now-start;
                    if(state is not ("dead" or "idle") && (!clips.TryGetValue(state,out var action) || t*action.rate>=action.paths.Length))
                    {
                        state="idle";start=Now;t=0;
                    }
                    string key=state=="idle" && actor.Entity.CurrentHp*10<=actor.Entity.MaxHp*3 && clips.ContainsKey("low")?"low":state;
                    if(!clips.TryGetValue(key,out var clip))
                    {
                        sprite.Visible=false;body.Modulate=original;return;
                    }
                    int index=(int)(t*clip.rate);
                    var path=clip.paths[state=="dead"?Math.Min(index,clip.paths.Length-1):index%clip.paths.Length];
                    if(!textures.TryGetValue(path,out var tex))textures[path]=tex=Godot.ResourceLoader.Load<Godot.Texture2D>(path);
                    if(tex==null){sprite.Visible=false;body.Modulate=original;return;}
                    sprite.Visible=true;
                    body.Modulate=Godot.Colors.Transparent;
                    sprite.Texture=tex;
                    float pulse=state=="idle"?MathF.Sin((float)t*{{F(m.Speed)}}*3f)*{{F(m.Breath/100)}}:0;
                    sprite.Position=body.Position+new Godot.Vector2({{F(m.X)}},{{F(m.Y)}});
                    sprite.Offset=tex.GetSize()*new Godot.Vector2({{F(.5-m.AnchorX)}},{{F(.5-m.AnchorY)}});
                    sprite.Scale=new Godot.Vector2(1,1+pulse)*({{F(260*m.Scale)}}/tex.GetHeight());
                }

                static Godot.Resource? ReadSpine(string path,string type,string method)
                {
                    if(path=="")return null;
                    if(Godot.ResourceLoader.Exists(path))
                    {
                        var imported=Godot.ResourceLoader.Load(path);
                        if(imported!=null && imported.IsClass(type))return imported;
                    }
                    if(!Godot.ClassDB.CanInstantiate(type)||!Godot.ClassDB.ClassHasMethod(type,method))return null;
                    var resource=Godot.ClassDB.Instantiate(type).AsGodotObject() as Godot.Resource;
                    if(resource==null)return null;
                    var count=Godot.ClassDB.ClassGetMethodArgumentCount(type,method);
                    if(count==1)resource.Call(method,path);
                    else if(method=="load_from_atlas_file" && count==3)resource.Call(method,path,"n","s");
                    else return null;
                    return resource;
                }
                static Godot.Resource? Rig()
                {
                    if(rig!="" && Godot.ResourceLoader.Exists(rig))return Godot.ResourceLoader.Load(rig);
                    if(!Godot.ClassDB.CanInstantiate("SpineSkeletonDataResource"))return null;
                    var a=ReadSpine(atlas,"SpineAtlasResource","load_from_atlas_file");
                    var s=ReadSpine(skeleton,"SpineSkeletonFileResource","load_from_file");
                    if(a==null||s==null)return null;
                    var data=Godot.ClassDB.Instantiate("SpineSkeletonDataResource").AsGodotObject() as Godot.Resource;
                    if(data==null)return null;
                    data.Set("atlas_res",a);data.Set("skeleton_file_res",s);
                    return data;
                }
                [HarmonyPostfix,HarmonyPatch(typeof(CharacterModel),nameof(CharacterModel.CreateVisuals))]
                static void Skeleton(CharacterModel __instance,MegaCrit.Sts2.Core.Nodes.Combat.NCreatureVisuals __result)
                {
                    if(__instance is not {{name}} || mode!="spine")return;
                    var body=__result.GetNodeOrNull<Godot.Node2D>("%Visuals");
                    var data=Rig();
                    if(body==null||!body.IsClass("SpineSprite")||data==null||!data.IsClass("SpineSkeletonDataResource")||
                       !data.HasMethod("is_skeleton_data_loaded")||!data.Call("is_skeleton_data_loaded").AsBool())
                    {
                        Godot.GD.PushWarning("{{name}} 骨骼数据不可用，保留原版模板");return;
                    }
                    body.Set("skeleton_data_res",data);
                }
                [HarmonyPostfix,HarmonyPatch(typeof(MegaCrit.Sts2.Core.Nodes.Combat.NCreature),"_Ready")]
                static void Ready(MegaCrit.Sts2.Core.Nodes.Combat.NCreature __instance)
                {
                    if(!__instance.Entity.IsPlayer || __instance.Entity.Player?.Character is not {{name}})return;
                    if(mode=="frames" && clips.Count>0)live.GetValue(__instance,n=>new {{name}}Motion(n));
                }
                [HarmonyPostfix,HarmonyPatch(typeof(MegaCrit.Sts2.Core.Nodes.Combat.NCreature),"SetAnimationTrigger")]
                static void Trigger(MegaCrit.Sts2.Core.Nodes.Combat.NCreature __instance,string trigger)
                {
                    if(live.TryGetValue(__instance,out var self))
                        self.Play(trigger switch{"Attack"=>"attack","Cast" or "PowerUp"=>"cast","Hit"=>"hit","Dead"=>"dead","Revive"=>"revive",_=>"idle"});
                }
                [HarmonyPostfix,HarmonyPatch(typeof(MegaCrit.Sts2.Core.Nodes.Combat.NCreature),"StartDeathAnim")]
                static void Death(MegaCrit.Sts2.Core.Nodes.Combat.NCreature __instance)=>Trigger(__instance,"Dead");
                [HarmonyPostfix,HarmonyPatch(typeof(MegaCrit.Sts2.Core.Nodes.Combat.NCreature),"StartReviveAnim")]
                static void Revive(MegaCrit.Sts2.Core.Nodes.Combat.NCreature __instance)=>Trigger(__instance,"Revive");

                [HarmonyPostfix,HarmonyPatch(typeof(MegaCrit.Sts2.Core.Nodes.RestSite.NRestSiteCharacter),"_Ready")]
                static void Camp(MegaCrit.Sts2.Core.Nodes.RestSite.NRestSiteCharacter __instance)
                {
                    if(camp=="" || __instance.Player.Character is not {{name}})return;
                    var tex=Godot.ResourceLoader.Load<Godot.Texture2D>(camp);
                    if(tex==null)return;
                    foreach(var node in __instance.GetChildren().OfType<Godot.Node2D>().Where(n=>n.IsClass("SpineSprite")))node.Hide();
                    __instance.AddChild(new Godot.Sprite2D{Texture=tex,Offset=new(0,-tex.GetHeight()/2f),Scale=Godot.Vector2.One*(240f/tex.GetHeight())});
                }
                [HarmonyPostfix,HarmonyPatch(typeof(MegaCrit.Sts2.Core.Nodes.Combat.NEnergyCounter),"_Ready")]
                static void Orb(MegaCrit.Sts2.Core.Nodes.Combat.NEnergyCounter __instance,Player ____player)
                {
                    if(energy=="" || ____player.Character is not {{name}})return;
                    var tex=Godot.ResourceLoader.Load<Godot.Texture2D>(energy);
                    if(tex==null)return;
                    var layers=__instance.GetNode<Godot.Control>("%Layers");
                    var icon=new Godot.TextureRect{Texture=tex,MouseFilter=Godot.Control.MouseFilterEnum.Ignore,
                        ExpandMode=Godot.TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=Godot.TextureRect.StretchModeEnum.KeepAspectCentered};
                    layers.GetParent().AddChild(icon);
                    layers.GetParent().MoveChild(icon,layers.GetIndex());
                    icon.Position=layers.Position;icon.Size=layers.Size;
                    layers.Hide();
                    __instance.GetNode<Godot.Control>("%RotationLayers").Hide();
                }
            }
            """;
    }
}
