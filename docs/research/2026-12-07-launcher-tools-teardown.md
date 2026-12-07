# Windows 启动器 / 文件搜索工具功能拆解：为 ClipNest 集成 Listary 类功能做准备

调研时间 2026-12。依据官网、更新日志、官方论坛、GitHub 仓库与 release notes；第三方评测只作补充。标 **未核实** 的条目需要实测确认。只借鉴功能思路，不拷贝代码和素材（见第 4 节）。

## 0. 调研对象与当前版本
- **Listary**：闭源，国产（Bopsoft）。正式版 6.3.x；V7 Beta 于 2026-07 发布，7.1 Beta（2026-10-08）整体用 Rust 重写，号称最高快 4 倍、内存降 34%；最新 7.1.0.49 Beta（2026-12-04）新增原生 ARM64 版。个人免费；Pro $19.95 买断，包含商用授权、深色主题、自定义过滤器、索引网络共享盘、高级搜索语法、自定义动作。
- **PowerToys Command Palette（CmdPal）**：MIT，微软。0.90 起取代 PowerToys Run，默认 <kbd>Win</kbd>+<kbd>Alt</kbd>+<kbd>Space</kbd>。文件搜索用 Windows Search 索引。
- **Flow Launcher**：MIT，C#/WPF，社区维护。最新 2.1.x，默认 <kbd>Alt</kbd>+<kbd>Space</kbd>。有 12 个核心插件和 200 多个社区插件。2.0 内置了 **Dialog Jump**，相当于 Listary 的 Quick Switch。
- **Fluent Search**：闭源，免费加付费解锁（约 $10，**未核实**）。自带索引器，能搜浏览器标签、窗口里的控件，也能用 OCR 搜屏幕上的内容。
- **Raycast for Windows**：闭源，2025-11-20 公开 Beta，2026-12 时仍为 Beta。自建实时文件索引，免费版含剪贴板历史、Snippets、Quicklinks、窗口管理；AI、同步、无限剪贴板历史为 Pro。
- **uTools / Quicker**：闭源，国产。uTools 基于 Electron，靠插件，拼音匹配好，文件搜索底层调 Everything；Quicker 以鼠标面板和自动化动作为主。
- **Everything（voidtools）**：闭源免费。不是启动器，是很多启动器的文件搜索后端。1.4 用 WM_COPYDATA 通信（SDK2），1.5 用命名管道（SDK3）。

## 1. 功能矩阵

图例：有 = 免费可用；Pro = 付费功能；插件 = 要装插件；— = 没有；? = **未核实**。

### 呼出与基础搜索
| 功能 | Listary | CmdPal | Flow | Fluent | Raycast | uTools |
|---|---|---|---|---|---|---|
| 默认呼出 | 双击 Ctrl | Win+Alt+Space | Alt+Space | Ctrl+Alt | Alt+Space | Alt+Space |
| 双击修饰键呼出 | 有（全屏游戏里自动禁用） | — | — | 有 | ? | 有 |
| 应用启动（Win32 + UWP） | 有 | 有 | 有 | 有 | 有 | 有 |
| 模糊 / 缩写匹配（vsc → Visual Studio Code） | 有 | 有 | 有 | 有 | 有 | 有 |
| 拼音 / 拼音首字母 | 有 | — | 有（设置里开） | ? | ? | 有 |
| 按使用习惯排序 | 有；V7 起空输入时“推荐” | 有 | 有 | 有 | 有 | 有 |
| Ctrl+数字直接执行 | 有 | ? | ? | ? | 有 | 有 |
| 全盘文件 / 文件夹搜索 | 有（自建引擎，V7 重写） | 有（Windows Search；要先进 `file` 模式） | 有（Everything 或 Windows Search） | 有（自建索引） | 有（自建实时索引） | 插件（调 Everything） |
| 过滤前缀 | `folder:` `file:` `doc:` `pic:` `video:` `audio:`；V7 加 `date:today/week/2026-07` | `kind:folders` 按钮 | 插件关键字 | 有 | 有 | 插件 |
| 大窗口：结果列表 + 过滤 + 预览 | 有（File Search Window，V7 支持多选、F5 刷新） | — | 预览面板 | 有 | 有 | — |

### 动作与扩展
| 功能 | Listary | CmdPal | Flow | Fluent | Raycast | uTools |
|---|---|---|---|---|---|---|
| 结果的动作菜单 | 有（Ctrl+O / → / 右键） | 有（Ctrl+K） | 有（Shift+Enter） | 有 | 有（Ctrl+K） | 有 |
| 打开所在文件夹 / 复制路径 / 复制文件 | Ctrl+Enter / Ctrl+Shift+C / Ctrl+C | 有 | 有 | 有 | 有 | 有 |
| 在此打开终端 / 以管理员运行 | 有 | 有 | 有 | 有 | 有 | 插件 |
| 显示系统右键菜单 | 有（V6 起部分系统菜单项进动作列表） | ? | 有 | 有 | ? | — |
| 自定义动作 | Pro | 扩展 | 插件 | 有 | Script Commands | 插件 |
| 网页搜索关键字（`g xxx`） | 有，可自定义 | 有，可选搜索引擎 | 有 | 有 | Quicklinks | 有 |
| 系统命令（锁屏、关机、清空回收站） | 有 | 有 | 有 | 有 | 有 | 有 |
| 计算器 / 单位换算 | ? | 有 | 有 | 有 | 有 | 有 |
| 剪贴板历史 | — | 有（内置扩展） | 插件 | 有 | 有 | 插件 |
| 文本片段（Snippets） | — | 有 | 插件 | ? | 有（随打随展开） | 插件 |
| 窗口切换 | — | Window Walker | 插件 | 有，还能搜窗口里的控件 | 有 | 插件 |
| 浏览器标签 / 历史 | V7 路线图 | Bookmark | 插件 | 有 | 有 | 插件 |
| 给命令单独设全局热键 | 有（V6） | 有 | 有 | ? | 有 | 有 |
| 给 AI / Agent 的本地搜索 API | 有（V7：本地 HTTP API + Gety 全文搜索） | — | — | — | — | — |

### 文件对话框与资源管理器集成
| 功能 | Listary | CmdPal | Flow | Fluent | Raycast | uTools |
|---|---|---|---|---|---|---|
| Quick Switch：打开/保存对话框一键跳到资源管理器当前目录 | 有（Ctrl+G；V6 在对话框下方显示候选目录，可直接点击） | —（PowerToys #16393 仍开着） | 有（Dialog Jump，Alt+G） | ? | ? | — |
| 在对话框里直接搜文件并跳过去 | 有 | — | 有 | ? | — | — |
| 资源管理器里直接打字搜索 | 有 | — | — | — | — | — |
| 常用 / 最近文件夹菜单 | 有（Menus） | — | — | ? | Quicklinks | — |
| 支持第三方文件管理器（Total Commander、XYplorer、Directory Opus、Files） | 有 | — | 插件（Dialog Jump Files 支持 Files） | ? | — | — |

## 2. 关键交互细节

### Listary
- **呼出**：双击 Ctrl 弹出居中的小输入框，结果列在下面。也能改成自定义热键。有“全屏游戏和应用里禁用”的开关（V6 改成自动禁用）。
- **搜索**：多个关键词用空格分开，顺序不限；匹配文件名的任意部分、缩写和拼音首字母。结果按你的打开习惯排序。V7 空输入时会推荐最近和常用的项目。
- **键位**：Ctrl+N / Ctrl+P 或方向键上下移动，Enter 打开，Ctrl+Enter 打开所在文件夹，→ 或 Ctrl+O 打开动作菜单，Ctrl+C 复制文件，Ctrl+Shift+C 复制路径，Alt+P 预览，Ctrl+数字直接打开对应项。
- **Quick Switch**：前提是资源管理器（或支持的第三方文件管理器）里开着某个文件夹。在任意程序里弹出“打开 / 另存为”对话框时，对话框下面贴一个小条，显示候选文件夹；按 Ctrl+G 或点一下，对话框就跳到那个文件夹。在对话框里打字也会弹出 Listary 搜索，选中文件夹就跳过去，选中文件就直接填上文件名。
- **关键字**：`g xxx` 用 Google 搜，`opt` 打开设置；网站和命令关键字都能自动补全；可以添加自定义网页搜索。
- **V7 新方向**：推荐、重写的引擎、文件搜索窗口多选、本地 HTTP 搜索 API（给 AI Agent 用）、浏览器历史插件（路线图）。

### PowerToys Command Palette
- 主页列出所有扩展；输入前缀（如 `file `、`=`、`>`）才进入对应模式。文件搜索**不会**每次按键都全盘搜，必须先进入 `file` 模式。
- 内置扩展：计算器、剪贴板历史、文件搜索（Windows Search 索引）、Shell 命令、系统命令、Snippets、时间日期、URI、网页搜索、窗口切换、注册表、服务、Windows 设置、Windows Terminal、WinGet、远程桌面、书签。
- 每个扩展都能单独设别名和全局热键；0.97 起文件和剪贴板结果可以直接拖到其他应用里。
- 常见抱怨：Windows Search 索引经常漏文件，要去“高级索引选项”里手动补。

### Flow Launcher
- **Dialog Jump**（2.0 内置，在“常规”设置里开启）：在“打开 / 另存为”对话框里按 Alt+G，对话框跳到当前资源管理器的路径；也可以在 Flow 里搜文件夹或文件，回车后跳到它的路径。第三方文件管理器靠插件接入。
- 文件搜索可选 Everything 或 Windows Search 做后端；没装 Everything 时自动退回 Windows Search。
- 拼音匹配要在设置里手动打开。

### Fluent Search
- 自建文件索引；能搜浏览器标签和历史、正在运行的窗口，还能搜窗口里的按钮和链接（靠 UI Automation），以及用 OCR 搜屏幕上的文字。
- 默认 Ctrl+Alt 呼出。

### Raycast for Windows
- 认为 Windows 没有够用的系统级索引，于是自建实时文件索引。
- 剪贴板历史、Snippets（随打随展开）、Quicklinks（一键打开常用文件、文件夹或带参数的网址）、窗口管理都在免费版里。

### uTools / Quicker
- uTools：一个输入框加插件市场；拼音、拼音首字母、驼峰缩写都能匹配应用。文件搜索要先进“搜索”插件，底层是 Everything；不能在文件对话框里跳目录。
- Quicker：按当前窗口弹出不同的动作面板，偏鼠标操作和自动化；也有拼音模糊搜索的启动器。

## 3. 文件搜索后端怎么做

| 方案 | 速度 / 覆盖面 | 权限 | 依赖 | AOT 可行性 | 说明 |
|---|---|---|---|---|---|
| **Everything IPC（WM_COPYDATA，SDK2 协议）** | 极快，全盘 NTFS | 普通权限 | 用户要装 Everything 并在后台运行 | 纯 Win32 消息，可行 | 协议公开，1.5 也兼容；Lite 版没有 IPC |
| **Everything 1.5 命名管道（SDK3）** | 每次查询约 50 μs，比旧 IPC 快约 20 倍 | 普通权限 | 同上，且要 1.5.0.1384a 以上 | 要 P/Invoke 自带的 `Everything3_x64.dll`；管道协议没公开 | 有人反馈中完整性级别时管道连不上 |
| **Windows Search（OLE DB / `SystemIndex`）** | 只覆盖已建索引的位置，常漏 | 普通权限 | 系统自带 | OLE DB 是 COM，AOT 下要手写 ComWrappers，工作量大；也可以走 `search-ms:` 协议，但只能打开资源管理器，拿不到结果 | CmdPal 的做法，用户抱怨多 |
| **自建目录爬取 + 文件监视**（只扫用户目录、开始菜单、桌面、最近文件） | 范围有限但够日常；首次扫描几秒到几十秒 | 普通权限 | 无 | 可行（`Directory.EnumerateFiles` + `FileSystemWatcher` + SQLite） | 结果可控，能和 ClipNest 现有 SQLite 放一起 |
| **自建 NTFS MFT / USN 索引**（Listary、Everything、Raycast 都是这条路） | 全盘、毫秒级、实时 | 读 MFT 要管理员权限或特权服务 | 无 | 可行，但要单独的提权服务或计划任务 | 工作量最大；非 NTFS（exFAT、网络盘）要另外爬 |

应用列表的来源：
- 开始菜单快捷方式：`%ProgramData%\Microsoft\Windows\Start Menu` 和 `%AppData%\Microsoft\Windows\Start Menu` 下的 `.lnk`，再解析目标。
- 已安装的 UWP / MSIX：枚举 `shell:AppsFolder`（`IShellItem` + `SHGetKnownFolderItem(FOLDERID_AppsFolder)`），每一项带 AppUserModelID，用 `IApplicationActivationManager` 或直接 `explorer shell:AppsFolder\<AUMID>` 启动。
- 用户自己加的目录（便携软件），以及 PATH 里的可执行文件（可选）。

Quick Switch 的实现路线（据 Flow、Lertaro 等开源实现的公开行为与通用 Win32 知识整理）：
1. **发现对话框**：`SetWinEventHook(EVENT_SYSTEM_FOREGROUND)`，前台窗口类名为 `#32770`，并且里面有 `DirectUIHWND` / `SHELLDLL_DefView`（新式 IFileDialog）或 `ComboBoxEx32` / `Edit`（旧式 GetOpenFileName）。
2. **拿到“当前文件夹”**：用 `IShellWindows` 枚举打开的资源管理器窗口，取 Z 序最靠前那个的 `IShellBrowser` → `IFolderView` → 当前路径；第三方文件管理器（Total Commander、Directory Opus、XYplorer、Files）各自有 IPC 或窗口标题可用。
3. **让对话框跳过去**：最稳的通用办法是把路径写进文件名编辑框（`Edit` 控件，ID 0x47C / 1148），回车后再把原来的文件名写回去；也可以对地址栏用 UI Automation。旧式对话框还能发 `CDM_SETCONTROLTEXT`。
4. **提示条**：对话框移动或缩放时，紧贴它下沿跟随；对话框关闭就隐藏。

## 4. 许可与“不能抄”的边界
- **MIT（PowerToys / CmdPal、Flow Launcher、Wox）**：许可兼容，可以参考或复用代码，复用时保留版权声明。Flow Launcher 的 Dialog Jump 和拼音匹配、PowerToys 的程序索引都可参考。
- **闭源（Listary、Fluent Search、Raycast、uTools、Quicker、Everything 本体）**：不用它们的名称、商标、图标、配色和文案，不逆向二进制。
  - “双击 Ctrl 呼出”“Ctrl+G 跳目录”“`g` 关键字搜 Google”这些是行业通用的交互思路，可以参考；默认键位可配置，避免整套照搬。
  - UI 里不要出现“Listary 风格”“Quick Switch”这种商标性质的字样，用自己的命名（比如“对话框跳转”）。
- **Everything SDK**：voidtools 免费提供 SDK，允许在自己的软件里调用；具体再发行条款（能否随包附带 `Everything3_x64.dll`）**未核实**。走 WM_COPYDATA 协议则不需要附带任何 DLL。
- **拼音数据**：要用许可清楚的字表，比如 Unicode Unihan 的 `kMandarin` 字段（Unicode License），或 MIT 许可的拼音库。

## 5. 对 ClipNest 的初步启示
1. **ClipNest 的独特优势是“剪贴板历史 + 启动器”合一**：Listary 没有剪贴板历史，CmdPal 和 Raycast 都把剪贴板历史做成了启动器里的一个模式。ClipNest 反过来：在现有面板之外加一个启动器输入框，剪贴板历史、Pinboard 片段、截图、贴图都能作为结果和命令出现。
2. **最值得先做的是 Quick Switch（对话框跳转）**：Listary 的核心卖点，CmdPal 还没有，实现量小（几百行 Win32），和剪贴板无关但同样是“少点几下鼠标”。另外，ClipNest 历史里有“文件”类卡片，正好作为候选目录的又一个来源（最近复制过的文件所在的文件夹）。
3. **文件搜索分级**：默认用自建索引（开始菜单 + 用户目录 + 最近文件，SQLite）；检测到 Everything 在运行就自动切到 Everything 做全盘搜索；MFT 自建索引放到最后，看反馈再决定要不要做。
4. **拼音匹配是国内用户的硬需求**：CmdPal 不支持，Listary 和 uTools 支持。ClipNest 的面板搜索也能顺带受益。
5. **不做插件市场**：Flow、uTools、CmdPal 的插件生态是多年积累，ClipNest 不追。改为内置一组精选动作，加上“自定义网页搜索”和“自定义命令”两类可配置项就够了。
6. **AI 已有基础**：ClipNest 已经接了兼容 OpenAI 的服务。可以在启动器里加 `ai 问题` 关键字，以后再考虑像 Listary V7 那样给本地 Agent 开搜索 API。

## 来源
- Listary 官网：https://www.listary.com/ ；Pro：https://www.listary.com/pro ；V7：https://www.listary.com/v7
- Listary 6 Beta 更新日志：https://discussion.listary.com/t/listary-6-beta/4615
- Listary V7 Beta 公告：https://discussion.listary.com/t/listary-v7-beta-is-here-the-launcher-now-recommends-plus-a-new-engine-multi-select-fresh-themes-updated-to-7-0-0-9-on-august-5/10259
- Listary 7.1 Beta：https://www.listary.com/blog/listary-7-1-beta
- Listary 热键帮助：https://help.listary.com/options-hotkey
- Listary 与 Everything 对比：https://windowsforum.com/news/listary-vs-everything-for-windows-file-search-quick-switch-commands-and-key-limits.449530/
- Flow Launcher v2.0.0（Dialog Jump）：https://github.com/Flow-Launcher/Flow.Launcher/releases/tag/v2.0.0
- Flow 插件 Dialog Jump Files：https://www.flowlauncher.com/plugins/dialog-jump-files-09f22573-52b9-433b-832e-450e2f91093b/
- PowerToys quick switch 需求：https://github.com/microsoft/PowerToys/issues/51903 ，https://github.com/microsoft/PowerToys/issues/16393
- CmdPal 扩展清单：https://github.com/microsoft/PowerToys/issues/38530
- CmdPal 文件搜索依赖 Windows Search：https://windowsforum.com/news/powertoys-command-palette-still-uses-windows-search-indexer.445861/
- 启动器横评（2026）：https://stackbriefly.com/blog/application-launchers-2026-raycast-alfred-powertoys-command-palette-flow-launcher-ueli ，https://cool-desk.com/blog/flow-launcher-vs-powertoys-vs-raycast ，https://www.windowscentral.com/microsoft/windows-11/6-alternatives-to-replace-the-search-functionality-on-windows-11
- Raycast for Windows：https://www.raycast.com/blog/raycast-for-windows ，https://www.pcworld.com/article/3016518/raycast-is-finally-on-windows-and-it-totally-changed-how-i-use-my-pc.html
- uTools / Listary / Wox 横评：https://www.appbook.cn/2026/08/27/%E5%90%AF%E5%8A%A8%E5%99%A8%E5%B7%A5%E5%85%B7%E6%A8%AA%E8%AF%84-utools%E4%B8%8EListary%E5%92%8CWox/index.html
- Quicker 启动器：https://sspai.com/post/78747
- Everything SDK3：https://github.com/voidtools/everything_sdk3 ；论坛：https://www.voidtools.com/forum/viewtopic.php?t=15853
- EverythingSearchClient（纯托管 WM_COPYDATA）：https://github.com/sgrottel/EverythingSearchClient/pull/118
- Lertaro：https://github.com/Lertaro/Lertaro
