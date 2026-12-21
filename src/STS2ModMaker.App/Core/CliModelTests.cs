namespace Maker.Core;

static class CliModelTests
{
    internal static void Run(TextWriter log)
    {
        var catalog=CodexCli.ParseCatalog("""
            {"models":[{"slug":"alpha","visibility":"list","supported_reasoning_levels":[{"effort":"medium"}],"additional_speed_tiers":[]},
                {"slug":"alpha"},{"slug":"private","visibility":"hide"},{"slug":"bad\nname"},{"slug":"beta"}]}
            """);
        var good=new CodexSettings{Model="alpha",ReasoningEffort="medium"};
        var reset=good with{Model="",ReasoningEffort="none",FastMode=false};
        if(!catalog.Select(m=>m.Id).SequenceEqual(["alpha","beta"]) ||
            !CodexCli.CheckSelection(good,catalog).Ready || !CodexCli.CheckSelection(reset,catalog).Ready ||
            CodexCli.CheckSelection(good with{Model="missing"},catalog).Ready ||
            CodexCli.CheckSelection(good with{ReasoningEffort="max"},catalog).Ready ||
            CodexCli.CheckSelection(good with{FastMode=true},catalog).Ready ||
            CodexCli.CheckSelection(reset,[]).Ready)throw new InvalidOperationException("模型目录或兼容性检查错误");
        foreach(var schema in new string?[]{"schema.json",null})
        {
            var args=CodexCli.Arguments(reset,schema,"reply.json");
            var pairs=args.Zip(args.Skip(1)).ToArray();
            if(!pairs.Contains(("--enable","code_mode_host")) || pairs.Contains(("--disable","code_mode_host")))
                throw new InvalidOperationException("恢复默认后文字和生图均须启用 Code Mode 宿主");
            if(args.Any(x=>x=="-m"||x.Contains("model_reasoning_effort")||x.Contains("service_tier")||x=="fast_mode"))
                throw new InvalidOperationException("恢复默认后仍在指定模型、档位或加速模式");
        }
        foreach(string effort in new[]{"low","medium","high","xhigh","ultra"})
        {
            var settings=new CodexSettings{Model="gpt-6.3-astra",ReasoningEffort=effort};
            var args=CodexCli.Arguments(settings,"schema.json","reply.json",images:["img1.png"]);
            var pairs=args.Zip(args.Skip(1)).ToArray();
            if(!pairs.Contains(("--enable","code_mode_host")) || pairs.Contains(("--disable","code_mode_host")) ||
                !pairs.Contains(("-i","img1.png")) || pairs.Contains(("--disable","view_image")) ||
                !pairs.Contains(("-c",$"model_reasoning_effort=\"{effort}\"")) || !pairs.Contains(("-s","read-only")) ||
                !pairs.Contains(("--output-schema","schema.json")) ||
                new[]{"shell_tool","unified_exec","image_generation"}.Any(tool=>!pairs.Contains(("--disable",tool))))
                throw new InvalidOperationException("附图通道参数不正确："+effort);
        }
        foreach(var (error,part) in new[]{("model_not_found","模型"),("The specified model is not supported when using Codex","模型"),
            ("unsupported reasoning.effort","档位"),("invalid service_tier","加速"),("usage_limit_reached","额度"),
            ("429 Too Many Requests","频繁"),("stream disconnected","连接"),("401 Unauthorized","登录"),
            ("Code Mode is unavailable because code-mode host is disabled.","codex-code-mode-host.exe")})
        {
            var hint=CodexCli.FailureHint(error+" token=SECRET");
            if(hint==null||!hint.Contains(part)||hint.Contains("SECRET"))throw new InvalidOperationException("CLI 诊断分类有误："+part);
        }
        log.WriteLine("PASS CLI catalog: visible IDs, unknown model, effort, speed, reset; Code Mode host enabled on all routes, low through ultra vision flags, 9 safe diagnostics");
    }
}
