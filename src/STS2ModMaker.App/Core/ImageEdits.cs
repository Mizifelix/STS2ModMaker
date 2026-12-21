using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using static Maker.Core.Workspace;

namespace Maker.Core;

// The numbered references are valid in one request only. The model never supplies
// a path or PNG bytes; StudioEdit.LocalValue stays outside the serialized history.
static class ImageEdits
{
    static readonly Regex Number=new(@"(?:@img|图(?:片)?|附件|第)\s*([一二三四五六1-6])(?!\d|\s*[章层幕])张?",RegexOptions.IgnoreCase);
    static readonly Regex Chapter=new(@"第?([一二三123])(?:章|层|幕)");
    static readonly Regex Simple=new(
        @"请|帮我|给我|麻烦|直接|然后|再|给|把|将|按顺序|按序|依次|分别|逐一|统一|全部|所有|每个|每张|都|本章|本层|当前|这张|这个|这些|这件|已选中?|选中|勾选|的|为|并且|并|一下|吧|好|到|用|上|成|作为|设为|设置|导入|套用|使用|更换|替换|换|自动|适配|铺满|填满|占满|居中|等比|全屏|屏幕|画幅|全套|"+
        @"先古|远古|场景|对话框|对白框|对话气泡|台词框|对话|背景|插画|立绘|全身像|头像|图标|底图|图片|图|附件|卡牌?|卡面|卡片|事件|遗物|饰品|宝物|药水|药剂|角色|英雄|人物|怪物|敌人|能量球|营地|篝火|PNG|[「」《》“”！!。:：=]",RegexOptions.IgnoreCase);

    internal static void Validate(string[] images)
    {
        if(images.Length is <1 or >6)throw new ArgumentException("每轮可附 1–6 张图片。");
        foreach(string png in images)RelicIcons.CheckSource(png);
    }

    // Only resolve unambiguous, entirely local assignments. Unparsed text is
    // intentional: e.g. drawing a new icon from a reference requires the model.
    internal static StudioAnswer? Direct(Project p,StudioTurn turn,string[] images)
    {
        if(images.Length==0)return null;
        Validate(images);
        if(turn.Reference!="")return null;
        string text=turn.Text.Trim();
        if(text=="")text="按顺序换上";
        var lines=text.Split(['\n','\r','；',';','，',',','。'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        var edits=new List<StudioEdit>();
        var used=new HashSet<int>();
        int next=0;
        foreach(string line in lines)
        {
            if(!Regex.IsMatch(line,"换|替|设为|设置|用|导入|作为|套用|铺满|填满|占满|适配"))return null;
            var matches=Number.Matches(line);
            if(matches.Count>1)return null;
            string raw=Number.Replace(line,"");
            var ids=Regex.Matches(raw,@"@([A-Za-z][A-Za-z0-9_]*)");
            if(ids.Count>1)return null;
            var named=ids.Count==1
                ?p.Items.Where(i=>i.Id==ids[0].Groups[1].Value).ToArray()
                :p.Items.Where(i=>i.Zh!=""&&raw.Contains(i.Zh)).ToArray();
            if(named.Length>1||ids.Count>0&&named.Length==0)return null;
            if(named.Length==1)raw=raw.Replace(ids.Count==1?ids[0].Value:named[0].Zh,"");
            string words=Regex.Replace(raw,@"\s+","");
            if(Simple.Replace(Chapter.Replace(words,""),"")!="")return null;
            var targets=Targets(p,turn,words,named);
            if(targets.Length==0)return null;
            int start=matches.Count==0?-1:"一二三四五六123456".IndexOf(matches[0].Groups[1].Value,StringComparison.Ordinal)%6;
            foreach(var target in targets)
            {
                int index=start>=0?start:images.Length==1?0:next++;
                if(index>=images.Length)return null;
                edits.Add(target.Edit(p,images[index]));
                used.Add(index);
            }
        }
        if(used.Count!=images.Length || edits.DistinctBy(e=>(e.Kind,e.Id,e.Field)).Count()!=edits.Count)return null;
        return new($"本地已匹配 {edits.Count} 个位置，自动适配画幅与主体。",Resolve(p,edits.ToArray(),[]));
    }

    static Material[] Targets(Project p,StudioTurn turn,string words,Item[] named)
    {
        var chapter=Chapter.Matches(words);
        if(chapter.Count>1)return [];
        ItemRef[] keys=turn.Selected.Length>0?turn.Selected:turn.Focus==null?[]:[turn.Focus];
        if(chapter.Count>0&&Regex.IsMatch(words,"卡牌?|遗物|饰品|宝物|药水|事件|怪物"))return [];
        bool scene=chapter.Count!=0 || Regex.IsMatch(words,"背景|对话|对白|台词框|先古(?!遗物)|远古|场景");
        if(named.Length==0 && (scene || keys is [{Kind:"ancient"}] && !Regex.IsMatch(words,"卡牌?|遗物|药水|事件|怪物")))
        {
            int act=chapter.Count==1?"一二三123".IndexOf(chapter[0].Groups[1].Value,StringComparison.Ordinal)%3+1:
                keys is [{Kind:"ancient"} focus]?StudioPatch.Act(focus.Id):
                turn.Focus is {Kind:"ancient"} current?StudioPatch.Act(current.Id):0;
            if(act==0||Regex.Matches(words,@"对话框|对白框|台词框|对话气泡|立绘|头像|背景").Count>1)return [];
            return [Material.Scene(p,act,SceneDesign.Layer(words))];
        }

        var kinds=Material.Types.Where(pair=>Regex.IsMatch(words,pair.Value)).Select(pair=>pair.Key).ToHashSet();
        if(words.Contains('卡'))kinds.Add("card");
        bool Match(Item i)=>Material.Types.ContainsKey(i.Kind)&&(kinds.Count==0||kinds.Contains(i.Kind));
        var rows=named.Length>0?named:turn.Selected.Length==0&&kinds.Count!=0&&Regex.IsMatch(words,"全部|所有|每个|每张")
            ?p.Items.Where(Match).ToArray()
            :keys.SelectMany(k=>p.Items.Where(i=>k.Kind==i.Kind&&k.Id==i.Id)).ToArray();
        if(named.Length==0&&turn.Selected.Length>0&&rows.Length!=keys.Length)return [];
        string part=Material.Part(words);
        return rows.Where(Match).Select(i=>Material.For(i,i.Kind=="character"&&part==""?"portrait":part)).ToArray();
    }

    internal static StudioEdit[] Resolve(Project p,StudioEdit[] edits,string[] images)
    {
        var output=new List<StudioEdit>();
        var media=new List<StudioEdit>();
        string Lookup(string reference)
        {
            if(!Regex.IsMatch(reference,@"\A@img[1-6]\z",RegexOptions.IgnoreCase)||reference[4]-'0'>images.Length)
                throw new InvalidDataException("附图编号无效，请引用本轮已有的 @img1 至 @img6。");
            return images[reference[4]-'1'];
        }
        void Picture(StudioEdit edit,string value)
        {
            string kind=edit.Kind,id=edit.Id,field=edit.Field;
            if(kind=="ancient" && SceneDesign.Layers.ContainsKey(field))
            {
                field=$"ancientScenes.{StudioPatch.Act(id)}.{field}";
                kind="project";id=p.Id;
            }
            var parts=field.Split('.');
            bool frames=kind=="character" && parts is ["motion","frames",var action] && CharacterAssets.Actions.ContainsKey(action);
            bool valid=frames || Material.Types.ContainsKey(kind)&&field=="png" ||
                kind=="project" && (id==""||id==p.Id) && parts is ["ancientScenes","1" or "2" or "3",var layer]&&SceneDesign.Layers.ContainsKey(layer) ||
                kind=="character" && parts is ["motion","images",var part]&&CharacterAssets.Parts.ContainsKey(part);
            if(!valid)throw new InvalidDataException("不支持此附图位置："+kind+"/"+field);
            string[] refs=frames&&value.TrimStart().StartsWith('[')?Decode<string[]>(value):
                [value.StartsWith('@')?value:Decode<string>(value)];
            if(refs.Length is <1 or >6)throw new InvalidDataException("请使用本轮的 1–6 张图片指定动作帧。");
            string local=frames?Encode(refs.Select(Lookup).ToArray()):Lookup(refs[0]);
            media.Add(new StudioEdit(kind,kind=="project"?p.Id:id,field,Encode("附图 "+string.Join("、",refs))){LocalValue=local});
        }
        foreach(var e in edits)
        {
            if(e.LocalValue!=null){media.Add(e);continue;}
            if(!e.Value.Contains("@img",StringComparison.OrdinalIgnoreCase)){output.Add(e);continue;}
            if(e.Field=="$add" && (e.Kind=="ancient"||Material.Types.ContainsKey(e.Kind)))
            {
                var data=JsonNode.Parse(e.Value,documentOptions:new(){AllowDuplicateProperties=false})!.AsObject();
                if(e.Kind=="character" && data["motion"] is JsonObject motion)
                {
                    foreach(var (group,slots) in motion)
                    {
                        if(group is not ("images" or "frames"))throw new InvalidDataException("请按图片槽位指定新角色素材。");
                        foreach(var (slot,node) in slots!.AsObject())
                            Picture(e with{Field="motion."+group+"."+slot},node!.ToJsonString());
                    }
                    data.Remove("motion");
                }
                foreach(string key in data.Select(k=>k.Key).ToArray())
                {
                    if(e.Kind=="ancient"?SceneDesign.Layers.ContainsKey(key):key=="png"||key.StartsWith("motion."))
                    {
                        Picture(e with{Field=key},data[key]!.ToJsonString());
                        data.Remove(key);
                    }
                }
                if(e.Kind=="ancient" && media.Any(x=>x.Field.StartsWith($"ancientScenes.{e.Id}.")))
                {
                    if(p.AncientScenes.Any(s=>s.Act==StudioPatch.Act(e.Id)))throw new InvalidDataException("先古场景已存在。");
                    foreach(var (key,node) in data)output.Add(e with{Field=key,Value=node!.ToJsonString()});
                }
                else output.Add(e with{Value=data.ToJsonString()});
            }
            else if(e.Field=="png" || e.Field.StartsWith("ancientScenes.") || e.Field.StartsWith("motion.") ||
                e.Kind=="ancient"&&SceneDesign.Layers.ContainsKey(e.Field))Picture(e,e.Value);
            else output.Add(e);
        }
        // Apply explicit settings before media. A replacement starts with a fresh
        // transform unless the same answer deliberately supplies another one.
        foreach(var e in media)
        {
            void Set(string kind,string id,string field,string value)
            {
                if(!output.Any(edit=>edit.Kind==kind&&edit.Id==id&&edit.Field==field))
                    output.Add(new(kind,id,field,value));
            }
            if(e.Kind=="project" && e.Field.Split('.') is ["ancientScenes",var act,var slot] && SceneDesign.Layers.ContainsKey(slot))
            {
                var scene=p.AncientScenes.SingleOrDefault(s=>s.Act==StudioPatch.Act(act));
                var fit=slot switch{"background"=>scene?.BackgroundFit,"portrait"=>scene?.PortraitFit,"avatar"=>scene?.AvatarFit,_=>scene?.DialogueBoxFit};
                if(fit!=null && fit!=new ArtFit())Set("ancient",act,slot+"Fit",Encode(new ArtFit()));
                if(slot=="avatar"&&scene?.ShowAvatar!=true)Set("ancient",act,"showAvatar","true");
                if(slot is "dialogueBox" or "avatar" && scene?.ReplaceOriginal==false)Set("ancient",act,"replaceOriginal","true");
            }
            else if(e.Field is "png" or "motion.images.portrait" &&
                p.Items.Any(i=>i.Kind==e.Kind&&i.Id==e.Id&&i.ArtFit!=new ArtFit()))Set(e.Kind,e.Id,"artFit",Encode(new ArtFit()));
        }
        return [..output,..media];
    }
}
