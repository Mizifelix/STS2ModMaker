using Microsoft.Win32;
using System.Text.RegularExpressions;

namespace Maker.Core;

static class SteamPaths
{
    const string DataFolder = "data_sts2_windows_x86_64";
    const string Pck = "SlayTheSpire2.pck";
    const string GameTitle = "Slay the Spire 2";

    // Reject UNC, device paths and mapped drives before querying any file attributes.
    static string? LocalPath(string? input, string? relativeTo = null)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        string path = input.Trim();
        if (path.Length >= 2 && path[0] is ('"' or '\'') && path[^1] == path[0]) path = path[1..^1].Trim();
        if (path.Length == 0 || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || path.IndexOfAny(['*', '?']) >= 0)
            return null;
        if (!Path.IsPathFullyQualified(path))
        {
            if (relativeTo == null || Path.IsPathRooted(path)) return null;
            path = Path.Combine(relativeTo, path);
        }
        if (!Path.IsPathFullyQualified(path) || !char.IsAsciiLetter(path[0]) || path.AsSpan(2).Contains(':')) return null;
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(path)!);
            if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable or DriveType.Ram)) return null;
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // A local drive can still contain a junction or symlink to an unavailable share.
    static bool PlainFile(string path)
    {
        string cwd = Path.TrimEndingDirectorySeparator(Directory.GetCurrentDirectory()) + Path.DirectorySeparatorChar;
        int start = path.StartsWith(cwd, StringComparison.OrdinalIgnoreCase) ? cwd.Length : Path.GetPathRoot(path)!.Length;
        for (int i = path.IndexOf(Path.DirectorySeparatorChar, start); i >= 0; i = path.IndexOf(Path.DirectorySeparatorChar, i + 1))
        {
            var folder = new DirectoryInfo(path[..i]);
            if (!folder.Exists || folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
        }
        var file = new FileInfo(path);
        return file.Exists && !file.Attributes.HasFlag(FileAttributes.ReparsePoint);
    }

    static string? GameRoot(string? path) =>
        path != null && PlainFile(Path.Combine(path, Pck)) && PlainFile(Path.Combine(path, DataFolder, "sts2.dll"))
            ? path : null;

    public static bool IsGame(string path) => GameRoot(LocalPath(path)) != null;

    public static string? NormalizeGameDirectory(string rawInput) => Normalize(LocalPath(rawInput));

    public static string? Configured(string root, string? configured) => Normalize(LocalPath(configured, root));

    static string? Normalize(string? path)
    {
        if (path == null) return null;
        string leaf = Path.GetFileName(path);
        if (leaf.Equals("sts2.dll", StringComparison.OrdinalIgnoreCase))
        {
            path = Path.GetDirectoryName(path)!;
            leaf = Path.GetFileName(path);
            if (!leaf.Equals(DataFolder, StringComparison.OrdinalIgnoreCase)) return null;
        }
        if (leaf.Equals("SlayTheSpire2.exe", StringComparison.OrdinalIgnoreCase) ||
            leaf.Equals(Pck, StringComparison.OrdinalIgnoreCase) || leaf.Equals(DataFolder, StringComparison.OrdinalIgnoreCase) ||
            leaf.Equals("mods", StringComparison.OrdinalIgnoreCase))
            path = Path.GetDirectoryName(path);
        return GameRoot(path);
    }

    public static string? ClientDirectory()
    {
        try
        {
            using var steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            return steam?.GetValue("SteamPath") as string ?? Path.GetDirectoryName(steam?.GetValue("SteamExe") as string);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return null; // Registry access is optional; the common drive scan can still run.
        }
    }

    public static IEnumerable<string> FixedDrives()
    {
        foreach (var drive in DriveInfo.GetDrives())
            if (drive.DriveType == DriveType.Fixed && drive.IsReady) yield return drive.Name;
    }

    public static string? Find(string root, string? configured, string? client) =>
        Discover(root, configured, client, []).FirstOrDefault();

    public static string[] Candidates(string root, string? configured, string? client, IEnumerable<string> driveRoots) =>
        Discover(root, configured, client, driveRoots).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    static IEnumerable<string> Discover(string root, string? configured, string? client, IEnumerable<string> driveRoots)
    {
        if (Configured(root, configured) is { } selected) yield return selected;
        if (GameRoot(LocalPath("..", root)) is { } parent) yield return parent;
        if (LocalPath(client) is { } steam)
            foreach (string library in Libraries(steam))
                if (GameRoot(LibraryGame(library)) is { } game) yield return game;
        foreach (string drive in driveRoots)
            foreach (string path in CommonPaths(drive))
                if (GameRoot(LocalPath(path)) is { } common) yield return common;
    }

    static string LibraryGame(string library) => Path.Combine(library, "steamapps", "common", GameTitle);

    static IEnumerable<string> CommonPaths(string drive)
    {
        yield return LibraryGame(Path.Combine(drive, "SteamLibrary"));
        yield return LibraryGame(Path.Combine(drive, "Program Files (x86)", "Steam"));
        yield return LibraryGame(Path.Combine(drive, "Steam"));
        yield return Path.Combine(drive, "Games", GameTitle);
        yield return Path.Combine(drive, GameTitle);
    }

    static IEnumerable<string> Libraries(string client)
    {
        yield return client;
        string vdf = Path.Combine(client, "steamapps", "libraryfolders.vdf");
        if (!PlainFile(vdf)) yield break;
        string[] lines;
        try { lines = File.ReadAllLines(vdf); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { yield break; }
        // New Steam entries use "path"; older files pair the library number with its path.
        foreach (string line in lines)
        {
            var match = Regex.Match(line, """^\s*"(?:path|\d+)"\s+"([^"]+)"\s*$""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success) continue;
            string path = match.Groups[1].Value.Replace(@"\\", @"\");
            if (LocalPath(path) is { } library) yield return library;
        }
    }
}
