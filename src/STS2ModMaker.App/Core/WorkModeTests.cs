using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using static Maker.Core.Workspace;

namespace Maker.Core;

static class WorkModeTests
{
    static void Check(bool condition,string label)
    {
        if(!condition)throw new InvalidDataException("全权工作模式："+label);
    }

    static Item Card(string id,string png)=>new(){Kind="card",Id=id,Zh="星光"+id,Pool="IroncladCardPool",Png=png,
        Desc="造成伤害。",Effects=[new(){Op="damage",Amount=4}]};

    // Exercise the production router, rebase and undo, not just the intent parser.
    sealed class Desk(string directory,GameDecompiler game,ProjectStore store,bool build)
    {
        internal readonly WorkspaceTests.Client Client=new();
        StudioTasks? tasks;
        readonly AiProfile profile=AiProfile.Default(new(){ReasoningEffort="xhigh"});
        string thread="";
        internal int PostBytes;
        internal long LastMs;
        internal async Task<StudioTurn> Send(string id,string revision,string text,string[] pictures,ItemRef[] targets,bool strict=false)
        {
            tasks??=new(directory,store,game,_=>Client,CancellationToken.None);
            var data=JsonSerializer.SerializeToElement(new{id,thread,revision,text,images=pictures,page="card",focus=new ItemRef("card","Arc"),
                selected=targets,strictSelection=strict,mode="direct"},Json);
            PostBytes=System.Text.Encoding.UTF8.GetByteCount(data.GetRawText());
            var clock=Stopwatch.StartNew();
            var settings=new CodexSettings{AutoBuild=build,ReasoningEffort="xhigh"};
            var send=JsonSerializer.SerializeToElement(await tasks.Route("send",data,settings,profile),Json);
            thread=send.GetProperty("thread").GetString()!;
            using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(30));
            while(tasks.RunningJobs)await Task.Delay(1,limit.Token);
            LastMs=clock.ElapsedMilliseconds;
            var state=JsonSerializer.SerializeToElement(await tasks.Route("state",JsonSerializer.SerializeToElement(new{id,thread}),settings,profile),Json);
            Check(!state.GetRawText().Contains("iVBOR"),"响应中泄漏图片");
            return state.GetProperty("turns").Deserialize<StudioTurn[]>(Json)![^1];
        }
        internal async Task Undo(string id,StudioTurn done,string revision)
        {
            var data=JsonSerializer.SerializeToElement(new{id,thread,revision,turn=done.Key});
            await tasks!.Route("undo",data,new CodexSettings(),profile);
        }
    }

    static async Task Routes(TextWriter log,string dir,GameDecompiler game,ProjectStore store)
    {
        var p=new Project{Id="FocusLab",Items=[Card("Arc",Artwork.Relic)]};
        var id=p.Id;
        string Rev()=>ProjectStore.Revision(store.Snapshot(id));
        store.Save(p);
        string hash=Rev();
        var desk=new Desk(dir,game,store,false);
        ItemRef[] selected=[new("card","Arc")];
        void Reply(string reply,params StudioEdit[] edits)=>desk.Client.Answer=new(Encode(new StudioAnswer(reply,edits)),null);
        Reply("可以从费用入手。");
        var advice=await desk.Send(id,hash,"帮我分析一下当前流派平衡",[],selected);
        Check(advice is {State:"answered",AllowDelete:true,LocalTools:false} && Rev()==hash,"纯咨询不写盘");
        Reply("改为两费，新增衍生卡",new("card","Arc","cost","2"),
            new("card","Echo","$add",Encode(new{zh="回响",pool="IroncladCardPool",rarity="Rare",cost=2,png="@img1",effects=new[]{new{op="damage",amount=6}}})),
            new("ancient","1","background",Encode("@img2")));
        const string request="怎么把这张牌改强一点？直接帮我改好，按参考图做一张两费稀有攻击衍生牌并换上，图2做第一章背景";
        var done=await desk.Send(id,hash,request,[Artwork.Card,Artwork.Relic],selected);
        Check(done is {State:"applied",Local:false,AllowDelete:true,ImageCount:2,LocalTools:false} && done.AfterRevision==Rev(),done.Reply);
        var edited=store.Load(id);
        Check(edited.Items[0].Cost==2 && edited.Items[1].Png==Artwork.Card && edited.AncientScenes.Single().Background==Artwork.Relic &&
            desk.Client.Attached.SequenceEqual([Artwork.Card,Artwork.Relic]) &&
            desk.Client.LastPrompt.Contains("帮我分析一下当前流派平衡") && desk.Client.LastPrompt.Contains("ancientTemplates") &&
            desk.Client.LastPrompt.Contains("\"selected\"") && desk.Client.LastPrompt.Contains("\"focus\""),"附图、历史、焦点或衍生变更缺失");
        edited.Author="后续手动编辑";
        store.Save(edited);
        await desk.Undo(id,done,Rev());
        var reverted=store.Load(id);
        Check(reverted.Author==edited.Author && reverted.Items.Single().Cost==1 && reverted.AncientScenes.Count==0,"非相邻撤销覆盖后续编辑");
        var strict=await desk.Send(id,Rev(),request,[Artwork.Card,Artwork.Relic],selected,true);
        Check(strict.State=="failed" && store.Load(id).Items.Count==1,"严格已选未拦截越界写入");
        Reply("已核实");
        var deep=await desk.Send(id,Rev(),"请反编译核实底层实现",[],selected);
        Check(deep is {State:"answered",LocalTools:true} && desk.Client.Editable&&desk.Client.Attached.Length==0,"按需工具或图片跨轮残留");
        Reply("任务准备写入",new("card","Arc","desc",Encode("获得星辉。")),
            new("ancient","1","boxY","-8"));
        desk.Client.HoldDeep=true;
        desk.Client.Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
        // Delay provider completion until an external write has acquired the project mutex.
        var wait=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        desk.Client.Release=wait;
        var work=desk.Send(id,hash,"请调整我的流派描述和场景",[],[]);
        await desk.Client.Started.Task.WaitAsync(TimeSpan.FromSeconds(4));
        reverted.Items[0].Cost=4;
        reverted.AncientScenes.Add(new(){Act=1,BoxX=7});
        var user=store.Save(reverted,Rev());
        wait.SetResult();
        var applied=await work;
        var combined=store.Load(id);
        Check(applied.State=="applied" && applied.BeforeRevision==user.Revision && applied.AfterRevision==Rev() &&
            combined.Items.Single() is {Cost:4,Desc:"获得星辉。"} && combined.AncientScenes.Single() is {BoxX:7,BoxY:-8},applied.Reply);
        Check(Hash(Path.Combine(dir,"studio_tasks",id,applied.Key+".before"))==user.Revision,"变基快照不是用户刚保存的版本");
        await desk.Undo(id,applied,hash);
        Check(Rev()==user.Revision && store.Load(id).Items.Single().Cost==4,"撤销丢失运行期间的保存");
        log.WriteLine("PASS work mode: advice, question with edit + selected derived card, @img1/@img2, context, strict scope, tool routing, non-adjacent undo");
        log.WriteLine("PASS delayed model + user save: applied with Cost=4, boxX=7 and AI description/boxY; stale client undo restored exact user bytes");

        desk.Client.HoldDeep=false;
        var next=await desk.Send(id,hash,"请再润色一下描述和场景",[],[]);
        var newer=store.Load(id);
        newer.Items[0].Desc="后来又改过的文案";
        newer.Items[0].Cost=5;
        newer.AncientScenes.Single().BoxScale=86;
        store.Save(newer);
        await desk.Undo(id,next,next.AfterRevision!);
        var inverse=store.Load(id);
        Check(inverse.Items.Single() is {Cost:5,Desc:"造成伤害。"} &&
            inverse.AncientScenes.Single() is {BoxX:7,BoxY:0,BoxScale:86},"非相邻撤销未按字段覆盖");
        log.WriteLine("PASS non-adjacent undo with same-field overwrite: restored description and boxY only; Cost=5 and boxScale=86 retained");
    }

    static async Task Revisions(TextWriter log,string dir,GameDecompiler game,ProjectStore store)
    {
        const string id="RevisionLab";
        var original=new Project{Id=id,Items=[Card("Arc",Artwork.Relic)],AncientScenes=[new(){Act=1}]};
        var r1=store.Save(original,null).Revision;
        var (editor,_)=store.ReadLatest(id);
        var ai=store.Load(id);
        ai.AncientScenes.Single().Avatar=Artwork.Card;
        ai.Items[0].Desc="保留 AI 文案";
        ai.Items.Add(Card("Echo",Artwork.Card));
        var r2=store.Save(ai,r1).Revision;
        var stale=store.ReadVersion(id,r1);
        Check(stale.Revision==r2 && stale.Project.Items.Count==2,"旧版本读取未返回最新工程");
        var noChange=store.Save(editor,r1,game);
        Check(noChange.Revision==r2 && noChange.Merged?.Items.Count==2,"空增量覆盖了 AI 写入");
        editor.Items[0].Cost=4;
        editor.AncientScenes.Single().BoxX=13;
        var r3=store.Save(editor,r1,game);
        Check(r3.Revision!=r2 && r3.Merged is {} merged && merged.Items.Count==2 &&
            merged.Items[0] is {Cost:4,Desc:"保留 AI 文案"} && merged.AncientScenes.Single().BoxX==13 &&
            merged.AncientScenes.Single().Avatar==Artwork.Card && Encode(merged)==Encode(store.Load(id)),"旧版本保存未返回合并结果");
        editor.Items.Clear();r3.Merged!.Items.Clear();
        Check(store.Load(id).Items.Count==2 && store.Sync(id,r3.Revision).Project==null,"缓存暴露可写对象");
        var quick=StudioPatch.DeepCopy(original);
        quick.Items.Clear();
        var deleted=store.Save(quick,r1);
        Check(deleted.Merged!.Items.Single().Id=="Echo" && deleted.Merged.AncientScenes.Single().BoxX==13,"快捷删除丢失新条目");
        log.WriteLine("PASS stale R1 read, no-op, save to R3, deep-copy isolation and quick deletion preserve concurrent image, item and fields");

        var expected=store.Snapshot(id);
        var fresh=store.Load(id);
        fresh.Description="外部更新";
        string path=Path.Combine(dir,"projects",id+".json");
        File.WriteAllText(path,Encode(fresh));
        var external=store.Sync(id,deleted.Revision);
        Check(external.Project?.Description==fresh.Description && external.Revision==Hash(path),"外部更新后热缓存未失效");
        var update=ProjectStore.FromSnapshot(expected);
        update.Author="本地作者";
        store.Commit(id,expected,JsonSerializer.SerializeToUtf8Bytes(update,Json));
        Check(store.Load(id) is {Author:"本地作者",Description:"外部更新"},"旧版 Commit 覆盖其他字段");
        log.WriteLine("PASS disk metadata invalidation, stale byte Commit merged with external writer");

        var (basis,revision)=store.ReadLatest(id);
        var candidate=StudioPatch.DeepCopy(basis);
        candidate.Items[0].Desc="模型结果";
        var user=store.Load(id);
        user.Items[0].Cost=2;
        store.Save(user);
        int calls=0;
        var before=Path.Combine(dir,"publish.before");
        async Task Verify(Project check)
        {
            Check(check.Items[0].Cost==2+calls && check.Items[0].Desc=="模型结果","重算未读取最新工程");
            await Task.Yield();
            if(++calls<3){user.Items[0].Cost++;store.Save(user);}
        }
        var saved=await store.PublishRebased(basis,revision,candidate,StudioPatch.Diff(basis,candidate),before,default,Verify);
        Check(calls==3 && saved.Before==Hash(before) && saved.After==Hash(path) && saved.Changes.Single().Field=="desc" &&
            store.Load(id).Items.Single() is {Cost:4,Desc:"模型结果"},"校验期间连续保存导致变基不完整");
        log.WriteLine("PASS two saves during async verification, revalidated third attempt and actual before/after hashes");

        var (old,stamp)=store.ReadLatest(id);
        var changing=store.Load(id);
        for(int n=0;n<12;n++){changing.Name="v"+n;store.Save(changing);}
        old.Author="最近十二版";
        var twelfth=store.Save(old,stamp);
        Check(twelfth.Merged is {Name:"v11",Author:"最近十二版"},"第十二版已被提前淘汰");
        var fallback=store.Save(old,stamp);
        Check(fallback.Revision==Hash(path) && store.Load(id).Name==old.Name &&
            Directory.EnumerateFiles(Path.Combine(dir,"projects","backups"),id+".*.json").Any(f=>Hash(f)==twelfth.Revision),
            "历史淘汰后未保留磁盘备份");
        Check(!store.Delete(id,stamp).Contains(id) && store.Sync(id,stamp)==("",null),"过期删除未清缓存");
        log.WriteLine("PASS 12 historical bases, eviction with exact disk backup, stale project deletion");
    }

    static async Task Local(TextWriter log,string dir,GameDecompiler game,ProjectStore store)
    {
        var p=new Project{Id="QuickImage",Items=[Card("Arc",Artwork.Relic)]};
        store.Save(p);
        var hash=ProjectStore.Revision(store.Snapshot(p.Id));
        var desk=new Desk(dir,game,store,true);
        var samples=new List<long>();
        for(int n=0;n<6;n++)
        {
            var done=await desk.Send(p.Id,hash,"换上这张图并铺满",[Artwork.Card],[]);
            Check(done is {State:"applied",Local:true,Built:false,Tokens:0} && desk.Client.Calls==0 &&
                store.Load(p.Id).Items.Single().Png==Artwork.Card,"直通写入："+done.Reply);
            if(n>0)samples.Add(desk.LastMs);
            await desk.Undo(p.Id,done,done.AfterRevision!);
            Check(ProjectStore.Revision(store.Snapshot(p.Id))==hash,"直通撤销有损");
        }
        var median=samples.Order().ElementAt(2);
        Check(median<50,$"单卡直通提交中位数 {median} ms");
        log.WriteLine($"PASS small direct: send route through atomic commit, zero provider calls, exact undo, warm median {median} ms (<50 ms), samples [{string.Join(", ",samples)}] ms");
    }

    static string Noise(int seed)
    {
        // Real, valid 24-bit PNGs with independent pixel data, not padded Base64 strings.
        using var image=new Bitmap(1536,1536,PixelFormat.Format24bppRgb);
        var rect=new Rectangle(0,0,image.Width,image.Height);
        var bits=image.LockBits(rect,ImageLockMode.WriteOnly,image.PixelFormat);
        var bytes=new byte[bits.Stride*image.Height];
        new Random(seed).NextBytes(bytes);
        Marshal.Copy(bytes,0,bits.Scan0,bytes.Length);
        image.UnlockBits(bits);
        using var buffer=new MemoryStream();
        image.Save(buffer,ImageFormat.Png);
        return Convert.ToBase64String(buffer.GetBuffer(),0,(int)buffer.Length);
    }

    static async Task Large(TextWriter log,string dir,GameDecompiler game,ProjectStore store)
    {
        var p=new Project{Id="LargeFixture",Items=[Card("Arc",Artwork.Relic)]};
        for(int n=0;n<6;n++)p.Items.Add(Card("Full"+n,Noise(n)));
        string id=p.Id;
        store.Save(p);
        string path=Path.Combine(dir,"projects",id+".json");
        var size=new FileInfo(path).Length;
        Check(size>=56*1024*1024,"大工程样本不足");
        string hash=Hash(path);
        double Measure(Action action)
        {
            var timer=Stopwatch.StartNew();
            action();
            return timer.Elapsed.TotalMilliseconds;
        }
        var baseline=Measure(()=>Check(Decode<Project>(Encode(p)).Items.Count==p.Items.Count,"旧序列化往返"));
        var projection=Measure(()=>Check(ReferenceEquals(StudioPatch.DeepCopy(p).Items[1].Png,p.Items[1].Png),"媒体未共享"));
        var coldStore=new ProjectStore(Path.GetDirectoryName(path)!);
        double cold=Measure(()=>Check(coldStore.ReadLatest(id).Revision==hash,"冷加载哈希"));
        var shared=coldStore.ReadLatest(id).Project.Items[1].Png;
        var reads=Enumerable.Range(0,11).Select(_=>Measure(()=>{
            var (copy,revision)=coldStore.ReadLatest(id);
            Check(revision==hash && ReferenceEquals(copy.Items[1].Png,shared),"热读取重复解码");
        })).Order().ToArray();
        Check(reads[5]<5 && coldStore.Sync(id,hash).Project==null,$"热读取中位数 {reads[5]:F3} ms");
        log.WriteLine($"PASS ReadLatest: {size:N0} bytes, cold {cold:F3} ms, hot median of 11 {reads[5]:F3} ms (<5 ms), max {reads[^1]:F3} ms, {cold/reads[5]:F1}x; shared PNG references");
        var changes=new StudioEdit[]{new("card","Arc","png",Encode("图1")){LocalValue=Artwork.Card},
            new("card","Arc","desc",Encode("仅更新本地化说明"))};
        void Verify()
        {
            var candidate=StudioPatch.Apply(p,p,changes);
            var generated=new ModCodeGenerator(game,candidate).Generate(false);
            Check(!ModBuilder.NeedsCompile(game,p,generated) && StudioPatch.Diff(p,candidate).Length==2 &&
                generated.Files.Keys.All(k=>!k.EndsWith(".ctex")),"同源码变更不应打包或启动编译");
        }
        Verify();
        var codeChange=StudioPatch.Apply(p,p,[new("card","Arc","cost","2")]);
        Check(ModBuilder.NeedsCompile(game,p,new ModCodeGenerator(game,codeChange).Generate(false)),"费用变更未触发编译");
        double validation=Enumerable.Range(0,5).Select(_=>Measure(Verify)).Order().ElementAt(2);
        Check(validation<50,$"大工程图文校验中位数 {validation:F2} ms");
        log.WriteLine($"PASS large project: {size:N0} bytes, 6 noise PNGs; JSON round-trip {baseline:F2} ms vs shared-media clone {projection:F2} ms; image + copy patch/validation/source comparison warm median of 5 {validation:F2} ms (<50 ms)");
        var desk=new Desk(dir,game,store,true);
        var done=await desk.Send(id,hash,"换上这张图并铺满",[Artwork.Card],[]);
        long bytes=desk.PostBytes;
        Check(done is {State:"applied",Local:true,Tokens:0,Built:false}&&desk.Client.Calls==0,done.Reply);
        var home=Path.Combine(dir,"studio_tasks",id);
        var sidecars=Directory.GetFiles(home,done.Key+".*");
        Check(sidecars.Length==1 && sidecars[0].EndsWith(".before") && Hash(sidecars[0])==hash &&
            !Directory.EnumerateFiles(Path.Combine(dir,"projects","backups"),id+".*").Any(),"快照重复");
        var clock=Stopwatch.StartNew();
        await desk.Undo(id,done,done.AfterRevision!);
        long undoMs=clock.ElapsedMilliseconds;
        Check(Hash(path)==hash,"大工程撤销字节有变化");
        log.WriteLine($"PASS large direct: send {bytes:N0} bytes (one attachment), local zero tokens, receive through disk commit {desk.LastMs} ms, exact undo {undoMs} ms, one .before, no duplicate backup/build/PCK");
        desk.Client.Answer=new(Encode(new StudioAnswer("文案已改",[changes[1]])),null);
        var copy=await desk.Send(id,hash,"请润色这张牌的叙述",[],[]);
        Check(copy is {State:"applied",Built:false} && desk.PostBytes<2048 && desk.Client.Calls==1,copy.Reply);
        log.WriteLine($"PASS large copy: send {desk.PostBytes} bytes, model stub through disk commit {desk.LastMs} ms, identical generated sources, zero build/PCK");
    }

    static async Task Compile(TextWriter log,string dir,GameDecompiler game)
    {
        // Reference a fixture assembly so the metadata reader sees an external
        // ModInitializerAttribute. Neither load nor execute the resulting DLL.
        string lane=Path.Combine(dir,"checks","lane1");
        string contract=Directory.CreateDirectory(Path.Combine(lane,"generated","Contract")).FullName;
        const string sdk="""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>""";
        File.WriteAllText(Path.Combine(contract,"Contract.csproj"),sdk+"</Project>");
        File.WriteAllText(Path.Combine(contract,"Attribute.cs"),"public sealed class ModInitializerAttribute:System.Attribute { }");
        var sources=new Generated(new(){
            ["Probe.csproj"]=sdk+"""<ItemGroup><ProjectReference Include="../Contract/Contract.csproj" /></ItemGroup></Project>""",
            ["ModEntry.cs"]="[ModInitializer] public static class ModEntry { public static void Init() {} }"
        },new(),"{}");
        var builder=new ModBuilder(game,new ChildRunner(CancellationToken.None),lane);
        Task<BuildResult> Build()=>builder.Build(new Project{Id="Probe"},true,compileOnly:true,generated:sources);
        var first=await Build();
        sources.Sources["ModEntry.cs"]=sources.Sources["ModEntry.cs"].Replace("Init() {}","Init() {} public const int Cost=2;");
        var next=await Build();
        Check(first.Files.Single().Sha256!=next.Files.Single().Sha256 && next.Types.Contains("ModEntry") &&
            first.Log.Contains("--no-restore") && next.Log.Contains("--no-restore") &&
            !Directory.EnumerateFiles(lane,"*.pck",SearchOption.AllDirectories).Any() && !Directory.Exists(Path.Combine(lane,"dist")),
            $"仅编译阶段漏检或写入资源包：{first.Files.Single().Sha256} → {next.Files.Single().Sha256}\n{first.Log}\n{next.Log}");
        log.WriteLine($"PASS compile-only offline SDK fixture: two changed DLLs with verified metadata, --no-restore -warnaserror, no PCK/dist; cold {first.Milliseconds} ms, changed {next.Milliseconds} ms");
    }

    internal static async Task Run(TextWriter log)
    {
        var dir=Directory.CreateDirectory(Cache("checks","workmode-"+Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var game=GameDecompiler.ForUiCheck(dir);
            var store=new ProjectStore(Path.Combine(dir,"projects"));
            await Routes(log,dir,game,store);
            await Revisions(log,dir,game,store);
            await Local(log,dir,game,store);
            await Large(log,dir,game,store);
            await Compile(log,dir,game);
        }
        finally {Directory.Delete(dir,true);}
    }
}
