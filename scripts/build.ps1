. "$PSScriptRoot\environment.ps1"
Check-Script "$PSScriptRoot\icon.ps1"
& "$PSScriptRoot\icon.ps1"
$proj = Join-Path $app 'STS2ModMaker.App.csproj'
$stage = Join-Path $cache publish
dotnet restore $proj --configfile "$root\NuGet.Config" --disable-build-servers
if ($LASTEXITCODE) {throw "restore: $LASTEXITCODE"}
dotnet build $proj --no-restore -c Release -r win-x64 --disable-build-servers -p:UseSharedCompilation=false -warnaserror
if ($LASTEXITCODE) {throw "build: $LASTEXITCODE"}
dotnet publish $proj --no-build --no-restore -c Release -r win-x64 --self-contained true --disable-build-servers -p:PublishSingleFile=true -p:UseSharedCompilation=false -warnaserror -o $stage
if ($LASTEXITCODE) {throw "publish: $LASTEXITCODE"}
$version = ([xml](Get-Content -LiteralPath $proj -Raw)).Project.PropertyGroup.Version
if ((Get-Item -LiteralPath "$stage\STS2ModMaker.exe").VersionInfo.ProductVersion -cne $version) { throw 'Published ProductVersion mismatch' }
Copy-Item -LiteralPath "$stage\STS2ModMaker.exe" -Destination "$root\STS2ModMaker.exe" -Force
Get-FileHash -LiteralPath "$root\STS2ModMaker.exe" | Format-List