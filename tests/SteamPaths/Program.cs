using Maker.Core;

if (args.Length > 0)
{
    string[] allowed = [
        "STS2ModMaker.exe", "双击启动_尖塔工坊.cmd", "重新配置游戏路径与环境.cmd",
        "NuGet.Config", "global.json", "LICENSE", "README.md", "THIRD-PARTY.md",
        "licenses/WebView2-LICENSE.txt", "licenses/WebView2-NOTICE.txt", "licenses/MetadataLoadContext-notices.txt",
        "licenses/DotNet-LICENSE.txt", "licenses/DotNet-notices.txt"
    ];
    Check("clean release manifest (exact names and count)", string.Join('|', allowed.Order(StringComparer.Ordinal)),
        string.Join('|', args.Order(StringComparer.Ordinal)));
}

// Offline: use a synthetic Steam library, never inspect a real Steam account or game.
var fixture = Directory.CreateTempSubdirectory("STS2-SteamPaths-");
try
{
    string root = Directory.CreateDirectory(Path.Combine(fixture.FullName, "工坊 便携版")).FullName;
    string client = Path.Combine(fixture.FullName, "Steam Client");
    string library = Path.Combine(fixture.FullName, "游戏 库");
    string vdf = Path.Combine(client, "steamapps", "libraryfolders.vdf");
    string second = Install(library);
    string data = Path.Combine(second, "data_sts2_windows_x86_64");
    string exe = Path.Combine(second, "SlayTheSpire2.exe");
    string mods = Directory.CreateDirectory(Path.Combine(second, "mods")).FullName;
    File.WriteAllText(exe, "");
    Check("normalize root", second, SteamPaths.NormalizeGameDirectory(second));
    Check("normalize quotes", second, SteamPaths.NormalizeGameDirectory($"  \"{second}\"  "));
    Check("normalize trailing separator", second, SteamPaths.NormalizeGameDirectory(second + "/"));
    Check("normalize executable", second, SteamPaths.NormalizeGameDirectory($"\"{exe}\""));
    Check("normalize PCK", second, SteamPaths.NormalizeGameDirectory(Path.Combine(second, "SlayTheSpire2.pck")));
    Check("normalize data", second, SteamPaths.NormalizeGameDirectory(data));
    Check("normalize DLL", second, SteamPaths.NormalizeGameDirectory(Path.Combine(data, "sts2.dll")));
    Check("normalize mods", second, SteamPaths.NormalizeGameDirectory(mods));
    Check("invalid game", null, SteamPaths.NormalizeGameDirectory(root));
    Check("not a known game file", null, SteamPaths.NormalizeGameDirectory(Path.Combine(second, "other.exe")));
    Check("empty path", null, SteamPaths.NormalizeGameDirectory(" "));
    Check("invalid character", null, SteamPaths.NormalizeGameDirectory(second + '\0'));
    Check("UNC rejected before probing", null, SteamPaths.NormalizeGameDirectory(@"\\invalid.example\share\Slay the Spire 2"));
    Check("device path rejected", null, SteamPaths.NormalizeGameDirectory(@"\\?\" + second));
    Check("quoted relative config", second, SteamPaths.Configured(root, $"\"{Path.GetRelativePath(root, exe)}\""));
    Check("no Steam client", null, SteamPaths.Find(root, null, null));
    Check("missing library list", null, SteamPaths.Find(root, null, client));
    Directory.CreateDirectory(Path.GetDirectoryName(vdf)!);
    string escaped = library.Replace(@"\", @"\\");
    File.WriteAllText(vdf, $$"""
        "libraryfolders"
        {
            "0"
            {
                "path" "{{client.Replace('\\', '/')}}"
                "apps"
                {
                    "2868840" "1234"
                }
            }
            "1"
            {
                "path" "{{escaped}}"
            }
        }
        """);
    Check("modern library, stale game.path", second, SteamPaths.Find(root, "old", client));
    File.WriteAllText(vdf, $"\"1\"\t\"{escaped}\"\n");
    Check("legacy library", second, SteamPaths.Find(root, null, client));
    string primary = Install(client);
    Check("default Steam library", primary, SteamPaths.Find(root, null, client.Replace('\\', '/')));
    string nested = Directory.CreateDirectory(Path.Combine(second, "Mod Maker")).FullName;
    Check("parent before discovery", second, SteamPaths.Find(nested, null, client));
    Check("explicit path before parent", primary, SteamPaths.Find(nested, primary + Path.DirectorySeparatorChar, client));
    Check("path relative to workbench", primary, SteamPaths.Find(root, Path.GetRelativePath(root, primary), null));
    var drive = Directory.CreateDirectory(Path.Combine(fixture.FullName, "FakeDrive")).FullName;
    string[] common = [
        Install(Path.Combine(drive, "SteamLibrary")),
        Install(Path.Combine(drive, "Program Files (x86)", "Steam")),
        Install(Path.Combine(drive, "Steam")),
        InstallGame(Path.Combine(drive, "Games", "Slay the Spire 2")),
        InstallGame(Path.Combine(drive, "Slay the Spire 2"))
    ];
    Check("common drives, synthetic only", string.Join('|', common),
        string.Join('|', SteamPaths.Candidates(root, null, null, [drive])));
    Check("all candidates, deduplicated in priority order", string.Join('|', new[] { primary, second }.Concat(common)),
        string.Join('|', SteamPaths.Candidates(nested, primary, client, [drive, drive])));
    using (File.Open(vdf, FileMode.Open, FileAccess.Read, FileShare.None))
        Check("locked Steam library list", primary, SteamPaths.Candidates(root, null, client, []).Single());
    File.Delete(Path.Combine(primary, "SlayTheSpire2.pck"));
    Check("no PCK", null, SteamPaths.Find(root, primary, null));
    Check("normalize missing PCK", null, SteamPaths.NormalizeGameDirectory(primary));
    File.Delete(Path.Combine(second, "data_sts2_windows_x86_64", "sts2.dll"));
    Check("no DLL", null, SteamPaths.Find(root, second, client));
    Check("normalize missing DLL", null, SteamPaths.NormalizeGameDirectory(exe));
}
finally
{
    fixture.Delete(recursive: true);
}

static string Install(string library) => InstallGame(Path.Combine(library, "steamapps", "common", "Slay the Spire 2"));

static string InstallGame(string game)
{
    Directory.CreateDirectory(Path.Combine(game, "data_sts2_windows_x86_64"));
    File.WriteAllText(Path.Combine(game, "SlayTheSpire2.pck"), "");
    File.WriteAllText(Path.Combine(game, "data_sts2_windows_x86_64", "sts2.dll"), "");
    return game;
}

static void Check(string label, string? expected, string? result)
{
    if (result != expected) throw new Exception($"{label}: expected '{expected}', got '{result}'");
    Console.WriteLine($"PASS {label}");
}
