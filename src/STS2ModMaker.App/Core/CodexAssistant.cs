using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using static Maker.Core.Workspace;
namespace Maker.Core;

sealed record ChatMessage(string Role,string Text,List<Change>? Changes=null,ItemRef? FocusTarget=null,
    string? Snapshot=null,bool Built=false,int Repairs=0,bool Undone=false,bool Failed=false,
    long ElapsedMs=0,string? Effort=null,bool Local=false,string? Details=null,bool CanRetry=false,string ScopeMode="active",ItemRef[]? SelectedItems=null,string? AppliedHash=null,
    string? ProfileName=null,string? Model=null,string? TaskId=null,string? ProfileId=null,bool StrictSelection=false,string? BeforeHash=null,
    StudioEdit[]? AppliedEdits=null);
sealed class Chat
{
    [JsonPropertyName("session_id")] public string? SessionId {get;set;}
    public List<ChatMessage> Messages {get;init;}=[];
}
record AssistantProgress(string ProjectId,string TaskId,string Phase,string Activity,bool Running=true,
    bool Applied=false,string? Error=null,BuildResult? Build=null,string? Deployment=null,
    long Seconds=0,string? Effort=null,bool LocalTools=false,bool Local=false);

sealed class CodexAssistant
{
    readonly StudioTasks tasks;
    readonly ProjectStore store;
    readonly GameDecompiler game;
    readonly ModBuilder builder;
    readonly string folder,chats;
    readonly ICodexClient client;
    readonly CancellationToken closing;
    readonly Func<string,Project?,object?>? desktop;
    readonly Func<Project,bool,bool,CancellationToken,Task<QuickReplaceResult>>? install;
    readonly SemaphoreSlim replacements=new(1,1);
    readonly object gate=new();
    readonly HashSet<string> removing=new(StringComparer.OrdinalIgnoreCase);
    CancellationTokenSource? current;
    Task? execution;
    readonly Stopwatch elapsed=new();
    AssistantProgress? progress;
    volatile AiSettings config;
    (AiProfile Profile,CliStatus Status,DateTime Time)? lastCheck;

    public CodexAssistant(ProjectStore store,GameDecompiler game,ModBuilder builder,string folder,AiSettings settings,
        ICodexClient client,CancellationToken closing,Func<string,Project?,object?>? desktop,
        Func<Project,bool,bool,CancellationToken,Task<QuickReplaceResult>>? offlineInstall=null)
    {
        this.store=store;this.game=game;this.builder=builder;this.folder=folder;
        this.client=client;this.closing=closing;this.desktop=desktop;
        config=settings;
        install=desktop==null?offlineInstall:builder.QuickReplace;
        tasks=new StudioTasks(folder,store,game,Provider,closing,install==null?null:AutoReplace);
        chats=Directory.CreateDirectory(Path.Combine(folder,"codex_chats")).FullName;
        Write(Path.Combine(folder,"codex_schema.json"),CodexContract.Schema());
    }

    // Read the disk head *inside* the queue: a slower earlier AI turn must never
    // overwrite the package produced for a more recent manual save.
    internal async Task<(QuickReplaceResult Result,string Revision)> QuickReplace(string id,bool closeGame,bool launchGame,
        CancellationToken token,Project? editor=null,string? revision=null)
    {
        if(install==null)throw new InvalidOperationException("自检禁止部署");
        await replacements.WaitAsync(token);
        try
        {
            if(editor!=null)
            {
                if(editor.Id!=id)throw new ArgumentException("替换目标与工程 ID 不一致。");
                store.Save(editor,revision,game);
            }
            var (project,head)=store.ReadLatest(id);
            var result=await install(project,closeGame,launchGame,token);
            if(!result.Locked && desktop!=null)
                Write(Cache("quick-"+id+".json"),Encode(AncientPlay.Capture(project,result.Build)));
            return (result,head);
        }
        finally {replacements.Release();}
    }

    // Publication and installation are distinct commits. A locked DLL or compiler
    // error must not discard the recorded edits or their undo snapshot.
    async Task<(string Note,bool Locked)> AutoReplace(string id,CancellationToken token)
    {
        try
        {
            var (result,_)=await QuickReplace(id,false,false,token);
            return result.Locked?("\n⚡ "+result.Message,true):
                (FormattableString.Invariant($"\n⚡ 已自动编译并替换进游戏（{result.Milliseconds/1000.0:F1} 秒）"),false);
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested){return ("\n自动替换已取消。",false);}
        catch(Exception error){return ("\n自动替换未完成："+Summary(error),false);}
    }
    string History(string id)=>Path.Combine(chats,Id(id)+".json");
    Chat Read(string id)
    {
        string path=History(id);
        return File.Exists(path)?Decode<Chat>(File.ReadAllText(path)):new();
    }
    void Save(string id,Chat chat){lock(gate)Write(History(id),Encode(chat));}
    string Backup(string id,string taskId)=>Path.Combine(chats,Id(id),Guid.ParseExact(taskId,"N").ToString("N")+".json");
    public bool Busy {get {lock(gate)return progress?.Running==true;}}
    public bool RunningJobs=>Busy||tasks.RunningJobs;
    void EnsureIdle(){if(Busy)throw new InvalidOperationException("请等待当前造物任务完成，或先停止它。");}
    AssistantProgress? Progress=>progress?.Running==true?progress with{Seconds=elapsed.ElapsedMilliseconds/1000}:progress;
    void Phase(string phase)=>Phase(phase,null);
    void Phase(string phase,string? effort){lock(gate)progress=progress! with{Phase=phase,Activity="",Effort=effort??progress!.Effort};}
    void Activity(string text){lock(gate)progress=progress! with{Activity=text};}

    ICodexClient Provider(AiProfile profile)
    {
        if(profile.Cli)return client;
        if(desktop==null&&(!new Uri(profile.BaseUrl).IsLoopback||profile.ProxyUrl!=""))
            throw new InvalidOperationException("自检期间仅允许无代理的回环 API。");
        return new HttpProvider(profile);
    }

    void Persist(AiSettings next)
    {
        next.WriteFile(folder);
        config=next;
        lastCheck=null;
    }

    async Task<CliStatus> Check(AiProfile profile,bool refresh)
    {
        lock(gate)
            if(!refresh && lastCheck is {} c && c.Profile==profile && DateTime.UtcNow-c.Time<TimeSpan.FromMinutes(3))
                return c.Status;
        profile.Check(false);
        var settings=config.Runtime(profile);
        var status=await Provider(profile).Status(settings,closing);
        lock(gate)if(profile==config.Current)lastCheck=(profile,status,DateTime.UtcNow);
        return status;
    }

    // Deliberately separate from status/listing: only an explicit user action sends a prompt.
    async Task<AiProbe> TestReply(JsonElement body)
    {
        var timer=Stopwatch.StartNew();
        var draft=config.Draft(body);
        draft.Check();
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(closing);
        limit.CancelAfter(TimeSpan.FromSeconds(120));
        var settings=config.Runtime(draft) with {
            OutputSchema="""{"type":"object","properties":{"reply":{"type":"string"}},"required":["reply"],"additionalProperties":false}"""
        };
        try
        {
            var answer=await Provider(draft).Ask(settings,"Return only the JSON object {\"reply\":\"OK\"}. Do not use tools.",_=>{},limit.Token);
            using var json=JsonDocument.Parse(answer.Text);
            bool ok=json.RootElement.ValueKind==JsonValueKind.Object && json.RootElement.TryGetProperty("reply",out var field)
                && field.ValueKind==JsonValueKind.String && field.ValueEquals("OK");
            return new(ok,timer.ElapsedMilliseconds,ok?"文字实测通过":"格式不匹配",ok?"收到 OK · 未测试生图":"模型有响应，但没有返回指定的 JSON。");
        }
        catch(JsonException){return new(false,timer.ElapsedMilliseconds,"格式不匹配","模型有响应，但没有返回指定的 JSON。");}
        catch(OperationCanceledException) when(!closing.IsCancellationRequested)
        {return new(false,timer.ElapsedMilliseconds,"文字测试超时","等待超过 120 秒，请检查网络或降低思考强度。");}
        catch(Exception e) when(e is ArgumentException or TimeoutException or InvalidOperationException or InvalidDataException)
        {return new(false,timer.ElapsedMilliseconds,"文字实测失败",Summary(e));}
    }

    async Task<AiProbe> Probe(JsonElement body)
    {
        var timer=Stopwatch.StartNew();
        try
        {
            var draft=config.Draft(body);
            var status=await Check(draft,true);
            if(draft.Cli && status.Ready && client is CodexCli cli)
            {
                var settings=config.Runtime(draft);
                status=CodexCli.CheckSelection(settings,await cli.Catalog(settings,closing));
            }
            return new(status.Ready,timer.ElapsedMilliseconds,status.Ready?"检查通过":"检查未通过",status.Label);
        }
        catch(Exception e) when(e is ArgumentException or TimeoutException or InvalidDataException or InvalidOperationException)
        {return new(false,timer.ElapsedMilliseconds,"连接失败",e.Message);}
        catch(System.ComponentModel.Win32Exception)
        {return new(false,timer.ElapsedMilliseconds,"连接失败","无法启动 Codex，请检查路径。");}
    }

    internal static IconJob Images(IconPlan plan,ICodexClient provider,CodexSettings settings)
    {
        if(provider is not IIconGenerator generator)
            throw new ArgumentException("当前方案不支持图片生成，请选择本机 Codex 或配置图像模型。");
        return new(plan,generator,settings);
    }

    public async Task<object> Route(string route,JsonElement body)
    {
        string Get(string key)=>body.GetProperty(key).GetString()!;
        if(route=="visionTarget")
        {
            var destination=ImageReview.Destination(config.Current);
            return new{destination,ticket=Encode(destination)};
        }
        bool Flag(string key)=>body.TryGetProperty(key,out var f)&&f.GetBoolean();
        if(route=="clear" || route.StartsWith("tasks/",StringComparison.Ordinal))
        {
            var snapshot=config;
            string id=Id(Get("id"));
            if(route is "clear" or "tasks/clearAll")
            {
                var empty=await RemoveHistory(id,null,()=>tasks.Route("clearAll",body,snapshot.Runtime(snapshot.Current),snapshot.Current));
                return route=="clear"?empty:new{thread=""};
            }
            lock(gate)
                if(removing.Contains(id) && route!="tasks/state")throw new InvalidOperationException("该工程正在清理对话。");
            if(route=="tasks/send" && body.TryGetProperty("vision",out var visual) && visual.ValueKind==JsonValueKind.Object)
            {
                var active=snapshot.Current;
                active.Check();
                var attachment=ImageReview.Read(body,active,Provider(active));
                var settings=snapshot.Runtime(active) with {InputImages=[attachment.Png]};
                return await tasks.Route("send",body,settings,active);
            }
            if(route=="tasks/ancient")
            {
                lock(gate)return Read(id).Messages.LastOrDefault(m=>m.Role=="user" && AncientPlan.IsList(m.Text))?.Text??"";
            }
            return await tasks.Route(route[6..],body,snapshot.Runtime(snapshot.Current),snapshot.Current);
        }
        switch(route)
        {
            case "providers":return config.View();
            case "options":return config.Runtime(config.Current);
            case "status":
                var active=config.Current;
                var state=await Check(active,Flag("refresh"));
                return new{settings=config.Runtime(active),connection=state,offlineTest=desktop==null};
            case "probe":return await Probe(body);
            case "testReply":return await TestReply(body);
            case "models":
            {
                var draft=config.Draft(body);
                draft.Check(false);
                if(draft.Cli)
                {
                    if(client is not CodexCli cli)throw new InvalidOperationException("模拟环境没有本机模型目录。");
                    return (await cli.Catalog(config.Runtime(draft),closing)).Select(c=>c.Id).ToArray();
                }
                return await ((HttpProvider)Provider(draft)).Models(closing);
            }
            case "saveProfile":
            case "activate":
            case "removeProfile":
            case "preference":
                lock(gate)
                {
                    EnsureIdle();
                    var next=config;
                    if(route=="saveProfile")
                        next=config.Save(config.Draft(body),body.TryGetProperty("globals",out var prefs)?
                            prefs.Deserialize<AiPreferences>(Json)!:AiPreferences.From(config.Runtime(config.Current)));
                    if(route=="activate")next=config with{ActiveProfileId=config.Find(Get("id")).Id};
                    if(route=="removeProfile")next=config.Remove(Get("id"));
                    if(route=="preference")
                    {
                        var item=config.Current;
                        if(Get("id")!=item.Id)throw new InvalidOperationException("激活方案已改变，请刷新。");
                        if(body.TryGetProperty("reasoningEffort",out var tier))item=item with{ReasoningEffort=tier.GetString()!};
                        var flags=AiPreferences.From(config.Runtime(item));
                        if(body.TryGetProperty("preferGpt",out var prefer))flags=flags with{PreferGpt=prefer.GetBoolean()};
                        if(body.TryGetProperty("autoDeploy",out var deploy))
                        {
                            bool enabled=deploy.GetBoolean();
                            next=config with{AutoDeploy=enabled,AutoBuild=enabled||config.AutoBuild};
                        }
                        else next=config.Save(item,flags);
                    }
                    Persist(next);
                    return next.View();
                }
            case "settings":
                lock(gate)
                {
                    EnsureIdle();
                    var settings=body.GetProperty("settings").Deserialize<CodexSettings>(Json)!;
                    settings.Save(folder);
                    Persist(config.Save(AiProfile.Default(settings),AiPreferences.From(settings)));
                    return settings;
                }
            case "chat":
                lock(gate)
                {
                    var id=Id(Get("id"));
                    return new{chat=Read(id),progress=progress?.ProjectId==id?Progress:null};
                }
            case "deleteMessage":return await RemoveHistory(Id(Get("id")),body.GetProperty("index").GetInt32());
            case "start":
                ItemRef? target=body.TryGetProperty("active",out var el)?el.Deserialize<ItemRef>(Json):null;
                var selected=body.TryGetProperty("selectedItems",out var list)?list.Deserialize<ItemRef[]>(Json)!:[];
                string mode=body.TryGetProperty("scopeMode",out var scope)?scope.GetString()!:selected.Length>0?"selected":"active";
                return Start(Id(Get("id")),Get("text").Trim(),target,
                    body.TryGetProperty("retryEffort",out var effort)?effort.GetString():null,mode,selected,
                    body.TryGetProperty("gptAutonomy",out var gpt)?gpt.GetBoolean():null,
                    Flag("localTools"),Flag("strictSelection"));
            case "retryFast":return await RetryFast(Id(Get("id")),Get("taskId"));
            case "poll":
                lock(gate)return Current(Get("taskId"));
            case "stop":
                lock(gate)
                {
                    var job=Current(Get("taskId"));
                    if(job.Running && !job.Applied)current!.Cancel();
                    return job;
                }
            case "undo":return Undo(Id(Get("id")),Get("snapshot"));
            case "png":
                var bytes=Convert.FromBase64String(Get("png"));
                PckArchive.Texture(bytes);
                return new{size=bytes.Length};
            default:throw new ArgumentException("未知助手操作");
        }
    }

    async Task<Chat> RemoveHistory(string id,int? index,Func<Task>? clearTasks=null)
    {
        bool SameProject()=>StringComparer.OrdinalIgnoreCase.Equals(progress?.ProjectId,id);
        string path=History(id),dir=Path.Combine(chats,id);
        StudioTasks.CheckHistoryDirectory(dir);
        lock(gate)
            if(!removing.Add(id))throw new InvalidOperationException("该工程正在清理对话。");
        try
        {
            Task? running=null;
            string? stopped=null;
            lock(gate)
            {
                if(index is int n && (n<0 || n>=Read(id).Messages.Count))
                    throw new ArgumentException("消息不存在，请刷新。");
                if(SameProject() && progress!.Running)
                {
                    stopped=progress.TaskId;
                    running=execution;
                    current!.Cancel();
                }
            }
            if(clearTasks!=null)await Task.WhenAll(running??Task.CompletedTask,clearTasks());
            else if(running!=null)await running;
            lock(gate)
            {
                var chat=new Chat();
                if(index is int n)
                {
                    chat=Read(id);
                    var message=chat.Messages[n];
                    if(message.Snapshot is {} key)
                    {
                        string snapshot=Backup(id,key);
                        File.Delete(snapshot);
                    }
                    // Deleting a running request should not leave its own cancellation bubble.
                    if(stopped!=null && n+2==chat.Messages.Count && chat.Messages[^1].TaskId==stopped)
                        chat.Messages.RemoveAt(n+1);
                    chat.Messages.RemoveAt(n);
                    chat.SessionId=null;
                }
                else
                {
                    if(Directory.Exists(dir))
                    {
                        foreach(string file in Directory.EnumerateFiles(dir))
                            if(Path.GetExtension(file) is ".json" or ".tmp")File.Delete(file);
                        if(!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir);
                    }
                }
                if(chat.Messages.Count==0)
                {
                    File.Delete(path);
                    File.Delete(path+".tmp");
                }
                else Save(id,chat);
                if(SameProject())progress=null;
                return chat;
            }
        }
        finally {lock(gate)removing.Remove(id);}
    }

    AssistantProgress Current(string taskId)=>Progress is {} job && job.TaskId==taskId?job:throw new ArgumentException("任务不存在，请重新打开助手");
    async Task<AssistantProgress> RetryFast(string id,string taskId)
    {
        Task? running=null;
        lock(gate)
        {
            if(progress is {Running:true} job)
            {
                if(job.ProjectId!=id || job.TaskId!=taskId || job.Applied || job.Local)
                    throw new InvalidOperationException("任务已写入或当前任务已切换。");
                running=execution;
                current!.Cancel();
            }
        }
        // Cancellation must finish before opening the old request. The final commit runs under gate.
        if(running!=null)await running;
        lock(gate)
        {
            closing.ThrowIfCancellationRequested();
            EnsureIdle();
            var messages=Read(id).Messages;
            if(messages.Count<2 || messages[^1] is not {Failed:true} failure || failure.TaskId!=taskId ||
               messages[^2] is not {Role:"user"} prior || prior.TaskId!=taskId)
                throw new InvalidOperationException("任务已完成或已有新请求，不重复执行。");
            if(failure.ProfileId!=config.Current.Id)throw new InvalidOperationException("接口方案已变更，请取回原文后重新发送。");
            return Start(id,prior.Text,prior.FocusTarget,"low",prior.ScopeMode,prior.SelectedItems??[],true,false,prior.StrictSelection);
        }
    }

    AssistantProgress Start(string id,string request,ItemRef? active,string? retryEffort,
        string mode,ItemRef[] selected,bool? autonomy,bool localTools,bool strictSelection=false)
    {
        if(request.Length is <1 or >16000)throw new ArgumentException("请描述需求（1–16000 字符）");
        lock(gate)
        {
            if(removing.Contains(id))throw new InvalidOperationException("该工程正在清理对话。");
            EnsureIdle();
            elapsed.Restart();
            var profile=config.Current;
            var settings=config.Runtime(profile);
            localTools=profile.Cli && (localTools || StudioTasks.ToolRequest(request));
            if(retryEffort!=null)settings=settings with {ReasoningEffort=retryEffort};
            if(autonomy!=null)settings=settings with{GptAutonomy=autonomy.Value};
            if(!CodexSettings.Efforts.Contains(settings.ReasoningEffort))throw new ArgumentException("思考档位无效。");
            var (p,baseline)=store.ReadLatest(id);
            var keys=p.Items.Select(i=>new ItemRef(i.Kind,i.Id)).Concat(p.Powers.Select(v=>new ItemRef("power",v.Id))).ToHashSet();
            if(mode=="selected")keys.UnionWith(GameDecompiler.VisibleTemplates(p).Select(t=>new ItemRef("template",t.Id)));
            HashSet<ItemRef>? targets=mode switch {
                "active" when selected.Length==0 => null,
                "selected" when selected.Length>0 && keys.IsSupersetOf(selected) => selected.ToHashSet(),
                "all" => keys,
                _=>throw new ArgumentException("选择范围无效，请重新勾选工程条目。")
            };
            if(targets!=null)active=null;
            var chat=Read(id);
            // A failed attempt is not a new subject for a follow-up like “开始直接修改”.
            int context=chat.Messages.Count;
            while(context>=2 && chat.Messages[context-1].Failed && chat.Messages[context-2].Text==request)context-=2;
            var icons=RelicIcons.Plan(p,request,active,mode=="selected"?selected:[],mode=="all",profile,
                chat.Messages.Take(context).Where(m=>m.Role=="user").Select(m=>RelicIcons.Context(m.Text,m.SelectedItems)));
            string? trade=icons==null && mode!="selected"?TradeEvent.TryCreate(p,request):null;
            localTools=localTools && icons==null && trade==null;
            if(trade==null)profile.Check();
            var taskId=Guid.NewGuid().ToString("N");
            chat.Messages.Add(new("user",request,FocusTarget:active,ScopeMode:mode,SelectedItems:mode=="selected"?selected:null,StrictSelection:strictSelection,TaskId:taskId));
            Save(id,chat);
            var cts=CancellationTokenSource.CreateLinkedTokenSource(closing);
            current=cts;
            progress=new(id,taskId,"正在解析需求…","",Effort:settings.ReasoningEffort,LocalTools:localTools,Local:trade!=null);
            execution=Task.Run(()=>Run(p,baseline,chat,settings,profile,active,mode,targets,request,cts,localTools,trade,icons,strictSelection && mode=="selected"));
            return progress;
        }
    }

    async Task Run(Project p,string baseline,Chat chat,CodexSettings settings,AiProfile profile,ItemRef? active,string mode,HashSet<ItemRef>? targets,string request,
        CancellationTokenSource cts,bool localTools,string? trade,IconPlan? icons,bool strict)
    {
        var token=cts.Token;
        string id=p.Id;
        int fixes=0;
        BuildResult? build=null;
        var repairs=new StringBuilder();
        string? failure=null;
        bool committed=false,local=false;
        string effort=settings.ReasoningEffort;
        ChatMessage Stamp(ChatMessage m)=>m with {ElapsedMs=elapsed.ElapsedMilliseconds,Effort=local?null:effort,Local=local,ProfileName=local?"本地快模":profile.Name,Model=local?null:settings.Model};
        try
        {
            token.ThrowIfCancellationRequested();
            // A complete local event must not read API credentials, including on a compiler error.
            var provider=new Lazy<ICodexClient>(()=>Provider(profile));
            PatchResult result;
            const bool allowDelete=true;
            var motion=icons!=null?null:SceneDesign.Copy(p,request,mode=="selected"?targets!.ToArray():[])??SceneDesign.Motion(p,request,active,mode=="selected"?targets!.ToArray():[]);
            if(motion!=null)
            {
                local=true;
                var next=StudioPatch.Apply(p,p,motion.Edits,false);
                var changes=StudioPatch.Diff(p,next).Select(e=>new Change(e.Kind,e.Id,e.Kind=="ancient"?"第"+e.Id+"章":e.Id,"修改",e.Field)).ToList();
                result=new(next,motion.Reply,changes,new(motion.Edits[0].Kind,motion.Edits[0].Id));
            }
            else if(icons!=null)
            {
                var answer=await Images(icons,provider.Value,settings).Generate(Phase,token);
                token.ThrowIfCancellationRequested();
                answer=SceneDesign.Finish(p,answer,request,active,mode=="selected"?targets!.ToArray():[]);
                result=icons.Result(p,answer);
            }
            else
            {
                bool simple=!settings.GptAutonomy && targets==null && effort=="low" && !CodexPrompt.RequiresJudgment(request);
                string? text=trade??(simple?QuickCreation.TryCreate(p,request):null);
                StudioEdit[]? fileEdits=null;
                local=text!=null;
                if(local)lock(gate)progress=progress! with{Local=true};
                if(!local)
                {
                    // The panel checks login in parallel. Never stall a request behind a second probe.
                    lock(gate)
                        if(profile.Cli && lastCheck is {} c && c.Profile==profile && DateTime.UtcNow-c.Time<TimeSpan.FromMinutes(3) && !c.Status.Ready)
                            throw new InvalidOperationException(c.Status.Label);
                    Phase(targets==null?profile.Name+" 正在生成结构化变更…":$"{profile.Name} 正在分析 {targets.Count} 项的条件与联动…");
                    HashSet<string> fields=[];
                    string prompt=CodexPrompt.Compose(game,p,active,chat,request,allowDelete,targets:targets,scopeMode:strict?"strict":mode,http:!profile.Cli,outputKinds:fields);
                    settings=settings with {OutputSchema=CodexContract.Schema(fields),EditProject=localTools?p:null};
                    var response=await provider.Value.Ask(settings,prompt,Activity,token);
                    chat.SessionId=response.SessionId;
                    text=response.Text;
                    fileEdits=response.FileEdits;
                }
                token.ThrowIfCancellationRequested();
                Phase("正在校验条目和图像变更…");
                try {result=CodexContract.Apply(p,text!,game,allowDelete,selected:strict?targets:null,request:request,fileEdits:fileEdits);}
                catch(InvalidDataException ex) when(!local&&settings.AutoBuild&&settings.AutoFixRounds>0&&(ex.Message.Contains("升级后费用与增量矛盾")||ex.Message.Contains("跳转目标不存在")||ex.Message.Contains("缺少开场剧情")))
                {
                    fixes++;
                    if(effort=="low")effort="medium";
                    Phase("正在纠正费用或事件分支…",effort);
                    string retry=CodexPrompt.Compose(game,p,active,chat,request,allowDelete,targets:targets,scopeMode:strict?"strict":mode,http:!profile.Cli)
                        +"\n上次答复未应用："+ex.Message+"。请重新按原始指令返回整批变更；费用用 cost 和 upgradedCost 明确目标，costUp 留空；事件 next 为从 0 开始的有效页码或 -1。";
                    var response=await provider.Value.Ask(settings with {ReasoningEffort=effort},retry,Activity,token);
                    result=CodexContract.Apply(p,response.Text,game,allowDelete,selected:strict?targets:null,request:request,fileEdits:response.FileEdits);
                }
            }
            if(result.IconJobs.Length!=0)
            {
                var plan=RelicIcons.FromJobs(result.Project,result.IconJobs,strict?targets!.ToArray():[],profile);
                var answer=await Images(plan,provider.Value,settings).Generate(Phase,token);
                token.ThrowIfCancellationRequested();
                var art=plan.Result(result.Project,answer);
                foreach(var change in art.Changes)
                {
                    int index=result.Changes.FindIndex(c=>c.Kind==change.Kind && c.Id==change.Id);
                    if(index<0)result.Changes.Add(change);
                    else result.Changes[index]=result.Changes[index] with{Summary=result.Changes[index].Summary+" · "+change.Summary};
                }
                result=result with{Project=art.Project,Reply=result.Reply+" "+art.Reply,Focus=result.Focus??art.Focus};
            }
            var candidate=result.Project;
            if(result.Changes.Count==0)
            {
                chat.Messages.Add(Stamp(new("assistant",result.Reply,[],result.Focus)));
                Save(id,chat);
                return;
            }
            var scope=result.Changes.Where(c=>c.Action!="删除"&&c.Kind!="settings").Select(c=>new ItemRef(c.Kind,c.Id)).ToHashSet();
            if(settings.AutoBuild)
            while(true)
            {
                token.ThrowIfCancellationRequested();
                var generated=new ModCodeGenerator(game,candidate).Generate(false);
                if(!ModBuilder.NeedsCompile(game,p,generated))break;
                Phase(fixes==0?"正在隔离编译 DLL · 不打包素材":$"正在重新编译（第 {fixes} 轮）…");
                try
                {
                    build=await builder.Build(candidate,true,token,compileOnly:true,generated:generated);
                    if(repairs.Length>0)build=build with {Log=repairs.ToString()+build.Log};
                    break;
                }
                catch(InvalidOperationException e) when(motion==null && icons==null && trade==null && fixes<settings.AutoFixRounds && scope.Count>0 && e.Message.StartsWith("dotnet.exe exit="))
                {
                    var failed=CodexPrompt.FailedItems(id,e.Message,scope);
                    if(failed.Count==0)throw;
                    var diagnostics=CodexPrompt.Diagnostics(game,e.Message,new ModCodeGenerator(game,candidate).Generate(false));
                    if(diagnostics.Length==0)throw;
                    fixes++;
                    repairs.AppendLine($"第 {fixes} 轮修复前的诊断：").AppendLine(diagnostics);
                    if(effort=="low")effort="medium";
                    Phase($"按本机签名修复（第 {fixes} 轮 · {effort}）…",effort);
                    HashSet<string> correctionKinds=[];
                    string repair=CodexPrompt.Compose(game,candidate,null,chat,targets==null?request:"只修复定位到的条目，保留已实现的玩法。",false,failed,diagnostics,http:!profile.Cli,outputKinds:correctionKinds);
                    var correction=await provider.Value.Ask(settings with {ReasoningEffort=effort,OutputSchema=CodexContract.Schema(correctionKinds),EditProject=localTools || profile.Cli && fixes>=2?candidate:null},repair,Activity,token);
                    chat.SessionId=correction.SessionId;
                    token.ThrowIfCancellationRequested();
                    var patch=CodexContract.Apply(candidate,correction.Text,game,false,failed,fileEdits:correction.FileEdits);
                    if(patch.Changes.Count==0)throw new InvalidOperationException("未返回有效修复。\n"+diagnostics);
                    foreach(var fixedItem in patch.Changes)
                    {
                        int index=result.Changes.FindIndex(c=>c.Kind==fixedItem.Kind&&c.Id==fixedItem.Id);
                        var change=result.Changes[index];
                        result.Changes[index]=change with {Name=fixedItem.Name,Summary=change.Summary+" · 已自愈"};
                    }
                    candidate=patch.Project;
                }
            }
            result=result with{Reply=MechanicNote.Report(p,candidate,request,result.Reply,build!=null)};
            var key=progress!.TaskId;
            var file=Backup(id,key);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            async Task Verify(Project merged)
            {
                var generated=new ModCodeGenerator(game,merged).Generate(false);
                if(ModBuilder.NeedsCompile(game,candidate,generated))
                    build=await builder.Build(merged,true,token,compileOnly:true,generated:generated);
            }
            var saved=await store.PublishRebased(p,baseline,candidate,StudioPatch.Diff(p,candidate),file,token,
                settings.AutoBuild?Verify:null);
            committed=true;
            if(install!=null && StudioTasks.WantsReplacement(request,settings.AutoDeploy))
            {
                Phase("正在编译并替换进游戏");
                var (note,_)=await AutoReplace(id,token);
                result=result with{Reply=result.Reply+note};
            }
            lock(gate)
            {
                progress=progress with{Applied=true,Build=build,Phase="变更已保存",Activity=""};
                chat.Messages.Add(Stamp(new("assistant",result.Reply,result.Changes,result.Focus,key,build!=null,fixes,
                    AppliedHash:saved.After,BeforeHash:saved.Before,AppliedEdits:StudioTasks.Summaries(saved.Changes))));
                Save(id,chat);
            }
        }
        catch(Exception ex)
        {
            string details=repairs.ToString()+ex.Message;
            bool login=profile.Cli && ex.Message.Contains("codex login",StringComparison.OrdinalIgnoreCase);
            if(login)lock(gate)lastCheck=null;
            failure=token.IsCancellationRequested?"任务已停止":(committed?"工程已保存，后续操作未完成：":"未更改工程：")+Summary(ex);
            if(!closing.IsCancellationRequested)
            {
                chat.Messages.Add(Stamp(new("assistant",failure,Repairs:fixes,Failed:true,
                    Details:token.IsCancellationRequested?null:details[..Math.Min(details.Length,24000)],
                    CanRetry:!committed&&!token.IsCancellationRequested&&!login,TaskId:committed?null:progress!.TaskId,ProfileId:profile.Id)));
                Save(id,chat);
            }
        }
        finally
        {
            lock(gate)
            {
                elapsed.Stop();
                progress=progress! with {Running=false,Applied=committed,Build=build,Error=failure,Activity="",Seconds=elapsed.ElapsedMilliseconds/1000,
                    Phase=failure!=null?"任务未完成":!committed?"答复完成":build==null?"已写入，请手动构建":"完成！可换图或部署"};
                current=null;
                execution=null;
                cts.Dispose();
            }
        }
    }

    static string Summary(Exception e)
    {
        string message=e.Message;
        if(message.StartsWith("Codex 工具错误：",StringComparison.Ordinal))return message;
        if(message.Contains("codex login",StringComparison.OrdinalIgnoreCase))return CodexCli.LoginHint;
        if(message.Contains("CS0115:"))return "能力或模型的触发方法与本机游戏版本不匹配（CS0115）。";
        if(message.Contains("CS0117:")||message.Contains("CS1061:"))return "生成的代码引用了游戏中不存在的成员。";
        if(message.Contains("CS1501:")||message.Contains("CS7036:")||message.Contains("CS1503:"))return "生成的代码调用游戏方法时参数不匹配。";
        if(message.Contains("dotnet.exe exit="))return "生成的 C# 未通过编译，请查看诊断或提升档位重试。";
        if(e is JsonException)return "返回内容不是完整的工程变更，请重试。";
        if(message.StartsWith("Codex 未返回结果"))return "Codex 未完成响应，请检查网络、账号和所选模型。";
        if(message.Length<=130&&!message.Contains('\n')&&message.Any(c=>c is >= '一' and <= '鿿'))return message;
        return "生成未完成，请展开技术诊断了解原因。";
    }

    Chat Undo(string id,string snapshot)
    {
        lock(gate)
        {
            if(removing.Contains(id))throw new InvalidOperationException("该工程正在清理对话。");
            EnsureIdle();
            var chat=Read(id);
            int pos=chat.Messages.FindIndex(m=>m.Snapshot==snapshot&&!m.Undone&&m.Role=="assistant");
            if(pos<0)throw new InvalidOperationException("撤销记录不存在或已失效");
            string file=Backup(id,snapshot);
            var message=chat.Messages[pos];
            if(message.BeforeHash==null || message.AppliedHash==null ||
               !store.TryRestore(id,message.AppliedHash,file,message.BeforeHash,closing))
                store.UndoLegacy(id,file,message,closing);
            chat.Messages[pos]=message with{Undone=true};
            chat.SessionId=null;
            chat.Messages.Add(new("assistant","已撤销该轮变更。导出物和已部署文件不随撤销改变，请重新构建。"));
            Save(id,chat);
            progress=null;
            return chat;
        }
    }
}
