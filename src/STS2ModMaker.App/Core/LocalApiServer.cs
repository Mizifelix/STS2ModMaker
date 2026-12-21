using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using static Maker.Core.Workspace;
namespace Maker.Core;

sealed class LocalApiServer(GameDecompiler game,ProjectStore store,ModBuilder builder,CodexAssistant codex,Func<string,Project?,object?>? desktop) : IDisposable
{
    readonly HttpListener listener=new();
    TcpListener? sockets;
    public string Transport { get; private set; }="HttpListener";
    public string Origin {get;private set;}="";
    public void Start()
    {
        using var probe = new TcpListener(IPAddress.Loopback,0);
        probe.Start();
        Origin="http://127.0.0.1:"+((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        listener.Prefixes.Add(Origin+"/");
        try { listener.Start(); }
        catch(HttpListenerException e) when(e.ErrorCode is 6 or 5 or 50)
        {
            Transport="TcpListener (HttpListener Win32="+e.ErrorCode+")";
            sockets=new TcpListener(IPAddress.Loopback,0);
            sockets.Start();
            Origin="http://127.0.0.1:"+((IPEndPoint)sockets.LocalEndpoint).Port;
            _=Accept(sockets);
            return;
        }
        _=Listen();
    }
    async Task Listen()
    {
        try
        {
            while(listener.IsListening)
            {
                var context=await listener.GetContextAsync();
                _=Task.Run(()=>Serve(context));
            }
        }
        catch(Exception e) when (!listener.IsListening && e is HttpListenerException or ObjectDisposedException) { }
    }

    async Task Accept(TcpListener server)
    {
        try
        {
            while(true)
            {
                var client=await server.AcceptTcpClientAsync();
                _=Task.Run(()=>SocketRequest(client));
            }
        }
        catch(Exception e) when(e is SocketException or ObjectDisposedException && sockets==null) { }
    }

    const string Policy="default-src 'self'; connect-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; frame-ancestors 'none'; base-uri 'none'; object-src 'none'";
    const int MaxBody=256*1024*1024;
    static (string,string) Asset(string path)=>path switch {
        "/" or "/index.html"=>("index.html","text/html"),"/app.js"=>("app.js","text/javascript"),"/providers.js"=>("providers.js","text/javascript"),"/assistant.js"=>("assistant.js","text/javascript"),"/assistant.css"=>("assistant.css","text/css"),
        "/workbench.css"=>("workbench.css","text/css"),"/workbench.js"=>("workbench.js","text/javascript"),
        "/imageDesk.css"=>("imageDesk.css","text/css"),"/imageDesk.js"=>("imageDesk.js","text/javascript"),
        "/sceneMotion.css"=>("sceneMotion.css","text/css"),"/sceneMotion.js"=>("sceneMotion.js","text/javascript"),
        "/live.css"=>("live.css","text/css"),"/live.js"=>("live.js","text/javascript"),
        "/autofit.css"=>("autofit.css","text/css"),"/autofit.js"=>("autofit.js","text/javascript"),
        "/ancientStudio.css"=>("ancientStudio.css","text/css"),"/ancientStudio.js"=>("ancientStudio.js","text/javascript"),
        "/ancients.css"=>("ancients.css","text/css"),"/ancients.js"=>("ancients.js","text/javascript"),
        "/gallery.css"=>("gallery.css","text/css"),"/gallery.js"=>("gallery.js","text/javascript"),
        "/marquee.css"=>("marquee.css","text/css"),"/marquee.js"=>("marquee.js","text/javascript"),
        "/composer.css"=>("composer.css","text/css"),"/composer.js"=>("composer.js","text/javascript"),
        "/speed.css"=>("speed.css","text/css"),"/speed.js"=>("speed.js","text/javascript"),
        "/library.css"=>("library.css","text/css"),"/tasks.js"=>("tasks.js","text/javascript"),"/tasks.css"=>("tasks.css","text/css"),
        "/focus.js"=>("focus.js","text/javascript"),"/focus.css"=>("focus.css","text/css"),
        "/studio.js"=>("studio.js","text/javascript"),"/events.js"=>("events.js","text/javascript"),"/studio.css"=>("studio.css","text/css"),
        "/style.css"=>("style.css","text/css"),_=>("","")};
    bool Allowed(string? host,string? origin,bool api,string method,string? studio)=>
        host==Origin[7..] && (origin==null||origin==Origin) && (!api || method=="POST" && origin==Origin && studio=="1");

    // HTTP.sys is unavailable in some restricted Windows sessions. One loopback request per connection.
    async Task SocketRequest(TcpClient client)
    {
        using var socket=client;
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(120));
        var ct=timeout.Token;
        using var stream=client.GetStream();
        async Task Send(int status,string type,byte[] data)
        {
            byte[] header=Encoding.ASCII.GetBytes($"HTTP/1.1 {status} {(status==200?"OK":"Error")}\r\nConnection: close\r\nContent-Length: {data.Length}\r\nContent-Type: {type}; charset=utf-8\r\nX-Content-Type-Options: nosniff\r\nContent-Security-Policy: {Policy}\r\nCache-Control: no-store\r\n\r\n");
            await stream.WriteAsync(header,ct);
            await stream.WriteAsync(data,ct);
        }
        Task Reply(int status,object? data)=>Send(status,"application/json",JsonSerializer.SerializeToUtf8Bytes(data,Json));
        try
        {
            byte[] header=new byte[16384];
            int n=0,split;
            do
            {
                int read=await stream.ReadAsync(header.AsMemory(n),ct);
                if(read==0) return;
                n+=read;
                split=header.AsSpan(0,n).IndexOf("\r\n\r\n"u8);
            } while(split<0);
            string[] lines=Encoding.ASCII.GetString(header,0,split).Split("\r\n");
            string[] req=lines[0].Split(' ');
            if(req.Length!=3)return;
            var headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(string line in lines.Skip(1))
            {
                var colon=line.IndexOf(':');
                if(colon<1 || !headers.TryAdd(line[..colon],line[(colon+1)..].Trim()))return;
            }
            string path=req[1].Split('?')[0];
            bool api=path.StartsWith("/api/",StringComparison.Ordinal);
            if(!Allowed(headers.GetValueOrDefault("Host"),headers.GetValueOrDefault("Origin"),api,req[0],headers.GetValueOrDefault("X-Studio")))
            {await Reply(403,new{error="拒绝非同源请求"});return;}
            if(!api)
            {
                var (file,type)=Asset(path);
                if(file.Length==0) {await Reply(404,"未找到");return;}
                await Send(200,type,Resource("web/"+file));return;
            }
            int used=n-split-4;
            if(headers.ContainsKey("Transfer-Encoding") || !int.TryParse(headers.GetValueOrDefault("Content-Length"),out int size) || size<used || size>MaxBody)
            {await Reply(413,new{error="请求长度无效或超过 256 MiB"});return;}
            var data=new byte[size];
            Array.Copy(header,split+4,data,0,used);
            await stream.ReadExactlyAsync(data.AsMemory(used),ct);
            object? result;
            try
            {
                using var doc=JsonDocument.Parse(data);
                result=await Route(path[5..],doc.RootElement);
            }
            catch(Exception e){await Reply(400,new{error=e.Message});return;}
            await Reply(200,result);
        }
        catch(Exception e) when(e is IOException or OperationCanceledException) { /* Client disconnected. */ }
    }
    async Task Serve(HttpListenerContext c)
    {
        var req=c.Request;
        var res=c.Response;
        res.Headers["Cache-Control"]="no-store";
        res.Headers["X-Content-Type-Options"]="nosniff";
        res.Headers["Content-Security-Policy"]=Policy;
        string path=req.Url!.AbsolutePath;
        string? origin=req.Headers["Origin"];
        bool api=path.StartsWith("/api/",StringComparison.Ordinal);
        async Task Send(int status,string type,byte[] body)
        {
            res.StatusCode=status;
            res.ContentType=type;
            res.ContentLength64=body.Length;
            await res.OutputStream.WriteAsync(body);
        }
        Task Reply(int status,object? value)=>Send(status,"application/json; charset=utf-8",JsonSerializer.SerializeToUtf8Bytes(value,Json));
        try
        {
            if(!Allowed(req.UserHostName,origin,api,req.HttpMethod,req.Headers["X-Studio"]))
            { await Reply(403,new {error="拒绝非同源请求"});return; }
            if(!api)
            {
                var value=Asset(path);
                if(value.Item1=="") {await Reply(404,"未找到");return;}
                await Send(200,value.Item2+"; charset=utf-8",Resource("web/"+value.Item1));
                return;
            }
            if(req.ContentLength64 is <0 or > MaxBody) {await Reply(413,new{error="请求长度无效或超过 256 MiB"});return;}
            object? data;
            try
            {
                using var doc=await JsonDocument.ParseAsync(req.InputStream);
                data=await Route(path[5..],doc.RootElement);
            }
            catch(Exception e) {await Reply(400,new{error=e.Message});return;}
            await Reply(200,data);
        }
        catch(Exception e) when (e is HttpListenerException or IOException or ObjectDisposedException) { /* Client closed the view. */ }
        finally { res.Close(); }
    }

    async Task<object?> Route(string name,JsonElement body)
    {
        string Field(string key)=>body.GetProperty(key).GetString()!;
        Project Current()=>name is "ancientCatalog" or "preview" && !body.TryGetProperty("project",out _)?
            store.ReadLatest(Id(Field("id"))).Project:body.GetProperty("project").Deserialize<Project>(Json)!;
        string? Revision()=>body.TryGetProperty("revision",out var stamp)?stamp.GetString()??throw new ArgumentException("缺少工程版本"):null;
        object? Action(string type,Project? project=null)
        {
            if(desktop==null) throw new InvalidOperationException("自检禁止系统操作和部署");
            return desktop(type,project);
        }
        if(name.StartsWith("codex/",StringComparison.Ordinal))return await codex.Route(name[6..],body);
        if(codex.Busy && name is "delete" or "build" or "deploy" or "quickReplace" or "refresh" or "ancientPlay" or "ancientValidate" or "ancientRestore" or "ancientParkCopies")
            throw new InvalidOperationException("请等助手完成，或先停止本轮生成。");
        switch(name)
        {
            case "designTrack":return SceneDesign.Track(Field("layer"),Field("style"),body.GetProperty("count").GetInt32(),
                body.GetProperty("duration").GetDouble(),body.GetProperty("loop").GetBoolean(),body.GetProperty("strength").GetDouble());
            case "designFrames":return ActionFrames.Render(Field("png"),Field("action"),body.GetProperty("count").GetInt32());
            case "motionRead":case "motionSave":case "motionOpen":case "motionInit":{
                string root=CharacterAssets.Ensure(desktop==null?Cache("checks","projects"):Local("projects"),Field("projectId"),Field("hero"),
                    name=="motionInit"?body.GetProperty("motion").Deserialize<CharacterMotion>(Json):null);
                if(name=="motionRead")return CharacterAssets.Read(root);
                if(name=="motionSave")CharacterAssets.Save(root,body.GetProperty("motion").Deserialize<CharacterMotion>(Json)!,Field("slot"));
                if(name=="motionOpen")
                {
                    if(desktop==null)throw new InvalidOperationException("自检禁止启动资源管理器");
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe"){ArgumentList={root},UseShellExecute=false});
                }
                return root;
            }
            case "catalog":return game.Catalog();
            case "ancientCheck":
                if(desktop==null)throw new InvalidOperationException("自检禁止读取个人游戏记录");
                var design=Current();
                ProjectCompletion.Apply(design,game);
                return AncientPlay.Verify(design);
            case "ancientPreflight":
                if(desktop==null)throw new InvalidOperationException("自检禁止读取个人模组");
                return AncientPlay.InspectMods(Path.Combine(Game,"mods"),Field("projectId"));
            case "ancientParkCopies":
                if(desktop==null)throw new InvalidOperationException("自检禁止切换模组");
                return AncientPlay.ParkDesktop(Field("projectId"),Field("modStamp"));
            case "ancientRestore":
                if(desktop==null)throw new InvalidOperationException("自检禁止切换模组");
                return AncientPlay.Restore(Field("projectId"),Field("modStamp"));
            case "ancientPlay":case "ancientValidate":
                if(desktop==null)throw new InvalidOperationException("自检禁止系统操作和部署");
                return await AncientPlay.Validate(builder,Current(),store,Field("modStamp"),body.GetProperty("pauseProject").GetBoolean());

            case "ancientPick":return GameDecompiler.AncientPick(Id(Field("projectId")),Field("id"));
            case "artFit":
            {
                string png=Field("png");
                if(png.Length>32*1024*1024)throw new InvalidDataException("图片超过 24 MiB");
                var fit=body.GetProperty("fit").Deserialize<ArtFit>(Json);
                ArtFit.Check(fit);
                return Convert.ToBase64String(ArtFitter.Fit(Convert.FromBase64String(png),Field("kind"),fit!));
            }
            case "ancientCatalog":return game.AncientCatalog(Current());
            case "refresh":await game.RefreshSources();return game.Catalog();
            case "projects":return store.List();
            case "load":return store.Load(Field("id"));
            case "projectSync":{
                var (revision,loaded)=store.Sync(Field("id"),Revision());
                return new{revision,project=loaded,canInspect=desktop!=null};
            }
            case "new":return new Project{Id=Id(Field("id")),Name=Field("id")};
            case "sample":return Defaults.Showcase();
            case "save":{
                var candidate=Current();
                // Delete/undo stores the exact editor state. Completion would recreate dangling references.
                bool quickEdit=body.TryGetProperty("quickEdit",out var quick)&&quick.GetBoolean();
                var expected=Revision();
                if(quickEdit&&expected==null)throw new ArgumentException("快捷编辑缺少工程版本");
                // Completion must run after the user's delta has been rebased onto the latest AI edits.
                var (ids,revision,completed)=store.Save(candidate,expected,quickEdit?null:game);
                if(body.TryGetProperty("sync",out var sync)&&sync.GetBoolean())return new{ids,completed,revision};
                return ids;
            }
            case "delete":return store.Delete(Field("id"),Revision());
            case "source":return await game.Source(Field("full"));
            case "clone":return await game.Clone(Field("full"));
            case "search":return game.Search(Field("kind"),Field("query"),body.GetProperty("offset").GetInt32());
            case "texture":
                string art=Field("art");
                if(!game.Cards.Contains(art)&&!game.Relics.Contains(art)&&!game.Events.Contains(art)&&!game.Potions.Contains(art)&&!game.Characters.Contains(art)) throw new ArgumentException("非图像资源");
                return game.Archive.Preview(art);
            case "preview":
                var p=Current();
                var output=new ModCodeGenerator(game,p).Generate(false);
                return new{sources=output.Sources,manifest=output.Manifest,localization=output.Files.ToDictionary(x=>x.Key,x=>Encoding.UTF8.GetString(x.Value))};
            case "quickReplace":{
                bool Flag(string key)=>body.TryGetProperty(key,out var value)&&value.GetBoolean();
                var editor=body.TryGetProperty("project",out _)?Current():null;
                string id=Id(body.TryGetProperty("id",out _)?Field("id"):editor?.Id??throw new ArgumentException("请选择要替换的工程。"));
                var (result,revision)=await codex.QuickReplace(id,Flag("closeGame"),Flag("launchGame"),CancellationToken.None,editor,Revision());
                return new{result.Locked,result.Message,result.Milliseconds,result.PackSkipped,result.Build,revision};
            }
            case "build":return await builder.Build(Current(),testOnly:desktop==null);
            case "log":return builder.Log;
            case "deploymentReview":{
                if(desktop==null)throw new InvalidOperationException("自检禁止读取个人模组");
                var expected=Current();
                ProjectCompletion.Apply(expected,game);
                return await builder.Review(expected);
            }
            case "deploy":
                var project=Current();
                if(desktop==null) throw new InvalidOperationException("自检禁止部署");
                ProjectCompletion.Apply(project,game);
                return await builder.Deploy(project,Field("stamp"));
            case "setup":case "import":case "png":case "game":case "mods":return Action(name);
            case "export":case "exportPng":case "dist":case "generated":return Action(name,Current());
            default:throw new ArgumentException("未知操作："+name);
        }
    }
    public void Dispose()
    {
        Interlocked.Exchange(ref sockets,null)?.Stop();
        listener.Close();
    }
}
