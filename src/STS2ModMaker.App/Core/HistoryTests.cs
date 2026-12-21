using System.Text.Json;
using static Maker.Core.Workspace;

namespace Maker.Core;

// Real task/assistant routers and project files, but only synthetic projects and a local test client.
static class HistoryTests
{
    static void Check(bool ok,string name)
    {
        if(!ok)throw new InvalidDataException("会话清理自检："+name);
    }

    internal static async Task Run(TextWriter log)
    {
        var dir=Directory.CreateDirectory(Cache("checks","history-"+Guid.NewGuid().ToString("N"))).FullName;
        using var closing=new CancellationTokenSource();
        var game=GameDecompiler.ForCheck();
        var client=new WorkspaceTests.Client();
        var settings=new AiSettings{ActiveProfileId="local",Profiles=[AiProfile.Default(new(){ReasoningEffort="xhigh"})],
            AutoBuild=false,PreferGpt=true};
        var store=new ProjectStore(Path.Combine(dir,"projects"));
        var builder=new ModBuilder(game,new ChildRunner(closing.Token),dir);
        var api=new CodexAssistant(store,game,builder,dir,settings,client,closing.Token,null);
        var p=WorkspaceTests.Sample();
        string id=p.Id,other=id+"_Adjacent";
        store.Save(p);
        var neighbor=WorkspaceTests.Sample();
        neighbor.Id=other;
        store.Save(neighbor);
        string home=Path.Combine(dir,"studio_tasks",id),chats=Path.Combine(dir,"codex_chats");
        string History(string thread)=>Path.Combine(home,thread+".json");
        string Stamp(string project)=>ProjectStore.Revision(store.Snapshot(project));
        static bool Empty(string path)=>!Directory.Exists(path)||!Directory.EnumerateFileSystemEntries(path).Any();
        async Task<JsonElement> Call(string route,object body)=>JsonSerializer.SerializeToElement(
            await api.Route(route,JsonSerializer.SerializeToElement(body,Json)).WaitAsync(TimeSpan.FromSeconds(5)),Json);
        async Task Idle()
        {
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while(api.RunningJobs)await Task.Delay(10,timeout.Token);
        }
        async Task<(string Thread,string Key)> Send(string project,string thread="",bool hold=false,string mode="direct")
        {
            client.HoldDeep=hold;
            client.Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
            var sent=await Call("tasks/send",new{id=project,thread,mode,revision=Stamp(project),
                text="执行工程调整",page="home",focus=(ItemRef?)null,selected=Array.Empty<ItemRef>()});
            if(hold)await client.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));
            else await Idle();
            return (sent.GetProperty("thread").GetString()!,sent.GetProperty("turn").GetString()!);
        }
        async Task<StudioTurn[]> Turns(string thread)=>
            (await Call("tasks/state",new{id,thread})).GetProperty("turns").Deserialize<StudioTurn[]>(Json)!;
        async Task Legacy(string project,bool hold=false)
        {
            client.HoldDeep=hold;
            client.Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
            await Call("start",new{id=project,text="按方案调整工程"});
            if(hold)await client.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));
            else await Idle();
        }
        try
        {
            client.Answer=new("""{"reply":"第一轮","edits":[]}""",null);
            var (thread,first)=await Send(id);
            Check(!client.Editable && (await Turns(thread)).Single() is {LocalTools:false,State:"answered"},"首轮无工具");
            client.Answer=new(Encode(new StudioAnswer("第二轮",[new("relic","Ancient1_Test","zh",Encode("星环"))])),null);
            var (_,second)=await Send(id,thread,mode:"chat");
            Check(!client.Editable && (await Turns(thread))[^1] is {Mode:"direct",AllowDelete:true,LocalTools:false,State:"applied"},"旧聊天请求必须直接写入");
            string applied=Stamp(id);
            Check(store.Load(id).Items.Single().Zh=="星环" && File.Exists(Path.Combine(home,second+".before")),"未创建撤销快照");
            await Call("tasks/deleteTurn",new{id,thread,turnKey=second});
            var survivor=(await Turns(thread)).Single();
            Check(survivor.Key==first && Decode<StudioTurn[]>(File.ReadAllText(History(thread))).Single().Key==first &&
                !Directory.EnumerateFiles(home,second+".*").Any() && Stamp(id)==applied,"删轮次应保留其余问答和已应用成果");
            await Call("tasks/deleteTurn",new{id,thread,turnKey=first});
            Check(!File.Exists(History(thread)),"删空后仍有会话文件");
            // A reloaded file must not be shadowed by a stale entry in StudioTasks.open.
            Directory.CreateDirectory(home);
            Write(History(thread),Encode(new[]{survivor with{Reply="重新载入",Mode="chat",AllowDelete=false}}));
            Check((await Turns(thread)).Single() is {Reply:"重新载入",Mode:"direct",AllowDelete:true},"已删除会话仍驻留在内存");
            await Call("tasks/delete",new{id,thread});
            Check(Empty(home),"已完成会话未删除");
            log.WriteLine("PASS history: legacy chat migration, default direct across turns, deleteTurn, snapshot removal, memory eviction and completed thread deletion");

            var active=await Send(id,hold:true);
            await Call("tasks/delete",new{id,thread=active.Thread});
            Check(!api.RunningJobs && client.Cancelled==1 && Empty(home),"删除未等待运行中会话退出");
            active=await Send(id,hold:true);
            await Call("tasks/deleteTurn",new{id,thread=active.Thread,turnKey=active.Key});
            Check(!api.RunningJobs && client.Cancelled==2 && Empty(home),"删除未等待运行中轮次退出");
            log.WriteLine("PASS history: running thread and running turn cancellation with no late write");

            client.Answer=new("""{"reply":"调整完成","modMetaPatch":{"name":"新名"}}""",null);
            await Legacy(id);
            var chat=Decode<Chat>(File.ReadAllText(Path.Combine(chats,id+".json")));
            Check(!client.Editable && chat.Messages is [_,{Snapshot:not null}],"旧入口未写入变更");
            string current=Stamp(id);
            await Call("deleteMessage",new{id,index=1});
            Check(Decode<Chat>(File.ReadAllText(Path.Combine(chats,id+".json"))).Messages.Single().Role=="user" &&
                Empty(Path.Combine(chats,id)) && Stamp(id)==current,"旧入口单条删除或撤销记录清理");
            client.Answer=new(Encode(new StudioAnswer("检查完毕",[])),null);
            await Send(id);
            await Call("clear",new{id});
            Check(Empty(home) && !File.Exists(Path.Combine(chats,id+".json")) && Stamp(id)==current,"旧入口磁盘历史未清空");
            log.WriteLine("PASS history: legacy deleteMessage and clear preserve the project");

            await Legacy(other);
            string neighborHistory=Hash(Path.Combine(chats,other+".json")),neighborProject=Stamp(other);
            client.Answer=new(Encode(new StudioAnswer("待写入",[new("relic","Ancient1_Test","zh",Encode("月环"))])),null);
            var pending=await Send(id,mode:"review");
            Check(File.Exists(Path.Combine(home,pending.Key+".candidate")),"缺少待应用快照");
            var liveOther=await Send(other,hold:true);
            await Send(id,hold:true);
            await Send(id,hold:true);
            await Legacy(id,true);
            await Call("tasks/clearAll",new{id});
            Check(client.Cancelled==5 && Empty(home) && !File.Exists(Path.Combine(chats,id+".json")) &&
                Empty(Path.Combine(chats,id)) && Stamp(id)==current,"当前工程清空不完整或误改了工程");
            Check((await Call("tasks/state",new{id,thread=""})).GetProperty("list").GetArrayLength()==0 &&
                (await Call("chat",new{id})).GetProperty("chat").GetProperty("messages").GetArrayLength()==0,"清空后仍有历史列表");
            var otherState=await Call("tasks/state",new{id=other,thread=liveOther.Thread});
            Check(otherState.GetProperty("turns")[0].GetProperty("state").GetString()=="running" &&
                Hash(Path.Combine(chats,other+".json"))==neighborHistory && Stamp(other)==neighborProject,"误删同名前缀的其他工程");
            await Call("tasks/delete",new{id=other,thread=liveOther.Thread});
            Check(!api.RunningJobs && client.Cancelled==6 && Empty(home),"清空后任务回写或进程残留");
            log.WriteLine("PASS history: clearAll drains concurrent tasks and legacy job, removes pending snapshots, preserves other project");

            // The WebView supplies the same ordered, in-memory files on each retry.
            string[] images=[Artwork.Relic,Artwork.Card];
            const string text="参考图1的风格，用图2做第一章角色头像";
            client.HoldDeep=false;
            client.Answer=new("invalid-json",null);
            var sent=await Call("tasks/send",new{id,thread="",revision=current,text,page="ancients",images,
                focus=new ItemRef("ancient","1"),selected=Array.Empty<ItemRef>()});
            thread=sent.GetProperty("thread").GetString()!;
            await Idle();
            var failed=(await Turns(thread)).Single();
            Check(failed is {State:"failed",HadPhoto:true,ImageCount:2} && Stamp(id)==current,"带图失败未保留轮次元数据");
            try
            {
                await Call("tasks/retry",new{id,thread,turn=failed.Key,revision=current});
                throw new InvalidDataException("缺少原图时错误发起了重试");
            }
            catch(InvalidOperationException e) when(e.Message.Contains("重新附图")){}

            client.HoldDeep=true;
            client.Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
            client.Answer=new(Encode(new StudioAnswer("已替换头像",[new("ancient","1","avatar",Encode("@img2"))])),null);
            var retried=await Call("tasks/retry",new{id,thread,turn=failed.Key,revision=current,images});
            var turn=retried.GetProperty("turn").GetString()!;
            await client.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Check(client.Effort=="xhigh" && client.Attached.SequenceEqual(images),"普通重试丢失图片或档位");
            try
            {
                await Call("tasks/retryFast",new{id,thread,turn,revision=current,images=Enumerable.Repeat(images[0],7)});
                throw new InvalidDataException("重试接受超过六张图");
            }
            catch(ArgumentException e) when(e.Message.Contains("6 张图")){}
            try
            {
                await Call("tasks/retryFast",new{id,thread,turn,revision=current,images=new[]{"AQ=="}});
                throw new InvalidDataException("重试接受了非 PNG 图片");
            }
            catch(InvalidDataException e) when(e.Message.Contains("像素的 PNG")){}
            Check(api.RunningJobs && client.Cancelled==6,"非法附图中断了正常任务");
            await Call("tasks/retryFast",new{id,thread,turn,revision=current,images});
            await Idle();
            var history=await Turns(thread);
            Check(history is [_,{State:"stopped"},{State:"applied",Effort:"low"}] &&
                history.All(t=>t.HadPhoto && t.ImageCount==2 && t.Text==text) &&
                client.Cancelled==7 && client.Attached.SequenceEqual(images) && store.Load(id).AncientScenes.Single().Avatar==images[1] &&
                !File.ReadAllText(History(thread)).Contains("iVBOR"),"极速重试未保留有序原图、重复提交或历史写入图片");
            log.WriteLine("PASS photo retry: failed turn, missing/oversize/invalid input, running retryFast, ordered @img2, no PNG in history");
        }
        finally
        {
            closing.Cancel();
            await Idle();
            Directory.Delete(dir,true);
        }
    }
}
