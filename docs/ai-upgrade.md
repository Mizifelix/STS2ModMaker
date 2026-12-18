# 用 AI 改工坊本身

工坊的聊天框修改的是 **Mod 工程**。想让 AI 给工坊增加功能或修复界面，用下面的源码流程。脚本只生成可以审查的补丁，不替换正在使用的程序。

## 1. 离线检查

使用可信的完整 Git 克隆，不是发布压缩包或 GitHub 的源码 ZIP。在仓库根目录打开 PowerShell 7.4 或更高版本，运行：

```powershell
git status --short
pwsh -NoProfile -File scripts/ai-upgrade.ps1 -PlanOnly
```

仓库必须有初始提交且工作区干净。不要为了通过检查而把私有文件添加到 Git。离线模式不调用模型，打印提交号和临时工作区路径。可以先打开该目录确认只有本次允许发送的源码。

## 2. 让 AI 生成补丁

使用已登录、支持 `exec --ephemeral --ignore-user-config --skip-git-repo-check --sandbox workspace-write` 的本机 Codex CLI。命令会调用模型，可能消耗账号额度。

```powershell
pwsh -NoProfile -File scripts/ai-upgrade.ps1 -Request '在先古殿堂的奖励一览增加名称筛选。清空时恢复列表，保留当前章节与未保存编辑。'
```

每次调用会重新从当前 HEAD 提取 AGENTS.md 和指定的 UTF-8 源码。不复制 Git 元数据、构建脚本、缓存、项目、游戏文件或未提交内容。不要在需求、源码或说明里写入秘密。临时工作区不是隔离虚拟机：只在可信仓库和可信 CLI 下使用；工作区写限制不等于禁止读取工作区外的文件。需要严格隔离时请使用不含私有数据的独立系统账号或虚拟机。

允许修改或新增程序目录及 Core 中的 .cs、wwwroot 中的 .js、.css、.html。不接受目录结构变化、文件删除、链接、二进制、单个文件超过 2 MiB 或修改 AGENTS.md。变更超出范围时停止；依赖和构建流程改动需单独人工处理。

## 3. 先看差异，确认后再应用

复制输出中 `Patch:` 后的完整路径。先确认 `git rev-parse HEAD` 仍是步骤 2 输出的提交，且工作区仍干净。

```powershell
$patch = Read-Host '粘贴 proposal.patch 的完整路径（不加引号）'
git apply --stat "$patch"
Get-Content -LiteralPath $patch -Encoding utf8
git apply --check "$patch"
```

检查新增的文件访问、联网、进程调用和数据修改。补丁能应用不代表生成的程序安全。仅在审查通过且愿意运行改后的代码时，再手动执行：

```powershell
git switch -c review/workshop-change
git apply --index "$patch"
git diff --cached --check
pwsh -NoProfile -File scripts/build.ps1
pwsh -NoProfile -File scripts/check.ps1
```

每条命令成功后再执行下一条。若分支已存在，请改用新分支名。通过检查后再用工程副本验证目标行为；是否采纳由维护者决定。采纳后，Mizifelix 的正式更新须同步到 GitHub，按 [AGENTS.md](../AGENTS.md) 核对远端提交。临时补丁脚本本身不会提交或推送。不满意的提案无需应用。脚本不会自动删除临时目录；审查后可核对输出路径，手动清理对应的 `sts2-upgrade-…` 目录。
