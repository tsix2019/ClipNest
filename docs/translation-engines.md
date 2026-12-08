# 截图"原位翻译"：增加专用机器翻译引擎（BYOK）

> **状态：已实现**（分支 `feat/translation-engines`）。第 1–6 节是调研记录（2026-12-08）；实际实现见下面"实现摘要"，与第 5 节设计草图不同之处以这里为准。

## 实现摘要

- **引擎**：设置 → AI → 截图翻译 → 翻译引擎：`ai`（使用上面配置的 AI 服务，默认，行为不变）、`azure`（微软翻译 Azure AI Translator v3）、`deepl`（DeepL API v2）、`google`（Google Cloud Translation Basic v2，API Key）、`baidu`（百度通用文本翻译）、`tencent`（腾讯云 TMT `TextTranslateBatch`）。阿里云、火山、有道暂未做。
- **Core（纯函数，有单测）**
  - `src/ClipNest.Core/Ai/TranslationEngines.cs`：`ITranslationEngine`（`Id`、`Host`、`IsGenerativeAi`、`TranslateAsync(paragraphs, targetLanguageName, ct)`，结果与段落一一对应）；`TranslationEngines.LanguageCode(engine, name)` 语言映射（Azure `zh-Hans`、DeepL `ZH-HANS`/`EN-US`、Google `zh-CN`、百度 `zh`/`jp`/`kor`/`fra`/`spa`、腾讯 `zh`/`ja`/`ko`…；`auto` 先经 `Translation.TargetLanguage` 判定）；`Batches(texts, maxItems, maxChars)`；`HasCredentials`；`TranslationSigning`：百度 `MD5(appid+q+salt+密钥)`、腾讯 TC3-HMAC-SHA256（规范请求 → 待签字符串 → HMAC 链 → Authorization）。
  - `src/ClipNest.Core/Ai/MachineTranslationProtocol.cs`：各服务请求体（`Utf8JsonWriter`，不用反射，Native AOT 友好）、响应解析、错误分类（`Auth` / `Quota` / `RateLimit` / `NotEnabled` / `Other`）。
  - 测试：`tests/ClipNest.Core.Tests/TranslationEngineTests.cs`。百度签名用官方文档示例（appid `2015063000000001`、q `apple`、salt `1435660288`、密钥 `12345678` → `f89f9594663708c1605f3d736d01d2d4`）；腾讯用"签名方法 v3"文档示例（`cvm` / `DescribeInstances` / 时间戳 `1551113065`）核对载荷哈希 `35e9c5b0…`、规范请求和待签字符串哈希 `7019a55b…`。文档里的 SecretKey 被打码，最终签名只能用独立 Python 实现算出的向量核对。
- **Platform（HTTP）**：`src/ClipNest.Platform/Ai/TranslationEngineClients.cs`。`MachineTranslationEngine` 基类：跳过空段落、按服务上限分批（Azure 1000 条/5 万字符、DeepL 50 条/3 万字符、Google 128 条/5000 字符、百度 1000 字符且请求间隔 1.1 秒、腾讯 1800 字符且间隔 0.22 秒）、每个请求 15 秒超时、错误映射到 `AiErrorKind`（新增 `QuotaExceeded`、`ServiceNotEnabled`）。百度用换行符拼接、按 `trans_result` 条数拆分，条数不一致时退回逐段请求。Google Key 放在 `X-goog-api-key` 请求头，不进 URL。原有大模型路径包装为 `LlmTranslationEngine`。测试：`tests/ClipNest.Platform.Tests/TranslationEngineClientTests.cs`（假 `HttpMessageHandler`，不联网）。
- **设置**：`AppSettings` 中单独一段：`TranslateEngine`、`TranslateConsentEngine`、`AzureTranslatorKey`/`AzureTranslatorRegion`、`DeepLKey`、`GoogleTranslateKey`、`BaiduAppId`/`BaiduSecret`、`TencentSecretId`/`TencentSecretKey`/`TencentRegion`。Key、Secret、SecretId 用 `SecretStore`（DPAPI）加密；APP ID 和地域明文。界面在 `SettingsWindow.xaml` 的独立块和 `SettingsWindow.Translation.cs`：每个引擎的字段、"获取密钥"链接、"测试"按钮（翻译 "Hello"）。
- **调用**：`AiService.TranslateAsync` 用 `CreateTranslationEngine()` 分派；贴图菜单和截图工具栏的"翻译"在**所选引擎已配置**时可用（不再要求配置 AI）。
- **同意**：AI 引擎沿用 `AiConsent`；机器翻译按引擎询问一次（对话框写明服务名和主机），记在 `TranslateConsentEngine`；只换密钥不重新询问，换引擎会重新询问。设置页的"测试"只发送 "Hello"，不询问。
- **AI 内容标记**：`PinWindow.ShowAlternate(image, aiGenerated)`；`PinWindow.AlternateIsAiGenerated` / `ShowsAiContent` 供"举报 AI 内容"菜单项判断（机器翻译结果为 false）。
- **未能验证**：没有真实 Key，未对任何服务做真实联网调用；请求格式、鉴权头、错误码均按官方文档实现并用假 HTTP 单测。百度标准版单次字符上限（按 1000 处理）和腾讯批量接口 2000 字符上限来自文档/SDK 说明，未实测。

> 调研日期：2026-12-08。免费额度和注册门槛变化很快，实现前请按文末链接再核对。标 **【未核实】** 的条目是没能在官方页面上确认的，只来自第三方文章或经验。

## 1. 现状

截图原位翻译的流程（`src/ClipNest.App/Ai/AiService.cs` 的 `TranslateAsync`）：

1. 本地 Windows OCR 识别文字行（`RecognizeAsync`），不联网；
2. `Translation.Group(lines)`（`src/ClipNest.Core/Ai/Translation.cs`）把行合并成段落 `List<OcrParagraph>`；
3. `Translation.TargetLanguage(setting, sample)` 决定目标语言（`auto`：大部分是中日韩文字就译成英文，否则译成简体中文）；
4. `Translation.Prompt` 把段落编号拼成提示词，经 `AiClient.CompleteAsync`（`src/ClipNest.Platform/Ai/AiClient.cs`）发给用户自己的 OpenAI 兼容大模型；
5. `Translation.ParseReply` 解析出与段落一一对应的 `string[]`，数量不对就报 `BadReply`；
6. `TranslationRenderer.Render(image, blocks, texts)` 把译文画回图上。

问题：

- 必须先配置一个大模型（Base URL、Key、模型名），对只想"截图翻译"的用户门槛高；
- 大模型偶尔不按 JSON 数组回复、条数对不上，导致失败；速度也比机器翻译慢（几秒到十几秒）；
- 大模型属于"live generative AI"，Store 政策 11.16 有披露和举报义务（见第 5 节）。

开源应用**不能内置自己的 API Key**（会被提取滥用、产生账单），所以新增引擎一律是 **BYOK**（用户自带 Key）。

## 2. 各引擎对比

| 引擎 | 免费额度 | 注册门槛 | 批量（段落数组） | 鉴权复杂度 | 自动识别源语言 | 中国大陆可用性 |
| --- | --- | --- | --- | --- | --- | --- |
| **Microsoft Azure Translator** | F0 免费层 **每月 200 万字符**（文本翻译+自定义训练合计）；F0 每小时上限 200 万字符 | Azure 账号；注册通常要国际信用卡+手机验证 **【未核实】** | **原生支持**：body 是 `[{"Text":...}]` 数组，最多 1000 个元素、单次 5 万字符，结果按原顺序返回 | **最简单**：请求头 `Ocp-Apim-Subscription-Key` + `Ocp-Apim-Subscription-Region`（非全局资源时） | 支持：不传 `from` 即自动识别，返回 `detectedLanguage` | 全球端点 `api.cognitive.microsofttranslator.com` 在大陆一般可直连（Edge 浏览器翻译即用此服务）**【未核实，经验】**；世纪互联版 Azure 另有端点，需企业账号 **【未核实】** |
| **DeepL API** | 旧 API Free（每月 50 万字符）**已停止新购**，老用户保留；新的 **Developer 计划总共 100 万字符、用完不重置** | 新 Developer 计划据称"无需信用卡"；旧 Free 计划需信用卡且不接受中国发行的卡 **【第三方说法】** | 支持：`text` 为数组 | 简单：`Authorization: DeepL-Auth-Key <key>`，免费 Key 用 `api-free.deepl.com` | 支持（省略 `source_lang`，返回 `detected_source_language`） | 大陆访问不稳定，注册受限 **【未核实】** |
| **Google Cloud Translation** | **每月 50 万字符**（按每月 $10 抵扣，Basic+Advanced 合计，不含 LLM 模型） | **必须开通计费账户**（信用卡），超额自动扣费 | 支持（`q` 可重复/数组） | 中等：API Key 即可（v2 Basic），v3 需服务账号 OAuth | 支持 | **大陆无法直连**，不适合国内用户 |
| **百度翻译开放平台**（通用文本翻译） | 标准版每月 5 万字符（QPS 1、单次 1000 字符，无需认证）；**高级版每月 100 万字符**（个人实名认证后，QPS 10、单次 6000 字符）；企业版 200 万；超出 49 元/百万字符 | 百度账号 + 个人实名认证（升级高级版时） | **用换行分段**：`q` 里用 `\n` 分隔，`trans_result` 按段返回 **【官方文档未直接确认，社区做法】** | 简单：`sign = MD5(appid + q + salt + 密钥)`，32 位小写；注意签名用未编码的 q | 支持：`from=auto`（`to` 不能 auto） | 国内直连，海外也可访问 |
| **腾讯云机器翻译 TMT** | **每月 500 万字符**（免费资源包，当月有效）；超出 58 元/百万字符；后付费**默认关闭**（官方计费文档） | 腾讯云账号 + 个人/企业实名认证；控制台开通服务；建议建只有 `QcloudTMTFullAccess` 的子用户密钥 | **`TextTranslateBatch`** 接口原生数组；单次总长度上限约 6000 字符 **【未核实】**；默认 5 QPS | **复杂**：TC3-HMAC-SHA256 签名（规范请求 → 待签字符串 → 三级 HMAC 派生），手写约 60–80 行 | 支持：`Source=auto`（批量接口是否支持 auto **【未核实】**） | 国内直连；有国际站 |
| **阿里云机器翻译**（通用版） | **每月 100 万字符**；超出 50 元/百万字符；免费用完**立即进入后付费** | 阿里云账号 + 实名认证 **【未核实，惯例如此】**；RAM AccessKey | **`GetBatchTranslate`**：一次最多 50 条、每条 ≤1000 字符，QPS 50 | 中等偏复杂：阿里云 RPC 签名（HMAC-SHA1 或新版 ACS3-HMAC-SHA256） | 支持 `auto` | 国内直连；有国际站 |
| **火山引擎机器翻译** | **每月 200 万字符**；超出 49 元/百万字符；**后付费、超额后照常扣费不拒绝** | 火山引擎账号 + 实名认证；AccessKey | `TranslateText` 的 `TextList` 数组，单次最多 16 条 **【第三方说法】** | 复杂：火山 V4 签名（类 AWS SigV4，HMAC-SHA256） | 支持（返回 `DetectedSourceLanguage`） | 国内直连 |
| **有道智云** | 无按月免费额度；新账户赠送 **50 元体验金** | 有道智云账号（实名 **【未核实】**） | 批量接口 `v2/api` 的 `q` 为数组 | 中等：`sha256(appKey + input + salt + curtime + 密钥)`，`input` 为截断规则（前 10 + 长度 + 后 10） | 支持 `auto` | 国内直连 |

补充说明：

- **计费意外风险**：火山引擎、阿里云超额后自动扣费；Google 必须绑卡；腾讯云默认关后付费（最安全）；百度要在控制台开"免费额度用量提醒"；Azure F0 层超额直接返回 403/429，不会扣费（F0 不能自动升级）。设置页应提示用户"选择免费层/关闭后付费"。
- **截图翻译的用量很小**：一张截图通常几百到两千字符，200 万字符约等于 1000–5000 次截图翻译，对个人用户每月足够。

## 3. 非官方免费接口：不推荐

- Google 翻译网页接口（`translate.googleapis.com/translate_a/single?client=gtx…`、`translate.google.com` 抓取）、Bing/Edge 网页翻译（`edge.microsoft.com/translate/auth` 拿临时 token）等，**都不是公开 API，违反服务条款**，随时可能被封、限流或改协议。
- 对 Microsoft Store 版尤其不合适：Store 政策要求应用不得违反第三方服务条款、不得误导用户。把"白嫖"接口做进 Store 版有下架风险。
- 结论：ClipNest **只接正式 API + 用户自己的 Key**。

## 4. 推荐实现顺序

1. **Microsoft Azure Translator**（第一优先）
   - 免费额度最大的"无需国内实名"选项（每月 200 万字符），海外和国内用户都能用；
   - 原生数组批量，1000 元素上限，结果顺序一一对应 → 与 `Translation.Group` 输出天然对齐，不存在"条数对不上"；
   - 鉴权只是两个请求头，几十行代码就能完成；
   - 与 Microsoft Store 生态一致。
2. **腾讯云机器翻译 TMT**（国内用户首选）
   - 每月 500 万字符，国内最大；后付费默认关闭，不会意外扣费；
   - `TextTranslateBatch` 原生批量；
   - 代价是 TC3-HMAC-SHA256 签名，需要写并单测签名函数（可以用官方文档里的示例值做固定向量测试）。
3. **百度翻译**（国内备选，实现最省事）
   - 个人认证后每月 100 万字符；MD5 签名最简单；
   - 批量依赖 `\n` 分段，需要先把段落内部的换行替换成空格（`Translation.Prompt` 已经这样做），并在返回条数与段落数不一致时报错。

DeepL 质量好，但新用户只有一次性 100 万字符、国内难注册，放第二批。Google 需绑卡且国内不可达，放最后或不做。火山/阿里/有道可以按用户需求再加。

## 5. 设计草图

### 5.1 接口

放在 `ClipNest.Core`（纯接口与语言映射）+ `ClipNest.Platform`（HTTP 实现）：

```csharp
// ClipNest.Core/Ai/ITranslationEngine.cs
public interface ITranslationEngine
{
    string Id { get; }            // "llm", "azure", "tencent", "baidu"
    string Host { get; }          // 用于同意对话框里显示"将发送到 xxx"
    bool IsConfigured { get; }

    /// <summary>
    /// 按顺序翻译 <paramref name="paragraphs"/>；返回数组长度必须等于输入长度，
    /// 第 i 项对应 Translation.Group(...) 的第 i 个段落。
    /// </summary>
    Task<string[]> TranslateAsync(IReadOnlyList<string> paragraphs, TranslationTarget target, CancellationToken ct);
}

/// <summary>目标语言：Name 给大模型提示词用，Code 给机器翻译用（每个引擎再映射一次）。</summary>
public sealed record TranslationTarget(string Name, string Code);
```

- 现有大模型路径包装成 `LlmTranslationEngine`：内部仍是 `Translation.Prompt` + `AiClient.CompleteAsync` + `Translation.ParseReply`，行为不变。
- `AiService.TranslateAsync` 中把 `Client.CompleteAsync(...)` 那三行换成 `await engine.TranslateAsync(texts, target, cts.Token)`，后续 `TranslationRenderer.Render` 不动。
- 各引擎统一做：超出单次上限时**分批**（Azure 1000 条/5 万字符、阿里 50 条、火山 16 条、百度按 6000 字符切），按原顺序拼回；任何一批条数不对就抛 `AiException(AiErrorKind.BadReply, …)`，复用现有错误提示 `Describe`。
- HTTP 401/403 → `Unauthorized`、429 → `RateLimited` 可复用 `AiClient.Classify` 的映射；各引擎自己的业务错误码（百度 `54001` 签名错、`54004` 余额不足、腾讯 `AuthFailure.*`、`FailedOperation.NoFreeAmount` 等）映射到同一组 `AiErrorKind`。

### 5.2 语言映射

设置页目标语言是固定 8 项（`SettingsWindow.xaml.cs` 的 `AiLanguages`：auto、Simplified Chinese、English、Japanese、Korean、French、German、Spanish），映射表很小：

| 设置值 | Azure | 腾讯 | 百度 | DeepL |
| --- | --- | --- | --- | --- |
| Simplified Chinese | `zh-Hans` | `zh` | `zh` | `ZH-HANS` |
| English | `en` | `en` | `en` | `EN-US` |
| Japanese | `ja` | `ja` | `jp` | `JA` |
| Korean | `ko` | `ko` | `kor` | `KO` |
| French | `fr` | `fr` | `fra` | `FR` |
| German | `de` | `de` | `de` | `DE` |
| Spanish | `es` | `es` | `spa` | `ES` |

`auto` 仍由 `Translation.TargetLanguage` 先判定成"English"或"Simplified Chinese"，再查表。源语言一律交给引擎自动识别。（各引擎语言代码以其官方语言列表为准，实现时再核对一次。）

### 5.3 设置界面

在现有 AI 设置页里新增一组"截图翻译"：

- **翻译引擎**下拉：`使用上面的 AI 模型`（默认，兼容现状）/ `Microsoft Translator` / `腾讯云机器翻译` / `百度翻译`；
- 按所选引擎显示对应字段：
  - Azure：Key、区域（Region，默认 `global`，可选填如 `eastasia`）；
  - 腾讯：SecretId、SecretKey、地域（默认 `ap-guangzhou`）；
  - 百度：APP ID、密钥；
- **测试**按钮：翻译 "Hello" 并显示结果/错误；
- 链接"如何获取免费 Key"指向 GitHub 上的说明文档，并提示：Azure 选 F0 免费层；腾讯云不要开后付费；百度开启用量提醒。
- **目标语言**下拉保持现有那一个，两类引擎共用。
- 选了机器翻译引擎时，Pin 菜单的"翻译"项可用条件从 `IsConfigured`（大模型）改为"当前翻译引擎已配置"，这样**不配大模型也能截图翻译**。

### 5.4 密钥存储

- 复用 `src/ClipNest.Platform/Ai/SecretStore.cs`（Windows DPAPI，按当前 Windows 用户加密）：设置里只存 `SecretStore.Protect(...)` 的 Base64，读取时 `Unprotect`，与现在的 `AiKey` 完全相同。
- `AppSettings` 新增：`TranslateEngine`（string，默认 `"llm"`）、`AzureTranslatorKey`、`AzureTranslatorRegion`、`TencentSecretId`、`TencentSecretKey`、`TencentRegion`、`BaiduAppId`、`BaiduSecret`（Key/Secret 类字段均为 DPAPI 密文）。也可以合成一个 `Dictionary<string,string> TranslateSecrets` 以免字段膨胀。
- 日志（`Log.Warn`）中不得出现 Key、签名或完整请求 URL（百度的 `sign`、腾讯的 `Authorization` 头）。

### 5.5 隐私与同意

- 机器翻译同样会把**OCR 出的文字**（不是图片）发给第三方服务。首次使用沿用 `EnsureConsent` 的模式，但按引擎记住同意，并在对话框里写明目标主机（`api.cognitive.microsofttranslator.com`、`tmt.tencentcloudapi.com`、`fanyi-api.baidu.com`）。
- 隐私政策（`site/privacy.html`）和网站"联网清清楚楚"一节需要补充"你选择的翻译服务"。

## 6. Store 政策影响

引自 Microsoft Store Policies 7.20：

> **11.16 Live Generative AI Content** — Products that contain dynamic content created by generative AI models in response to user inputs must: Disclose the use of live generative AI in the metadata; Note the use of live generative AI in Partner Center …; Provide a means for users to report inappropriate content to the developer.

- **机器翻译（神经网络 MT）不是"生成式 AI 根据用户输入生成内容"**，用 Azure/腾讯/百度引擎做翻译时，翻译功能本身不触发 11.16 的义务 **【解读】**。
- 但只要应用仍保留"问 AI"聊天和大模型翻译选项，**整个应用仍需按 11.16 披露**并提供举报渠道。机器翻译引擎的价值在于：用户可以完全不碰生成式 AI 就用上截图翻译，相关内容也不会是生成式 AI 输出。
- 另需注意 **10.8.3**：个人开发者账号的产品"不能要求财务信息作为主要功能"，而它举例的"财务信息"里包括 "API secret keys"。翻译 Key 是可选功能、不是主要功能，且原文语境主要针对金融/加密货币，风险较低 **【解读，未经 Microsoft 确认】**；Store 描述里应写明"翻译功能可选，需自备服务商 Key"。

---

## 来源

- Microsoft Store Policies 7.20：https://learn.microsoft.com/en-us/windows/apps/publish/store-policies
- Azure Translator 定价（F0 每月 200 万字符）：https://azure.microsoft.com/en-us/pricing/details/translator/
- Azure Translator Translate v3（数组请求、自动识别、鉴权头）：https://learn.microsoft.com/en-us/azure/ai-services/translator/text-translation/reference/v3/translate
- Azure Translator 服务限制（1000 元素 / 5 万字符、F0 每小时 200 万）：https://learn.microsoft.com/en-us/azure/ai-services/translator/service-limits
- DeepL API 入门（端点、鉴权头）：https://developers.deepl.com/docs/getting-started/intro
- DeepL API 计划（API Free 停售、Developer 计划）：https://support.deepl.com/hc/en-us/articles/360021200939-DeepL-API-plans
- Google Cloud Translation 定价：https://cloud.google.com/products/translate/pricing 、计费要求：https://docs.cloud.google.com/translate/docs/setup
- 百度翻译开放平台（版本与额度、签名）：https://fanyi-api.baidu.com/doc/13 、https://fanyi-api.baidu.com/doc/23
- 腾讯云机器翻译计费概述：https://cloud.tencent.com/document/product/551/35017 （镜像 https://cloud.tencent.cn/document/buy-guide/551/35017）
- 腾讯云 TMT 接入（第三方）：https://blog.mzh.ren/zh/posts/2025/06/tmt/
- 阿里云机器翻译计费：https://help.aliyun.com/zh/machine-translation/product-overview/pricing-of-machine-translation 、https://help.aliyun.com/zh/machine-translation/product-overview/billing-overview
- 火山引擎翻译（第三方汇总）：https://smartsub.linxiaodong.com/guides/translation/volcengine 、https://github.com/1003129155/jietuba/pull/94
- 有道智云文本翻译 / 批量翻译：https://ai.youdao.com/DOCSIRMA/html/trans/api/wbfy/index.html 、https://ai.youdao.com/DOCSIRMA/html/trans/api/plwbfy/index.html
- 仓库内：`src/ClipNest.Core/Ai/Translation.cs`、`src/ClipNest.App/Ai/AiService.cs`、`src/ClipNest.Platform/Ai/AiClient.cs`、`src/ClipNest.Platform/Ai/SecretStore.cs`、`src/ClipNest.App/Views/SettingsWindow.xaml.cs`（`AiLanguages`）

未能核实：Azure 注册是否必须国际信用卡、Azure 全球端点在大陆的长期可达性、DeepL 新 Developer 计划的注册国家限制、百度 `\n` 分段在官方文档中的明确表述、腾讯 `TextTranslateBatch` 单次长度上限与是否支持 `Source=auto`、阿里云开通是否必须实名、火山 `TextList` 16 条上限（仅第三方）、有道是否需实名。
