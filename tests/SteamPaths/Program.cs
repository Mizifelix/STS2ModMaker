using Maker.Core;

// Offline: use a synthetic Steam library, never inspect a real Steam account or game.
var fixture = Directory.CreateTempSubdirectory("STS2-SteamPaths-");
try
{
    string root = Directory.CreateDirectory(Path.Combine(fixture.FullName, "工坊 便携版")).FullName;
    string client = Path.Combine(fixture.FullName, "Steam Client");
    string library = Path.Combine(fixture.FullName, "游戏 库");
    string vdf = Path.Combine(client, "steamapps", "libraryfolders.vdf");
    string second = Install(library);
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
    File.Delete(Path.Combine(primary, "SlayTheSpire2.pck"));
    Check("no PCK", null, SteamPaths.Find(root, primary, null));
    File.Delete(Path.Combine(second, "data_sts2_windows_x86_64", "sts2.dll"));
    Check("no DLL", null, SteamPaths.Find(root, second, client));
}
finally
{
    fixture.Delete(recursive: true);
}

static string Install(string library)
{
    string game = Path.Combine(library, "steamapps", "common", "Slay the Spire 2");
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
