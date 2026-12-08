# 上架风险清单：可能导致认证失败或在 MSIX 下失效的功能

> 行号基于写作时的 `HEAD` = `f0d2d80`，代码改动后会漂移。“状态” 列与文末 “处理记录” 一节对应当前代码（分支 `feat/store-ready`）。
>
> 状态含义：**已修复** = 代码已改；**保留并说明** = 有意保留，靠默认值、设置说明、隐私政策或认证备注说明；**需在 Partner Center 操作** = 不涉及代码，提交时手工处理。
>
> 政策编号与原文出自 **Microsoft Store Policies 7.20**（2026-09-15 发布，2026-10-22 生效）：https://learn.microsoft.com/en-us/windows/apps/publish/store-policies
> MSIX 行为出自：https://learn.microsoft.com/en-us/windows/msix/desktop/desktop-to-uwp-behind-the-scenes 、https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/desktop-to-uwp-extensions 、https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/app-capability-declarations

## 本文引用的政策原文要点

| 编号 | 要点（原文摘录/转述） |
|---|---|
| 10.1.1 | 元数据要准确描述功能和重要限制；首次运行时价值主张要清楚 |
| 10.2 | 产品不得危及用户安全或设备/系统的安全与功能 |
| 10.2.7 | 必须让用户能干净地卸载和移除产品 |
| 10.2.8 | “You are required to use supported methods and must obtain user consent to change any user's Windows settings, preferences, settings UI, or modify the user's Windows experience in any way.” 不受支持的方法包括以不受支持的方式使用辅助功能 API 或未公开 API |
| 10.3 | 产品必须可测试 |
| 10.5.1 | 隐私政策必须说明访问/收集/传输的个人信息、用途、存储、披露对象，并保持最新 |
| 10.5.2 | 把个人信息发给第三方前要 opt-in 同意，并在产品 UI 中提供**之后撤回同意**的机制 |
| 10.5.4 | 收集/存储/传输个人信息必须安全，使用现代加密 |
| 10.8.2 | 自愿捐赠需通过 Microsoft 支付请求 API 或安全的第三方支付 API；若捐赠换取数字商品/功能则必须用 Store IAP |
| 10.8.3 | 个人账号的产品不能把金融信息作为主要功能的前提；金融信息**包括 “API secret keys”** |
| 11.16 | 含实时生成式 AI 的产品必须：在元数据中披露；在 Partner Center 注明；确保 AI 内容符合政策；**提供让用户向开发者举报不当内容的方式** |

## 总表（按优先级排序）

| # | 状态 | 风险 | 等级 | 主要代码位置 | 政策 | 一句话建议 |
|---|---|---|---|---|---|---|
| R1 | 已修复 | AI 结果没有 “举报不当内容” 入口 | 🔴 必改 | `src/ClipNest.App/Views/AiChatWindow.cs:333`、`src/ClipNest.App/Ai/AiService.cs:83` | 11.16 | AI 回答旁加 “反馈不当内容” 链接 |
| R2 | 已修复 | “以管理员身份运行”：计划任务最高权限 + runas | 🔴 必改 | `src/ClipNest.Platform/AdminLaunch.cs:15-135`、`src/ClipNest.App/AppHost.cs:365,374-431`、`src/ClipNest.App/Program.cs:45-83` | 10.2、10.2.8 | Store 版彻底隐藏并跳过 |
| R3 | 已修复 | 开机启动写 HKCU Run，默认开启，首次启动即写入 | 🔴 必改 | `src/ClipNest.Platform/SystemServices.cs:8-26`、`src/ClipNest.Core/Settings/AppSettings.cs:14`、`src/ClipNest.App/AppHost.cs:188`、`src/ClipNest.App/Views/OnboardingWindow.cs:59,80-91` | 10.2.8 | 改用 `StartupTask`，默认关，用户勾选后才启用 |
| R4 | 已修复 | GitHub 检查更新 / 下载链接 | 🟠 高 | `src/ClipNest.Platform/UpdateChecker.cs:12-26`、`src/ClipNest.App/Views/SettingsWindow.xaml:386`、`SettingsWindow.xaml.cs:1449-1482` | 10.1.1、10.2.2（精神） | Store 版隐藏 “检查更新” |
| R5 | 已修复 | 默认开启的 “获取链接标题”：自动访问任意 URL；隐私政策描述与代码不完全一致 | 🟠 高 | `src/ClipNest.Core/Settings/AppSettings.cs:21`、`src/ClipNest.App/Services/Enricher.cs:32,80`、`src/ClipNest.Platform/LinkTitleFetcher.cs:28,34` | 10.5.1、10.5.2 | 默认关或首启告知；修正 UA 或隐私政策措辞；跳过内网地址 |
| R6 | 已修复 | 数据目录在 MSIX 下被虚拟化；与 GitHub 版共存时状态混杂；“卸载即删除” 的说法可能不成立 | 🟠 高 | `src/ClipNest.App/AppHost.cs:53-56` | 10.2.7、10.5.1 | 打包时显式使用 `ApplicationData.Current.LocalFolder`，提供从旧目录导入 |
| R7 | 保留并说明 | Win+V 接管（低级键盘钩子 + 注入 VK 0xFF） | 🟡 中 | `src/ClipNest.Platform/WinVHook.cs:11-45`、`LowLevelKeyboardHook.cs:82`、`src/ClipNest.App/AppHost.cs:348-351`、`AppSettings.cs:27` | 10.2.8 | 已是默认关 + 用户开启，保留；在认证备注和设置说明里讲清楚 |
| R8 | 保留并说明 | 双击 Ctrl / Paste Stack 的全局键盘钩子默认开启 | 🟡 中 | `src/ClipNest.Platform/DoubleCtrlHook.cs:8`、`KeyboardHook.cs:23`、`AppSettings.cs:121` | 10.2.8、10.5.1 | 已在隐私政策披露；认证备注说明用途；引导页提一句 |
| R9 | 保留并说明 | 文件对话框跳转默认开启，向其他程序的对话框写文本并发送 IDOK | 🟡 中 | `src/ClipNest.Platform/Shell/FileDialogNavigator.cs:22-40`、`src/ClipNest.App/Launcher/DialogJumpService.cs:14`、`AppSettings.cs:154` | 10.2.8 | 引导页告知或 Store 版默认关 |
| R10 | 保留并说明 | `HideFromCapture` 默认开启，测试员截图看不到窗口 | 🟡 中 | `src/ClipNest.Core/Settings/AppSettings.cs:104`、`src/ClipNest.Platform/SystemServices.cs:184-185` | 10.3 | 保留默认，但在认证备注里说明（已写） |
| R11 | 已修复 | AI 同意只能 “换地址” 才失效，没有显式撤回；AI 需 API Key | 🟡 中 | `src/ClipNest.App/Ai/AiService.cs:59-67`、`src/ClipNest.App/Views/SettingsWindow.xaml.cs:1158` | 10.5.2、10.8.3 | 加 “撤回 AI 同意/清除密钥” 按钮；商店文案写明可选 |
| R12 | 保留并说明 | 启动器：以管理员身份运行程序、自定义命令（可带 `{clipboard}`）、关机/重启等系统命令 | 🟢 低 | `src/ClipNest.Platform/Shell/ShellLauncher.cs:11-32`、`src/ClipNest.App/Launcher/LauncherAction.cs:51`、`Sources/AppSource.cs:94`、`Sources/CustomCommandSource.cs`、`src/ClipNest.Platform/Shell/SystemCommands.cs:8-51`、`Sources/CommandSource.cs:31-36` | 10.2 | 保留；Sleep 也加确认；自定义命令保存时显示将执行的程序 |
| R13 | 已修复 | 打包后子进程（重启自身、启动器启动的程序、`dopusrt.exe`、`shutdown.exe`）是否处于包的虚拟化环境 | 🟡 需实测 | `src/ClipNest.App/AppHost.cs:1025-1029`、`ShellLauncher.cs:15`、`src/ClipNest.Platform/Shell/DirectoryOpus.cs:24-30` | 技术 | 自重启改用 `AppInstance.Restart`；实测启动器拉起的程序写 AppData 是否被重定向 |
| R14 | 已修复 | `--toggle` 命令行、`ExePath` 在 WindowsApps 下不可直接使用 | 🟢 低 | `src/ClipNest.App/Program.cs:52,69,80`、`src/ClipNest.App/AppHost.cs:113` | 技术 | 加 `AppExecutionAlias`（manifest 模板已含） |
| R15 | 保留并说明 | Everything / Directory Opus 本机集成 | 🟢 低 | `src/ClipNest.Platform/Files/EverythingClient.cs:27,111`、`DirectoryOpus.cs:10-40` | 10.2.4、10.5.1 | 无需改；描述里写为可选（已写） |
| R16 | 保留并说明 | 粘贴注入：`SendInput`、`AttachThreadInput`、`SetForegroundWindow` | 🟢 低 | `src/ClipNest.Platform/PasteInjector.cs:112-120,152-204`、`SystemServices.cs:116-132` | 10.2.8 | 公开 API、用户触发，保留；认证备注已说明 |
| R17 | 保留并说明 | 赞助链接 | 🟢 低（当前应用内没有） | 无（`grep` 应用代码未发现赞助入口，仅 README/官网） | 10.8.2 | 保持应用内不放；以后若加，只能是外链且不解锁任何功能 |
| R18 | 已修复 | GitHub 版与 Store 版共存：同名互斥锁、旧版 Run 项开机启动旧版 | 🟡 中 | `src/ClipNest.App/Program.cs:32-38,65-70`、`SystemServices.cs:43` | 10.2.7（体验） | Store 版检测到旧版 Run 项时提示迁移 |
| R19 | 已修复 | 版本号与清单元数据 | 🟢 低 | `Directory.Build.props:6-7` | 包要求 | 第四段必须为 0；`InformationalVersion` 与 `Version` 对齐 |
| R20 | 保留并说明 | 本机剪贴板数据库未加密 | 🟢 低 | `src/ClipNest.Data/ClipDatabase.cs` | 10.5.4 | 一般可接受；可选：在隐私政策说明依赖 Windows 账户隔离 |
| R21 | 需在 Partner Center 操作 | OneDrive 自动备份声明与 “数据只在本机” 冲突 | 🟢 低 | Partner Center 产品声明 | 10.5.1 | 取消勾选 “Windows can include this product's data in automatic backups to OneDrive” |

---

## 详细说明

### R1 🔴 AI 结果没有举报入口（11.16）

- **位置**：AI 对话窗口在 `src/ClipNest.App/Views/AiChatWindow.cs`，每条最终回答下方只有 “复制回答”（`:333` 的 `Ai_CopyAnswer` HyperlinkButton）和 “重试”（`:398`）；原位翻译结果由 `src/ClipNest.App/Ai/AiService.cs:83` `TranslateAsync` 画到贴图上（`src/ClipNest.Platform/Ai/TranslationRenderer.cs`）；启动器里的 AI 来自 `src/ClipNest.App/Launcher/Sources/AiSource.cs`。全仓库搜索没有任何 “report / 举报 / 反馈” 字样。
- **为什么**：11.16 第 4 条 “Provide a means for users to report inappropriate content to the developer”。隐私政策第 9 节写了可以去 GitHub Issues 反馈，但测试员会在**产品内**找。勾了 “incorporates generative AI features” 声明后，这一条大概率会被检查。
- **建议**：
  1. 在 `AiChatWindow.cs:333` 的 “复制回答” 旁加一个 “反馈不当内容 / Report content” HyperlinkButton，打开预填的 Issue 页（例如 `https://github.com/tsix2019/ClipNest/issues/new?labels=ai-content&title=...`）。**不要**自动附带对话内容（隐私），只在页面模板里提示用户自行粘贴需要反馈的部分。
  2. 贴图上显示翻译结果时，在贴图右键菜单加同样的入口；启动器 AI 结果的操作列表（`LauncherAction`）也加一项。
  3. 设置 → AI 页（`SettingsWindow.xaml:317` 的隐私 InfoBar 附近）再放一个固定的 “反馈 AI 不当内容” 链接，并加一句 “AI 内容由第三方模型生成，可能不准确”。
  4. 商店描述里已写 “可在应用内一键反馈”，需要和实现一致。

### R2 🔴 “以管理员身份运行”（10.2 / 10.2.8，且在 MSIX 下会坏）

- **位置**：
  - `src/ClipNest.Platform/AdminLaunch.cs:15-135`：`CreateTask` 生成 `<RunLevel>HighestAvailable</RunLevel>`、登录触发的计划任务 XML（`:64-104`），写到 `%TEMP%`（`:29-32`），调用 `schtasks.exe /Create`（`:106-135`）；`StartElevated` 用 `Verb = "runas"`（`:50-62`）。
  - `src/ClipNest.App/AppHost.cs:365`（`CanRunAsAdmin`）、`:374-405`（`SyncStartupRegistration` 里创建/删除任务）、`:409-431`（`SetRunAsAdmin` 弹 UAC 并自重启）。
  - `src/ClipNest.App/Program.cs:45-58`（`HandOffToElevated`：每次普通启动都先 `schtasks /Run`）、`:72-83`。
  - UI：`src/ClipNest.App/Views/SettingsWindow.xaml:141`、`SettingsWindow.xaml.cs:117-118,437`。
- **为什么**：
  - 政策 10.2：一个 Store 应用自己建 “最高权限、登录自动运行、无 UAC” 的计划任务，属于绕过 UAC 的持久化提权，安全审核很可能直接拒。10.2.8 要求用 “supported methods” 修改 Windows 体验，通过 schtasks 建提权任务不属于打包应用的受支持方式。
  - 技术上：MSIX 安装在 `C:\Program Files\WindowsApps\<package_full_name>\`，路径**包含版本号**，每次商店更新都会变，任务里写死的 exe 路径会失效；从 WindowsApps 直接以路径启动 exe 也不是受支持的激活方式。卸载时 MSIX 不会删除计划任务，违背 10.2.7 “干净卸载”。
  - `allowElevation` 受限能力文档原文：Store 提交 “subject to approval under strict criteria”，不建议申请。
- **建议**：Store 版（`IsPackaged == true`）：
  1. `CanRunAsAdmin` 返回 `false`（现在只看 `CLIPNEST_DATA`），设置页隐藏 `AdminToggle` 整行（不是置灰）。
  2. `Program.Main` 在打包时跳过 `HandOffToElevated` 和 `AdminLaunch.RunTask()`（否则每次启动都会白跑一次 schtasks）。
  3. 如果用户从 GitHub 版迁移过来、`settings.json` 里 `RunAsAdmin=true`，打包时直接忽略。
  4. 商店文案、认证备注里都不要提这个功能；README FAQ 注明 “仅 GitHub 版”。

### R3 🔴 开机启动（10.2.8；MSIX 下写 Run 键无效）

- **位置**：
  - `src/ClipNest.Platform/SystemServices.cs:8-26`：`StartupRegistration` 写 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`。
  - `src/ClipNest.Core/Settings/AppSettings.cs:14`：`LaunchAtStartup = true`（默认开）。
  - `src/ClipNest.App/AppHost.cs:188`：**每次启动**都调用 `SyncStartupRegistration()`，首次运行时在用户看到引导页之前就已经写了 Run 键。
  - `src/ClipNest.App/Views/OnboardingWindow.cs:59`：引导页开关默认 `IsOn = LaunchAtStartup`（即开）；`:86-91` 用户点 X 关闭引导页时 “keep defaults” → 仍然是开。
- **为什么**：
  - 10.2.8 要求修改 Windows 体验前取得用户同意。开机自启属于这一类；“默认开 + 首次启动就写入 + 关掉引导页也算同意” 不算明确同意。
  - MSIX 文档原文：“All writes under HKCU are copied on write to a private per-user, per-app location.” —— Run 键写进了包的私有注册表，Windows 登录时根本看不到，开关显示已开但实际不会自启。
- **建议**：
  1. 清单加 `desktop:Extension Category="windows.startupTask"`，`Enabled="false"`（模板见 `README.md` 4.2）。
  2. 打包时用 `Windows.ApplicationModel.StartupTask.GetAsync("ClipNestStartup")`：开 → `RequestEnableAsync()`；关 → `Disable()`；设置页读取 `State`，`DisabledByUser` 时显示 “已在任务管理器中禁用，请到任务管理器 → 启动应用 中开启”（文档原文：用户禁用后 “you can't programmatically re-enable it”）。
  3. Store 版 `LaunchAtStartup` 默认 **false**；引导页开关默认关，只有用户点 “开始使用” 且开关为开时才启用；点 X 关闭不启用。`AppHost.cs:188` 在 `OnboardingDone == false` 时不要做任何启动项注册（这条对 GitHub 版也建议改）。
  4. 启动任务拉起时没有 `--autostart` 参数（`App.xaml.cs:46`、`Program.cs:48` 依赖它判断静默启动），改为检查 `AppInstance.GetCurrent().GetActivatedEventArgs().Kind == ExtendedActivationKind.StartupTask`。

### R4 🟠 检查更新（Store 负责更新）

- **位置**：`src/ClipNest.Platform/UpdateChecker.cs:12-26`（请求 `api.github.com/repos/.../releases/latest`）；关于页按钮 `SettingsWindow.xaml:386`；处理 `SettingsWindow.xaml.cs:1449`；`:1482` 打开 Releases 下载页。
- **为什么**：Store 版引导用户去 GitHub 下载另一个安装包会造成两套安装共存（见 R18），也与 “Store 负责更新” 的描述矛盾（10.1.1 元数据准确）。虽然它不会自动下载执行代码（不直接触犯 10.2.2），但测试员看到 “下载新版本” 链接指向商店外，通常会被要求移除。
- **建议**：打包时隐藏 `UpdateButton` 和更新结果链接；“GitHub” 按钮（`:389-390`，打开源码仓库）可以保留。隐私政策 2.3 已写 “Microsoft Store 版本由商店负责更新”，与此一致。

### R5 🟠 获取链接标题（默认开）

- **位置**：`AppSettings.cs:21` `FetchLinkTitles = true`；`src/ClipNest.App/Services/Enricher.cs:32,80` 复制链接后自动请求；`src/ClipNest.Platform/LinkTitleFetcher.cs:34` 对任意 http/https 地址发 GET。
- **为什么**：
  - 复制即联网，目标是任意第三方（含公司内网地址，例如复制了一个内网审批链接，ClipNest 会去访问它）。隐私政策 2.1 已披露并说明可关闭，满足 10.5.1 的基本要求。
  - **措辞不一致**：隐私政策写 “该网站可以看到你的 IP 地址和一个**通用的浏览器标识**”，但 `LinkTitleFetcher.cs:28` 的 User-Agent 是 `Mozilla/5.0 (Windows NT 10.0; Win64; x64) ClipNest/0.1`，带了 ClipNest 标识（且版本号写死为 0.1）。10.5.1 要求政策准确。
- **建议**（任选，越多越稳）：
  1. Store 版默认关，或在引导页加一个 “复制网址时获取网页标题” 开关让用户选。
  2. 改隐私政策措辞为 “一个标明 ClipNest 的浏览器标识”，或把 UA 改成真正通用的；顺便修正 `0.1`。
  3. 跳过私有/回环/链路本地地址（`10.0.0.0/8`、`172.16.0.0/12`、`192.168.0.0/16`、`127.0.0.0/8`、`169.254.0.0/16`、`::1`、`fc00::/7`）和不带点的主机名，避免误访内网。

### R6 🟠 数据目录与卸载（10.2.7 / 10.5.1）

- **位置**：`src/ClipNest.App/AppHost.cs:53-56` `ResolveDataDirectory()` = `%LocalAppData%\ClipNest`（可被 `CLIPNEST_DATA` 覆盖）。
- **MSIX 下的行为**（文档原文要点）：Windows 10 1903+，打包应用在 `AppData\Local` 下**新建**的文件/文件夹会重定向到每用户每包的私有位置；打开文件时先找私有位置，找不到再找真实 `AppData`；**对真实位置已存在文件的修改直接写真实位置，不做虚拟化**。卸载时只删除被重定向的部分。
- **会出什么问题**：
  - 全新用户：数据进私有位置，卸载被清理 —— 与隐私政策 “Microsoft Store 版本卸载时 Windows 会自动删除其数据” 一致。
  - **从 GitHub 版迁移的用户**：真实 `%LocalAppData%\ClipNest` 已存在。已有的 `clipnest.db` 会在真实位置被修改，而新建的文件（SQLite 的 `-wal` / `-shm`、新图片 blob、新日志）进私有位置，同一份数据被拆在两处；卸载 Store 版后真实目录里的数据不会删除（与隐私政策和认证备注的说法不符），如果再运行 GitHub 版，看到的是缺了 WAL 和新图片的不完整数据库。
- **建议**：
  1. 打包时把数据目录显式设为 `Windows.Storage.ApplicationData.Current.LocalFolder.Path`（`...\Packages\<PFN>\LocalState`），不依赖重定向规则。
  2. 首次运行时如果发现真实 `%LocalAppData%\ClipNest\settings.json` 存在，提示 “检测到 GitHub 版数据，是否导入？”，复用现有 `BackupService` 的导入逻辑整体复制过来，而不是原地使用。
  3. 隐私政策第 1 节、第 5 节的 Store 版描述已基本正确，改完后保持一致即可。

### R7 🟡 Win+V 接管（10.2.8）

- **位置**：`src/ClipNest.Platform/WinVHook.cs:11-45`（低级钩子吞掉 Win+V；`:45` 注入未分配的虚拟键 `0xFF` 阻止开始菜单弹出）、`LowLevelKeyboardHook.cs:82`（`SetWindowsHookExW(WH_KEYBOARD_LL)`，定时重装）、`src/ClipNest.App/AppHost.cs:348-351`、`AppSettings.cs:27`（`UseWinV` 默认 **false**）、设置项 `SettingsWindow.xaml:138-139`。
- **为什么**：替换系统 Win+V 属于 “modify the user's Windows experience”，需要（a）用户同意、（b）受支持的方法。`SetWindowsHookEx` 是公开文档化的 API，不属于 “undocumented”；默认关、用户主动打开即构成同意，关闭后立即还给系统（`zh-CN.json:112` 的说明已写明）。
- **风险点**：注入 `0xFF` 键属于小技巧，审核员一般看不到；`LowLevelKeyboardHook` “每隔几秒重装钩子以对抗 Windows 移除” 的行为如果被认为是绕过系统机制，有被质疑的可能，但概率低。
- **建议**：保持默认关；认证备注已解释（见 `certification-notes.md`）；商店文案写 “可选，默认关闭，随时恢复”（已写）。不要在引导页默认勾选它。

### R8 🟡 双击 Ctrl 与 Paste Stack 的键盘钩子（10.2.8 / 10.5.1）

- **位置**：`src/ClipNest.Platform/DoubleCtrlHook.cs:8`（默认安装，`AppSettings.cs:121` `LauncherDoubleCtrl = true`，从不吞键）、`src/ClipNest.Platform/KeyboardHook.cs:23`（仅 Paste Stack 打开时安装）。
- **为什么**：全局键盘钩子本身不违规，但 “应用一启动就监听所有按键” 容易被安全审查关注。隐私政策 “键盘输入” 一节已说明按键不记录、不保存、不发送。
- **建议**：保留；认证备注已写用途；可以在引导页加一句 “双击 Ctrl 打开启动器（可在设置中关闭）”，让首次运行时用户就知道（同时满足 10.1.1 “首次运行价值主张清楚”）。

### R9 🟡 文件对话框跳转（10.2.8）

- **位置**：`src/ClipNest.Platform/Shell/FileDialogNavigator.cs:22-40`：向**其他程序**的打开/保存对话框文件名框 `WM_SETTEXT` 写入文件夹路径并发送 `WM_COMMAND IDOK`，然后恢复原文件名；`src/ClipNest.App/Launcher/DialogJumpService.cs:14` 在任何对话框出现时附着一条栏；`AppSettings.cs:154` `DialogJumpEnabled = true`（默认开）；`DialogJumpAuto` 默认关。
- **为什么**：默认在所有程序的系统对话框旁边加 UI，属于改变 Windows 体验，10.2.8 要求事先取得同意。实现使用公开的窗口消息，不涉及辅助功能 API，方法本身问题不大。
- **建议**：Store 版二选一：默认关，在设置里由用户开启；或保持默认开但在引导页明确展示并提供开关。认证备注已写明如何关闭。

### R10 🟡 默认隐藏于屏幕捕获（10.3 可测试性）

- **位置**：`AppSettings.cs:104` `HideFromCapture = true`；`src/ClipNest.Platform/SystemServices.cs:184-185` `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)`，Win10 2004 以前退化为 `WDA_MONITOR`（显示为黑块）。
- **为什么**：测试员留证截图时看不到 ClipNest 窗口，可能误判为 “窗口没显示 / 黑屏”。另外你自己拍商店截图时也必须先关掉。
- **建议**：功能保留（对隐私有价值）；认证备注已专门说明并给出关闭路径（Settings > Privacy）。

### R11 🟡 AI 同意的撤回与 API Key（10.5.2 / 10.8.3）

- **位置**：`src/ClipNest.App/Ai/AiService.cs:59-67` `EnsureConsent`：同意后写入 `AiConsent = true`；只有 `SettingsWindow.xaml.cs:1158` 更换服务地址时才重置；`AppSettings.cs:57-72`。
- **为什么**：
  - 10.5.2 要求在产品 UI 中提供 “later rescind this permission” 的机制。清空地址/密钥能停用 AI，但没有明确的 “撤回同意” 操作，审核员可能认为不够明确。
  - 10.8.3 把 API secret keys 视为金融信息；个人账号**不能把它作为主要功能前提**。ClipNest 的 AI 是可选的，只要元数据如实写 “可选、需自备 Key”，就不构成问题。
- **建议**：设置 → AI 页加一个 “撤回同意并清除 API Key” 按钮（重置 `AiConsent`、清空 `AiKey`）；商店文案已把 AI 写成可选（listing 文件第 3 节）；不要把 AI 截图当商店首图。

### R12 🟢 启动器：管理员运行、自定义命令、系统命令（10.2）

- **位置**：
  - `src/ClipNest.Platform/Shell/ShellLauncher.cs:11-32`（`asAdmin` → `Verb = "runas"`）；入口 `src/ClipNest.App/Launcher/LauncherAction.cs:51`、`Sources/AppSource.cs:94`（Ctrl+Shift+Enter “以管理员身份运行”）。
  - `src/ClipNest.App/Launcher/Sources/CustomCommandSource.cs` + `src/ClipNest.Core/Launcher/LauncherConfig.cs:29-44`：用户自定义命令，参数可包含 `{query}` 和 `{clipboard}`。
  - `src/ClipNest.Platform/Shell/SystemCommands.cs:8-51`：锁屏、睡眠（会 `AdjustTokenPrivileges` 启用 `SeShutdownPrivilege`，`:37-51`）、注销/重启/关机（`shutdown.exe`）、清空回收站；`Sources/CommandSource.cs:31-36`：注销/重启/关机有 `Confirm: true`，锁屏/睡眠/清空回收站没有（清空回收站由 Windows 自己弹确认）。
- **为什么**：这些都是用户主动触发、经 UAC 或系统确认的标准操作，与 PowerToys Run 等同类工具一致，风险低。`SeShutdownPrivilege` 是普通用户令牌本来就有、只是默认未启用的权限，不是提权。
- **建议**：保留。可选改进：睡眠也加确认；自定义命令在保存时显示完整的将执行命令行，并提示 `{clipboard}` 会把剪贴板文本作为参数传给程序。

### R13 🟡 打包后的子进程（需实测）

- **位置**：`src/ClipNest.App/AppHost.cs:1025-1029` `Restart()` 用 `Process.Start(ExePath, "--restart-after ...")`（`ExePath` 在 `:113`）；导入备份后也走这里（`:1020-1022`）；`ShellLauncher.cs:15` 启动用户程序；`DirectoryOpus.cs:30` 运行 `dopusrt.exe` 并读 `%TEMP%` 下的临时文件；`AdminLaunch.cs:110` / `SystemCommands.cs:29` 运行 `schtasks.exe` / `shutdown.exe`。
- **为什么**：打包的全信任应用创建的子进程是否处在 “desktop app runtime environment”（继承包的文件/注册表虚拟化）取决于进程策略（`UpdateProcThreadAttribute` 文档中的 `PROC_THREAD_ATTRIBUTE_DESKTOP_APP_POLICY` 一节）。如果启动器拉起的用户程序也在 ClipNest 的包环境里，它们写到 `AppData` / `HKCU` 的数据可能被重定向进 ClipNest 的包，并在 ClipNest 卸载时被一并删除 —— 这对用户是严重的数据问题。文档措辞不够明确，**必须在真机上验证**。
- **建议**：
  1. 自重启改用 Windows App SDK 的 `Microsoft.Windows.AppLifecycle.AppInstance.Restart(args)`（为打包/未打包场景设计）。
  2. 实测：从启动器打开记事本另存一个文件到 `%LocalAppData%\test\`，再看文件实际落在真实目录还是 `Packages\<PFN>\LocalCache\Local\test`。如果被重定向，启动用户程序时改为经 `explorer.exe` 或 `IApplicationActivationManager` / ShellExecute 由 Shell 代为启动，或用 `PROC_THREAD_ATTRIBUTE_DESKTOP_APP_POLICY` 显式脱离。
  3. `DirectoryOpus.cs` 的临时文件：实测 `dopusrt.exe` 写出的文件 ClipNest 能否读到（两边如果一个在包环境、一个不在，就会看到不同的 `%TEMP%` 视图）。读不到时改为把临时文件放到真实的、非 AppData 位置，或给 dopusrt 传 `ApplicationData.Current.TemporaryFolder` 的真实路径。

### R14 🟢 命令行 `--toggle` 与可执行路径

- **位置**：`src/ClipNest.App/Program.cs:52,69,80`（`--toggle`）、`AppHost.cs:113`（`ExePath`）。
- **为什么**：MSIX 的 exe 在 `WindowsApps` 下，路径随版本变化，用户无法可靠地在快捷方式 / AutoHotkey / 终端里调用。
- **建议**：清单里加 `windows.appExecutionAlias`，别名 `clipnest.exe`（`README.md` 模板已含），文档里写 `clipnest --toggle`。

### R15 🟢 Everything / Directory Opus 集成

- **位置**：`src/ClipNest.Platform/Files/EverythingClient.cs:12,27,111`（文档化的 `WM_COPYDATA` 协议；`ChangeWindowMessageFilterEx` 允许低完整性窗口回传）；`DirectoryOpus.cs:10-40`。
- **为什么**：都是本机进程间通信，可选，非主要功能，所以不需要 10.2.4 的 “描述开头声明依赖”。隐私政策第 4 节已披露。应用内没有引导用户下载安装 Everything（10.2.3 “不得提供安装非自己开发的二级软件”），已用 grep 确认只有代码注释提到 voidtools。
- **建议**：无需改。保持应用内不出现 “下载 Everything” 的按钮或链接。

### R16 🟢 粘贴注入与前台切换

- **位置**：`src/ClipNest.Platform/PasteInjector.cs:43`（`SetWinEventHook` 前台变化）、`:112-120`（`AttachThreadInput` + `SetForegroundWindow`）、`:152-204`（`SendInput` 发 Ctrl+V）；`SystemServices.cs:62,116-132`。
- **为什么**：剪贴板管理器的标准做法，全部为公开 API、由用户按 Enter 触发，不使用辅助功能 API，符合 10.2.8 的 “supported methods”。
- **建议**：无需改；认证备注已说明粘贴机制。

### R17 🟢 赞助（10.8.2）

- **现状**：应用代码（`src/`）中搜索 `sponsor / 赞助 / donate / afdian / ko-fi` 无结果，赞助入口只在 README 和官网 `#sponsor`。隐私政策第 7 节写的是 “本软件**可能**提供自愿赞助链接”。
- **为什么**：10.8.2 允许通过安全的第三方支付接收自愿捐赠，前提是捐赠不换取任何数字商品或功能。当前应用内没有赞助入口，不涉及。
- **建议**：保持现状。如果以后在 “关于” 页加赞助链接：只能打开外部网页，不能解锁任何功能、不能弹窗催促；同时在 Partner Center 检查是否需要勾选 “This product allows users to make purchases, but does not use the Microsoft Store commerce system”（对纯外链捐赠，通常不需要；如有疑问在认证备注中说明）。商店描述里不要放赞助链接（描述本来就不允许 URL）。

### R18 🟡 GitHub 版与 Store 版共存

- **位置**：`src/ClipNest.App/Program.cs:32-38` 单实例名固定为 `ClipNest.SingleInstance`，`SystemServices.cs:43` 使用 `Local\` 命名空间（会话级，不受包隔离）；`SingleInstance.SignalExisting` 用 `FindWindowW(MessageWindow.ClassName)`。旧版写在真实 HKCU 的 Run 项（`"…\ClipNest.exe" --autostart`）不会因为安装 Store 版而消失。
- **为什么**：开机时旧版先启动并占住互斥锁，之后点开始菜单里的 Store 版只会唤醒旧版的面板，用户会以为 Store 版 “打不开” 或 “没更新”。用户可能因此给差评，审核员一般不会遇到。
- **建议**：Store 版启动时读取真实 `HKCU\...\Run\ClipNest`（读取不受写虚拟化影响，**需实测**）或检测到另一份 ClipNest 正在运行且路径不在 `WindowsApps` 下时，提示 “检测到 GitHub 版本，建议导出备份后卸载旧版”。Inno 安装包的 `[Registry]` 已对 Run 值设置了 `uninsdeletevalue`，卸载旧版即可清理。

### R19 🟢 版本号与元数据

- **位置**：`Directory.Build.props:6` `<Version>1.4.0</Version>`、`:7` `<InformationalVersion>1.0.0</InformationalVersion>`。
- **为什么**：Store 要求 `Identity/@Version` 第四段为 0（`1.4.0.0`）；`InformationalVersion` 与 `Version` 不一致，如果关于页显示的是前者，测试员和用户看到的版本号与商店不同。
- **建议**：CI 由 `Version` 生成 `x.y.z.0` 写入清单；把 `InformationalVersion` 改为与 `Version` 一致（或删除，让它跟随 `Version`）。

### R20 🟢 本机数据库未加密（10.5.4）

- **位置**：`src/ClipNest.Data/ClipDatabase.cs`（SQLite 明文）、`BlobStore.cs`（图片原样存储）。API Key 已用 DPAPI 加密（`src/ClipNest.Platform/Ai/SecretStore.cs`）。
- **为什么**：10.5.4 主要针对收集/传输的个人信息；数据不出本机、存放在当前用户目录，靠 Windows 账户权限隔离，同类工具普遍如此，被拒概率低。
- **建议**：暂不改。隐私政策可补一句 “历史数据以未加密形式保存在你的用户目录中，受 Windows 账户权限保护；敏感内容会被自动跳过”，让描述更完整。

### R21 🟢 OneDrive 自动备份声明

- **位置**：Partner Center → Properties → Product declarations，“Windows can include this product's data in automatic backups to OneDrive” **默认勾选**。
- **为什么**：隐私政策和商店文案都说 “数据只保存在你的电脑上”；保留这个默认勾选意味着 Windows 可能把剪贴板历史（可能含敏感信息）备份到用户的 OneDrive，与承诺不一致（10.5.1 准确性）。
- **建议**：取消勾选。

---

## 已检查、未发现问题的项目

- **注册表写入**：全仓库只有 `SystemServices.cs:16,22`（Run 键，见 R3）。
- **进程注入 / 内存写入**：无 `WriteProcessMemory`、`CreateRemoteThread`、`VirtualAllocEx`；`OpenProcess` 只用 `PROCESS_QUERY_LIMITED_INFORMATION` 读取来源程序路径（`src/ClipNest.Platform/ProcessInfo.cs:28,47`）。
- **辅助功能 API**：未使用 UI Automation / MSAA（10.2.8 点名的 “unsupported methods”）。
- **动态代码**：没有下载并执行脚本或插件（10.2.2）。
- **应用数据以外的写入**：截图保存到用户选择的文件夹或 `Pictures\ClipNest`（`AppSettings.cs:37`，用户可见、用户主动）；`%TEMP%` 临时文件用完即删（`AdminLaunch.cs:29-43`、`DirectoryOpus.cs:27-40`）；备份 zip 由用户选择保存位置。
- **开发者工具**：`src/ClipNest.App/DevTools.cs` 只在设置了环境变量 `CLIPNEST_SNAPSHOT` / demo 变量时运行（`AppHost.cs:253-255`），普通用户不会触发。
- **驱动 / 服务**：无（10.2.4 第二段不适用）。

---

## 处理记录（`feat/store-ready`）

所有 Store 差异都由运行时判断 `AppEnvironment.IsPackaged`（`src/ClipNest.Platform/AppEnvironment.cs`，`GetCurrentPackageFullName` 返回 `APPMODEL_ERROR_NO_PACKAGE` 即未打包）决定，GitHub 版与 Store 版使用同一份二进制。

| # | 做了什么 | 位置 |
|---|---|---|
| R1 | AI 对话窗口每条回答下、启动器 AI 回答下、AI 翻译过的贴图右键菜单、设置 → AI 页都有 “反馈不当内容”，打开 `issues/new?labels=ai-content&title=...`，不附带任何内容 | `Core/ContentReport.cs`、`AppHost.ReportAiContent`、`AiChatWindow.cs`、`LauncherWindow.cs`、`AiService.cs`（一行菜单项）、`PinManager.PinMenuExtensions` |
| R2 | 打包时 `CanRunAsAdmin == false`：设置页整行隐藏，`Program.Main` 不再 `schtasks /Run` 或交给提权副本，`SyncStartupRegistration` 不建/删任务，`SetRunAsAdmin` 直接返回；旧 `settings.json` 里的 `RunAsAdmin=true` 被忽略 | `AppHost.cs`、`Program.cs`、`SettingsWindow.xaml(.cs)` |
| R3 | `LaunchAtStartup` 新装默认 **false**（已有 settings.json 保持原值）。引导页改为两个复选框：“登录 Windows 时自动启动”（新装默认勾选；Inno 安装器写入的值会原样预选）和 “获取链接标题”（附一句说明）；点 “开始使用” 才应用；点 X 关闭保留已存的值（新装即为关）。`OnboardingDone == false` 时启动不做任何启动项注册。打包时改用 `StartupTask`（`ClipNestStartup`，清单里 `Enabled="false"`），设置页显示 “已在任务管理器中禁用” / “由组策略控制”；由启动任务拉起时按 `ExtendedActivationKind.StartupTask` 判断为静默启动 | `Core/Settings/FirstRun.cs`、`OnboardingWindow.cs`、`PackagedStartup`（`SystemServices.cs`）、`App.xaml.cs`、`AppHost.cs` |
| R4 | 打包时隐藏 “检查更新” 整行（含 Releases 链接）；“GitHub” 源码链接保留 | `SettingsWindow.xaml.cs` |
| R5 | 仍默认开，但同意在引导页完成，引导完成前不联网取标题；跳过 localhost、回环/私有/链路本地/CGNAT/ULA/组播地址、不带点的主机名和 `.local/.localhost/.internal/.lan/.home.arpa/.intranet/.corp/.localdomain`；重定向逐跳检查；域名解析到内网地址也跳过；UA 版本号改为真实版本；隐私政策补充 “不访问本机/局域网/内网地址” | `LinkTitleFetcher.IsPublicHost/IsPublicAddress`、`Enricher.cs`、`site/privacy.html` |
| R6 | 打包时数据目录 = `ApplicationData.Current.LocalFolder`（`CLIPNEST_DATA` 仍优先）。首次运行若真实 `%LocalAppData%\ClipNest` 有数据而自己的目录为空，弹确认框一次性复制（先复制到临时子目录再移入，跳过 logs，不修改、不删除旧目录）；拒绝后写入默认 settings.json，不再询问 | `AppHost.OfferLegacyImport`、`Data/DataFolderImport.cs`、`Program.cs` |
| R11 | 设置 → AI 页 “撤回同意并清除密钥”：`AiConsent=false`、删除保存的（DPAPI 加密）Key | `SettingsWindow.xaml(.cs)` |
| R13 | 打包时自重启用 `AppInstance.Restart("--restart-after <pid>")`。启动器拉起的程序、`dopusrt.exe` 是否被包环境虚拟化**仍需真机实测**（见上文 R13 建议 2、3） | `AppHost.Restart` |
| R14 | 清单含 `windows.appExecutionAlias`（`clipnest.exe`） | `packaging/Package.appxmanifest` |
| R18 | 打包时若真实 HKCU Run 下有 `ClipNest` 值，弹一次说明建议卸载 GitHub 版（`LegacyInstallNoticeShown` 记住已提示），不修改该值 | `AppHost.NoticeLegacyInstall` |
| R19 | `InformationalVersion` 跟随 `Version`（且不附加提交哈希）；打包脚本由 `Version` 生成 `x.y.z.0` | `Directory.Build.props`、`packaging/make-msix.ps1` |
| R21 | 无代码改动：提交时在 Product declarations 取消勾选 OneDrive 自动备份 | Partner Center |
