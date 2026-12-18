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
    const string TinyPrompt="Reply with the JSON object {\"reply\":\"ok\"} only.";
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

    JsonObject Payload(CodexSettings s,string prompt,int format,bool probe)
    {
        int? max=probe?32:profile.MaxTokens;
        bool stream=!probe&&profile.Stream;
        if(Protocol==Gemini)
        {
            var config=new JsonObject();
            if(format!=0)config["responseMimeType"]="application/json";
            if(profile.Temperature is {} t)config["temperature"]=t;
            if(max.HasValue)config["maxOutputTokens"]=max.Value;
            return new JsonObject{
                ["contents"]=new JsonArray(new JsonObject{["role"]="user",["parts"]=new JsonArray(new JsonObject{["text"]=prompt})}),
                ["generationConfig"]=config
            };
        }
        var body=new JsonObject{["model"]=s.Model,["stream"]=stream};
        if(Protocol==Responses)body["input"]=prompt;
        else body["messages"]=new JsonArray(new JsonObject{["role"]="user",["content"]=prompt});
        if(profile.Temperature is {} temp)body["temperature"]=temp;
        if(max.HasValue)body[Protocol==Responses?"max_output_tokens":"max_tokens"]=max.Value;
        if(Protocol==Claude)
        {
            body["max_tokens"]=max??8192;
            if(!probe&&profile.ThinkingBudget is int budget)
            {
                body["thinking"]=new JsonObject{["type"]="enabled",["budget_tokens"]=budget};
                body.Remove("temperature");
            }
            return body;
        }
        if(!probe&&s.ReasoningEffort!="none")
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
        if(data["error"]!=null||Str(data["status"]) is "failed" or "cancelled")throw new InvalidDataException("上游返回生成错误，未使用该响应。");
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
                    throw new InvalidDataException("流式生成失败或已截断，请检查输出上限。");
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

    async Task<string> Generate(HttpClient client,CodexSettings s,string prompt,Action<string> activity,CancellationToken ct,bool probe=false)
    {
        int format=probe||Protocol==Claude?0:profile.OpenAI&&profile.StrictJson?2:1;
        while(true)
        {
            using var req=Request(Payload(s,prompt,format,probe));
            using var response=await client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct);
            var content=response.Content;
            if(!response.IsSuccessStatusCode)
            {
                if(format>0 && response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity)
                {
                    await content.LoadIntoBufferAsync(1024*1024,ct);
                    var error=await content.ReadAsStringAsync(ct);
                    if(Protocol==Gemini||new[]{"json_schema","json_object","response_format","text.format","json schema","json mode","response format","结构化输出"}.Any(k=>error.Contains(k,StringComparison.OrdinalIgnoreCase)))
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

    public Task<string> GeneratePng(CodexSettings settings,string prompt,Action<string> activity,CancellationToken token)
    {
        if(!profile.OpenAI||string.IsNullOrWhiteSpace(profile.ImageModel))
            throw new InvalidOperationException("请在通用对话或通用响应方案中填写图像模型 ID。");
        var body=new JsonObject{
            ["model"]=profile.ImageModel,["prompt"]=prompt,["size"]="1024x1024",["n"]=1,["output_format"]="png"
        };
        if(profile.ImageModel.StartsWith("gpt-image-1",StringComparison.Ordinal) ||
            profile.ImageModel.StartsWith("gpt-image-2.5-",StringComparison.Ordinal) ||
            profile.ImageModel.StartsWith("gpt-image-2.6-",StringComparison.Ordinal))body["background"]="transparent";
        activity("正在通过 "+profile.Name+" 生成图标…");
        return Send(async(http,ct)=>{
            using var request=Request(body,image:true);
            using var response=await http.SendAsync(request,ct);
            if(!response.IsSuccessStatusCode)throw StatusError(response.StatusCode);
            var root=JsonNode.Parse(await response.Content.ReadAsStringAsync(ct));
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

    public Task<string[]> Models(CancellationToken token,bool probe=false)=>Send(async(http,ct)=>{
        using var request=Request(null);
        using var response=await http.SendAsync(request,ct);
        if(!response.IsSuccessStatusCode)
        {
            if(probe&&response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented)
            {
                if(profile.Model=="")throw new InvalidDataException("服务未提供模型列表，请填写模型后测试。");
                await Generate(http,new CodexSettings{Model=profile.Model,FastMode=false},TinyPrompt,_=>{},ct,true);
                return Array.Empty<string>();
            }
            throw StatusError(response.StatusCode);
        }
        var data=JsonNode.Parse(await response.Content.ReadAsStringAsync(ct));
        var list=data?[Protocol==Gemini?"models":"data"] as JsonArray??throw new InvalidDataException("模型列表格式不匹配，请核对协议或手填模型 ID。");
        return list.Select(x=>Str(x?[Protocol==Gemini?"name":"id"])??"").Select(s=>s.StartsWith("models/")?s[7..]:s)
            .Where(s=>s.Length>0).Select(CheckResponse).Distinct(StringComparer.Ordinal).Order().ToArray();
    },token);
    public async Task<CliStatus> Status(CodexSettings settings,CancellationToken token)
    {
        var models=await Models(token,true);
        return new(true,models.Length==0?"API 已连通":$"已连通 · {models.Length} 个模型");
    }
}
