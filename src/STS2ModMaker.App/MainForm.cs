using System.Diagnostics;
using System.Runtime.InteropServices;
using Maker.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using static Maker.Core.Workspace;

namespace Maker;

sealed class MainForm : Form
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    [DllImport("advapi32.dll")]
    static extern bool IsTokenRestricted(Microsoft.Win32.SafeHandles.SafeAccessTokenHandle token);
    readonly WebView2 view=new(){Dock=DockStyle.Fill,DefaultBackgroundColor=Color.FromArgb(14,20,27)};
    readonly Label loading=new(){Text="尖 塔 工 坊    /    正在整理藏书…",Dock=DockStyle.Fill,ForeColor=Color.Wheat,TextAlign=ContentAlignment.MiddleCenter};
    readonly CancellationTokenSource stop=new();
    readonly RegisteredWaitHandle registration;
    readonly RegisteredWaitHandle? setupRegistration;
    SetupWizardForm? wizard;
    readonly bool smoke;
    readonly bool isolated;
    LocalApiServer? api;
    Process? browser;
    public int ExitCode {get;private set;}
    public MainForm(bool smoke, EventWaitHandle wake,EventWaitHandle configure)
    {
        this.smoke=smoke;
        isolated=smoke||Environment.GetEnvironmentVariable("STS2_VERIFY_PIDS")=="1";
        Text="尖塔工坊  ·  AI 助手  ·  杀戮尖塔 2 Mod 制作器";
        Icon=Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        MinimumSize=new Size(1080,700);
        Size=new Size(1490,950); StartPosition=FormStartPosition.CenterScreen;
        BackColor=Color.FromArgb(14,20,27);
        if(smoke){Opacity=0;ShowInTaskbar=false;}
        Controls.Add(loading);
        int dark=1;
        DwmSetWindowAttribute(Handle,20,ref dark,sizeof(int));
        void ActivateWorkshop()
        {
            if(WindowState==FormWindowState.Minimized) WindowState=FormWindowState.Normal;
            Show();Activate(); BringToFront();
        }
        registration=ThreadPool.RegisterWaitForSingleObject(wake,(_,_)=>BeginInvoke(ActivateWorkshop),null,-1,false);
        if(!isolated)setupRegistration=ThreadPool.RegisterWaitForSingleObject(configure,(_,_)=>BeginInvoke(()=>{
            ActivateWorkshop();
            OpenSetup();
        }),null,-1,false);
        Shown+=Start;
    }

    void OpenSetup()
    {
        if(wizard!=null){wizard.Activate();return;}
        string config=Local("game.path");
        try
        {
            using var dialog=new SetupWizardForm(File.Exists(config)?File.ReadAllText(config):Game,[Game],true);
            wizard=dialog;
            // The running index, API and deployment target must stay on the same install.
            if(dialog.ShowDialog(this)==DialogResult.OK)Write(config,dialog.SelectedGame);
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this,e.Message,"无法读写游戏路径",MessageBoxButtons.OK,MessageBoxIcon.Error);
        }
        finally{wizard=null;}
    }
    async void Start(object? sender, EventArgs args)
    {
        try
        {
            var child=new ChildRunner(stop.Token);
            var game=new GameDecompiler(child);
            var builder=new ModBuilder(game,child);
            ProjectStore store=new(isolated?Cache("checks","projects"):Local("projects"));
            if(smoke) Smoke.Begin();
            await Task.Run(()=>smoke?game.RefreshSources():game.Scan());
            stop.Token.ThrowIfCancellationRequested();
            var aiRoot=isolated?Cache("checks","assistant"):Local("cache");
            await using var gateway=smoke?new SmokeGateway():null;
            if(smoke)Smoke.PrepareGateway(aiRoot);
            var assistant=new CodexAssistant(store,game,builder,aiRoot,AiSettings.Load(aiRoot),isolated?new OfflineCodex():new CodexCli(aiRoot,game),stop.Token,isolated?null:Desktop);
            api=new(game,store,builder,assistant,isolated?null:Desktop);
            api.Start();
            if(!isolated)_=Task.Run(async ()=>{
                try {await builder.Warm(stop.Token);}
                catch(OperationCanceledException) when(stop.IsCancellationRequested) {}
                catch(Exception error){File.WriteAllText(Cache("restore-error.txt"),error.Message);}
            });
            if(smoke) await Smoke.Run(game,api,builder,gateway!);
            try
            {
                await Web();
                if(!isolated) GuardClosing(assistant);
            }
            catch(Exception ex) when(!smoke&&!stop.IsCancellationRequested)
            {
                File.WriteAllText(Cache("webview-error.txt"),ex.ToString());
                Fallback();
            }
            if(smoke)
            {
                await Smoke.Ui(view,gateway!.Url);
                Smoke.Note("PASS WebView2 页面与交互\nALL PASS");
                Close();
            }
        }
        catch(Exception e) when(!stop.IsCancellationRequested)
        {
            ExitCode=1;
            if(smoke) Smoke.Note("FAIL "+e);
            else if(isolated) File.WriteAllText(Cache("verify-error.txt"),"FAIL "+e);
            else MessageBox.Show(this,e.Message,"工坊错误",MessageBoxButtons.OK,MessageBoxIcon.Error);
            Close();
        }
        catch(Exception) when(stop.IsCancellationRequested) { }
    }
    internal static string BrowserArguments()
    {
        // A restricted Windows account may not create another restricted renderer token.
        using var identity=System.Security.Principal.WindowsIdentity.GetCurrent();
        var restricted=IsTokenRestricted(identity.AccessToken);
        const string local="--disable-background-networking --no-first-run --disable-component-update";
        string mode=restricted?" --single-process --disable-gpu --disable-gpu-compositing --in-process-gpu":"";
        return local+mode;
    }

    async Task Web()
    {
        var options=new CoreWebView2EnvironmentOptions(BrowserArguments());
        if(smoke) Smoke.Note("WebView2: create environment "+options.AdditionalBrowserArguments);
        var profile=smoke?Cache("checks","webview2"):Environment.GetEnvironmentVariable("STS2_VERIFY_PIDS")=="1"
            ?Cache("checks","gui-webview2"):Cache("webview2");
        var env=await CoreWebView2Environment.CreateAsync(null,profile,options).WaitAsync(TimeSpan.FromSeconds(22),stop.Token);
        if(smoke) Smoke.Note("WebView2: create controller");
        Controls.Add(view);
        await view.EnsureCoreWebView2Async(env).WaitAsync(TimeSpan.FromSeconds(25),stop.Token);
        if(smoke) Smoke.Note("WebView2: navigate");
        var core=view.CoreWebView2;
        if(!smoke)
        {
            void Fit()=>view.ZoomFactor=Math.Clamp(ClientSize.Width/1440d*96d/DeviceDpi,0.65,1.0);
            Fit();
            Resize+=(_,_)=>{if(WindowState!=FormWindowState.Minimized)Fit();};
            // Each launch uses a fresh loopback origin. Seed its localStorage with the user's last drag.
            var devFile=Cache("advanced-view.txt");
            var heightFile=Cache("dock-height.txt");
            var origin=api!.Origin+"/";
            if(File.Exists(devFile)&&File.ReadAllText(devFile)=="true")
                await core.AddScriptToExecuteOnDocumentCreatedAsync(
                    $"if(location.href==={Encode(origin)})localStorage.setItem('sts2.advanced','true');");
            if(File.Exists(heightFile)&&int.TryParse(File.ReadAllText(heightFile),out var height))
                await core.AddScriptToExecuteOnDocumentCreatedAsync(
                    $"if(location.href==={Encode(origin)})localStorage.setItem('sts2.dockHeight',{height});");
            var draftFile=Cache("draft-height.txt");
            if(File.Exists(draftFile)&&int.TryParse(File.ReadAllText(draftFile),out var draftHeight))
                await core.AddScriptToExecuteOnDocumentCreatedAsync(
                    $"if(location.href==={Encode(origin)})localStorage.setItem('sts2.draftHeight',{draftHeight});");
            var composerFile=Cache("composer-height.txt");
            if(File.Exists(composerFile)&&int.TryParse(File.ReadAllText(composerFile),out var composerHeight))
                await core.AddScriptToExecuteOnDocumentCreatedAsync(
                    $"if(location.href==={Encode(origin)})localStorage.setItem('sts2.composerHeight',{composerHeight});");
            core.WebMessageReceived+=(_,message)=>{
                if(message.Source!=origin)return;
                var value=message.WebMessageAsJson;
                if(value is "true" or "false")File.WriteAllText(devFile,value);
                else if(int.TryParse(value,out var h)&&(h==0||h>=180))File.WriteAllText(heightFile,h.ToString());
                else if(value.StartsWith("\"draft:")&&value.EndsWith('"')&&int.TryParse(value[7..^1],out h)&&h>=180)
                    File.WriteAllText(draftFile,h.ToString());
                else if(value.StartsWith("\"composer:")&&value.EndsWith('"')&&int.TryParse(value[10..^1],out h)&&h>=76)
                    File.WriteAllText(composerFile,h.ToString());
            };
        }
        core.ProcessFailed+=(_,e)=>{if(smoke) Smoke.Note($"WebView2 {e.ProcessFailedKind}: {e.Reason}");};
        core.Settings.AreDefaultContextMenusEnabled=false;
        core.Settings.IsStatusBarEnabled=false;
        core.Settings.AreDevToolsEnabled=false;
        core.Settings.IsPasswordAutosaveEnabled=false;
        core.Settings.IsGeneralAutofillEnabled=false;
        core.NewWindowRequested+=(_,e)=>e.Handled=true;
        core.NavigationStarting+=(_,e)=>e.Cancel=!e.Uri.StartsWith(api!.Origin+"/",StringComparison.Ordinal);
        core.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
        var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        core.NavigationCompleted+=(_,e)=>{
            if(e.IsSuccess)done.TrySetResult();
            else done.TrySetException(new IOException(e.WebErrorStatus.ToString()));
        };
        if(smoke)
        {
            var js=Encode(System.Text.Encoding.UTF8.GetString(Resource("web/studio.js"))+"\n"+System.Text.Encoding.UTF8.GetString(Resource("web/events.js"))+"\n"+System.Text.Encoding.UTF8.GetString(Resource("web/focus.js"))+"\n"+System.Text.Encoding.UTF8.GetString(Resource("web/app.js"))+"\n"+System.Text.Encoding.UTF8.GetString(Resource("web/providers.js"))+"\n"+System.Text.Encoding.UTF8.GetString(Resource("web/assistant.js"))+"\n"+System.Text.Encoding.UTF8.GetString(Resource("web/tasks.js"))+"\n"+System.Text.Encoding.UTF8.GetString(Resource("web/speed.js"))+"\n"+System.Text.Encoding.UTF8.GetString(Resource("web/workbench.js"))+"\n"+System.Text.Encoding.UTF8.GetString(Resource("web/ancients.js"))+"\n"+System.Text.Encoding.UTF8.GetString(Resource("web/gallery.js"))+"\n"+System.Text.Encoding.UTF8.GetString(Resource("web/composer.js")));
            string check=await view.ExecuteScriptAsync("(()=>{try{new Function("+js+");return 'ok'}catch(e){return e.message}})()").WaitAsync(TimeSpan.FromSeconds(12));
            if(check!="\"ok\"")throw new InvalidDataException("JavaScript 语法："+check);
            Smoke.Note("PASS JavaScript 语法");
        }
        core.Navigate(api!.Origin+"/");
        await done.Task.WaitAsync(TimeSpan.FromSeconds(30),stop.Token);
        view.BringToFront(); loading.Hide();
        if(Environment.GetEnvironmentVariable("STS2_VERIFY_PIDS")=="1")
            foreach(var proc in env.GetProcessInfos()) Track((int)proc.ProcessId);
        if(smoke) Smoke.Note("PASS WebView2Loader 浏览器 PID="+core.BrowserProcessId+"  runtime="+env.BrowserVersionString);
    }
    void GuardClosing(CodexAssistant assistant)
    {
        bool checking=false;
        FormClosing+=Check;
        async void Check(object? sender,FormClosingEventArgs e)
        {
            if(e.CloseReason!=CloseReason.UserClosing)return;
            e.Cancel=true;
            if(checking)return;
            checking=true;
            view.Enabled=false;
            List<string> warnings;
            try
            {
                var json=await view.ExecuteScriptAsync("""
                    (()=>{
                      if(document.body.dataset.ready!=='ok')return [];
                      const notes=[];
                      if(dirty)notes.push('工程有未保存的更改。');
                      if(taskDesk.hasDraft)notes.push('助手中有未发送的草稿。');
                      if(modal.open&&modal.querySelector('input,textarea,select')||!$('#aiSettings').hidden)
                        notes.push('编辑窗口尚未关闭。');
                      if(busy||live.uploading||taskDesk.sending||taskDesk.committing||workshopAI.running)
                        notes.push('正在执行任务或构建。');
                      return notes
                    })()
                    """).WaitAsync(TimeSpan.FromSeconds(3));
                warnings=json=="null"?["无法读取编辑状态。"]:Decode<List<string>>(json);
            }
            catch(Exception error) when(error is TimeoutException or InvalidOperationException or COMException)
            {
                warnings=["无法读取编辑状态："+error.Message];
            }
            if(stop.IsCancellationRequested)return;
            if(assistant.RunningJobs&&!warnings.Contains("正在执行任务或构建。"))warnings.Add("后台任务仍在运行。");
            if(warnings.Count>0&&MessageBox.Show(this,string.Join("\n",warnings)+"\n\n仍要退出尖塔工坊吗？",
                "确认退出",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)
            {
                view.Enabled=true;
                checking=false;
                return;
            }
            FormClosing-=Check;
            BeginInvoke(Close);
        }
    }
    void Fallback()
    {
        view.Dispose();
        var exe=(from d in new[]{Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.LocalApplicationData}
            from n in new[]{@"Microsoft\Edge\Application\msedge.exe",@"Google\Chrome\Application\chrome.exe"}
            let f=Path.Combine(Environment.GetFolderPath(d),n) where File.Exists(f) select f).FirstOrDefault()
            ?? throw new FileNotFoundException("未找到 WebView2 或 Edge/Chrome。请双击「重新配置游戏路径与环境.cmd」安装 WebView2 运行时。");
        var info=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true};
        foreach(var a in new[]{"--app="+api!.Origin+"/","--user-data-dir="+Cache("fallback"),"--no-first-run","--disable-background-mode","--disable-background-networking"}) info.ArgumentList.Add(a);
        browser=Process.Start(info)!;
        browser.EnableRaisingEvents=true;
        browser.Exited+=(_,_)=>BeginInvoke(Close);
        loading.Text="WebView2 初始化失败，已启用独立浏览器窗口。关闭此窗口将退出。";
        WindowState=FormWindowState.Minimized;
    }
    object? Desktop(string name,Project? p) => Invoke(new Func<object?>(()=>
    {
        if(name=="setup")
        {
            BeginInvoke(OpenSetup);
            return "游戏路径修改后，下次启动工坊生效。";
        }
        if(name is "png" or "import")
        {
            using var pick=new OpenFileDialog{Filter=name=="png"?"PNG 图像|*.png":"工程 JSON|*.json",RestoreDirectory=true};
            if(pick.ShowDialog(this)!=DialogResult.OK)return null;
            if(name=="import")return ProjectStore.Import(pick.FileName);
            byte[] data=File.ReadAllBytes(pick.FileName);
            PckArchive.Texture(data);
            return Convert.ToBase64String(data);
        }
        if(name is "export" or "exportPng")
        {
            bool png=name=="exportPng";
            var item=png?p!.Items.Single():null;
            string suffix=png?".png":".json";
            var folder=Directory.CreateDirectory(Local("exports")).FullName;
            using var dlg=new SaveFileDialog{Filter=png?"PNG 图像|*.png":"工程 JSON|*.json",InitialDirectory=folder,FileName=Id(p!.Id)+(png?"_"+Id(item!.Id):"")+suffix,RestoreDirectory=true};
            if(dlg.ShowDialog(this)!=DialogResult.OK)return null;
            string path=Path.GetFullPath(dlg.FileName);
            if(!string.Equals(Path.GetDirectoryName(path),folder,StringComparison.OrdinalIgnoreCase)||!path.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))
                throw new IOException("请选择工坊 exports 目录并保留 "+suffix+" 扩展名");
            if(png)
            {
                byte[] bytes=Convert.FromBase64String(item!.Png);
                PckArchive.Texture(bytes);
                File.WriteAllBytes(path+".tmp",bytes);
                File.Move(path+".tmp",path,true);
            }
            else Write(path,Encode(p));
            return path;
        }
        if(name=="game")
        {
            AncientPlay.LaunchGame();
            return "已请求 Steam 启动杀戮尖塔 2";
        }
        string target=name=="mods"?Path.Combine(Game,"mods"):Local(name,Id(p!.Id));
        if(!Directory.Exists(target))throw new DirectoryNotFoundException("目录尚不存在："+target);
        Process.Start(new ProcessStartInfo("explorer.exe"){ArgumentList={target},UseShellExecute=false});
        return target;
    }));
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        registration.Unregister(null);
        setupRegistration?.Unregister(null);
        stop.Cancel();
        api?.Dispose();
        view.Dispose();
        if(browser is { HasExited:false }) browser.Kill(true);
        browser?.Dispose();
        base.OnFormClosed(e);
    }
}
