using Maker.Core;
using static Maker.Core.Workspace;

namespace Maker;

static class Program
{
    internal enum Mode { Desktop, Setup, Smoke, Check, UiCheck, Bundle, Scene, OfflineScene, Probe, Invalid }

    internal static Mode Parse(string[] args) => args switch
    {
        [] => Mode.Desktop,
        ["--setup"] => Mode.Setup,
        ["--codex-offline-probe",..] => Mode.Probe,
        ["--workshop-check"] => Mode.Check,
        ["--workshop-ui-check"] => Mode.UiCheck,
        ["--ancient-bundle"] => Mode.Bundle,
        ["--ancient-scene-check","--offline"] => Mode.OfflineScene,
        ["--ancient-scene-check"] => Mode.Scene,
        _ when args.Contains("--smoke-test") => Mode.Smoke,
        _ => Mode.Invalid
    };

    [STAThread]
    static int Main(string[] args)
    {
        var mode=Parse(args);
        switch(mode)
        {
            case Mode.Probe:return OfflineCodex.Probe(args);
            case Mode.Check:return WorkshopCheck.Run();
            case Mode.UiCheck:return Smoke.OfflineUi();
            case Mode.Bundle:return AncientPlay.Package().GetAwaiter().GetResult();
            case Mode.OfflineScene:return SceneCompileTests.Run().GetAwaiter().GetResult();
            case Mode.Scene:return AncientPlay.Package(true).GetAwaiter().GetResult();
            case Mode.Invalid:return 2;
        }
        bool smoke=mode==Mode.Smoke;
        bool isolated=smoke||Environment.GetEnvironmentVariable("STS2_VERIFY_PIDS")=="1";
        bool setup=!isolated&&mode==Mode.Setup;
        ApplicationConfiguration.Initialize();
        if(!isolated && SetupEnvironment.IsArchivePreview(Root,Path.GetTempPath(),Environment.GetEnvironmentVariable("TEMP")))
        {
            MessageBox.Show("请先右键【全部解压缩】到普通文件夹后再双击启动。","尖塔工坊");
            return 1;
        }
        // Verification gets its own instance group. Never activate a user's editor from a check.
        var scope=smoke?".smoke":isolated?".verify":".codex";
        using var mutex=new Mutex(true,@"Local\STS2ModMaker.desktop"+scope,out bool first);
        using var wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\STS2ModMaker.wake"+scope);
        using var configure=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\STS2ModMaker.setup"+scope);
        if(!first)
        {
            if(!smoke) (setup?configure:wake).Set();
            return smoke?2:0;
        }
        try
        {
            if(!Init(isolated,setup))return 0;
            using var main=new MainForm(smoke,wake,configure);
            Application.Run(main);
            return main.ExitCode;
        }
        catch(Exception e)
        {
            if(isolated) File.WriteAllText(Cache(smoke?"smoke.txt":"verify-error.txt"),"FAIL "+e);
            else MessageBox.Show(e.Message,"启动失败",MessageBoxButtons.OK,MessageBoxIcon.Error);
            return 1;
        }
    }
}
