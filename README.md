# 尖塔工坊 · STS2ModMaker

[下载 Windows x64 版](https://github.com/Mizifelix/STS2ModMaker/releases/latest) · [用 AI 改造工坊](https://github.com/Mizifelix/STS2ModMaker/blob/main/docs/ai-upgrade.md) · [反馈问题](https://github.com/Mizifelix/STS2ModMaker/issues)

为《杀戮尖塔 2》制作单人 Mod 的非官方 Windows 桌面工具。可以在同一个窗口编辑卡牌、遗物、先古、事件和框架，预览效果，构建模组并通过 Steam 验证。**编辑和本地规则不需要 AI 账号。** 工坊不包含游戏本体或原版素材。

## 第一次使用

1. 在 **Windows 10/11 x64** 上用 Steam 安装游戏，启动一次。当前适配基线是游戏 v0.115.0；游戏更新后接口可能变化。
2. 安装 [.NET 10 SDK x64](https://dotnet.microsoft.com/download/dotnet/10.0)（不是只装 Runtime，编译 Mod 需要 SDK）。桌面界面使用 [WebView2 Evergreen Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)，电脑已有则无需重装。
3. 从 Releases 选择 **STS2ModMaker-v…-win-x64.zip**，不要选 Source code。完整解压到自己可写的目录，保留 exe 旁的 NuGet.Config 和 global.json。不要放进游戏的 mods 文件夹，也不要在压缩包内直接运行。
4. 双击 **STS2ModMaker.exe**。工坊检查已保存的 game.path、工坊上级目录和 Steam 的各个库。找不到时选包含 SlayTheSpire2.pck 的游戏根目录。换盘后如仍指向旧版，可在关闭工坊后移走 game.path 重新选择。
5. **新建**工程，输入英文 ID（如 MyFirstMod），在「极速造卡」里设置费用和伤害，添加并按 Ctrl+S 保存。点击「一键构建」。第一次构建需要联网从 NuGet.org 还原 .NET 9 目标包，之后复用本机缓存。编译结果在 dist/工程ID/，生成代码在 generated/工程ID/。

本工具不是游戏客户端，不支持 macOS/Linux、移动端或联机同步。模组和自定义脚本可执行代码，只构建、加载自己信任的工程。使用新模组前先备份个人存档。

## 先古与事件

- **先古殿堂 → 奖励一览**：三章各 9 件内置奖励、4 张关联卡。按章查看选项，修改显示名或拖入 PNG 不改变固定 ID。请勿为了改名字去替换存档 ID。
- **角色与场景 / 台词与语音 / 对话框 / 动画**：可独立替换背景、立绘、发言图标、对话框和动画。对话头像默认隐藏。原版声音和自定义语音分开处理。
- **替换并验证 · Steam**：完整加入三章设计和关联卡，保存，退出正在运行的游戏，再点击按钮。要求 Steam 已登录、游戏内已确认启用模组，且能确定唯一 Steam 设置；检测到冲突的本地模组清单会停止。不会强关游戏。提示加载成功只代表包已初始化，请开单人新局验证实际机制。修改后需重新构建，不热改正在运行的对局。
- **原版资料库 → 反编译并索引** 是可选功能，只读取使用者自己安装的游戏。需要本机 ILSpy 命令行工具：在终端运行 `dotnet tool install --global ilspycmd`，完成后重开工坊。不要分发游戏源码、资源、存档或生成的索引。

## 两种 AI 用法

| 想改什么 | 从哪里开始 |
| --- | --- |
| 当前 Mod 的卡牌、事件、效果或图标 | 在工坊底部用「极速草稿」或「先预览」。例如选中卡牌，输入「改为 2 费，升级后 1 费」。 |
| 工坊程序本身，例如加筛选按钮 | 左上角「开源与升级」可复制仓库地址、指南和 PowerShell 命令。在干净的 Git 克隆中生成补丁，按 [操作指南](https://github.com/Mizifelix/STS2ModMaker/blob/main/docs/ai-upgrade.md) 审查并测试后再合并。 |

本地规则之外的模型功能需自行配置已登录的 Codex CLI 或自己的 HTTP 服务。CLI 模型留空时沿用 CLI 默认；HTTP 需指定模型和对应凭据。使用外部服务可能发送提示词和选中的项目上下文，并产生费用。请勿在提示词、工程或问题反馈中夹带密钥。

### 造物助手等待与重试

本机 Codex CLI 不再按固定 120 秒截断。可在「助手设置 → 接口方案」调整**空闲超时**（默认 300 秒）。收到新的任务进展会续时，重复状态不会续时；单轮上限是空闲时长的 4 倍，最多 1 小时。超时后保留原需求，可取回原文或原档重试，不会自动加档、重发。HTTP 方案仍使用自己的请求超时。

下面这类双选项事件支持本地生成，不调用模型。可在「造物助手」重试旧需求，或在多任务栏粘贴后选「极速草稿」或「直接修改」：

```text
新增事件：旅店 事件：你遇到一位店主。
选项1：拒绝：店主很生气并随机删除了你没升级的随机一张卡
选项2：成交：支付200金币，获得遗物 青铜匙 每次获得卡牌奖励时可以花费5金币刷新一次。
```

可修改名称、剧情、选项标题和两笔价格。未升级且可移除的牌才参与随机抽取。刷新是可选操作，仅限有可用重掷池及选项位置的卡牌奖励，每份限一次。两项都不可选时可离开。若加入其他机制导致规则无法完整识别，「极速草稿」不会联网或只执行一部分。其他模式仍可能调用所选模型。

## 升级、迁移和故障排查

- 保存并退出旧版。备份整个 projects 目录，包括相关素材子目录。将新版本解压到**新目录**，复制自己的 projects，不覆盖同名工程。保留旧版以便回退。不同电脑重新配置 AI，不要拷贝 cache 或凭据。没有自动下载或执行远程代码。
- 打不开：在终端运行 `dotnet --list-sdks` 核实有 10.0.x，核实 WebView2 已安装，确认目录可写。原版库读取失败时先通过 Steam 检查游戏文件是否完整。
- 首次构建失败：检查 NuGet.Config 是否和程序在一起、NuGet.org 是否可访问。不要把整个安装目录上传到 Issues。反馈时附系统、游戏版本、重现步骤和已脱敏的错误摘要。

## 从源码构建

Windows x64、.NET 10 SDK、PowerShell 7.4+，运行测试还需 Node.js 22+。克隆后在仓库根目录执行：

```powershell
git clone https://github.com/Mizifelix/STS2ModMaker.git
cd STS2ModMaker
pwsh -NoProfile -File scripts/build.ps1
pwsh -NoProfile -File scripts/check.ps1
pwsh -NoProfile -File scripts/package.ps1
```

默认自检无需游戏、Steam、密钥或 AI，检查界面脚本、Steam 路径、补丁合并与撤销、先古模板和改名。使用 `scripts/check.ps1 -WithGame` 额外对本机游戏执行隔离构建，不部署和启动游戏。发布脚本仅从白名单收集 9 份程序、配置与许可文件，产物在 artifacts。校验 ZIP：`Get-FileHash .\artifacts\*.zip -Algorithm SHA256`，对照发布页的 .sha256。

## 开源范围

工坊原创代码采用 [MIT](LICENSE)；依赖的声明见 [THIRD-PARTY.md](THIRD-PARTY.md)。这是独立社区项目，未获游戏开发商背书。游戏、第三方模组及其素材不属于本仓库的授权范围。请勿提交 projects、exports、cache、generated、dist、游戏目录、登录信息或用户存档。
