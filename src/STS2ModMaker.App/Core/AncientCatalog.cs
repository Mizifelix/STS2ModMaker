using System.Text.RegularExpressions;
namespace Maker.Core;

sealed partial class GameDecompiler
{
    // A read-only design sheet, never a saved project. Use the exact same compiler as the preview.
    const string Design="""
一层：
圣水：立即回复至满血，进入二层后再次恢复至满血
染血骨骰：卡牌奖励有一次机会可以消耗2点生命来重掷
盟约信物：在没有购买任何商品的情况下，可以刷新一次商人所售卖的物品
团队之手：每3场战斗，获得50金币，将一张愧疚置入你的卡组
幸运硬币：你现在可以在卡牌奖励中随机选择，并且随机选择会使你获得25金币
金环：每次获得的卡牌奖励如果与上次卡牌奖励获得的卡牌类型相同：获得5金币，稀有度相同：获得5金币，二者都相同：获得30金币
神圣的D：卡牌奖励中拥有第四个选择（稀有度不会超过前三个）
星空球：得知卡组排序，一层一次，可以得知第一个精英是谁
紧急逃生协议：非boss战斗中失败会保留一点血并跳转至最近的商店（楼层大于等于当前楼层），跳转后获得100金币，回复15生命。（若没有商店，则将一个非boss房间变为商店，优先顺序：？>小怪>精英>火堆）
二层：
罗盘：每经过3次普通怪物，获得一次白卡奖励，3次？，获得一次蓝卡奖励，2次精英，获得一次金卡奖励
染血圣物：回合开始时获得1C，将一张血契加入你的卡组（2C，诅咒，回合结束时扣除当前手牌数量的生命，保留，永恒，无法在战斗内变化，消耗，丢弃。）
高利贷：立刻获得999金币，但此后无法再获得金币
丰壤挂坠：回合开始时获得1C，卡牌奖励必须做出选择
圣盾：将一张暂避锋芒置入你的卡组（3C，技能，获得一层无实体，一层缓冲，10点护甲，在本回合保留手牌，结束你的回合，固有，保留，消耗）
奇妙权杖：在你一回合内使用过攻击，技能，能力牌三种类型中的两种后，将剩下一种类型的一张随机卡牌置入你的手牌，该卡牌带有虚无）
奥的火焰瓶：点击此遗物以使用（单体，20伤害，施加10层日怒buff，负面，每层日怒使受到来自奥的火焰瓶的伤害+1），战斗内初始可用次数一次，抽牌堆洗牌后，增加一次使用次数，战斗结束后次数重置为一
灵魂锁链：所有友方角色共享格挡条，所有敌方角色共享血条，战斗内可主动使用遗物来断开，连接我方或敌方的锁链，每回合限一次
神圣麦穗：当你跳过一次战斗的所有卡牌奖励后，下次战斗结束额外获得一次卡牌奖励，当你在一个商店内没有消耗金币后，下次进入商店获得300金币
三层：
不稳定传送门：每次战斗首个回合开始时所有小怪，精英的血量降低20%，并将攻击，能力，技能三种类型的牌各随机一张置入你的手牌，这些牌获得保留，但你的路线会完全随机（可以跳跃）
精确核打击：主动标记地图上三处敌人，他们的血量降为1
天道经：每个回合少抽一张牌，战斗的首个回合失去1C，并使用天人形态
海神三叉戟：当你使用一张攻击牌时，若你上一个操作为喝药水，该卡牌造成的伤害+2，手牌中没有其他攻击牌，该卡牌造成的伤害+2，友方角色受到过伤害，该卡牌造成的伤害+2，全部满足：本次攻击伤害x3，并播放：你已有取死之道
风铃：每7回合获得一层无实体，每5回合攻击伤害翻倍一回合，每3回合抽3张牌并弃置一张，每回合开始时，获得一层荆棘，将一张执迷添加进你的卡组
古旧保险箱：将一张保险箱置入你的卡组（状态，保留，无效果），当保险箱被移除后，获得当前角色先古卡，冷光，涅奥之怒，并升级初始遗物
精密齿轮：选择三张牌附魔固有，为之后所有的卡牌奖励附魔固有
禁忌魔盒：卡牌奖励会包括无色与其他角色的卡，这些卡消耗降低1C
寄生藤蔓：你获得的所有格挡变为一半层数的柔韧，你收到的所有攻击伤害降低20%但段数+1（例：20x1伤变为8x2）
""";

    // The name is only a chapter-local fallback for matching a template to an imported design.
    // Never use it as a script, save or effect identifier.
    internal sealed record AncientTemplate(int Act,string Id,string Zh,string Desc)
    {
        internal bool Matches(Item i)=>i.Kind=="relic" && i.Id.StartsWith($"Ancient{Act}_",StringComparison.Ordinal) &&
            (i.Id==Id || i.Zh.Trim()==Zh);
    }
    static IEnumerable<AncientTemplate> ReadDesign()
    {
        int act=0;
        foreach(var row in Design.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries))
        {
            if(row.EndsWith("层：",StringComparison.Ordinal)){act++;continue;}
            int colon=row.IndexOf('：');
            var zh=row[..colon];
            yield return new(act,AncientPlan.TemplateId(act,zh),zh,row[(colon+1)..]);
        }
    }
    internal static readonly AncientTemplate[] Presets=ReadDesign().ToArray();
    internal static string PresetName(string id)=>Presets.FirstOrDefault(t=>t.Id==id)?.Zh??"";
    internal static IEnumerable<AncientTemplate> VisibleTemplates(Project p)=>Presets.Where(t=>
        !p.HiddenAncientTemplates.Contains(t.Id) && !p.Items.Any(t.Matches));

    // Remember a substitution after a rename or removal, not just for the lifetime of the card.
    internal static void RememberReplacements(Project before,Project after)
    {
        foreach(var t in Presets)
        {
            if(after.HiddenAncientTemplates.Contains(t.Id))continue;
            var old=before.Items.FirstOrDefault(t.Matches);
            var next=after.Items.FirstOrDefault(t.Matches);
            if(old!=null && next==null || next!=null && next.Id!=t.Id && next.Id!=old?.Id)
                after.HiddenAncientTemplates.Add(t.Id);
        }
    }

    internal static Project Templates(string projectId)
    {
        var seed=new Project{Id=projectId};
        var answer=AncientPlan.Try(seed,new StudioTurn("",Design,"ancient","ancients",null,[],false,"","running","",[]),[])!;
        return StudioPatch.Apply(seed,seed,answer.Edits,false);
    }

    public static Item[] AncientPick(string projectId,string id)
    {
        var samples=Templates(projectId);
        var relic=samples.Items.Single(r=>r.Kind=="relic" && r.Id==id);
        return [relic,..samples.Items.Where(c=>c.Kind=="card" && c.Id.StartsWith(relic.Id+"_",StringComparison.Ordinal))];
    }

    public object AncientCatalog(Project p)
    {
        var samples=Templates(p.Id);
        var visible=VisibleTemplates(p).ToDictionary(t=>t.Id);
        var installed=p.Items.Where(r=>r.Kind=="relic" && Regex.IsMatch(r.Id,@"^Ancient[123]_")).ToDictionary(r=>r.Id);
        var designs=samples.Items.Where(i=>i.Kind=="relic" && (visible.ContainsKey(i.Id)||installed.ContainsKey(i.Id))).ToList();
        designs.AddRange(installed.Values.Where(r=>designs.All(d=>d.Id!=r.Id)));
        var acts=Enumerable.Range(1,3).Select(act=>new {
            act,
            hidden=p.HiddenAncientTemplates.Where(id=>id.StartsWith($"Ancient{act}_",StringComparison.Ordinal)),
            options=designs.Where(d=>d.Id.StartsWith($"Ancient{act}_",StringComparison.Ordinal))
                .OrderByDescending(d=>installed.ContainsKey(d.Id)).Select(d=>{
                var saved=installed.GetValueOrDefault(d.Id);
                var item=saved??d;
                var source=saved==null?samples:p;
                var preset=PresetName(item.Id);
                string presetId=preset!=""?item.Id:Presets.FirstOrDefault(t=>t.Matches(item))?.Id??"";
                return new {item.Id,item.Zh,item.Desc,preset,presetId,ready=!AncientPlan.Pending(item),installed=saved!=null,
                    cards=source.Items.Where(c=>c.Kind=="card" && c.Id.StartsWith(item.Id+"_",StringComparison.Ordinal))
                        .Select(c=>new{c.Id,c.Zh,c.Desc,c.Cost})};
            })
        });
        var texts=Locales.Where(l=>l.Table=="relics").ToDictionary(l=>l.Key,l=>l.Zh);
        var relics=Models.Where(m=>m.Kind=="relic").ToDictionary(m=>m.Name);
        object Reward(Model relic)
        {
            var src=CachedSource(relic)??"";
            var values=new Dictionary<string,string>();
            foreach(Match m in Regex.Matches(src,"new (\\w*)Var\\((?:\"(\\w+)\"[,] )?(-?\\d+(?:\\.\\d+)?)m?[,)]"))
                values[m.Groups[2].Success?m.Groups[2].Value:m.Groups[1].Value]=m.Groups[3].Value;
            var raw=texts.GetValueOrDefault(relic.Key+".description")??texts.GetValueOrDefault(relic.Key+".eventDescription")??"详见游戏内说明";
            var plain=Regex.Replace(raw,@"\[energy(?:\:(\d+))?\]",m=>m.Groups[1].Value+"能量",RegexOptions.IgnoreCase);
            plain=Regex.Replace(plain,@"\[/?[^\]]+\]","");
            // Conditional localization uses nested braces. The actual choice depends on the run.
            var desc=Regex.Replace(plain,@"\{(?<key>\w+)(?:[^{}]|\{(?<depth>)|\}(?<-depth>))*(?(depth)(?!))\}",m=>{
                string key=m.Groups["key"].Value;
                if(values.TryGetValue(key,out var number))return number;
                return key switch {
                    "AncientCard"=>"先古牌","energyPrefix" or "Energy" or "energy"=>"能量",
                    "Card" or "CardName"=>"卡牌","Relic" or "RelicName"=>"遗物",_=>"（随对局变化）"
                };
            });
            var art=Relics.FirstOrDefault(path=>Path.GetFileNameWithoutExtension(path)==relic.Key.ToLowerInvariant())??"";
            return new {id=relic.Name,relic.Zh,desc,art};
        }
        var originals=Models.Where(m=>m.Kind=="event" && m.Name!="DeprecatedAncientEvent")
            .Select(m=>(model:m,src:CachedSource(m)??"")).Where(t=>t.src.Contains(": AncientEventModel"))
            .Select(t=>new {id=t.model.Name,t.model.Zh,
                options=Regex.Matches(t.src,@"(?:RelicOption|ModelDb\.Relic)<(\w+)>").Select(m=>m.Groups[1].Value)
                    .Distinct().Where(relics.ContainsKey).Select(n=>Reward(relics[n])).ToArray()});
        var text=string.Join("\n",visible.Values.GroupBy(t=>t.Act).Select(g=>
            $"{"一二三"[g.Key-1]}层：\n"+string.Join("\n",g.Select(t=>t.Zh+"："+t.Desc))));
        return new {acts,text,originals};
    }
}
