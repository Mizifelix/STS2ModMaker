$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$exe = (Get-Item -LiteralPath "$root\STS2ModMaker.exe").FullName
$path = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) '杀戮尖塔2 Mod制作器.lnk'
$link = (New-Object -ComObject WScript.Shell).CreateShortcut($path)
$link.TargetPath = $exe
$link.WorkingDirectory = $root
$link.IconLocation = "$exe,0"
$link.Save()
Get-Item -LiteralPath $path