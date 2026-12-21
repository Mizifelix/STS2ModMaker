using Maker.Core;
using static Maker.Core.Workspace;

namespace Maker;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if(args.FirstOrDefault()=="--codex-offline-probe")return OfflineCodex.Probe(args);
        if(args is ["--workshop-check"])return WorkshopCheck.Run();
        if(args is ["--workshop-ui-check"])return Smoke.OfflineUi();
        if(args is ["--ancient-bundle"])return AncientPlay.Package().GetAwaiter().GetResult();
        if(args is ["--ancient-scene-check","--offline"])return SceneCompileTests.Run().GetAwaiter().GetResult();
        if(args is ["--ancient-scene-check"])return AncientPlay.Package(true).GetAwaiter().GetResult();
        bool smoke=args.Contains("--smoke-test");
        ApplicationConfiguration.Initialize();
        // Verification gets its own instance group. Never activate a user's editor from a check.
        var scope=smoke?".smoke":Environment.GetEnvironmentVariable("STS2_VERIFY_PIDS")=="1"?".verify":".codex";
        using var mutex=new Mutex(true,@"Local\STS2ModMaker.desktop"+scope,out bool first);
        using var wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\STS2ModMaker.wake"+scope);
        if(!first)
        {
            if(!smoke) wake.Set();
            return smoke?2:0;
        }
        try
        {
            Init(smoke);
            using var main=new MainForm(smoke,wake);
            Application.Run(main);
            return main.ExitCode;
        }
        catch(Exception e)
        {
            if(smoke) File.WriteAllText(Cache("smoke.txt"),"FAIL "+e);
            else MessageBox.Show(e.Message,"启动失败",MessageBoxButtons.OK,MessageBoxIcon.Error);
            return 1;
        }
    }
}
