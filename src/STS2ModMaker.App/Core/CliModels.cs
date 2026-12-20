using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Maker.Core;

sealed partial class CodexCli
{
    internal sealed record Choice(string Id,string[] Efforts,bool? Fast);

    // Project only the selector data. CLI catalogs can contain long tool and system instructions.
    internal static Choice[] ParseCatalog(string json)
    {
        using var doc=JsonDocument.Parse(json);
        if(doc.RootElement.ValueKind!=JsonValueKind.Object ||
           !doc.RootElement.TryGetProperty("models",out var models) || models.ValueKind!=JsonValueKind.Array)
            throw new InvalidDataException("CLI 模型列表格式不兼容，请更新本机 CLI 或使用默认模型。");
        List<Choice> choices=[];
        foreach(var row in models.EnumerateArray())
        {
            if(row.ValueKind!=JsonValueKind.Object ||
               row.TryGetProperty("visibility",out var visibility) && !visibility.ValueEquals("list") ||
               !row.TryGetProperty("slug",out var id) || id.ValueKind!=JsonValueKind.String ||
               !Regex.IsMatch(id.GetString()!,@"\A[A-Za-z0-9][A-Za-z0-9._/:-]{0,159}\z"))continue;
            var efforts=new List<string>();
            if(row.TryGetProperty("supported_reasoning_levels",out var levels) && levels.ValueKind==JsonValueKind.Array)
                foreach(var level in levels.EnumerateArray())
                    if(level.ValueKind==JsonValueKind.Object && level.TryGetProperty("effort",out var value) && value.ValueKind==JsonValueKind.String)
                        efforts.Add(value.GetString()!);
            bool? fast=row.TryGetProperty("additional_speed_tiers",out var tiers) && tiers.ValueKind==JsonValueKind.Array
                ? tiers.EnumerateArray().Any(s=>s.ValueKind==JsonValueKind.String && s.ValueEquals("fast")) : null;
            choices.Add(new(id.GetString()!,efforts.ToArray(),fast));
        }
        return choices.DistinctBy(c=>c.Id).ToArray();
    }

    internal async Task<Choice[]> Catalog(CodexSettings settings,CancellationToken token)
    {
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        var output=new StringBuilder();
        try
        {
            var (code,_)=await Pipe(Local(settings,"debug","models"),"",line=>output.AppendLine(line),limit.Token);
            if(code!=0)throw new InvalidOperationException($"无法读取 CLI 模型目录（退出码 {code}）。请检查登录、网络和 CLI 版本，或恢复默认模型。");
            return ParseCatalog(output.ToString());
        }
        catch(JsonException){throw new InvalidDataException("CLI 未返回有效模型目录。请检查 CLI 版本或恢复默认模型。");}
        catch(OperationCanceledException) when(!token.IsCancellationRequested)
        {throw new TimeoutException("读取 CLI 模型目录超时，请检查网络或恢复默认模型。");}
    }

    internal static CliStatus CheckSelection(CodexSettings settings,Choice[] catalog)
    {
        if(catalog.Length==0)return new(false,"已登录，但模型目录为空。请检查账号、网络或 CLI 版本。");
        if(settings.Model=="")return new(true,$"已登录 · CLI 默认模型 · 目录 {catalog.Length} 项。未验证推理或生图。");
        var row=catalog.FirstOrDefault(c=>c.Id==settings.Model);
        if(row==null)return new(false,"已登录，但目录中没有所选模型。请拉取模型重新选择，或恢复默认模型。");
        if(settings.ReasoningEffort!="none" && row.Efforts.Length>0 && !row.Efforts.Contains(settings.ReasoningEffort))
            return new(false,"该模型不支持所选思考强度，请改为「默认」或选择 "+string.Join(" / ",row.Efforts.Where(CodexSettings.Efforts.Contains))+"。");
        if(settings.FastMode && row.Fast==false)return new(false,"该模型未列出加速模式，请关闭加速模式再试。");
        return new(true,"已登录 · 已列出所选模型。未验证推理或生图。");
    }

    internal static string? FailureHint(string detail)
    {
        bool Has(string s)=>detail.Contains(s,StringComparison.OrdinalIgnoreCase);
        if(Has("Code Mode is unavailable")||Has("code-mode host is disabled")||Has("codex-code-mode-host"))
            return "Code Mode 宿主不可用。请更新所选的 Codex CLI，确认已安装 codex-code-mode-host.exe，再按当前设置重试。无需更换模型。";
        if(Has("authentication required")||Has("not logged")||Has("unauthorized")||Has("invalid_grant")||Has("401 Unauthorized"))return LoginHint;
        if(Has("insufficient_quota")||Has("usage_limit_reached")||Has("usage limit")||Has("quota exceeded"))return "模型额度已用完，请检查账号额度或等待重置。";
        if(Has("rate_limit")||Has("too many requests")||Has("429 "))return "请求过于频繁，请稍后重试。";
        if(Has("reasoning.effort")||Has("reasoning_effort")||Has("reasoning effort"))return "当前思考档位不兼容，请在模型设置中改为「默认」并保存。";
        if(Has("service_tier")||Has("fast mode")||Has("fast_mode"))return "当前模型或账号不支持此加速参数，请关闭加速模式并保存。";
        if(Has("model_not_found")||Has("model_unavailable")||Has("模型不可用")||
            Has("model")&&(Has("not supported")||Has("unsupported model")||Has("does not exist")||Has("not available")||Has("no access")||Has("do not have access")))
            return "当前账号无法使用所选模型。请打开模型设置，拉取模型重新选择，或点「恢复默认模型」后保存重试。";
        if(Has("unknown feature")||Has("unexpected argument"))return "Codex CLI 参数不兼容，请更新 CLI 并检查「本机程序位置」。";
        if(Has("connection refused")||Has("error sending request")||Has("connection reset")||Has("stream disconnected")||Has("timed out")||Has("failed to connect"))
            return "助手连接失败或中断，请检查网络、代理或服务状态。";
        return null;
    }
}
