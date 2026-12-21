using System.Diagnostics;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace Maker.Core;

static class SetupEnvironment
{
    internal static bool IsArchivePreview(string path,params string?[] tempRoots)
    {
        for(var dir=new DirectoryInfo(path);dir.Parent is {} parent;dir=parent)
        {
            if(!parent.Name.Equals("Temp",StringComparison.OrdinalIgnoreCase) &&
               !tempRoots.Any(root=>root!=null && parent.FullName.Equals(
                   Path.TrimEndingDirectorySeparator(root),StringComparison.OrdinalIgnoreCase)))continue;
            if(Regex.IsMatch(dir.Name,@"^(Temp1_|Rar\$|7z|Bandizip)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
                return true;
        }
        return false;
    }

    // Accept an SDK folder name or a line from --list-sdks. global.json excludes previews.
    internal static bool HasSdk10(string output) => Regex.IsMatch(output,
        @"(?m)^[ \t]*10\.0\.[1-9][0-9]{2,}(?:[ \t]+\[[^\r\n]+\])?[ \t]*\r?$");

    internal static string? SdkHost()
    {
        using var registry=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry32);
        using var x64=registry.OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\x64");
        string?[] roots=[Environment.GetEnvironmentVariable("DOTNET_ROOT_X64"),x64?.GetValue("InstallLocation") as string,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"dotnet"),
            Environment.GetEnvironmentVariable("DOTNET_ROOT")];
        // Never run dotnet from the working directory or launch a process during a check.
        foreach(var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if(string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root) || !char.IsAsciiLetter(root[0]))continue;
            string host=Path.Combine(root,"dotnet.exe"),sdk=Path.Combine(root,"sdk");
            if(!File.Exists(host) || !Directory.Exists(sdk))continue;
            try
            {
                using var file=File.OpenRead(host);
                using var pe=new PEReader(file);
                if(pe.PEHeaders.CoffHeader.Machine==Machine.Amd64 && Directory.EnumerateDirectories(sdk,"10.*")
                    .Any(dir=>HasSdk10(Path.GetFileName(dir)) && File.Exists(Path.Combine(dir,"dotnet.dll"))))
                    return host;
            }
            catch(Exception e) when(e is IOException or BadImageFormatException or UnauthorizedAccessException)
            {
                // Inaccessible or incomplete installations are not usable; check the next registered host.
            }
        }
        return null;
    }

    static string Winget => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Microsoft","WindowsApps","winget.exe");

    internal static (bool WebView,bool Sdk,bool Winget) Detect()
    {
        bool webView;
        try{webView=!string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString());}
        catch(WebView2RuntimeNotFoundException){webView=false;}
        return (webView,SdkHost()!=null,File.Exists(Winget));
    }

    internal static void Install(bool sdk)
    {
        string id=sdk?"Microsoft.DotNet.SDK.10":"Microsoft.EdgeWebView2Runtime";
        Process.Start(new ProcessStartInfo(Winget,"install --id "+id+" -e"){
            UseShellExecute=true,WindowStyle=ProcessWindowStyle.Normal
        })?.Dispose();
    }

    internal static void Download(bool sdk) => Process.Start(new ProcessStartInfo(sdk
        ?"https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0"
        :"https://developer.microsoft.com/zh-cn/microsoft-edge/webview2/"){UseShellExecute=true})?.Dispose();
}
