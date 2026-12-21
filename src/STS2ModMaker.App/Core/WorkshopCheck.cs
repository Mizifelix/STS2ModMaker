using static Maker.Core.Workspace;

namespace Maker.Core;

// This mode must not initialize Steam, read an installed game, open a browser, or call an AI provider.
static class WorkshopCheck
{
    internal static int Run()
    {
        Directory.CreateDirectory(Cache("checks"));
        using var log=new StreamWriter(Cache("workshop-check.txt"));
        try
        {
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
