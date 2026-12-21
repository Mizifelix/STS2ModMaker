using System.Diagnostics;
using static Maker.Core.Workspace;

namespace Maker.Core;

static partial class AncientPlay
{
    public static void LaunchGame()
    {
        StopIfRunning();
        using var request=Process.Start(new ProcessStartInfo("steam://rungameid/"+SteamApp){UseShellExecute=true});
    }

    static bool GameStillRunning(bool requestClose)
    {
        // Never kill a game, or close a same-named executable in another installation.
        string exe=Path.Combine(Game,"SlayTheSpire2.exe");
        bool running=false;
        foreach(var process in Process.GetProcessesByName("SlayTheSpire2"))
        using(process)
        {
            if(process.HasExited || !string.Equals(process.MainModule!.FileName,exe,StringComparison.OrdinalIgnoreCase))continue;
            if(!requestClose || !process.CloseMainWindow() || !process.WaitForExit(15000))running=true;
        }
        return running;
    }

    sealed class MappedDllException(Exception error):IOException("游戏正在运行占用模组文件",error) { }

    static void MoveGameFile(string from,string to,bool activate)
    {
        string target=activate?to:from;
        try{File.Move(from,to,activate);}
        // Windows may report ACCESS_DENIED instead of SHARING_VIOLATION for
        // mapped images. Do not mislabel unrelated ACL or backup folder failures.
        catch(UnauthorizedAccessException e) when((e.HResult&0xffff)==5 && Game!="" &&
            target.EndsWith(".dll",StringComparison.OrdinalIgnoreCase) &&
            target.Equals(Path.Combine(Game,"mods",Path.GetFileNameWithoutExtension(target),Path.GetFileName(target)),StringComparison.OrdinalIgnoreCase) &&
            File.Exists(target) && !File.GetAttributes(target).HasFlag(FileAttributes.ReadOnly) && GameStillRunning(false))
        {
            throw new MappedDllException(e);
        }
    }

    // Only the desktop supplies real paths. The offline check uses the same transaction
    // with a synthetic package and separate mods/ and cache/deploy-backups/ directories.
    internal static async Task<QuickReplaceResult> QuickInstall(BuildResult build,string mods,string backups,bool closeGame)
    {
        var timer=Stopwatch.StartNew();
        QuickReplaceResult Locked()=>new(true,"游戏正在运行占用模组文件",build.Milliseconds+timer.ElapsedMilliseconds,false,build);
        if(closeGame && GameStillRunning(true))return Locked();
        string id=Id(build.Id),dest=Path.Combine(mods,id),legacy=Path.Combine(mods,Bundle);
        string stamp=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff");
        string run=Path.Combine(backups,id+"-"+stamp);
        var changes=new Stack<(string File,string Backup)>();
        void Park(string path,string folder)
        {
            Directory.CreateDirectory(folder);
            string saved=Path.Combine(folder,Path.GetFileName(path));
            MoveGameFile(path,saved,false);
            changes.Push((path,saved));
        }
        try
        {
            bool replaces=ReplacesAncients(Path.Combine(build.Folder,id+".dll"),id);
            var scan=Scan(mods,id,true,replaces,quick:true);
            if(scan.Conflicts.Length!=0)throw new IOException(string.Join("\n",scan.Conflicts));
            if(scan.Copies.Length>0)throw new IOException("其他目录有同 ID 模组，请先移出："+string.Join("、",scan.Copies));
            if(Directory.Exists(backups) && File.GetAttributes(backups).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("拒绝链接备份目录："+backups);

            // Read the current assembly before moving anything. A sharing violation
            // should not temporarily disable the legacy package while the game runs.
            string current=Path.Combine(dest,id+".dll");
            if(File.Exists(current) && !WorkshopModule(current,id).Generated)
                throw new IOException("同 ID 目录存在非工坊 DLL，未改动："+current);
            string oldDll=Path.Combine(legacy,Bundle+".dll");
            // A directory name alone is not evidence of ownership. Scan has already
            // checked the manifest ID, duplicate IDs and links throughout mods/.
            bool owned=File.Exists(oldDll) && ReplacesAncients(oldDll,Bundle);
            if(!owned && File.Exists(Path.Combine(legacy,Bundle+".json")))
                throw new IOException("无法确认先古专包为工坊生成，未改动："+legacy);
            if(owned)
            {
                var names=new HashSet<string>([Bundle+".dll",Bundle+".json",Bundle+".pck"],StringComparer.OrdinalIgnoreCase);
                var old=Directory.GetFiles(legacy);
                if(Directory.EnumerateDirectories(legacy).Any() ||
                    old.Any(path=>!names.Contains(Path.GetFileName(path)) &&
                        !System.IO.Enumeration.FileSystemName.MatchesSimpleExpression("*.json.*.off",Path.GetFileName(path))))
                    throw new IOException("先古专包目录中存在其他文件，未改动："+legacy);
                // Move individual files rather than a directory: Steam and the workshop
                // may be installed on different volumes. Disable the manifest first.
                foreach(string file in old.OrderByDescending(f=>f.EndsWith(".json",StringComparison.OrdinalIgnoreCase)))
                    Park(file,Path.Combine(backups,Bundle+"-"+stamp));
                Directory.Delete(legacy);
            }
            if(scan.Paused!="")Park(Path.Combine(mods,scan.Paused),run);
            if(Directory.Exists(dest))
                foreach(string off in Directory.GetFiles(dest,"*.json.*.off"))Park(off,run);
            bool skipped=await ReplaceAndVerify(build,dest,run,()=>Task.CompletedTask);
            return new(false,"已部署："+dest+(skipped?"（PCK 未变，已跳过）":""),build.Milliseconds+timer.ElapsedMilliseconds,skipped,build);
        }
        catch(Exception error)
        {
            foreach(var (path,saved) in changes)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.Move(saved,path);
            }
            // Windows sharing/lock violations and files mapped by a running process.
            if(error is MappedDllException || error.InnerException is MappedDllException ||
                error.GetBaseException() is IOException io && (io.HResult & 0xffff) is 32 or 33 or 1224)return Locked();
            throw;
        }
    }
}
