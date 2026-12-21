using static Maker.Core.Workspace;

namespace Maker.Core;

// This mode must not initialize Steam, read an installed game, open a browser, or call an AI provider.
static class WorkshopCheck
{
    static void CheckSetup(TextWriter log)
    {
        if(!SetupEnvironment.HasSdk10("8.0.408 [SDK]\r\n10.0.101 [SDK x64]\r\n") ||
           !SetupEnvironment.HasSdk10("10.0.100") ||
           new[]{"","8.0.401 [SDK]\n9.0.302 [SDK]","10.0.1 [shared]","10.0.100-preview.1 [SDK]",
               "Microsoft.NETCore.App 10.0.1 [shared]","110.0.100 [SDK]"}.Any(SetupEnvironment.HasSdk10))
            throw new InvalidDataException("SDK 版本解析错误");
        foreach(var prefix in new[]{"Temp1_","RAR$","7z","Bandizip"})
            if(!SetupEnvironment.IsArchivePreview(Path.Combine(Root,"Temp",prefix+"123","工坊")) ||
               !SetupEnvironment.IsArchivePreview(Path.Combine(Root,"临时",prefix+"123"),Local("临时")) ||
               SetupEnvironment.IsArchivePreview(Path.Combine(Root,"下载",prefix+"123")))
                throw new InvalidDataException("临时解压目录判断错误："+prefix);
        if(SetupEnvironment.IsArchivePreview(Local("Temp","普通目录")) ||
           AutoSelect("saved",["other"],false)!="saved" || AutoSelect(null,["only"],false)!="only" ||
           AutoSelect(null,[],false)!=null || AutoSelect(null,["a","b"],false)!=null ||
           AutoSelect("saved",["saved"],true)!=null)
            throw new InvalidDataException("首次运行或手动重配选择错误");
        log.WriteLine("PASS SDK 10 / missing / old / preview, archive preview directories, saved + unique + ambiguous game paths");

        (string[] Args,Program.Mode Expected)[] checks=[
            ([],Program.Mode.Desktop),(["--setup"],Program.Mode.Setup),
            (["--workshop-check"],Program.Mode.Check),(["--workshop-ui-check"],Program.Mode.UiCheck),
            (["--smoke-test"],Program.Mode.Smoke),(["--ancient-bundle"],Program.Mode.Bundle),
            (["--ancient-scene-check"],Program.Mode.Scene),(["--ancient-scene-check","--offline"],Program.Mode.OfflineScene),
            (["--codex-offline-probe","probe"],Program.Mode.Probe),(["--setup","--workshop-check"],Program.Mode.Invalid),
            (["--smoke-test","--setup"],Program.Mode.Smoke),(["--codex-offline-probe","--setup"],Program.Mode.Probe)
        ];
        foreach(var (args,expected) in checks)
            if(Program.Parse(args)!=expected)throw new InvalidDataException("启动分支错误："+string.Join(' ',args));
        if(Application.OpenForms.Count!=0)throw new InvalidDataException("离线检查不应创建窗口");
        log.WriteLine("PASS --setup and non-interactive CLI routing, no open forms");
    }

    internal static int Run()
    {
        Directory.CreateDirectory(Cache("checks"));
        using var log=new StreamWriter(Cache("workshop-check.txt"));
        try
        {
            CheckSetup(log);
            foreach(string name in new[]{"WebView2Loader.dll","web/index.html","web/app.js","web/tasks.js","web/ancientStudio.js","web/autofit.js","web/autofit.css","web/marquee.js","web/marquee.css"})
                if(Resource(name).Length==0)throw new InvalidDataException(name);
            log.WriteLine("PASS embedded WebView2 loader and desktop assets");
            ModPreflightTests.Run(log).GetAwaiter().GetResult();
            CliTimeoutTests.Run();
            CliModelTests.Run(log);
            ProviderCheckTests.Run(log).GetAwaiter().GetResult();
            log.WriteLine("PASS CLI progress/idle/total limits");
            CliProcessTests.Run(log).GetAwaiter().GetResult();
            TradeEventTests.Run();
            log.WriteLine("PASS two-option event, linked relic, price changes, incomplete/duplicate requests");
            StudioPatchTests.Run();
            log.WriteLine("PASS merge, undo, conflict, schema, media projection and cascading deletion");
            ProjectContextTests.Run();
            log.WriteLine("PASS NewMod directory, effects/code, multi-turn and all pages (studio + CLI + HTTP)");
            var source=AncientPlay.Create();
            DesignTests.Run(log);
            ImageReviewTests.Run(log);
            RelicIconTests.Run(source);
            log.WriteLine("PASS 27 simulated relic icons, multi-turn intent, six kinds, iconJobs, cancellation, undo");
            var saved=Encode(source);
            var relic=source.Items.Single(i=>i.Zh=="星空球");
            var turn=new StudioTurn("","改名为星轨仪","direct","ancients",new("relic",relic.Id),[],false,"","running","",[]);
            var answer=AncientChat.Try(source,turn,[])??throw new InvalidOperationException("rename not handled");
            var update=StudioPatch.Apply(source,source,answer.Edits,false);
            var item=AncientPlay.Compose(update).Items.Single(i=>i.Id==relic.Id);
            if(item.Zh!="星轨仪"||item.CustomExtraMembers!=relic.CustomExtraMembers||Encode(source)!=saved)
                throw new InvalidOperationException("display edit changed the original or its mechanism");
            log.WriteLine("PASS 3x9 / 4 cards, immutable rename and stable IDs");
            TemplateTests.Run(log);
            ArtFitTests.Run(log);
            QuickReplaceTests.Run(log).GetAwaiter().GetResult();
            foreach(var request in new[]{"编译","改完替换进游戏","直接实装到游戏"})
                if(!StudioTasks.WantsReplacement(request,false))throw new InvalidDataException("未识别替换请求："+request);
            foreach(var request in new[]{"反编译","不要编译","只编译，不部署","台词改为「编译」","如何编译？"})
                if(StudioTasks.WantsReplacement(request,false))throw new InvalidDataException("误判替换意图："+request);
            log.WriteLine("PASS explicit replace intent, negation, quoted dialogue and questions");
            FitRequest.Test(log);
            WorkspaceTests.Run(log).GetAwaiter().GetResult();
            WorkModeTests.Run(log).GetAwaiter().GetResult();
            HistoryTests.Run(log).GetAwaiter().GetResult();
            var defaults=new CodexSettings();
            if(defaults.Model!=""||defaults.FastMode||defaults.AutoDeploy)throw new InvalidOperationException("unexpected CLI defaults");
            log.WriteLine("PASS optional AI defaults, no deployment");
            return 0;
        }
        catch(Exception error)
        {
            log.WriteLine(error);
            return 1;
        }
    }
}
