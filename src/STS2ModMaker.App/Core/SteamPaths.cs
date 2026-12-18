using Microsoft.Win32;
using System.Text.RegularExpressions;

namespace Maker.Core;

static class SteamPaths
{
    public static bool IsGame(string path) =>
        File.Exists(Path.Combine(path, "data_sts2_windows_x86_64", "sts2.dll")) &&
        File.Exists(Path.Combine(path, "SlayTheSpire2.pck"));

    public static string? ClientDirectory()
    {
        using var steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        return steam?.GetValue("SteamPath") as string ?? Path.GetDirectoryName(steam?.GetValue("SteamExe") as string);
    }

    public static string? Find(string root, string? configured, string? client)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            string path = Path.Combine(root, configured);
            if (IsGame(path)) return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        string parent = Path.GetFullPath(Path.Combine(root, ".."));
        if (IsGame(parent)) return parent;
        if (string.IsNullOrWhiteSpace(client)) return null;
        foreach (string library in Libraries(client))
        {
            string game = Path.Combine(library, "steamapps", "common", "Slay the Spire 2");
            if (IsGame(game)) return Path.GetFullPath(game);
        }
        return null;
    }

    static IEnumerable<string> Libraries(string client)
    {
        yield return client;
        string vdf = Path.Combine(client, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdf)) yield break;
        // New Steam entries use "path"; older files pair the library number with its path.
        foreach (string line in File.ReadLines(vdf))
        {
            var match = Regex.Match(line, """^\s*"(?:path|\d+)"\s+"([^"]+)"\s*$""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success) continue;
            string path = match.Groups[1].Value.Replace(@"\\", @"\");
            if (Path.IsPathFullyQualified(path)) yield return path;
        }
    }
}
