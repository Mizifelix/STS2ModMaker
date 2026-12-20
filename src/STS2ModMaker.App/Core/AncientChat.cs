using System.Text.RegularExpressions;
using static Maker.Core.Workspace;
namespace Maker.Core;

// A local turn is all-or-nothing. Attachment bytes never enter the model prompt or task history.
static class AncientChat
{
    const string Set=@"(?:改为|改成|改到|设为|设置为|调整为|调为|变成|变为|换成|换为|替换为|替换成|用|使用|=|：|:)";
    static readonly Regex Chapter=new(@"^第?([123一二三])(?:层|章|幕)的?");
    static readonly Regex Picture=new(@"^(?:更换|替换|换个?|设置)?(?:先古)?(?<slot>图标|图片|对话框底图|对话框|对话头像|头像|角色立绘|角色图|立绘|角色|人物|角色背景|场景背景|背景图?)(?:"+Set+@")?(?:第?(?:附件|图片?|PNG)?第?([1234一二三四])张?(?:图片?|附件|PNG)?)?$");
    static readonly Regex Dialogue=new(@"^(?:先古)?(?:的)?(?<slot>称号|副标题|开场台词|开场白|选后台词|告别台词)"+Set+@"(?<text>.+)$");
    static readonly Regex Name=new(@"^(?:先古)?(?:(?:角色|人物)?(?:的?(?:名字|名称))?(?:改名为|命名为|更名为|改名叫|叫)|(?:角色(?:名)?|人物|(?:角色|人物)?的?(?:名字|名称))"+Set+@")(?<name>.+)$");
    static readonly Regex Amount=new(@"^(?:随机(?:选牌|选择)(?:时)?(?:获得)?(?:的)?|效果)?(?:额外)?(?:奖励)?(?<key>金币|生命值?|能量|伤害|日怒|抽牌|减费|消耗|战斗间隔|普通怪物|问号|精英)?(?:奖励|数量|数值|数)?(?:(?:从|由)(?<old>[0-9]+)(?:金币|生命|能量|伤害|C)?)?"+Set+@"(?:随机(?:选牌|选择)(?:时)?)?(?:额外)?(?:获得|奖励|给|恢复|回复|失去|消耗)?(?<n>[1-9][0-9]{0,3})(?:点|枚|张|层|场)?(?<unit>金币|生命值?|能量|伤害|日怒|牌|C|费|次|战斗)?$");
    static int Number(string digit)=>digit switch{"一" or "1"=>1,"二" or "2"=>2,"四" or "4"=>4,_=>3};

    public static StudioAnswer? Try(Project p,StudioTurn turn,string[] images)
    {
        if(turn.Mode is not ("direct" or "review" or "instant") || turn.AllowDelete || turn.Reference!="")return null;
        var focus=turn.Selected.Length==1?turn.Selected[0]:turn.Focus;
        if(images.Length==0 && !Chapter.IsMatch(turn.Text) && !turn.Text.Contains("先古") &&
           !p.Items.Any(i=>i.Kind=="relic" && (i.Id==focus?.Id || i.Zh!="" && turn.Text.Contains(i.Zh))))return null;
        foreach(var image in images)
        {
            if(image.Length>32*1024*1024)throw new ArgumentException("每张 PNG 最大 24 MiB。");
            var bytes=Convert.FromBase64String(image);
            PckArchive.CheckPng(bytes);
            using var stream=new MemoryStream(bytes);
            using var png=Image.FromStream(stream,false,true);
        }
        // A line of quoted dialogue may itself contain punctuation.
        var lines=new List<string>();
        foreach(var row in turn.Text.Split(['\r','\n'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries))
        {
            if(Dialogue.IsMatch(Chapter.Replace(row,"")))lines.Add(row);
            else lines.AddRange(row.Split(['，',',','。',';','；'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries));
        }
        if(lines.Count==0 || lines.Any(line=>line.Length>550))return null;
        var next=Decode<Project>(Encode(p));
        var relics=next.Items.Where(i=>i.Kind=="relic").ToArray();
        var item=relics.SingleOrDefault(i=>i.Id==focus?.Id && focus.Kind=="relic");
        HashSet<int> used=[];
        HashSet<string> targets=[];
        List<string> notes=[];
        int act=0;
        void Unique(string slot)
        {
            if(!targets.Add(slot))throw new ArgumentException("本轮重复指定同一字段："+slot+"。");
        }
        AncientScene Scene()
        {
            if(act==0)throw new ArgumentException("请指定第一、二或三章，例如「第一章先古背景换成图1」。");
            if(turn.Selected.Length!=0)throw new ArgumentException("先古场景属于工程，请取消「仅所选」再修改。");
            var scene=next.AncientScenes.SingleOrDefault(s=>s.Act==act);
            if(scene==null)next.AncientScenes.Add(scene=new(){Act=act});
            return scene;
        }
        foreach(string line in lines)
        {
            string text=Regex.Replace(line,@"^(?:然后|再|并且|并)?(?:请)?(?:帮我|给我)?(?:把|将)?\s*","");
            var chapter=Chapter.Match(text);
            if(chapter.Success)
            {
                act=Number(chapter.Groups[1].Value);
                text=text[chapter.Length..].TrimStart();
            }
            text=Regex.Replace(text,@"^(?:当前|这个|这件)?(?:先古遗物|遗物)?[「《“]?", "");
            // Image commands synthesized by the attachment tray carry immutable IDs.
            var bound=Regex.Match(text,@"^@([A-Za-z][A-Za-z0-9_]*)\s+图标");
            if(bound.Success)
            {
                item=relics.SingleOrDefault(i=>i.Id==bound.Groups[1].Value)??throw new ArgumentException("图标对应的遗物已移除。");
                text=text[(bound.Length-2)..];
            }
            var named=p.Items.Where(i=>!bound.Success && i.Kind=="relic" && i.Zh!="" && text.StartsWith(i.Zh,StringComparison.Ordinal)).OrderByDescending(i=>i.Zh.Length).ToArray();
            if(named.Length!=0)
            {
                item=relics.Single(i=>i.Id==named[0].Id);
                if(named.Length>1 && named[1].Zh==named[0].Zh)throw new ArgumentException("先古遗物重名，请聚焦到具体条目后省略名称。");
                text=text[named[0].Zh.Length..].TrimStart('」','》','”',' ');
            }
            text=text.TrimStart('的').Trim();
            var compact=Regex.Replace(text,@"\s+","");
            var pic=Picture.Match(compact);
            var rename=Name.Match(text);
            var phrase=Dialogue.Match(text);
            if(phrase.Success)
            {
                var scene=Scene();
                if(!scene.ReplaceOriginal)throw new ArgumentException("请先在对应章开启「整套替换」，再编辑台词或称号。");
                string value=phrase.Groups["text"].Value.Trim().Trim('「','」','《','》','“','”','"');
                string label=phrase.Groups["slot"].Value;
                switch(label)
                {
                    case "称号":case "副标题":Unique(act+".subtitle");scene.Subtitle=value;break;
                    case "开场台词":case "开场白":Unique(act+".dialogue");scene.Dialogue=value;break;
                    default:Unique(act+".farewell");scene.Farewell=value;break;
                }
                notes.Add($"第{act}章{label} → {value}");
            }
            else if(pic.Success)
            {
                int n=pic.Groups[1].Success?Number(pic.Groups[1].Value):Enumerable.Range(1,4).FirstOrDefault(k=>!used.Contains(k));
                if(n<1 || n>images.Length)throw new ArgumentException("缺少对应图片，请按图标、立绘、背景的指令顺序上传 PNG，或写明图号。");
                used.Add(n);
                string slot=pic.Groups["slot"].Value;
                if(slot is "图标" or "图片")
                {
                    if(item==null)throw new ArgumentException("请点名或选中一件先古遗物后更换图标。");
                    if(chapter.Success && !item.Id.StartsWith($"Ancient{act}_"))throw new ArgumentException("遗物与指定章节不符。");
                    if(targets.Contains(item.Id+".png") && item.Png==images[n-1])continue;
                    Unique(item.Id+".png");
                    item.Png=images[n-1];
                    notes.Add($"{item.Zh}图标 ← 图{n}");
                }
                else
                {
                    var scene=Scene();
                    if(slot.StartsWith("对话框",StringComparison.Ordinal)){
                        if(!scene.ReplaceOriginal){scene.ReplaceOriginal=true;notes.Add($"第{act}章已开启整套替换");}
                        Unique(act+".dialogueBox");
                        scene.DialogueBox=images[n-1];
                        notes.Add($"第{act}章对话框 ← 图{n}");
                        continue;
                    }
                    if(slot.EndsWith("头像",StringComparison.Ordinal)){
                        Unique(act+".avatar");
                        scene.Avatar=images[n-1];
                        scene.ShowAvatar=true;
                        notes.Add($"第{act}章头像 ← 图{n}");
                        continue;
                    }
                    bool bg=slot.Contains("背景");
                    string field=act+(bg?".background":".portrait");
                    if(targets.Contains(field) && (bg?scene.Background:scene.Portrait)==images[n-1])continue;
                    Unique(field);
                    if(bg)scene.Background=images[n-1];else scene.Portrait=images[n-1];
                    notes.Add($"第{act}章{(bg?"背景":"立绘")} ← 图{n}");
                }
            }
            else if(rename.Success && (named.Length>0 || item!=null && !chapter.Success && !text.StartsWith("先古") && !text.StartsWith("角色") && !text.StartsWith("人物")))
            {
                if(chapter.Success && !item!.Id.StartsWith($"Ancient{act}_"))throw new ArgumentException("遗物与指定章节不符。");
                string name=rename.Groups["name"].Value.Trim().Trim('「','」','《','》','“','”','"');
                if(name.Length is 0 or >64 || name.Any(char.IsControl) || name.IndexOfAny(['[',']','{','}'])>=0)
                    throw new ArgumentException("显示名称限 1–64 字，不能使用格式标签。");
                Unique(item!.Id+".zh");
                if(item.En==item.Zh)item.En=name;
                notes.Add($"「{item.Zh}」→「{name}」 · ID 和机制不变");
                item.Zh=name;
            }
            else if(rename.Success && named.Length==0 && (chapter.Success || text.StartsWith("先古") || text.StartsWith("角色") && act!=0))
            {
                var scene=Scene();
                Unique(act+".name");
                scene.Name=rename.Groups["name"].Value.Trim().Trim('「','」','《','》','“','”','"');
                if(scene.Name.Length==0)throw new ArgumentException("角色名不能为空。");
                notes.Add($"第{act}章先古 → {scene.Name}");
            }
            else
            {
                var amount=Amount.Match(compact);
                if(!amount.Success || item==null)return null;
                if(chapter.Success && !item.Id.StartsWith($"Ancient{act}_"))throw new ArgumentException("遗物与指定章节不符。");
                var change=Adjust(item,amount,Unique);
                if(change==null)return null;
                notes.Add(change);
            }
        }
        if(used.Count!=images.Length)throw new ArgumentException("有未使用的附图，请写明每张图对应的图标、立绘或背景。整轮未改动。");
        var edits=StudioPatch.Diff(p,next);
        return new(string.Join("；",notes)+(edits.Length==0?"。与当前工程相同。":"。"),edits);
    }

    // Replace a number only at its named mechanic, paired text and game-button sites.
    // A changed template or stale “from” value must never cause a global number replacement.
    static string? Adjust(Item item,Match m,Action<string> unique)
    {
        string Unit(string key)=>key switch{"生命值"=>"生命","C"=>"能量","牌"=>"抽牌","费"=>"减费","战斗"=>"战斗间隔","次"=>"",_=>key};
        string key=Unit(m.Groups["key"].Value),unit=Unit(m.Groups["unit"].Value);
        if(key!="" && unit!="" && key!=unit)return null;
        if(key=="")key=unit;
        var preset=GameDecompiler.PresetName(item.Id);
        if(key=="" && preset=="幸运硬币")key="金币";
        (string Description,string[] Code) dial=(preset,key) switch
        {
            ("幸运硬币","金币")=>("获得#金币",["PlayerCmd.GainGold(#m, Owner)","随机选牌（+# 金币）","Random card (+# gold)"]),
            ("团队之手" or "紧急逃生协议" or "高利贷" or "神圣麦穗","金币")=>("获得#金币",["PlayerCmd.GainGold(#m, Owner)"]),
            ("团队之手","战斗间隔")=>("每#场战斗",["Victories = (Victories + 1) % #;"]),
            ("紧急逃生协议","生命")=>("回复#生命",["CreatureCmd.Heal(Owner.Creature, #m)"]),
            ("染血骨骰","生命")=>("消耗#点生命",["CurrentHp <= # ||","重掷（失去 # 生命）","Reroll (-# HP)","Owner.Creature, #m,"]),
            ("罗盘","普通怪物")=>("经过#次普通怪物",["++Fights % # =="]),
            ("罗盘","问号")=>("，#次？",["++Questions % # =="]),
            ("罗盘","精英")=>("，#次精英",["++Elites % # =="]),
            ("染血圣物" or "丰壤挂坠","能量")=>("获得#C",["PlayerCmd.GainEnergy(#m, Owner)"]),
            ("奥的火焰瓶","伤害")=>("，#伤害",["Damage(ctx, enemy, #m + "]),
            ("奥的火焰瓶","日怒")=>("施加#层日怒",["(ctx, enemy, #m, Owner.Creature, null)"]),
            ("天道经","能量")=>("失去#C",["PlayerCmd.LoseEnergy(#m, Owner)"]),
            ("风铃","抽牌")=>("抽#张牌",["CardPileCmd.Draw(context, #, player)"]),
            ("禁忌魔盒","减费")=>("降低#C",["originalCost - #m)"]),
            _=>("",[])
        };
        if(dial.Code.Length==0)return null;
        unique(item.Id+"."+key);
        string old=m.Groups["old"].Value,n=m.Groups["n"].Value;
        string Patch(string source,string template)
        {
            string[] parts=template.Split('#');
            var hits=Regex.Matches(source,Regex.Escape(parts[0])+"([0-9]+)"+Regex.Escape(parts[1]));
            if(hits.Count!=1 || old!="" && old!=hits[0].Groups[1].Value)
                throw new ArgumentException($"「{item.Zh}」{key}的原值、描述或机制模板不一致，请核对后再改。");
            var digits=hits[0].Groups[1];
            old=digits.Value;
            return source.Remove(digits.Index,digits.Length).Insert(digits.Index,n);
        }
        item.Desc=Patch(item.Desc,dial.Description);
        if(item.DescEn!="")item.DescEn=Patch(item.DescEn,dial.Description);
        foreach(var pattern in dial.Code)item.CustomExtraMembers=Patch(item.CustomExtraMembers,pattern);
        return $"{item.Zh} · {key} {old} → {n}";
    }
}
