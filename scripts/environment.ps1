$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$app = Join-Path $root 'src\STS2ModMaker.App'
$cache = Join-Path $root cache
$env:TEMP = $env:TMP = Join-Path $cache tmp
$env:DOTNET_CLI_HOME = Join-Path $cache cli
if (!$env:NUGET_PACKAGES) { $env:NUGET_PACKAGES = Join-Path $env:USERPROFILE '.nuget\packages' }
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_UI_LANGUAGE = 'en-US'
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $cache bundle
$env:NUGET_HTTP_CACHE_PATH = Join-Path $cache http
[IO.Directory]::CreateDirectory($env:TEMP) | Out-Null
[IO.Directory]::CreateDirectory($env:DOTNET_CLI_HOME) | Out-Null
function Check-Script([string]$file) {
    $errorsFound = $null
    [void][Management.Automation.Language.Parser]::ParseFile($file,[ref]$null,[ref]$errorsFound)
    if ($errorsFound) { throw $errorsFound }
}