namespace Maker.Core;

// Pure checks for --workshop-check. No process, user configuration or timer is required.
static class CliTimeoutTests
{
    internal static void Run()
    {
        static void Check(bool ok,string name)
        {
            if(!ok)throw new InvalidDataException("CLI timeout: "+name);
        }
        var settings=AiSettings.Read("""
            {"activeProfileId":"local","profiles":[
              {"id":"local","name":"CLI","protocol":"codex-cli","timeoutSeconds":120},
              {"id":"api","protocol":"openai-chat","timeoutSeconds":120},
              {"id":"other","protocol":"codex-cli","timeoutSeconds":90}]}
            """);
        Check(settings.Runtime(settings.Current).TimeoutSeconds==300 && settings.Find("api").TimeoutSeconds==120 &&
              settings.Find("other").TimeoutSeconds==90,"only migrate legacy CLI defaults");
        var chosen=settings with{Profiles=[settings.Current with{TimeoutSeconds=120}]};
        Check(AiSettings.Read(Workspace.Encode(chosen)).Current.TimeoutSeconds==120,"keep explicit 120");
        Check(AiProfile.Default(new CodexSettings()).TimeoutSeconds==300,"new profile");

        static TimeSpan At(int seconds)=>TimeSpan.FromSeconds(seconds);
        var timer=new CliDeadline(10);
        Check(timer.Expires==At(10)&&timer.Renew(At(8),"turn.started")&&timer.Expires==At(18),"extend");
        Check(!timer.Renew(At(16),"turn.started")&&timer.Expires==At(18),"ignore duplicate");
        Check(!timer.Renew(At(18),"item.started","late"),"no revival after timeout");
        timer=new(10);
        for(int i=1;i<=4;i++)Check(timer.Renew(At(i*9),"item.completed",i.ToString()),"new item");
        Check(timer.Expires==At(40)&&!timer.Renew(At(37),"turn.completed"),"finite total");
        Check(new CliDeadline(1800).Total==At(3600),"one hour cap");
    }
}
