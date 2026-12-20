using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using static Maker.Core.Workspace;

namespace Maker.Core;

sealed record StudioEdit(string Kind,string Id,string Field,string Value)
{
    // Only the locally computed inverse may put deleted artwork back in its original slot.
    [JsonIgnore] internal int? RestoreIndex {get;init;}
    [JsonIgnore] internal bool GeneratedArt {get;init;}
    // Never trust image data from a generated edit. Rehydrate it locally from before/after snapshots.
    [JsonIgnore] internal string? LocalValue {get;init;}
    [JsonIgnore] internal bool RemoveEmptyScene {get;init;}
}

static class StudioPatch
{
    static readonly JsonSerializerOptions Strict=new(Json) {
        PropertyNameCaseInsensitive=false,NumberHandling=JsonNumberHandling.Strict,
        RespectNullableAnnotations=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
    };
    static JsonObject Tree(Project p)=>JsonSerializer.SerializeToNode(p,Json)!.AsObject();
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

    // Scene layers are independent merge slots. Undoing one must not clear another task's changes.
    static void PatchLayer(JsonObject source,JsonObject target,StudioEdit edit)
    {
        var parts=edit.Field.Split('.');
        int act=int.Parse(parts[1]);
        string slot=parts[2];
        JsonNode? Find(JsonObject root)=>root["ancientScenes"]!.AsArray().SingleOrDefault(x=>x!["act"]!.GetValue<int>()==act);
        var old=Find(source);
        var live=Find(target);
        string Value(JsonNode? scene)=>scene==null?"":scene[slot]!.GetValue<string>();
        if(old!=null && live==null || Value(old)!=Value(live))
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

    static void CheckArrays(JsonNode? value)
    {
        // RespectNullableAnnotations does not cover the elements of generic collections.
        if(value is JsonArray array)
            foreach(var child in array)CheckArrays(child??throw new ArgumentException("列表中不能有空值。"));
        if(value is JsonObject obj)
            foreach(var entry in obj)CheckArrays(entry.Value);
    }

    static void Scene(JsonObject source,JsonObject target,StudioEdit edit,JsonNode? value)
    {
        if(edit.Id is not ("1" or "2" or "3"))throw new ArgumentException("请指定第一至第三章。");
        int act=int.Parse(edit.Id);
        if(edit.Field is "name" or "subtitle" or "dialogue" or "farewell" && value!=null)
        {
            PatchLayer(source,target,edit with{Field=$"ancientScenes.{act}.{edit.Field}",LocalValue=value.GetValue<string>()});
            return;
        }
        if(!SceneDesign.Fields.Contains(edit.Field)||value==null)throw new ArgumentException("未知的先古字段："+edit.Field);
        var rows=target["ancientScenes"]!.AsArray();
        bool Match(JsonNode? n)=>n!["act"]!.GetValue<int>()==act;
        var before=source["ancientScenes"]!.AsArray().SingleOrDefault(Match);
        var now=rows.SingleOrDefault(Match);
        var defaults=JsonSerializer.SerializeToNode(new AncientScene{Act=act},Json)!;
        if(before!=null && now==null || !JsonNode.DeepEquals((before??defaults)[edit.Field],(now??defaults)[edit.Field]))
            throw new InvalidOperationException("修改冲突：先古场景已被其他任务修改。");
        if(now==null){now=defaults.DeepClone();rows.Add(now);}
        now[edit.Field]=value;
        if(edit.RemoveEmptyScene && JsonNode.DeepEquals(now,defaults))rows.Remove(now);
    }

    static void MotionSlot(JsonObject old,JsonObject current,StudioEdit edit)
    {
        var parts=edit.Field.Split('.');
        string group=parts[1],slot=parts[2];
        var prior=old["motion"];
        var motion=current["motion"];
        if(prior!=null&&motion==null || !JsonNode.DeepEquals(prior?[group]?[slot],motion?[group]?[slot]) ||
            group=="frames" && motion!=null && motion["mode"]!.GetValue<string>()!="frames")
            throw new InvalidOperationException("修改冲突：角色动作或素材已变化。");
        var defaults=JsonSerializer.SerializeToNode(new CharacterMotion(),Json)!;
        if(motion==null)current["motion"]=motion=defaults.DeepClone();
        var items=motion[group]!.AsObject();
        if(edit.LocalValue=="")items.Remove(slot);
        else items[slot]=group=="frames"?JsonNode.Parse(edit.LocalValue!):JsonValue.Create(edit.LocalValue);
        if(edit.RemoveEmptyScene && JsonNode.DeepEquals(motion,defaults))current["motion"]=null;
    }

    static IEnumerable<StudioEdit> MotionChanges(string id,JsonNode? from,JsonNode? to)
    {
        foreach(var group in new[]{"images","frames"})
        foreach(var slot in (group=="frames"?CharacterAssets.Actions:CharacterAssets.Parts).Keys)
        {
            var value=to?[group]?[slot];
            if(JsonNode.DeepEquals(from?[group]?[slot],value))continue;
            string media=value==null?"":group=="frames"?value.ToJsonString(Json):value.GetValue<string>();
            string summary=group=="frames"?Encode($"{CharacterAssets.Actions[slot]} · {value?.AsArray().Count??0} 帧"):PngSummary(media);
            yield return new StudioEdit("character",id,"motion."+group+"."+slot,summary){LocalValue=media,RemoveEmptyScene=to==null};
        }
    }

    static JsonObject Settings(AncientScene s)=>JsonSerializer.SerializeToNode(new {
        s.ReplaceOriginal,s.ShowAvatar,s.BoxColor,s.TextColor,s.BoxOpacity,s.Volume,s.PortraitMotion,s.BackgroundMotion
    },Json)!.AsObject();

    public static Project Apply(Project baseline,Project current,IReadOnlyList<StudioEdit> edits,bool allowDelete)
    {
        if(current.Id!=baseline.Id)throw new InvalidOperationException("当前工程已切换。");
        var source=Tree(baseline);
        var target=Tree(current);
        var originals=Index(source);
        var live=Index(target);
        var grouped=edits.GroupBy(e=>(e.Kind,Id:e.Kind=="project" && e.Id==""?baseline.Id:e.Kind=="ancient"?e.Id:Id(e.Id)));
        foreach(var group in grouped)
        {
            var (kind,id)=group.Key;
            if(group.Count()>1 && (group.Any(e=>e.Field is "$add" or "$delete") || group.DistinctBy(e=>e.Field).Count()!=group.Count()))
                throw new ArgumentException($"请勿重复修改同一字段或混用新增、删除与编辑：{kind}/{id}。");
            if(kind=="relic" && originals.TryGetValue(group.Key,out var original) && live.TryGetValue(group.Key,out var currentItem) &&
               group.Any(e=>e.Field is "art" or "png") &&
               (!JsonNode.DeepEquals(original["art"],currentItem["art"]) || !JsonNode.DeepEquals(original["png"],currentItem["png"])))
                throw new InvalidOperationException($"修改冲突：{id} 的图标已被其他任务更换，本轮未覆盖。");
            foreach(var e in group)
            {
                string field=e.Field,path=$"{kind}/{id}.{field}";
                InvalidOperationException Conflict()=>new($"修改冲突：{path} 已有其他改动，本轮未覆盖。");
                ArgumentException Bad()=>new($"不允许的变更：{path}。");
                if(kind=="project" && e.LocalValue!=null)
                {
                    PatchLayer(source,target,e);
                    continue;
                }
                var value=JsonNode.Parse(e.Value,documentOptions:new(){AllowDuplicateProperties=false});
                CheckArrays(value);
                bool deleting=field=="$delete";
                if(deleting && (!allowDelete || value!=null))throw Bad();
                if(kind=="ancient"){
                    Scene(source,target,e,value);
                    continue;
                }
                if(kind=="framework")
                {
                    var files=target["framework"]!.AsObject();
                    if(!JsonNode.DeepEquals(source["framework"]![id],files[id]))throw Conflict();
                    if(deleting)
                    {
                        if(!files.Remove(id))throw Bad();
                    }
                    else
                    {
                        if(field!="code" || value?.GetValueKind()!=JsonValueKind.String)throw Bad();
                        if(e.RestoreIndex is int index)files.Insert(Math.Min(index,files.Count),id,value);
                        else files[id]=value;
                    }
                    continue;
                }
                var old=originals.GetValueOrDefault(group.Key);
                var now=live.GetValueOrDefault(group.Key);
                if(field=="$add")
                {
                    if(kind=="project" || value is not JsonObject added)throw Bad();
                    if(now!=null || baseline.Items.Any(i=>i.Id.Equals(id,StringComparison.OrdinalIgnoreCase)) ||
                        baseline.Powers.Any(p=>p.Id.Equals(id,StringComparison.OrdinalIgnoreCase)))throw Conflict();
                    if(added.ContainsKey("id") && added["id"]?.GetValue<string>()!=id ||
                       added.ContainsKey("kind") && added["kind"]?.GetValue<string>()!=kind ||
                       e.RestoreIndex==null && added.Any(k=>Media(k.Key)))throw Bad();
                    added["id"]=id;
                    if(kind=="power")added.Remove("kind");else added["kind"]=kind;
                    var rows=target[kind=="power"?"powers":"items"]!.AsArray();
                    rows.Insert(Math.Min(e.RestoreIndex??rows.Count,rows.Count),added);
                    continue;
                }
                if(old==null)throw Bad();
                if(now==null)throw Conflict();
                if(deleting)
                {
                    if(kind=="project")throw Bad();
                    if(!JsonNode.DeepEquals(old,now))throw Conflict();
                    now.Parent!.AsArray().Remove(now);
                    continue;
                }
                if(kind=="character" && field.StartsWith("motion.") && e.LocalValue!=null)
                {
                    MotionSlot(old,now,e);
                    continue;
                }
                if(field=="png" && kind is "relic" or "card" or "potion" or "character" or "event" or "monster" && e.LocalValue!=null)
                {
                    if(!JsonNode.DeepEquals(old[field],now[field]))throw Conflict();
                    now[field]=e.LocalValue;
                    continue;
                }
                if(Reserved(field) || field=="art" && !e.GeneratedArt ||
                   !old.ContainsKey(field) && !(field=="customPower" && kind is "card" or "relic") ||
                   value==null && (field!="customPower" || !allowDelete))throw Bad();
                if(!JsonNode.DeepEquals(old[field],now[field]))throw Conflict();
                now[field]=value;
            }
        }
        var result=target.Deserialize<Project>(Strict)!;
        ProjectStore.Check(result);
        return result;
    }

    static IEnumerable<StudioEdit> Changes(Project before,Project after,bool restoring)
    {
        if(before.Id!=after.Id)throw new InvalidOperationException("不能修改工程 ID。");
        var old=Index(Tree(before));
        var next=Index(Tree(after));
        foreach(var (kind,id) in old.Keys.Except(next.Keys))yield return new(kind,id,"$delete","null");
        JsonNode? powerDefaults=null,itemDefaults=null;
        foreach(var ((kind,id),obj) in next)
        {
            if(!old.TryGetValue((kind,id),out var prior))
            {
                if(restoring)
                    yield return new StudioEdit(kind,id,"$add",obj.ToJsonString(Json)){RestoreIndex=obj.GetElementIndex()};
                else
                {
                    var defaults=kind=="power"?(powerDefaults??=JsonSerializer.SerializeToNode(new ProjectPower(),Json)):
                        (itemDefaults??=JsonSerializer.SerializeToNode(new Item(),Json));
                    var added=new JsonObject();
                    foreach(var (name,value) in obj)
                        if(!Reserved(name) && !JsonNode.DeepEquals(value,defaults![name]))added[name]=value?.DeepClone();
                    yield return new(kind,id,"$add",added.ToJsonString(Json));
                }
                continue;
            }
            if(kind=="character")
                foreach(var edit in MotionChanges(id,prior["motion"],obj["motion"]))yield return edit;
            if(kind is "relic" or "card" or "potion" or "character" or "event" or "monster" && !JsonNode.DeepEquals(prior["png"],obj["png"]))
            {
                var png=obj["png"]!.GetValue<string>();
                yield return new StudioEdit(kind,id,"png",PngSummary(png)){LocalValue=png};
            }
            foreach(string field in obj.Select(x=>x.Key).Union(prior.Select(x=>x.Key)))
                if(!Reserved(field) && !JsonNode.DeepEquals(prior[field],obj[field]))
                    yield return new StudioEdit(kind,id,field,obj[field]?.ToJsonString(Json)??"null"){GeneratedArt=field=="art"};
        }
        foreach(int act in after.AncientScenes.Select(s=>s.Act).Union(before.AncientScenes.Select(s=>s.Act)))
        {
            var a=before.AncientScenes.SingleOrDefault(s=>s.Act==act);
            var b=after.AncientScenes.SingleOrDefault(s=>s.Act==act);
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
            e.Kind=="framework" || e.Field is "$add" or "$delete"?"":e.Field);
        var slots=edits.Select(e=>e.Kind=="ancient" && e.Field is "name" or "subtitle" or "dialogue" or "farewell" ? ("project",before.Id,$"ancientScenes.{e.Id}.{e.Field}"):Slot(e)).ToHashSet();
        return Changes(after,before,true).Where(e=>slots.Contains(Slot(e))).ToArray();
    }
}
