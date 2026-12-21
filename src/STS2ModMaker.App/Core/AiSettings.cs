using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using static Maker.Core.Workspace;
namespace Maker.Core;

// Only ciphertext is part of the persisted data model. Input secrets are separate from profile fields.
sealed record AiProfile
{
    public string Id {get;init;}="";
    public string Name {get;init;}="";
    public string Protocol {get;init;}="codex-cli";
    public string CodexPath {get;init;}="";
    public string BaseUrl {get;init;}="";
    public string Model {get;init;}="";
    public string ImageModel {get;init;}="";
    public string ReasoningEffort {get;init;}="none";
    public bool FastMode {get;init;}
    public bool Stream {get;init;}=true;
    public bool StrictJson {get;init;}=true;
    public decimal? Temperature {get;init;}
    public int? MaxTokens {get;init;}
    public int? ThinkingBudget {get;init;}
    public int TimeoutSeconds {get;init;}=120;
    public string ProxyUrl {get;init;}="";
    public string ApiKeyProtected {get;init;}="";
    public string ExtraHeadersProtected {get;init;}="";
    internal bool Cli=>Protocol=="codex-cli";
    internal bool OpenAI=>Protocol is "openai-chat" or "openai-responses";

    internal static AiProfile Default(CodexSettings s)=>new(){
        Id="local",Name="本机 Codex CLI",CodexPath=s.CodexPath,Model=s.Model,ReasoningEffort=s.ReasoningEffort,FastMode=s.FastMode,
        TimeoutSeconds=s.TimeoutSeconds
    };

    static string Protect(string value)=>value.Length==0?"":Convert.ToBase64String(
        ProtectedData.Protect(Encoding.UTF8.GetBytes(value),null,DataProtectionScope.CurrentUser));
    static string Reveal(string value)
    {
        if(value=="")return "";
        try{return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value),null,DataProtectionScope.CurrentUser));}
        catch(Exception e) when(e is CryptographicException or FormatException)
        {throw new InvalidOperationException("当前 Windows 用户无法读取凭据，请重新填写或清除。");}
    }
    internal string Key()=>Reveal(ApiKeyProtected);
    internal Dictionary<string,string> Headers()=>ExtraHeadersProtected==""?new():Decode<Dictionary<string,string>>(Reveal(ExtraHeadersProtected));

    internal JsonObject PublicView()
    {
        var dto=JsonSerializer.SerializeToNode(this,Json)!.AsObject();
        dto.Remove("apiKeyProtected");
        dto.Remove("extraHeadersProtected");
        dto["hasApiKey"]=ApiKeyProtected!="";
        dto["hasExtraHeaders"]=ExtraHeadersProtected!="";
        var key=Key();
        dto["apiKeyMask"]=key==""?"":key.Length<9?"****":(key.StartsWith("sk-",StringComparison.Ordinal)?"sk-":"")+"****"+key[^4..];
        return dto;
    }

    static string Url(string raw,bool proxy)
    {
        if(!Uri.TryCreate(raw.Trim(),UriKind.Absolute,out var uri)||uri.Scheme is not ("http" or "https")||
           uri.Query!=""||uri.Fragment!=""||uri.UserInfo!=""||proxy&&uri.AbsolutePath!="/")
            throw new ArgumentException(proxy?"代理地址需要 http(s)://主机:端口，不含账号或路径。":"Base URL 需要 http(s) 地址，不含账号、查询参数或片段。");
        if(!proxy&&!uri.IsLoopback&&uri.Scheme!="https")throw new ArgumentException("非本机 API 请使用 HTTPS。");
        return uri.AbsoluteUri.TrimEnd('/');
    }

    static void HeaderValue(string value)
    {
        if(value.Length>8192||value.Any(c=>c is <' ' or >'~'))throw new ArgumentException("密钥或请求头包含非法字符或过长。");
    }
    static string ProtectHeaders(string raw)
    {
        var headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        void Add(string name,string value)
        {
            if(!Regex.IsMatch(name,@"\A[A-Za-z0-9_-]{1,80}\z")||name.ToLowerInvariant() is
                "host" or "authorization" or "x-api-key" or "x-goog-api-key" or "anthropic-version" or "content-length" or
                "content-type" or "transfer-encoding" or "connection" or "proxy-authorization" or "cookie" or "x-studio" or "origin" ||
                !headers.TryAdd(name,value))throw new ArgumentException("请求头重复、名称无效或与协议内置请求头冲突。");
            HeaderValue(value);
        }
        if(raw.StartsWith('{'))
        {
            try
            {
                using var doc=JsonDocument.Parse(raw);
                foreach(var h in doc.RootElement.EnumerateObject())Add(h.Name,h.Value.GetString()??"");
            }
            catch(Exception e) when(e is JsonException or InvalidOperationException){throw new ArgumentException("请求头应为 JSON 字符串字典或每行一个 Name: Value。");}
        }
        else foreach(var line in raw.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries))
        {
            int split=line.IndexOf(':');
            if(split<=0)throw new ArgumentException("请按每行 Name: Value 填写请求头。");
            Add(line[..split].Trim(),line[(split+1)..].Trim());
        }
        return Protect(Encode(headers));
    }

    internal static AiProfile Edit(JsonElement input,AiProfile? prior)
    {
        var draft=input.Deserialize<AiProfile>(Json)!;
        var item=draft with {
            Id=prior?.Id??Guid.NewGuid().ToString("N"),Name=draft.Name.Trim(),Model=draft.Model.Trim(),
            ImageModel=draft.OpenAI?draft.ImageModel.Trim():"",
            ApiKeyProtected="",ExtraHeadersProtected="",CodexPath=draft.Cli?draft.CodexPath.Trim():"",
            BaseUrl=draft.Cli?"":Url(draft.BaseUrl,false),
            ProxyUrl=draft.Cli||string.IsNullOrWhiteSpace(draft.ProxyUrl)?"":Url(draft.ProxyUrl,true)
        };
        if(item.Cli && !input.TryGetProperty("timeoutSeconds",out _))
            return item with{TimeoutSeconds=prior is {Cli:true}?prior.TimeoutSeconds:CodexSettings.DefaultIdleSeconds};
        if(item.Cli)return item;
        string Secret(string field,string clear,string stored,bool headers)
        {
            if(input.TryGetProperty(clear,out var c)&&c.GetBoolean())return "";
            var raw=input.TryGetProperty(field,out var val)?val.GetString()?.Trim():"";
            if(!string.IsNullOrEmpty(raw))
            {
                if(headers)return ProtectHeaders(raw);
                HeaderValue(raw);
                return Protect(raw);
            }
            if(stored!="" && (prior!.BaseUrl!=item.BaseUrl || prior.Protocol!=item.Protocol))
                throw new ArgumentException("更换协议或地址后请重新输入或清除原凭据。");
            return stored;
        }
        return item with {
            ApiKeyProtected=Secret("apiKey","clearApiKey",prior?.ApiKeyProtected??"",false),
            ExtraHeadersProtected=Secret("extraHeaders","clearExtraHeaders",prior?.ExtraHeadersProtected??"",true)
        };
    }

    internal void Check(bool requireModel=true,bool requireKey=true)
    {
        if(Name.Length is <1 or >60 || Name.Any(char.IsControl))throw new ArgumentException("请填写 1–60 字符的方案名。");
        if(Protocol is not ("codex-cli" or "openai-chat" or "openai-responses" or "anthropic" or "gemini"))
            throw new ArgumentException("未知的 AI 协议。");
        const string modelId=@"\A[A-Za-z0-9][A-Za-z0-9._/+:@-]{0,199}\z";
        if((Model.Length>0||requireModel&&!Cli)&&!Regex.IsMatch(Model,modelId))
            throw new ArgumentException("请填写有效模型 ID。");
        if(ImageModel.Length>0&&(!OpenAI||!Regex.IsMatch(ImageModel,modelId)))
            throw new ArgumentException("请填写有效的图像模型 ID，或留空关闭生图。");
        if(!CodexSettings.Efforts.Contains(ReasoningEffort))throw new ArgumentException("思考档位无效。");
        if(Cli)
        {
            if(TimeoutSeconds is <1 or >3600)throw new ArgumentException("CLI 空闲超时需为 1–3600 秒。");
            return;
        }
        if(requireKey&&!new Uri(Url(BaseUrl,false)).IsLoopback && ApiKeyProtected=="")throw new ArgumentException("远程方案需要 API Key。");
        if(TimeoutSeconds is <1 or >3600 || MaxTokens is <1 || Temperature is <0 or >2)
            throw new ArgumentException("超时需为 1–3600 秒，生成上限应大于 0，温度为 0–2。");
        if(Protocol=="anthropic"&&ThinkingBudget is int budget&&(budget<1024||budget>=(MaxTokens??8192)))
            throw new ArgumentException("Claude 思考预算应至少 1024，且小于最大输出（默认 8192）。");
    }
}

sealed record AiPreferences
{
    public bool AutoBuild {get;init;}=true;
    public int AutoFixRounds {get;init;}=2;
    public bool AutoDeploy {get;init;}
    public bool PreferGpt {get;init;}=true;
    internal static AiPreferences From(CodexSettings s)=>new(){AutoBuild=s.AutoBuild,AutoDeploy=s.AutoDeploy,
        AutoFixRounds=s.AutoFixRounds,PreferGpt=s.GptAutonomy};
}

sealed record AiSettings
{
    public int FormatVersion {get;init;}
    public required string ActiveProfileId {get;init;}
    public required AiProfile[] Profiles {get;init;}
    public bool AutoBuild {get;init;}
    public int AutoFixRounds {get;init;}
    public bool AutoDeploy {get;init;}
    public bool PreferGpt {get;init;}
    internal AiProfile Current=>Find(ActiveProfileId);
    internal AiProfile Find(string id)=>Profiles.SingleOrDefault(p=>p.Id==id)??throw new ArgumentException("方案不存在，请刷新。");
    internal static AiSettings Read(string json)
    {
        var saved=Decode<AiSettings>(json);
        // v1 used 300s for every new CLI profile. Only migrate that old default.
        if(saved.FormatVersion>=2)return saved;
        return saved with {FormatVersion=2,Profiles=saved.Profiles.Select(p=>p.Cli&&p.TimeoutSeconds==300
            ?p with{TimeoutSeconds=CodexSettings.DefaultIdleSeconds}:p).ToArray()};
    }
    internal static AiSettings Load(string folder)
    {
        var path=Path.Combine(folder,"ai_providers.json");
        if(File.Exists(path))
        {
            var saved=Read(File.ReadAllText(path));
            var local=saved.Find("local");
            if(!CodexSettings.ValidPath(local.CodexPath))
            {
                var detected=CodexSettings.Load(folder).CodexPath;
                if(detected!=local.CodexPath)
                {
                    saved=saved with{Profiles=saved.Profiles.Select(p=>p==local?p with{CodexPath=detected}:p).ToArray()};
                    saved.WriteFile(folder);
                }
            }
            return saved;
        }
        var s=CodexSettings.Load(folder);
        if(s.TimeoutSeconds==300)s=s with{TimeoutSeconds=CodexSettings.DefaultIdleSeconds};
        var fresh=new AiSettings{FormatVersion=2,ActiveProfileId="local",Profiles=[AiProfile.Default(s)],AutoBuild=s.AutoBuild,
            AutoDeploy=s.AutoDeploy,AutoFixRounds=s.AutoFixRounds,PreferGpt=s.GptAutonomy};
        fresh.WriteFile(folder);
        return fresh;
    }

    internal object View()=>new{ActiveProfileId,AutoBuild,AutoFixRounds,AutoDeploy,PreferGpt,profiles=Profiles.Select(p=>p.PublicView()).ToArray()};
    internal CodexSettings Runtime(AiProfile p)=>new(){CodexPath=p.CodexPath,Model=p.Model,ReasoningEffort=p.ReasoningEffort,
        FastMode=p.FastMode,TimeoutSeconds=p.TimeoutSeconds,AutoBuild=AutoBuild,AutoFixRounds=AutoFixRounds,AutoDeploy=AutoDeploy,GptAutonomy=PreferGpt};

    internal AiProfile Draft(JsonElement body)
    {
        if(!body.TryGetProperty("profile",out var input))return body.TryGetProperty("id",out var key)?Find(key.GetString()!):Current;
        var id=input.TryGetProperty("id",out var value)?value.GetString():"";
        var profile=AiProfile.Edit(input,string.IsNullOrEmpty(id)?null:Find(id));
        if(profile.Id=="local"&&!profile.Cli)throw new ArgumentException("内置方案需保留 Codex CLI 协议。请另建方案。");
        return profile;
    }
    internal AiSettings Save(AiProfile p,AiPreferences prefs)
    {
        p.Check(requireKey:false);
        if(p.Cli)Runtime(p).Check();
        if(prefs.AutoFixRounds is <0 or >2 || prefs.AutoDeploy&&!prefs.AutoBuild)
            throw new ArgumentException("自动修复限 0–2 轮，自动部署需要开启自动编译。");
        return this with {ActiveProfileId=p.Id,Profiles=Profiles.Any(o=>o.Id==p.Id)?
            Profiles.Select(o=>o.Id==p.Id?p:o).ToArray():[..Profiles,p],
            AutoBuild=prefs.AutoBuild,AutoDeploy=prefs.AutoDeploy,AutoFixRounds=prefs.AutoFixRounds,PreferGpt=prefs.PreferGpt};
    }
    internal AiSettings Remove(string id)
    {
        if(Find(id).Id=="local")throw new ArgumentException("不能删除内置方案。");
        return this with{ActiveProfileId=ActiveProfileId==id?"local":ActiveProfileId,Profiles=Profiles.Where(p=>p.Id!=id).ToArray()};
    }
    internal void WriteFile(string folder)=>Write(Path.Combine(folder,"ai_providers.json"),Encode(this));
}
