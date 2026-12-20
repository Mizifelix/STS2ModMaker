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
            foreach(string name in new[]{"WebView2Loader.dll","web/index.html","web/app.js","web/tasks.js","web/ancientStudio.js"})
                if(Resource(name).Length==0)throw new InvalidDataException(name);
            log.WriteLine("PASS embedded WebView2 loader and desktop assets");
            ModPreflightTests.Run(log).GetAwaiter().GetResult();
            CliTimeoutTests.Run();
            CliModelTests.Run(log);
            ProviderCheckTests.Run(log).GetAwaiter().GetResult();
            log.WriteLine("PASS CLI progress/idle/total limits");
            TradeEventTests.Run();
            log.WriteLine("PASS two-option event, linked relic, price changes, incomplete/duplicate requests");
            StudioPatchTests.Run();
            log.WriteLine("PASS merge, undo, conflict and schema checks");
            var source=AncientPlay.Create();
            DesignTests.Run(log);
            ImageReviewTests.Run(log);
            RelicIconTests.Run(source);
            log.WriteLine("PASS project scope, 27 relic icons, confirmation, selection, copy and undo");
            var saved=Encode(source);
            var relic=source.Items.Single(i=>i.Zh=="星空球");
            var turn=new StudioTurn("","改名为星轨仪","direct","ancients",new("relic",relic.Id),[],false,"","running","",[]);
            var answer=AncientChat.Try(source,turn,[])??throw new InvalidOperationException("rename not handled");
            var update=StudioPatch.Apply(source,source,answer.Edits,false);
            var item=AncientPlay.Compose(update).Items.Single(i=>i.Id==relic.Id);
            if(item.Zh!="星轨仪"||item.CustomExtraMembers!=relic.CustomExtraMembers||Encode(source)!=saved)
                throw new InvalidOperationException("display edit changed the original or its mechanism");
            log.WriteLine("PASS 3x9 / 4 cards, immutable rename and stable IDs");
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
