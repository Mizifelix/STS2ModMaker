using System.Diagnostics;
using System.Text;
using System.Text.Json;
using static Maker.Core.Workspace;
namespace Maker.Core;

sealed record StudioTurn(string Key,string Text,string Mode,string Page,ItemRef? Focus,ItemRef[] Selected,
    bool AllowDelete,string Model,string State,string Reply,StudioEdit[] Edits,bool Built=false,int Repairs=0,long Ms=0,string Reference="",long? Tokens=null,bool Local=false);

sealed class StudioTasks(string folder,ProjectStore store,GameDecompiler game,ICodexClient client,CancellationToken closing)
{
    const int Limit=4;
    readonly object gate=new();
    readonly Dictionary<string,List<StudioTurn>> open=[];
    sealed class Job(CancellationTokenSource stop)
    {
        public readonly CancellationTokenSource Stop=stop;
        public string Phase="排队中";
        public readonly Stopwatch Elapsed=Stopwatch.StartNew();
    }
    readonly Dictionary<string,Job> jobs=[];
    public bool RunningJobs {get {lock(gate)return jobs.Count!=0;}}
    readonly SemaphoreSlim slots=new(Limit);
    // Each compiler has a separate generated/, obj/ and dist/. No lane can publish to the game.
    readonly SemaphoreSlim compile=new(Limit);
    readonly ModBuilder[] checkers=Enumerable.Range(0,Limit).Select(n=>
        new ModBuilder(game,new ChildRunner(closing),n==0?Cache("checks"):Cache("checks","lane"+(n+1)))).ToArray();
    readonly bool[] occupied=new bool[Limit];
    readonly Dictionary<string,string> checkedBase=[];
    static string Key(string value)=>Guid.ParseExact(value,"N").ToString("N");
    string Home(string id)=>Path.Combine(folder,"studio_tasks",Id(id));
    string FileFor(string id,string thread)=>Path.Combine(Home(id),Key(thread)+".json");
    string Snapshot(string id,string turn,string stage)=>Path.Combine(Home(id),Key(turn)+"."+stage);
    Project Read(string id,string turn,string stage)=>ProjectStore.FromSnapshot(File.ReadAllBytes(Snapshot(id,turn,stage)));
    void Save(string id,string thread,List<StudioTurn> turns)=>Write(FileFor(id,thread),Encode(turns));

    List<StudioTurn> Get(string id,string thread)
    {
        string path=FileFor(id,thread);
        if(open.TryGetValue(path,out var turns))return turns;
        turns=Decode<List<StudioTurn>>(File.ReadAllText(path));
        if(turns[^1].State=="running")
        {
            turns[^1]=turns[^1] with{State="stopped",Reply="上次运行中断，未自动写入。可重新发送。"};
            Save(id,thread,turns);
        }
        return open[path]=turns;
    }

    object State(string id,string thread,CodexSettings settings)
    {
        var directory=Directory.CreateDirectory(Home(id));
        var list=directory.EnumerateFiles("*.json").OrderByDescending(f=>f.LastWriteTimeUtc).Select(f=>{
            var key=Path.GetFileNameWithoutExtension(f.Name);
            var history=Get(id,key);
            var last=history[^1];
            var title=history[0].Text;
            var job=jobs.GetValueOrDefault(key);
            return new{thread=key,title=title[..Math.Min(45,title.Length)],last.Key,last.State,last.Mode,
                phase=job?.Phase,seconds=job?.Elapsed.ElapsedMilliseconds/1000};
        }).ToArray();
        StudioTurn[] turns=thread==""?[]:Get(id,thread).ToArray();
        return new{list,turns,settings.Model,settings.ReasoningEffort,settings.AutoBuild,limit=Limit,running=Limit-slots.CurrentCount,queued=jobs.Values.Count(job=>job.Phase=="排队中")};
    }

    public async Task<object> Route(string route,JsonElement body,CodexSettings settings,IconJob? icons=null)
    {
        string Field(string key)=>body.GetProperty(key).GetString()!;
        string id=Id(Field("id")),thread=Field("thread");
        if(thread!="")thread=Key(thread);
        if(route is "apply" or "undo" or "preapply" or "preundo")
            return await Commit(id,thread,Key(Field("turn")),route is "undo" or "preundo",body.GetProperty("project").Deserialize<Project>(Json)!,route.StartsWith("pre"),
                body.TryGetProperty("revision",out var stamp)?stamp.GetString()??throw new ArgumentException("缺少工程版本"):null);
        lock(gate)
        {
            if(route=="state")return State(id,thread,settings);
            if(route=="send")return Send(id,thread,body,settings,icons);
            var history=Get(id,thread);
            var last=history[^1];
            if(last.Key!=Field("turn"))throw new InvalidOperationException("该任务已更新，请刷新。");
            if(route=="iconPreview" && last.State=="pending")
            {
                var candidate=Read(id,last.Key,"candidate");
                var previews=new List<object>();
                foreach(var edit in last.Edits)
                {
                    var parts=edit.Field.Split('.');
                    if(parts[0]=="ancientScenes" && SceneDesign.Layers.ContainsKey(parts[2]))
                    {
                        var m=Material.Scene(candidate,int.Parse(parts[1]),parts[2]);
                        if(m.Previous!="")previews.Add(new{name=m.Name,png=m.Previous});
                    }
                    else if(edit.Field=="png"||parts[0]=="motion")
                    {
                        var item=candidate.Items.Single(i=>i.Id==edit.Id);
                        var png=parts[0]=="png"?item.Png:parts[1]=="images"?item.Motion!.Images[parts[2]]:item.Motion!.Frames[parts[2]][0];
                        if(png!="")previews.Add(new{name=item.Zh,png});
                    }
                }
                return previews;
            }
            if(route=="stop" && jobs.TryGetValue(thread,out var job))
            {
                job.Phase="正在停止";
                job.Stop.Cancel();
            }
            else if(route=="discard" && last.State=="pending" && !jobs.ContainsKey(thread))
            {
                history[^1]=last with{State="discarded"};
                Save(id,thread,history);
            }
            else throw new InvalidOperationException("本轮已结束或状态已改变。");
            return new{thread};
        }
    }

    object Send(string id,string thread,JsonElement body,CodexSettings settings,IconJob? icons)
    {
        string request=body.GetProperty("text").GetString()!.Trim();
        string mode=body.GetProperty("mode").GetString()!;
        if(request.Length is <1 or >16000 || mode is not ("chat" or "direct" or "review" or "instant" or "ancient"))
            throw new ArgumentException("请选择模式并输入 1–16000 字的需求。");
        Project project=body.GetProperty("project").Deserialize<Project>(Json)!;
        if(project.Id!=id)throw new InvalidOperationException("工程已切换。");
        if(mode!="chat" && Encode(project)!=Encode(store.Load(id)))
            throw new InvalidOperationException("磁盘与画面不一致，请重新载入后发送。");
        var selected=body.GetProperty("selected").Deserialize<ItemRef[]>(Json)!;
        var focus=body.GetProperty("focus").Deserialize<ItemRef>(Json);
        var turn=new StudioTurn(Guid.NewGuid().ToString("N"),request,mode,body.GetProperty("page").GetString()!,
            focus,selected,body.GetProperty("allowDelete").GetBoolean(),icons?.Plan.Provider??settings.Model,"running","",[],Reference:body.TryGetProperty("reference",out var source)?source.GetString()!:"");
        string[] images=[];
        if(body.TryGetProperty("images",out var files))
        {
            if(files.ValueKind!=JsonValueKind.Array || files.GetArrayLength()>4)
                throw new ArgumentException("每次最多上传四张 PNG。");
            images=files.EnumerateArray().Select(f=>f.GetString()??throw new ArgumentException("图片为空。")).ToArray();
            if(images.Length!=0 && (mode is "chat" or "ancient" || turn.AllowDelete || turn.Reference!=""))
                throw new ArgumentException("请使用直接修改、先预览或极速草稿；图片不能和原版参考、删除一起发送。");
        }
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
            if(jobs.ContainsKey(thread)||turns[^1].State=="pending")
                throw new InvalidOperationException("请先结束本轮或另开任务。");
        }
        turns.Add(turn);
        Save(id,thread,turns);
        var job=new Job(CancellationTokenSource.CreateLinkedTokenSource(closing));
        jobs.Add(thread,job);
        _=Task.Run(()=>Run(project,thread,turns,turn,settings,job,images,icons));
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

    async Task CheckBuild(Project project,CancellationToken token)
    {
        await compile.WaitAsync(token);
        int index;
        lock(gate){index=Array.IndexOf(occupied,false);occupied[index]=true;}
        try {await checkers[index].Build(project,true,token,sharedCompiler:client is CodexCli);}
        finally
        {
            lock(gate)occupied[index]=false;
            compile.Release();
        }
    }

    async Task Run(Project project,string thread,List<StudioTurn> turns,StudioTurn turn,CodexSettings settings,Job job,string[] images,IconJob? icons)
    {
        var timer=Stopwatch.StartNew();
        var token=job.Stop.Token;
        void Phase(string phase){lock(gate)job.Phase=phase;}
        var final=turn;
        bool acquired=false;
        bool offline=turn.Mode is "instant" or "ancient" || images.Length!=0;
        try
        {
            if(settings.Vision is {} vision)
            {
                Phase("看图排队中");
                await slots.WaitAsync(token);
                acquired=true;
                Phase("正在分析所选图片");
                var answer=await vision.Ask(project,settings,turn.Text,Phase,token);
                token.ThrowIfCancellationRequested();
                final=turn with{Reply=answer.Reply,State="answered",Model=settings.Model};
                if(answer.Edits.Length!=0)
                {
                    var visual=StudioPatch.Apply(project,project,answer.Edits,false);
                    var delta=StudioPatch.Diff(project,visual);
                    if(delta.Length!=0)
                    {
                        Write(Snapshot(project.Id,turn.Key,"base"),Encode(project));
                        Write(Snapshot(project.Id,turn.Key,"candidate"),Encode(visual));
                        final=final with{State="pending",Edits=delta};
                    }
                }
                return;
            }
            Phase("正在本地解析");
            StudioAnswer? Design()
            {
                if(turn.Mode is not ("direct" or "review" or "instant")||turn.Reference!="")return null;
                if(images.Length!=0)
                {
                    if(project.Items.Any(i=>i.Kind!="relic"&&turn.Text.Contains("@"+i.Id)))
                        return Material.Attach(project,turn,images);
                    return AncientChat.Try(project,turn,images)??Material.Attach(project,turn,images);
                }
                return SceneDesign.Copy(project,turn.Text,turn.Selected)??SceneDesign.Motion(project,turn.Text,turn.Focus,turn.Selected)??AncientChat.Try(project,turn,images);
            }
            var local=icons==null?Design():null;
            if(images.Length!=0 && local==null)
                throw new ArgumentException("附图仅在本地处理，未识别完整指令。请分行写「幸运硬币图标换成图1」「第一章先古立绘换成图2」「第一章先古背景换成图3」，复杂效果请另发一条。整轮未改动。");
            if(icons==null)local??=AncientPlan.Try(project,turn,turns.SkipLast(1))??StudioFast.Try(project,turn,game);
            bool build=settings.AutoBuild && turn.Mode!="instant";
            string prompt="",retry="";
            long? tokens=0;
            if(local==null)
            {
                if(turn.Mode=="ancient")throw new ArgumentException("按「一层：」和「名称：机制」分行，取消勾选、删除或原型限制再试。未联网。");
                if(offline)throw new ArgumentException("未识别完整指令，未联网。可改用「直接修改」让 Codex 处理。");
                if(icons==null)settings.Check();
                Phase("排队中");
                await slots.WaitAsync(token);
                acquired=true;
                if(icons==null)
                {
                    Phase("正在连接本机 Codex");
                    prompt=StudioPrompt.Compose(project,turn,turns.SkipLast(1))+await Reference(turn.Reference);
                }
            }
            for(int attempt=0;;attempt++)
            {
                var answer=local;
                if(icons!=null)
                {
                    answer=await icons.Generate(Phase,token);
                    answer=SceneDesign.Finish(project,answer,turn.Text,turn.Focus,turn.Selected);
                    tokens=null;
                }
                if(answer==null)
                {
                    var reply=await client.Ask(settings with{OutputSchema=StudioPrompt.Schema},prompt+retry,Phase,token);
                    tokens+=reply.Tokens;
                    answer=StudioPrompt.ReadAnswer(reply.Text);
                }
                token.ThrowIfCancellationRequested();
                if(turn.Mode=="chat" && answer.Edits.Length!=0)throw new InvalidDataException("仅对话模式已拒绝修改。");
                if(turn.Selected.Length>0 && answer.Edits.Any(e=>!CodexContract.SelectedEdit(turn.Selected,e)))
                    throw new InvalidDataException("变更超出已勾选条目，未应用。");
                final=turn with{State="answered",Reply=answer.Reply,Repairs=attempt,Local=local!=null,Tokens=tokens};
                if(answer.Edits.Length==0)break;
                Phase("正在校验变更与关联");
                var edits=local==null && icons==null?RelicIcons.Resolve(project,turn,answer.Edits,game):answer.Edits;
                var candidate=StudioPatch.Apply(project,project,edits,turn.AllowDelete);
                var generated=new ModCodeGenerator(game,candidate).Generate(false);
                var changes=StudioPatch.Diff(project,candidate);
                if(changes.Length==0)break;
                if(build)
                {
                    Phase(attempt==0?"正在隔离编译 DLL 与 PCK":$"修复后重新编译 · 第 {attempt} 轮");
                    try {await CheckBuild(candidate,token);}
                    catch(InvalidOperationException e) when(icons==null && local==null && attempt<settings.AutoFixRounds && e.Message.StartsWith("dotnet.exe exit="))
                    {
                        string log=CodexPrompt.Diagnostics(game,e.Message,generated);
                        if(log=="")throw;
                        retry="\n上次未写入。请按原始工程返回修正后的完整补丁，保留需求，不要只给增量。上次方案："+Encode(answer)+"\n编译诊断："+log;
                        Phase("根据编译诊断修复");
                        continue;
                    }
                }
                token.ThrowIfCancellationRequested();
                final=final with{Reply=MechanicNote.Report(project,candidate,turn.Text,final.Reply,build)};
                Write(Snapshot(project.Id,turn.Key,"base"),Encode(project));
                Write(Snapshot(project.Id,turn.Key,"candidate"),Encode(candidate));
                final=final with{State="pending",Edits=changes.Select(e=>e with{LocalValue=null}).ToArray(),Built=build};
                break;
            }
        }
        catch(Exception ex)
        {
            final=turn with{State="failed",Local=offline||final.Local,Tokens=offline?0:final.Tokens,Reply=ex.Message[..Math.Min(ex.Message.Length,12000)]};
        }
        finally
        {
            lock(gate)
            {
                if(token.IsCancellationRequested)final=turn with{State="stopped",Reply="已停止，未修改工程。"};
                if(acquired)slots.Release();
                turns[^1]=final with{Ms=timer.ElapsedMilliseconds};
                jobs.Remove(thread);
                job.Stop.Dispose();
                Save(project.Id,thread,turns);
            }
        }
    }

    async Task<object> Commit(string id,string thread,string key,bool undo,Project screen,bool prepare,string? revision)
    {
        List<StudioTurn> history;
        StudioTurn turn;
        Job job;
        int index;
        lock(gate)
        {
            history=Get(id,thread);
            index=history.FindIndex(t=>t.Key==key);
            if(index<0 || jobs.ContainsKey(thread) || history[index].State!=(undo?"applied":"pending"))
                throw new InvalidOperationException("任务状态已改变，请刷新。");
            turn=history[index];
            job=new(CancellationTokenSource.CreateLinkedTokenSource(closing)){Phase=undo?"正在撤销":"正在合并"};
            jobs.Add(thread,job);
        }
        try
        {
            var bytes=store.Snapshot(id,revision);
            var current=ProjectStore.FromSnapshot(bytes);
            if(Encode(screen)!=Encode(current))throw new InvalidOperationException("画面与工程不一致，请重新载入后再操作。");
            var baseline=Read(id,key,undo?"after":"base");
            var proposed=Read(id,key,undo?"before":"candidate");
            var edits=undo?StudioPatch.Inverse(proposed,baseline,turn.Edits):StudioPatch.Diff(baseline,proposed);
            var merged=StudioPatch.Apply(baseline,current,edits,true);
            new ModCodeGenerator(game,merged).Generate(false);
            if(turn.Built && (undo || Encode(merged)!=Encode(proposed)))
            {
                var digest=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
                bool ready;
                lock(gate)ready=checkedBase.GetValueOrDefault(key)==digest;
                if(!ready)await CheckBuild(merged,job.Stop.Token);
                if(prepare)lock(gate)checkedBase[key]=digest;
            }
            if(prepare)return new{ready=true};
            var replacement=Encoding.UTF8.GetBytes(Encode(merged));
            lock(gate)
            {
                job.Stop.Token.ThrowIfCancellationRequested();
                if(!undo)
                {
                    File.WriteAllBytes(Snapshot(id,key,"before"),bytes);
                    Write(Snapshot(id,key,"after"),Encode(merged));
                }
                store.Commit(id,bytes,replacement);
                checkedBase.Remove(key);
                history[index]=turn with{State=undo?"undone":"applied"};
                Save(id,thread,history);
                if(!undo)
                {
                    File.Delete(Snapshot(id,key,"base"));
                    File.Delete(Snapshot(id,key,"candidate"));
                }
            }
            return revision==null?merged:new{project=merged,revision=ProjectStore.Revision(replacement)};
        }
        finally
        {
            lock(gate)jobs.Remove(thread);
            job.Stop.Dispose();
        }
    }
}
