# 商店页文案：中文（中国）zh-CN

> 每个小节对应 Partner Center “Store listings → 中文(中国)” 的一个字段，代码块里的内容可以直接粘贴。
> 字数限制来源：https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/add-and-edit-store-listing-info
>
> 撰写原则：
> - **AI 必须写成可选功能**，并说明需要用户自己的 API Key（政策 10.8.3：个人账号不能把 API 密钥作为主要功能的前提）。
> - **必须在元数据中披露 “实时生成式 AI”**（政策 11.16）。描述正文里有专门一段。
> - 政策 10.2.4 的 “依赖披露”（必须写在描述开头）只适用于**主要功能**依赖外部软件/服务的情况。ClipNest 的主要功能不依赖任何外部服务，AI 和 Everything 都是可选增强，因此**不需要**在开头做依赖声明；只在相应段落说明即可。
> - 描述里**不放 URL**（Partner Center 文档明确不建议）；不提 “以管理员身份运行”、“检查更新”（Store 版会隐藏）。
> - 不使用其他产品的名称做搜索词（政策 10.1.3）。

---

## 1. 产品名称（Product name）

```
ClipNest+
```

（“ClipNest” 已被他人预留，本产品预留的是 “ClipNest+”，商店 ID 9P7LZ8NSX45F。另一个已预留的 “ClipNest - Clipboard & Screenshot” 含描述性文字，违反政策 10.1.1，不要使用。）

## 2. 简短描述（Short description）

上限 1000 字符，部分视图只显示前 **270** 字符。下面约 110 字：

```
按 Ctrl+Shift+V，复制过的文字、图片、文件、链接和颜色都在这里。ClipNest 把剪贴板历史、截图标注、贴图和启动器装进一个轻巧的小工具：数据只保存在你的电脑上，无需账号，没有广告。
```

## 3. 描述（Description）

上限 10,000 字符，纯文本。下面约 1,300 字：

```
ClipNest 是一款 Windows 剪贴板管理工具。按下 Ctrl+Shift+V，卡片面板从屏幕边缘滑出，最近复制的文字、图片、文件、链接、颜色一字排开。用方向键选中，按 Enter，内容就粘贴回你刚才所在的程序。

数据只在你的电脑上
剪贴板历史、截图和设置只保存在本机，不需要注册账号，没有广告，没有统计和遥测，不会上传给开发者。密码管理器标记为敏感的内容、看起来像密钥或令牌的文本会自动跳过。你可以排除指定程序、随时暂停记录。

找回复制过的任何东西
每种内容都有自己的卡片：代码用等宽字体，颜色显示色块，图片显示缩略图，文件显示真实图标，链接显示网页标题。打开面板直接打字就是搜索，中文、英文都行，连图片里的文字也能搜到（使用 Windows 自带的文字识别，在本机完成）。

粘贴前先变个样
右键卡片选择“粘贴为”：大小写转换、去空格、合并成一行、排序去重、JSON 格式化、URL 和 Base64 编解码、颜色格式互转、提取图片中的文字、只粘贴文件路径，每一项都能先预览效果。

收藏夹与连续粘贴
把常用内容拖进彩色收藏夹（Pinboard）永久保存，也可以直接写好地址、签名、回复模板，日期和时间占位符会在粘贴时自动填入。按 Ctrl+Shift+C 打开连续粘贴，依次复制几项，再连按 Ctrl+V 按顺序粘出来，填表搬资料特别省事。

截图、标注、贴图
按 F1 截图，鼠标移到窗口上自动高亮。矩形、箭头、画笔、文字、序号、马赛克、模糊随手标注；一键给手机号、邮箱、证件号、银行卡号打码；还支持长截图和录制 GIF。把截图或剪贴板内容（F3）钉在屏幕最上层，贴图上的文字可以直接选中复制。

双击 Ctrl，搜一切
双击 Ctrl 弹出启动器：打开程序（支持拼音和缩写）、搜索文件、搜索剪贴板历史、当计算器用，或执行锁屏等常用命令。如果电脑上装有 Everything，文件搜索会更快。

打开和保存文件时少点几下
任何程序弹出“打开”或“另存为”对话框时，旁边会出现一条文件夹栏，列出你在资源管理器里开着的文件夹，点一下就跳过去。可在设置中关闭。

可选的 AI 功能（实时生成式 AI）
ClipNest 包含可选的生成式 AI 功能：对截图提问、把截图中的文字原位翻译。这些功能默认关闭，ClipNest 本身不提供任何 AI 服务。只有当你在设置中填入你自己的 AI 服务地址和 API Key（支持 OpenAI 兼容接口，也支持本机运行的模型）并主动使用时，相关截图或文字才会发送到你选择的服务。第一次发送前会征求你的同意。AI 生成的内容由第三方模型实时生成，可能不准确；如发现不当内容，可在应用内一键反馈。不配置 AI，其他所有功能都完全可用。

更多
浅色、深色、跟随系统三种主题；Ctrl+1…9 直接粘贴对应项；可选用 Win+V 打开 ClipNest 代替系统剪贴板历史（默认关闭，随时可恢复）。所有快捷键都可以自定义。界面支持简体中文和英文。

ClipNest 是开源软件，使用 MIT 许可证。
```

> 校对提示：描述里写了 “可在应用内一键反馈”，前提是 `risks.md` R1 的 “举报 AI 内容” 入口已经做好。

## 4. 产品功能（Product features）

最多 20 条，每条 ≤ 200 字符，不要自己加项目符号：

```
剪贴板历史：文字、富文本、图片、文件、链接、颜色全部保存
Ctrl+Shift+V 打开卡片面板，Enter 直接粘贴回原程序
打开面板直接打字搜索，支持搜索图片中的文字
按类型、来源程序、日期筛选
粘贴为：大小写、去空格、排序去重、JSON 格式化、编解码、颜色转换
彩色收藏夹（Pinboard），支持日期时间占位符
连续粘贴（Paste Stack）：依次复制，按顺序粘贴
F1 截图，自动识别窗口，支持框选
标注工具：矩形、箭头、画笔、文字、序号、马赛克、模糊
一键为手机号、邮箱、证件号、银行卡号打码
长截图与 GIF 录制
把截图或剪贴板内容钉在屏幕最上层，贴图文字可选中复制
双击 Ctrl 启动器：程序（支持拼音）、文件、剪贴板、计算器、命令
打开/保存对话框快速跳转到已打开的文件夹
可选生成式 AI：截图问答与原位翻译（需自备 API Key）
自动跳过密码管理器标记的敏感内容和疑似密钥
数据只保存在本机，无需账号，无广告，无遥测
可选用 Win+V 打开，替代系统剪贴板历史
浅色 / 深色主题，所有快捷键可自定义
开源（MIT），支持简体中文和英文
```

## 5. 搜索词（Search terms）

政策 10.1.3：不超过 7 个，必须相关，**不得包含价格词（如 “免费”）**，不得使用他人产品名（如 Ditto、Snipaste、Everything、PowerToys）。

```
剪贴板
剪贴板历史
截图
贴图
启动器
复制粘贴
clipboard manager
```

## 6. 新版本内容（What's new in this version）

**首次提交请留空。** 以下供第一次更新时参考（≤ 1500 字符），按实际改动修改：

```
- 现已上架 Microsoft Store，通过商店自动更新。
- 开机启动改用 Windows 启动任务，可在任务管理器的“启动”页统一管理。
- AI 回答下方新增“反馈不当内容”入口。
- 修复若干问题，提升稳定性。
```

## 7. 版权和商标信息（Copyright and trademark info）

```
Copyright (c) 2026 ClipNest contributors
```

## 8. 附加许可条款（Additional license terms）

不填写时，适用微软标准应用许可条款。ClipNest 是 MIT 开源，建议填写 MIT 全文（英文原文是法律文本，中英文商店页都用原文）：

```
ClipNest is open-source software licensed under the MIT License.

MIT License

Copyright (c) 2026 ClipNest contributors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

Third-party components are listed in THIRD-PARTY-NOTICES.md in the source repository.
```

> 粘贴前请与仓库根目录 `LICENSE` 逐字核对（版权行以 `LICENSE` 为准）。

## 9. 截图计划

### 9.1 硬性要求（来源：screenshots-and-images 页）

- PNG，**≥ 1366×768**（建议统一 **1920×1080**，或 2560×1440 后不缩放），单张 ≤ 50 MB；桌面最多 10 张，至少 1 张，建议 5–8 张。
- 每张可配 ≤ 200 字符说明；**中文、英文商店页需要分别上传**。
- 关键内容放在**上方 2/3**（下方 1/3 可能被商店的文字覆盖）；**不要**在截图上加 logo、图标或营销文字；避免整张特别亮/特别暗。

### 9.2 现有图片能不能用

| 文件 | 尺寸 | 结论 |
|---|---|---|
| `docs/images/hero-light.webp` | 1600×579 | ❌ 高度不足，格式不符，需重拍 |
| `docs/images/hero-dark.webp` | 1600×579 | ❌ 同上 |
| `docs/images/preview.webp` | 1600×953 | ⚠️ 尺寸达标（≥1366×768），但需转成 PNG；它是裁切图、比例不是 16:9，建议按统一 1920×1080 重拍 |
| `docs/images/paste-as.webp` | 900×966 | ❌ 宽度不足，需重拍 |
| `docs/images/filter.webp` | 900×559 | ❌ 需重拍 |
| `docs/images/pinboard.webp` | 1000×382 | ❌ 需重拍 |
| `docs/images/paste-stack.webp` | 520×635 | ❌ 需重拍 |
| `docs/images/settings-light.webp` | 900×630 | ❌ 需重拍 |
| `docs/images/settings-dark.webp` | 900×630 | ❌ 需重拍 |

| `docs/images/capture.webp`（工作区中新增，未提交） | 1600×1000 | ⚠️ 尺寸达标，需转 PNG，比例 16:10 |
| `docs/images/launcher.webp`（工作区中新增，未提交） | 1600×980 | ⚠️ 尺寸达标，需转 PNG |

结论：只有 `preview` / `capture` / `launcher` 三张尺寸达标，但都是 WebP，商店只收 PNG。WebP 有损压缩后再转 PNG 画质一般，**建议全部按 1920×1080 重新截图**；时间紧可先把这三张从原始截图导出 PNG 应急使用。

### 9.3 拍摄准备

1. **关闭 “防止被截图”**：设置 → 隐私 → `HideFromCapture` 默认是开的，开着截出来的 ClipNest 窗口是空白/黑的。
2. 用干净的数据：可以用仓库自带的 `CLIPNEST_DATA=<临时目录>` 配合 `CLIPNEST_SNAPSHOT` 种子数据（`src/ClipNest.App/DevTools.cs`），避免截到个人信息。
3. 屏幕设为 1920×1080、100% 缩放（或 3840×2160、200%），用纯色/简洁壁纸。
4. **面板默认停靠在屏幕底部**，正好落在 “下方 1/3 可能被遮挡” 的区域。拍面板类截图时，建议在设置里把停靠边改到**顶部**，或让面板高度占屏幕中部。
5. 中文商店页用中文界面拍，英文商店页把语言切到 English 再拍一套。

### 9.4 截图顺序与说明文字（zh-CN）

| # | 画面 | 对应旧图 | 说明（≤ 200 字符） |
|---|---|---|---|
| 1 | 主面板（浅色），卡片里有代码、图片、颜色、链接、文件 | hero-light | 按 Ctrl+Shift+V，复制过的文字、图片、文件、链接和颜色一目了然 |
| 2 | 选中图片卡片按 Space 的大图预览 | preview | 每种内容都有专属卡片，按空格键查看大图预览 |
| 3 | 打字搜索 + 类型/来源/日期筛选 | filter | 打开面板直接打字搜索，连图片里的文字也能搜到 |
| 4 | 右键 “粘贴为” 菜单与预览 | paste-as | 粘贴前先变个样：大小写、格式化 JSON、编解码、颜色转换，所见即所得 |
| 5 | Pinboard 收藏夹 | pinboard | 把常用内容放进彩色收藏夹，模板中的日期时间自动填入 |
| 6 | 截图标注界面（箭头、序号、马赛克）+ 一个贴图 | capture | F1 截图，随手标注、一键打码，还能把截图钉在屏幕上 |
| 7 | 双击 Ctrl 启动器，输入拼音缩写找到程序 | launcher | 双击 Ctrl 搜一切：程序、文件、剪贴板历史和计算器 |
| 8 | 深色主题面板 | hero-dark | 浅色、深色或跟随系统，所有快捷键都可自定义 |
| 9（可选） | Paste Stack 窗口 | paste-stack | 连续复制，按顺序粘贴，填表搬资料更省事 |
| 10（可选） | 设置 → 隐私页（敏感内容跳过、排除程序） | settings-light | 数据只保存在本机，自动跳过密码和密钥，可排除指定程序 |

不建议拿 AI 界面当截图主图（避免让人以为 AI 是核心功能、需要付费服务）；如要展示，放在最后并在说明里写 “可选，需自备 API Key”。

### 9.5 其他商店图片

- **1:1 应用图标 300×300 PNG**（强烈建议）：用 `tools/make-icon.py` 的同一设计导出。
- **16:9 Super hero art 1920×1080**（可选）：**不能有文字、尽量不展示应用 UI**，可以用 logo 的三张卡片元素做抽象背景，主体放画面中央、避开下方 1/3。
