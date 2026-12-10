<p align="center"><img src="src/ClipNest.App/Assets/Logo.png" width="96" alt="ClipNest" /></p>

<h1 align="center">ClipNest</h1>

<p align="center">
  <b>把你复制过的一切，都收进一个漂亮的抽屉里。</b><br/>
  Windows 剪贴板历史 · 截图贴图 · 启动器，一个小工具全搞定。
</p>

<p align="center">
  <a href="https://tsix2019.github.io/ClipNest/">官网</a> ·
  <a href="../../releases/latest">下载</a> ·
  <a href="https://tsix2019.github.io/ClipNest/privacy.html">隐私政策</a> ·
  <a href="README.en.md">English</a>
</p>

<p align="center">
  <a href="https://get.microsoft.com/installer/download/9p7lz8nsx45f?referrer=appbadge" target="_self"><img src="https://get.microsoft.com/images/zh-cn%20dark.svg" width="200" alt="从 Microsoft Store 获取" /></a>
</p>

<p align="center">
  <a href="../../releases/latest"><img src="https://img.shields.io/github/v/release/tsix2019/ClipNest?include_prereleases&label=%E4%B8%8B%E8%BD%BD&color=8B5CF6" alt="下载" /></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows" alt="Windows 10 | 11" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/%E5%BC%80%E6%BA%90-MIT-10B981" alt="MIT" /></a>
</p>

<p align="center"><img src="docs/images/hero-light.webp" alt="ClipNest 面板" /></p>

按下 <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>V</kbd>，卡片面板从屏幕底部滑出：最近复制的文字、图片、文件、链接、颜色一字排开。用方向键选中，按 <kbd>Enter</kbd>，内容就粘贴回你刚才所在的程序。

- **免费、开源、没有广告**，不用注册账号。
- **轻**：安装包约 28 MB，后台常驻约 20 MB 内存，空闲时不占 CPU。
- **数据只在你的电脑上**，不会上传给开发者。

---

## 它能帮你做什么

### 找回复制过的任何东西

<p align="center"><img src="docs/images/preview.webp" alt="卡片与预览" /></p>

每种内容都有自己的卡片：代码用等宽字体显示，颜色显示色块，图片显示缩略图，文件显示真实图标，链接显示网页标题。卡片顶部的颜色取自来源程序的图标，一眼就知道是从哪里复制的。按 <kbd>Space</kbd> 看大图预览。

面板打开后**直接打字就是搜索**，中文、英文都行，连图片里的文字也搜得到。也可以按类型、来源程序、日期筛选。

### 粘贴前先变个样

<table>
<tr>
<td width="52%"><img src="docs/images/paste-as.webp" alt="粘贴为" /></td>
<td>

右键卡片 → **粘贴为**，每一项都能先看到效果：

- 大小写转换、去空格、合并成一行、排序去重
- JSON 格式化、URL / Base64 编解码
- 颜色在 HEX / RGB / HSL 之间互转
- 从图片里提取文字再粘贴
- 文件只粘贴路径

</td>
</tr>
</table>

### 常用内容收藏起来

<p align="center"><img src="docs/images/pinboard.webp" alt="Pinboards" /></p>

建几个彩色收藏夹（Pinboard），把卡片拖进去就永久保存。地址、签名、回复模板也可以直接写进去，以后一键填入；`{date}`、`{time}` 这类占位符会在粘贴时自动换成当前日期和时间。

### 连续复制，按顺序粘贴

<table>
<tr>
<td>

填表、搬资料时特别好用：按 <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>C</kbd> 打开 Paste Stack，依次复制好几项，然后到目标位置连按 <kbd>Ctrl</kbd>+<kbd>V</kbd>，每按一次粘出下一项。

</td>
<td width="42%"><img src="docs/images/paste-stack.webp" alt="Paste Stack" /></td>
</tr>
</table>

### 截图、标注、贴在屏幕上

<p align="center"><img src="docs/images/capture.webp" alt="截图与标注" /></p>

按 <kbd>F1</kbd> 截图：鼠标移到窗口上自动高亮，单击就选中，也可以拖动框选。

- **标注**：矩形、箭头、画笔、文字、序号、马赛克、模糊，随时撤销。
- **一键打码**：自动找出截图里的手机号、邮箱、身份证号、银行卡号，盖上马赛克。
- **长截图**：自动滚动并拼接成一张长图。
- **录 GIF**：框选一块区域直接录成动图。
- **贴图**：<kbd>Ctrl</kbd>+<kbd>T</kbd> 把截图钉在屏幕最上层，对照着看资料很方便；<kbd>F3</kbd> 把剪贴板里的内容贴出来。贴图上的文字可以直接选中复制。

### 双击 Ctrl，搜一切

<p align="center"><img src="docs/images/launcher.webp" alt="启动器" /></p>

双击 <kbd>Ctrl</kbd> 弹出启动器，直接打字：

- 打开程序，支持拼音和缩写（`wx`、`weixin` 都能找到微信）。
- 搜索文件（装了 [Everything](https://www.voidtools.com/) 会更快）。
- 搜剪贴板历史，回车直接粘贴。
- `=` 开头当计算器用，`>` 开头执行锁屏、截图等命令。

### 打开 / 保存文件时少点几下

任何程序弹出“打开”或“另存为”对话框时，下方会出现一条文件夹栏，列出你在资源管理器里开着的文件夹。点一下就跳过去。

### AI 帮你看截图（可选）

如果你有 DeepSeek、通义千问、Kimi、OpenAI 或本机 Ollama 等服务的 API Key，可以在 **设置 → AI** 里填上，然后：

- 截图后点 **问 AI**，比如“这个报错怎么解决”。
- **原位翻译**：把截图里的文字翻译后直接盖在原来的位置。

原位翻译也可以不用 AI：在 **设置 → AI → 截图翻译** 里选择内置的微软翻译（Azure）、DeepL、Google Cloud Translation、百度翻译或腾讯云机器翻译，填上你自己申请的密钥（各服务都有免费额度，设置页有“获取密钥”链接和“测试”按钮）。这时只发送截图中识别出的文字，不发送图片。

不填就不会用到 AI，其他功能都不受影响。第一次使用前会先征求你的同意。

### 深色模式和键盘操作

<p align="center"><img src="docs/images/hero-dark.webp" alt="深色模式" /></p>

浅色、深色、跟随系统任选。按住 <kbd>Ctrl</kbd> 会显示数字，<kbd>Ctrl</kbd>+<kbd>1</kbd>…<kbd>9</kbd> 直接粘贴对应项。还可以让 <kbd>Win</kbd>+<kbd>V</kbd> 打开 ClipNest，替换系统自带的剪贴板历史。

---

## 下载安装

> 需要 Windows 10 1809 或更高版本，不用另外安装任何运行库。

**方式一：[Microsoft Store](https://apps.microsoft.com/detail/9p7lz8nsx45f)**（推荐，自动更新，没有 SmartScreen 提示）

<a href="https://get.microsoft.com/installer/download/9p7lz8nsx45f?referrer=appbadge" target="_self"><img src="https://get.microsoft.com/images/zh-cn%20dark.svg" width="200" alt="从 Microsoft Store 获取" /></a>

**方式二：从 [Releases](../../releases/latest) 下载**（Intel / AMD 电脑选 `x64`，骁龙等 ARM 电脑选 `arm64`）

| 文件 | 适合 |
|---|---|
| `ClipNest-Setup-win-x64.exe` | **大多数人选这个**。双击安装，不需要管理员权限 |
| `ClipNest-win-x64.zip` | 免安装版，解压后运行 `ClipNest.exe` |
| `ClipNest-win-x64.msi` | 公司 IT 批量部署 |

安装后按 <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>V</kbd> 开始使用。

> [代码签名政策](https://tsix2019.github.io/ClipNest/code-signing.html)：Free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org).

## 常用快捷键

| 操作 | 按键 |
|---|---|
| 打开剪贴板面板 | <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>V</kbd> |
| 截图 | <kbd>F1</kbd> |
| 把剪贴板贴到屏幕上 | <kbd>F3</kbd> |
| 启动器 | 双击 <kbd>Ctrl</kbd> |
| Paste Stack（连续粘贴） | <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>C</kbd> |
| 粘贴 / 以纯文本粘贴 | <kbd>Enter</kbd> / <kbd>Shift</kbd>+<kbd>Enter</kbd> |
| 直接粘贴第 N 项 | <kbd>Ctrl</kbd>+<kbd>1</kbd>…<kbd>9</kbd> |
| 预览 / 置顶 / 删除 | <kbd>Space</kbd> / <kbd>Ctrl</kbd>+<kbd>T</kbd> / <kbd>Delete</kbd> |

所有快捷键都可以在设置里修改。

## 隐私

- 剪贴板历史、截图、设置**只保存在你的电脑上**（`%LocalAppData%\ClipNest`），没有账号，没有统计和广告，也不会上传给开发者。
- 密码管理器标记为敏感的内容、看起来像密钥 / 令牌的文本会自动跳过，不会记录。可以排除指定程序，或随时暂停记录。
- ClipNest 只在这几种情况下联网：
  - **获取链接标题**：复制网址时访问该网页读取标题（可在 设置 → 通用 关闭）。
  - **AI 功能**：只在你配置并主动使用时，把截图或文字发给**你自己选择的服务**（原位翻译可改用你自己选的翻译服务，只发送识别出的文字）。
  - **检查更新**：只在你点击“检查更新”时访问 GitHub。

完整说明见 [隐私政策](https://tsix2019.github.io/ClipNest/privacy.html)。

## 常见问题

<details>
<summary><b>下载后 Windows 提示“已保护你的电脑”或杀毒软件报警？</b></summary>

新版本刚发布、下载的人还不多时，Windows SmartScreen 可能会提示。点 **更多信息 → 仍要运行** 即可。ClipNest 的代码完全开源，可以自行检查；从 Microsoft Store 安装不会有这个提示。

</details>

<details>
<summary><b>在“以管理员身份运行”的窗口里粘贴不了？</b></summary>

这是 Windows 的安全限制：普通程序不能向管理员窗口发送按键。可以在 设置 → 快捷键 开启“以管理员身份运行”。

</details>

<details>
<summary><b>想换回系统自带的 Win+V？</b></summary>

在 设置 → 快捷键 关掉“使用 Win+V 打开”，系统剪贴板历史立即恢复。

</details>

<details>
<summary><b>怎么备份或换电脑？</b></summary>

设置 → 关于 → 备份 → 导出（.zip），在新电脑上的同一位置恢复即可。

</details>

<details>
<summary><b>怎么彻底卸载？</b></summary>

在 Windows 设置 → 应用 中卸载 ClipNest。如果连历史数据也不要了，再删除 `%LocalAppData%\ClipNest` 文件夹。

</details>

## 反馈与支持

- 遇到问题或有想法：到 [Issues](../../issues) 告诉我。
- 觉得好用：给项目点个 ⭐，或者请作者喝杯咖啡，你的支持会让 ClipNest 持续更新。赞助完全自愿，不会解锁任何功能。

<table>
<tr>
<td align="center"><img src="site/images/sponsor-wechat.webp" width="200" alt="微信收款码" /><br/>微信</td>
<td align="center"><img src="site/images/sponsor-alipay.webp" width="200" alt="支付宝收款码" /><br/>支付宝</td>
</tr>
</table>

## 致谢与许可

功能设计参考了 [Ditto](https://github.com/sabrogden/Ditto)、[CopyQ](https://github.com/hluk/CopyQ)、[Maccy](https://github.com/p0deje/Maccy)、[EcoPaste](https://github.com/EcoPasteHub/EcoPaste)、[PasteBar](https://github.com/PasteBar/PasteBarApp) 和 [PowerToys](https://github.com/microsoft/PowerToys) 等优秀的开源项目。

ClipNest 使用 [MIT 许可证](LICENSE) 开源。想参与开发或自己编译，请看 [CONTRIBUTING.md](CONTRIBUTING.md)。
