using System.Text.Json;
using static Maker.Core.Workspace;

namespace Maker.Core;

static class TemplateTests
{
    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException("先古模板："+reason);
    }

    internal static void Run(TextWriter log)
    {
        var game=GameDecompiler.ForCheck();
        var project=Decode<Project>("""{"id":"NewMod"}""");
        ProjectStore.Check(project);
        JsonElement Catalog(Project p)=>JsonSerializer.SerializeToElement(game.AncientCatalog(p),Json);
        var pristine=Catalog(project);
        var old=GameDecompiler.Presets.Single(t=>t.Act==3 && t.Zh=="风铃");
        var shield=GameDecompiler.Presets.Single(t=>t.Zh=="圣盾");
        Check(project.HiddenAncientTemplates.Count==0 && old.Desc.Contains("无实体") &&
            pristine.GetProperty("acts").EnumerateArray().Sum(a=>a.GetProperty("options").GetArrayLength())==27,"旧工程默认值");
        var wind=new Item{Kind="relic",Id="Ancient3_WindChime",Zh="风铃",En="Wind Chime",Rarity="Ancient",
            Pool="SharedRelicPool",Hook="AfterObtained",Desc="拾取获得 5 枚金币。",Effects=[new(){Op="gold",Amount=5}]};
        project.Items.Add(wind);
        var hall=Catalog(project);
        var bells=hall.GetProperty("acts")[2].GetProperty("options").EnumerateArray().Where(o=>o.GetProperty("zh").GetString()=="风铃");
        var bell=bells.Single();
        Check(bell.GetProperty("installed").GetBoolean() && bell.GetProperty("id").GetString()==wind.Id &&
            bell.GetProperty("desc").GetString()==wind.Desc && !hall.GetProperty("text").GetString()!.Contains(old.Desc),"同名旧模板仍然可见");
        var other=new Project{Items=[new(){Kind="relic",Id="Ancient2_Chime",Zh="风铃"}]};
        Check(GameDecompiler.VisibleTemplates(other).Contains(old),"跨章节误去重");
        var renamed=new Project{Items=[new(){Kind="relic",Id=old.Id,Zh="新名称"}]};
        Check(!GameDecompiler.VisibleTemplates(renamed).Contains(old),"同 ID 改名后模板重现");
        log.WriteLine("PASS ancient hall: 27 legacy templates, chapter-local name and stable ID dedup, one installed Ancient3_WindChime");

        var turn=new StudioTurn("","用新版风铃替换第三层先古中原来带无实体效果的旧风铃，最终只保留一个风铃",
            "direct","ancients",null,[],true,"","running","",[]);
        var action=AncientPlan.Try(project,turn,[])??throw new InvalidOperationException("同名替换意图未识别");
        var hidden=StudioPatch.Apply(project,project,action.Edits);
        Check(hidden.HiddenAncientTemplates.SequenceEqual([old.Id]) && Encode(hidden.Items)==Encode(project.Items),"误删了新版风铃");
        Check(Encode(StudioPatch.Apply(hidden,hidden,StudioPatch.Inverse(project,hidden,action.Edits)))==Encode(project),"原始模板删除动作撤销");
        var deleted=StudioPatch.Apply(hidden,hidden,[new("template",shield.Id,"$delete","null")]);
        var diff=StudioPatch.Diff(hidden,deleted);
        Check(!GameDecompiler.VisibleTemplates(deleted).Contains(shield) &&
            Encode(StudioPatch.Apply(deleted,deleted,StudioPatch.Inverse(hidden,deleted,diff)))==Encode(hidden),"模板独立撤销");
        var reimport=AncientPlan.Try(deleted,turn with{Text=pristine.GetProperty("text").GetString()!,Mode="ancient"},[])!;
        var all=StudioPatch.Apply(deleted,deleted,reimport.Edits);
        var bundle=AncientPlay.Compose(deleted);
        foreach(var source in new[]{all,bundle})
        {
            Check(source.Items.Count(i=>i.Kind=="relic")==26 && source.Items.Count(i=>i.Zh=="风铃")==1 &&
                !source.Items.Any(i=>i.Id==old.Id || i.Id.StartsWith(shield.Id,StringComparison.Ordinal)),"全章加入或打包恢复了旧奖励或关联卡");
            string runtime=AncientRuntime.Generate(source);
            Check(runtime.Contains(wind.Id) && !runtime.Contains(old.Id) && !runtime.Contains(shield.Id),"运行时池与界面不一致");
        }
        log.WriteLine("PASS hide/undo, old design reimport and generated reward pools exclude dismissed presets and their linked cards");

        void Verify(JsonElement snapshot)
        {
            var exposed=snapshot.GetProperty("ancientTemplates").EnumerateArray().ToArray();
            Check(exposed.Length==26 && exposed.Any(t=>t.GetProperty("id").GetString()==shield.Id &&
                t.GetProperty("status").GetString()=="内置模板(未加入工程)" && t.GetProperty("act").GetInt32()==2 &&
                t.GetProperty("desc").GetString()==shield.Desc),"可见模板与 AI 上下文不一致");
            var replaced=snapshot.GetProperty("replacedAncientTemplates").EnumerateArray().Single();
            Check(replaced.GetProperty("replacedBy").GetString()==wind.Id && replaced.GetProperty("id").GetString()==old.Id &&
                replaced.GetProperty("desc").GetString()==old.Desc,"模型无法辨认旧模板");
        }
        Verify(Decode<JsonElement>(StudioPrompt.Compose(project,turn,[]).Split("输入数据：\n")[1]).GetProperty("project"));
        Verify(Decode<JsonElement>(CodexPrompt.Compose(game,project,null,new Chat(),turn.Text,true).Split("工程摘要: ")[1].Split('\n')[0]));
        var snapshot=JsonSerializer.SerializeToElement(ProjectContext.Snapshot(deleted,"好",[]),Json);
        Check(snapshot.GetProperty("hiddenAncientTemplates").GetArrayLength()==2 &&
            snapshot.GetProperty("ancientTemplates").GetArrayLength()==25,"模型仍看到已移除的模板");
        var legacy=CodexContract.Apply(new Project(),Encode(new{reply="隐藏",deleteItems=new[]{new ItemRef("template",shield.Id)}}),game);
        Check(legacy.Project.HiddenAncientTemplates.SequenceEqual([shield.Id]),"兼容接口未写入模板隐藏");
        var empty=new Project();
        var promoted=StudioPatch.Apply(empty,empty,[new("relic",wind.Id,"$add",Encode(new{zh=wind.Zh,rarity="Ancient",desc=wind.Desc}))]);
        var promotedDiff=StudioPatch.Diff(empty,promoted);
        CodexContract.CheckSelection(empty,promoted,new HashSet<ItemRef>{new("template",old.Id)},[new("relic",wind.Id,wind.Zh,"新增")]);
        Check(promoted.HiddenAncientTemplates.Contains(old.Id) &&
            Encode(StudioPatch.Apply(promoted,promoted,StudioPatch.Inverse(empty,promoted,promotedDiff)))==Encode(empty),
            "模板提升为同名新条目或撤销失败");
        log.WriteLine("PASS AI template context and old-to-new ID mapping, both mutation routes, selection and replacement undo");

        var fitted=StudioPatch.Apply(project,project,[new("relic",wind.Id,"artFit",Encode(new ArtFit(Scale:110))),
            new("ancient","3","portraitFit",Encode(new ArtFit(Focus:"top",X:7)))]);
        var delta=StudioPatch.Diff(project,fitted);
        Check(delta.Length==2 && Encode(StudioPatch.Apply(project,project,delta))==Encode(fitted) &&
            Encode(StudioPatch.Apply(fitted,fitted,StudioPatch.Inverse(project,fitted,delta)))==Encode(project),"画幅设置未正确合并或撤销");
        log.WriteLine("PASS item and scene fit metadata roundtrip, independent merge and undo");
    }
}
