# ClipNest 启动器与对话框跳转 — 方案

日期 2026-12-07。**状态：已确认。** 用户确认第 0 节的建议，并要求**全部功能在一个版本（1.4.0）里做完**；实现计划见 `docs/superpowers/plans/2026-12-07-launcher.md`。 功能调研见 `docs/research/2026-12-07-launcher-tools-teardown.md`。

目标：把 Listary 类工具里最常用的三件事做进 ClipNest——**打开/保存对话框一键跳目录**、**键盘启动器**（应用、命令、网页搜索、剪贴板历史）、**文件搜索**，同时保持 ClipNest 现在的定位：原生、轻、空闲零 CPU、数据只在本机。

## 0. 决定（已确认）

| # | 问题 | 建议 | 理由 |
|---|---|---|---|
| D1 | 怎么交付 | **一个版本（1.4.0）、一个分支 `feat/launcher`、一个 PR 做完**；开发顺序仍是对话框跳转 → 启动器 → 文件搜索 → 打磨 | 用户要求一次做完；按顺序开发便于中途在 CI 上验证 |
| D2 | 启动器是独立窗口还是面板的一个模式 | **独立的小窗口**（屏幕居中的输入框 + 结果列表），剪贴板历史作为其中一类结果 | 面板是底部全宽卡片布局，不适合“输入 → 回车”的启动流程；两个入口各管各的，互不影响 |
| D3 | 默认呼出方式 | **双击 Ctrl**（可关闭），另可设普通全局热键（默认不设） | Listary、uTools 用户的习惯；`Alt+Space` 被 `HotkeyGesture.IsSafeGlobal` 拒绝且会和系统窗口菜单冲突 |
| D4 | 文件搜索后端 | **检测到 Everything 在运行就用 Everything（WM_COPYDATA 协议），否则用自建轻量索引**（开始菜单、桌面、文档、下载、用户自加目录）；不做 Windows Search，MFT 全盘索引暂不做 | Everything 走 Win32 消息，AOT 无障碍且不用随包附带 DLL；Windows Search 的 OLE DB 是重 COM，结果还常漏；MFT 要管理员权限，工作量最大 |
| D5 | 拼音 | **支持全拼、首字母和混合**（`wx`、`weixin`、`wxin` 都能找到“微信”），面板搜索也一起受益 | 国内用户硬需求，CmdPal 没有 |
| D6 | 扩展方式 | **不做插件系统**。内置一组动作，外加两类可配置项：自定义网页搜索、自定义命令 | 插件生态追不上，且会引入反射、脚本运行时，和 AOT 冲突 |
| D7 | COM | 只为“读资源管理器当前目录”用 COM，按 vtable 槽位用函数指针直接调用（`IShellWindows`、`IServiceProvider`、`IShellBrowser`、`IFolderView`、`IPersistFolder2`），放在 `Platform/Shell/`，在专用 STA 线程上跑；UWP 应用改用已在用的 WinRT `PackageManager`，开始菜单直接启动 `.lnk`，都不需要 COM | 和仓库现有的函数指针互操作风格一致，AOT 下行为确定；不依赖源生成器对 VARIANT 等类型的封送 |
| D8 | 命名 | UI 里叫“对话框跳转”“启动器”，不出现 Listary / Quick Switch 等字样 | 见调研第 4 节 |

不在本次范围：资源管理器里直接打字搜索（要注入 Explorer 进程，风险大）、浏览器标签和历史、窗口内控件搜索、插件市场、MFT 索引、给 AI Agent 的本地搜索 API。

## 1. 交付（一个版本）

全部在 **1.4.0** 交付：一个分支 `feat/launcher`、一个 PR、一次发布。开发按下面的顺序推进，每一段结束都在 CI 上跑一遍测试和冒烟。

| 段 | 内容 |
|---|---|
| A | **对话框跳转**：识别打开/保存对话框，下沿贴提示条，`Ctrl+G` 或点击跳到资源管理器当前目录；候选还包括最近复制过的文件所在目录 |
| B | **启动器**：双击 Ctrl 呼出；应用（Win32 + UWP）、ClipNest 命令、系统命令、网页搜索关键字、计算器、剪贴板历史和 Pinboard 片段；模糊 + 拼音匹配 + 使用频率排序；动作菜单 |
| C | **文件搜索**：Everything 后端 + 自建索引；`folder:` `doc:` `pic:` `date:` 过滤；文件动作（打开所在位置、复制路径、复制文件、在此打开终端）；对话框里双击 Ctrl 搜索并跳转 |
| D | **打磨**：展开模式（结果 + 过滤 + 预览）、自定义命令、`ai` 关键字、Directory Opus 接入跳转 |

## 2. 架构

沿用现有分层：Core 放纯逻辑（可单测），Data 放 SQLite，Platform 放 Win32/COM，App 放 WinUI 和组装。

### Core
- `Launcher/Matcher.cs`：打分匹配。输入查询和候选的“可搜文本”（名称、拼音全拼、拼音首字母、英文单词首字母），输出分数和命中区间（用来高亮）。规则从高到低：完全相等 > 前缀 > 单词首字母 / 拼音首字母 > 连续子串 > 有序子序列（模糊）。多个关键词用空格分开，顺序不限，全部命中才算。
- `Launcher/Pinyin.cs`：汉字 → 拼音（含多音字的全部读音）。字表来自 Unicode Unihan `kMandarin`（Unicode License），构建时生成为紧凑的二进制资源，约 100–150 KB（**待实测**）。面板搜索之后也可以接上。
- `Launcher/LauncherQuery.cs`：沿用 `SearchQuery` 的前缀解析风格；识别关键字（`g xxx`、`bd xxx`、`= 1+2`、`>` 命令模式、`clip:`、`folder:` 等）。
- `Launcher/UsageRanker.cs`：使用记录 → 加权分。按“查询前缀 + 选中的项目”记次数和最近时间，衰减后加到匹配分上；空输入时给出推荐（最近 + 常用）。
- `Launcher/ILauncherSource.cs`：结果来源接口 `IAsyncEnumerable<LauncherItem> SearchAsync(LauncherQuery, CancellationToken)`；`LauncherItem` 带 Kind、Title、Subtitle、IconKey、Actions。
- `Settings/AppSettings`：新增 `DialogJumpEnabled`、`DialogJumpHotkey="Ctrl+G"`、`LauncherDoubleCtrl=true`、`LauncherHotkey=""`、`WebSearches`（关键字 → URL 模板列表）、`FileIndexFolders`、`UseEverything=true`。

### Data
- `ClipDatabase` 升到 `SchemaVersion=3`：
  - `launcher_usage(key TEXT, query_prefix TEXT, count INT, last_at INT)`。
  - `file_index(path TEXT PRIMARY KEY COLLATE NOCASE, name TEXT, search_key TEXT, is_dir INT, modified_at INT, root TEXT)`；`search_key` = 小写文件名 + 拼音首字母 + 拼音全拼。查询对每个关键词做 `search_key LIKE '%词%'`，取 200 条再交给 `Matcher` 排序。文件不常驻内存。
- `ClipRepository.Launcher.cs`（`ClipRepository` 改为 `partial`）：读写上面两张表，共用现有连接和锁。

### Platform
- `Shell/ComPtr.cs` + `Shell/StaThread.cs`：按 vtable 槽位调用 COM 方法的小工具，以及一个专用 STA 线程（资源管理器卡住时不拖住 UI 线程）。
- `Shell/ExplorerWindows.cs`：列出打开的资源管理器窗口及其当前路径，按 Z 序排序。Windows 11 的标签页：每个标签是一个 `IShellWindows` 项，取 `ShellTabWindowClass` 可见的那个作为当前标签。
- `Shell/FileDialogWatcher.cs`：复用 `PasteInjector` 已有的 `EVENT_SYSTEM_FOREGROUND` 钩子（加一个事件，不再开第二个钩子），再加 `EVENT_OBJECT_LOCATIONCHANGE`（只在对话框打开期间挂上）让提示条跟随。识别规则：类名 `#32770`，且子窗口里有 `DirectUIHWND`/`SHELLDLL_DefView`（新式）或 ID 为 1148 的 `Edit`/`ComboBoxEx32`（旧式）。
- `Shell/FileDialogNavigator.cs`：跳目录。首选：记下文件名框原文 → 写入目标路径 → 发 Enter → 等对话框导航完成 → 写回原文件名。新式对话框找不到文件名框时，退回 `Alt+D` 聚焦地址栏后输入。提权进程的对话框（UIPI 拦截）提示“无法控制管理员程序的对话框”，沿用 `ProcessInfo.IsElevated` 的判断。
- `Shell/AppCatalog.cs`：开始菜单 `.lnk`（直接启动快捷方式本身，不解析目标）+ WinRT `PackageManager` 列出的 UWP / MSIX 应用（`AppListEntry`，拿 AUMID 和图标），结果缓存到内存，开始菜单目录变化后刷新。
- `Shell/ShellIcons.cs`：文件、文件夹、快捷方式的图标（`SHGetFileInfoW`），按扩展名缓存（`.exe`、`.lnk`、`.ico` 按路径），转成 PNG 放进现有的 `icons` 目录；UWP 图标来自 `AppListEntry.DisplayInfo.GetLogo`。
- `Shell/ShellLauncher.cs`：打开、以管理员打开、打开所在位置（`SHOpenFolderAndSelectItems`）、在此打开终端、启动 AUMID。
- `LowLevelKeyboardHook.cs`：从 `WinVHook` 抽出“独立高优先级线程 + 自带消息循环 + 定期重装”的基类；`WinVHook` 和新的 `DoubleCtrlHook` 都继承它。双击判断是 Core 里的纯状态机 `DoubleTapDetector`：Ctrl 按下松开、中间没按别的键、两次间隔 ≤ 300 ms（可调）。前台是全屏程序（窗口铺满显示器且不是桌面）时不触发。
- `Files/EverythingClient.cs`：Everything 1.4 的 WM_COPYDATA 查询协议（纯 Win32 消息，不附带 DLL）；检测 `EVERYTHING_TASKBAR_NOTIFICATION` 窗口判断是否在运行。
- `Files/FileIndexer.cs`（App 层，因为要用 Data）：自建索引。首次后台扫描用户目录（低优先级线程、跳过隐藏和系统目录、跳过 `node_modules` `.git` 等），之后靠 `FileSystemWatcher` 增量更新；每次启动 2 分钟后做一次全量对账。上限 300,000 条。

### App
- `Views/LauncherWindow`（WinUI，代码或 XAML 均可）：无边框、置顶、亚克力、屏幕居中偏上，复用 `WindowStyler`。**预创建并隐藏**，呼出时只做 Show + 聚焦，目标 50 ms 内可输入。失焦自动隐藏。
- `Services/LauncherService.cs`：并发查询各个来源，按分数合并、去重、截断到 9 条（`Ctrl+1..9` 直接执行）；来源逐个返回时增量刷新列表；每次按键取消上一次查询。
- 来源实现（`Services/LauncherSources/`）：`AppSource`、`CommandSource`（ClipNest 自身命令：截图、贴图、Paste Stack、打开面板、暂停记录……加系统命令：锁屏、睡眠、关机、清空回收站）、`WebSearchSource`、`CalculatorSource`、`ClipHistorySource`（调现有 `ClipRepository.Query`，Pinboard 里的片段也在其中，粘贴时照常展开占位符）、`FileSource`、`CustomCommandSource`、`AiSource`。
- `Services/DialogJumpService.cs`：连接 `FileDialogWatcher` 和提示条窗口；候选目录 = 资源管理器打开的目录（按最近激活排序）+ 最近复制的文件所在目录（来自 ClipNest 历史）+ 最近跳转过的目录。
- `Views/DialogJumpBar`：小提示条，WinUI 窗口（沿用 `StackWindow` 的不抢焦点、置顶写法），只创建一次，之后显示 / 隐藏复用。
- `AppHost`：新增 `Launcher`、`DialogJump`、`AppCatalog`、`FileIndex` 属性；新热键 ID `LauncherHotkeyId=7`、`DialogJumpHotkeyId=8`（6 已被 main 上的延时截图占用）（后者只在对话框处于前台时注册，离开就注销，避免占用全局 Ctrl+G）。

## 3. A 段：对话框跳转
- 对话框成为前台 → 100 ms 内在对话框下沿外侧贴出提示条：图标 + 最多 3 个候选目录（文件夹名 + 灰色路径），第一项高亮。
- `Ctrl+G` 跳到第一项；点击任意一项跳到该项；`Ctrl+G` 连按在候选间轮换。
- 提示条跟随对话框移动和缩放，对话框关闭、最小化或失去前台时隐藏。对话框所在显示器的 DPI 不同也要对齐。
- 设置里可选“对话框弹出时自动跳到第一个候选目录”（默认关，Listary 也是默认关）。
- 没有候选时不显示提示条。
- 文件对话框在资源管理器里（比如“另存为”由 Explorer 自身弹出）也照样工作。

## 4. B 段：启动器
- 呼出：双击 Ctrl，或设置里的热键；再次呼出或 `Esc` 关闭；呼出时预填空，显示推荐（最近用过的应用 + 最近一条剪贴板）。
- 输入框下面最多 9 条结果，每条：图标、标题（高亮命中字符）、副标题（路径 / 类型 / 来源应用）、右侧 `Ctrl+数字` 角标。
- 键位：`↑↓` / `Ctrl+N` `Ctrl+P` 移动；`Enter` 执行默认动作；`Ctrl+Enter` 打开所在位置；`→` 或 `Ctrl+O` 打开动作菜单；`Ctrl+C` 复制；`Ctrl+Shift+C` 复制路径；`Tab` 补全关键字。键位尽量和面板一致（面板的 `Space` 预览在这里是 `Alt+P`，因为空格要输入）。
- 剪贴板结果：`Enter` 粘贴回之前的应用（复用 `PasteInjector`），动作菜单里有“粘贴为…”。
- 网页搜索：内置 `g`（Google）、`bd`（百度）、`bing`、`gh`（GitHub）、`wiki`；用户可增删改；无匹配结果时最后一行固定给出“用默认引擎搜索 xxx”。
- 计算器：`=` 开头或输入看起来是算式时直接给出结果，`Enter` 复制结果。自己写一个小表达式解析器（四则、括号、幂、常用函数），不引入脚本引擎。
- 排序：匹配分 × 来源权重 + 使用频率加成；同一应用的多个快捷方式去重。

## 5. C 段：文件搜索
- 文件和文件夹结果默认参与混合搜索，但排在应用和命令之后；输入 `f ` 或 `folder:` / `file:` / `doc:` / `pic:` / `video:` / `audio:` 进入只搜文件模式。`date:` 沿用面板现有语法（`today`、`7d`）。
- Everything 可用时：查询直接转发（关键词 + 路径限定 + 过滤转换成 Everything 语法），限 50 条，结果再经过 `Matcher` 和 `UsageRanker` 重新排序。
- 自建索引：只索引设置里列出的目录（默认桌面、文档、下载、开始菜单），支持拼音；索引状态和条目数显示在设置页。
- 文件动作：打开、以管理员打开、打开所在位置、复制文件、复制路径、在此打开终端、打开方式…、属性。
- 对话框跳转增强：对话框处于前台时双击 Ctrl，启动器进入“为对话框选择”模式：选中文件夹 → 对话框跳过去；选中文件 → 跳到其目录并选中该文件（填好文件名）。

## 6. D 段：打磨
- 展开模式：启动器按 `Alt+Enter` 或右上角按钮变成大窗口——顶部一排过滤（全部 / 应用 / 文件 / 文件夹 / 剪贴板），中间最多 200 条结果，右侧预览（图片缩略图、文本文件前 4 KB、文件夹前 50 项）。不单独做第二个窗口。
- 自定义命令：名称 + 程序 + 参数（支持 `{query}`、`{clipboard}`、`{selection}` 占位符）+ 可选全局热键。
- `ai 问题`：把问题和（可选）当前剪贴板发给已配置的 AI 服务，结果在启动器里流式显示，`Enter` 复制。
- 第三方文件管理器接入对话框跳转：只接 Directory Opus（`dopusrt.exe /info` 有官方文档）。Total Commander、Files 的接口没有可靠文档，本版不做。

## 7. 设置（新页面“启动器”）
- 对话框跳转：开关；跳转热键（默认 `Ctrl+G`）；对话框弹出时自动跳转（默认关）；候选来源勾选（资源管理器 / 最近复制的文件 / 最近跳转）。
- 启动器：双击 Ctrl 开关和间隔；全局热键；全屏程序里禁用（默认开）；结果条数；结果来源开关（应用、命令、剪贴板、片段、计算器、网页、文件）。
- 网页搜索：可编辑的关键字表（关键字、名称、URL 模板，`{q}` 为查询）。
- 文件搜索：使用 Everything（检测状态：已运行 / 未安装 / 版本不支持）；自建索引目录列表、排除规则、立即重建、条目数。
- 使用记录：清除（`launcher_usage` 表）。
- “快捷键”页同时列出新增的两个热键，冲突检测沿用 `ApplyHotkey`。

## 8. 错误处理
- COM 调用全部包在 try/catch 里，失败只记日志并返回空候选，不弹错误；资源管理器重启后 `IShellWindows` 失效要能重新获取。
- 对话框跳转失败（控件找不到、UIPI 拦截、导航超时 1 s）→ 提示条上短暂显示原因，不动对话框原有内容。
- Everything 查询超过约 80 ms 的单一截止时间 → 本次退回自建索引（连续两次超时后才开始改用自建索引作为后备），并在设置页标出状态。
- 双击 Ctrl 钩子被系统摘除 → 沿用 `WinVHook` 的定期重装和 `Recoveries` 计数。
- 自建索引扫描遇到无权限目录直接跳过；`fileindex.db` 损坏时直接删除重建（`clipnest.db` 仍沿用 `ClipDatabase` 的“改名并重建”）。

## 9. 性能预算
- 空闲：不增加 CPU；常驻内存增量 ≤ 8 MB（启动器窗口预创建 + 应用目录缓存）。自建索引的扫描只在后台低优先级线程跑，完成后释放。
- 双击 Ctrl → 输入框可输入：≤ 80 ms。按键 → 结果刷新：应用和命令 ≤ 30 ms，文件（Everything）≤ 80 ms，文件（自建索引）≤ 150 ms。
- 对话框成为前台 → 提示条出现：≤ 150 ms。
- 低级键盘钩子回调：只做状态机判断，立即返回（< 1 ms），实际工作 Post 到 UI 线程。

## 10. 测试
- **Core**：`Matcher`（前缀、首字母、拼音全拼 / 首字母 / 混合、多关键词、高亮区间）、`Pinyin`（多音字、生僻字）、`LauncherQuery`（关键字、过滤前缀）、`UsageRanker`（衰减、推荐）、计算器解析器、双击 Ctrl 状态机（喂按键序列）。
- **Data**：迁移 V2 → V3、usage 读写、`FileIndexStore`（`file_index` 的 LIKE 查询、损坏后重建）。
- **Platform**：`AppCatalog` 在 CI 机器上至少能列出若干开始菜单项；`ExplorerWindows` 在没有资源管理器窗口时返回空且不抛异常；`EverythingClient` 在 Everything 未运行时返回“不可用”；用测试程序弹出 `GetOpenFileNameW` 和 `IFileOpenDialog`，验证 `FileDialogWatcher` 能识别、`FileDialogNavigator` 能跳转。
- **CI 冒烟**：`CLIPNEST_SNAPSHOT` 增加启动器窗口的截图。
- **手测清单**：记事本、Office、Chrome、Photoshop 类程序的打开/保存对话框；Windows 11 资源管理器多标签；多显示器不同 DPI；管理员程序的对话框；全屏游戏里双击 Ctrl；中文输入法打开时双击 Ctrl。

## 11. 风险与待验证
- vtable 槽位写错会直接崩溃：每个槽位号都在代码注释里对照 Windows SDK 头文件的方法顺序，并有 Platform 测试在 CI 上真实调用一遍（CI 机器没有打开的资源管理器时，至少验证 `CoCreateInstance` 和 `get_Count` 不崩）。
- 部分程序自绘文件对话框（Qt 非原生、Electron 自定义、Java Swing），识别不到就不显示，不做兼容。
- 双击 Ctrl 会和某些软件（例如 IDE 的双击 Shift / Ctrl 快捷键、远程桌面客户端）冲突：提供开关，并在远程桌面窗口为前台时不触发。
- 拼音字表的体积和多音字带来的误匹配，要实测调整权重。
- Everything 1.5 的 WM_COPYDATA 兼容性和实例名（`1.5a`）要实测。

## 实现中的偏差

### 计划阶段（Plan 中的 “Deviations from the spec”）

- **COM by vtable slots**, not source-generated interfaces (spec D7 already updated). Only Explorer folder reading uses COM; UWP apps come from WinRT `PackageManager`, Start-menu entries are launched as `.lnk` files.
- **Dialog jump bar is a WinUI window** created once and reused (like `StackWindow`: no-activate, topmost), not GDI — less new drawing code, themes and DPI for free.
- **Explorer tracking polls nothing in the background.** Candidates are computed when a file dialog comes to the front (on the STA thread, ≤ 1 s timeout).
- **File index search is `LIKE` over a precomputed `search_key`** (lower-case name + pinyin initials + full pinyin), then `Matcher` ranks the ≤ 200 rows. Mixed pinyin like `wxin` therefore matches apps (in-memory matcher) but not indexed files; Everything handles its own matching.
- **Copy file** from the launcher only puts the file on the clipboard (ClipboardWriter tags our writes as internal, so they are not re-recorded); the spec's "also goes into history" is dropped.
- **Third-party file managers:** Directory Opus only (`dopusrt.exe /info`). Total Commander / Files are out of this release.

### 实现阶段

- **Everything 搜索超时**：单一约 80 ms 的截止时间（计划为 200 ms）；连续两次超时后，才在接下来的 3 秒内改用 ClipNest 自己的索引作为后备。
- **文件索引在独立的 `fileindex.db` 里**（不在 `clipnest.db`）：不进备份、启动时不做完整性检查、损坏就删除重建（下次扫描会补回来）。`clipnest.db` 的 V3 只新增 `launcher_usage`（并 `DROP TABLE IF EXISTS file_index`，清掉跑过早期 V3 的开发库）。这样大索引不会拖慢 `clipnest.db` 的启动检查、不会把所有被索引的路径带进备份、索引损坏也不会连累剪贴板历史，搜索也不再和仓库共用一把锁。扫描线程枚举目录时是低优先级，写库时临时提到普通优先级。
- **自带索引**也会索引 OneDrive 占位文件（reparse point），但不会进入符号链接 / 目录联接（junction）。
- **使用频率排序**：每次新选择之前先对计数做衰减（用户决定）。
- **自定义命令参数**：参数先分词，每个替换值再单独加引号；目标为 cmd / .bat / .cmd 时，含 cmd 元字符的文本会被拒绝；URL 命令对值做 URL 编码，且只打开一个 URL。
- **对话框栏**：窗口到前台后，最多约 300 ms 内会重新检查一次。
- **没有 `{selection}` 占位符**：自定义命令只支持 `{query}` 和 `{clipboard}`。
- **远程桌面客户端**：窗口化的远程桌面客户端在前台时没有特殊处理，只有全屏时才会抑制双击 Ctrl。
- **对话框栏的跟随**：附着期间每 100 ms 轮询对话框位置，而不是监听 EVENT_OBJECT_LOCATIONCHANGE。
- **设置界面**：结果数量、候选来源复选框和排除规则编辑器没有放进界面。
- **自定义命令的 `{clipboard}`** 读取的是实时剪贴板，不是历史里的最新一条。它会插入剪贴板上的任何文本，包括密码管理器标记为私密的内容（由用户主动触发）；剪贴板正忙时不运行并提示，没有文本时按空串运行。
- **解释型程序**：把参数当代码解释的程序（powershell -c、wscript、mshta、wsl……）只会把替换的文本当作一个带引号的参数收到；如果模板把 {query}/{clipboard} 交给解释器，它会被当作代码执行，这是设计使然。
