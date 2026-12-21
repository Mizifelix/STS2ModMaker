using System.Text.Json;
using static Maker.Core.Workspace;

namespace Maker.Core;

static class ProjectContextTests
{
    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException("工程上下文："+reason);
    }

    static void Verify(Project p,JsonElement snapshot)
    {
        var catalog=snapshot.GetProperty("catalog").EnumerateArray().ToDictionary(r=>
            new ItemRef(r.GetProperty("kind").GetString()!,r.GetProperty("id").GetString()!));
        var items=snapshot.GetProperty("items").EnumerateArray().ToDictionary(r=>r.GetProperty("id").GetString()!);
        Check(snapshot.GetProperty("id").GetString()==p.Id && items.Count==p.Items.Count,"条目数量");
        foreach(var item in p.Items)
        {
            var entry=catalog[new(item.Kind,item.Id)];
            var detail=items[item.Id];
            Check(entry.GetProperty("zh").GetString()==item.Zh && entry.GetProperty("desc").GetString()!.Length>0 &&
                entry.GetProperty("core").GetProperty(item.Kind=="card"?"cost":"hook").ValueKind!=JsonValueKind.Null,
                "目录缺失名称、数值或摘要："+item.Id);
            Check(detail.GetProperty("desc").GetString()==item.Desc &&
                detail.GetProperty("preCode").GetString()==item.PreCode &&
                detail.GetProperty("postCode").GetString()==item.PostCode &&
                detail.GetProperty("customExtraMembers").GetString()==item.CustomExtraMembers &&
                detail.GetProperty(item.Kind=="card"?"customOnPlayCode":"customHookCode").GetString()==
                    (item.Kind=="card"?item.CustomOnPlayCode:item.CustomHookCode) &&
                JsonElement.DeepEquals(detail.GetProperty("effects"),JsonSerializer.SerializeToElement(item.Effects,Json)),
                "逻辑、描述或代码不完整："+item.Id);
        }
        Check(catalog.ContainsKey(new("power","Dawn")) && catalog.ContainsKey(new("framework","Rules")) &&
            catalog.ContainsKey(new("ancient","1")) && snapshot.GetProperty("framework").GetProperty("Rules").GetString()==p.Framework["Rules"],
            "自定义能力、先古场景或补丁缺失");
    }

    public static void Run()
    {
        var game=GameDecompiler.ForCheck();
        var p=GameDecompiler.Templates("NewMod");
        Check(p.Items.Count(i=>i.Kind=="relic")==27 && p.Items.Count(i=>i.Kind=="card")==4,"离线三章样例");
        const string marker="iVBOR_TEST_MEDIA";
        var first=p.Items.First(i=>i.Kind=="relic");
        first.Png=marker;
        first.PreCode="int previous = 3;";
        first.PostCode="_ = previous;";
        p.AncientScenes.Add(new(){Act=1,Name="暮光",Portrait=marker,Voice=marker});
        p.Powers.Add(new(){Id="Dawn",Zh="晨光",Desc="每回合触发"});
        p.Framework["Rules"]="namespace Mod_NewMod; internal static class Rules { }";
        var focus=new ItemRef(first.Kind,first.Id);
        var chat=new Chat();
        List<StudioTurn> history=[];
        foreach(string request in new[]{"给我把这些效果真实运用到尖塔里","那肯定给我改好啊","那展开啊","开始直接修改","全改好","好"})
        {
            var turn=new StudioTurn("",request,"direct","home",null,[],true,"","answered","已核对",[]);
            foreach(string page in new[]{"home","overview","ancient","relic","card"})
            {
                var current=turn with{Page=page,Focus=page=="relic"?focus:null,Selected=page=="overview"?[focus]:[]};
                string studio=StudioPrompt.Compose(p,current,history);
                Check(!studio.Contains(marker) && studio.Contains("iconJobs") && studio.Contains("$delete"),"多任务权限或素材泄漏");
                var data=Decode<JsonElement>(studio.Split("输入数据：\n")[1]);
                Verify(p,data.GetProperty("project"));
                Check(data.GetProperty("history").GetArrayLength()==Math.Min(history.Count,4),"多任务历史");
            }
            chat.Messages.Add(new("user",request));
            foreach(bool http in new[]{false,true})
            {
                HashSet<string> fields=[];
                var assistant=CodexPrompt.Compose(game,p,null,chat,request,true,http:http,outputKinds:fields);
                Check(!assistant.Contains(marker) && assistant.Contains("iconJobs") &&
                    fields.IsSupersetOf(["relic","card","framework","ancient","power"]),"助手编辑范围或素材泄漏");
                Verify(p,Decode<JsonElement>(assistant.Split("工程摘要: ")[1].Split('\n')[0]));
                if(history.Count>0)Check(assistant.Contains(history[^1].Text),"助手追问历史");
            }
            history.Add(turn);
            chat.Messages.Add(new("assistant",turn.Reply));
        }

        var big=Defaults.Showcase();
        big.Items.Single(i=>i.Kind=="character").Motion=new(){Images=new(){{"portrait",marker}},Frames=new(){{"idle",[marker]}}};
        for(int i=big.Items.Count;i<61;i++)big.Items.Add(new(){Kind="card",Id="Test"+i,Zh="测试"+i,Desc="描述"+i});
        var selected=history[0] with{Text="改为2费",Selected=[new("card","Beacon")]};
        var focused=StudioPrompt.Compose(big,selected,[]);
        var expanded=StudioPrompt.Compose(big,selected with{Text="把它们都展开"},[]);
        Check(focused.Contains("Test60") && focused.Contains("描述60") && !expanded.Contains(marker) &&
            Decode<JsonElement>(expanded.Split("输入数据：\n")[1]).GetProperty("project").GetProperty("items").GetArrayLength()==61,
            "大工程完整目录、追问展开或动作素材过滤");
        var answer=StudioPrompt.ReadAnswer("""{"reply":"绘制","edits":[],"iconJobs":[{"kind":"card","id":"Beacon","prompt":"灯塔"}]}""");
        Check(answer.IconJobs.Single()==new IconRequest("card","Beacon","灯塔") &&
            Decode<JsonElement>(StudioPrompt.Schema).GetProperty("properties").TryGetProperty("iconJobs",out _),"模型生图动作");
        const string log=@"build\src\Framework.Rules.cs(7,2): error CS0117: invalid [build\src\NewMod.csproj]";
        var patch=new ItemRef("framework","Rules");
        var failed=CodexPrompt.FailedItems(p.Id,log,new HashSet<ItemRef>{patch,focus});
        var repair=CodexPrompt.Compose(game,p,null,chat,"修补",false,failed,log,http:true);
        Check(failed.SetEquals([patch]) && repair.Contains("Framework.Rules.cs(7,2)") && !repair.Contains(@"build\src"),"补丁定位与 HTTP 路径过滤");
    }
}
