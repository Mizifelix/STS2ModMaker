using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Maker.Core.Workspace;
namespace Maker.Core;

// Only created by --smoke-test. Loopback works even when HTTP.sys URL reservation isn't available.
sealed class SmokeGateway : IAsyncDisposable
{
    const string Key="sk-test-secret-123456";
    const string Header="private-test-header";
    public static string TestKey=>Key;
    public static string TestHeader=>Header;
    readonly TcpListener server=new(IPAddress.Loopback,0);
    readonly CancellationTokenSource closing=new();
    readonly Task worker;
    public string Url {get;}
    public HashSet<string> Seen {get;}=[];
    public TaskCompletionSource Started {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public SmokeGateway()
    {
        server.Start();
        Url="http://127.0.0.1:"+((IPEndPoint)server.LocalEndpoint).Port;
        worker=Serve(closing.Token);
    }

    async Task Serve(CancellationToken token)
    {
        try
        {
            while(true)
            {
                using var socket=await server.AcceptTcpClientAsync(token);
                await Handle(socket.GetStream(),token);
            }
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested){}
    }
    public async ValueTask DisposeAsync()
    {
        closing.Cancel();
        server.Stop();
        await worker;
        closing.Dispose();
    }

    async Task Handle(NetworkStream stream,CancellationToken token)
    {
        byte[] buf=new byte[16384];
        int used=0,at;
        while((at=buf.AsSpan(0,used).IndexOf("\r\n\r\n"u8))<0)
        {
            int n=await stream.ReadAsync(buf.AsMemory(used),token);
            if(n==0)return;
            used+=n;
        }
        var lines=Encoding.ASCII.GetString(buf,0,at).Split("\r\n");
        var headers=lines.Skip(1).Select(l=>l.Split(':',2)).ToDictionary(a=>a[0],a=>a[1].Trim(),StringComparer.OrdinalIgnoreCase);
        string route=lines[0].Split(' ')[1];
        int length=int.Parse(headers.GetValueOrDefault("Content-Length","0"));
        byte[] body=new byte[length];
        var read=used-at-4;
        Array.Copy(buf,at+4,body,0,read);
        await stream.ReadExactlyAsync(body.AsMemory(read),token);
        async Task Write(string text)=>await stream.WriteAsync(Encoding.UTF8.GetBytes(text),token);
        async Task Reply(object value,int status=200)
        {
            string json=Encode(value);
            await Write($"HTTP/1.1 {status} {(status==200?"OK":"Error")}\r\nContent-Type: application/json\r\nContent-Length: {Encoding.UTF8.GetByteCount(json)}\r\nConnection: close\r\n\r\n"+json);
        }
        void Require(bool ok,string why)
        {
            if(!ok)throw new InvalidDataException("回环测试不符合预期："+why);
        }
        string H(string name)=>headers.GetValueOrDefault(name,"");
        Require(!route.Contains(Key)&&!route.Contains("?")&&!route.Contains("/v1/v1/"),"URL 归一化与认证");
        if(route=="/reject/v1/models"){await Reply(new{error=Key+Header},401);return;}
        if(route=="/v1beta/models")
        {
            Require(H("x-goog-api-key")==Key,"Gemini 列表认证");
            await Reply(new{models=new[]{new{name="models/gemini-local"}}});return;
        }
        if(route=="/v1/models")
        {
            if(H("x-api-key")!="")Require(H("x-api-key")==Key&&H("anthropic-version")=="2023-06-01","Claude 列表");
            await Reply(new{data=new[]{new{id="workshop-chat"},new{id="jade-mini"}}});return;
        }
        var obj=JsonNode.Parse(body)!;
        string model=obj["model"]?.ToString()??"";
        bool streaming=obj["stream"]?.GetValue<bool>()==true;
        string prompt=(obj["input"]??obj["messages"]?[0]?["content"]??obj["contents"]?[0]?["parts"]?[0]?["text"])!.ToString();
        Require(!prompt.Contains("ilspycmd")&&!prompt.Contains("PowerShell")&&!prompt.Contains("iVBORw0")&&!prompt.Contains(Key)&&
            !prompt.Contains(Root)&&!prompt.Contains("steamapps")&&prompt.Contains("root: !reply"),"HTTP 无本机路径、无图与领域字段表");
        if(prompt.Contains("做一张带条件的卡牌"))Require(prompt.Contains("ShouldGlowGoldInternal")&&prompt.Contains("upsertCards")&&!prompt.Contains("PotionModel")&&!prompt.Contains("upsertCharacters"),"HTTP 卡牌领域裁剪");
        string card=Encode(new{reply="星火",upsertCards=new[]{new{id="Spark",zh="星火",en="Spark",cost=1,effects=new[]{new{op="damage",amount=7}}}}});
        async Task Sse(params object[] frames)
        {
            await Write("HTTP/1.1 200 OK\r\nContent-Type: text/event-stream; charset=utf-8\r\nConnection: close\r\n\r\n: pulse\n\n");
            foreach(var frame in frames)
                await Write("data: "+JsonSerializer.Serialize(frame,new JsonSerializerOptions(Json){WriteIndented=false})+"\n\n");
            if(route=="/v1/chat/completions")await Write("data: [DONE]\n\n");
        }
        if(route=="/v1/chat/completions")
        {
            if(model=="ollama")
            {
                Require(H("Authorization")==""&&H("X-Workshop")==""&&!streaming,"本地免 Key 与请求头隔离");
                if(obj["response_format"]!=null){await Reply(new{error="response_format unsupported"},422);return;}
                Seen.Add("plain");
                await Reply(new{choices=new[]{new{message=new{content="质量检查\n" + Fence(card)}}}});return;
            }
            Require(H("Authorization")=="Bearer "+Key&&H("X-Workshop")==Header,"Chat 认证与自定义头");
            if(model=="wait")
            {
                await Write("HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n: pending\n\n");
                Started.TrySetResult();
                using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(8000);
                int count=await stream.ReadAsync(buf,deadline.Token);
                Require(count==0,"取消后连接关闭");
                Seen.Add("cancelled");return;
            }
            Require(streaming&&obj["temperature"]!.GetValue<decimal>()==0.4m&&obj["max_tokens"]!.GetValue<int>()==2000,"Chat 载荷");
            string format=obj["response_format"]!["type"]!.ToString();
            if(format=="json_schema")
            {
                var defs=obj["response_format"]!["json_schema"]!["schema"]!["$defs"]!;
                Require(defs["card"]!=null||defs["event"]!=null,"Chat Schema");
                if(prompt.Contains("做一张带条件的卡牌"))Require(defs["potion"]==null&&defs["event"]==null,"精简 HTTP Schema");
                Seen.Add("schema");
                await Reply(new{error=new{message="unsupported response_format json_schema"}},400);return;
            }
            Require(format=="json_object"&&Seen.Contains("schema"),"Chat 400 降级");
            Seen.Add("object");
            string result=card;
            if(prompt.Contains("海雾双事件体检"))result=Smoke.EventReply(prompt);
            else if(prompt.Contains("GatewayCheck"))
            {
                bool repair=prompt.Contains("本次为编译修复");
                Require(obj["reasoning_effort"]!.ToString()==(repair?"medium":"low"),"Chat 推理档位");
                if(repair)
                {
                    Require(prompt.Contains("PlayerCmd: public static Task GainEnergy(")&&prompt.Contains("error CS0117:")&&!prompt.Contains("Chime"),
                        "HTTP 限定错误条目与签名");
                    Seen.Add("repair");
                    result=Encode(new{reply="修复能量指令",upsertCards=new[]{new{id="Starlight",postCode="if(lastDamage?.WasTargetKilled==true) await PlayerCmd.GainEnergy(1m, Owner);"}}});
                }
                else result=Encode(new{reply="新增星辉并平衡星芒斩",upsertCards=new object[]{new{id="Beacon",cost=2,art="images/atlases/card_atlas.sprites/beta.tres"},
                    new{id="Starlight",zh="星辉",en="Starlight",cost=1,preConditionMode="glow",
                        preConditionExpr="CombatState?.HittableEnemies.Count == 1",effects=new[]{new{op="damage",amount=7}},
                        postCode="if(lastDamage?.WasTargetKilled==true) await PlayerCmd.GainEnergyWrong(1m, Owner);"}}});
            }
            object Delta(string s)=>new{choices=new[]{new{delta=new{content=s}}}};
            await Sse(new{choices=new[]{new{delta=new{reasoning_content="ignore"}}}},Delta(result[..14]),Delta(result[14..]));return;
        }
        if(route=="/v1/responses")
        {
            Require(H("Authorization")=="Bearer "+Key&&obj["input"]!=null&&obj["reasoning"]!["effort"]!.ToString()=="high"&&
                obj["service_tier"]!.ToString()=="priority"&&obj["max_output_tokens"]!.GetValue<int>()==2000,"Responses 载荷");
            if(obj["text"]?["format"]?["type"]?.ToString()=="json_schema")
            {
                Require(obj["text"]!["format"]!["schema"]!["$defs"]!=null,"Responses Schema");
                await Reply(new{error="unsupported text.format"},422);return;
            }
            Require(obj["text"]!["format"]!["type"]!.ToString()=="json_object","Responses 回退");
            if(streaming)await Sse(new{type="response.output_text.delta",delta=card},new{type="response.completed"});
            else await Reply(new{output=new[]{new{type="message",content=new[]{new{type="output_text",text=card}}}}});
            return;
        }
        if(route=="/v1/messages")
        {
            Require(H("x-api-key")==Key&&H("anthropic-version")=="2023-06-01"&&H("Authorization")==""&&
                obj["thinking"]!["budget_tokens"]!.GetValue<int>()==1024&&obj["temperature"]==null,"Claude 版本与预算");
            if(streaming)await Sse(new{type="content_block_delta",delta=new{type="thinking_delta",thinking="ignore"}},
                new{type="content_block_delta",delta=new{type="text_delta",text=card}},new{type="message_stop"});
            else await Reply(new{content=new object[]{new{type="thinking",thinking="ignore"},new{type="text",text=card}}});
            return;
        }
        if(route=="/v1beta/models/gemini-local:generateContent")
        {
            Require(H("x-goog-api-key")==Key&&H("Authorization")=="","Gemini 头");
            if(obj["generationConfig"]!["responseMimeType"]?.ToString()=="application/json")
            {Seen.Add("mime");await Reply(new{error="not supported"},400);return;}
            Require(Seen.Contains("mime"),"Gemini MIME 降级");
            await Reply(new{candidates=new[]{new{content=new{parts=new object[]{new{thought=true,text="ignore"},new{text=card}}}}}});return;
        }
        await Reply(new{error="route"},404);
    }
    static string Fence(string value)=>new string((char)96,3)+"json\n"+value+"\n"+new string((char)96,3);
}
