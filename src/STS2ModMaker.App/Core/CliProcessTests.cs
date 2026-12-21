using System.Diagnostics;
using System.Text;
using static Maker.Core.Workspace;

namespace Maker.Core;

// Only the workshop EXE is launched, never a provider, shell or game. Each hanging
// probe owns a second process so killing only the immediate CLI process fails the test.
static class CliProcessTests
{
    static string Marker(Guid run)=>Cache("checks",$"cli-{run:N}.pid");
    static ProcessStartInfo Command(string scenario,Guid run)=>
        CodexCli.Command(Environment.ProcessPath!,["--codex-offline-probe",scenario,run.ToString("N")]);

    internal static int Probe(string scenario,Guid run)
    {
        string marker=Marker(run);
        if(!File.Exists(marker))return 41;
        if(scenario=="leaf")
        {
            // Self-expire if the test host itself crashes.
            for(int i=0;i<150 && File.Exists(marker);i++)Thread.Sleep(100);
            return 42;
        }
        using var child=Process.Start(Command("leaf",run))!;
        Track(child.Id);
        using var output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true};
        using var error=new StreamWriter(Console.OpenStandardError(),new UTF8Encoding(false)){AutoFlush=true};
        // The policy case never reads stdin: a large prompt must not block the error pump.
        if(scenario!="policy")Console.OpenStandardInput().CopyTo(Stream.Null);
        // Ask allocates its own output name. Only accept the UUID, never a supplied path.
        string result=scenario=="host-warning"
            ?Cache("checks",$"cli-{run:N}","codex_runtime",Guid.ParseExact(File.ReadAllText(marker),"N").ToString("N")+".json")
            :Path.ChangeExtension(marker,"json");
        // Use the same monotonic clock across the two processes; exclude process startup.
        using(var stamp=new BinaryWriter(File.Open(marker,FileMode.Truncate,FileAccess.Write,FileShare.Read)))
        {
            stamp.Write(Environment.ProcessId);
            stamp.Write(child.Id);
            stamp.Write(Stopwatch.GetTimestamp());
        }
        switch(scenario)
        {
            case "policy":
                error.Write("ERROR codex_core::tools::router: exec_command failed: CreateProcess Rejected(blocked by ");
                Thread.Sleep(10);
                error.Write("policy)"); // No newline, and the child keeps the stream open.
                break;
            case "host-warning":
                output.WriteLine("""{"type":"item.completed","item":{"id":"item_0","type":"error","message":"Code Mode is unavailable because code-mode host is disabled."}}""");
                output.WriteLine("""{"type":"turn.started"}""");
                goto case "success";
            case "success":
                error.WriteLine("WARNING: offline test");
                output.WriteLine("""{"type":"item.completed","item":{"type":"agent_message","phase":"commentary","text":"完成核对 token=PRIVATE_TEST"}}""");
                Write(result,"""{"reply":"检查完毕","edits":[],"iconJobs":[]}""");
                output.WriteLine("""{"type":"turn.completed","usage":{"input_tokens":13,"output_tokens":8}}""");
                return 0; // Confirm orphan cleanup after a normal parent exit.
            case "auth":error.WriteLine("ERROR Authentication Required");break;
            case "login":error.WriteLine("Not logged in");break;
            case "item-policy":
                output.WriteLine("""{"type":"item.started","item":{"type":"error","message":"blocked by policy token=PRIVATE_TEST"}}""");
                break;
            case "item-auth":
                output.WriteLine("""{"type":"item.updated","item":{"type":"error","message":"Authentication required token=PRIVATE_TEST"}}""");
                break;
            case "image-error":
                output.WriteLine("""{"type":"item.completed","item":{"type":"error","message":"image_gen.imagegen: code-mode host is disabled token=PRIVATE_TEST"}}""");
                return 0; // No result file: surface the saved diagnostic.
            case "turn-failed":
                output.WriteLine("""{"type":"item.completed","item":{"type":"error","message":"code-mode host is disabled"}}""");
                output.WriteLine("""{"type":"turn.failed","error":{"message":"final-error token=PRIVATE_TEST"}}""");
                break;
            case "nonzero":
                output.WriteLine("""{"type":"item.completed","item":{"type":"error","message":"model-error api_key=PRIVATE_TEST"}}""");
                Write(result,"""{"reply":"不应使用"}""");
                return 17;
            case "cancel":output.WriteLine("""{"type":"turn.started"}""");break;
            case "idle":
                output.WriteLine("""{"type":"item.completed","item":{"id":"1","type":"agent_message","phase":"commentary","text":"正在核对费用"}}""");
                output.WriteLine("""{"type":"item.started","item":{"id":"2","type":"command_execution","command":"ilspycmd -t Example sts2.dll"}}""");
                break;
            default:return 43;
        }
        for(int i=0;i<100 && File.Exists(marker);i++)
        {
            if(scenario=="idle")
                output.WriteLine("""{"type":"item.updated","item":{"id":"2","type":"command_execution","command":"ilspycmd -t Example sts2.dll","status":"in_progress"}}""");
            Thread.Sleep(100);
        }
        return 44;
    }

    static void VerifyExited(int pid)
    {
        Process process;
        try {process=Process.GetProcessById(pid);}
        catch(ArgumentException){return;} // Already reaped.
        using(process)
            if(!process.WaitForExit(1000))throw new InvalidDataException($"CLI probe left process {pid} running");
    }

    internal static async Task Run(TextWriter log)
    {
        foreach(string scenario in new[]{"policy","auth","login","item-policy","item-auth","image-error","turn-failed","nonzero","cancel","idle","success","host-warning"})
        {
            var run=Guid.NewGuid();
            string marker=Marker(run);
            using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(7));
            List<string> events=[];
            void Progress(string message)
            {
                events.Add(message);
                if(scenario=="cancel")stop.Cancel();
            }
            async Task<CodexReply> Vision()
            {
                string dir=Cache("checks",$"cli-{run:N}");
                var settings=new CodexSettings{Model="gpt-6.3-astra",ReasoningEffort="medium",
                    OutputSchema=StudioPrompt.Schema,InputImages=[Artwork.Relic]};
                var cli=new CodexCli(dir,GameDecompiler.ForCheck());
                try
                {
                    var answer=await cli.Ask(settings,"调整优化对话框位置 头像的话是这个图给我做这个角色头像",Progress,stop.Token,args=>{
                        int index=Array.IndexOf(args,"-i");
                        if(index<0 || Convert.ToBase64String(File.ReadAllBytes(args[index+1]))!=Artwork.Relic)
                            throw new InvalidDataException("CLI -i lost the attachment");
                        File.WriteAllText(marker,Path.GetFileNameWithoutExtension(args[^2]));
                        return Command(scenario,run);
                    });
                    if(Directory.EnumerateFiles(dir,"*.png",SearchOption.AllDirectories).Any())
                        throw new InvalidDataException("CLI input image was not cleaned up");
                    return answer;
                }
                finally {Directory.Delete(dir,true);}
            }
            File.WriteAllText(marker,"");
            try
            {
                try
                {
                    string input=scenario=="policy"?new string('测',100000):"offline";
                    var response=scenario=="host-warning"?await Vision():
                        await CodexCli.Exchange(Command(scenario,run),input,Path.ChangeExtension(marker,"json"),
                            Progress,scenario=="idle"?1:120,stop.Token);
                    if(scenario is not ("success" or "host-warning"))throw new InvalidDataException("Expected process failure: "+scenario);
                    if(scenario=="host-warning" && (!events[0].StartsWith("CLI 提示：Code Mode is unavailable") ||
                        !events[1].Contains("正在理解") || !events[^1].Contains("已收到结构化答复")))
                        throw new InvalidDataException("Startup warning interrupted CodexCli.Ask");
                    if(response.Tokens!=21 || StudioPrompt.ReadAnswer(response.Text).Reply!="检查完毕" ||
                        !events.Any(e=>e.Contains("完成核对")))
                        throw new InvalidDataException("CLI result, counters or redaction incorrect");
                }
                catch(InvalidOperationException e) when((scenario is "policy" or "item-policy") && e.Message.Contains("策略")){}
                catch(InvalidOperationException e) when((scenario is "auth" or "login" or "item-auth") && e.Message.Contains(CodexCli.LoginHint)){}
                catch(InvalidOperationException e) when(scenario=="image-error" &&
                    e.Message.Contains("codex-code-mode-host.exe") && !e.Message.Contains("PRIVATE_TEST")){}
                catch(InvalidOperationException e) when(scenario=="turn-failed" && e.Message.Contains("final-error [已隐藏]")){}
                catch(InvalidOperationException e) when(scenario=="nonzero" && e.Message.Contains("退出码 17") &&
                    e.Message.Contains("model-error [已隐藏]")){}
                catch(OperationCanceledException) when(scenario=="cancel" && events.Count>0){}
                catch(TimeoutException e) when(scenario=="idle" && e.Message.Contains("空闲")){}
                long ended=Stopwatch.GetTimestamp();
                if(events.Any(e=>e.Contains("PRIVATE_TEST")))throw new InvalidDataException("Unredacted CLI progress");
                using var stamp=new BinaryReader(File.OpenRead(marker));
                VerifyExited(stamp.ReadInt32());
                VerifyExited(stamp.ReadInt32());
                var latency=Stopwatch.GetElapsedTime(stamp.ReadInt64(),ended);
                if(latency.TotalMilliseconds>2000)
                    throw new InvalidDataException($"CLI probe {scenario} took {latency.TotalMilliseconds:F1} ms");
                if(scenario=="idle" && (latency.TotalMilliseconds<900 || !events.Any(e=>e.Contains("正在核对费用")) ||
                    !events.Any(e=>e.Contains("查阅 sts2.dll") && e.Contains('步') && e.Contains('B'))))
                    throw new InvalidDataException("CLI progress or duplicate-event idle timeout: "+string.Join(" / ",events));
                string test=scenario switch {
                    "host-warning"=>"Ask vision: nonfatal startup host warning, turn.started, valid result and turn.completed, attachment cleanup",
                    "item-policy" or "item-auth"=>"immediate fatal "+scenario,
                    "image-error"=>"missing result reports saved image tool error with redaction",
                    "turn-failed"=>"turn.failed supersedes earlier warning, redaction",
                    "nonzero"=>"nonzero exit rejects file and redacts item error",
                    "idle"=>"commentary, command, counters, duplicate idle",
                    "cancel"=>"cancel",
                    "success"=>"successful response, redaction, orphan cleanup",
                    _=>"stderr "+scenario
                };
                log.WriteLine($"PASS CLI {test}: {latency.TotalMilliseconds:F1} ms, process tree exited");
            }
            finally {File.Delete(marker);}
        }
    }
}
