#requires -Version 7.4
param([switch]$ListFiles)
$ErrorActionPreference = 'Stop'
$rootFiles = 'STS2ModMaker.exe','双击启动_尖塔工坊.cmd','重新配置游戏路径与环境.cmd','NuGet.Config','global.json','LICENSE','README.md','THIRD-PARTY.md'
$expected = $rootFiles + @(
    'licenses/WebView2-LICENSE.txt','licenses/WebView2-NOTICE.txt','licenses/MetadataLoadContext-notices.txt',
    'licenses/DotNet-LICENSE.txt','licenses/DotNet-notices.txt'
)
if ($ListFiles) { return $expected }
. "$PSScriptRoot\environment.ps1"

$xml = [xml](Get-Content -LiteralPath "$app\STS2ModMaker.App.csproj" -Raw)
$version = $xml.Project.PropertyGroup.Version
$exe = Get-Item -LiteralPath "$root\STS2ModMaker.exe"
if ($exe.VersionInfo.ProductVersion -cne $version) { throw 'Rebuild before packaging: wrong ProductVersion.' }

# Check both narrow and UTF-16 strings, including matches across buffer boundaries.
function Assert-CleanContent([string]$path) {
    $private = '(?i)[a-z]:[\\/]+(?:Users|Documents and Settings|SteamLibrary)[\\/]|' + [regex]::Escape($root)
    # .NET 10 singlefilehost statically links CoreCLR/JIT; verify bundled core & WinForms desktop runtime assemblies.
    $required = if ($path -eq $exe.FullName) { 'System.Private.CoreLib.dll','System.Windows.Forms.dll','System.Windows.Forms.Primitives.dll' }
    $buffer = [byte[]]::new(1MB + 1024)
    $carry = 0
    $stream = [IO.File]::OpenRead($path)
    try {
        while (($n = $stream.Read($buffer,$carry,1MB)) -gt 0) {
            $size = $carry + $n
            $text = [Text.Encoding]::UTF8.GetString($buffer,0,$size)
            if ($text -match $private -or [Text.Encoding]::Unicode.GetString($buffer,0,$size) -match $private -or
                [Text.Encoding]::Unicode.GetString($buffer,1,$size-1) -match $private) {
                throw "Local path found in $([IO.Path]::GetFileName($path))"
            }
            if ($required) { $required = @($required | Where-Object { !$text.Contains($_) }) }
            $carry = [Math]::Min(1024,$size)
            [Array]::Copy($buffer,$size-$carry,$buffer,0,$carry)
        }
    } finally { $stream.Dispose() }
    if ($required) { throw "Not a self-contained desktop bundle: missing $required" }
}
Assert-CleanContent $exe.FullName

# Use a new folder and an explicit allow-list. Never zip a development or game directory.
$output = [IO.Directory]::CreateDirectory("$root\artifacts").FullName
$stage = [IO.Directory]::CreateTempSubdirectory('sts2-release-').FullName
foreach ($name in $rootFiles) {
    $item = Get-Item -LiteralPath "$root\$name"
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked release file: $name" }
    Copy-Item -LiteralPath $item.FullName -Destination $stage
}
$notices = [IO.Directory]::CreateDirectory("$stage\licenses").FullName
foreach ($pkg in $xml.Project.ItemGroup.PackageReference) {
    $dir = Join-Path $env:NUGET_PACKAGES ($pkg.Include.ToLowerInvariant() + '/' + $pkg.Version)
    if ($pkg.Include -eq 'Microsoft.Web.WebView2') {
        foreach ($file in 'LICENSE.txt','NOTICE.txt') { Copy-Item -LiteralPath "$dir\$file" -Destination "$notices\WebView2-$file" }
    } elseif ($pkg.Include -eq 'System.Reflection.MetadataLoadContext') {
        Copy-Item -LiteralPath "$dir\THIRD-PARTY-NOTICES.TXT" -Destination "$notices\MetadataLoadContext-notices.txt"
    } else { throw "Review redistribution requirements for $($pkg.Include)" }
}
# Use the exact runtime packs selected by this restore, never a machine-wide runtime.
$assets = Get-Content -LiteralPath "$app\obj\project.assets.json" -Raw | ConvertFrom-Json
$packs = $assets.project.frameworks.PSObject.Properties.Value.downloadDependencies
function Runtime-Pack([string]$id) {
    $pack = @($packs | Where-Object name -eq $id)
    if ($pack.Count -ne 1) { throw "Missing runtime pack: $id" }
    $resolved = $pack[0].version.TrimStart('[').Split(',')[0]
    return (Get-Item -LiteralPath "$env:NUGET_PACKAGES\$id\$resolved").FullName
}
$core = Runtime-Pack 'Microsoft.NETCore.App.Runtime.win-x64'
$desktop = Runtime-Pack 'Microsoft.WindowsDesktop.App.Runtime.win-x64'
Copy-Item -LiteralPath "$core\LICENSE.TXT" -Destination "$notices\DotNet-LICENSE.txt"
Copy-Item -LiteralPath "$core\THIRD-PARTY-NOTICES.TXT" -Destination "$notices\DotNet-notices.txt"
if (Test-Path -LiteralPath "$desktop\THIRD-PARTY-NOTICES.TXT") {
    [IO.File]::AppendAllText("$notices\DotNet-notices.txt",[Environment]::NewLine + [IO.File]::ReadAllText("$desktop\THIRD-PARTY-NOTICES.TXT"))
}
$hashes = @{}
foreach ($file in $expected) {
    $source = if ($file -in $rootFiles) { "$root\$file" } else { "$stage\$file" }
    if ($file -ne 'STS2ModMaker.exe') { Assert-CleanContent $source }
    $hashes.Add($file,(Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash)
}
$name = "STS2ModMaker-v$version-win-x64.zip"
$zip = "$output\$name"
$draft = "$output\$([guid]::NewGuid()).tmp"
[IO.Compression.ZipFile]::CreateFromDirectory($stage,$draft)
function Assert-Release([string]$archive, [hashtable]$hashes, [string[]]$expected) {
    $read = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        if ($read.Entries.Count -ne $expected.Count) { throw 'Unexpected release file count' }
        foreach ($entry in $read.Entries) {
            $file = $entry.FullName
            if ($file -cnotin $expected -or !$hashes.ContainsKey($file) -or
                $file -match '(^|[\\/])(game\.path|projects|cache|exports|generated|dist)([\\/]|$)') {
                throw "Private, unexpected or duplicate ZIP entry: $file"
            }
            $stream = $entry.Open()
            try { $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
            finally { $stream.Dispose() }
            if ($hash -cne $hashes[$file]) { throw "SHA256 mismatch: $file" }
            $hashes.Remove($file)
            "PASS $file $hash"
        }
        if ($hashes.Count) { throw 'Missing release files' }
    } finally { $read.Dispose() }
}
Assert-Release $draft $hashes $expected
"PASS $($expected.Count) files, SHA256 verified, no private entries or local paths"
[IO.File]::Move($draft,$zip,$true)
$line = (Get-FileHash -LiteralPath $zip).Hash.ToLowerInvariant() + '  ' + $name
$line | Set-Content -LiteralPath "$zip.sha256" -Encoding ascii
$line
