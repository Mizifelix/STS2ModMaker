using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Maker.Core;

// A one-response loopback endpoint. No account, key, user settings or real generation.
static class ProviderCheckTests
{
    internal static async Task Run(TextWriter log)
    {
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var token=deadline.Token;
        async Task Verify(int status,string body,string model,bool ready,string expected,bool generate=false,bool gemini=false)
        {
            using var server=new TcpListener(IPAddress.Loopback,0);
            server.Start();
            var profile=new AiProfile{Protocol=gemini?"gemini":"openai-chat",Model=model,
                BaseUrl="http://127.0.0.1:"+((IPEndPoint)server.LocalEndpoint).Port};
            var client=new HttpProvider(profile);
            var settings=new CodexSettings{Model=model};
            async Task Request()
            {
                if(!generate)
                {
                    var result=await client.Status(settings,token);
                    if(result.Ready!=ready || !result.Label.Contains(expected) || !result.Label.Contains("未验证推理"))
                        throw new InvalidDataException("Unexpected HTTP model check: "+result.Label);
                    return;
                }
                try {await client.Ask(settings,"offline",_=>{},token);}
                catch(InvalidDataException e) when(e.Message.Contains(expected) && !e.Message.Contains("PRIVATE_TEST")){return;}
                throw new InvalidDataException("Expected safe model diagnostic");
            }
            var pending=Request();
            using var socket=await server.AcceptTcpClientAsync(token);
            using var stream=socket.GetStream();
            // One char per byte: Content-Length counts bytes, even for embedded UTF-8 schemas.
            using var reader=new StreamReader(stream,Encoding.Latin1,detectEncodingFromByteOrderMarks:false);
            var route=generate?"POST /v1/chat/completions":gemini?"GET /v1beta/models":"GET /v1/models";
            if(await reader.ReadLineAsync(token)!=route+" HTTP/1.1")throw new InvalidDataException("Unexpected model request");
            int length=0;
            while(await reader.ReadLineAsync(token) is {Length:>0} header)
                if(header.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase))
                    length=int.Parse(header[15..].Trim());
            if(length>0 && await reader.ReadBlockAsync(new char[length],token)!=length)throw new EndOfStreamException();
            var mime=body.StartsWith("data:",StringComparison.Ordinal)?"text/event-stream":"application/json";
            var reply=$"HTTP/1.1 {status} Test\r\nContent-Type: {mime}\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n"+body;
            await stream.WriteAsync(Encoding.UTF8.GetBytes(reply),token);
            await pending;
            if(server.Pending())throw new InvalidDataException("Unexpected automatic model retry");
        }
        const string models="""{"data":[{"id":"listed"}]}""";
        await Verify(200,models,"listed",true,"已列出");
        await Verify(200,models,"missing",false,"没有所选");
        await Verify(200,models,"",false,"未指定");
        await Verify(200,"""{"data":[]}""","alias",true,"未提供");
        await Verify(404,"{}","alias",true,"未提供");
        await Verify(200,"""{"models":[{"name":"models/gem"}]}""","models/gem",true,"已列出",gemini:true);
        await Verify(404,"""{"error":{"code":"model_not_found","message":"PRIVATE_TEST"}}""","missing",false,"模型不可用",generate:true);
        await Verify(400,"""{"error":{"param":"reasoning_effort","message":"PRIVATE_TEST"}}""","listed",false,"思考档位",generate:true);
        await Verify(200,"data: {\"error\":{\"code\":\"model_unavailable\",\"message\":\"PRIVATE_TEST\"}}\n\n","missing",false,"模型不可用",generate:true);
        log.WriteLine("PASS HTTP model selection, GET-only discovery, gateway aliases, Gemini, model/effort errors and redaction");
    }
}
