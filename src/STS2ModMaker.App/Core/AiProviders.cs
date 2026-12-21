using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Maker.Core.Workspace;
namespace Maker.Core;

record AiProbe(bool Ok,long LatencyMs,string Label,string Detail);

// A job owns one immutable profile, including throughout compiler repair. No shared default headers.
sealed class HttpProvider(AiProfile profile) : ICodexClient,IIconGenerator
{
    const string Chat="openai-chat",Responses="openai-responses",Claude="anthropic",Gemini="gemini";
    static readonly string Schema=CodexContract.Schema();
    readonly string key=profile.Key();
    readonly Dictionary<string,string> headers=profile.Headers();
    string Protocol=>profile.Protocol;

    string Endpoint(bool models,bool image)
    {
        string root=profile.BaseUrl.TrimEnd('/');
        string Version(string suffix)
        {
            while(root.EndsWith(suffix+suffix,StringComparison.OrdinalIgnoreCase))root=root[..^suffix.Length];
            return root.EndsWith(suffix,StringComparison.OrdinalIgnoreCase)?root:root+suffix;
        }
        root=Protocol switch {
            Claude=>Version("/v1"), Gemini=>Version("/v1beta"),
            _ when new Uri(root).AbsolutePath=="/"=>root+"/v1", _=>root
        };
        if(models)return root+"/models";
        if(image)return root+"/images/generations";
        return root+(Protocol switch{
            Chat=>"/chat/completions",Responses=>"/responses",Claude=>"/messages",
            Gemini=>"/models/"+Uri.EscapeDataString(profile.Model.StartsWith("models/")?profile.Model[7..]:profile.Model)+":generateContent",
            _=>throw new InvalidOperationException("HTTP 协议无效。")
        });
    }

    HttpRequestMessage Request(JsonObject? body,bool image=false)
    {
        var request=new HttpRequestMessage(body==null?HttpMethod.Get:HttpMethod.Post,Endpoint(body==null,image)){
            Version=HttpVersion.Version20,VersionPolicy=HttpVersionPolicy.RequestVersionOrLower};
        var h=request.Headers;
        if(key!="")
        {
            if(Protocol==Claude)h.Add("x-api-key",key);
            else if(Protocol==Gemini)h.Add("x-goog-api-key",key);
            else h.Authorization=new AuthenticationHeaderValue("Bearer",key);
        }
        if(Protocol==Claude)h.Add("anthropic-version","2023-06-01");
        foreach(var (name,value) in headers)
            if(!h.TryAddWithoutValidation(name,value))throw new ArgumentException("存在不能作为 HTTP 请求头发送的字段。");
        if(body!=null)request.Content=new StringContent(body.ToJsonString(JsonCompact),Encoding.UTF8,"application/json");
        return request;
    }
    static readonly JsonSerializerOptions JsonCompact=new(Json){WriteIndented=false};

    static readonly System.Collections.Concurrent.ConcurrentDictionary<(string proxy,bool local),Lazy<HttpClient>> Pool=new();
    async Task<T> Send<T>(Func<HttpClient,CancellationToken,Task<T>> send,CancellationToken token)
    {
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(profile.TimeoutSeconds));
        var http=Pool.GetOrAdd((profile.ProxyUrl,new Uri(profile.BaseUrl).IsLoopback),key=>new Lazy<HttpClient>(()=>
        {
            var handler=new SocketsHttpHandler{AllowAutoRedirect=false,UseCookies=false,
                UseProxy=key.proxy!=""||!key.local,AutomaticDecompression=DecompressionMethods.All,
                PooledConnectionLifetime=TimeSpan.FromMinutes(10),PooledConnectionIdleTimeout=TimeSpan.FromMinutes(3)};
            if(key.proxy!="")handler.Proxy=new WebProxy(key.proxy);
            return new HttpClient(handler){Timeout=Timeout.InfiniteTimeSpan,MaxResponseContentBufferSize=8*1024*1024};
        })).Value;
        try{return await send(http,limit.Token);}
        catch(OperationCanceledException) when(!token.IsCancellationRequested){throw new TimeoutException("API 请求超时，请检查网络、代理或调整超时秒数。");}
        catch(HttpRequestException){throw new InvalidOperationException("无法连接 API，请检查地址、代理、网络和 TLS 证书。");}
        catch(IOException){throw new InvalidOperationException("API 连接在响应完成前中断。");}
        catch(Exception e) when(e is JsonException or FormatException or InvalidOperationException or ArgumentOutOfRangeException)
        {throw new InvalidDataException("API 返回的数据格式与所选协议不匹配，请检查协议与模型。");}
    }

    // Never forward an upstream body, URI or reason phrase to a diagnostic or to another model.
    static InvalidDataException StatusError(HttpStatusCode code)=>new($"HTTP {(int)code} · "+((int)code switch{
        401 or 403=>"认证失败，请检查 API Key、权限和附加请求头。",
        404 or 405=>"未找到接口，请检查 Base URL、协议与模型。",
        408 or 504=>"上游超时，请稍后重试。",
        429=>"已达到服务限流或配额，请稍后重试。",
        400 or 422=>"上游拒绝参数，请检查模型、思考档位、JSON 格式与生成参数。",
        >=300 and <400=>"服务要求重定向，请直接填写最终 API 地址。",
        _=>"服务请求失败，请检查服务商状态。"
    }));
    string CheckResponse(string text)
    {
        if((key!=""&&text.Contains(key,StringComparison.Ordinal))||
            headers.Values.Any(value=>value.Length>=8&&text.Contains(value,StringComparison.Ordinal)))
            throw new InvalidDataException("上游返回了请求凭据，响应已拦截。");
        return text;
    }

    // Match only known upstream failure categories. Never echo the body, headers or request URI.
    static void CheckModelError(string error,bool image=false)
    {
        bool Has(string text)=>error.Contains(text,StringComparison.OrdinalIgnoreCase);
        if(!image && (Has("reasoning_effort") || Has("reasoning.effort") || Has("reasoning effort")))
            throw new InvalidDataException("模型拒绝当前思考档位。请在模型设置中改为「默认」，保存后重试。");
        if(!image && Has("service_tier"))
            throw new InvalidDataException("当前模型或账号不支持所选服务档位。请关闭快速模式，保存后重试。");
        if(Has("model_not_found") || Has("model_unavailable") || Has("unsupported_model") ||
           Has("invalid_model") || Has("model_not_supported") || Has("unknown model") ||
           Has("模型不可用") || Has("模型不存在") || Has("无可用渠道") ||
           Has("model") && (Has("does not exist") || Has("not available") || Has("no access") ||
                            Has("do not have access") || Has("model not found") || Has("no available channel")))
            throw new InvalidDataException(image
                ?"图像模型不可用。请核对图像模型 ID、接口和账号访问权限。"
                :"所选模型不可用。请在模型设置中拉取并选择可访问的文字模型，核对账号权限后重试。");
    }

    internal JsonObject Payload(CodexSettings s,string prompt,int format)
    {
        int? max=profile.MaxTokens;
        bool stream=profile.Stream;
        var pictures=s.InputImages;
        if(Protocol==Gemini)
        {
            var config=new JsonObject();
            if(format!=0)config["responseMimeType"]="application/json";
            if(profile.Temperature is {} t)config["temperature"]=t;
            if(max.HasValue)config["maxOutputTokens"]=max.Value;
            return new JsonObject{
                ["contents"]=new JsonArray(new JsonObject{["role"]="user",["parts"]=ImageReview.Content(Protocol,prompt,pictures)}),
                ["generationConfig"]=config
            };
        }
        var body=new JsonObject{["model"]=s.Model,["stream"]=stream};
        if(pictures.Length!=0)body[Protocol==Responses?"input":"messages"]=new JsonArray(
            new JsonObject{["role"]="user",["content"]=ImageReview.Content(Protocol,prompt,pictures)});
        else if(Protocol==Responses)body["input"]=prompt;
        else body["messages"]=new JsonArray(new JsonObject{["role"]="user",["content"]=prompt});
        if(profile.Temperature is {} temp)body["temperature"]=temp;
        if(max.HasValue)body[Protocol==Responses?"max_output_tokens":"max_tokens"]=max.Value;
        if(Protocol==Claude)
        {
            body["max_tokens"]=max??8192;
            if(profile.ThinkingBudget is int budget)
            {
                body["thinking"]=new JsonObject{["type"]="enabled",["budget_tokens"]=budget};
                body.Remove("temperature");
            }
            return body;
        }
        if(s.ReasoningEffort!="none")
        {
            if(Protocol==Responses)body["reasoning"]=new JsonObject{["effort"]=s.ReasoningEffort};
            else body["reasoning_effort"]=s.ReasoningEffort;
        }
        if(Protocol==Responses&&s.FastMode)body["service_tier"]="priority";
        if(format>0)
        {
            var spec=new JsonObject{["type"]=format==2?"json_schema":"json_object"};
            if(format==2)
            {
                var schema=new JsonObject{["name"]="sts2_patch",["strict"]=true,["schema"]=JsonNode.Parse(s.OutputSchema??Schema)};
                if(Protocol==Chat)spec["json_schema"]=schema;
                else {schema["type"]="json_schema";spec=schema;}
            }
            if(Protocol==Chat)body["response_format"]=spec;
            else body["text"]=new JsonObject{["format"]=spec};
        }
        return body;
    }

    static string? Str(JsonNode? node)=>node?.GetValue<string>();
    static string Parts(JsonNode? list)
    {
        if(list is JsonValue)return Str(list)!;
        if(list is not JsonArray parts)return "";
        return string.Concat(parts.Where(x=>x?["thought"]?.GetValue<bool>()!=true &&
            Str(x?["type"]) is null or "text" or "output_text").Select(x=>Str(x?["text"])));
    }
    string Extract(JsonNode data)
    {
        if(data["error"]!=null||Str(data["status"]) is "failed" or "cancelled")
        {
            CheckModelError(data["error"]?.ToString()??"");
            throw new InvalidDataException("上游返回生成错误，未使用该响应。");
        }
        if(Str(data["status"])=="incomplete"||Str(data["stop_reason"])=="max_tokens"||
            Str(data["choices"]?.AsArray().FirstOrDefault()?["finish_reason"])=="length")
            throw new InvalidDataException("输出被截断，请提高最大输出或缩小批量范围。");
        return Protocol switch{
            Chat=>Parts(data["choices"]?.AsArray().FirstOrDefault()?["message"]?["content"]),
            Responses=>Str(data["output_text"])??string.Concat(data["output"]?.AsArray().Where(item=>Str(item?["type"]) is null or "message")
                .Select(item=>Parts(item?["content"]))??[]),
            Claude=>Parts(data["content"]),
            Gemini=>Parts(data["candidates"]?.AsArray().FirstOrDefault()?["content"]?["parts"]),
            _=>""
        };
    }

    async Task<string> Events(HttpContent content,Action<string> activity,CancellationToken ct)
    {
        using var reader=new StreamReader(await content.ReadAsStreamAsync(ct),Encoding.UTF8);
        var result=new StringBuilder();
        var frame=new StringBuilder();
        int size=0;
        bool done=false;
        while(!done)
        {
            string? line=await reader.ReadLineAsync(ct);
            if(line!=null)
            {
                size+=Encoding.UTF8.GetByteCount(line)+1;
                if(size>16*1024*1024)throw new InvalidDataException("API 流式响应过大。");
                if(line.StartsWith("data:",StringComparison.Ordinal))frame.AppendLine(line[5..].TrimStart());
                if(line.Length>0)continue;
            }
            var json=frame.ToString().Trim();
            frame.Clear();
            if(json=="[DONE]"){done=true;break;}
            if(json!="")
            {
                var data=JsonNode.Parse(json)??throw new InvalidDataException("API 事件为空。");
                string? type=Str(data["type"]);
                if(data["error"]!=null||type is "error" or "response.failed" or "response.incomplete")
                {
                    CheckModelError(json);
                    throw new InvalidDataException("流式生成失败或已截断，请检查输出上限。");
                }
                if(Protocol==Chat)
                {
                    var choice=data["choices"]?.AsArray().FirstOrDefault();
                    if(Str(choice?["finish_reason"])=="length")throw new InvalidDataException("输出被截断，请提高最大输出。");
                    result.Append(Parts(choice?["delta"]?["content"]));
                    done=Str(choice?["finish_reason"])=="stop";
                }
                else if(Protocol==Responses)
                {
                    if(type=="response.output_text.delta")result.Append(Str(data["delta"]));
                    if(type=="response.output_text.done"&&result.Length==0)result.Append(Str(data["text"]));
                    if(type=="response.completed")
                    {
                        done=true;
                        if(result.Length==0&&data["response"] is {} final)result.Append(Extract(final));
                    }
                }
                else if(Protocol==Claude)
                {
                    if(type=="content_block_start"&&Str(data["content_block"]?["type"])=="text")result.Append(Str(data["content_block"]?["text"]));
                    if(type=="content_block_delta"&&Str(data["delta"]?["type"])=="text_delta")result.Append(Str(data["delta"]?["text"]));
                    if(type=="message_delta"&&Str(data["delta"]?["stop_reason"])=="max_tokens")throw new InvalidDataException("输出被截断，请提高最大输出。");
                    done=type=="message_stop";
                }
                activity($"已接收 {size/1024d:F1} KB，正在生成结构化变更…");
            }
            if(line==null&&!done)throw new InvalidDataException("上游流式响应提前断开，未提交更改。");
        }
        return result.ToString();
    }

    async Task<string> Generate(HttpClient client,CodexSettings s,string prompt,Action<string> activity,CancellationToken ct)
    {
        int format=Protocol==Claude?0:profile.OpenAI&&profile.StrictJson?2:1;
        while(true)
        {
            using var req=Request(Payload(s,prompt,format));
            using var response=await client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct);
            var content=response.Content;
            if(!response.IsSuccessStatusCode)
            {
                if((int)response.StatusCode is 400 or 404 or 422 or 503)
                {
                    await content.LoadIntoBufferAsync(1024*1024,ct);
                    var error=await content.ReadAsStringAsync(ct);
                    CheckModelError(error);
                    if(format>0 && (int)response.StatusCode is 400 or 422 &&
                       (Protocol==Gemini||new[]{"json_schema","json_object","response_format","text.format","json schema","json mode","response format","结构化输出"}.Any(k=>error.Contains(k,StringComparison.OrdinalIgnoreCase))))
                    {
                        format--;
                        activity(format==1?"上游不支持严格 Schema，改用 JSON 对象…":"上游不支持格式参数，改用提示词约束…");
                        continue;
                    }
                }
                throw StatusError(response.StatusCode);
            }
            string output;
            if(content.Headers.ContentType?.MediaType=="text/event-stream")output=await Events(content,activity,ct);
            else
            {
                await content.LoadIntoBufferAsync(8*1024*1024,ct);
                var root=JsonNode.Parse(await content.ReadAsStringAsync(ct))??throw new InvalidDataException("API 响应为空。");
                output=Extract(root);
            }
            if(string.IsNullOrWhiteSpace(output))throw new InvalidDataException("模型没有返回文字内容，请检查模型名、输出上限或切换非流式。");
            return CheckResponse(output);
        }
    }

    public Task<string> GeneratePng(CodexSettings settings,ImageBrief brief,Action<string> activity,CancellationToken token)
    {
        if(!profile.OpenAI||string.IsNullOrWhiteSpace(profile.ImageModel))
            throw new InvalidOperationException("请在通用对话或通用响应方案中填写图像模型 ID。");
        var body=new JsonObject{
            ["model"]=profile.ImageModel,["prompt"]=brief.Prompt,["size"]=brief.Size,["n"]=1,["output_format"]="png"
        };
        if(brief.Transparent && (profile.ImageModel.StartsWith("gpt-image-1",StringComparison.Ordinal) ||
            profile.ImageModel.StartsWith("gpt-image-2.5-",StringComparison.Ordinal) ||
            profile.ImageModel.StartsWith("gpt-image-2.6-",StringComparison.Ordinal)))body["background"]="transparent";
        activity("正在通过 "+profile.Name+" 生成图片…");
        return Send(async(http,ct)=>{
            using var request=Request(body,image:true);
            using var response=await http.SendAsync(request,ct);
            if(!response.IsSuccessStatusCode)
            {
                if((int)response.StatusCode is 400 or 404 or 422 or 503)
                    CheckModelError(await response.Content.ReadAsStringAsync(ct),image:true);
                throw StatusError(response.StatusCode);
            }
            var root=JsonNode.Parse(await response.Content.ReadAsStringAsync(ct));
            if(root?["error"] is {} error)CheckModelError(error.ToString(),image:true);
            if(root?["error"]!=null || root?["data"] is not JsonArray {Count:1} data ||
                Str(data[0]?["b64_json"]) is not {Length:>0} png)
                throw new InvalidDataException("图像接口未返回单张 PNG 的 b64_json，不会下载外部链接。");
            return CheckResponse(png);
        },token);
    }

    public async Task<CodexReply> Ask(CodexSettings settings,string prompt,Action<string> activity,CancellationToken token)
    {
        activity("已发送请求，等待 "+profile.Name+" 响应…");
        var text=await Send((http,ct)=>Generate(http,settings,prompt,activity,ct),token);
        return new(text,null);
    }

    string ModelId(string id)=>Protocol==Gemini && id.StartsWith("models/",StringComparison.Ordinal)?id[7..]:id;

    public Task<string[]> Models(CancellationToken token)=>Send(async(http,ct)=>{
        using var request=Request(null);
        using var response=await http.SendAsync(request,ct);
        if(!response.IsSuccessStatusCode)
        {
            // Some gateways allow generation but do not implement listing. Never send a billable POST here.
            if(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented)
                return Array.Empty<string>();
            throw StatusError(response.StatusCode);
        }
        var data=JsonNode.Parse(await response.Content.ReadAsStringAsync(ct));
        var list=data?[Protocol==Gemini?"models":"data"] as JsonArray??throw new InvalidDataException("模型列表格式不匹配，请核对协议或手填模型 ID。");
        return list.Select(x=>Str(x?[Protocol==Gemini?"name":"id"])??"").Select(ModelId)
            .Where(s=>s.Length>0).Select(CheckResponse).Distinct(StringComparer.Ordinal).Order().ToArray();
    },token);
    public async Task<CliStatus> Status(CodexSettings settings,CancellationToken token)
    {
        var models=await Models(token);
        if(settings.Model=="")return new(false,"未指定文字模型，请选择或手填模型 ID。未验证推理。");
        if(models.Length==0)return new(true,"服务有响应但未提供模型列表，请核对地址和手填 ID。未验证推理。");
        if(!models.Contains(ModelId(settings.Model),StringComparer.Ordinal))
            return new(false,"服务有响应，但列表中没有所选文字模型。请拉取模型并重新选择，或向服务商核对自定义 ID。未验证推理。");
        return new(true,$"已列出所选文字模型（共 {models.Length} 个）。未验证推理或生图。");
    }
}
