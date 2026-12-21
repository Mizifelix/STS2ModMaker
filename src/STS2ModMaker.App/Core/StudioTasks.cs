using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using static Maker.Core.Workspace;
namespace Maker.Core;

sealed record StudioTurn(string Key,string Text,string Mode,string Page,ItemRef? Focus,ItemRef[] Selected,
    bool AllowDelete,string Model,string State,string Reply,StudioEdit[] Edits,bool Built=false,int Repairs=0,long Ms=0,string Reference="",long? Tokens=null,bool Local=false,
    string? Effort=null,bool LocalTools=false,string? ProfileId=null,bool HadPhoto=false,
    bool StrictSelection=false,int ImageCount=0,string? BeforeRevision=null,string? AfterRevision=null,bool AutoBuild=false,
    bool Locked=false);

sealed class StudioTasks(string folder,ProjectStore store,GameDecompiler game,Func<AiProfile,ICodexClient> provider,CancellationToken closing,
    Func<string,CancellationToken,Task<(string Note,bool Locked)>>? replace=null)
{
    const int Limit=4;
    readonly object gate=new();
    readonly Dictionary<string,List<StudioTurn>> open=new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> removing=new(StringComparer.OrdinalIgnoreCase);
    sealed class Job(string key,CancellationTokenSource stop)
    {
        public readonly string Key=key;
        public readonly CancellationTokenSource Stop=stop;
        public string Phase="排队中";
        public readonly Stopwatch Elapsed=Stopwatch.StartNew();
        public Task Execution=null!;
    }
    readonly Dictionary<string,Job> jobs=new(StringComparer.OrdinalIgnoreCase);
    public bool RunningJobs {get {lock(gate)return jobs.Count!=0;}}
    readonly SemaphoreSlim slots=new(Limit);
    // Each compiler has a separate generated/, obj/ and dist/. No lane can publish to the game.
    readonly SemaphoreSlim compile=new(Limit);
    readonly ModBuilder[] checkers=Enumerable.Range(0,Limit).Select(n=>
        new ModBuilder(game,new ChildRunner(closing),Cache("checks","lane"+(n+1)))).ToArray();
    readonly bool[] occupied=new bool[Limit];
    readonly Dictionary<string,string> checkedBase=new(StringComparer.OrdinalIgnoreCase);
    static string Key(string value)=>Guid.ParseExact(value,"N").ToString("N");
    internal static void CheckHistoryDirectory(string path)
    {
        foreach(string dir in new[]{Path.GetDirectoryName(path)!,path})
            if(Directory.Exists(dir) && (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)
                throw new InvalidOperationException("对话目录不能是链接。");
    }
    string Home(string id)=>Path.Combine(folder,"studio_tasks",Id(id));
    string FileFor(string id,string thread)=>Path.Combine(Home(id),Key(thread)+".json");
    string Snapshot(string id,string turn,string stage)=>Path.Combine(Home(id),Key(turn)+"."+stage);
    Project Read(string id,string turn,string stage)=>ProjectStore.FromSnapshot(File.ReadAllBytes(Snapshot(id,turn,stage)));
    void Save(string id,string thread,List<StudioTurn> turns)=>Write(FileFor(id,thread),Encode(turns));

    internal static StudioEdit[] Summaries(StudioEdit[] edits)=>edits.Select(e=>new StudioEdit(e.Kind,e.Id,e.Field,e.Value)).ToArray();

    static StudioTurn Active(StudioTurn turn)=>turn with{AllowDelete=true,Mode=turn.Mode=="chat"?"direct":turn.Mode};

    static StudioTurn Applied(StudioTurn turn,ProjectStore.Publication saved)=>turn with{
        State="applied",BeforeRevision=saved.Before,AfterRevision=saved.After,Edits=Summaries(saved.Changes)
    };

    List<StudioTurn> Get(string id,string thread)
    {
        string path=FileFor(id,thread);
        if(open.TryGetValue(path,out var turns))return turns;
        turns=Decode<List<StudioTurn>>(File.ReadAllText(path)).Select(Active).ToList();
        if(turns[^1].State=="running")
        {
            turns[^1]=turns[^1] with{State="stopped",Reply="上次运行中断，未自动写入。可重新发送。"};
            Save(id,thread,turns);
        }
        return open[path]=turns;
    }

    object State(string id,string thread,CodexSettings settings,AiProfile profile)
    {
        var directory=new DirectoryInfo(Home(id));
        var files=directory.Exists?directory.EnumerateFiles("*.json"):Enumerable.Empty<FileInfo>();
        var list=files.OrderByDescending(f=>f.LastWriteTimeUtc).Select(f=>{
            var key=Path.GetFileNameWithoutExtension(f.Name);
            var history=Get(id,key);
            var last=history[^1];
            var title=history[0].Text;
            var job=jobs.GetValueOrDefault(f.FullName);
            return new{thread=key,title=title[..Math.Min(45,title.Length)],last.Key,last.State,last.Mode,last.Effort,last.LocalTools,last.Local,last.ProfileId,last.HadPhoto,last.AfterRevision,
                phase=job?.Phase,seconds=job?.Elapsed.ElapsedMilliseconds/1000};
        }).ToArray();
        StudioTurn[] turns=thread=="" || !list.Any(row=>row.thread==thread)?[]:Get(id,thread).ToArray();
        return new{list,turns,profile.Cli,profile.Protocol,profileId=profile.Id,profileName=profile.Name,settings.Model,settings.ReasoningEffort,settings.AutoBuild,settings.AutoDeploy,
            limit=Limit,running=list.Count(t=>t.State=="running" && t.phase!="排队中"),queued=list.Count(t=>t.phase=="排队中")};
    }

    public async Task<object> Route(string route,JsonElement body,CodexSettings settings,AiProfile profile)
    {
        string Field(string key)=>body.GetProperty(key).GetString()!;
        string id=Id(Field("id"));
        if(route=="clearAll")return await Remove(id,"",null);
        string thread=Field("thread");
        if(thread!="")thread=Key(thread);
        if(route is "delete" or "deleteTurn")
            return await Remove(id,Key(thread),route=="deleteTurn"?Key(Field("turnKey")):null);
        if(route is "retryFast" or "retry")return await Retry(id,thread,Key(Field("turn")),body,settings,profile,route=="retryFast");
        if(route is "apply" or "undo" or "preapply" or "preundo")
            return await Commit(id,thread,Key(Field("turn")),route is "undo" or "preundo",body,route.StartsWith("pre"),settings.AutoDeploy);
        lock(gate)
        {
            if(route=="state")return State(id,thread,settings,profile);
            if(route=="send")return Send(id,thread,body,settings,profile);
            var history=Get(id,thread);
            string key=Key(Field("turn"));
            if(route=="result")
            {
                var done=history.Single(t=>t.Key==key);
                if(done.State!="applied" || done.AfterRevision==null)throw new InvalidOperationException("该轮尚未写入或已撤销。");
                return store.Result(id);
            }
            if(route=="iconPreview")
            {
                var turn=history.Single(t=>t.Key==key);
                if(turn.State is not ("pending" or "applied" or "undone"))return Array.Empty<object>();
                Project candidate;
                if(turn.AfterRevision!=null)
                {
                    if(turn.State=="undone")return Array.Empty<object>();
                    var current=store.ReadVersion(id,null);
                    if(current.Revision!=turn.AfterRevision)return Array.Empty<object>();
                    candidate=current.Project;
                }
                else candidate=Read(id,key,turn.State=="pending"?"candidate":"after");
                var previews=new List<object>();
                for(int n=0;n<turn.Edits.Length;n++)
                {
                    var e=turn.Edits[n];
                    if(e.Field.StartsWith("ancientScenes."))
                    {
                        var parts=e.Field.Split('.');
                        var scene=candidate.AncientScenes.Single(s=>s.Act==StudioPatch.Act(parts[1]));
                        string layer=parts[2] switch{"portrait"=>scene.Portrait,"background"=>scene.Background,
                            "avatar"=>scene.Avatar,"dialogueBox"=>scene.DialogueBox,_=>""};
                        if(layer!="")previews.Add(new{name=$"第{scene.Act}章 · {parts[2]}",png=layer});
                    }
                    else if((e.Field is "png" or "$add" || e.Field.StartsWith("motion.")) &&
                        candidate.Items.SingleOrDefault(i=>i.Kind==e.Kind&&i.Id==e.Id) is {} item)
                    {
                        string png=e.Field.StartsWith("motion.images.")?item.Motion!.Images[e.Field.Split('.')[2]]:
                            e.Field.StartsWith("motion.frames.")?item.Motion!.Frames[e.Field.Split('.')[2]][0]:item.Png;
                        if(png!="")previews.Add(new{name=item.Zh,png});
                    }
                }
                return previews;
            }
            var last=history[^1];
            if(last.Key!=key)throw new InvalidOperationException("该任务已更新，请刷新。");
            if(route=="stop" && jobs.TryGetValue(FileFor(id,thread),out var job))
            {
                job.Phase="正在停止";
                job.Stop.Cancel();
            }
            else if(route=="discard" && last.State=="pending" && !jobs.ContainsKey(FileFor(id,thread)))
            {
                history[^1]=last with{State="discarded"};
                Save(id,thread,history);
            }
            else throw new InvalidOperationException("本轮已结束或状态已改变。");
            return new{thread};
        }
    }

    // A thread is a history JSON plus four possible sidecars per turn. Stop and drain
    // generation/merge first: both can write their final snapshot after cancellation.
    async Task<object> Remove(string id,string thread,string? turnKey)
    {
        string home=Home(id);
        CheckHistoryDirectory(home);
        string? file=thread==""?null:FileFor(id,thread);
        bool InProject(string path)=>StringComparer.OrdinalIgnoreCase.Equals(Path.GetDirectoryName(path),home);
        lock(gate)
            if(!removing.Add(id))throw new InvalidOperationException("该工程正在清理对话。");
        try
        {
            Job[] drain;
            lock(gate)
            {
                drain=jobs.Where(pair=>file==null?InProject(pair.Key):
                    StringComparer.OrdinalIgnoreCase.Equals(file,pair.Key) && (turnKey==null || turnKey==pair.Value.Key))
                    .Select(pair=>pair.Value).ToArray();
                foreach(var job in drain)job.Stop.Cancel();
            }
            await Task.WhenAll(drain.Select(job=>job.Execution));
            lock(gate)
            {
                var dir=new DirectoryInfo(home);
                if(file==null)
                {
                    foreach(var path in open.Keys.Where(InProject).ToArray())
                    {
                        foreach(var turn in open[path])checkedBase.Remove(Snapshot(id,turn.Key,"base"));
                        open.Remove(path);
                    }
                    if(dir.Exists)
                    {
                        foreach(var item in dir.EnumerateFiles())
                            if(item.Extension is ".json" or ".tmp" or ".base" or ".candidate" or ".before" or ".after")item.Delete();
                        if(!dir.EnumerateFileSystemInfos().Any())dir.Delete();
                    }
                    return new{thread=""};
                }
                var history=Get(id,thread);
                var removed=history.Where(t=>turnKey==null || t.Key==turnKey).ToArray();
                if(removed.Length==0)throw new InvalidOperationException("消息已删除，请刷新。");
                var keep=history.Where(t=>turnKey!=null && t.Key!=turnKey).ToList();
                if(keep.Count==0)
                {
                    File.Delete(file);
                    File.Delete(file+".tmp");
                    open.Remove(file);
                }
                else
                {
                    Save(id,thread,keep);
                    // A different turn can still be running with this same list.
                    history.RemoveAll(t=>t.Key==turnKey);
                }
                foreach(var turn in removed)
                {
                    checkedBase.Remove(Snapshot(id,turn.Key,"base"));
                    foreach(string stage in new[]{"base","candidate","before","after"})
                    {
                        string path=Snapshot(id,turn.Key,stage);
                        File.Delete(path);
                        File.Delete(path+".tmp");
                    }
                }
                return new{thread=keep.Count==0?"":thread};
            }
        }
        finally { lock(gate)removing.Remove(id); }
    }

    static string[] ReadImages(JsonElement body)
    {
        if(!body.TryGetProperty("images",out var files))return [];
        if(files.ValueKind!=JsonValueKind.Array || files.GetArrayLength()>6)
            throw new ArgumentException("每轮最多附 6 张图。");
        return files.EnumerateArray().Select(f=>f.GetString()??throw new ArgumentException("图片为空。")).ToArray();
    }

    async Task<object> Retry(string id,string thread,string key,JsonElement body,CodexSettings settings,AiProfile profile,bool fast)
    {
        // A malformed retry must not cancel a still-running CLI. Check the PNGs
        // before taking the job lock; only the count belongs in persisted history.
        var images=ReadImages(body);
        if(images.Length!=0)ImageEdits.Validate(images);
        Task? running=null;
        lock(gate)
        {
            var history=Get(id,thread);
            var request=history.SingleOrDefault(t=>t.Key==key);
            if(request==null || request.Local || request.Mode is "instant" or "ancient" ||
               request.State!="failed" && (history[^1]!=request || request.State is not ("running" or "stopped")))
                throw new InvalidOperationException("仅能重试失败的模型请求或当前未完成的模型请求。");
            if(request.HadPhoto && images.Length==0)throw new InvalidOperationException("原图不写入聊天记录，请重新附图并发送。");
            if(request.ProfileId!=profile.Id)throw new InvalidOperationException("接口方案已变更，请取回原文后重新发送。");
            if(request.State=="running")
            {
                var job=jobs[FileFor(id,thread)];
                running=job.Execution;
                job.Phase=fast?"正在停止，准备极速重试":"正在停止，准备重试";
                job.Stop.Cancel();
            }
        }
        // Wait for the old CLI and its children to exit; Run needs the same lock to finish.
        if(running!=null)await running;
        lock(gate)
        {
            closing.ThrowIfCancellationRequested();
            var turns=Get(id,thread);
            var request=turns.SingleOrDefault(t=>t.Key==key);
            if(request==null || request.State!="failed" && (turns[^1]!=request || request.State!="stopped") ||
                turns[^1].State=="pending" || jobs.ContainsKey(FileFor(id,thread)))
                throw new InvalidOperationException("任务已完成或已有新请求，不重复执行。");
            var (project,revision)=RequestProject(id);
            string effort=fast?"low":settings.ReasoningEffort;
            var turn=new StudioTurn(Guid.NewGuid().ToString("N"),request.Text,request.Mode,request.Page,request.Focus,request.Selected,
                true,settings.Model,"running","",[],Reference:request.Reference,Effort:effort,
                ProfileId:profile.Id,LocalTools:!fast && profile.Cli && request.LocalTools,StrictSelection:request.StrictSelection,
                HadPhoto:images.Length>0,ImageCount:images.Length);
            return Launch(id,thread,project,revision,turn,settings with{ReasoningEffort=effort},images,profile);
        }
    }

    internal static bool ToolRequest(string text)=>Regex.IsMatch(text,
        @"反编译|ilspy|sts2\.dll|源码|原版(?:实现|代码|类)|底层",RegexOptions.IgnoreCase);

    const string InstallIntent=@"(?:编译(?:并替换(?:进游戏)?)?|(?:替换|实装|部署)(?:进|到)游戏)";
    internal static bool WantsReplacement(string text,bool enabled)
    {
        // Only the user's request counts, not a model reply, quoted dialogue or a decompilation request.
        var action=Regex.Replace(text,"「[^」]*」|“[^”]*”|\"[^\"]*\"|反编译","");
        if(Regex.IsMatch(action,@"(?:不|别|勿|禁止|取消|无需|跳过|关闭).{0,8}(?:编译|替换|实装|部署)|只(?:需|要)?编译|仅编译"))return false;
        return enabled || Regex.IsMatch(action,@"(?:^|[\s，,。；;！!]|请|自动|直接|帮我|顺便|然后|好了?|并|再|后|完|完成|立即|马上|现在|重新)"+InstallIntent+@"(?:一下|吧|工程|模组|项目|它|当前|并替换)*(?:$|[\s，,。；;！!])");
    }

    async Task<StudioTurn> Publish(string id,StudioTurn turn,Job job)
    {
        lock(gate)job.Phase="正在编译并替换进游戏";
        var (note,locked)=await replace!(id,job.Stop.Token);
        return turn with{Reply=turn.Reply+note,Locked=locked};
    }

    (Project Project,string Revision) RequestProject(string id)=>store.ReadLatest(id);

    object Send(string id,string thread,JsonElement body,CodexSettings settings,AiProfile profile)
    {
        string request=body.GetProperty("text").GetString()!.Trim();
        string mode=body.TryGetProperty("mode",out var m)?m.GetString()!:"direct";
        if(mode=="chat")mode="direct";
        var selected=body.GetProperty("selected").Deserialize<ItemRef[]>(Json)!;
        var focus=body.GetProperty("focus").Deserialize<ItemRef>(Json);
        var images=ReadImages(body);
        if(images.Length==0)images=settings.InputImages;
        if(request=="" && images.Length!=0)
            request=focus==null&&selected.Length==0?"请结合工程判断附图适合的目标并完成适配；无法确定目标时请说明。":
                images.Length==1?"换上图1并自动铺满":"按顺序换上并自动铺满";
        if(request.Length is <1 or >16000 || mode is not ("direct" or "review" or "instant" or "ancient"))
            throw new ArgumentException("请输入 1–16000 字的需求或添加图片。");
        bool Flag(string key)=>body.TryGetProperty(key,out var value)&&value.GetBoolean();
        bool local=mode is "instant" or "ancient";
        bool tools=profile.Cli && !local && (Flag("localTools") || ToolRequest(request));
        var (project,revision)=RequestProject(id);
        var turn=new StudioTurn(Guid.NewGuid().ToString("N"),request,mode,body.GetProperty("page").GetString()!,
            focus,selected,true,settings.Model,"running","",[],Reference:body.TryGetProperty("reference",out var source)?source.GetString()!:"",
            Effort:settings.ReasoningEffort,ProfileId:profile.Id,Local:local,LocalTools:tools,HadPhoto:images.Length>0,
            StrictSelection:Flag("strictSelection"),ImageCount:images.Length);
        return Launch(id,thread,project,revision,turn,settings,images,profile);
    }

    object Launch(string id,string thread,Project project,string revision,StudioTurn turn,CodexSettings settings,string[] images,AiProfile profile)
    {
        if(removing.Contains(id))throw new InvalidOperationException("该工程正在清理对话。");
        if(project.Id!=id)throw new InvalidOperationException("工程已切换。");
        List<StudioTurn> turns;
        if(thread=="")
        {
            thread=Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(Home(id));
            open[FileFor(id,thread)]=turns=[];
        }
        else
        {
            turns=Get(id,thread);
            if(jobs.ContainsKey(FileFor(id,thread))||turns[^1].State=="pending")
                throw new InvalidOperationException("请先结束本轮或另开任务。");
        }
        turns.Add(turn);
        Save(id,thread,turns);
        var job=new Job(turn.Key,CancellationTokenSource.CreateLinkedTokenSource(closing));
        jobs.Add(FileFor(id,thread),job);
        job.Execution=Task.Run(()=>Run(project,revision,thread,turns,turn,settings,job,images,profile));
        return new{thread,turn=turn.Key};
    }

    // Send structural data only. The decompiled C# and original artwork stay in the local library.
    async Task<string> Reference(string full)
    {
        if(full=="")return "";
        var model=game.Models.Single(m=>m.Full==full);
        var info=game.Describe(model);
        object? structure=null;
        if(model.Kind=="event")
        {
            var item=await game.Clone(full);
            structure=item.Pages.Select((page,n)=>new{page=n,branches=page.Choices.Select(c=>new{c.Next,c.NeedGold,c.NeedHp,c.Effects})});
        }
        else if(model.Kind is "card" or "relic" or "potion" or "monster" or "encounter")
        {
            var item=await game.Clone(full);
            structure=new{item.Cost,item.CostUp,item.Rarity,item.Hook,item.Type,item.Target,item.Usage,item.Effects,item.Moves,item.Team};
        }
        return "\n本机原版参考（仅借鉴机制，结构是静态推断，勿照搬原作文本或代码）："+Encode(new{model.Full,model.Kind,info,structure});
    }

    async Task CheckBuild(Project project,Generated generated,CancellationToken token)
    {
        await compile.WaitAsync(token);
        int index;
        lock(gate){index=Array.IndexOf(occupied,false);occupied[index]=true;}
        try {await checkers[index].Build(project,true,token,sharedCompiler:false,compileOnly:true,generated:generated);}
        finally
        {
            lock(gate)occupied[index]=false;
            compile.Release();
        }
    }

    async Task Run(Project project,string revision,string thread,List<StudioTurn> turns,StudioTurn turn,CodexSettings settings,Job job,string[] images,AiProfile profile)
    {
        var token=job.Stop.Token;
        void Phase(string phase){lock(gate)if(!token.IsCancellationRequested)job.Phase=phase;}
        var final=turn;
        bool acquired=false;
        bool offline=turn.Local;
        try
        {
            Phase("正在本地解析");
            token.ThrowIfCancellationRequested();
            bool deploy=replace!=null && WantsReplacement(turn.Text,settings.AutoDeploy);
            if(deploy && turn.Mode is ("direct" or "instant") && images.Length==0 &&
                Regex.IsMatch(turn.Text,@"^(?:请|帮我|直接|立即|马上|现在|重新)*"+InstallIntent+@"(?:一下|吧|！|。|!)*$"))
            {
                final=await Publish(project.Id,turn with{State="answered",Local=true,Tokens=0},job);
                return;
            }
            var client=new Lazy<ICodexClient>(()=>provider(profile));
            StudioTurn[] prior;
            lock(gate)prior=turns.SkipLast(1).Where(t=>t.State is not ("failed" or "stopped") || t.Text!=turn.Text).ToArray();
            var framing=images.Length==0?FitRequest.Try(project,turn):null;
            bool strict=turn.StrictSelection && turn.Selected.Length>0;
            var plan=images.Length==0 && framing==null && !offline?RelicIcons.Plan(project,turn.Text,turn.Focus,turn.Selected,false,profile,
                prior.Select(t=>RelicIcons.Context(t.Text,t.Selected))):null;
            StudioAnswer? Design()
            {
                if(images.Length!=0)return ImageEdits.Direct(project,turn,images);
                if(turn.Mode is not ("direct" or "review" or "instant")||turn.Reference!="")return null;
                return SceneDesign.Copy(project,turn.Text,turn.Selected)??SceneDesign.Motion(project,turn.Text,turn.Focus,turn.Selected)??AncientChat.Try(project,turn,images);
            }
            var local=framing??(plan==null?Design():null);
            if(images.Length==0 && plan==null)local??=AncientPlan.Try(project,turn,prior)??StudioFast.Try(project,turn,game);
            if(plan!=null || local!=null)
            {
                lock(gate)turns[^1]=turn=turn with{Local=local!=null,LocalTools=false};
            }
            bool build=settings.AutoBuild && turn.Mode!="instant";
            string prompt="",retry="";
            long? tokens=0;
            if(local==null)
            {
                if(turn.Mode=="ancient")throw new ArgumentException("按「一层：」和「名称：机制」分行，取消勾选或原型限制再试。未联网。");
                if(offline)throw new ArgumentException("未识别完整指令，未联网。可改用「自动处理」让 Codex 处理。");
                profile.Check();
                Phase("排队中");
                await slots.WaitAsync(token);
                acquired=true;
                if(plan==null)
                {
                    Phase("正在连接"+profile.Name);
                    prompt=StudioPrompt.Compose(project,turn,prior)+await Reference(turn.Reference);
                    if(!profile.Cli)prompt="仅返回符合以下 schema 的 JSON 对象，不用 Markdown：\n"+StudioPrompt.Schema+"\n"+prompt;
                }
            }
            StudioAnswer? artwork=null;
            for(int attempt=0;;attempt++)
            {
                var answer=local;
                if(plan!=null)
                {
                    answer=await CodexAssistant.Images(plan,client.Value,settings).Generate(Phase,token);
                    answer=SceneDesign.Finish(project,answer,turn.Text,turn.Focus,turn.Selected);
                    tokens=null;
                }
                bool fromFile=false;
                if(answer==null)
                {
                    var reply=await client.Value.Ask(settings with{OutputSchema=StudioPrompt.Schema,
                        InputImages=images,EditProject=turn.LocalTools || profile.Cli && attempt>=2?project:null},prompt+retry,Phase,token);
                    tokens+=reply.Tokens;
                    answer=StudioPrompt.ReadAnswer(reply.Text);
                    fromFile=reply.FileEdits.Length!=0;
                    if(fromFile)
                    {
                        if(answer.Edits.Length!=0)throw new InvalidDataException("工程副本与结构化补丁不能重复写入。");
                        answer=answer with{Edits=reply.FileEdits};
                    }
                }
                token.ThrowIfCancellationRequested();
                final=turn with{State="answered",Reply=answer.Reply,Repairs=attempt,Local=local!=null,Tokens=tokens,Model=plan?.Provider??turn.Model};
                if(answer.Edits.Length==0 && answer.IconJobs.Length==0 && artwork==null)break;
                Phase("正在校验变更与关联");
                var edits=local==null && plan==null && !fromFile?RelicIcons.Resolve(project,turn,answer.Edits,game):answer.Edits;
                if(images.Length==0 || local==null)edits=ImageEdits.Resolve(project,edits,images);
                if(strict && edits.Any(e=>!CodexContract.SelectedEdit(turn.Selected,e)))
                    throw new InvalidDataException("已开启「严格仅改已选」，请扩展选区后重试。");
                var candidate=StudioPatch.Apply(project,project,edits,true);
                if(artwork==null && answer.IconJobs.Length!=0)
                {
                    var requested=RelicIcons.FromJobs(candidate,answer.IconJobs,strict?turn.Selected:[],profile);
                    artwork=await CodexAssistant.Images(requested,client.Value,settings).Generate(Phase,token);
                }
                if(artwork!=null)
                {
                    var painted=ImageEdits.Resolve(candidate,artwork.Edits,[]);
                    candidate=StudioPatch.Apply(candidate,candidate,painted);
                    final=final with{Reply=answer.Reply+" "+artwork.Reply};
                }
                var generated=new ModCodeGenerator(game,candidate).Generate(false);
                var changes=StudioPatch.Diff(project,candidate);
                if(strict)
                    CodexContract.CheckSelection(project,candidate,turn.Selected.ToHashSet(),
                        changes.Where(e=>e.Field=="$add").Select(e=>new Change(e.Kind,e.Id,e.Id,"新增")).ToList());
                if(changes.Length==0)break;
                // Validated scene properties contain data only. Compile them once, in the real
                // package; arbitrary AI code still goes through the isolated repair loop first.
                bool sceneOnly=deploy && turn.Mode is ("direct" or "instant") &&
                    changes.All(e=>e.Kind=="ancient" || e.Field.StartsWith("ancientScenes.",StringComparison.Ordinal));
                bool compileCode=build && !sceneOnly && ModBuilder.NeedsCompile(game,project,generated);
                if(compileCode)
                {
                    Phase(attempt==0?"正在隔离编译 DLL · 不打包素材":$"修复后重新编译 · 第 {attempt} 轮");
                    try {await CheckBuild(candidate,generated,token);}
                    catch(InvalidOperationException e) when(plan==null && local==null && attempt<settings.AutoFixRounds && e.Message.StartsWith("dotnet.exe exit="))
                    {
                        string log=CodexPrompt.Diagnostics(game,e.Message,generated);
                        if(log=="")throw;
                        if(!profile.Cli)log=CodexPrompt.PublicDiagnostics(log);
                        retry="\n上次未写入。图片由工坊保留，不重复生图。请按原始工程返回修正后的完整补丁，保留需求，不要只给增量。上次方案："+Encode(answer)+"\n编译诊断："+log;
                        Phase("根据编译诊断修复");
                        continue;
                    }
                }
                token.ThrowIfCancellationRequested();
                final=final with{Reply=MechanicNote.Report(project,candidate,turn.Text,final.Reply,compileCode,changes),
                    Edits=Summaries(changes),Built=compileCode,BeforeRevision=revision,AutoBuild=build};
                if(turn.Mode is "direct" or "instant")
                {
                    Phase("正在保存和刷新");
                    async Task Verify(Project merged)
                    {
                        var updated=new ModCodeGenerator(game,merged).Generate(false);
                        if(!ModBuilder.NeedsCompile(game,candidate,updated))return;
                        Phase("正在校验合并后的代码");
                        await CheckBuild(merged,updated,token);
                        compileCode=true;
                    }
                    var saved=await store.PublishRebased(project,revision,candidate,changes,
                        Snapshot(project.Id,turn.Key,"before"),token,build?Verify:null);
                    final=Applied(final with{Built=compileCode},saved);
                    if(deploy)final=await Publish(project.Id,final,job);
                }
                else
                {
                    Write(Snapshot(project.Id,turn.Key,"base"),Encode(project));
                    Write(Snapshot(project.Id,turn.Key,"candidate"),Encode(candidate));
                    final=final with{State="pending"};
                }
                break;
            }
        }
        catch(Exception ex)
        {
            final=turn with{State="failed",Local=turn.Local||final.Local,Tokens=offline?0:final.Tokens,Reply=ex.Message[..Math.Min(ex.Message.Length,12000)]};
        }
        finally
        {
            lock(gate)
            {
                if(token.IsCancellationRequested && final.State!="applied")final=turn with{State="stopped",Reply="已停止，未修改工程。"};
                if(acquired)slots.Release();
                turns[^1]=final with{Ms=job.Elapsed.ElapsedMilliseconds};
                jobs.Remove(FileFor(project.Id,thread));
                job.Stop.Dispose();
                Save(project.Id,thread,turns);
            }
        }
    }

    async Task<object> Commit(string id,string thread,string key,bool undo,JsonElement body,bool prepare,bool autoDeploy)
    {
        List<StudioTurn> history;
        StudioTurn turn;
        Job job;
        var finished=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string file=FileFor(id,thread);
        lock(gate)
        {
            if(removing.Contains(id))throw new InvalidOperationException("该工程正在清理对话。");
            history=Get(id,thread);
            int index=history.FindIndex(t=>t.Key==key);
            if(index<0 || jobs.ContainsKey(file) || history[index].State!=(undo?"applied":"pending"))
                throw new InvalidOperationException("任务状态已改变，请刷新。");
            turn=history[index];
            job=new(key,CancellationTokenSource.CreateLinkedTokenSource(closing)){Phase=undo?"正在撤销":"正在合并",Execution=finished.Task};
            jobs.Add(file,job);
        }
        try
        {
            var token=job.Stop.Token;
            bool versioned=body.TryGetProperty("revision",out _);
            string original=Snapshot(id,key,"before");
            // Test the actual disk head and restore under the same writer lease.
            // A lagging client hash must not select the wrong undo path.
            if(prepare && undo && turn.AfterRevision!=null && store.Sync(id,turn.AfterRevision).Revision==turn.AfterRevision)
                return new{ready=true};
            bool restored=!prepare && undo && turn.AfterRevision!=null && turn.BeforeRevision!=null &&
                store.TryRestore(id,turn.AfterRevision,original,turn.BeforeRevision,token);
            if(!restored)
            {
                var (current,digest)=RequestProject(id);
                var prior=Read(id,key,undo?"before":"base");
                // Legacy snapshots contain the whole "after"; newer turns store only
                // changed slots. Never reverse unrelated fields added after the turn.
                var basis=undo?(turn.AfterRevision==null?Read(id,key,"after"):current):prior;
                var validated=undo?current:Read(id,key,"candidate");
                var delta=undo?StudioPatch.Inverse(prior,basis,turn.Edits):StudioPatch.Diff(prior,validated);
                var merged=StudioPatch.Apply(basis,current,delta,overwrite:true);
                var generated=new ModCodeGenerator(game,merged).Generate(false);
                bool validate=turn.Built || turn.AutoBuild;
                if(validate && (undo || turn.BeforeRevision!=digest) && ModBuilder.NeedsCompile(game,validated,generated))
                {
                    bool ready;
                    lock(gate)ready=checkedBase.GetValueOrDefault(Snapshot(id,key,"base"))==digest;
                    if(!ready)await CheckBuild(merged,generated,token);
                    if(prepare)lock(gate)checkedBase[Snapshot(id,key,"base")]=digest;
                    turn=turn with{Built=true};
                }
                if(prepare)return new{ready=true};
                async Task Verify(Project next)
                {
                    var updated=new ModCodeGenerator(game,next).Generate(false);
                    if(ModBuilder.NeedsCompile(game,merged,updated))await CheckBuild(next,updated,token);
                }
                var edits=StudioPatch.Diff(current,merged);
                if(undo)edits=edits.Select(e=>e with{Undoing=true}).ToArray();
                var saved=await store.PublishRebased(current,digest,merged,edits,undo?null:original,token,validate?Verify:null);
                if(!undo)turn=Applied(turn,saved);
            }
            if(!undo && replace!=null && WantsReplacement(turn.Text,autoDeploy))
                turn=await Publish(id,turn,job);
            lock(gate)
            {
                checkedBase.Remove(Snapshot(id,key,"base"));
                history[history.FindIndex(t=>t.Key==key)]=undo?turn with{State="undone"}:turn;
                Save(id,thread,history);
                if(!undo)
                {
                    File.Delete(Snapshot(id,key,"base"));
                    File.Delete(Snapshot(id,key,"candidate"));
                }
            }
            return versioned?store.Result(id):store.Load(id);
        }
        finally
        {
            lock(gate)jobs.Remove(file);
            job.Stop.Dispose();
            finished.SetResult();
        }
    }
}
