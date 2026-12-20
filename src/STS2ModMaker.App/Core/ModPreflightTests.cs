using static Maker.Core.Workspace;

namespace Maker.Core;

// Only synthetic files. Exercise the same preflight, transaction and rollback as the desktop.
static class ModPreflightTests
{
    static void Check(bool ok,string message){if(!ok)throw new InvalidDataException(message);}

    static async Task InstallReviewCases(string root,TextWriter log)
    {
        string mods=Path.Combine(root,"regular"),folder=Directory.CreateDirectory(Path.Combine(mods,"NewMod")).FullName;
        string active=Path.Combine(folder,"NewMod.json");
        string copy=Path.Combine(Directory.CreateDirectory(Path.Combine(mods,"copies")).FullName,"NewMod.json");
        string third=Path.Combine(Directory.CreateDirectory(Path.Combine(mods,"Third")).FullName,"Third.json");
        string special=Path.Combine(Directory.CreateDirectory(Path.Combine(mods,AncientPlay.Bundle)).FullName,AncientPlay.Bundle+".json");
        File.WriteAllText(special,Encode(new{id=AncientPlay.Bundle}));
        File.WriteAllText(active,Encode(new{id="Other"}));
        File.WriteAllText(third,Encode(new{id="Third",has_dll=false}));
        Check(AncientPlay.ReviewInstall(mods,"NewMod",false).Conflicts.Length!=0,"wrong owner accepted");
        File.WriteAllText(active,Encode(new{id="NewMod",version=1}));
        File.Copy(active,copy);
        string old=Hash(active);
        var initial=AncientPlay.ReviewInstall(mods,"NewMod",true);
        Check(initial.Conflicts.Length==0 && initial.Pause.Length==2 && AncientPlay.ReviewInstall(mods,"NewMod",false).Pause.Length==1,"incorrect conflicts");
        string stage=Directory.CreateDirectory(Path.Combine(root,"regularStage")).FullName;
        List<OutputFile> files=[];
        foreach(var suffix in new[]{".json",".dll",".pck"})
        {
            var path=Path.Combine(stage,"NewMod"+suffix);
            File.WriteAllText(path,suffix==".json"?Encode(new{id="NewMod",version=2}):"test");
            files.Add(new(Path.GetFileName(path),new FileInfo(path).Length,Hash(path)));
        }
        var result=new BuildResult("NewMod","",files,stage,stage,0,[]);
        Task<string> Commit(string stamp,Action callback)=>AncientPlay.SwitchInstall(mods,result,true,stamp,Path.Combine(root,Guid.NewGuid().ToString()),callback);
        File.AppendAllText(third," ");
        string outside=Hash(third);
        try{await Commit(initial.Stamp,()=>{});throw new Exception("stale accepted");}
        catch(IOException ex) when(ex.Message.Contains("确认后")){}
        var review=AncientPlay.ReviewInstall(mods,"NewMod",true);
        try{await Commit(review.Stamp,()=>throw new IOException("fixture"));throw new Exception("rollback missed");}
        catch(InvalidOperationException ex) when(ex.InnerException?.Message=="fixture"){}
        Check(Hash(copy)==old&&Hash(active)==old&&File.Exists(special)&&Hash(third)==outside,"original not restored");
        await Commit(review.Stamp,()=>{});
        Check(!File.Exists(copy)&&!File.Exists(special)&&Hash(third)==outside&&Hash(active)==files[0].Sha256,"coexistence failed");
        log.WriteLine("PASS regular install: NewMod + unrelated mod, same-ID copy, special bundle, stale consent, wrong owner, rollback, verified switch");
    }

    internal static async Task Run(TextWriter log)
    {
        var root=Directory.CreateTempSubdirectory("sts2-preflight-").FullName;
        try
        {
            const string bundle=AncientPlay.Bundle;
            string mods=Path.Combine(root,"mods"),dest=Path.Combine(mods,bundle);
            AncientPlay.ModCheck Scan()=>AncientPlay.InspectMods(mods,"NewMod");

            var empty=Scan();
            Check(!Directory.Exists(mods) && empty.Conflicts.Length==0,"Preflight wrote to missing mods");
            var folder=Directory.CreateDirectory(Path.Combine(mods,"NewMod")).FullName;
            var normal=Path.Combine(folder,"NewMod.json");
            const string text="""{"id":"NewMod","name":"Cards","has_pck":true,"has_dll":false}""";
            File.WriteAllText(normal,text);
            File.WriteAllText(Path.Combine(folder,"settings.json"),"""{"theme":"dark"}""");
            string digest=Hash(normal);
            var check=Scan();
            Check(check.Mods.Length==1 && check.Pause=="" && check.Paused=="" &&
                check.Conflicts.Length==0 && check.Stamp!=empty.Stamp,"Ordinary NewMod was blocked");
            using var json=System.Text.Json.JsonDocument.Parse(Encode(check));
            Check(json.RootElement.GetProperty("mods").GetArrayLength()==1 && json.RootElement.GetProperty("stamp").GetString()==check.Stamp,"UI preflight contract");
            var copy=Path.Combine(folder,"copy.json");
            File.WriteAllText(copy,text.Replace("NewMod","newmod"));
            Check(Scan().Conflicts.Length>0,"Duplicate id was allowed");
            var dup=Scan();
            Check(dup.Copies.SequenceEqual([Path.GetRelativePath(mods,copy)]),"wrong copy offered");
            string saved=Path.Combine(mods,AncientPlay.ParkCopies(mods,"NewMod",dup.Stamp).Single());
            Check(Scan().Conflicts.Length==0&&Hash(normal)==digest&&File.Exists(saved),"wrong copy parked");
            File.Move(saved,copy);
            log.WriteLine("PASS duplicate manifest resolution: only confirmed NewMod copy parked, canonical bytes unchanged");
            File.WriteAllText(copy,Encode(new{id=bundle}));
            Check(Scan().Conflicts.Length>0,"Second ancient manifest was allowed");
            File.Delete(copy);
            Check(Scan().Stamp==check.Stamp,"Unstable mod snapshot");
            try
            {
                await AncientPlay.PauseProject(mods,"NewMod",empty.Stamp,false,()=>throw new Exception("Installed stale request"));
                throw new Exception("Stale request accepted");
            }
            catch(IOException error) when(error.Message.Contains("确认后")){}
            log.WriteLine("PASS mod preflight: NewMod coexists, settings ignored, duplicates and stale approval blocked");

            var stage=Directory.CreateDirectory(Path.Combine(root,"stage")).FullName;
            Directory.CreateDirectory(dest);
            List<OutputFile> files=[];
            foreach(string extension in new[]{".json",".dll",".pck"})
            {
                string name=bundle+extension;
                string next=Path.Combine(stage,name);
                File.WriteAllText(next,extension==".json"?Encode(new{id=bundle}):"new");
                files.Add(new(name,new FileInfo(next).Length,Hash(next)));
                File.WriteAllText(Path.Combine(dest,name),extension==".json"?Encode(new{id=bundle,version="1"}):"old");
            }
            string[] Original()=>files.Select(f=>Hash(Path.Combine(dest,f.Name))).ToArray();
            var before=Original();
            var build=new BuildResult(bundle,"",files,stage,stage,0,[]);
            var consent=Scan();
            async Task Install(string dir,Func<Task> verify)=>await AncientPlay.PauseProject(mods,"NewMod",consent.Stamp,false,
                ()=>AncientPlay.ReplaceAndVerify(build,dest,Path.Combine(root,dir),verify));
            try
            {
                await Install("bad",()=>throw new IOException("fixture rejected"));
                throw new Exception("Verification failure swallowed");
            }
            catch(InvalidOperationException e) when(e.InnerException?.Message=="fixture rejected"){}
            Check(before.SequenceEqual(Original()) && Hash(normal)==digest,"Rollback altered another mod");
            await Install("good",()=>{
                var after=Scan();
                Check(after.OtherStamp==consent.OtherStamp && after.Conflicts.Length==0,"Unexpected other mod changes");
                return Task.CompletedTask;
            });
            Check(Original().SequenceEqual(files.Select(f=>f.Sha256)) && Hash(normal)==digest,"Installed wrong files");
            await InstallReviewCases(root,log);
            log.WriteLine("PASS mod replacement: dedicated JSON/DLL/PCK only, failure rolls back, NewMod SHA256 unchanged");
        }
        finally{Directory.Delete(root,true);}
    }
}
