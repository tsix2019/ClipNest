# ClipNest 赞助方案（个人开发者）

> 调研日期：2026-12-08。费率、免费额度、支持地区和提现规则经常变，接入前请按文末链接再核对一遍。标 **【未核实】** 的条目是没能在官方页面上确认的，只来自第三方文章或经验。

## 0. 结论先看

| 场景 | 推荐组合 | 理由 |
| --- | --- | --- |
| 开发者在中国大陆 | **爱发电**（主）+ **微信赞赏码 / 支付宝收款码**（小额扫码）+ **Ko-fi（PayPal）**（给海外用户） | 国内用户全部能用微信/支付宝付；海外用户有卡/PayPal 就能付。GitHub Sponsors、Buy Me a Coffee 在大陆收不到钱 |
| 开发者不在大陆（或有香港/澳门身份与银行账户） | **GitHub Sponsors**（主，个人账户 0 平台费）+ **Ko-fi**（一次性打赏）+ **爱发电**（给国内用户） | GitHub Sponsors 对个人赞助不抽成；爱发电照顾只有微信/支付宝的国内用户 |

原则：**赞助完全自愿、不解锁任何功能、不弹窗催促**。这既是产品承诺，也是 Microsoft Store 政策 10.8.2 的前提（见第 3 节）。

---

## 1. 国内渠道

| 渠道 | 个人能否用 | 费用 | 实名/认证 | 提现 |
| --- | --- | --- | --- | --- |
| **爱发电** afdian.com | 可以，面向个人创作者 | 平台收 **6%**（1% 支付通道 + 5% 服务费），创作者拿 94%（官方 FAQ） | 平台的"认证"是确认你是本人：在任一社交平台发布爱发电主页链接再私信官方，认证后才能被搜索/上发现页。提现是否需要身份证实名 **【未核实】**（大概率需要） | 当月收入下月 1 号进入余额，之后可随时提现（官方 FAQ）。提现方式/最低额 **【未核实】**，第三方文章说可提到支付宝/微信 |
| **微信赞赏码** | 可以 | 收款免费；零钱提现到银行卡每人终身免费 1000 元，超出收 **0.1%** | 微信需实名、绑大陆银行卡，首次生成需身份验证 | 进微信零钱 |
| **微信 / 支付宝个人收款码** | 可以，但仅适合"偶发、小额、非经营" | 收款免费；提现规则同上（支付宝提现也有免费额度后 0.1%，**【未核实】** 具体额度） | 实名账户 | 进零钱/余额 |
| **面包多 / 面包多 Pay** | 曾支持个人 | 内容平台 5%+1%；面包多 Pay 2%+¥0.1 | 需实名 | 7 天后可提，自动到微信 |

要点与风险：

- **微信赞赏码**单笔不超过 200 元（第三方文章引用微信手册），对打赏场景足够。赞赏码比普通收款码更符合"赞助"语义，优先用赞赏码。
- **个人收款码**：人民银行 2022 年起要求个人静态收款码不得用于经营性远程收款。偶发性打赏一般问题不大，但如果赞助量变大，应转向爱发电这类平台，或开通"个人经营收款码"。**【未核实】** 这一规定对开源打赏的具体口径。
- **面包多**：2022 年旧域名被停止解析，2023 年恢复，2026 年运营状况没查到可靠消息 **【未核实】**。**不建议作为首选**，最多备选。
- 爱发电的好处：支持按月赞助、有赞助者名单、可以给赞助者发感谢动态，国内认知度高；6% 费率在国内同类平台里算低的。

## 2. 国际渠道

| 渠道 | 平台费 | 收款依赖 | 中国大陆个人能否收款 |
| --- | --- | --- | --- |
| **GitHub Sponsors** | 个人账户赞助 **0%**；组织赞助最多 6%（3% 刷卡 + 3% 服务费，走发票可免 3%） | Stripe Connect / 银行账户，须居住在支持地区 | **不能**。官方支持地区列表含 Hong Kong SAR、Macao SAR，**没有中国大陆、没有台湾**。大陆用户只能加入等候名单。网上有"去香港/日本开 Stripe"的做法，但官方要求居住地与银行账户地区一致，不建议 |
| **Ko-fi** | 一次性打赏可 0%；会员/月度打赏/商店默认 5%；Ko-fi Gold（约 $12/月）免平台费 | 直接进你自己的 **PayPal 或 Stripe** 账户，Ko-fi 不经手资金 | **可以，通过 PayPal**（Stripe 不支持大陆）。大陆 PayPal 收国际款与提现成本较高，见下 |
| **Buy Me a Coffee** | 5% + Stripe 手续费 + 0.5% 提现费等 | **只能 Stripe** 提现 | **不能**（Stripe 不支持中国大陆） |
| **Open Collective**（Open Source Collective 托管） | 托管方收 **10%** + 支付通道费 | 支出报销通过 Wise 银行转账或 PayPal（PayPal 单笔上限 $600） | 理论上可以（PayPal/Wise），但需按"报销/发票"走流程，对个人项目偏重；Wise 对人民币收款的支持 **【未核实】** |
| **Patreon** | 2025-08-04 后新建页面统一 **10%** + 支付处理费 2.9%+$0.30 等 | PayPal / Payoneer / Stripe（美国） | 可能可以（PayPal、Payoneer），具体国家表 **【未核实】**；面向"内容会员"，对软件打赏偏重 |
| **PayPal.me** | 收款方付费 | PayPal | 可以，但同样受下面的提现成本影响 |

**中国大陆 PayPal 的成本**（第三方文章引用 PayPal 官方费率页，2026-09 核对；PayPal 中国费率页对抓取返回 403，本次 **【未直接核实】**）：

- 收国际款约 **4.4% + $0.30**；
- 电汇提现到大陆银行卡每笔 **$35**，最低 $150，中间行可能另收费；
- 2026 年有新的人民币提现通道（标准 1%，活动期 0.5%），个人账户开通门槛较高；
- 每人每年 5 万美元结汇额度。

结论：在大陆用 Ko-fi + PayPal 能收，但**小额频繁提现不划算**，应攒到较大金额（如 $1000 以上）一次提。

## 3. Microsoft Store 合规

引自 Microsoft Store Policies **7.20**（2026-09-15 发布，2026-10-22 生效）：

> **10.8.2** … You must use the Microsoft payment request API or a secure third-party purchase API to receive voluntary donations from users. However, if the user receives digital goods or services in return, including but not limited to additional features or removal of advertising, you must use the Microsoft Store in-product purchase API instead.

同条前文还有：

> If your product is used to facilitate or collect charitable contributions … You must also state clearly that Microsoft is not the fundraiser or sponsor of the promotion.

解读与落地：

1. **自愿捐赠可以走第三方**（爱发电、Ko-fi 等），前提是**捐了不换任何东西**：不解锁功能、不去广告、不给"赞助者专属"主题或徽章。ClipNest 现在"所有功能永久免费"的定位正好满足。
2. "Microsoft is not the fundraiser" 这句**严格说是针对慈善募捐和抽奖**的，给开发者的打赏不是慈善。但加一句"赞助直接给开发者，与 Microsoft 无关"成本为零，建议在赞助页加上，省得审核员误读。
3. 10.8.2 对"第三方购买 API"还有要求：交易时标明支付服务商、由用户确认、**在 Partner Center 提交时注明使用第三方购买 API**。ClipNest 只是用浏览器打开网页、应用内不收集任何支付信息，严格说不属于"应用内交易"；但为了稳妥，提交时在 Partner Center 的相关项里如实勾选/说明"About 页有外链到第三方赞助页面" **【解读，未经 Microsoft 确认】**。
4. 赞助入口必须**在系统浏览器打开**，不要在应用内嵌 WebView 收款页（避免被认为是应用内支付流程，也免得应用要处理支付信息）。
5. Store 商品描述里不要写"赞助解锁"一类字眼；可以写"永久免费，欢迎自愿赞助"。

## 4. 应用内入口设计

### 4.1 位置

- **设置 → 关于**（`src/ClipNest.App/Views/SettingsWindow.xaml` 的 `AboutPage`）：在版本号和简介下面放一行 `HyperlinkButton`："☕ 支持 ClipNest / Support ClipNest"，下面一行小字"赞助完全自愿，不会解锁任何功能"。这是主入口。
- **托盘菜单**（`src/ClipNest.App/AppHost.cs` 中托盘菜单列表）：可选，放在"设置"之后、分隔线之前，文字"支持作者…"。如果担心打扰，**只放在关于页**也完全可以。建议默认先只放关于页，观察反馈再决定。
- **不放**：剪贴板面板、截图工具栏、启动器、任何弹窗或气泡通知。

### 4.2 行为

- 点击后用 `Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })` 打开：
  `https://tsix2019.github.io/ClipNest/#sponsor`
- 可以带语言参数让网站直接显示对应语言，例如 `?lang=zh` / `?lang=en`（网站目前用 `toggleLang()` 切换，需要网站侧读取该参数，**这是可选改动，当前未实现**）。
- **不做**：启动 N 次后弹窗、定期提醒、"已赞助"开关、赞助后隐藏入口、任何功能差别。也不统计点击（保持"联网清清楚楚"的承诺）。

### 4.3 按地区排序

排序放在网站做即可，应用只负责打开链接：

- 浏览器语言 `navigator.language` 以 `zh` 开头（或网站当前语言为中文）：爱发电 → 微信赞赏 → 支付宝 → GitHub Sponsors → Ko-fi
- 其他：GitHub Sponsors → Ko-fi → 爱发电（爱发电在海外用户眼里基本无用，可直接隐藏微信/支付宝二维码）

实现方式：给 `SPONSORS` 每项加 `order: { zh: 1, en: 4 }` 之类的字段，渲染前按当前语言排序；或简单地维护两份数组。

### 4.4 填写网站的 `SPONSORS` 数组

`site/index.html` 末尾脚本里有：

```js
var SPONSORS = [
  { zh: "爱发电", en: "Afdian", descZh: "...", descEn: "...", url: "" },
  { zh: "微信赞赏", en: "WeChat Pay", descZh: "...", descEn: "...", qr: "" },
  { zh: "支付宝", en: "Alipay", descZh: "...", descEn: "...", qr: "" },
  { zh: "GitHub Sponsors", ..., url: "" },
  { zh: "Ko-fi", ..., url: "" },
];
```

渲染逻辑：`SPONSORS.filter(s => s.url || s.qr)`，**`url` 和 `qr` 都为空的条目不显示**；全部为空时整个赞助卡片区隐藏（但标题和说明文字仍在）。

- 有 `url` 的条目渲染成新窗口打开的链接卡片（`target="_blank" rel="noopener"`）。
- 有 `qr` 的条目渲染成带二维码图片的卡片，`qr` 填图片路径，例如把赞赏码图片放到 `site/images/wechat-reward.png`，然后写 `qr: "images/wechat-reward.png"`。
- 填写示例：
  - 爱发电：`url: "https://afdian.com/a/<你的主页ID>"`
  - GitHub Sponsors：`url: "https://github.com/sponsors/tsix2019"`（开通后才填；大陆账户开不了就留空，它就不显示）
  - Ko-fi：`url: "https://ko-fi.com/<用户名>"`
- 二维码图片注意：裁掉微信昵称以外的个人信息；压缩到 300px 左右；支付宝收款码图片中不要露出完整手机号。
- 建议在说明文字（`sponsor-note`）里加一句"赞助直接给开发者，与 Microsoft 无关"。

## 5. `.github/FUNDING.yml` 示例

放在仓库默认分支的 `.github/FUNDING.yml`，GitHub 会在仓库页显示 "Sponsor" 按钮。支持的键：`github`、`ko_fi`、`patreon`、`open_collective`、`buy_me_a_coffee`、`liberapay`、`polar`、`thanks_dev`、`issuehunt`、`tidelift`、`community_bridge`、`custom`（最多若干自定义链接）。爱发电没有专用键，用 `custom`。

大陆开发者版本：

```yaml
ko_fi: your_kofi_name
custom:
  - "https://afdian.com/a/your_afdian_id"
  - "https://tsix2019.github.io/ClipNest/#sponsor"
```

海外开发者版本：

```yaml
github: tsix2019
ko_fi: your_kofi_name
custom:
  - "https://afdian.com/a/your_afdian_id"
```

注意：含冒号的自定义 URL 必须加引号；`github:` 只有开通 GitHub Sponsors 后才填。

## 6. 税务（简要）

- 赞助收入原则上属于个人收入。中国大陆个人通常归入"劳务报酬"或"偶然所得"等，具体口径因地而异；平台一般不代扣。收入较多时建议咨询当地税务机关 **【未核实具体口径】**。
- GitHub Sponsors 会要求填写美国税表（非美国人填 W-8BEN）；Ko-fi、PayPal 本身不代扣，由收款人自行申报。
- 个人结汇有每年 5 万美元额度。

---

## 来源

- Microsoft Store Policies 7.20（10.8.2、10.8.3、11.16）：https://learn.microsoft.com/en-us/windows/apps/publish/store-policies
- GitHub Sponsors 费用与支持地区：https://docs.github.com/en/sponsors/getting-started-with-github-sponsors/about-github-sponsors
- GitHub FUNDING.yml：https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/customizing-your-repository/displaying-a-sponsor-button-in-your-repository
- GitHub Sponsors 2023 新增地区（含 Macao SAR）：https://github.blog/changelog/2023-10-03-github-sponsors-is-now-available-in-35-new-regions/
- Stripe 支持国家/地区：https://stripe.com/global
- 爱发电创作者 FAQ：https://guide.afdian.com/faq/faq-for-creators.md
- Ko-fi 收款方式：https://help.ko-fi.com/hc/en-us/articles/24482435253661-What-payment-methods-are-available-on-Ko-fi 、https://help.ko-fi.com/hc/en-us/articles/360006917254-Helping-your-supporters-with-PayPal-errors
- Ko-fi 费用（第三方汇总）：https://www.hotly.com/blog/ko-fi-fees
- Buy Me a Coffee 费用与 Stripe-only 提现（第三方）：https://schoolmaker.com/blog/buy-me-a-coffee-pricing
- Open Source Collective 费用与支出政策：https://docs.oscollective.org/welcome-and-introduction-to-osc/fees 、https://docs.oscollective.org/for-hosted-member-projects/spending-money-and-getting-paid/expense-policies-and-limitations
- Patreon 新创作者 10% 平台费：https://support.patreon.com/hc/en-us/articles/36426991446797-A-standard-platform-fee-for-new-creators-effective-after-August-4-2025
- PayPal 中国提现（第三方）：https://jixindesign.com/paypal-withdraw-china-bank-guide/ 、https://www.sellerhow.com/paypal-cross-border-fees-zh/
- 微信赞赏码与提现费用：https://pay.weixin.qq.com/doc/user/4021838219 、https://wise.com/zh-cn/blog/weixin-pay-fees 、https://blog.csdn.net/qq_34068440/article/details/149028622
- 面包多：https://mbd.pub/o/bread/mbd-Yp2UlZs= 、https://p.mbd.pub/
- 仓库内：`site/index.html`（`SPONSORS` 数组与渲染脚本）、`src/ClipNest.App/Views/SettingsWindow.xaml`（关于页）、`src/ClipNest.App/AppHost.cs`（托盘菜单）

未能核实：PayPal 中国官方费率页（403）、爱发电提现实名与最低额、支付宝个人收款码提现免费额度、面包多 2026 年运营状态、Patreon 对中国大陆的支付国家表、Open Collective/Wise 对人民币收款的支持、Partner Center 对"外链赞助页"是否需要勾选第三方购买 API。
