<p align="center"><img src="src/ClipNest.App/Assets/Logo.png" width="96" alt="ClipNest" /></p>

<h1 align="center">ClipNest</h1>

<p align="center">
  <b>把你复制过的一切，都收进一个漂亮的抽屉里。</b><br/>
  Windows 原生剪贴板管理器，还带截图、贴图和 AI。
</p>

<p align="center">
  <a href="../../releases/latest"><img src="https://img.shields.io/github/v/release/tsix2019/ClipNest?include_prereleases&label=%E4%B8%8B%E8%BD%BD&color=8B5CF6" alt="Download" /></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows" alt="Windows 10 | 11" />
  <img src="https://img.shields.io/badge/.NET-10%20Native%20AOT-512BD4?logo=dotnet" alt=".NET 10 Native AOT" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-10B981" alt="MIT" /></a>
</p>

<p align="center"><a href="#中文">中文</a> · <a href="#english">English</a></p>

<p align="center"><img src="docs/images/hero-light.webp" alt="ClipNest 面板" /></p>

---

## 中文

按下 <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>V</kbd>，半透明的卡片面板从屏幕底部滑出。最近复制的文字、图片、文件、链接、颜色一字排开，用方向键选中，按 <kbd>Enter</kbd> 就粘贴回你刚才所在的应用。

不用安装运行时，解压即用。安装包约 28 MB，后台常驻只占约 20 MB 内存，空闲时 CPU 占用为 0。

### 一眼认出每一条

<p align="center"><img src="docs/images/preview.webp" alt="卡片与预览" /></p>

每种内容都有专门的卡片：

- **文字**：代码自动换成等宽字体。
- **颜色**：直接显示色块，并给出 RGB 值。
- **图片和图片文件**：显示缩略图。
- **其他文件**：显示真实的文件图标。
- **链接**：显示网页标题。

卡片顶部的颜色取自来源应用的图标，一眼就知道是从哪里复制的。按 <kbd>Space</kbd> 打开大图预览，不会打断你的操作。

### 粘贴为…

<table>
<tr>
<td width="52%"><img src="docs/images/paste-as.webp" alt="粘贴为" /></td>
<td>

右键卡片，选择转换后的版本再粘贴。每一项都会**先预览结果**，不适用的选项自动置灰。

- **文本**：全部大写 / 小写、首字母大写、camelCase、snake_case、kebab-case
- **整理**：去多余空白、合并为一行、排序、去重
- **开发**：格式化或压缩 JSON、URL 和 Base64 的编码与解码
- **颜色**：HEX、RGB、HSL 互转
- **图片**：粘贴识别出的文字（本机 OCR）
- **文件**：粘贴文件路径

</td>
</tr>
</table>

### Pinboards：常用内容永久保存

<p align="center"><img src="docs/images/pinboard.webp" alt="Pinboards" /></p>

自建彩色收藏夹，把卡片拖到标签上即可收藏，收藏的内容永不过期，<kbd>Ctrl</kbd>+<kbd>←</kbd> / <kbd>→</kbd> 切换。

点顶栏的 ✎ **新建文本**，可以把地址、签名、回复模板等常用文字直接写进 Pinboard（在剪贴板页新建会放进“常用”），以后打开面板一键填充。里面的文本还可以当作**片段模板**：粘贴时会自动展开 `{date}`、`{time}`、`{clipboard}` 等占位符。

经常用的某一条可以右键 **置顶**（<kbd>Ctrl</kbd>+<kbd>T</kbd>），它会一直排在最前面，也不会被自动清理。

### 搜得到，筛得准

<p align="center"><img src="docs/images/filter.webp" width="720" alt="筛选" /></p>

面板打开后直接打字就开始搜索，中文、英文都支持子串匹配，图片里的文字也能搜到。还可以按类型、来源应用、日期、Pinboard 筛选，或者直接在搜索框里输入 `type:图片`、`app:chrome`、`date:7d`。

### Paste Stack：连续复制，按顺序粘贴

<table>
<tr>
<td>

填表、搬运资料时最好用：按 <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>C</kbd> 打开 Paste Stack，先依次复制好几项，再到目标位置连按 <kbd>Ctrl</kbd>+<kbd>V</kbd>，每按一次就粘出下一项。

顺序可以切换，单项可以移除，全部粘完后自动清空。

</td>
<td width="42%"><img src="docs/images/paste-stack.webp" alt="Paste Stack" /></td>
</tr>
</table>

### 截图：框选、标注，复制或保存

按 <kbd>F1</kbd>（可在设置中修改）冻结屏幕，然后：

- **选区**：鼠标下的窗口和控件自动高亮，单击即可选中，滚轮或 <kbd>Tab</kbd> 切换层级；也可以直接拖动框选。放大镜显示坐标和颜色，<kbd>C</kbd> 复制颜色，<kbd>Shift</kbd> 切换 HEX / RGB / HSL。
- **微调**：方向键移动 1 像素，<kbd>Ctrl</kbd> / <kbd>Shift</kbd>+方向键扩大 / 缩小；<kbd>Ctrl</kbd>+<kbd>A</kbd> 选整个屏幕，<kbd>R</kbd> 重用上次的区域。支持多显示器和不同缩放比例。
- **标注**：矩形、椭圆、箭头、直线、画笔、荧光笔、文字（支持中文输入法）、序号、马赛克、模糊；画好的标注可以再选中、移动、改样式或删除，随时撤销 / 重做。
- **输出**：<kbd>Enter</kbd> 或双击复制，<kbd>Ctrl</kbd>+<kbd>S</kbd> 另存为，<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>S</kbd> 快速保存为 PNG 或 JPG。截图会进入 ClipNest 历史，图中的文字也能搜到。
- **自动打码**：一键识别截图里的邮箱、手机号、身份证号、银行卡号和密钥，并盖上马赛克。
- **滚动截图**：选区后点“滚动截图”，ClipNest 自动滚动并拼接长图（会识别固定的页眉页脚），也可以手动滚动；完成后自动复制并贴到屏幕上。
- **录制 GIF**：选区后点“录制 GIF”，<kbd>Enter</kbd> 停止，GIF 保存到截图文件夹并复制到剪贴板。
- **延时截图、水印**：托盘菜单或快捷键可以倒计时 3 / 5 / 10 秒后再截图；设置里可以给截图加文字水印（每次都加，或在工具栏里按需开关）。
- **顺手的细节**：按住 <kbd>Shift</kbd> 框选为正方形、拖角时保持比例；画好的标注随时拖动和拉伸；滚轮调整粗细和字号；鼠标中键直接贴图。

### 贴图：把任何内容钉在屏幕上

- 截图时按 <kbd>Ctrl</kbd>+<kbd>T</kbd> 把截图原位钉在屏幕最上层；<kbd>F3</kbd> 把剪贴板里的图片、文字或颜色贴出来（剪贴板为空时恢复最近关闭的贴图）；面板里任何历史卡片也能右键“贴到屏幕”。
- 拖动移动，滚轮缩放（<kbd>Alt</kbd> 精细调整），<kbd>Ctrl</kbd>+滚轮调透明度，中键恢复原样，<kbd>1</kbd>–<kbd>4</kbd> 旋转和翻转，双击或 <kbd>Esc</kbd> 关闭。还有缩略图模式和鼠标穿透（可设置快捷键）。
- 贴图上的文字可以直接拖选、<kbd>Ctrl</kbd>+<kbd>C</kbd> 复制（本机 OCR）；识别到二维码时可以直接打开。

### AI：问截图、原位翻译

在设置 → AI 里填上你自己的服务（DeepSeek、通义千问、Kimi、智谱、OpenAI、本机 Ollama 等任何兼容 OpenAI 接口的服务）后：

- **问 AI**：截图后点“问 AI”，或在贴图上右键，就能针对截图提问，比如“这个报错怎么解决”“总结要点”。不支持图片的模型会改为发送识别出的文字。
- **原位翻译**：把截图里的文字翻译后直接盖在原位置上，可以在原文和译文之间切换。
- API Key 用 Windows 加密保存；只有你主动使用 AI 功能时才会把截图发给你配置的服务，第一次使用前会先询问。

### 启动器：双击 Ctrl，搜一切

双击 <kbd>Ctrl</kbd>（或在设置里定一个快捷键）弹出启动器，直接打字：

- **应用**：开始菜单里的程序和商店应用，支持缩写和拼音（`vsc`、`wx`、`weixin` 都行），越常用排得越前。
- **文件**：装了 [Everything](https://www.voidtools.com/) 就用它全盘秒搜；没装就用 ClipNest 自己的索引（桌面、文档、下载，可加文件夹），也支持拼音。`f 报告`、`folder: src`、`pic: date:7d` 这样筛选。
- **剪贴板**：历史和 Pinboard 片段也在里面，回车直接粘贴回刚才的应用；`clip 关键字` 只搜剪贴板。
- **命令与计算**：`>` 列出命令（截图、贴图、锁屏、关机……），`=` 开头算数，`g 关键字` 用 Google 搜（关键字可自定义），`ai 问题` 直接问 AI。
- 选中结果按 <kbd>→</kbd> 有更多操作：打开所在位置、复制路径、复制文件、在此打开终端、以管理员运行……<kbd>Alt</kbd>+<kbd>Enter</kbd> 展开成大窗口，带过滤和预览。
- 还可以添加**自定义命令**，并给它设全局快捷键。注意：模板里的 `{query}` / `{clipboard}` 只会作为一个带引号的参数传给程序；如果把它们交给会把参数当代码执行的程序（powershell -c、wscript、mshta、wsl 等），文本就会被当作代码运行。

### 对话框跳转

在任何程序里弹出“打开 / 另存为”对话框时，下方会出现一条文件夹栏，列出资源管理器里开着的文件夹（以及最近复制过的文件所在的文件夹）。点一下或按 <kbd>Ctrl</kbd>+<kbd>G</kbd> 就跳过去，不用一层层点。对话框开着时双击 <kbd>Ctrl</kbd>，还能搜任意文件夹或文件直接用于这个对话框。

### 键盘党友好，深色模式

<p align="center"><img src="docs/images/hero-dark.webp" alt="深色模式与快速粘贴" /></p>

按住 <kbd>Ctrl</kbd> 会显示数字角标，<kbd>Ctrl</kbd>+<kbd>1</kbd>…<kbd>9</kbd> 直接粘贴对应的那一项。外观可以选浅色、深色或跟随系统，切换时立即生效。

- 可以在设置里开启 **<kbd>Win</kbd>+<kbd>V</kbd> 打开 ClipNest**，代替系统自带的剪贴板历史；关闭后 <kbd>Win</kbd>+<kbd>V</kbd> 恢复原样。
- 面板可以停靠在屏幕**底部、顶部、左侧或右侧**，从对应的边缘滑出；左右两侧时卡片竖向排列。
- 界面**字体**可以换成任意已安装的字体。

### 隐私优先

- 所有数据**只保存在本机**，没有账号，也不上传任何内容。只有在“关于”里点击**检查更新**时才会访问 GitHub。
- 自动跳过密码管理器标记为敏感的内容；私钥、API 令牌、JWT 等疑似密钥按内容识别，不会被记录。
- 可以排除指定应用、暂停记录、“忽略下一次复制”，也可以设置不记录图片。
- 截图、录屏、屏幕共享时自动隐藏 ClipNest 的窗口。

### 设置

<table>
<tr>
<td><img src="docs/images/settings-light.webp" alt="设置（浅色）" /></td>
<td><img src="docs/images/settings-dark.webp" alt="设置（深色）" /></td>
</tr>
</table>

中英双语界面，可设置快捷键、保留时长、开机启动，还能一键导出备份为 .zip 并从备份恢复。

### 快捷键

| 操作 | 按键 |
|---|---|
| 打开 / 关闭面板 | <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>V</kbd>（可在设置中修改），或开启后的 <kbd>Win</kbd>+<kbd>V</kbd> |
| Paste Stack | <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>C</kbd> |
| 启动器 | 双击 <kbd>Ctrl</kbd>（可在设置中改为快捷键） |
| 对话框跳转（仅当“打开 / 另存为”对话框在最前时） | <kbd>Ctrl</kbd>+<kbd>G</kbd> |
| 截图 | <kbd>F1</kbd>（可在设置中修改） |
| 贴图（剪贴板）/ 恢复关闭的贴图 | <kbd>F3</kbd> |
| 粘贴 / 以纯文本粘贴 | <kbd>Enter</kbd> / <kbd>Shift</kbd>+<kbd>Enter</kbd> |
| 快速粘贴第 N 项 | <kbd>Ctrl</kbd>+<kbd>1</kbd>…<kbd>9</kbd>（加 <kbd>Shift</kbd> 为纯文本） |
| 切换条目 / Pinboard | <kbd>←</kbd> <kbd>→</kbd> / <kbd>Ctrl</kbd>+<kbd>←</kbd> <kbd>→</kbd> |
| 预览 / 编辑 / 重命名 / 固定 | <kbd>Space</kbd> / <kbd>Ctrl</kbd>+<kbd>E</kbd> / <kbd>Ctrl</kbd>+<kbd>R</kbd> / <kbd>Ctrl</kbd>+<kbd>P</kbd> |
| 置顶 / 取消置顶 | <kbd>Ctrl</kbd>+<kbd>T</kbd> |
| 仅复制 / 删除（需确认，再按一次 <kbd>Delete</kbd>）/ 撤销删除 | <kbd>Ctrl</kbd>+<kbd>C</kbd> / <kbd>Delete</kbd> / <kbd>Ctrl</kbd>+<kbd>Z</kbd> |
| 关闭 | <kbd>Esc</kbd> |

### 下载安装

到 [Releases](../../releases/latest) 下载，三种格式任选（Intel / AMD 电脑选 `x64`，骁龙等 ARM 电脑选 `arm64`）：

| 文件 | 说明 |
|---|---|
| `ClipNest-Setup-win-x64.exe` | **推荐**。安装程序，无需管理员权限，自动创建开始菜单快捷方式，可在“设置 → 应用”中卸载 |
| `ClipNest-win-x64.msi` | MSI 安装包，适合批量部署 |
| `ClipNest-win-x64.zip` | 便携版，解压到任意文件夹后运行 `ClipNest.exe` |

安装后按 <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>V</kbd> 开始使用。需要 Windows 10 1809 或更高版本。发布包是自包含的 Native AOT 构建，不需要安装 .NET 或 Windows App Runtime。

> 遇到问题或有建议，欢迎在 [Issues](../../issues) 反馈。

### 从源码构建

需要 [.NET 10 SDK](https://dotnet.microsoft.com/download)。本地调试使用框架依赖模式，还需要安装 [Windows App Runtime 2.3](https://learn.microsoft.com/windows/apps/windows-app-sdk/downloads)。

```powershell
dotnet run --project tests/ClipNest.Core.Tests
dotnet run --project tests/ClipNest.Data.Tests
dotnet run --project tests/ClipNest.Platform.Tests
dotnet build src/ClipNest.App -c Release -p:Platform=x64
```

发布版（自包含 + Native AOT）由 CI 构建，见 [`.github/workflows/ci.yml`](.github/workflows/ci.yml)。

<details>
<summary>技术栈与开发调试</summary>

- **界面**：WinUI 3（Windows App SDK 2.3）、`x:Bind`、Native AOT。
- **存储**：Windows 自带的 SQLite（winsqlite3）+ FTS5 trigram 全文索引，没有任何原生依赖。
- **系统集成**：剪贴板监听、`SendInput` 粘贴、全局热键、托盘图标，全部直接调用 Win32 API。
- **图像与文字识别**：WIC 和 Windows.Media.Ocr，都在本机完成。

数据保存在 `%LocalAppData%\ClipNest\`。开发时可用的环境变量和参数：

- `CLIPNEST_DATA=<目录>`：使用其他数据目录。
- `CLIPNEST_SNAPSHOT=<目录>`：写入示例数据，把面板和设置窗口渲染成 PNG 后退出（CI 冒烟测试用）。
- `CLIPNEST_DEMO=1`：写入演示数据并铺上生成的壁纸，不记录真实剪贴板（README 截图用）。
- `ClipNest.exe --toggle`：切换面板显示，可以绑定到其他快捷工具。

</details>

### 致谢

功能设计参考了 [Ditto](https://github.com/sabrogden/Ditto)、[CopyQ](https://github.com/hluk/CopyQ)、[Maccy](https://github.com/p0deje/Maccy)、[EcoPaste](https://github.com/EcoPasteHub/EcoPaste)、[PasteBar](https://github.com/PasteBar/PasteBarApp) 和 [PowerToys](https://github.com/microsoft/PowerToys) 等优秀的开源项目。

### 许可证

[MIT](LICENSE)

---

## English

**Everything you copy, kept in one beautiful drawer.** ClipNest is a native Windows clipboard manager, with screenshots, pins and AI built in.

Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>V</kbd> and a translucent card panel slides up from the bottom of the screen. Pick an item with the arrow keys and press <kbd>Enter</kbd> to paste it straight back into the app you were using.

No runtime to install, just unzip and run. The download is about 28 MB, it idles at around 20 MB of memory, and it uses zero CPU while idle.

### Highlights

- **A card for every kind of content** — text (code in a monospace font), rich text, images, files (with real previews and icons), links (with page titles) and colors (with swatches). Headers take the color of the source app. <kbd>Space</kbd> opens a large preview.
- **Paste as…** — right-click to paste a transformed version, with a live preview of each option: case changes, camelCase / snake_case / kebab-case, whitespace cleanup, sorting and de-duplicating lines, JSON pretty / minify, URL and Base64 encode / decode, HEX / RGB / HSL colors, OCR text from images, and file paths.
- **Pinboards** — colored collections that never expire. Drag a card onto a tab to pin it, or write your own text (addresses, signatures, reply templates) with **New text**. Pinned text works as a snippet template: `{date}`, `{time}` and `{clipboard}` expand when pasted.
- **Pin to top** — <kbd>Ctrl</kbd>+<kbd>T</kbd> keeps an item at the front of the list, and it is never cleaned up.
- **Search and filters** — just start typing. Substring matching works for CJK too, and text inside images is searchable. Filter by type, source app, date or Pinboard, or type `type:image`, `app:chrome`, `date:7d`.
- **Screenshots** — <kbd>F1</kbd> freezes the screen. Click a highlighted window or control (the wheel or <kbd>Tab</kbd> changes the level) or drag a region; a magnifier shows coordinates and colors (<kbd>C</kbd> copies one). Nudge with the arrow keys, then annotate with rectangles, ellipses, arrows, lines, pen, highlighter, text (IME supported), step numbers, mosaic and blur — all editable, with undo. <kbd>Enter</kbd> copies, <kbd>Ctrl</kbd>+<kbd>S</kbd> saves, <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>S</kbd> quick-saves; screenshots land in the history and their text is searchable. Works across monitors with different scaling.
- **Auto-redact, scrolling screenshots, GIF** — one click finds emails, phone numbers, ID and card numbers and keys in a screenshot and covers them with mosaic. "Scrolling screenshot" scrolls the region and stitches a long image (sticky headers and footers are recognized). "Record GIF" records the region until you press <kbd>Enter</kbd>.
- **Delayed screenshots and watermarks** — a 3 / 5 / 10 s countdown from the tray or a shortcut, and an optional text watermark (always, or toggled from the capture toolbar). <kbd>Shift</kbd> draws square selections and keeps proportions on corners; annotations stay movable and resizable; the wheel sets stroke and font size; middle click pins.
- **Pins** — <kbd>Ctrl</kbd>+<kbd>T</kbd> while capturing pins the screenshot on top of everything; <kbd>F3</kbd> pins the clipboard (image, text or color) or brings back the last closed pin; any history card can be pinned too. Drag to move, wheel to zoom, <kbd>Ctrl</kbd>+wheel for opacity, <kbd>1</kbd>–<kbd>4</kbd> to rotate and flip, click-through and thumbnail modes. Text on a pin can be selected and copied (local OCR), and QR codes open directly.
- **AI with your own key** — set up any OpenAI-compatible service (DeepSeek, Qwen, Kimi, Zhipu, OpenAI, local Ollama…) in Settings → AI, then **ask AI** about a screenshot or **translate it in place** (the translation is drawn over the original text; switch back any time). Keys are stored encrypted by Windows, and nothing is sent until you use an AI feature and agree once.
- **Launcher** — double-tap <kbd>Ctrl</kbd> (or set a hotkey in Settings) and just type. **Apps**: Start menu programs and Store apps, with abbreviations and pinyin (`vsc`, `wx`, `weixin` all work); the ones you use most rank first. **Files**: instant whole-disk search through [Everything](https://www.voidtools.com/) if installed, otherwise ClipNest's own index (Desktop, Documents, Downloads, plus folders you add), pinyin included; filter with `f report`, `folder: src`, `pic: date:7d`. **Clipboard**: history and Pinboard clips are in there too, and <kbd>Enter</kbd> pastes straight back into the app you were in; `clip keyword` searches only the clipboard. **Commands and math**: `>` lists commands (screenshot, pin, lock, shut down…), `=` calculates, `g keyword` searches Google (keywords are customizable), `ai question` asks the AI. Press <kbd>→</kbd> on a result for more actions (open location, copy path, copy file, open terminal here, run as administrator…); <kbd>Alt</kbd>+<kbd>Enter</kbd> expands it into a large window with filters and a preview. You can also add **custom commands** and give them global hotkeys. Warning: `{query}` / `{clipboard}` are passed as a single quoted argument, so a template that hands them to a program that runs its arguments as code (powershell -c, wscript, mshta, wsl…) runs that text as code.
- **Dialog jump** — when an Open / Save dialog appears in any program, a folder bar below it lists the folders open in Explorer (and the folders of recently copied files). Click one or press <kbd>Ctrl</kbd>+<kbd>G</kbd> to jump there without clicking through levels. With a dialog open, double-tap <kbd>Ctrl</kbd> to search any folder or file and use it for that dialog.
- **Paste Stack** — <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>C</kbd>. Copy several things, then press <kbd>Ctrl</kbd>+<kbd>V</kbd> repeatedly to paste them in order.
- **Keyboard first** — hold <kbd>Ctrl</kbd> to see number badges, then <kbd>Ctrl</kbd>+<kbd>1</kbd>…<kbd>9</kbd> pastes one directly. Optionally take over <kbd>Win</kbd>+<kbd>V</kbd> from the Windows clipboard history.
- **Your layout** — dock the panel to the bottom, top, left or right edge (it slides in from there), pick any installed font, and choose a light, dark or system theme.
- **Private by design**:
  - Data never leaves your PC, and there is no account. GitHub is contacted only when you click **Check for updates**.
  - Content marked sensitive (password managers) and anything that looks like a key or token is skipped.
  - You can exclude apps, pause recording, or ignore the next copy.
  - ClipNest's windows are hidden from screenshots and screen sharing.
- **Backup** — export everything to a .zip and restore from it.
- **Bilingual UI** — English and Simplified Chinese.

See the screenshots above. The shortcut table in the Chinese section applies as-is.

### Install

Download from [Releases](../../releases/latest). Pick `x64` for Intel / AMD PCs or `arm64` for ARM PCs:

- `ClipNest-Setup-win-<arch>.exe` (recommended): a per-user installer that needs no admin rights and adds a Start menu shortcut.
- `ClipNest-win-<arch>.msi`: an MSI package for managed deployment.
- `ClipNest-win-<arch>.zip`: a portable build. Unzip it and run `ClipNest.exe`.

Requires Windows 10 1809 or later. Release builds are self-contained Native AOT, so no .NET or Windows App Runtime install is needed.

### Build

Requires the .NET 10 SDK. Local debug builds are framework-dependent and also need Windows App Runtime 2.3. See the commands in the Chinese section. Release builds are produced by CI.

### License

[MIT](LICENSE)
