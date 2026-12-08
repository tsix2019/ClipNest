# ClipNest 上架 Microsoft Store 操作清单（MSIX 路线）

> 适用范围：把 ClipNest 以 **MSIX** 形式提交到 Microsoft Store。GitHub Releases 继续发 Inno Setup / WiX / zip，与本文无关。
>
> 本目录其他文件：
> - [`listing-zh-CN.md`](listing-zh-CN.md) / [`listing-en-US.md`](listing-en-US.md)：商店页文案（逐字段可直接粘贴）
> - [`certification-notes.md`](certification-notes.md)：给认证测试员的英文说明（粘贴到 “Notes for certification”）
> - [`risks.md`](risks.md)：可能导致认证失败或在 MSIX 下失效的功能，以及每项的处理状态
> - [`../../packaging/`](../../packaging)：MSIX 清单、包内图标、打包脚本（见第 4 节）
>
> 资料核对日期：2026-12-08。所有尺寸、字数限制、政策编号都已对照下方列出的 Microsoft Learn 页面（Store Policies 当前为 **7.20 版**，2026-10-22 生效）。标注 “**需实测**” 的地方是文档没有明确写、需要你在真机上验证的。

---

## 0. 参考链接（本文的数据来源）

| 主题 | URL |
|---|---|
| Store 政策 7.20 | https://learn.microsoft.com/en-us/windows/apps/publish/store-policies |
| 注册开发者账号 | https://learn.microsoft.com/en-us/windows/apps/publish/partner-center/open-a-developer-account |
| 商店页字段与字数限制 | https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/add-and-edit-store-listing-info |
| 截图 / 商店图片尺寸 | https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/screenshots-and-images |
| 包内图标尺寸 | https://learn.microsoft.com/en-us/windows/apps/design/iconography/app-icon-construction |
| 包要求（版本号、签名、格式） | https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/app-package-requirements |
| 产品声明（含生成式 AI） | https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/product-declarations |
| 分类 | https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/categories-and-subcategories |
| 年龄分级（IARC） | https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/age-ratings |
| 认证备注 / 受限能力说明 | https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/manage-submission-options |
| 单项目 MSIX 打包 | https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/single-project-msix |
| 开机启动扩展 `windows.startupTask` | https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/desktop-to-uwp-extensions |
| `uap5:StartupTask` 架构 | https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-uap5-startuptask |
| 打包后文件 / 注册表虚拟化 | https://learn.microsoft.com/en-us/windows/msix/desktop/desktop-to-uwp-behind-the-scenes |
| 能力声明（runFullTrust 等） | https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/app-capability-declarations |
| WACK | https://learn.microsoft.com/en-us/windows/uwp/debug-test-perf/windows-app-certification-kit |

---

## 1. 注册个人开发者账号（免费）

- [ ] 打开 **https://storedeveloper.microsoft.com** → “Get started for free” → 选 **Individual developer**。
  - 文档原文：新流程下个人和公司账号都 “no registration fees”，并且**只能从这个入口进**，从 Partner Center、Visual Studio 等其他入口会进入旧流程（旧流程可能收费）。
- [ ] 用**个人 Microsoft 账户（MSA）** 登录（个人账号不支持工作/学校 Entra ID 账号）。
- [ ] 身份验证：政府签发的证件 + 自拍（建议用手机拍，光线充足、原件）。
- [ ] 确认资料 → “Go to Partner Center dashboard”。如果没直接跳到 Apps & Games，等约 5 分钟刷新，或直接打开 https://aka.ms/submitwindowsapp 。
- [ ] 在 Action Center → My Preferences 验证邮箱，否则收不到认证结果邮件。

> **账号类型提醒（政策 10.14 / 10.8.3）**：个人账号的产品**不能把 “API 密钥” 等金融类信息作为主要功能的前提**（10.8.3 明确把 “API secret keys” 列为 financial information）。ClipNest 的 AI 是可选功能，主要功能（剪贴板、截图、启动器）不需要任何密钥，所以个人账号可以；商店文案里必须把 AI 写成 “可选”（见 listing 文件）。个人账号以后**不能转成公司账号**。
>
> 发布者显示名（Publisher display name）会出现在商店页上。建议用你的 GitHub 名或真名，不要用像公司名的称呼（10.14：如果名字让人以为是企业，就需要公司账号）。“ClipNest contributors” 作为版权行没问题，但不要当发布者名。

## 2. 预留应用名

- [x] 已预留：`ClipNest` 已被他人占用，本产品为 **`ClipNest+`**（商店 ID `9P7LZ8NSX45F`）。另一个预留名 `ClipNest - Clipboard & Screenshot` 带描述性文字，不使用。
- [ ] 如果 `ClipNest` 已被占用：政策 10.1.1 要求名字唯一、**不得包含营销或描述性文字**。备选如 `ClipNest Clipboard` 有被判 “描述性关键词” 的风险，优先考虑独特的组合词。
- [ ] 预留后在 **Product management → Product identity** 记下这三个值（大小写、空格必须一字不差）：
  - `Package/Identity/Name`（类似 `12345YourName.ClipNest`）
  - `Package/Identity/Publisher`（类似 `CN=XXXXXXXX-XXXX-...`）
  - `Package/Properties/PublisherDisplayName`
- [ ] 如需中文名（例如 “ClipNest 剪贴板”），也在这里预留，商店页 zh-CN 语言可以选用。

## 3. 代码层面的改动（已完成，详见 `risks.md` 的 “状态” 列与 “处理记录”）

- [x] 同一份二进制：`AppEnvironment.IsPackaged`（`src/ClipNest.Platform/AppEnvironment.cs`，P/Invoke `GetCurrentPackageFullName`，返回 `APPMODEL_ERROR_NO_PACKAGE (15700)` 即未打包）决定所有 Store 差异。
- [x] AI 结果界面有 “反馈不当内容” 入口（政策 11.16）；设置 → AI 有 “撤回同意并清除密钥”（10.5.2）。
- [x] Store 版隐藏 “以管理员身份运行” 并跳过全部计划任务逻辑。
- [x] 开机启动：新装默认关，引导页由用户确认；Store 版用 `StartupTask`（`ClipNestStartup`），设置页显示 “已在任务管理器中禁用”。
- [x] Store 版隐藏 “检查更新” / Releases 链接。
- [x] Store 版数据放在 `ApplicationData.Current.LocalFolder`，首次运行可从 GitHub 版目录导入；检测到 GitHub 版的 Run 启动项时提示一次。
- [x] Store 版自重启用 `AppInstance.Restart`。

## 4. MSIX 打包（`packaging/`）

不走单项目 MSIX（`WindowsPackageType` 仍为 `None`）：CI 先照常 `dotnet publish`（Native AOT），再把发布目录**原样**排成包目录并用 SDK 的 `makepri` / `makeappx` 打包。这样 GitHub 版和 Store 版是同一批二进制。

### 4.1 文件

| 文件 | 作用 |
|---|---|
| [`packaging/Package.appxmanifest`](../../packaging/Package.appxmanifest) | 清单：`runFullTrust`、`windows.startupTask`（`ClipNestStartup`，`Enabled="false"`）、`windows.appExecutionAlias`（`clipnest.exe`）、MinVersion `10.0.17763.0`、语言 zh-CN / en-US。包标识已按 Partner Center 填好（见下） |
| [`packaging/Assets/*.png`](../../packaging/Assets) | 包内图标（4.3 表中的 100/200/400% 与 Square44x44 的 targetsize / unplated / lightunplated），已提交 |
| [`packaging/make-assets.py`](../../packaging/make-assets.py) | 由 `src/ClipNest.App/Assets/Logo.png` 生成上面的 PNG（超过 256 px 的尺寸改用 `tools/make-icon.py` 的矢量绘制，避免放大发糊）。改图标后运行 `python packaging/make-assets.py` 并提交 |
| [`packaging/make-msix.ps1`](../../packaging/make-msix.ps1) | 发布目录 → 包目录（去掉 `.pdb`，图标放 `Assets\Store`，写入 `AppxManifest.xml` 并填入 `Version`=`x.y.z.0` 与架构）→ `makepri` 生成合并后的 `resources.pri`（图标的缩放变体 + `ClipNest.pri` 及 WinUI 自带的 `.pri`）→ `makeappx pack` 输出未签名的 `ClipNest-<ver>-<arch>.msix` |

**包标识**（Partner Center → Product management → Product identity，已写入清单）：

| 字段 | 值 |
|---|---|
| 商店 ID | `9P7LZ8NSX45F`（https://apps.microsoft.com/detail/9P7LZ8NSX45F ，上架后可用） |
| `Identity/@Name` | `YongjunTang.ClipNest-ClipboardScreenshot` |
| `Identity/@Publisher` | `CN=C06D6BA6-CC11-48E5-A8C7-4DFC01556EB5` |
| `PublisherDisplayName` | `Yongjun Tang` |
| `DisplayName` | `ClipNest+`（必须是已预留名称之一） |

`Identity/@Name` 是第一次预留名称时生成的，之后改显示名也不会变。如需覆盖，`make-msix.ps1` 仍接受 `-IdentityName/-Publisher/-PublisherDisplayName`，CI 读取仓库变量 `STORE_IDENTITY_NAME`、`STORE_PUBLISHER`、`STORE_PUBLISHER_DISPLAY_NAME`（未设置时用清单里的值）。

清单要点（与文档核对过）：

- 启动任务和执行别名的写法取自 *desktop-to-uwp-extensions* 与 `StartupTask` 类文档：桌面应用用 `desktop:` 命名空间；“If RequestEnableAsync is called from a packaged desktop app, no user-consent dialog is shown”，所以只在用户在引导页/设置里同意后才调用；用户在任务管理器禁用后，应用无法用代码重新启用。
- **不要**声明 `allowElevation`、`unvirtualizedResources`。
- Version 第四段必须为 0，由脚本从 `Directory.Build.props` 的 `<Version>` 生成。
- XML 注释里不能出现两个连字符（`--`），否则 PowerShell 读取清单会失败。

### 4.3 包内图标（Visual Assets）

来源：*app-icon-construction* 页。“Manifest entry → 各缩放比例像素尺寸” 表：

| 清单字段 | 100% | 125% | 150% | 200% | 400% | 是否必需 |
|---|---|---|---|---|---|---|
| `Square44x44Logo`（应用列表/任务栏图标） | 44 | 55 | 66 | 88 | 176 | 必需 |
| `Square150x150Logo`（中磁贴） | 150 | 188 | 225 | 300 | 600 | 必需（文档：“at minimum the Medium tile assets at 100% are required to publish to the Microsoft Store”） |
| `StoreLogo`（包徽标） | 50 | 63 | 75 | 100 | 200 | 必需（文档：“These assets are required to publish to the Microsoft Store”） |
| `Wide310x150Logo` | 310×150 | 388×188 | 465×225 | 620×300 | 1240×600 | 可选（Win10 宽磁贴） |
| `Square71x71Logo`（小磁贴） | 71 | 89 | 107 | 142 | 284 | 可选 |
| `Square310x310Logo`（大磁贴） | 310 | 388 | 465 | 620 | 1240 | 可选 |
| `SplashScreen` | 620×300 | 775×375 | 930×450 | 1240×600 | 2480×1200 | 可选（桌面全信任应用基本用不到） |

`Square44x44Logo` 还需要 **target-size** 版本（文档标为 Required），三套主题各一份：

- `Square44x44Logo.targetsize-{16,20,24,30,32,36,40,48,60,64,72,80,96,256}.png`
- 深色主题：`Square44x44Logo.targetsize-{同上}_altform-unplated.png`
- 浅色主题：`Square44x44Logo.targetsize-{同上}_altform-lightunplated.png`

> 文档原文：不提供 `targetsize-*_altform-unplated`，图标会 “scale to a smaller size and will get an undesirable backplate” —— 任务栏和开始菜单上会出现难看的底板。
> 文档建议至少提供 100% / 200% / 400% 三档，其余缩放 Windows 会就近选择。

- [x] 已生成：`packaging/Assets/`（`packaging/make-assets.py`）。未提供 125%/150% 档和 SplashScreen（桌面全信任应用用不到），Windows 会就近选择。
- [ ] 跑一次 WACK，它会检查缺失/尺寸不对的图片（±1 px 容差）。

### 4.4 商店页图片（在 Partner Center 上传，不进包）

来源：*screenshots-and-images* 页。

| 图片 | 要求 | 是否必需 |
|---|---|---|
| **桌面截图** | PNG，**≥ 1366×768**，支持到 3840×2160，横竖都可，单张 ≤ 50 MB；桌面最多 **10 张**；每张可配 **≤ 200 字符**说明；建议至少 4 张（FAQ 建议 5–8 张） | 至少 1 张 |
| **1:1 App tile icon** | **300×300** PNG（上传后 Store 优先用它，而不是包里的图标） | 强烈建议 |
| 16:9 Super hero art | 1920×1080 或 3840×2160 PNG；**不能有文字，避免出现应用 UI**；重要内容放中间、避开下方 1/3 | 可选（被推荐位时会用） |
| 2:3 Poster art / 1:1 Box art | 文档写明 “This does not apply to apps”（只对游戏） | 不需要 |
| 预告片 | MP4/MOV，1920×1080，缩略图 1920×1080 PNG，标题 ≤ 255 字符 | 可选 |

截图规范（原文要点）：关键内容放在**上方 2/3**（下方 1/3 可能被文字覆盖）；**不要额外加 logo、图标或营销文字**；避免极亮/极暗或高对比条纹。多语言商店页需要**每种语言分别上传**截图和说明。

- [ ] `docs/images/*.webp` 中只有 `preview.webp`（1600×953）以及工作区新增的 `capture.webp`、`launcher.webp` 尺寸达标，其余 8 张都小于 1366×768（如 hero 图 1600×579 高度不够），而且都是 WebP，商店只收 PNG。建议**全部按 1920×1080 重新截**。截图计划见 `listing-zh-CN.md` 第 9 节。

### 4.5 本地打包

需要 Windows SDK（`makeappx.exe` / `makepri.exe` 在 `C:\Program Files (x86)\Windows Kits\10\bin\<版本>\x64\`）。

```powershell
dotnet publish src/ClipNest.App/ClipNest.App.csproj -c Release -r win-x64 -p:Platform=x64 `
  -p:WindowsAppSDKSelfContained=true -p:SelfContained=true -p:PublishAot=true -o publish/win-x64
./packaging/make-msix.ps1 -PublishDir publish/win-x64 -Arch x64 -OutDir dist/store
# arm64 同理（-r win-arm64 -p:Platform=ARM64，-Arch arm64），然后合成 bundle：
makeappx bundle /d dist/store /p dist/ClipNest-1.4.0.msixbundle /bv 1.4.0.0 /o
```

命令语法核对自 *Create an app package with the MakeAppx.exe tool*（`pack /d /p /o`、`bundle /d /p /bv`）与 *MakePri.exe configuration file*（`PRI` 索引器合并已有 `.pri`）。可以上传 `.msixbundle` 或每架构一个 `.msix`；文档建议 “App bundles should be generated whenever possible”。MakeAppx 不生成 `.msixupload`（不含 `.appxsym` 符号，Partner Center 的崩溃分析会缺符号，对 Native AOT 影响**需实测**）。

已在本机验证（2026-12-08，Windows SDK 10.0.26100）：ReadyToRun 发布（本机 AOT 链接环境不可用，CI 用 AOT）→ `make-msix.ps1` 生成 `ClipNest-1.4.0-x64.msix`（约 40 MB，makeappx 清单校验通过）→ `makeappx bundle` 成功；`makepri dump` 确认 `resources.pri` 含图标各变体及 `App.xbf` 等 XAML 资源。**未安装、未运行**该包（需要签名 + 开发者模式），也未跑 WACK。

## 5. CI 中构建（`.github/workflows/ci.yml`，已加）

- `publish` job（`win-x64` / `win-arm64`）在 AOT 发布和安装包之后多一步 **Store package (.msix)**：运行 `packaging/make-msix.ps1`，上传 artifact `msix-win-x64` / `msix-win-arm64`。
- `store-bundle` job：下载两个 `.msix`，`makeappx bundle` 合成 `ClipNest-<ver>.msixbundle`，与两个 `.msix` 一起上传为 artifact **`ClipNest-store`**。每次推送 / PR / tag 都会生成，不附加到 GitHub Release。
- **不签名**：文档原文 “The Microsoft Store will automatically re-sign your MSIX/AppX packages with a Microsoft certificate”。SignPath 只用于 GitHub 版的 exe / 安装包。
- 提交时下载 `ClipNest-store` artifact，在 Partner Center → Packages 上传 `.msixbundle`。
- 可选（以后）：用 Microsoft Store Developer CLI（`msstore`）或 Submission API 自动提交。
- CI 不安装、不运行 MSIX（安装未签名包需要开发者模式 + 自签名证书），请按第 6 节在真机上测试。

## 6. 用 WACK 自测

- [ ] 安装 Windows SDK（自带 Windows App Certification Kit），打开“开发者模式”。
- [ ] 管理员命令行，进入 `C:\Program Files (x86)\Windows Kits\10\App Certification Kit\`：

```bat
appcert.exe reset
appcert.exe test -appxpackagepath D:\path\ClipNest_1.4.0.0.msixbundle -reportoutputpath D:\path\wack-report.xml
```

- [ ] 文档提示：WACK 必须在**活动用户会话**中运行（不能在 Session 0 / 服务里直接跑）；性能阈值以低配电脑为准。
- [ ] 真机安装测试清单（MSIX 版本特有）：
  - [ ] 首次启动出现引导页；点 X 关闭后**没有**开启开机启动；勾选后点 “开始使用” 才开启。
  - [ ] 设置里开机启动开关 ↔ 任务管理器 “启动” 页状态一致；在任务管理器禁用后，设置页显示为已被用户禁用。
  - [ ] 重启电脑后静默启动（不弹面板）。
  - [ ] 数据目录应为 `%LocalAppData%\Packages\<PFN>\LocalState`（设置 → 关于 → 数据文件夹），卸载后被清掉；装有 GitHub 版数据时首次启动弹出导入确认，导入后旧目录不变（见 `risks.md` R6）。
  - [ ] 装有 GitHub 版（有 HKCU Run 项）时只提示一次建议卸载（R18）。
  - [ ] AI 回答、AI 翻译贴图菜单、启动器 AI 回答、设置 → AI 页都有 “反馈不当内容”；“撤回同意并清除密钥” 可用。
  - [ ] 命令行 `clipnest --toggle`（执行别名）可用。
  - [ ] “重启 ClipNest”、“导入备份后重启”能正常拉起。
  - [ ] 启动器打开的程序、`dopusrt.exe`、`schtasks.exe` 等子进程是否处在包的虚拟化环境里（见 `risks.md` R13）。
  - [ ] Win+V 接管、双击 Ctrl、Paste Stack、截图、贴图、文件对话框跳转、Everything 搜索全部可用。
  - [ ] 没有 “以管理员身份运行”、“检查更新” 的入口。
  - [ ] 卸载后开始菜单、启动项全部消失。

## 7. 填写提交（Partner Center → 你的应用 → Start submission）

### 7.1 Pricing and availability
- [ ] Markets：全部市场（或先选中国、美国等）。
- [ ] Visibility：Public。可以先选 “Don't publish until I select Publish now” 便于检查。
- [ ] Pricing：**Free**；无试用。

### 7.2 Properties
- [ ] Category：**Productivity**（无子类）。Secondary category：**Utilities + tools**（分类表原文：Productivity = “help user to complete a particular task more efficiently”；Utilities + tools = “solving problems or completing specific tasks”）。
- [ ] Privacy policy：“Does this product access, collect, or transmit personal information?” → **Yes**（剪贴板内容本身就可能是个人信息，而且政策 10.5.1 写明 “Win32 products” 一律要有隐私政策）。URL：`https://tsix2019.github.io/ClipNest/privacy.html`
- [ ] Website：`https://tsix2019.github.io/ClipNest/`
- [ ] Support contact info：`https://github.com/tsix2019/ClipNest/issues`
- [ ] Display mode：不勾。
- [ ] **Product declarations**：
  - [x] **This product incorporates generative AI features** —— 勾选（文档：通过云服务/API 或第三方 AI 平台访问模型的也必须勾）。同时满足政策 11.16 的 “Note the use of live generative AI in Partner Center”。
  - [ ] This product allows users to make purchases, but does not use the Microsoft Store commerce system —— **不勾**（应用内没有任何购买；赞助只在官网，应用里没有入口，已用 grep 确认）。
  - [ ] This product has been tested to meet accessibility guidelines —— 除非真的用 Narrator / 高对比度 / Accessibility Insights 完整测过，否则**不勾**。
  - [x] Customers can install this product to alternate drives or removable storage —— 默认勾，保留。
  - [ ] Windows can include this product's data in automatic backups to OneDrive —— **建议取消勾选**。隐私政策写的是 “只保存在你的电脑上”，让 Windows 自动把剪贴板历史备份到 OneDrive 与此矛盾。
  - [ ] This product supports pen and ink input —— 不勾（标注是鼠标绘制，不是 Windows Ink）。
- [ ] System requirements：Minimum —— Keyboard、Mouse 勾为 “Required”（核心操作都依赖全局快捷键）。Touch 不要求。

### 7.3 Age ratings（IARC 问卷，建议答案）

问卷第一题选应用类型，之后的问题随选择变化，下面是按 ClipNest 实际情况给出的**建议**，以问卷当时的实际问题为准，如实作答（政策 11.11.1）：

| 问题方向 | 建议答案 | 理由 |
|---|---|---|
| 应用类别 | 非游戏 → 工具/效率类（Utility / Productivity / Other app） | |
| 暴力、恐怖、性、裸露、脏话、毒品/酒精/烟草、赌博 | 全部 **否** | 应用本身不含此类内容 |
| 用户之间能否交流或分享内容（聊天、UGC） | **否** | 没有任何用户间通信；数据只在本机 |
| 是否与第三方共享用户个人信息 | **否**（如问卷单独问 “用户主动发送内容到其自选服务” 再如实说明） | AI 内容只在用户自行配置并同意后发往用户自己选的服务，开发者不接收 |
| 是否分享用户位置 | **否** | |
| 数字购买 / 应用内购买 | **否** | |
| 是否提供不受限制的网络访问（浏览器、搜索） | **否** | 应用不内嵌浏览器；“网页搜索”只是用系统默认浏览器打开链接 |
| 如问卷有 “生成式 AI / 动态生成内容” 相关问题 | **是**，并说明：可选功能，需用户自带 API Key，内容来自用户选择的第三方模型 | 与 11.16 声明保持一致 |

预期结果大概率是最低档（如 PEGI 3 / ESRB Everyone / IARC 3+），但不要为了结果改答案。

### 7.4 Packages
- [ ] 上传 `.msixbundle`（或两个架构的 `.msix`）。Partner Center 会校验 Identity 与预留信息是否一致。
- [ ] Device families：只勾 **Windows 10/11 Desktop**。

### 7.5 Store listings
- [ ] 添加两种语言：**中文(中国) zh-CN** 和 **English (United States) en-US**（与包内 `<Resource>` 一致，政策 10.7 要求声明的语言都要有本地化描述）。
- [ ] 逐字段从 `listing-zh-CN.md` / `listing-en-US.md` 复制。**描述字段不要放 URL**（listing 文档 FAQ：“Do not include HTML, code snippets, or URLs in the description field”）。
- [ ] “What's new in this version”：**首次提交留空**（文档原文：“If this is the first time you're submitting your app, leave this field blank”）。listing 文件里准备的是第一次更新时用的文本。
- [ ] 上传截图（每种语言各传一遍）+ 300×300 tile icon。

### 7.6 Submission options
- [ ] **Notes for certification**：粘贴 `certification-notes.md` 的英文正文，填上日期。
- [ ] **Restricted capabilities**：会要求解释 `runFullTrust`，可填：

> ClipNest is a Win32 desktop app (WinUI 3 / Windows App SDK) that runs at medium integrity. runFullTrust is required for any full-trust packaged desktop app. It is used to monitor the clipboard (AddClipboardFormatListener), register global hotkeys, paste into the previously active app (SendInput), capture the screen for screenshots, and show a tray icon. No elevation is requested and no drivers or services are installed.

- [ ] Publishing hold：建议选 “Don't publish this submission until I select Publish now”，过审后自己点发布。

### 7.7 提交
- [ ] Submit to the Store。认证通常几个小时到几天；结果在邮件和 Partner Center 里。
- [ ] 被拒时：报告会给出政策编号，对照 `risks.md` 修改后新建 submission；对结果有疑问可发邮件到 `reportapp@microsoft.com`（政策页 “Certification Appeal Process” 给出的地址）。

## 8. 上架之后

- [ ] README / 官网的 “Microsoft Store（即将上架）” 换成商店链接（Partner Center → Product identity 里有 Store link 和 `ms-windows-store://pdp/?productid=...`）。
- [ ] README FAQ 里 “在管理员窗口里粘贴不了 → 开启以管理员身份运行” 要注明 “仅 GitHub 安装版”。
- [ ] 从 GitHub 版迁移到 Store 版的用户：Store 版首次启动会提出复制旧数据，并在检测到旧版启动项时提示卸载旧版（否则旧版的 HKCU Run 启动项还会在开机时启动旧版）。README 里写明这一点。见 `risks.md` R6、R18。
- [ ] 每次更新：Version 第三段递增（第四段保持 0），填 “What's new”，如果改动影响 AI/联网/隐私，同步更新隐私政策（10.5.1 “must be kept up-to-date”）。
