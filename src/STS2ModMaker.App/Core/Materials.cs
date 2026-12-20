using System.Text.RegularExpressions;
using static Maker.Core.Workspace;
namespace Maker.Core;

sealed record Material(string Kind,string Id,string Title,string Field,string Previous,string Brief)
{
    internal static readonly Dictionary<string,string> Types=new(){
        ["character"]="角色|英雄|人物",["monster"]="怪物|敌人",["potion"]="药水|药剂",["card"]="卡牌|卡面|卡图|卡片",["event"]="事件",["relic"]="遗物|饰品|宝物"};
    static readonly Dictionary<string,string> Parts=new(){
        ["avatar"]="头像",["camp"]="营地|篝火",["energy"]="能量球",["portrait"]="立绘|全身像"};
    static readonly Dictionary<string,string> Briefs=new(){
        ["avatar"]="透明背景、方形头像、近景、轮廓清晰",["camp"]="透明背景、营地休息姿态、全身完整",
        ["energy"]="透明背景、方形能量球图标、中心留空供叠加数字",["portrait"]="透明背景、角色全身立绘、四周留边",
        ["background"]="16:9 满版场景背景，留出人物位置",["dialogueBox"]=SceneDesign.Box,
        ["card"]="卡牌插画，横幅满版，主体清晰",["event"]="16:9 横幅事件插画，环境叙事",
        ["monster"]="透明背景、怪物全身、清晰剪影、脚部在下",["potion"]="透明背景，单个方形药水瓶图标",
        ["relic"]="透明背景，单个方形遗物图标",["character"]="透明底角色全身立绘"};
    internal string Name=>Kind=="ancient"?$"第{Id}章 · "+SceneDesign.Layers[Field.Split('.')[2]]:Title;
    internal StudioEdit Edit(Project p,string png)=>new(Kind=="ancient"?"project":Kind,Kind=="ancient"?p.Id:Id,Field,Encode(Name+" · PNG")){LocalValue=png};
    internal static string Part(string prompt)=>Parts.FirstOrDefault(k=>Regex.IsMatch(prompt,k.Value)).Key??"";

    internal static Material Scene(Project p,int act,string slot)
    {
        var scene=p.AncientScenes.SingleOrDefault(s=>s.Act==act);
        var old=slot switch{"background"=>scene?.Background,"portrait"=>scene?.Portrait,"avatar"=>scene?.Avatar,_=>scene?.DialogueBox};
        return new("ancient",act.ToString(),scene?.Name??"",$"ancientScenes.{act}.{slot}",old??"",Briefs[slot]);
    }
    internal static Material For(Item i,string part)
    {
        if(i.Kind!="character"||part==""||part=="portrait"&&i.Motion==null)
            return new(i.Kind,i.Id,i.Zh,"png",i.Png,Briefs[i.Kind]);
        return new(i.Kind,i.Id,i.Zh+" · "+CharacterAssets.Parts[part],"motion.images."+part,i.Motion?.Images.GetValueOrDefault(part)??"",Briefs[part]);
    }

    internal static Material[] Find(Project p,string text,ItemRef? focus,ItemRef[] selected,bool all)
    {
        var scenes=SceneDesign.Pictures(p,text,focus,selected);
        if(scenes.Length!=0)return scenes.Select(s=>Scene(p,s.Act,s.Slot)).ToArray();
        if(SceneDesign.Animation(text)||Regex.IsMatch(text,"先古|远古|对话框|对白框|台词框|对话气泡"))return [];
        var kinds=Types.Where(k=>Regex.IsMatch(text,k.Value)).Select(k=>k.Key).ToArray();
        var items=p.Items.Where(i=>Types.ContainsKey(i.Kind)&&(selected.Length==0||selected.Contains(new(i.Kind,i.Id)))).ToArray();
        var ids=Regex.Matches(text,@"@([A-Za-z][A-Za-z0-9_]*)").Select(m=>m.Groups[1].Value).Distinct().ToArray();
        if(ids.Length!=0)
        {
            items=items.Where(i=>ids.Contains(i.Id)).ToArray();
            if(items.Length!=ids.Length)throw new ArgumentException("请检查图片目标 @ID 与本轮所选范围。");
        }
        else
        {
            if(kinds.Length!=0)items=items.Where(i=>kinds.Contains(i.Kind)).ToArray();
            var named=items.Where(i=>i.Zh!=""&&text.Contains(i.Zh)).ToArray();
            if(named.Length!=0)
            {
                if(named.GroupBy(i=>i.Zh).Any(g=>g.Count()>1))throw new ArgumentException("同名目标请使用 @ID。");
                items=named;
            }
            else if(selected.Length==0&&!all && !Regex.IsMatch(text,"所有|所有的|全部|每一|批量|全体"))
            {
                if(focus!=null && items.Any(i=>i.Kind==focus.Kind&&i.Id==focus.Id))
                    items=items.Where(i=>i.Kind==focus.Kind&&i.Id==focus.Id).ToArray();
                else if(items.Length!=1 || kinds.Length==0)return [];
            }
            else if(selected.Length==0 && kinds.Length==0&&!all)return [];
        }
        return items.SelectMany(i=>{
            if(i.Kind!="character")return new[]{For(i,"")};
            var parts=Parts.Where(k=>Regex.IsMatch(text,k.Value)).Select(k=>k.Key).ToArray();
            if(Regex.IsMatch(text,"全套外观|所有部件|全部部件"))parts=Parts.Keys.ToArray();
            if(parts.Length==0)parts=["portrait"];
            return parts.Select(part=>For(i,part));
        }).ToArray();
    }

    internal static StudioAnswer? Attach(Project p,StudioTurn turn,string[] images)
    {
        if(images.Length==0||turn.Mode=="chat"||Regex.IsMatch(turn.Text,@"[？?]|不要|别改|保留|不换|不改"))return null;
        var lines=turn.Text.Split(['\n','；',';'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        var edits=new List<StudioEdit>();
        var used=new HashSet<int>();
        foreach(var line in lines)
        {
            if(!Regex.IsMatch(line,@"换|替|设为|使用|用图|导入|套用") || Regex.IsMatch(line,@"改名|机制|效果|数值|伤害|代码"))return null;
            var index=Regex.Match(line,@"(?:图|附件|图片)\s*([1234])");
            int n=index.Success?int.Parse(index.Groups[1].Value)-1:images.Length==1?0:used.Count;
            if(n>=images.Length)throw new ArgumentException("缺少图"+(n+1));
            var targets=Find(p,"替换"+line.Replace("附件","图").Replace("图"+(n+1),""),turn.Focus,turn.Selected,false);
            if(targets.Length==0 || targets.Length>1&&!Regex.IsMatch(line,"全部|所有|统一"))return null;
            if(images[n].Length>32*1024*1024)throw new ArgumentException("附件超过 24 MiB。");
            var bytes=Convert.FromBase64String(images[n]);
            PckArchive.CheckPng(bytes);
            using var input=new MemoryStream(bytes);
            using var image=Image.FromStream(input,false,true);
            foreach(var target in targets)edits.Add(target.Edit(p,images[n]));
            used.Add(n);
        }
        if(used.Count!=images.Length||edits.DistinctBy(e=>(e.Kind,e.Id,e.Field)).Count()!=edits.Count)return null;
        return new($"已本地校验并匹配 {edits.Count} 个素材位置，不上传原图。",edits.ToArray());
    }
}
