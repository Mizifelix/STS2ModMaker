#requires -Version 7.4
# The default path does not open Steam, call an AI service or need an installed game.
param([switch]$WithGame)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\environment.ps1"
foreach ($script in Get-ChildItem $PSScriptRoot -Filter *.ps1) { Check-Script $script.FullName }
foreach ($file in Get-ChildItem "$app\wwwroot" -Filter *.js) {
    node --check $file.FullName
    if ($LASTEXITCODE) { throw "JS syntax: $($file.Name)" }
}
'PASS JS and PowerShell syntax'
Push-Location $root
try {
    dotnet run --project tests/SteamPaths/SteamPaths.csproj -c Release
    if ($LASTEXITCODE) { throw 'Steam path test failed' }
} finally { Pop-Location }

function Test-Workshop([string]$mode, [string]$report) {
    $p = Start-Process -FilePath "$root\STS2ModMaker.exe" -ArgumentList $mode -WorkingDirectory $root -PassThru -Wait -WindowStyle Hidden
    if (Test-Path "$cache\$report") { Get-Content "$cache\$report" }
    if ($p.ExitCode -ne 0) { throw "$mode failed ($($p.ExitCode))" }
}
Test-Workshop '--workshop-check' 'workshop-check.txt'
if ($WithGame) { Test-Workshop '--ancient-scene-check' 'scene-build.txt' }
