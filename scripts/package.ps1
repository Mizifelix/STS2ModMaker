#requires -Version 7.4
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\environment.ps1"
# Use a new folder and an explicit allow-list. Never zip a development or game directory.
$output = [IO.Directory]::CreateDirectory("$root\artifacts").FullName
$stage = [IO.Directory]::CreateTempSubdirectory('sts2-release-').FullName
foreach ($name in 'STS2ModMaker.exe','NuGet.Config','global.json','LICENSE','README.md','THIRD-PARTY.md') {
    Copy-Item -LiteralPath "$root\$name" -Destination $stage
}
$xml = [xml](Get-Content "$app\STS2ModMaker.App.csproj" -Raw)
$version = $xml.Project.PropertyGroup.Version
if ((Get-Item "$stage\STS2ModMaker.exe").VersionInfo.ProductVersion.Split('+')[0] -ne $version) { throw 'Rebuild before packaging.' }
$notices = [IO.Directory]::CreateDirectory("$stage\licenses").FullName
foreach ($pkg in $xml.Project.ItemGroup.PackageReference) {
    $dir = Join-Path $env:NUGET_PACKAGES ($pkg.Include.ToLowerInvariant() + '/' + $pkg.Version)
    if ($pkg.Include -eq 'Microsoft.Web.WebView2') {
        foreach ($file in 'LICENSE.txt','NOTICE.txt') { Copy-Item -LiteralPath "$dir\$file" -Destination "$notices\WebView2-$file" }
    } elseif ($pkg.Include -eq 'System.Reflection.MetadataLoadContext') {
        Copy-Item -LiteralPath "$dir\THIRD-PARTY-NOTICES.TXT" -Destination "$notices\MetadataLoadContext-notices.txt"
    } else { throw "Review redistribution requirements for $($pkg.Include)" }
}
$name = "STS2ModMaker-v$version-win-x64.zip"
$zip = "$output\$name"
$draft = "$output\$([guid]::NewGuid()).tmp"
[IO.Compression.ZipFile]::CreateFromDirectory($stage,$draft)
$read = [IO.Compression.ZipFile]::OpenRead($draft)
try {
    if ($read.Entries.Count -ne 9) { throw 'Unexpected release file count' }
    foreach ($entry in $read.Entries) {
        $stream = $entry.Open()
        try { $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
        finally { $stream.Dispose() }
        if ($hash -ne (Get-FileHash -LiteralPath "$stage\$($entry.FullName)").Hash) { throw $entry.FullName }
        "PASS $($entry.FullName) $hash"
    }
} finally { $read.Dispose() }
[IO.File]::Move($draft,$zip,$true)
$line = (Get-FileHash -LiteralPath $zip).Hash.ToLowerInvariant() + '  ' + $name
$line | Set-Content -LiteralPath "$zip.sha256" -Encoding ascii
$line
