using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using static Maker.Core.Workspace;

namespace Maker.Core;

sealed record StudioEdit(string Kind,string Id,string Field,string Value)
{
    // Only the locally computed inverse may put deleted artwork back in its original slot.
    [JsonIgnore] internal int? RestoreIndex {get;init;}
    [JsonIgnore] internal JsonNode? RestoreData {get;init;}
    [JsonIgnore] internal bool GeneratedArt {get;init;}
    // Never trust image data from a generated edit. Rehydrate it locally from before/after snapshots.
    [JsonIgnore] internal string? LocalValue {get;init;}
    [JsonIgnore] internal bool RemoveEmptyScene {get;init;}
    [JsonIgnore] internal bool Undoing {get;init;}
    // The original turn's target, not a later revision's object, is the base of a nested undo.
    [JsonIgnore] internal string? UndoBase {get;init;}
}

static class StudioPatch
{
    internal static readonly JsonSerializerOptions Strict=new(Json) {
        PropertyNameCaseInsensitive=false,NumberHandling=JsonNumberHandling.Strict,
        RespectNullableAnnotations=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
    };
    // Build the editable nodes without encoding PNGs, audio, frames or skeleton files.
    // Attach those as immutable string references only; never mutate the caller's project.
    static readonly JsonSerializerOptions Metadata=MetadataOptions();
    static JsonSerializerOptions MetadataOptions()
    {
        var resolver=new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(type=>{
            foreach(var prop in type.Properties)
                if(type.Type==typeof(Item) && prop.Name=="png" ||
                   type.Type==typeof(CharacterMotion) && prop.Name is "images" or "frames" or "spine" ||
                   type.Type==typeof(AncientScene) && prop.Name is "background" or "portrait" or "avatar" or "dialogueBox" or "voice" or "farewellVoice")
                    prop.ShouldSerialize=static (_,_)=>false;
        });
        return new JsonSerializerOptions(Json){TypeInfoResolver=resolver,WriteIndented=false};
    }
    static JsonObject Tree(Project p)
    {
        var root=JsonSerializer.SerializeToNode(p,Metadata)!.AsObject();
        static JsonObject Map(Dictionary<string,string> data)
        {
            var map=new JsonObject();
            foreach(var (key,value) in data)map[key]=value;
            return map;
        }
        for(int n=0;n<p.Items.Count;n++)
        {
            var i=p.Items[n];
            var node=root["items"]![n]!;
            node["png"]=i.Png;
            if(i.Motion is not {} m)continue;
            var motion=node["motion"]!;
            motion["images"]=Map(m.Images);
            motion["spine"]=Map(m.Spine);
            var frames=new JsonObject();
            foreach(var (slot,values) in m.Frames)
                frames[slot]=new JsonArray([..values.Select(value=>JsonValue.Create(value))]);
            motion["frames"]=frames;
        }
        for(int n=0;n<p.AncientScenes.Count;n++)
        {
            var s=p.AncientScenes[n];
            var node=root["ancientScenes"]![n]!;
            node["background"]=s.Background;node["portrait"]=s.Portrait;node["avatar"]=s.Avatar;
            node["dialogueBox"]=s.DialogueBox;node["voice"]=s.Voice;node["farewellVoice"]=s.FarewellVoice;
        }
        return root;
    }

    static Project Materialize(JsonObject root)
    {
        static JsonNode? Take(JsonNode node,string field)
        {
            node.AsObject().Remove(field,out var value);
            return value;
        }
        static string Read(JsonNode row,string field)=>Take(row,field)?.GetValue<string>()??"";
        static Dictionary<string,string> Map(JsonNode motion,string key)=>
            Take(motion,key)!.AsObject().ToDictionary(x=>x.Key,x=>x.Value!.GetValue<string>());
        var images=root["items"]!.AsArray().Select(i=>Read(i!,"png")).ToArray();
        var motions=new Dictionary<int,CharacterMotion>();
        for(int n=0;n<images.Length;n++)
        {
            if(Take(root["items"]![n]!,"motion") is not {} motion)continue;
            var parts=Map(motion,"images");
            var spine=Map(motion,"spine");
            var frames=Take(motion,"frames")!.AsObject().ToDictionary(x=>x.Key,
                x=>x.Value!.AsArray().Select(v=>v!.GetValue<string>()).ToList());
            var m=motion.Deserialize<CharacterMotion>(Strict)!;
            m.Images=parts;m.Spine=spine;m.Frames=frames;
            motions.Add(n,m);
        }
        var scenes=root["ancientScenes"]!.AsArray().Select(s=>(Read(s!,"background"),Read(s!,"portrait"),
            Read(s!,"avatar"),Read(s!,"dialogueBox"),Read(s!,"voice"),Read(s!,"farewellVoice"))).ToArray();
        var result=root.Deserialize<Project>(Strict)!;
        for(int n=0;n<images.Length;n++)result.Items[n].Png=images[n];
        foreach(var (index,motion) in motions)result.Items[index].Motion=motion;
        for(int n=0;n<scenes.Length;n++)
        {
            var s=result.AncientScenes[n];
            (s.Background,s.Portrait,s.Avatar,s.DialogueBox,s.Voice,s.FarewellVoice)=scenes[n];
        }
        return result;
    }

    internal static Project DeepCopy(Project project)=>Materialize(Tree(project));
    static Dictionary<(string Kind,string Id),JsonObject> Index(JsonObject root)
    {
        var map=new Dictionary<(string,string),JsonObject>{[("project",root["id"]!.GetValue<string>())]=root};
        foreach(var item in root["items"]!.AsArray())
            map.Add((item!["kind"]!.GetValue<string>(),item["id"]!.GetValue<string>()),item.AsObject());
        foreach(var power in root["powers"]!.AsArray())
            map.Add(("power",power!["id"]!.GetValue<string>()),power.AsObject());
        return map;
    }

    static bool Media(string field)=>field is "png" or "motion" or "customArtBase64" or "customIconBase64" or "customImageBase64";
    static bool Reserved(string field)=>field is "id" or "kind" or "items" or "powers" or "framework" or "ancientScenes" || Media(field);
    static string PngSummary(string png)
    {
        if(png.Length==0)return Encode("恢复默认图片");
        var header=Convert.FromBase64String(png[..32]);
        int Size(int offset)=>System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(offset));
        return Encode($"PNG · {Size(16)} × {Size(20)}");
    }

    // Rebase only changed leaves of composite settings (crop, event choices, motion tracks).
    // Replacements of primitive fields still win, even if they have since changed again.
    static JsonNode? Overlay(JsonNode? prior,JsonNode? live,JsonNode? wanted)
    {
        if(prior is JsonObject original && live is JsonObject current && wanted is JsonObject changes)
        {
            var result=current.DeepClone().AsObject();
            foreach(var (name,value) in changes)
                if(!JsonNode.DeepEquals(original[name],value))
                    result[name]=Overlay(original[name],current[name],value);
            foreach(var name in original.Select(p=>p.Key).Except(changes.Select(p=>p.Key)))result.Remove(name);
            return result;
        }
        if(prior is JsonArray a && live is JsonArray b && wanted is JsonArray c)
        {
            if(JsonNode.DeepEquals(a,b) || JsonNode.DeepEquals(b,c))return c.DeepClone();
            // Ordered children have no IDs. Keep independent edits at stable indices and
            // preserve appends on both sides. Match an unchanged suffix across a splice.
            int first=0,end=0;
            while(first<Math.Min(a.Count,c.Count) && JsonNode.DeepEquals(a[first],c[first]))first++;
            while(end<Math.Min(a.Count,c.Count)-first && JsonNode.DeepEquals(a[a.Count-end-1],c[c.Count-end-1]))end++;
            int oldCount=a.Count-first-end,newCount=c.Count-first-end;
            var result=b.DeepClone().AsArray();
            if(oldCount==newCount && first+oldCount<=result.Count)
            {
                for(int n=first;n<first+oldCount;n++)
                    if(!JsonNode.DeepEquals(a[n],c[n]))result[n]=Overlay(a[n],b[n],c[n]);
            }
            else
            {
                // The same cascade may already have removed a reference. Never delete
                // the next surviving card/effect just because it moved into that index.
                for(int n=first;n<first+oldCount;n++)
                {
                    bool Same(JsonNode? item)=>JsonNode.DeepEquals(item,a[n]);
                    if(result.Count(Same)>c.Count(Same))result.Remove(result.First(Same));
                }
                for(int n=first;n<first+newCount;n++)
                {
                    bool Same(JsonNode? item)=>JsonNode.DeepEquals(item,c[n]);
                    if(result.Count(Same)<c.Count(Same))result.Insert(Math.Min(n,result.Count),c[n]?.DeepClone());
                }
            }
            return result;
        }
        return wanted?.DeepClone();
    }

    static JsonNode? Rebase(StudioEdit edit,JsonNode? prior,JsonNode? live,JsonNode? wanted)=>
        Overlay(edit.UndoBase is {} json?JsonNode.Parse(json):prior,live,wanted);

    static void MergeAddition(JsonNode current,JsonObject added,JsonNode defaults)
    {
        foreach(var (name,value) in added)
            if(name is not ("id" or "kind" or "act") && !JsonNode.DeepEquals(value,defaults[name]))
                current[name]=Overlay(name=="motion"?JsonSerializer.SerializeToNode(new CharacterMotion(),Json):defaults[name],
                    current[name],value);
    }

    // Scene layers are independent merge slots. Undoing one must not clear another task's changes.
    static void PatchLayer(JsonObject source,JsonObject target,StudioEdit edit,bool overwrite)
    {
        var parts=edit.Field.Split('.');
        int act=int.Parse(parts[1]);
        string slot=parts[2];
        JsonNode? Find(JsonObject root)=>root["ancientScenes"]!.AsArray().SingleOrDefault(x=>x!["act"]!.GetValue<int>()==act);
        var old=Find(source);
        var live=Find(target);
        string Value(JsonNode? scene)=>scene==null?"":scene[slot]!.GetValue<string>();
        if(!overwrite && (old!=null && live==null || Value(old)!=Value(live)))
            throw new InvalidOperationException($"修改冲突：第{act}章 {slot} 已有其他改动，本轮未覆盖。");
        var rows=target["ancientScenes"]!.AsArray();
        if(live==null)
        {
            live=JsonSerializer.SerializeToNode(new AncientScene{Act=act},Json)!;
            rows.Add(live);
        }
        live[slot]=edit.LocalValue;
        if(edit.RemoveEmptyScene && JsonNode.DeepEquals(live,JsonSerializer.SerializeToNode(new AncientScene{Act=act},Json)))
            rows.Remove(live);
    }

    internal static void CheckArrays(JsonNode? value)
    {
        // RespectNullableAnnotations does not cover the elements of generic collections.
        if(value is JsonArray array)
            foreach(var child in array)CheckArrays(child??throw new ArgumentException("列表中不能有空值。"));
        if(value is JsonObject obj)
            foreach(var entry in obj)CheckArrays(entry.Value);
    }

    internal static bool SceneText(string field)=>field is "name" or "subtitle" or "dialogue" or "farewell";
    static bool SceneFit(string field)=>field is "backgroundFit" or "portraitFit" or "avatarFit" or "dialogueBoxFit";
    internal static int Act(string id)=>id is "1" or "2" or "3"?id[0]-'0':throw new ArgumentException("先古 ID 须为章节 1、2 或 3。");

    static void Scene(JsonObject source,JsonObject target,StudioEdit edit,JsonNode? value,bool overwrite)
    {
        int act=Act(edit.Id);
        var rows=target["ancientScenes"]!.AsArray();
        bool Matches(JsonNode? row)=>row!["act"]!.GetValue<int>()==act;
        var current=rows.SingleOrDefault(Matches);
        var original=source["ancientScenes"]!.AsArray().SingleOrDefault(Matches);
        if(SceneFit(edit.Field) && value is JsonObject || SceneDesign.Fields.Contains(edit.Field) && value!=null)
        {
            var empty=new AncientScene{Act=act};
            var defaults=JsonSerializer.SerializeToNode(empty,Json)!;
            var prior=(original??defaults)[edit.Field];
            if(!overwrite && (original!=null && current==null ||
               !JsonNode.DeepEquals(prior,(current??defaults)[edit.Field])))
                throw new InvalidOperationException($"修改冲突：第{act}章 {edit.Field} 已变化。");
            if(current==null){current=defaults.DeepClone();rows.Add(current);}
            current[edit.Field]=overwrite?Rebase(edit,prior,current[edit.Field],value):value;
            if(edit.RemoveEmptyScene && JsonNode.DeepEquals(current,defaults))rows.Remove(current);
            return;
        }
        if(SceneText(edit.Field) && value?.GetValueKind()==JsonValueKind.String)
        {
            PatchLayer(source,target,edit with{Field=$"ancientScenes.{act}.{edit.Field}",LocalValue=value.GetValue<string>()},overwrite);
            return;
        }
        if(!overwrite && !JsonNode.DeepEquals(current,original))throw new InvalidOperationException($"修改冲突：第{act}章场景已变化。");
        if(edit.Field=="$delete" && (current!=null || overwrite))
        {
            if(current!=null)rows.Remove(current);
        }
        else if(edit.Field=="$add" && (current==null || overwrite) && value is JsonObject data &&
            (edit.RestoreIndex!=null || data.All(k=>SceneText(k.Key)||SceneFit(k.Key)||SceneDesign.Fields.Contains(k.Key))))
        {
            data["act"]=act;
            if(current==null)rows.Insert(Math.Min(rows.Count,edit.RestoreIndex??rows.Count),data);
            else MergeAddition(current,data,JsonSerializer.SerializeToNode(new AncientScene{Act=act},Json)!);
        }
        else throw new ArgumentException("先古场景变更无效。");
    }

    static void MotionSlot(JsonObject old,JsonObject current,StudioEdit edit,bool overwrite)
    {
        var parts=edit.Field.Split('.',3); // Spine filenames may contain dots.
        string group=parts[1];
        var prior=old["motion"];
        var motion=current["motion"];
        var defaults=JsonSerializer.SerializeToNode(new CharacterMotion(),Json)!;
        JsonNode? Existing(JsonNode? row)=>parts.Length==2?row?[group]:row?[group]?[parts[2]];
        if(!overwrite && (prior!=null&&motion==null || !JsonNode.DeepEquals(Existing(prior??defaults),Existing(motion??defaults))))
            throw new InvalidOperationException("修改冲突：角色动作或素材已变化。");
        if(motion==null)current["motion"]=motion=defaults.DeepClone();
        if(parts.Length==2)
            motion[group]=overwrite?Rebase(edit,(prior??defaults)[group],motion[group],edit.RestoreData):edit.RestoreData!.DeepClone();
        else
        {
            var items=motion[group]!.AsObject();
            string slot=parts[2];
            if(edit.LocalValue=="")items.Remove(slot);
            else if(edit.RestoreData!=null)items[slot]=edit.RestoreData.DeepClone();
            else if(group=="frames")
            {
                items[slot]=JsonNode.Parse(edit.LocalValue!);
                motion["mode"]="frames";
            }
            else items[slot]=edit.LocalValue;
        }
        if(edit.RemoveEmptyScene && JsonNode.DeepEquals(motion,defaults))current["motion"]=null;
    }

    static IEnumerable<StudioEdit> MotionChanges(string id,JsonNode? from,JsonNode? to)
    {
        if(from==null && to==null)yield break;
        var defaults=JsonSerializer.SerializeToNode(new CharacterMotion(),Json)!;
        var before=from??defaults;
        var after=to??defaults;
        bool changed=false;
        foreach(var (group,value) in after.AsObject())
        {
            if(group is not ("images" or "frames" or "spine"))
            {
                if(JsonNode.DeepEquals(before[group],value))continue;
                changed=true;
                yield return new StudioEdit("character",id,"motion."+group,value!.ToJsonString(Json))
                    {RestoreData=value,RemoveEmptyScene=to==null};
                continue;
            }
            var old=before[group]!.AsObject();
            var slots=value!.AsObject();
            foreach(string slot in slots.Select(k=>k.Key).Union(old.Select(k=>k.Key)))
            {
                var data=slots[slot];
                if(JsonNode.DeepEquals(old[slot],data))continue;
                changed=true;
                string summary=group switch {
                    "frames"=>Encode($"{CharacterAssets.Actions[slot]} · {data?.AsArray().Count??0} 帧"),
                    "spine"=>Encode(data==null?"移除骨骼文件":"替换骨骼文件"),
                    _=>PngSummary(data?.GetValue<string>()??"")
                };
                yield return new StudioEdit("character",id,"motion."+group+"."+slot,summary)
                    {RestoreData=data,LocalValue=data==null?"":null,RemoveEmptyScene=to==null};
            }
        }
        if(!changed && (from==null || to==null))
            yield return new StudioEdit("character",id,"motion.mode",Encode("frames"))
                {RestoreData=defaults["mode"],RemoveEmptyScene=to==null};
    }

    static JsonObject Settings(AncientScene s)=>JsonSerializer.SerializeToNode(new {
        s.ReplaceOriginal,s.ShowAvatar,s.BoxColor,s.TextColor,s.BoxOpacity,s.BoxX,s.BoxY,s.BoxScale,
        s.BoxWidth,s.BoxHeight,s.TextPadX,s.TextPadY,s.FontSize,s.AvatarSize,s.AvatarGap,s.AvatarX,s.AvatarY,
        s.ShowTitle,s.TitleX,s.TitleY,s.TitleScale,
        s.Volume,s.PortraitMotion,s.BackgroundMotion
    },Json)!.AsObject();

    public static Project Apply(Project baseline,Project current,IReadOnlyList<StudioEdit> edits,bool allowDelete=true,bool overwrite=false)
    {
        if(current.Id!=baseline.Id)throw new InvalidOperationException("当前工程已切换。");
        var source=Tree(baseline);
        var target=Tree(current);
        var originals=Index(source);
        var live=Index(target);
        var grouped=edits.GroupBy(e=>(e.Kind,Id:e.Kind switch{"project" when e.Id==""=>baseline.Id,"ancient"=>e.Id,_=>Id(e.Id)}));
        foreach(var group in grouped)
        {
            var (kind,id)=group.Key;
            bool addition=group.Any(e=>e.Field=="$add");
            bool AlongsideAdd(StudioEdit e)=>e.Field is "$add" or "artFit" ||
                e.LocalValue!=null && e.Field=="png" ||
                (e.LocalValue!=null || e.RestoreData!=null) && kind=="character" && e.Field.StartsWith("motion.");
            if(group.Count()>1 && (group.Any(e=>e.Field=="$delete" || addition&&!AlongsideAdd(e)) ||
                group.DistinctBy(e=>e.Field).Count()!=group.Count()))
                throw new ArgumentException($"请勿重复修改同一字段或混用新增、删除与编辑：{kind}/{id}。");
            if(!overwrite && kind is "relic" or "card" or "potion" or "character" or "event" && originals.TryGetValue(group.Key,out var original) && live.TryGetValue(group.Key,out var currentItem) &&
               group.Any(e=>e.Field is "art" or "png" or "motion.images.portrait") &&
               (!JsonNode.DeepEquals(original["art"],currentItem["art"]) || original["png"]!.GetValue<string>()!=currentItem["png"]!.GetValue<string>()))
                throw new InvalidOperationException($"修改冲突：{id} 的图标已被其他任务更换，本轮未覆盖。");
            if(!overwrite && kind=="character" && group.Any(e=>e.Field=="motion.mode" || e.Field.StartsWith("motion.frames.")) &&
                !JsonNode.DeepEquals(originals.GetValueOrDefault(group.Key)?["motion"]?["mode"],live.GetValueOrDefault(group.Key)?["motion"]?["mode"]))
                throw new InvalidOperationException($"修改冲突：{id} 的动画模式已变化。");
            foreach(var e in group.OrderByDescending(e=>e.Field=="$add").ThenBy(e=>e.Field=="motion.mode"))
            {
                string field=e.Field,path=$"{kind}/{id}.{field}";
                InvalidOperationException Conflict()=>new($"修改冲突：{path} 已有其他改动，本轮未覆盖。");
                ArgumentException Bad()=>new($"不允许的变更：{path}。");
                if(kind=="project" && e.LocalValue!=null)
                {
                    PatchLayer(source,target,e,overwrite);
                    continue;
                }
                var value=e.RestoreData?.DeepClone()??JsonNode.Parse(e.Value,documentOptions:new(){AllowDuplicateProperties=false});
                CheckArrays(value);
                bool deleting=field=="$delete";
                if(deleting && (!allowDelete || value!=null))throw Bad();
                if(kind=="template")
                {
                    if(!allowDelete || GameDecompiler.PresetName(id)=="" ||
                       !deleting && (field!="hidden" || value?.GetValueKind() is not (JsonValueKind.True or JsonValueKind.False)))throw Bad();
                    if(!overwrite && baseline.HiddenAncientTemplates.Contains(id)!=current.HiddenAncientTemplates.Contains(id))throw Conflict();
                    var hidden=target["hiddenAncientTemplates"]!.AsArray();
                    var entry=hidden.SingleOrDefault(v=>v!.GetValue<string>()==id);
                    if(deleting || value!.GetValue<bool>())
                    {
                        if(entry==null)hidden.Insert(Math.Min(hidden.Count,e.RestoreIndex??hidden.Count),JsonValue.Create(id));
                    }
                    else if(entry!=null)hidden.Remove(entry);
                    continue;
                }
                if(field=="hiddenAncientTemplates" && (!allowDelete || edits.Any(d=>d.Kind=="template")))throw Bad();
                if(kind=="ancient")
                {
                    Scene(source,target,e,value,overwrite);
                    continue;
                }
                if(kind=="framework")
                {
                    var files=target["framework"]!.AsObject();
                    if(!overwrite && !JsonNode.DeepEquals(source["framework"]![id],files[id]))throw Conflict();
                    if(deleting)
                    {
                        if(!files.Remove(id) && !overwrite)throw Bad();
                    }
                    else
                    {
                        if(field!="code" || value?.GetValueKind()!=JsonValueKind.String)throw Bad();
                        if(e.RestoreIndex is int index && !files.ContainsKey(id))files.Insert(Math.Min(index,files.Count),id,value);
                        else files[id]=value;
                    }
                    continue;
                }
                var old=originals.GetValueOrDefault(group.Key);
                var now=live.GetValueOrDefault(group.Key);
                if(field=="$add")
                {
                    if(kind=="project" || value is not JsonObject added)throw Bad();
                    if(!overwrite && (now!=null || baseline.Items.Any(i=>i.Id.Equals(id,StringComparison.OrdinalIgnoreCase)) ||
                        baseline.Powers.Any(p=>p.Id.Equals(id,StringComparison.OrdinalIgnoreCase))))throw Conflict();
                    if(added.ContainsKey("id") && added["id"]?.GetValue<string>()!=id ||
                       added.ContainsKey("kind") && added["kind"]?.GetValue<string>()!=kind ||
                       e.RestoreIndex==null && added.Any(k=>Media(k.Key)))throw Bad();
                    if(e.LocalValue!=null)added["png"]=e.LocalValue;
                    added["id"]=id;
                    if(kind=="power")added.Remove("kind");else added["kind"]=kind;
                    if(now!=null)
                    {
                        var defaults=kind=="power"?JsonSerializer.SerializeToNode(new ProjectPower(),Json)!:
                            JsonSerializer.SerializeToNode(new Item(),Json)!;
                        MergeAddition(now,added,defaults);
                    }
                    else
                    {
                        var rows=target[kind=="power"?"powers":"items"]!.AsArray();
                        rows.Insert(Math.Min(e.RestoreIndex??rows.Count,rows.Count),added);
                    }
                    if(group.Count()>1)
                    {
                        added["png"]??="";
                        added["artFit"]??=JsonSerializer.SerializeToNode(new ArtFit(),Json);
                        originals[group.Key]=JsonSerializer.SerializeToNode(new Item(),Json)!.AsObject();
                        live[group.Key]=now??added;
                    }
                    continue;
                }
                if(deleting)
                {
                    if(kind=="project")throw Bad();
                    if(!overwrite && old==null)throw Bad();
                    if(!overwrite && !JsonNode.DeepEquals(old,now))throw Conflict();
                    if(now!=null)now.Parent!.AsArray().Remove(now);
                    continue;
                }
                if(old==null)throw Bad();
                if(now==null)
                {
                    if(!overwrite)throw Conflict();
                    // A concurrent delete removed the edit's target. Recover this one row,
                    // not the rest of the old project, before applying its pending changes.
                    var rows=target[kind=="power"?"powers":"items"]!.AsArray();
                    live[group.Key]=now=old.DeepClone().AsObject();
                    rows.Insert(Math.Min(old.GetElementIndex(),rows.Count),now);
                }
                if(kind=="character" && field.StartsWith("motion.") && (e.LocalValue!=null || e.RestoreData!=null))
                {
                    MotionSlot(old,now,e,overwrite);
                    continue;
                }
                if(kind=="character" && field=="motion.mode" && (now["motion"]!=null || overwrite) && value?.GetValueKind()==JsonValueKind.String)
                {
                    MotionSlot(old,now,e with{RestoreData=value},overwrite);
                    continue;
                }
                if(field=="png" && now.ContainsKey("png") && e.LocalValue!=null)
                {
                    if(!overwrite && old[field]!.GetValue<string>()!=now[field]!.GetValue<string>())throw Conflict();
                    now[field]=e.LocalValue;
                    continue;
                }
                if(Reserved(field) || field=="art" && !e.GeneratedArt ||
                   !old.ContainsKey(field) && !(field=="customPower" && kind is "card" or "relic") ||
                   value==null && (field!="customPower" || !allowDelete))throw Bad();
                if(!overwrite && !JsonNode.DeepEquals(old[field],now[field]))throw Conflict();
                now[field]=overwrite?Rebase(e,old[field],now[field],value):value;
            }
        }
        var result=Materialize(target);
        ProjectCompletion.UnlinkRemoved(current,result);
        if(overwrite && edits.Any(e=>e.Field=="$delete"))ProjectCompletion.UnlinkRemoved(baseline,result);
        if(!edits.Any(e=>e.Undoing))GameDecompiler.RememberReplacements(current,result);
        ProjectStore.Check(result);
        return result;
    }

    static IEnumerable<StudioEdit> Changes(Project before,Project after,bool restoring)
    {
        if(before.Id!=after.Id)throw new InvalidOperationException("不能修改工程 ID。");
        var old=Index(Tree(before));
        var next=Index(Tree(after));
        foreach(var id in before.HiddenAncientTemplates.Except(after.HiddenAncientTemplates))
            yield return new("template",id,"hidden","false");
        foreach(var id in after.HiddenAncientTemplates.Except(before.HiddenAncientTemplates))
            yield return new StudioEdit("template",id,"hidden","true"){RestoreIndex=restoring?after.HiddenAncientTemplates.IndexOf(id):null};
        foreach(var (kind,id) in old.Keys.Except(next.Keys))yield return new(kind,id,"$delete","null");
        JsonNode? powerDefaults=null,itemDefaults=null;
        foreach(var ((kind,id),obj) in next)
        {
            if(!old.TryGetValue((kind,id),out var prior))
            {
                if(restoring)
                    yield return new StudioEdit(kind,id,"$add","{}"){RestoreIndex=obj.GetElementIndex(),RestoreData=obj};
                else
                {
                    var defaults=kind=="power"?(powerDefaults??=JsonSerializer.SerializeToNode(new ProjectPower(),Json)):
                        (itemDefaults??=JsonSerializer.SerializeToNode(new Item(),Json));
                    var added=new JsonObject();
                    foreach(var (name,value) in obj)
                        if(!Reserved(name) && !JsonNode.DeepEquals(value,defaults![name]))added[name]=value?.DeepClone();
                    yield return new StudioEdit(kind,id,"$add",added.ToJsonString(Json))
                        {LocalValue=obj["png"]?.GetValue<string>(),RestoreIndex=obj.GetElementIndex()};
                    if(kind=="character")
                        foreach(var edit in MotionChanges(id,null,obj["motion"]))yield return edit;
                }
                continue;
            }
            if(kind=="character")
                foreach(var edit in MotionChanges(id,prior["motion"],obj["motion"]))yield return edit;
            if(prior["png"] is {} priorPng && priorPng.GetValue<string>()!=obj["png"]!.GetValue<string>())
            {
                var png=obj["png"]!.GetValue<string>();
                yield return new StudioEdit(kind,id,"png",PngSummary(png)){LocalValue=png};
            }
            foreach(string field in obj.Select(x=>x.Key).Union(prior.Select(x=>x.Key)))
                if(field!="hiddenAncientTemplates" && !Reserved(field) && !JsonNode.DeepEquals(prior[field],obj[field]))
                    yield return new StudioEdit(kind,id,field,obj[field]?.ToJsonString(Json)??"null"){GeneratedArt=field=="art"};
        }
        foreach(int act in after.AncientScenes.Select(s=>s.Act).Union(before.AncientScenes.Select(s=>s.Act)))
        {
            var a=before.AncientScenes.SingleOrDefault(s=>s.Act==act);
            var b=after.AncientScenes.SingleOrDefault(s=>s.Act==act);
            if(b==null && !restoring)
            {
                yield return new("ancient",act.ToString(),"$delete","null");
                continue;
            }
            if(a==null && restoring)
            {
                int positionInScenes=after.AncientScenes.IndexOf(b!);
                yield return new StudioEdit("ancient",act.ToString(),"$add","{}"){
                    RestoreIndex=positionInScenes,RestoreData=next[("project",after.Id)]["ancientScenes"]![positionInScenes]};
                continue;
            }
            if(a==null || b==null)
            {
                var scene=a==null?next[("project",after.Id)]["ancientScenes"]![after.AncientScenes.IndexOf(b!)]:
                    old[("project",before.Id)]["ancientScenes"]![before.AncientScenes.IndexOf(a)];
                if(JsonNode.DeepEquals(scene,JsonSerializer.SerializeToNode(new AncientScene{Act=act},Json)))
                {
                    yield return new("ancient",act.ToString(),a==null?"$add":"$delete",a==null?"{}":"null");
                    continue;
                }
            }
            var fallback=new ArtFit();
            foreach(var (field,from,to) in new[]{("backgroundFit",a?.BackgroundFit,b?.BackgroundFit),("portraitFit",a?.PortraitFit,b?.PortraitFit),
                ("avatarFit",a?.AvatarFit,b?.AvatarFit),("dialogueBoxFit",a?.DialogueBoxFit,b?.DialogueBoxFit)})
                if((from??fallback)!=(to??fallback))
                    yield return new StudioEdit("ancient",act.ToString(),field,Encode(to??fallback)){RemoveEmptyScene=b==null};
            var start=Settings(a??new AncientScene());
            var end=Settings(b??new AncientScene());
            foreach(var key in SceneDesign.Fields)
                if(!JsonNode.DeepEquals(start[key],end[key]))
                    yield return new StudioEdit("ancient",act.ToString(),key,end[key]!.ToJsonString(Json)){RemoveEmptyScene=b==null};
            foreach(var (slot,from,to) in new[]{("voice",a?.Voice,b?.Voice),("farewellVoice",a?.FarewellVoice,b?.FarewellVoice),("name",a?.Name,b?.Name),("subtitle",a?.Subtitle,b?.Subtitle),("dialogue",a?.Dialogue,b?.Dialogue),("farewell",a?.Farewell,b?.Farewell),("avatar",a?.Avatar,b?.Avatar),("dialogueBox",a?.DialogueBox,b?.DialogueBox),("portrait",a?.Portrait,b?.Portrait),("background",a?.Background,b?.Background)})
            {
                string value=to??"";
                if((from??"")==value)continue;
                yield return new StudioEdit("project",after.Id,$"ancientScenes.{act}.{slot}",slot is "portrait" or "background" or "avatar" or "dialogueBox"?PngSummary(value):slot is "voice" or "farewellVoice"?Encode(value==""?"移除语音":"WAV 语音"):Encode(value))
                    {LocalValue=value,RemoveEmptyScene=b==null};
            }
        }
        foreach(var id in before.Framework.Keys.Except(after.Framework.Keys))yield return new("framework",id,"$delete","null");
        int position=0;
        foreach(var (id,code) in after.Framework)
        {
            if(before.Framework.GetValueOrDefault(id)!=code)
                yield return new StudioEdit("framework",id,"code",Encode(code)){
                    RestoreIndex=restoring && !before.Framework.ContainsKey(id)?position:null};
            position++;
        }
    }

    public static StudioEdit[] Diff(Project before,Project after)=>Changes(before,after,false).ToArray();

    public static StudioEdit[] Inverse(Project before,Project after,IReadOnlyList<StudioEdit> edits)
    {
        (string,string,string) Slot(StudioEdit e)=>(e.Kind,e.Kind=="project"?before.Id:e.Id,
            e.Kind=="template"?"hidden":e.Kind=="framework" || e.Field is "$add" or "$delete"?"":e.Field);
        var slots=edits.ToDictionary(e=>e.Kind=="ancient" && SceneText(e.Field)
            ? ("project",before.Id,$"ancientScenes.{e.Id}.{e.Field}"):Slot(e),e=>e.Value);
        return Changes(after,before,true).Where(e=>slots.ContainsKey(Slot(e))).Select(e=>{
            var value=slots[Slot(e)];
            return e with{Undoing=true,UndoBase=value.StartsWith('{') || value.StartsWith('[')?value:null};
        }).ToArray();
    }
}
