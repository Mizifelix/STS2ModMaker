using System.Diagnostics;
using System.Text;
using System.Text.Json;
using static Maker.Core.Workspace;
namespace Maker.Core;

// Exercise both production routers against an isolated ProjectStore, never an installed game or account.
static class WorkspaceTests
{
    static void Check(bool ok,string name)
    {
        if(!ok)throw new InvalidOperationException("全权适配自检："+name);
    }

    internal sealed class Client : ICodexClient,IIconGenerator
    {
        public int Images;
        public TaskCompletionSource? ImageGate;
        public CodexReply Answer=new("",null);
        public bool Editable;
        public string LastPrompt="";
        public int Calls;
        public string[] Attached=[];
        public bool HoldDeep;
        public TaskCompletionSource? Release;
        public int Cancelled;
        public string Effort="";
        public TaskCompletionSource Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<CliStatus> Status(CodexSettings settings,CancellationToken token)=>Task.FromResult(new CliStatus(true,"offline"));
        public async Task<CodexReply> Ask(CodexSettings settings,string prompt,Action<string> activity,CancellationToken token)
        {
            if(prompt=="Return only the JSON object {\"reply\":\"OK\"}. Do not use tools.")
            {
                Check(settings.EditProject==null && settings.OutputSchema!.Contains("reply") && settings.Model=="" &&
                    settings.ReasoningEffort=="none" && !settings.FastMode,"文字实测携带了工程或历史参数");
                return new("""{"reply":"OK"}""",null);
            }
            Calls++;
            LastPrompt=prompt;
            Attached=settings.InputImages;
            Check(prompt.Contains("catalog") && !prompt.Contains("iVBORw0KGgo") && settings.OutputSchema!.Contains("iconJobs"),"模型输入");
            Editable=settings.EditProject!=null;
            Effort=settings.ReasoningEffort;
            if(HoldDeep && Effort=="xhigh")
            {
                activity("正在核对费用 · 3 步 · 234 B");
                Started.TrySetResult();
                try {if(Release==null)await Task.Delay(TimeSpan.FromSeconds(15),token);else await Release.Task.WaitAsync(token);}
                finally {if(token.IsCancellationRequested)Interlocked.Increment(ref Cancelled);}
            }
            return Answer;
        }
        public async Task<string> GeneratePng(CodexSettings settings,ImageBrief brief,Action<string> activity,CancellationToken token)
        {
            Interlocked.Increment(ref Images);
            if(ImageGate!=null)await ImageGate.Task.WaitAsync(TimeSpan.FromSeconds(12),token);
            return Artwork.Card;
        }
    }

    internal static Project Sample()=>new(){
        Items=[new(){Kind="relic",Id="Ancient1_Test",Zh="云环",Png=Artwork.Relic,PreConditionSummary="待实现：示例",
            CustomExtraMembers="private const int Level = 7;"}],
        AncientScenes=[new(){Act=1,Name="初见",Portrait=Artwork.Relic}],
        Framework=new(){["Rules"]="namespace Mod_NewMod; internal class Rules {}"}
    };

    static void Files(string dir,GameDecompiler game)
    {
        var p=Sample();
        string snapshot=Encode(p);
        using var work=new CodexWorkspace(dir,p,game);
        using var other=new CodexWorkspace(dir,p,game);
        Check(work.Folder!=other.Folder && work.Guide.Contains("ilspycmd") && work.Guide.Contains("sts2.dll"),"工作区串线");
        var settings=new CodexSettings();
        var fast=CodexCli.Arguments(settings,"schema.json","result.json");
        var deep=CodexCli.Arguments(settings,"schema.json","result.json",work.Folder);
        var slow=settings with{ReasoningEffort="xhigh",FastMode=false};
        var images=CodexCli.Arguments(slow,null,"out.txt");
        static bool Has(string[] args,string key,string value)=>args.Zip(args.Skip(1)).Contains((key,value));
        foreach(var args in new[]{fast,deep,images})
        {
            Check(!args.Any(a=>a=="workspace-write" || a.StartsWith("sandbox_workspace_write.")) &&
                !args.Contains("--add-dir"),"仍启用旧版工具组合");
            Check(Has(args,"--enable","code_mode_host") && !Has(args,"--disable","code_mode_host"),"各通道都需要启用 Code Mode 宿主");
            foreach(string option in new[]{"hooks","multi_agent","apps","plugins","shell_snapshot","view_image"})
                Check(Has(args,"--disable",option),"未禁用 "+option);
        }
        Check(!images.Contains("--output-schema"),"生图不使用文字输出格式");
        Check(Has(images,"-c","model_reasoning_effort=\"xhigh\"") && !images.Contains("fast_mode") &&
            !images.Any(a=>a.Contains("service_tier")),"生图需遵循已选方案，不擅自启用加速服务");
        foreach(var args in new[]{fast,images})
            Check(Has(args,"--disable","shell_tool") && Has(args,"--disable","unified_exec") &&
                !args.Contains("-C") && !args.Contains("danger-full-access"),"普通请求启用了本机工具");
        Check(Has(fast,"-s","read-only") && Has(fast,"--output-schema","schema.json") &&
            Has(fast,"--disable","image_generation") && Has(images,"--enable","image_generation"),"直出与生图分流");
        Check(Has(deep,"-s","danger-full-access") && Has(deep,"-C",work.Folder) &&
            !deep.Contains("shell_tool") && !deep.Contains("unified_exec") && Has(deep,"--output-schema","schema.json"),"本轮工具直改");
        var start=new ProcessStartInfo();
        work.Configure(start);
        Check(start.WorkingDirectory==work.Folder && start.Environment["TEMP"]!.StartsWith(work.Folder),"临时目录");
        string path=Path.Combine(work.Folder,"project.json");
        var json=File.ReadAllText(path);
        Check(!json.Contains("iVBOR") && json.Contains("Level = 7") && work.ReadChanges().Length==0,"副本媒体剥离");
        var draft=Decode<Project>(json);
        draft.Items[0].Zh="云轮";
        draft.AncientScenes[0].Dialogue="再次见面";
        draft.Framework["Init"]="namespace Mod_NewMod; public static partial class ModEntry { static partial void Configure() {} }";
        Write(path,Encode(draft));
        var edits=work.ReadChanges();
        var applied=CodexContract.Apply(p,"""{"reply":"回读完成"}""",game,fileEdits:edits).Project;
        var generated=new ModCodeGenerator(game,applied).Generate(false);
        Check(applied.Items[0].Zh=="云轮" && applied.Items[0].Png==p.Items[0].Png && applied.AncientScenes[0].Portrait==p.AncientScenes[0].Portrait &&
            applied.AncientScenes[0].Dialogue=="再次见面" && Encode(p)==snapshot && other.ReadChanges().Length==0 &&
            generated.Sources["Framework.Init.cs"]==draft.Framework["Init"] && generated.Sources["ModEntry.cs"].Contains("Configure();"),"回读、护图、初始化");
        var changes=CodexContract.Apply(applied,"""
            {"reply":"改动","upsertFramework":[{"id":"Rules","code":"internal class Next {}"}],
             "upsertAncients":[{"id":"2","name":"山风"}],"deleteItems":[{"kind":"framework","id":"Init"},{"kind":"ancient","id":"1"}]}
            """,game);
        var delta=StudioPatch.Diff(applied,changes.Project);
        var replay=StudioPatch.Apply(applied,applied,delta);
        Check(replay.Framework.Count==1 && replay.Framework["Rules"].Contains("Next") && replay.AncientScenes.Single().Act==2 &&
            Encode(StudioPatch.Apply(replay,replay,StudioPatch.Inverse(applied,replay,delta)))==Encode(applied),"跨入口先古与框架增删改及撤销");

        // A workspace replacement and its implicit template dismissal are one undoable action.
        var replacement=Decode<Project>(json);
        replacement.Items.Add(new(){Kind="relic",Id="Ancient3_WindChime",Zh="风铃",Rarity="Ancient",Hook="AfterObtained"});
        Write(path,Encode(replacement));
        var windEdits=work.ReadChanges();
        var replaced=StudioPatch.Apply(p,p,windEdits);
        var otherChange=new StudioEdit("relic","Ancient1_Test","zh",Encode("云舟"));
        var later=StudioPatch.Apply(replaced,replaced,[otherChange]);
        var undone=StudioPatch.Apply(replaced,later,StudioPatch.Inverse(p,replaced,windEdits));
        Check(GameDecompiler.PresetName(replaced.HiddenAncientTemplates.Single())=="风铃" &&
            Encode(undone)==Encode(StudioPatch.Apply(p,p,[otherChange])),"工作区同名替换撤销时未正确恢复模板或覆盖了后续改动");

        void Reject(string malformed)
        {
            Write(path,malformed);
            try {work.ReadChanges();}
            catch(Exception ex) when(ex is InvalidDataException or JsonException or ArgumentException or InvalidOperationException){return;}
            throw new InvalidOperationException("未拒绝损坏的工程副本");
        }
        Reject("""{"id":"NewMod"}""");
        Reject(json.Replace("\"NewMod\"","\"Other\""));
        Reject(json.Replace("\"png\": \"\"","\"png\": \"AA==\""));
        Reject(json.Replace("\"customExtraMembers\": \"private const int Level = 7;\",",""));
        Reject(json.Replace("\"Rules\":","\"../escape\":"));
    }

    static async Task Channels(string dir,GameDecompiler game)
    {
        var client=new Client();
        var store=new ProjectStore(Path.Combine(dir,"projects"));
        var settings=new AiSettings{ActiveProfileId="local",Profiles=[AiProfile.Default(new(){ReasoningEffort="xhigh"})],AutoBuild=false,PreferGpt=true};
        var builder=new ModBuilder(game,new ChildRunner(CancellationToken.None),dir);
        var assistant=new CodexAssistant(store,game,builder,dir,settings,client,CancellationToken.None,null);
        var p=Sample();
        p.Items.Add(new(){Kind="card",Id="Arc",Zh="弧光",Png=Artwork.Card});
        store.Save(p);
        string id=p.Id;
        var bytes=Encoding.UTF8.GetBytes(JsonSerializer.Serialize(p,new JsonSerializerOptions(Json){WriteIndented=false}));
        store.Commit(id,store.Snapshot(id),bytes);
        string hash=ProjectStore.Revision(bytes);
        async Task<JsonElement> Call(string route,object body)=>JsonSerializer.SerializeToElement(
            await assistant.Route(route,JsonSerializer.SerializeToElement(body,Json)),Json);
        async Task Wait()
        {
            var timer=Stopwatch.StartNew();
            while(assistant.RunningJobs)
            {
                if(timer.Elapsed>TimeSpan.FromSeconds(12))throw new TimeoutException("隔离任务未结束");
                await Task.Delay(10);
            }
        }
        async Task Assistant(string text)
        {
            var job=await Call("start",new{id,text});
            await Wait();
            var key=job.GetProperty("taskId").GetString();
            var state=await Call("poll",new{taskId=key});
            Check(state.GetProperty("applied").GetBoolean(),state.ToString());
            var sync=store.Sync(id,hash);
            Check(sync.Project!=null && store.Sync(id,sync.Revision).Project==null,"热刷新版本");
            await Call("undo",new{id,snapshot=key,onlyUnchanged=true});
            Check(ProjectStore.Revision(store.Snapshot(id))==hash && store.Sync(id,sync.Revision).Revision==hash,"助手原字节撤销");
        }
        const string deletes="""[{"kind":"card","id":"Arc"},{"kind":"relic","id":"Ancient1_Test"}]""";
        client.Answer=new("""{"reply":"删除两项","deleteItems":"""+deletes+"}",null);
        await Assistant("直接删除云环和弧光");
        Check(!client.Editable,"助手默认不挂载工作区");
        client.Answer=new("""{"reply":"替换","iconJobs":[{"kind":"relic","id":"Ancient1_Test","prompt":"云环"}],"deleteItems":[{"kind":"card","id":"Arc"}]}""",null);
        await Assistant("按上轮方案开始处理");
        Check(client.Images==1,"助手模型发起绘图");

        async Task<StudioTurn> Send(string mode,string text,string thread="")
        {
            var res=await Call("tasks/send",new{id,thread,revision=hash,mode,text,page="home",focus=(ItemRef?)null,selected=Array.Empty<ItemRef>()});
            await Wait();
            thread=res.GetProperty("thread").GetString()!;
            var state=await Call("tasks/state",new{id,thread});
            var turn=state.GetProperty("turns").Deserialize<StudioTurn[]>(Json)!.Last();
            Check(turn.AllowDelete && turn.State==(mode=="review"?"pending":"applied"),turn.Reply);
            JsonElement next;
            if(mode=="review")
            {
                Check(store.Sync(id,hash).Project==null,"预检之前误写入");
                var input=new{id,thread,turn=turn.Key,revision=hash};
                await Call("tasks/preapply",input);
                next=await Call("tasks/apply",input);
            }
            else next=await Call("tasks/result",new{id,thread,turn=turn.Key});
            var current=store.Load(id);
            var revision=next.GetProperty("revision").GetString();
            Check(revision==ProjectStore.Revision(store.Snapshot(id)) && revision!=hash &&
                Encode(next.GetProperty("project").Deserialize<Project>(Json))==Encode(current),"热刷新项目和磁盘不一致");
            if(text!="开始处理")Check(current.Items.Count==0,"多任务默认删除");
            else Check(current.Items.Single().Png!=p.Items[0].Png,"图片没有写回");
            await Call("tasks/undo",new{id,thread,turn=turn.Key,revision});
            Check(ProjectStore.Revision(store.Snapshot(id))==hash,"多任务原字节撤销");
            return turn;
        }
        client.Answer=new("""{"reply":"删除","edits":[{"kind":"card","id":"Arc","field":"$delete","value":"null"},{"kind":"relic","id":"Ancient1_Test","field":"$delete","value":"null"}]}""",null);
        var migrated=await Send("chat","怎么把这张牌改强一点？直接帮我改好");
        Check(migrated.Mode=="direct" && !client.Editable,"旧模式应迁移到普通编辑");
        await Send("review","预览删除两项");
        await Send("direct","直接删除两项");
        Check(!client.Editable,"普通任务不应挂载工具工作区");
        client.Answer=new("""{"reply":"处理","edits":[{"kind":"card","id":"Arc","field":"$delete","value":"null"}],"iconJobs":[{"kind":"relic","id":"Ancient1_Test","prompt":"霓虹云环"}]}""",null);
        await Send("direct","开始处理");
        Check(client.Images==2,"多任务模型发起绘图");
        var only=StudioPrompt.ReadAnswer("""{"reply":"仅绘图","iconJobs":[{"kind":"card","id":"Arc","prompt":"流光"}]}""");
        Check(only.Edits.Length==0 && only.IconJobs.Single().Id=="Arc","HTTP 仅绘图答复");

        // Explicit tools are scoped to this request; the retry must first drain the old job,
        // keep its input/selection, and use low with no file access or persistent effort change.
        client.HoldDeep=true;
        client.Answer=new("""{"reply":"完成"}""",null);
        const string text="核对一次弧光的费用";
        ItemRef[] selected=[new("card","Arc")];
        var slow=await Call("start",new{id,text,localTools=true,scopeMode="selected",selectedItems=selected});
        await client.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Check(client.Editable && client.Effort=="xhigh","助手显式工具入口");
        string taskId=slow.GetProperty("taskId").GetString()!;
        var fast=await Call("retryFast",new{id,taskId});
        await Wait();
        Check(client.Cancelled==1 && !client.Editable && client.Effort=="low" &&
            fast.GetProperty("taskId").GetString()!=taskId && store.Sync(id,hash).Project==null,"助手未正确停止并以低档重试");
        var messages=(await Call("chat",new{id})).GetProperty("chat").Deserialize<Chat>(Json)!.Messages;
        Check(messages[^2].Text==text && messages[^2].SelectedItems!.SequenceEqual(selected) &&
            !messages[^1].Failed && messages[^1].Effort=="low","助手重试未保留原请求");

        client.Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
        client.Answer=new("""{"reply":"完成","edits":[]}""",null);
        var task=await Call("tasks/send",new{id,thread="",mode="direct",project=p,text,localTools=true,
            page="overview",focus=selected[0],selected});
        await client.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Check(client.Editable && client.Effort=="xhigh","任务工具入口或方案档位被修改");
        string lane=task.GetProperty("thread").GetString()!;
        string turnKey=task.GetProperty("turn").GetString()!;
        var retry=await Call("tasks/retryFast",new{id,thread=lane,turn=turnKey,project=p});
        await Wait();
        var state=await Call("tasks/state",new{id,thread=lane});
        var turns=state.GetProperty("turns").Deserialize<StudioTurn[]>(Json)!;
        Check(client.Cancelled==2 && !client.Editable && client.Effort=="low" && settings.Current.ReasoningEffort=="xhigh" &&
            turns is [{State:"stopped",LocalTools:true},{State:"answered",LocalTools:false,Effort:"low"}] &&
            turns[1].Key==retry.GetProperty("turn").GetString() && turns[1].Text==text && turns[1].Selected.SequenceEqual(selected) &&
            turns[1].Focus==selected[0] && store.Sync(id,hash).Project==null,"任务重试范围、档位或磁盘状态异常");
        try {await Call("tasks/retryFast",new{id,thread=lane,turn=turnKey});}
        catch(InvalidOperationException){return;}
        throw new InvalidOperationException("错误地重复执行了过期重试请求");
    }

    static async Task ImageFiles(string dir)
    {
        string thread=Guid.NewGuid().ToString("D");
        string session=Directory.CreateDirectory(Path.Combine(dir,"generated_images",thread)).FullName;
        string path=Path.Combine(session,"exec-1.png");
        File.WriteAllBytes(path,Convert.FromBase64String(Artwork.Relic));
        // Derive the two synthetic start times from one persisted timestamp. exFAT rounds writes.
        var saved=File.GetLastWriteTimeUtc(path);
        Task<string> Read(int lagMs)=>CodexCli.ReadGeneratedPng(dir,thread,saved.AddMilliseconds(lagMs),CancellationToken.None);
        Check(await Read(1500)==Artwork.Relic,"生图文件时间精度或会话路径异常");
        try {await Read(3000);}
        catch(InvalidDataException){return;}
        throw new InvalidDataException("错误接受了旧会话图片");
    }

    public static async Task Run(TextWriter log)
    {
        string dir=Directory.CreateDirectory(Cache("checks","edit-"+Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var game=GameDecompiler.ForCheck();
            Files(dir,game);
            log.WriteLine("PASS optional workspace flags, default no-shell flags, profile-aware image route, JSON validation, media preservation, framework/ancient patches");
            await ImageFiles(dir);
            log.WriteLine("PASS CLI generated_images thread PNG: accept -1.5s timestamp, reject stale -3s");
            await Channels(dir,game);
            log.WriteLine("PASS both routers: default delete, old chat migration, question with edits, preview, simulated iconJobs, hot reload and byte-exact undo");
            log.WriteLine("PASS both routers: workspace tools, cancel and retry low, preserve selection, profile and original input, reject stale retry");
            var node=new ChildRunner(CancellationToken.None);
            foreach(string name in new[]{"events.js","app.js","live.js","marquee.js"})
                File.WriteAllBytes(Path.Combine(dir,name),Resource("web/"+name));
            File.WriteAllBytes(Path.Combine(dir,"interaction.js"),Resource("checks/marquee.js"));
            await node.Run("node.exe",dir,"--check","interaction.js");
            log.Write(await node.Run("node.exe",dir,"interaction.js",dir));
        }
        finally {Directory.Delete(dir,true);}
    }
}
