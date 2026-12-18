#requires -Version 7.4
[CmdletBinding()]
param([string]$Request, [switch]$PlanOnly)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false  # git diff returns 1 for a non-empty patch.
if (!$PlanOnly -and [string]::IsNullOrWhiteSpace($Request)) { throw '请用 -Request 指定工坊改造需求，或用 -PlanOnly 离线检查。' }

$repo = Split-Path $PSScriptRoot
$git = (Get-Command git -CommandType Application | Select-Object -First 1).Source
if ($env:GIT_DIR -or $env:GIT_WORK_TREE -or $env:GIT_INDEX_FILE) { throw '请在普通终端中运行，不要指定外部 Git 目录。' }
$job = [IO.Directory]::CreateTempSubdirectory('sts2-upgrade-').FullName
if ($job.StartsWith($repo+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) { throw '请将 TEMP 指向仓库之外。' }
$opts = @('--no-optional-locks','-c',"core.hooksPath=$job/hooks-off",'-c','core.fsmonitor=false','-c','core.quotePath=false')
function Read-Git {
    & $git @opts -C $repo @args
    if ($LASTEXITCODE) { throw "Git 读取失败：$($args[0])" }
}
if ((Read-Git rev-parse --show-toplevel) -replace '\\','/' -ne ($repo -replace '\\','/')) { throw '需要独立的工坊 Git 仓库。' }
$head = Read-Git rev-parse --verify HEAD
if (Read-Git status --porcelain --untracked-files=normal) { throw '工作区不干净。请先检查未提交的文件，勿提交个人资料。' }

# Export committed regular blobs, not the working directory, its Git metadata or ignored files.
$app = 'src/STS2ModMaker.App'
$source = '\Asrc/STS2ModMaker\.App/(?:(?:Core/)?[A-Za-z0-9][A-Za-z0-9_.-]*\.cs|wwwroot/[A-Za-z0-9][A-Za-z0-9_.-]*\.(?:js|css|html))\z'
$utf8 = [Text.UTF8Encoding]::new($false,$true)
function Read-Source([string]$path) {
    $file = Get-Item -LiteralPath $path -Force
    if ($file.LinkType -or $file.Length -gt 2MB) { throw "拒绝链接或超大文件：$path" }
    $bytes = [IO.File]::ReadAllBytes($path)
    if ($utf8.GetString($bytes) -match '[\x00-\x08\x0B\x0C\x0E-\x1F]') { throw "拒绝非文本文件：$path" }
    return ,$bytes
}
$base = Join-Path $job a
$work = Join-Path $job work
$out = Join-Path $job b
$files = @{}
foreach ($row in Read-Git ls-tree -r $head -- AGENTS.md $app) {
    if ($row -cnotmatch '\A100644 blob ([0-9a-f]+)\t(.+)\z') { throw "拒绝非常规源码条目：$row" }
    $hash,$name = $Matches[1],$Matches[2]
    if ($name -cne 'AGENTS.md' -and $name -cnotmatch $source) { continue }
    $files[$name] = $hash
    foreach ($dir in $base,$work) { [void][IO.Directory]::CreateDirectory((Split-Path "$dir/$name")) }
    & $git @opts -C $repo cat-file blob $hash > "$base/$name"
    if ($LASTEXITCODE) { throw "读取源码失败：$name" }
    [IO.File]::WriteAllBytes("$work/$name",(Read-Source "$base/$name"))
}
if (!$files['AGENTS.md'] -or !$files["$app/Program.cs"]) { throw '当前提交缺少 AGENTS.md 或程序入口。' }
"HEAD: $head"
"Workspace: $work"
"Exported: $($files.Count) UTF-8 files"
if ($PlanOnly) { 'Plan only: Codex not invoked.'; return }

# Send the request via stdin; no shell interpolation or untrusted command options.
$codex = (Get-Command codex -CommandType Application,ExternalScript | Select-Object -First 1).Source
$oldTemp = $env:TEMP,$env:TMP,$env:TMPDIR
Push-Location -LiteralPath $work
try {
    $env:TEMP = $env:TMP = $env:TMPDIR = [IO.Directory]::CreateDirectory("$job/scratch").FullName
    $prompt = "请按 AGENTS.md 在当前源码副本中直接完成以下工坊改造。只编辑允许的源码，不运行代码、不访问外部目录、不提交。需求：`n$Request"
    $prompt | & $codex exec --ephemeral --ignore-user-config --skip-git-repo-check --sandbox workspace-write -
    if ($LASTEXITCODE) { throw "Codex 返回 $LASTEXITCODE，未生成补丁。" }
} finally {
    $env:TEMP,$env:TMP,$env:TMPDIR = $oldTemp
    Pop-Location
}

# Never run Git inside the model's writable tree. Copy only validated plain text into a fresh diff tree.
function Collect-Changes([string]$relative) {
    $folder = Get-Item -LiteralPath "$work/$relative" -Force
    if ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "拒绝链接：$relative" }
    foreach ($entry in $folder.EnumerateFileSystemInfos()) {
        $name = ($relative + '/' + $entry.Name).TrimStart('/')
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "拒绝链接：$name" }
        if ($entry -is [IO.DirectoryInfo]) {
            if ($name -cnotin 'src',$app,"$app/Core","$app/wwwroot") { throw "目录超出范围：$name" }
            Collect-Changes $name
            continue
        }
        if ($name -cne 'AGENTS.md' -and $name -cnotmatch $source) { throw "文件超出范围：$name" }
        $bytes = Read-Source $entry.FullName
        [void][IO.Directory]::CreateDirectory((Split-Path "$out/$name"))
        [IO.File]::WriteAllBytes("$out/$name",$bytes)
    }
}
Collect-Changes ''
foreach ($name in $files.Keys) {
    if (![IO.File]::Exists("$out/$name")) { throw "不允许删除文件：$name" }
}
if ((Get-FileHash "$base/AGENTS.md").Hash -ne (Get-FileHash "$out/AGENTS.md").Hash) { throw '不允许更改 AGENTS.md。' }

$draft = "$job/proposal.tmp"
& $git @opts -C $job -c core.autocrlf=false diff --no-index --no-prefix --no-renames --no-ext-diff --no-textconv --no-color "--output=$draft" -- a b
if ($LASTEXITCODE -eq 0) { '未产生源码变更。'; return }
if ($LASTEXITCODE -ne 1) { throw "生成差异失败：$LASTEXITCODE" }
& $git @opts -C $base apply --check --whitespace=error $draft
if ($LASTEXITCODE) { throw '补丁无法应用，请检查差异。' }
$patch = Join-Path $job 'proposal.patch'
[IO.File]::Move($draft,$patch)
"Patch: $patch"
'仅生成待审查补丁，未编译、应用、提交或发布。'
