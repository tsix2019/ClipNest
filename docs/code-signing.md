# 代码签名：免费方案

ClipNest 分两条发布渠道，签名方式不同，**两边都不用花钱**：

| 渠道 | 包格式 | 谁来签名 | 费用 |
|---|---|---|---|
| Microsoft Store | MSIX | Microsoft Store 上架时自动签名 | 免费（个人开发者账号也免费） |
| GitHub Releases | `.exe` 安装程序 / `.msi` / `.zip` | [SignPath Foundation](https://signpath.org) 为开源项目免费提供证书，通过 [SignPath.io](https://signpath.io) 在 CI 里签名 | 免费 |

商店版的打包和上架步骤见 [`docs/store/`](store/README.md)。下面只讲 GitHub Releases 的 SignPath 签名。

## 仓库里已经准备好的东西

- **CI 签名步骤**：[`.github/workflows/ci.yml`](../.github/workflows/ci.yml)。推送 `v*` 标签时：
  1. 构建出 `ClipNest.exe` 后提交给 SignPath 签名（配置 `app`），签好的 exe 再用来打 zip 和安装包；
  2. 安装包 `.exe` 和 `.msi` 再提交一次签名（配置 `installers`）；
  3. 每次签名都要你在 SignPath 网页上手动批准（SignPath 的硬性要求），CI 最多等 1 小时。
  - 在你配置好 SignPath 之前（没有 `SIGNPATH_ORGANIZATION_ID` 变量），这些步骤会自动跳过，CI 照常出未签名的包。
- **签名配置**：[`.signpath/artifact-configurations/app.xml`](../.signpath/artifact-configurations/app.xml) 和 [`installers.xml`](../.signpath/artifact-configurations/installers.xml)，到时候粘贴进 SignPath。只签我们自己的文件；Windows App SDK 的 DLL 已经有微软签名，不用重签。
- **代码签名政策页**：[`site/code-signing.html`](../site/code-signing.html)，官网首页、README 下载区和每个 Release 的说明里都放了链接和要求的致谢语：
  `Free code signing provided by SignPath.io, certificate by SignPath Foundation`
- **安装时显示隐私说明**：SignPath 要求会向外部发送数据的软件在安装时展示隐私政策，并提供关闭选项。Inno 安装程序现在会先显示 [`installer/privacy-zh.txt`](../installer/privacy-zh.txt) / [`privacy-en.txt`](../installer/privacy-en.txt)，并提供“开机启动”“获取链接标题”两个可取消的勾选项（只在全新安装时写入初始设置，不覆盖已有设置）。

## 你需要做的事（按顺序）

1. **先把官网发布出去**：合并本分支到 `main`，然后在仓库 **Settings → Pages → Source** 选 **GitHub Actions**。确认这几个页面能打开：
   - https://tsix2019.github.io/ClipNest/
   - https://tsix2019.github.io/ClipNest/privacy.html
   - https://tsix2019.github.io/ClipNest/code-signing.html
2. **GitHub 开启两步验证（2FA）**：SignPath 要求所有成员在 GitHub 和 SignPath 上都开启多重验证。
3. **申请**：到 https://signpath.org/apply 填写申请。准备好这些信息：
   - 项目：ClipNest，仓库 https://github.com/tsix2019/ClipNest，许可证 MIT（OSI 认可，没有商业双许可）
   - 官网和代码签名政策页链接（第 1 步）
   - 已有正式版本的下载页：https://github.com/tsix2019/ClipNest/releases
   - 构建系统：GitHub Actions
   - 说明项目里没有闭源组件（Windows App SDK 属于 Windows 系统组件，以微软签名的原样分发）
4. **审核通过后在 SignPath 里配置**：
   - 项目 slug：`ClipNest`，并关联 GitHub 仓库（Trusted Build System 选 GitHub.com）
   - Artifact configurations：新建 slug `app` 和 `installers`，内容分别粘贴上面两个 XML
   - Signing policy：slug `release-signing`，审批人（Approver）设为你自己
   - 创建一个 CI 用户并生成 API Token，赋予 `release-signing` 的提交（Submitter）权限
5. **把密钥填进 GitHub**（仓库 Settings → Secrets and variables → Actions）：
   - Secret：`SIGNPATH_API_TOKEN` = 上一步的 API Token
   - Variable：`SIGNPATH_ORGANIZATION_ID` = SignPath 组织 ID
6. **发版**：照常推送 `v1.x.y` 标签，SignPath 会发来审批请求：x64 和 arm64 各有程序、安装包两次，共 4 次，全部批准后，Release 里的文件就是签好的了。

## 注意

- SignPath 只给**由本仓库源码、在 CI 上构建**的文件签名，不能拿本地编译的文件去签。
- 签名证书解决的是“未知发布者”。SmartScreen 的信誉还要靠下载量慢慢积累，刚发布的新版本仍可能短暂提示，属于正常现象。
- 如果以后有其他人加入维护，需要把他们写进 [`site/code-signing.html`](../site/code-signing.html) 的团队角色里。
