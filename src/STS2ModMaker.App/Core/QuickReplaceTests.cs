using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using static Maker.Core.Workspace;

namespace Maker.Core;

static class QuickReplaceTests
{
    static void Check(bool ok,string message)
    {
        if(!ok)throw new InvalidDataException("quickReplace: "+message);
    }

    static Project Layout(TextWriter log)
    {
        var game=GameDecompiler.ForCheck();
        var scene=new AncientScene{
            Act=1,Name="观星者",Background=Artwork.Card,Portrait=Artwork.Relic,Avatar=Artwork.Relic,
            DialogueBox=Artwork.Card,BackgroundFit=new(Scale:113),PortraitFit=new(Scale:83),
            AvatarFit=new(Scale:103),DialogueBoxFit=new(Scale:97)
        };
        var project=new Project{AncientScenes=[scene]};
        var first=new ModCodeGenerator(game,project);
        var timer=Stopwatch.StartNew();
        var original=first.Generate(true);
        var elapsed=timer.Elapsed.TotalMilliseconds;
        Check(original.Sources["AncientVisuals.cs"].Contains("WorkshopAncientVisuals") &&
            !original.Sources.ContainsKey("AncientRewards.cs"),"scene-only project lost its visual patch");
        scene.BoxX=2;
        scene.AvatarSize=128;
        scene.AvatarGap=-32;
        // Fresh strings, not just the same object references.
        var second=new ModCodeGenerator(game,Decode<Project>(Encode(project)));
        timer.Restart();
        var updated=second.Generate(true);
        timer.Stop();
        Check(first.MemoryHits==0 && second.MemoryHits==4 && second.TextureMisses==0 &&
            second.TextureElapsed*2<first.TextureElapsed,"warm generation did not bypass fitting");
        Check(original.Sources["AncientVisuals.cs"]!=updated.Sources["AncientVisuals.cs"] &&
            original.Files.Where(f=>!f.Key.EndsWith(".json")).All(f=>ReferenceEquals(f.Value,updated.Files[f.Key])),
            "layout changes must reuse both raw PNG and fitted CTEX");
        log.WriteLine($"PASS Generate(true) scene only: {elapsed:F2} -> {timer.Elapsed.TotalMilliseconds:F2} ms; texture phase {first.TextureElapsed.TotalMilliseconds:F3} -> {second.TextureElapsed.TotalMilliseconds:F3} ms (4/4 memory hits, disk cache independent)");
        scene.AvatarFit=new(Scale:76);
        var changed=new ModCodeGenerator(game,project);
        var fitted=changed.Generate(true);
        string avatar="NewMod/art/AncientScene1Avatar.ctex";
        Check(changed.MemoryHits==3 && !updated.Files[avatar].AsSpan().SequenceEqual(fitted.Files[avatar]),"fit did not invalidate avatar");
        scene.AvatarFit=new(Scale:103);
        return project;
    }

    // Use the complete emitted scene and entry sources; replace only the external
    // API references and target framework. The resulting DLL is never executed.
    static async Task Contract(string root,ChildRunner child)
    {
        string folder=Directory.CreateDirectory(Path.Combine(root,"generated","Contract")).FullName;
        File.WriteAllText(Path.Combine(folder,"Contract.csproj"),Sdk+"</Project>");
        File.WriteAllText(Path.Combine(folder,"Api.cs"),SceneCompileTests.Declarations+"\n"+"""
            namespace MegaCrit.Sts2.Core.Modding
            {
                public sealed class ModInitializerAttribute:System.Attribute
                {
                    public ModInitializerAttribute(string entry){}
                }
            }
            namespace HarmonyLib
            {
                public sealed class Harmony
                {
                    public Harmony(string id){}
                    public void PatchAll(System.Reflection.Assembly assembly){}
                }
            }
            """);
        await child.Run("dotnet.exe",folder,"build","Contract.csproj","-c","Release","-warnaserror",
            "--disable-build-servers","-p:UseSharedCompilation=false","-p:RestoreConfigFile="+Local("NuGet.Config"));
    }
    const string Sdk="""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
            <Nullable>enable</Nullable>
            <NuGetAudit>false</NuGetAudit>
            <RestoreSources>$(MSBuildProjectDirectory)/..</RestoreSources>
          </PropertyGroup>
        """;

    // Metadata only; no game DLL, no executable methods. Exercise real ownership detection.
    static void Assembly(string path,string id,bool workshop)
    {
        var md=new MetadataBuilder();
        md.AddModule(0,md.GetOrAddString(id+".dll"),md.GetOrAddGuid(Guid.NewGuid()),default,default);
        md.AddAssembly(md.GetOrAddString(id),new Version(1,0,0,0),default,default,default,default);
        void Type(string ns,string name)=>md.AddTypeDefinition(TypeAttributes.NotPublic,md.GetOrAddString(ns),
            md.GetOrAddString(name),default,MetadataTokens.FieldDefinitionHandle(1),MetadataTokens.MethodDefinitionHandle(1));
        Type("","<Module>");
        Type("Mod_"+id,"ModEntry");
        if(workshop)Type("Mod_"+id,"WorkshopAncientVisuals");
        var blob=new BlobBuilder();
        new ManagedPEBuilder(PEHeaderBuilder.CreateLibraryHeader(),new MetadataRootBuilder(md),new BlobBuilder()).Serialize(blob);
        using var file=File.Create(path);
        blob.WriteContentTo(file);
    }

    internal static async Task Run(TextWriter log)
    {
        var project=Layout(log);
        string root=Directory.CreateDirectory(Cache("checks","replace-"+Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            const string id="NewMod",bundle=AncientPlay.Bundle;
            // Own only the compiler started for this benchmark, never a user's server.
            using var group=new CliProcessGroup();
            var child=new ChildRunner(CancellationToken.None,group);
            await Contract(root,child);
            string compiler="QuickReplace"+Guid.NewGuid().ToString("N");
            var game=GameDecompiler.ForCheck();
            var builder=new ModBuilder(game,child,root);
            Task<BuildResult> Compile()
            {
                var image=new ModCodeGenerator(game,project).Generate(true);
                image.Sources[id+".csproj"]=Sdk+$$"""
                      <PropertyGroup><SharedCompilationId>{{compiler}}</SharedCompilationId></PropertyGroup>
                      <ItemGroup>
                        <Reference Include="Contract" HintPath="../Contract/bin/Release/net10.0/Contract.dll" Private="false" />
                      </ItemGroup>
                    </Project>
                    """;
                // ModEntry imports these namespaces even in a scene-only project.
                image.Sources["UnusedImports.cs"]="""
                    namespace MegaCrit.Sts2.Core
                    {
                        namespace Commands {} namespace Events {} namespace Factories {} namespace CardSelection {}
                        namespace Rooms {} namespace ValueProps {} namespace Localization.DynamicVars {}
                        namespace GameActions.Multiplayer {} namespace MonsterMoves.Intents {}
                        namespace MonsterMoves.MonsterMoveStateMachine {} namespace Entities.Cards {}
                        namespace Entities.Relics {} namespace Entities.Creatures {} namespace Entities.Players {}
                    }
                    """;
                // An actual ~60 MiB, hash-verified PCK with seven 1920x1080 texture entries.
                for(int n=0;n<6;n++)image.Files.Add($"NewMod/art/Fixture{n}.ctex",image.Files["NewMod/art/AncientScene1Background.ctex"]);
                return builder.Build(project,true,sharedCompiler:true,generated:image);
            }
            string backups=Path.Combine(root,"cache","deploy-backups"),mods=Path.Combine(root,"mods");
            string dest=Directory.CreateDirectory(Path.Combine(mods,id)).FullName;
            string old=Directory.CreateDirectory(Path.Combine(mods,bundle)).FullName;
            string json=Path.Combine(dest,id+".json"),dll=Path.Combine(dest,id+".dll");
            string paused=json+AncientPlay.PausedSuffix,pack=Path.Combine(dest,id+".pck");
            string special=Path.Combine(old,bundle+".json"),oldDll=Path.Combine(old,bundle+".dll");
            File.WriteAllText(paused,Encode(new{id,version="1"}));
            File.WriteAllText(json+".1.off","old project backup");
            File.WriteAllText(special,Encode(new{id=bundle}));
            File.WriteAllText(special+".1.off","old bundle backup");
            File.WriteAllText(Path.Combine(old,bundle+".pck"),"old bundle assets");
            Assembly(dll,id,true);
            Assembly(oldDll,bundle,false);
            var clock=Stopwatch.StartNew();
            var build=await Compile();
            clock.Stop();
            Task<QuickReplaceResult> Install()=>AncientPlay.QuickInstall(build,mods,backups,false);
            string prior=Hash(dll);
            try{await Install();throw new Exception("foreign package accepted");}
            catch(IOException e) when(e.Message.Contains("无法确认先古专包")){}
            Check(Hash(dll)==prior && File.Exists(paused) && File.Exists(special),"foreign package touched");
            Assembly(oldDll,bundle,true);
            using(var held=File.Open(dll,FileMode.Open,FileAccess.Read,FileShare.None))
                Check(await Install() is {Locked:true,Message:"游戏正在运行占用模组文件"},"lock not reported");
            Check(Hash(dll)==prior && File.Exists(paused) && File.Exists(special),"lock left a partial deployment");
            clock.Start();
            var first=await Install();
            clock.Stop();
            var cold=clock.ElapsedMilliseconds;
            Check(!first.Locked && !first.PackSkipped && !Directory.Exists(old) && !File.Exists(paused) &&
                Directory.GetFiles(dest).Length==3 && build.Files.All(f=>Hash(Path.Combine(dest,f.Name))==f.Sha256),"package migration incomplete");
            Check(Directory.GetDirectories(backups,bundle+"-*").Length==1 &&
                Directory.GetFiles(backups,"*.off",SearchOption.AllDirectories).Length==2 &&
                Directory.GetFiles(backups,"*"+AncientPlay.PausedSuffix,SearchOption.AllDirectories).Length==1,
                "legacy backups missing");
            File.SetLastWriteTimeUtc(pack,DateTime.UtcNow.AddDays(-2));
            var saved=File.GetLastWriteTimeUtc(pack);
            string before=Hash(dll);
            project.AncientScenes[0].BoxX=4;
            clock.Restart();
            build=await Compile();
            var next=await Install();
            clock.Stop();
            Check(Hash(dll)!=before && build.Log.Contains("--no-restore") && build.Log.Contains("复用已校验资源包") &&
                new[]{first.Build,build}.All(b=>(b.Log.Contains("0 Warning(s)")||b.Log.Contains("0 个警告")) && (b.Log.Contains("0 Error(s)")||b.Log.Contains("0 个错误"))),
                $"changed layout did not recompile cleanly with a reused pack: {before} -> {Hash(dll)}\n{first.Build.Log}\n{build.Log}");
            Check(!next.Locked && next.PackSkipped && File.GetLastWriteTimeUtc(pack)==saved &&
                Directory.GetFiles(backups,id+".pck",SearchOption.AllDirectories).Length==0,"unchanged PCK rewritten or backed up");
            using(var changed=File.OpenWrite(pack))changed.WriteByte(0);
            var repaired=await Install();
            Check(!repaired.PackSkipped && Hash(pack)==build.Files.Single(f=>f.Name==id+".pck").Sha256,"same-length corruption ignored");
            log.WriteLine($"PASS quickReplace offline SDK fixture: generation + build + install ({new FileInfo(pack).Length:N0} bytes) {cold} -> {clock.ElapsedMilliseconds} ms, 0 Warning(s) 0 Error(s); isolated compiler job");
            log.WriteLine($"PASS quickReplace install only: initial {first.Milliseconds-first.Build.Milliseconds} ms, unchanged PCK skipped {next.Milliseconds-next.Build.Milliseconds} ms; same-size repair, paused/.off/bundle migration, foreign owner rejection, lock handling");
        }
        finally{Directory.Delete(root,true);}
    }
}
