# Windows 截图工具功能拆解：为 ClipNest 截图功能做准备

调研时间 2026-12。依据官网文档、更新日志、GitHub 源码与 release notes；第三方评测只作补充。标 **未核实** 的条目需实测确认。只借鉴功能思路，不拷贝代码和素材（见第 4 节）。

## 0. 调研对象与当前版本
- **PixPin**：闭源免费 + 会员，国产。最新正式版 3.6.7.0（2026-10-29），支持 Windows 10+ x64 和 macOS 10.15+。会员 ¥80/年（国际站 $29/年）；月付和终身价格官网未列出（**未核实**）。
- **Snipaste**：闭源。2.x 个人免费，商用需 PRO（$19.99 买断，3 台设备）。最新 2.11.3（2026-01-18）。2.x 起新功能只进 PRO，免费版只修 bug。
- **ShareX**：GPL-3.0，C#。最新 22.5.0（2026-11-26）。仓库里已有 `ShareX.Avalonia`，可能在做跨平台移植（**未核实**）。
- **Greenshot**：GPL-3.0，C#。稳定版 1.3.x（1.3 正式版 2025-07；最新补丁 1.3.323）。1.4 为持续构建的预发布版，最近一次 2026-12-06。
- **Flameshot**：GPL-3.0，C++/Qt6。最新 v15.0.0（2026-11-07）；v14（2026-06）改了多屏流程。
- **Windows Snipping Tool**：系统自带，闭源。2026-11 稳定版 11.2609.15（据 Wikipedia）。

## 1. 功能矩阵

图例：有 = 免费可用；会员/PRO = 付费功能；1.4β = Greenshot 1.4 预发布才有；— = 没有；? = **未核实**。

### 截图
| 功能 | PixPin | Snipaste | ShareX | Greenshot | Flameshot | Snipping Tool |
|---|---|---|---|---|---|---|
| 区域截图 | 有 | 有 | 有 | 有 | 有 | 有 |
| 自动识别窗口 | 有 | 有 | 有 | 有（Space 切窗口模式） | —（?） | 有（窗口模式） |
| 识别界面元素（按钮、段落等） | 有，滚轮切父/子层级 | 有；滚轮切层级为 PRO | 部分（只认 Win32 子窗口） | ? | — | —（Copilot+ 的 Perfect screenshot 用 AI 吸附内容） |
| 全屏 / 当前显示器 | 有（Ctrl+A，再按一次选全部屏幕） | 有（Ctrl+A） | 有 | 有 | 有（v14 起先选显示器） | 有 |
| 多区域 / 自由形状 / 折线 / 多窗口 | 有（3.5） | — | 多区域（22.3） | — | — | 自由形状 |
| 固定尺寸 / 输入尺寸 | 有（px/dp 可切） | 输入对话框免费；截图中输入为 PRO | 有（Custom region） | 1.4β（按 F） | 有（launcher） | — |
| 延时截图 | 有 | 有 | 有 | ? | 有 | 有 |
| 截图历史回放（, / .） | 有 | 有 | 历史窗口（不在遮罩里） | — | 有（Shift+Print 打开历史） | — |
| 重复上次区域 | 有（R） | 有（R） | 有 | 有（Shift+Print） | 有 | — |
| 长截图 / 滚动截图 | 有：自动滚动、横向、超长、跨屏；自动裁剪为会员 | — | 有 | — | — | — |
| 实时刷新 / 不冻结屏幕 | 有（F5，按住持续刷新） | PRO（F5） | ? | 1.4β（L 切冻结/实时） | — | ? |
| 圆角 / 阴影 / 边框 / 美化 | 有 | PRO | 有（Image beautifier） | 有（撕边、阴影等效果） | — | 有（边框） |
| HDR 校色 | ? | 有（2.11） | 有 | 1.4β（WGC，可存 JPEG XR） | ? | ? |

### 标注
| 功能 | PixPin | Snipaste | ShareX | Greenshot | Flameshot | Snipping Tool |
|---|---|---|---|---|---|---|
| 矩形 / 椭圆 / 线 / 箭头 / 画笔 / 文字 | 有 | 有 | 有 | 有 | 有 | 笔、荧光笔、形状；文字工具在 Insider |
| 马赛克 / 模糊 | 有 | 有 | 有 | 有 | 有（v13 起默认为“安全像素化”） | 部分（Quick redact 只遮邮箱和电话） |
| 序号 | 有，样式多 | PRO | 有（Step） | 有 | 有（滚轮调数字） | — |
| 放大镜标注 | 有 | PRO | 有 | 有（Highlight 里的 magnify） | — | — |
| 聚光灯 | 有 | — | 有 | — | — | — |
| 水印 | 有 | — | 有（Image watermark 工具） | — | — | — |
| 一键自动打码 | 有（3.1：同类内容一次打码） | — | — | 1.4β（OCR 找文字再打码） | — | Quick redact |
| 智能擦除（补背景） | 会员（AI） | — | 有 Smart Eraser，但不是 AI，是边缘匹配填色 | — | — | 系统 Click to Do 可转到 Photos 擦除 |
| 再次编辑已画标注 | 有（Ctrl+E） | PRO | 有 | 有 | ? | — |
| 调色板自定义 | 有 | PRO | 有 | 有 | 有（v15 可输 hex） | — |

### 贴图（Pin）
| 功能 | PixPin | Snipaste | ShareX | Greenshot | Flameshot | Snipping Tool |
|---|---|---|---|---|---|---|
| 截图直接贴到屏幕 | 有（Ctrl+T） | 有（Ctrl+T / 中键） | 有（15.0 起） | 1.4β Viewer（可置顶的小窗） | 有 | — |
| 把剪贴板内容贴图（文本 / HTML / 颜色 / 文件） | 有（Ctrl+2） | 有（F3） | 只能贴图片（?） | — | 只能贴图片（`--pin`） | — |
| 滚轮缩放 | 有（10% 一档；Alt+滚轮 1%） | 有 | 有 | — | 有 | — |
| Ctrl+滚轮调透明度 | 有（5% 一档） | 有 | 有 | — | 右键菜单 | — |
| 鼠标穿透 | 有（可设全局热键；附迷你工具栏） | 有（全局热键） | ? | — | — | — |
| 旋转 / 翻转 / 灰度 / 反色 | 有 | 旋转、翻转免费；灰度、反色为 PRO | ? | — | 旋转（v13） | — |
| 分组 / 多选 / 缩略图 / 隐藏其他 | 有 | 分组和固定尺寸缩略图免费；多选、Solo、自由缩略图为 PRO | — | — | — | — |
| 动图贴图（GIF / WebP） | 有（3.5） | 有（可调速、逐帧） | — | — | — | — |
| 窗口贴图（实时显示窗口内容） | 有（仅 Windows，2.3.8） | — | — | — | — | — |
| 贴图上文字可选中、可复制 | 有（3.0 起后台全局 OCR） | — | — | — | — | — |
| 关闭后恢复 | Ctrl+3 | 再按 F3 | — | — | — | — |
| 吸附对齐 | 多贴图自动对齐（3.2） | Shift 拖动时吸附 | — | — | — | — |

### OCR / 识别
| 功能 | PixPin | Snipaste | ShareX | Greenshot | Flameshot | Snipping Tool |
|---|---|---|---|---|---|---|
| 文字识别 | 免费，本地 | PRO；引擎可选系统 OCR、Tesseract（stdin/stdout 外挂）、腾讯、OCR.space | 免费；22.5 起换成本地 PaddleOCR | Windows OCR；1.4β 加 RapidOCR（约 35MB，按需下载）+ UI Automation 直接读文字 | — | 免费（Text actions / Text extractor） |
| 不截图、直接框选取字 | Win+右键拖动 | — | ? | 1.4β（T 键取文字） | — | 有（Text extractor，可自动复制后退出） |
| 表格识别 | 会员（云端，导出 Excel） | — | — | — | — | Copy as table |
| 公式识别（LaTeX / MathML / Typst） | 会员（云端） | — | — | — | — | — |
| 文档识别（Word / PDF / MD / LaTeX） | 会员 | — | — | — | — | — |
| 二维码 / 条码 | 二维码免费，工业条码为会员 | PRO | 有 | 有（ZXing） | — | ? |

### 翻译
| 功能 | PixPin | Snipaste | ShareX | Greenshot | Flameshot | Snipping Tool |
|---|---|---|---|---|---|---|
| 截图翻译（原文和译文对照） | 会员（AI 大模型，17 种语言，可改原文后重译） | — | — | — | — | — |
| 原位替换（在图上把原文换成译文） | 会员（旧模式“图片到图片”） | — | — | — | — | — |

### 录屏 / GIF
| 功能 | PixPin | Snipaste | ShareX | Greenshot | Flameshot | Snipping Tool |
|---|---|---|---|---|---|---|
| 区域录屏 | 有（MP4 / GIF / WebP，5–60 fps） | — | 有（FFmpeg；22.0 起有原生录制） | 1.4β（WGC 视频 + recipes） | — | 有（MP4，可选窗口模式） |
| 录系统声 + 麦克风 | 有 | — | 有 | 1.4β | — | ? |
| 显示键盘和鼠标 / 摄像头画中画 | 会员 | — | 有摄像头叠加（22.0） | 1.4β 可录摄像头 | — | — |
| 剪辑 / 变速 | 剪辑为会员；变速 0.2–2x | — | GIF 剪辑工具 | — | — | 有（Trim） |
| 导出 GIF | 有 | — | 有 | ? | — | 有（≤30 秒） |

### AI
| 功能 | PixPin | Snipaste | ShareX | Greenshot | Flameshot | Snipping Tool |
|---|---|---|---|---|---|---|
| LLM 翻译 | 会员 | — | — | — | — | — |
| 问 LLM “这张图是什么” | — | — | Analyze image（自带 Key） | — | — | Ask Copilot（2026 年已移除）；Visual search 走 Bing |
| AI 擦除 / 抠图 | 智能擦除（会员） | — | Background remover（是否 AI **未核实**） | — | — | 走 Click to Do → Photos / Paint |
| AI 智能裁剪 | 长截图自动裁剪（是否 AI **未核实**） | — | — | — | — | Perfect screenshot（仅 Copilot+） |

### 其他
| 功能 | PixPin | Snipaste | ShareX | Greenshot | Flameshot | Snipping Tool |
|---|---|---|---|---|---|---|
| 取色器（C 复制，Shift 切格式） | 有 | 有（PRO 多 HSV 等格式） | 有 | ? | 有（G） | 有（2025，HEX / RGB / HSL） |
| 热键忽略列表（指定程序里不响应） | 有（3.3） | PRO | ? | — | — | — |
| 不用热键截图 | 桌面悬浮球；全局鼠标手势（macOS 为会员） | PRO：Super-snip（按住 Win 拖动） | — | — | — | — |
| 热角 | — | PRO | — | — | — | — |
| 命令行 | ? | 有（PRO 更丰富） | 有 | 有（1.4 重写） | 有 | — |
| 上传图床 | — | — | 大量目标 | 插件（Jira、Confluence 等） | Imgur（v13 起默认关闭） | — |
| 配置云同步 | 会员 | — | — | — | — | — |

## 2. 各家交互细节

### PixPin
- **默认热键**：截图 Ctrl+1，贴图 Ctrl+2，恢复上一张关掉的贴图 Ctrl+3。F1 在截图中切换快捷键提示，不是截图热键。也可从托盘、桌面悬浮球或全局鼠标手势进入。
- **遮罩层**：
  - 进入后屏幕变暗。悬停时高亮窗口或元素，单击选中。
  - 滚轮上 = 选外层元素，滚轮下 = 回到内层。Tab 在“仅窗口”和“元素”之间切换。设置里可以关闭识别或调识别边距。
  - 选区上方信息栏显示位置和尺寸，数值可点击直接输入；单位可在 px 和 dp 之间切（dp = px ÷ 缩放比）。也可以锁定宽高比。
  - 按住 Alt 显示辅助线和放大镜。辅助线包括十字线、选区中线和边线，另有默认关闭的三分线。放大镜显示像素网格、坐标和色值。
  - 放大镜显示时：C 复制色值，Shift 切换颜色格式，Alt+C 复制坐标。按 P 切到坐标模式，显示相对坐标。
  - 移动和调整：
    - 方向键移动选区 1px；Shift+方向键收缩，Ctrl+方向键扩展。
    - WASD 把光标挪 1px。
    - 拖边时按住 Space 可平移选区；Shift 约束为正方形，Alt 从中心对称缩放。
    - 在选区上滚轮整体缩放。
  - 其他按键：
    - 截图历史：, / .；上一个 / 下一个区域：R / Shift+R。
    - 模式切换：Ctrl+Tab；显示或隐藏光标：反引号。
    - Q 开关二维码检测；Space 隐藏工具栏；F5 刷新（按住持续刷新）。
    - L 进长截图，G 进录屏。
  - 截图后的动作：
    - 双击 / Enter / Ctrl+C 复制；Ctrl+T 贴图；Ctrl+S 保存，Ctrl+Shift+S 快速保存；Ctrl+P 打印。
    - Shift+C OCR，Ctrl+Q 翻译，Shift+E 文档识别，Shift+Q 表格识别，Shift+F 公式识别。
    - 设置里可以开启“贴图同时复制”，以及自动粘贴到之前聚焦的输入框。
  - 工具栏左侧是标注，右侧是动作；按钮可排序，也可隐藏或收进“更多”。
- **标注热键**：Shift+数字。1 几何，2 折线，3 箭头，4 序号，5 画笔，6 荧光笔，7 马赛克，8 文字，9 橡皮，0 聚光灯；Shift+- 水印，Shift+= 放大镜，Shift+[ 自动马赛克。Ctrl+E 切换标注再编辑。
- **长截图**：
  - 先框选只包含滚动内容的区域，再按 L。侧边实时显示拼接预览，绿框标出当前视口在长图中的位置。
  - 按 A 自动滚动（只在鼠标位于选区内时滚动，速度随选区大小变化）；也可以手动慢慢滚。支持横向。
  - 裁剪：J 裁掉当前视口之前的部分，K 裁掉之后的部分。滚动方向反转时可自动裁剪（会员）。
  - 匹配失败时滚回绿框重新出现的位置即可继续，不用重来。
  - 超过 29000px 进入“超长模式”，只能保存（PNG 上限 200 万 px，JPG 上限 65000 px）。
  - 长截图工具栏不会被截进去（beta）。
- **贴图**：
  - 拖动移动，方向键移动 1px。滚轮缩放 10% 一档，Alt+滚轮 1% 一档；缩放锚点默认左上角。中键恢复原始大小。
  - Ctrl+滚轮调透明度（5% 一档），默认透明度可设 10–100%。
  - 单键操作：T 置顶开关（取消置顶后出现任务栏图标），L 锁定（锁定后防误拖、误关），R 缩略图模式（也可 Shift+双击），V 隐藏其他贴图，B 隐藏当前贴图，Tab 切到下一张。
  - 鼠标穿透：开启后默认变成 50% 半透明，悬停时显示迷你工具栏，可用它拖动或退出穿透；可设全局热键。
  - 图片贴图：1/2 旋转，3/4 翻转，5 灰度，6 反色，7/8 调亮度，] / [ 调透明度，0 重置；E 切换文字选择。
  - 动图贴图：Space 暂停，左右键逐帧，上下键调速。
  - 双击或 Esc 关闭；Ctrl+V 用剪贴板内容替换当前贴图；摇晃一张贴图会隐藏其他贴图。
- **录屏**：
  - 从截图工具栏按 G 两次进入。默认 24fps，延时 0–10 秒。
  - 键盘和鼠标特效是在回放窗口里叠加的，没有烧进原始画面，导出前还能改样式或关掉。
  - “快速录制”直接出 MP4，没有编辑步骤。程序意外退出后，下次启动可以恢复录制内容。

### Snipaste
- **默认热键**：F1 截图，F3 贴图，Shift+F3 隐藏或显示所有贴图。左键托盘图标截图，中键托盘图标贴图。
- **遮罩层**：
  - 自动识别窗口和元素，Tab 在两者之间切换；滚轮切层级为 PRO。
  - 放大镜需要时自动出现，否则按住 Alt 显示。放大镜可见时 C 复制颜色、Shift 切换格式；复制颜色后按 F3 可把它贴成色卡。
  - 移动和调整：
    - WASD 把光标挪 1px；按住左键再按 WASD 可以移动或缩放选区（官方推荐的用法）。
    - 方向键移动选区；Ctrl+方向键扩展，Shift+方向键收缩。
    - 拖边时按住 Space 平移选区。
  - 其他按键：
    - , / . 回放历史；只记录成功的截图，PRO 可以连取消的也记。R 回到上次区域。
    - 反引号或 ! 显示或隐藏光标；F5 刷新（PRO）。
  - 右键：重新选区；没在编辑时右键取消截图。另一个程序被激活时截图自动取消，可在设置里关闭。
  - 技巧：选中矩形、椭圆，或填充模式的马克笔、马赛克、模糊后，右键自动按下方 UI 元素的边界标注。
- **贴图**：
  - 可贴的内容：图片、颜色文本（RGB 三元组或 #hex）、纯文本 / HTML（渲染成图）、文件路径（是图片文件就直接贴图）。
  - 滚轮或 + / - 缩放，Ctrl+滚轮调透明度；中键恢复 100% 大小和 100% 不透明。
  - 1/2 旋转，3/4 翻转。Shift+双击进缩略图。
  - Esc 或双击关闭，关闭后再按 F3 可恢复；Shift+Esc 彻底销毁。
  - Shift 拖动时吸附到其他贴图或窗口边缘。鼠标穿透要设全局热键，作用于光标下的那张贴图。
  - PRO：裁剪、多选（Ctrl+点击）、Solo 模式、四种透明背景模式（透明 / 伪透明 / 深色棋盘 / 浅色棋盘）、从网页拖图片进来。
- **标注**：右键结束当前形状。滚轮、1/2 或 [ ] 调笔宽。Tab 在线和箭头之间切换。各形状按住 Shift 有约束版（正方形、正圆、45° 等）。

### ShareX
- **遮罩层（Region capture）**：
  - 左键拖动框选，默认松手即截图（Quick capture）。可直接单击识别到的窗口或控件。
  - 方向键移动光标 1px，Shift+方向键移动 10px。
  - Space 全屏截图，~ 截当前显示器，Ctrl+H 显示或隐藏工具栏，中键在框选和标注之间切换。
  - 标注单键：R 矩形，E 椭圆，A 箭头，T 文字，N 序号，B 模糊，P 像素化，W 智能擦除，S 聚光灯，M 放大，等等。
  - 放大镜、十字线、显示信息等都是任务设置里的开关（**未核实**具体默认值）。
- **贴图**：滚轮或 + / - 缩放，Ctrl+滚轮调透明度；有工具栏和选项窗口，19.0.1 起可设缩放步长。
- **截图后动作**：可配置的流水线（复制、保存、贴图、OCR、二维码、Analyze image、上传……），这是 ShareX 的核心设计。
- **捕获实现**：
  - 截图走 GDI `BitBlt`，可选 HDR 校色。
  - 窗口列表用 `EnumWindows`，控件识别用 `EnumChildWindows`（`WindowsRectangleList.IncludeChildWindows`），没有用 UI Automation。
  - 录屏 16.0 起支持 ddagrab（DXGI Desktop Duplication）；22.0 起有不依赖 FFmpeg 的原生录制（具体 API **未核实**）。
  - 22.5 新增“Display diagnostics”窗口，专门排查缩放和多屏问题。

### Greenshot
- **默认热键**：PrtSc 区域截图，Alt+PrtSc 当前窗口，Ctrl+PrtSc 全屏，Shift+PrtSc 上次区域。
- **遮罩层**：
  - 方向键移动 1px，Ctrl+方向键移动 10px。Space 切到窗口模式，Enter 确认，Z 开关放大镜。
  - 1.4β 新增：
    - F 进入固定尺寸模式：区域跟随鼠标，可吸附窗口边；数字键选预设尺寸，S 输入尺寸，C 切换锚点角。
    - P 把预览移到光标旁。
    - L 在冻结画面和实时画面之间切换。
- **编辑器**：
  - 标注单键：R 矩形，E 椭圆，L 线，A 箭头，F 自由画，T 文字，H 高亮，O 打码，C 裁剪。
  - 1.3 起 0–9 和 + / - 用来调颜色、线宽等。
  - 1.4β 加了标签页、Emoji、Stamps、OCR 自动打码。
- **捕获实现（1.4β）**：
  - 截图先用 Windows.Graphics.Capture（逐显示器），失败才回退到 GDI；支持 HDR。
  - Windows 11 上不再优先用 `PrintWindow`。
  - OCR 和取文字先通过 UI Automation 读应用里的真实文字，只有读不到的部分（比如图片里的字）才跑 OCR。这一点很值得学。
- **GreenBoard（1.4β 实验功能）**：在实时屏幕上画画和指点（类似 ZoomIt）。工具栏不会出现在屏幕共享和录制里。

### Flameshot
- **按键**：
  - 标注单键：P 画笔，D 线，A 箭头，R 矩形，C 圆，M 马克笔，T 文字，B 像素化，G 取色。
  - 方向键移动选区 1px，Shift+方向键改尺寸。右键弹出颜色轮，滚轮调粗细，Space 打开侧栏。
  - Ctrl 拖动手柄锁定比例，Shift 拖动对称缩放。
- **多屏（v14 起）**：先弹出选择截哪块屏幕，不再一张遮罩铺满所有屏幕；原因是混合 DPI 太难处理。可选“截当前显示器”跳过选择。
- **捕获实现**：在 Windows 上用 Qt 的 `QScreen::grabWindow`（底层 GDI，**未核实**）。
- **贴图**：滚轮缩放，右键菜单调透明度和旋转。v15 起不再双击关闭，改成可配置的快捷键。
- **没有**窗口和元素自动识别、长截图、OCR、录屏。

### Windows Snipping Tool
- **入口**：Win+Shift+S 截图，Win+Shift+R 录屏（**未核实**），Win+Shift+T 是 PowerToys Text Extractor 的默认键。PrtSc 默认打开 Snipping Tool。
- **2025 年新增**（Insider 首发）：
  - Text extractor：工具栏按钮，可选“复制全部 / 去换行 / 自动复制后关闭”。
  - Perfect screenshot：仅 Copilot+；按住 Ctrl 框选时，AI 把选区贴合到内容边界。
  - 取色器：可滚轮放大。
  - GIF 导出：仅限 30 秒以内的录像。
  - 窗口模式录屏：录制区域自动贴合所选窗口。
- **Text actions**：把识别到的文字高亮出来；可 Copy all text、Copy as table、Quick redact（遮邮箱和电话）。
- **Quick Markup**（Insider，Ctrl+E）：笔、荧光笔、形状、emoji、Bing 视觉搜索。

## 3. AI 功能怎么做的
- **PixPin**：
  - AI 翻译：3.0（2026-03）接入大模型，是会员功能，号称能结合上下文翻得更自然。可在设置里切回旧的“图片到图片”模式。
  - 隐私政策写明：翻译、表格识别、公式识别会把**框选的图像和提取出的文本**上传给百度智能云、腾讯云、阿里云百炼。具体用哪个模型没有公开。
  - OCR：官网称本地识别、不上传；可按需下载语言包。
  - 3.0 加了“全局 OCR 自动解析 + 划词”模块，所以贴图文字默认可选；弱机会卡，可在设置里关掉。
  - 智能擦除：会员功能，“抹掉文字或水印，自动补背景”。本地还是云端**未核实**，隐私政策没写。
  - 早期翻译走百度翻译 API（1.9.11）。
- **ShareX**：
  - Analyze image（19.0.1）：默认关闭，需手动开启，用户自带 API Key。支持 OpenAI、Gemini、OpenRouter 和 Custom；20.0.2 起支持 OpenAI Legacy 格式，可以接本地部署的模型。prompt 和输出形式**未核实**。
  - OCR 22.5 起换成本地 PaddleOCR（100+ 语言）。
  - Background remover（21.0）的实现**未核实**。
- **Snipaste**：没有 AI。OCR 可接系统 OCR、Tesseract（stdin/stdout 协议，社区借此外挂微信 OCR、PP-OCR）、腾讯云、OCR.space。
- **Greenshot**：没有 LLM。1.4β 的 RapidOCR（本地 ONNX，Apache-2.0）是按需下载的插件；OCR 自动打码，以及按文字大小调打码强度。
- **Flameshot**：没有 AI。
- **Windows Snipping Tool / Click to Do**：
  - Perfect screenshot：仅 Copilot+，本地模型。
  - Text actions：本地 OCR。
  - Visual search：把图片发给 Bing。
  - Ask Copilot：2026-05 官方宣布从 Snipping Tool 和 Photos 移除，作为“AI 更克制”调整的一部分。
  - Click to Do（Copilot+，Win+Q 或 Win+点击）：文字的摘要、改写、列表由 Phi Silica 在本地跑；图片转到 Photos 擦除、Paint 去背景，也能做图像描述。部分动作在欧洲经济区不可用。
- **Windows AI APIs**（Windows App SDK，本地运行）：
  - 可调用：TextRecognizer（OCR）、Image Description、Object Erase、Image Object Extractor（抠图）、Super Resolution、Phi Silica。
  - 硬件：几乎都只能在 NPU（Copilot+）上跑；Phi Silica 也支持部分 NVIDIA / AMD 显卡。
  - Phi Silica 将在 2026-12（Insider）到 2027-01（正式）之间被 Aion Instruct 替换。
  - Image Description 和 Phi Silica 在中国不可用。
- **其他工具（第三方评测，仅供参考）**：Snagit 2026 有 Smart Redact、Smart Move、AI Step Capture；CleanShot X 有 AI 模糊和 alt text；Shotbase 用本地 AI 给截图命名、打标签、做搜索。都**未核实**。
- **值得 ClipNest 做的 AI 功能**（按投入产出排序）：
  1. 本地 OCR，结果进剪贴板历史，可搜索。ClipNest 已经计划用 `Windows.Media.Ocr`。
  2. 贴图或截图上的文字可直接选中（PixPin 模式）。
  3. 截图翻译：自带 Key 调用 LLM，图文对照显示；原位替换可以放到后面再做。
  4. “问这张图”：自带 Key，OpenAI 兼容接口，允许接本地模型，参考 ShareX。
  5. 自动打码：OCR 找出邮箱、电话、Key 等再打码，参考 Greenshot 1.4 和 Snipping Tool Quick redact。
  6. 表格 OCR 输出 TSV / Markdown。
  7. Copilot+ 机器上可选用 Windows AI 的 Object Erase 和 Image Description。
  - 原则：默认关闭、必须手动开启；明确告知数据会上传到哪里；不用自己的服务器转发。

## 4. 许可与“不能抄”的边界
- **GPL-3.0（ShareX、Greenshot、Flameshot）**：ClipNest 是 MIT 许可，**不能复制、翻译或改写**它们的源码、XAML/WinForms 布局、图标和资源。只能借鉴公开的行为和思路。本文提到的源码文件名，只用来说明实现路线。
- **闭源（PixPin、Snipaste、Snipping Tool）**：不用它们的名称、商标、图标、配色、文案、截图素材，不逆向二进制。
  - 交互上的通用约定（F1/F3、, / . 历史、C 取色、Shift 切格式、WASD 微调、滚轮缩放 / Ctrl+滚轮透明度）属于功能思路，可以参考。但默认键位最好不要整套照搬，可配置即可。
  - 不要在 UI 里出现“贴图（Snipaste 风格）”这类字样。
- **许可兼容、可以直接用或参考代码的**（使用时保留版权声明）：
  - PowerToys（MIT）：Text Extractor、Color Picker、Screen Ruler、ZoomIt。
  - Text Grab（MIT）：PowerToys Text Extractor 就是基于它。
  - Umi-OCR（MIT）。
  - RapidOCR / PaddleOCR 及其模型（Apache-2.0）：要随附 NOTICE；模型各有许可，参考 Greenshot 附带的 `RapidOCR-MODEL_LICENSES.md`。
  - ZXing / ZXing.Net（Apache-2.0）。
  - 能否在 .NET Native AOT 下工作（ONNX Runtime、ZXing.Net）**未核实**，需要实测。
- **云 API**：各家服务条款各自约束（是否允许商用、能否缓存结果）。采用自带 Key 模式，账号和费用由用户自己负责。

## 5. 对 ClipNest 的初步启示
- **必做（PixPin / Snipaste 共同的核心体验）**：
  - 截图：带窗口和元素识别的区域截图。
  - 遮罩微调：放大镜、取色（C 复制 / Shift 切格式）、方向键和 WASD 像素级微调、截图历史回放、重复上次区域。
  - 截图后：Enter 或双击复制，Ctrl+T 贴图，Ctrl+S 保存。
  - 贴图：滚轮缩放、Ctrl+滚轮调透明度、鼠标穿透、旋转翻转、Esc 关闭后可恢复。
  - 从剪贴板贴图：这一点和剪贴板管理器天然契合，历史里任一条目都可以“钉到屏幕”。
- **第二梯队**：长截图（PixPin 的绿框定位和 J/K 裁剪值得学）、本地 OCR 并把文字写入历史、二维码、序号和聚光灯标注、录屏转 GIF。
- **Windows 实现要点**：
  | 需求 | 方案 |
  |---|---|
  | 抓屏 | Windows.Graphics.Capture 优先，GDI `BitBlt` 兜底（同 Greenshot 1.4）；HDR 需要单独处理 |
  | 多屏混合 DPI | 每块显示器一个遮罩窗口，或一张跨屏遮罩 + Per-Monitor V2 坐标换算；Flameshot 因为难做，改成了先选屏 |
  | 窗口识别 | `EnumWindows` + `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS)`，去掉阴影边距 |
  | 元素识别 | UI Automation `ElementFromPoint`，滚轮沿父/子层级切换（Win32 子窗口不够用，现代应用都是无窗口控件） |
  | 取文字 | 优先用 UIA 读真实文字，再用 OCR 补缺（Greenshot 1.4 思路） |
  | OCR | `Windows.Media.Ocr`（免费，有语言包限制）→ 可选 RapidOCR / PaddleOCR（ONNX）→ Copilot+ 可选 Windows AI TextRecognizer |
  | 贴图窗口 | 无边框置顶窗口；鼠标穿透用 `WS_EX_TRANSPARENT \| WS_EX_LAYERED` |
  | 工具栏 / 遮罩不进录屏 | `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` |
  | 热键 | Win+Shift+S、PrtSc 被系统占用，默认用 Ctrl+1 / F1 类键，并做成可配置；参考 PixPin / Snipaste 的“热键忽略列表” |

## 来源
- **PixPin**：
  - 官网 https://pixpin.cn/ （pixpinapp.com 会 301 跳转到这里）；会员页 https://pixpin.cn/pro/
  - 更新日志 https://pixpin.cn/changelog/summary/ ；3.0 更新说明 https://pixpin.cn/docs/official-log/3.0.8.0
  - 文档 https://pixpin.cn/docs/settings/built-in-shortcuts 、/docs/screenshot/basics 、/docs/screenshot/long-screenshot 、/docs/screenshot/screen-recording 、/docs/pin/basics 、/docs/recognition/text-recognition 、/docs/getting-started/membership
  - 隐私政策 https://pixpin.cn/docs/policy/privacy_zh_CN/
  - 价格补充：https://www.appinn.com/pixpin/ 、https://pixpin.com/zh-hans/pro/
- **Snipaste**：
  - 官网 https://www.snipaste.com/
  - 文档（docsify，原文在 https://docs.snipaste.com/wiki/*.md）：Getting-Started、Key-Bindings、PRO、Advanced-Tips、Changelog、Command-Line-Options
  - OCR 引擎补充：https://shansing.com/read/549/ 、https://github.com/xszx/wx_ocr_replace
- **ShareX**：
  - https://getsharex.com/ 、https://getsharex.com/changelog 、https://getsharex.com/docs/region-capture
  - 源码 https://github.com/ShareX/ShareX （`ShareX.ScreenCaptureLib/Screenshot.cs`、`Helpers/WindowsRectangleList.cs`、`ShareX.HelpersLib/Helpers/WindowsImageInterop.cs`）
- **Greenshot**：
  - https://getgreenshot.org/help/ 、https://getgreenshot.org/2025/07/14/final-release-greenshot-1-3/
  - 1.4 更新日志 https://github.com/greenshot/greenshot/blob/main/docs/changelogs/CHANGELOG-1.4.md 、GreenBoard 文档 https://github.com/greenshot/greenshot/blob/main/docs/vNext/greenboard.md
  - 源码 `src/Greenshot.Base/Capturing/ScreenCapture.cs`；发布页 https://github.com/greenshot/greenshot/releases
- **Flameshot**：
  - 快捷键 https://flameshot.org/docs/guide/key-bindings/
  - 发布页 https://github.com/flameshot-org/flameshot/releases （v13.0.0、v14.0.0、v15.0.0）
  - 源码 `src/utils/screengrabber.cpp`、`src/tools/pin/pinwidget.cpp`
- **Snipping Tool / Click to Do**：
  - Insider 博客：https://blogs.windows.com/windows-insider/2025/04/15/text-extractor-in-snipping-tool-begins-rolling-out-to-windows-insiders/ 、/2025/05/22/paint-snipping-tool-and-notepad-updates-with-new-features-begin-rolling-out-to-windows-insiders/ 、/2025/06/19/gif-export-in-snipping-tool-begins-rolling-out-to-windows-insiders/ 、/2026/05/01/windows-quality-update-progress-weve-made-since-march/
  - 第三方：https://www.xda-developers.com/extract-text-screenshots-snipping-tool-windows-11/ 、https://www.elevenforum.com/t/use-click-to-do-in-windows-11.35185/ 、https://en.wikipedia.org/wiki/Snipping_Tool
- **Windows AI APIs**：https://learn.microsoft.com/en-us/windows/ai/apis/
- **PowerToys Text Extractor**：https://learn.microsoft.com/en-us/windows/powertoys/text-extractor
- **其他 AI 截图工具（第三方，仅供参考）**：https://www.screensnap.pro/blog/screenshot-ai 、https://shotnix.com/guides/best-screenshot-app-for-mac
- **许可**：均通过 GitHub API `/repos/{owner}/{repo}/license` 核对（ShareX、Greenshot、Flameshot 为 GPL-3.0；PowerToys、Text-Grab、Umi-OCR 为 MIT；RapidOCR、PaddleOCR、ZXing、ZXing.Net 为 Apache-2.0）
