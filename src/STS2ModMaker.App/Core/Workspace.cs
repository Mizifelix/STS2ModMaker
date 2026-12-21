using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using System.Text.RegularExpressions;

namespace Maker.Core;

static class Workspace
{
    public static string Root { get; } = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
    public static string Game { get; private set; } = "";
    public static string Data => Path.Combine(Game, "data_sts2_windows_x86_64");
    public static string Dll => Path.Combine(Data, "sts2.dll");
    public static string Pck => Path.Combine(Game, "SlayTheSpire2.pck");
    public static string Local(params string[] parts) => Path.Combine([Root, ..parts]);
    public static string Cache(params string[] parts) => Local("cache",Path.Combine(parts));
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) {
        WriteIndented=true, Encoder=JavaScriptEncoder.Create(UnicodeRanges.All)
    };
    public static string Encode<T>(T value) => JsonSerializer.Serialize(value,Json);
    public static T Decode<T>(string value) => JsonSerializer.Deserialize<T>(value,Json) ?? throw new InvalidDataException("空 JSON");
    public static string Hash(string path) { using var s = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(s)); }
    public static void Write(string path,string text)
    {
        File.WriteAllText(path+".tmp",text);
        File.Move(path+".tmp",path,true);
    }
    public static byte[] Resource(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }
    public static void Track(int pid)
    {
        if(Environment.GetEnvironmentVariable("STS2_VERIFY_PIDS")=="1")
            lock(typeof(Workspace)) File.AppendAllText(Cache("verified-pids.txt"),pid+Environment.NewLine);
    }
    public static string Id(string value)
    {
        if (!Regex.IsMatch(value,@"\A[A-Za-z][A-Za-z0-9_]{0,63}\z") ||
            Regex.IsMatch(value, @"^(con|prn|aux|nul|com[0-9]|lpt[0-9])$",RegexOptions.IgnoreCase))
            throw new ArgumentException($"ID「{value}」须以英文字母起始，仅限字母、数字和下划线，最多 64 字符，不能为设备名。");
        return value;
    }
    public static void Init(bool headless)
    {
        var tmp = Directory.CreateDirectory(Cache("tmp")).FullName;
        void Set(string k,string v) => Environment.SetEnvironmentVariable(k,v);
        Set("TEMP",tmp); Set("TMP",tmp);
        Set("DOTNET_CLI_HOME",Cache("cli"));
        if(string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("NUGET_PACKAGES")))
            Set("NUGET_PACKAGES",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".nuget","packages"));
        Set("DOTNET_CLI_TELEMETRY_OPTOUT","1"); Set("DOTNET_GENERATE_ASPNET_CERTIFICATE","false");
        Set("DOTNET_ADD_GLOBAL_TOOLS_TO_PATH","0"); Set("DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE","true");
        Set("DOTNET_NOLOGO","1"); Set("DOTNET_CLI_UI_LANGUAGE","en-US");
        Set("NUGET_HTTP_CACHE_PATH",Cache("http"));
        Directory.SetCurrentDirectory(Root);
        string config = Local("game.path");
        string? configured = File.Exists(config) ? File.ReadAllText(config).Trim() : null;
        var selected = SteamPaths.Find(Root, configured, SteamPaths.ClientDirectory());
        if (selected == null)
        {
            if (headless) throw new DirectoryNotFoundException($"未找到游戏，请将游戏根目录写入 {config}");
            using var dialog = new FolderBrowserDialog { Description="选择含 SlayTheSpire2.pck 的游戏根目录" };
            if (dialog.ShowDialog()!=DialogResult.OK || !SteamPaths.IsGame(dialog.SelectedPath)) throw new DirectoryNotFoundException("游戏目录必须包含 SlayTheSpire2.pck 和 data_sts2_windows_x86_64 下的 sts2.dll。");
            selected = dialog.SelectedPath;
        }
        Game = selected;
        if (configured!=Game) Write(config,Game);
        InitWebView();
    }

    internal static void InitWebView()
    {
        var folder = Directory.CreateDirectory(Cache("native")).FullName;
        var loader = Path.Combine(folder,"WebView2Loader.dll");
        byte[] bytes = Resource("WebView2Loader.dll");
        if (!File.Exists(loader) || !bytes.AsSpan().SequenceEqual(File.ReadAllBytes(loader))) File.WriteAllBytes(loader,bytes);
        Microsoft.Web.WebView2.Core.CoreWebView2Environment.SetLoaderDllFolderPath(folder);
    }
}

sealed class ChildRunner(CancellationToken stop,CliProcessGroup? group=null)
{
    public Task<string> Run(string exe, string cwd, params string[] args) => Run(CancellationToken.None,exe,cwd,args);
    public async Task<string> Run(CancellationToken task,string exe,string cwd,params string[] args)
    {
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(stop,task);
        var token=linked.Token;
        var info = new ProcessStartInfo(exe) { WorkingDirectory=cwd,CreateNoWindow=true,UseShellExecute=false,
            RedirectStandardOutput=true,RedirectStandardError=true, StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8 };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        token.ThrowIfCancellationRequested();
        using var p = Process.Start(info)!;
        try{group?.Attach(p);}
        catch
        {
            if(!p.HasExited)p.Kill(true);
            throw;
        }
        Workspace.Track(p.Id);
        using var cancel = token.Register(()=> { if (!p.HasExited) p.Kill(true); });
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        string result = await stdout + await stderr;
        token.ThrowIfCancellationRequested();
        if (p.ExitCode!=0) throw new InvalidOperationException($"{Path.GetFileName(exe)} exit={p.ExitCode}\n{result}");
        return result;
    }
}
