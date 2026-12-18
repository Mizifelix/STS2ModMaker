using System.Diagnostics;
using System.Text.Json;
using static Maker.Core.Workspace;
namespace Maker.Core;

static partial class Smoke
{
    static string ProviderFile=>Path.Combine(OfflineCodex.Folder,"ai_providers.json");
    public static void PrepareGateway(string folder)
    {
        // Only the isolated smoke store. Start from an actual legacy file on every run.
        var root=Directory.CreateDirectory(folder).FullName;
        var legacy=CodexSettings.Load(Path.Combine(root,"probe-home")) with{ReasoningEffort="xhigh",AutoFixRounds=1,GptAutonomy=false};
        legacy.Save(root);
        File.Delete(ProviderFile);
    }
    static async Task MigrationChecks(Func<string,object,Task<string>> api)
    {
        var config=Decode<AiSettings>(File.ReadAllText(ProviderFile));
        var dto=await api("codex/providers",new{});
        Test(config.ActiveProfileId=="local"&&config.Profiles.Length==1&&config.Current.Protocol=="codex-cli"&&
            config.Current.Name=="本机 Codex CLI"&&config.Current.ReasoningEffort=="xhigh"&&config.AutoFixRounds==1&&
            !config.PreferGpt&&config.Runtime(config.Current)==CodexSettings.Load(OfflineCodex.Folder)&&dto.Contains("本机 Codex CLI"),
            "网关 旧配置无损迁移与本机默认方案");
    }

    static async Task ProviderChecks(GameDecompiler game,SmokeGateway gateway,Func<string,object,Task<string>> api)
    {
        var dir=OfflineCodex.Folder;
        var before=AiSettings.Load(dir);
        var globals=AiPreferences.From(before.Runtime(before.Current));
        var root=gateway.Url;
        string key=SmokeGateway.TestKey;
        string token=SmokeGateway.TestHeader;
        var http=new {name="星桥测试",protocol="openai-chat",baseUrl=root+"/v1/",apiKey=key,model="workshop-chat",extraHeaders="X-Workshop: "+token,
            reasoningEffort="low",temperature=0.4,maxTokens=2000,stream=true,strictJson=true,timeoutSeconds=15};
        var saved=await api("codex/saveProfile",new{profile=http,globals});
        var config=AiSettings.Load(dir);
        var initial=config.Current;
        var modelMissing=initial with {Model=""};
        modelMissing.Check(requireModel:false);
        bool rejected=false;
        try {modelMissing.Check();}
        catch(ArgumentException){rejected=true;}
        Test(rejected,"网关 HTTP 请求必须指定模型，拉取模型列表时可留空");
        string pid=initial.Id;
        var dto=await api("codex/providers",new{});
        string disk=File.ReadAllText(ProviderFile);
        Test(!disk.Contains(key)&&!disk.Contains(token)&&initial.Key()==key&&initial.Headers()["X-Workshop"]==token&&
            initial.ApiKeyProtected.Length>60&&!dto.Contains("Protected")&&!dto.Contains(key)&&!dto.Contains(token)&&
            dto.Contains("sk-****3456")&&dto.Contains("\"hasApiKey\": true")&&!saved.Contains(key),"网关 DPAPI CurrentUser 与 DTO 掩码");
        var blank=new{id=pid,name=http.name,http.protocol,http.baseUrl,apiKey="",clearApiKey=false,extraHeaders="",http.model,http.temperature,http.maxTokens,
            http.reasoningEffort,http.stream,timeoutSeconds=15};
        await api("codex/saveProfile",new{profile=blank});
        var updated=AiSettings.Load(dir).Current;
        Test(updated.ApiKeyProtected==initial.ApiKeyProtected&&updated.ExtraHeadersProtected==initial.ExtraHeadersProtected&&updated.Key()==key,"网关 留空沿用旧凭据");
        var reject=await api("codex/probe",new{profile=new{name="错误测试",http.protocol,baseUrl=root+"/reject/v1",http.model,apiKey=key}});
        Test(reject.Contains("401")&&!reject.Contains(key)&&!reject.Contains(token)&&!Decode<AiProbe>(reject).Ok,"网关 401 上游正文与密钥脱敏");
        var moved=await api("codex/probe",new{profile=new{id=pid,name="变更地址",http.protocol,baseUrl=root+"/other/v1",http.model}});
        Test(!Decode<AiProbe>(moved).Ok&&moved.Contains("原凭据"),"网关 不跨地址复用已存凭据");
        Test(Decode<AiProbe>(await api("codex/probe",new{id=pid})).Ok&&
            Decode<string[]>(await api("codex/models",new{id=pid})).Contains("jade-mini"),"网关 OpenAI 探测与模型列表");
        var activity=new List<string>();
        async Task Exercise(AiProfile profile)
        {
            profile.Check();
            var project=Defaults.Showcase();
            HashSet<string> kinds=[];
            string prompt=CodexPrompt.Compose(game,project,null,new Chat(),"做一张带条件的卡牌",false,http:true,outputKinds:kinds);
            var reply=await new HttpProvider(profile).Ask(config.Runtime(profile) with {OutputSchema=CodexContract.Schema(kinds)},prompt,activity.Add,CancellationToken.None);
            var edit=CodexContract.Apply(project,reply.Text,game,false);
            Test(edit.Project.Items.Last() is {Id:"Spark",Zh:"星火"}&&edit.Reply=="星火",
                "网关 "+profile.Protocol+(profile.Stream&&profile.Protocol!="gemini"?" SSE":" 非流式")+" 造卡");
        }
        await Exercise(updated);
        Test(gateway.Seen.IsSupersetOf(["schema","object"])&&activity.Any(v=>v.Contains("KB")),"网关 Chat 400 Schema 降级与流式进度");
        await Exercise(updated with {ApiKeyProtected="",ExtraHeadersProtected="",Model="ollama",Stream=false});
        Test(gateway.Seen.Contains("plain"),"网关 本地免 Key 与 422 提示词回退");
        foreach(bool stream in new[]{false,true})
        {
            await Exercise(updated with{Protocol="openai-responses",ReasoningEffort="high",FastMode=true,Stream=stream});
            await Exercise(updated with{Protocol="anthropic",BaseUrl=stream?root:root+"/v1",ThinkingBudget=1024,Stream=stream});
        }
        Test(Decode<string[]>(await api("codex/models",new{profile=new{name="Claude",protocol="anthropic",baseUrl=root+"/v1/",apiKey=key}})).Length==2,
            "网关 Claude 单一 v1 与认证、thinking 过滤");
        var gemini=updated with{Protocol="gemini",BaseUrl=root+"/v1beta",Model="gemini-local"};
        await Exercise(gemini);
        var gemList=await api("codex/models",new{profile=new{name="Gemini",protocol="gemini",baseUrl=root,apiKey=key}});
        Test(Decode<string[]>(gemList).Single()=="gemini-local"&&gateway.Seen.Contains("mime"),"网关 Gemini 认证头、MIME 回退与模型列表");
        await EventChecks(api,true);
        var p=Defaults.Sample();
        p.Id="GatewayCheck";
        var id=p.Id;
        await api("save",new{project=p});
        await api("codex/clear",new{id});
        var path=Cache("checks","projects",id+".json");
        var hash=Hash(path);
        var job=Decode<AssistantProgress>(await api("codex/start",new{id,text="新增星辉并修改星芒斩，用斩杀后置回费"}));
        async Task Wait()
        {
            using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(70));
            while(job.Running)
            {
                await Task.Delay(80,limit.Token);
                job=Decode<AssistantProgress>(await api("codex/poll",new{job.TaskId}));
            }
        }
        await Wait();
        var chat=File.ReadAllText(Path.Combine(dir,"codex_chats",id+".json"));
        var message=Decode<Chat>(chat).Messages.Last();
        if(job.Error!=null)throw new InvalidDataException(job.Error+" "+message.Details);
        var changed=Decode<Project>(await api("load",new{id}));
        var build=job.Build!;
        Test(job.Applied&&job.Deployment==null&&message.Repairs==1&&message.Model=="workshop-chat"&&message.ProfileName==http.name&&
            gateway.Seen.Contains("repair")&&changed.Items[0].Cost==2&&changed.Items[0].Png==p.Items[0].Png&&
            changed.Items.Last().PostCode.Contains("GainEnergy(")&&build.Log.Contains("error CS0117:")&&
            !chat.Contains(key)&&!chat.Contains(token)&&hash!=Hash(path),"网关 HTTP 护图合并、方案归属与同方案精准自愈");
        Test(build.Files.Count==3&&build.Log.Contains("0 Warning(s)")&&build.Log.Contains("0 Error(s)"),"GatewayCheck 真构建 0 Warning / 0 Error");
        Note(build.Log);
        await api("codex/undo",new{id,snapshot=message.Snapshot,onlyUnchanged=true});
        Test(hash==Hash(path),"网关 HTTP 整批撤销 SHA256 一致："+hash);

        await api("codex/saveProfile",new{profile=new{name="取消测试",http.protocol,http.baseUrl,http.apiKey,http.extraHeaders,model="wait",timeoutSeconds=20}});
        string cancelId=AiSettings.Load(dir).ActiveProfileId;
        job=Decode<AssistantProgress>(await api("codex/start",new{id,text="等待请求取消"}));
        await gateway.Started.Task.WaitAsync(TimeSpan.FromSeconds(8));
        var timer=Stopwatch.StartNew();
        await api("codex/stop",new{job.TaskId});
        await Wait();
        Test(job.Error=="任务已停止"&&!job.Applied&&timer.ElapsedMilliseconds<3000&&hash==Hash(path),"网关 停止 SSE 并保持工程原样");
        await api("codex/saveProfile",new{profile=new{id=cancelId,name="取消测试",http.protocol,http.baseUrl,http.model,clearApiKey=true,clearExtraHeaders=true}});
        Test(AiSettings.Load(dir).Current is {ApiKeyProtected:"",ExtraHeadersProtected:""},"网关 明确清除凭据");
        await api("codex/removeProfile",new{id=cancelId});
        await api("codex/activate",new{id="local"});
        Test(AiSettings.Load(dir).Current.Cli&&AiSettings.Load(dir).Profiles.Length==2,"网关 方案删除与激活持久化");
    }
}
