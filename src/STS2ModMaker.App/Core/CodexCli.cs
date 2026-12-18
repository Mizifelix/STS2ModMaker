using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using static Maker.Core.Workspace;
namespace Maker.Core;

sealed record CodexSettings
{
    internal string? OutputSchema {get;init;}
    public string CodexPath { get; init; }="";
    public string Model { get; init; }="";
    public string ReasoningEffort { get; init; }="low";
    public bool FastMode { get; init; }
    public bool AutoBuild { get; init; }=true;
    public int AutoFixRounds { get; init; }=2;
    public bool GptAutonomy { get; init; }=true;
    public bool AutoDeploy { get; init; }
    public static readonly string[] Efforts=["low","medium","high","xhigh","ultra","max","none"];

    public static CodexSettings Load(string folder)
    {
        string file=Path.Combine(folder,"codex_settings.json");
        var current=File.Exists(file)?Decode<CodexSettings>(File.ReadAllText(file)):new CodexSettings();
        var candidates=new List<string>{current.CodexPath};
        foreach(string dir in (Environment.GetEnvironmentVariable("PATH")??"").Split(';',StringSplitOptions.RemoveEmptyEntries))
            foreach(string filename in new[]{"codex.exe","codex.cmd"})candidates.Add(Path.Combine(dir.Trim('"',' '),filename));
        candidates.Add(Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA")!,@"Programs\OpenAI\Codex\bin\codex.exe"));
        candidates.Add(Path.Combine(Environment.GetEnvironmentVariable("APPDATA")!,@"npm\codex.cmd"));
        return current with { CodexPath=candidates.FirstOrDefault(ValidPath)??"" };
    }
    internal static bool ValidPath(string path)=>Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\") &&
        Path.GetFileName(path).ToLowerInvariant() is "codex.exe" or "codex.cmd" && File.Exists(path);
    public void Check()
    {
        if(!ValidPath(CodexPath)) throw new ArgumentException("未找到 Codex CLI，请在设置中选择本机 codex.exe 或 codex.cmd 的绝对路径。");
        if(Model!=""&&!Regex.IsMatch(Model,@"\A[A-Za-z0-9][A-Za-z0-9._/:-]{0,159}\z"))throw new ArgumentException("模型名格式不正确");
        if(!Efforts.Contains(ReasoningEffort)||AutoFixRounds is <0 or >2)throw new ArgumentException("思考档位或修复次数无效");
        if(AutoDeploy && !AutoBuild)throw new ArgumentException("自动部署需要同时启用编译验证");
    }
    public void Save(string folder)
    {
        Check();
        Write(Path.Combine(folder,"codex_settings.json"),Encode(this));
    }
}

record CliStatus(bool Ready,string Label);
record CodexReply(string Text,string? SessionId,long? Tokens=null);
interface ICodexClient
{
    Task<CliStatus> Status(CodexSettings settings,CancellationToken token);
    Task<CodexReply> Ask(CodexSettings settings,string prompt,Action<string> activity,CancellationToken token);
}

sealed class CodexCli(string folder) : ICodexClient
{
    static readonly UTF8Encoding Utf8=new(false);
    readonly object schemaGate=new();
    public const string LoginHint="Codex 尚未登录。请在本机终端运行 codex login，完成后在设置中测试连接并启用。";
    public static ProcessStartInfo Command(string path,IEnumerable<string> args)
    {
        var start=new ProcessStartInfo(path){WorkingDirectory=Root,CreateNoWindow=true,UseShellExecute=false,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardInputEncoding=Utf8,StandardOutputEncoding=Utf8,StandardErrorEncoding=Utf8};
        if(path.EndsWith(".cmd",StringComparison.OrdinalIgnoreCase))
        {
            // Only the npm shim needs cmd. No chat text ever appears in the argument list.
            var values=new[]{path}.Concat(args).Select(s=>s.Replace('"','\'')).ToArray();
            if(values.Any(s=>s.IndexOfAny(['%','!','&','|','^','<','>','\n','\r'])>=0))throw new ArgumentException("该 .cmd 路径含特殊字符，请改用原生 codex.exe");
            start.FileName=Path.Combine(Environment.SystemDirectory,"cmd.exe");
            start.Arguments="/d /s /v:off /c \""+string.Join(" ",values.Select(s=>"\""+s+"\""))+"\"";
        }
        else foreach(string arg in args)start.ArgumentList.Add(arg);
        return start;
    }

    internal static async Task<(int Code,string Error)> Pipe(ProcessStartInfo start,string input,Action<string> line,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var p=Process.Start(start)!;
        Track(p.Id);
        void Kill()
        {
            try { if(!p.HasExited)p.Kill(entireProcessTree:true); }
            catch(InvalidOperationException) when(p.HasExited) { }
        }
        using var cancel=token.Register(Kill);
        var error=p.StandardError.ReadToEndAsync();
        async Task Output()
        {
            while(await p.StandardOutput.ReadLineAsync() is string s)line(s);
        }
        var stdout=Output();
        try
        {
            try
            {
                await p.StandardInput.WriteAsync(input.AsMemory(),token);
                p.StandardInput.Close();
            }
            catch(IOException) when(!token.IsCancellationRequested)
            {
                // A CLI argument error can close stdin before the prompt is fully written.
                if(!p.WaitForExit(1500) || p.ExitCode==0)throw;
            }
            await p.WaitForExitAsync();
            await stdout;
            token.ThrowIfCancellationRequested();
            return (p.ExitCode,await error);
        }
        catch(IOException) when(token.IsCancellationRequested){throw new OperationCanceledException(token);}
        finally { Kill(); await p.WaitForExitAsync(); }
    }

    ProcessStartInfo Local(CodexSettings settings,params string[] args)
    {
        settings.Check();
        var info=Command(settings.CodexPath,args);
        // The installed CLI owns authentication. Never inspect, export or copy login data.
        info.Environment["CODEX_SQLITE_HOME"]=Directory.CreateDirectory(Path.Combine(folder,"codex_runtime")).FullName;
        info.Environment["CODEX_LOG_DIR"]=info.Environment["CODEX_SQLITE_HOME"];
        info.Environment["PATH"]=Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE")!,".dotnet","tools")+";"+info.Environment["PATH"];
        return info;
    }
    public async Task<CliStatus> Status(CodexSettings settings,CancellationToken token)
    {
        if(settings.CodexPath=="")return new(false,"未找到 Codex CLI，请设置本机路径。");
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        var probe=Local(settings,"login","status");
        try {return await LoginStatus(probe,limit.Token);}
        catch(OperationCanceledException) when(!token.IsCancellationRequested){return new(false,"Codex 登录检查超时，请在终端检查 codex login status。");}
    }

    internal static async Task<CliStatus> LoginStatus(ProcessStartInfo probe,CancellationToken token)
    {
        var lines=new StringBuilder();
        var (code,error)=await Pipe(probe,"",s=>lines.AppendLine(s),token);
        if(code==0)return new(true,"已就绪");
        return new(false,(lines+error).Contains("not logged",StringComparison.OrdinalIgnoreCase)?LoginHint:$"Codex 登录检查失败（退出码 {code}）。请检查路径或在终端运行 codex login status。");
    }

    internal static string[] Arguments(CodexSettings s,string schema,string result) =>
        ["exec","-s","read-only","--skip-git-repo-check","--ephemeral","--ignore-user-config","--disable","shell_tool","--disable","unified_exec","--disable","shell_snapshot","--disable","plugins","--json","--color","never",
         "-c","approval_policy=\"never\"",..(s.Model==""?Array.Empty<string>():new[]{"-m",s.Model}),
         ..(s.ReasoningEffort=="none"?Array.Empty<string>():new[]{"-c",$"model_reasoning_effort=\"{s.ReasoningEffort}\""}),
         ..(s.FastMode?new[]{"-c","service_tier=\"fast\"","--enable","fast_mode"}:Array.Empty<string>()),
         "--output-schema",schema,"-o",result,"-"];

    public async Task<CodexReply> Ask(CodexSettings settings,string prompt,Action<string> activity,CancellationToken token)
    {
        var dir=Directory.CreateDirectory(Path.Combine(folder,"codex_runtime")).FullName;
        string path=Path.Combine(dir,Guid.NewGuid().ToString("N")+".json");
        string schema=Path.Combine(folder,"codex_schema.json");
        if(settings.OutputSchema is {} scoped)
        {
            string key=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(scoped)));
            schema=Path.Combine(dir,"schema-"+key+".json");
            lock(schemaGate)
                if(!File.Exists(schema)||File.ReadAllText(schema)!=scoped)Write(schema,scoped);
        }
        var start=Local(settings,Arguments(settings,schema,path));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120));
        try {return await Exchange(start,prompt,path,activity,deadline.Token);}
        catch(OperationCanceledException) when(!token.IsCancellationRequested)
        {
            throw new TimeoutException("本轮 CLI 超过 120 秒，已停止此进程。需求保留；可分栏拆分机制，或用「先古事件」离线导入。");
        }
    }
    internal static async Task<CodexReply> Exchange(ProcessStartInfo start,string prompt,string path,Action<string> activity,CancellationToken token)
    {
        string? session=null;
        long? tokens=null;
        string problem="";
        void OnLine(string s)
        {
            if(!s.StartsWith('{'))return;
            JsonDocument doc;
            try {doc=JsonDocument.Parse(s);} catch(JsonException){return;}
            using(doc)
            {
                var e=doc.RootElement;
                if(!e.TryGetProperty("type",out var type))return;
                switch(type.GetString())
                {
                    case "thread.started":
                        if(e.TryGetProperty("thread_id",out var id)&&Guid.TryParse(id.GetString(),out var uuid))session=uuid.ToString();
                        activity("会话已建立");break;
                    case "turn.started":activity("正在理解需求与上下文");break;
                    case "item.started":
                    case "item.completed":
                        if(e.TryGetProperty("item",out var item)&&item.TryGetProperty("type",out var k))
                            activity(k.GetString() switch {
                                "command_execution"=>"正在查阅本地资料与 API",
                                "agent_message"=>"正在整理结构化变更",
                                _=>"正在分析机制与模型依赖"
                            });
                        break;
                    case "turn.completed":
                        if(e.TryGetProperty("usage",out var usage) && usage.ValueKind==JsonValueKind.Object &&
                            usage.TryGetProperty("input_tokens",out var input) && usage.TryGetProperty("output_tokens",out var output))
                            tokens=input.GetInt64()+output.GetInt64();
                        activity("已收到结构化答复");break;
                    case "turn.failed":
                        if(e.TryGetProperty("error",out var err)&&err.TryGetProperty("message",out var msg))problem=msg.GetString()!;
                        break;
                }
            }
        }
        try
        {
            var (exit,stderr)=await Pipe(start,prompt,OnLine,token);
            if(exit!=0||!File.Exists(path))
            {
                string detail=problem.Length>0?problem:string.Join("\n",stderr.Split('\n').Where(x=>!x.StartsWith("WARNING:")).TakeLast(5)).Trim();
                if(Regex.IsMatch(detail,"not logged|authentication required|unauthorized|401",RegexOptions.IgnoreCase))throw new InvalidOperationException(LoginHint);
                detail=Regex.Replace(detail,@"(?i)(bearer\s+|sk-)[^\s]+","[已隐藏]");
                throw new InvalidOperationException($"Codex 未返回结果（退出码 {exit}）。请核对网络、模型、思考档位和快速模式。\n"+detail[..Math.Min(detail.Length,1000)]);
            }
            return new(await File.ReadAllTextAsync(path,Utf8,token),session,tokens);
        }
        finally {File.Delete(path);}
    }
}
