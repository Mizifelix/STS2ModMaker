using static Maker.Core.Workspace;

namespace Maker.Core;

// Only synthetic files. Exercise the same preflight, transaction and rollback as the desktop.
static class ModPreflightTests
{
    internal static async Task Run(TextWriter log)
    {
        var root=Directory.CreateTempSubdirectory("sts2-preflight-").FullName;
        try
        {
            const string bundle=AncientPlay.Bundle;
            string mods=Path.Combine(root,"mods"),dest=Path.Combine(mods,bundle);
            AncientPlay.ModCheck Scan()=>AncientPlay.InspectMods(mods,"NewMod");
            static void Check(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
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
            log.WriteLine("PASS mod replacement: dedicated JSON/DLL/PCK only, failure rolls back, NewMod SHA256 unchanged");
        }
        finally{Directory.Delete(root,true);}
    }
}
