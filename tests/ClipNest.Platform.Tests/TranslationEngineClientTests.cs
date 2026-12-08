using System.Net;
using System.Text;
using System.Text.Json;
using ClipNest.Core.Ai;
using ClipNest.Platform.Ai;

namespace ClipNest.Platform.Tests;

/// <summary>The machine translation engines against a fake HTTP handler (no network).</summary>
public class TranslationEngineClientTests
{
    private sealed class FakeHandler(Func<HttpRequestMessage, string, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request, body));
            return respond(request, body);
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static string Header(HttpRequestMessage r, string name) =>
        r.Headers.TryGetValues(name, out var v) ? string.Join(",", v) : r.Content?.Headers.TryGetValues(name, out var c) == true ? string.Join(",", c) : "";

    private static Dictionary<string, string> Form(string body) => body.Split('&').Select(p => p.Split('=', 2))
        .ToDictionary(p => WebUtility.UrlDecode(p[0]), p => WebUtility.UrlDecode(p[1]));

    [Fact]
    public async Task Azure_sends_an_array_with_key_and_region_and_keeps_blank_paragraphs()
    {
        var handler = new FakeHandler((_, body) =>
        {
            using var doc = JsonDocument.Parse(body);
            var items = doc.RootElement.EnumerateArray().Select(e => "{\"translations\":[{\"text\":\"T:" + e.GetProperty("Text").GetString() + "\",\"to\":\"zh-Hans\"}]}");
            return Json("[" + string.Join(",", items) + "]");
        });
        using var http = MachineTranslationEngine.CreateHttpClient(handler);
        var engine = new AzureTranslationEngine(http, " azure-key ", "eastasia");
        var result = await engine.TranslateAsync(["Hello", "  ", "Line one\nline two"], "Simplified Chinese", CancellationToken.None);

        Assert.Equal(new[] { "T:Hello", "  ", "T:Line one line two" }, result);
        var (request, sent) = Assert.Single(handler.Requests);
        Assert.Equal("https://api.cognitive.microsofttranslator.com/translate?api-version=3.0&to=zh-Hans", request.RequestUri!.ToString());
        Assert.Equal("azure-key", Header(request, "Ocp-Apim-Subscription-Key"));
        Assert.Equal("eastasia", Header(request, "Ocp-Apim-Subscription-Region"));
        Assert.Equal("[{\"Text\":\"Hello\"},{\"Text\":\"Line one line two\"}]", sent);
        Assert.False(engine.IsGenerativeAi);
    }

    [Fact]
    public async Task Azure_global_resource_sends_no_region()
    {
        var handler = new FakeHandler((_, _) => Json("[{\"translations\":[{\"text\":\"x\"}]}]"));
        using var http = MachineTranslationEngine.CreateHttpClient(handler);
        await new AzureTranslationEngine(http, "k", "").TranslateAsync(["a"], "English", CancellationToken.None);
        Assert.False(handler.Requests[0].Request.Headers.Contains("Ocp-Apim-Subscription-Region"));
    }

    [Fact]
    public async Task Azure_bad_key_is_unauthorized_and_the_key_is_not_in_the_message()
    {
        var handler = new FakeHandler((_, _) => Json("{\"error\":{\"code\":401000,\"message\":\"The request is not authorized\"}}", HttpStatusCode.Unauthorized));
        using var http = MachineTranslationEngine.CreateHttpClient(handler);
        var e = await Assert.ThrowsAsync<AiException>(() => new AzureTranslationEngine(http, "secret-azure-key", "").TranslateAsync(["a"], "English", CancellationToken.None));
        Assert.Equal(AiErrorKind.Unauthorized, e.Kind);
        Assert.DoesNotContain("secret-azure-key", e.Message);
    }

    [Fact]
    public async Task Count_mismatch_is_a_bad_reply()
    {
        var handler = new FakeHandler((_, _) => Json("[{\"translations\":[{\"text\":\"x\"}]}]"));
        using var http = MachineTranslationEngine.CreateHttpClient(handler);
        var e = await Assert.ThrowsAsync<AiException>(() => new AzureTranslationEngine(http, "k", "").TranslateAsync(["a", "b"], "English", CancellationToken.None));
        Assert.Equal(AiErrorKind.BadReply, e.Kind);
    }

    [Theory]
    [InlineData("abc:fx", "https://api-free.deepl.com/v2/translate")]
    [InlineData("abc", "https://api.deepl.com/v2/translate")]
    public async Task DeepL_picks_the_host_from_the_key(string key, string url)
    {
        var handler = new FakeHandler((_, _) => Json("{\"translations\":[{\"detected_source_language\":\"EN\",\"text\":\"你好\"}]}"));
        using var http = MachineTranslationEngine.CreateHttpClient(handler);
        var engine = new DeepLTranslationEngine(http, key);
        Assert.Equal(new[] { "你好" }, await engine.TranslateAsync(["Hello"], "Simplified Chinese", CancellationToken.None));
        var (request, body) = handler.Requests[0];
        Assert.Equal(url, request.RequestUri!.ToString());
        Assert.Equal("DeepL-Auth-Key " + key, Header(request, "Authorization"));
        Assert.Contains("\"target_lang\":\"ZH-HANS\"", body);
        Assert.Equal(new Uri(url).Host, engine.Host);
    }

    [Fact]
    public async Task DeepL_batches_at_50_texts()
    {
        var handler = new FakeHandler((_, body) =>
        {
            using var doc = JsonDocument.Parse(body);
            var n = doc.RootElement.GetProperty("text").GetArrayLength();
            return Json("{\"translations\":[" + string.Join(",", Enumerable.Repeat("{\"text\":\"t\"}", n)) + "]}");
        });
        using var http = MachineTranslationEngine.CreateHttpClient(handler);
        var result = await new DeepLTranslationEngine(http, "k:fx").TranslateAsync(Enumerable.Range(0, 120).Select(i => "p" + i).ToList(), "German", CancellationToken.None);
        Assert.Equal(120, result.Count);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task DeepL_quota_exceeded()
    {
        var handler = new FakeHandler((_, _) => Json("{\"message\":\"Quota Exceeded\"}", (HttpStatusCode)456));
        using var http = MachineTranslationEngine.CreateHttpClient(handler);
        var e = await Assert.ThrowsAsync<AiException>(() => new DeepLTranslationEngine(http, "k").TranslateAsync(["a"], "English", CancellationToken.None));
        Assert.Equal(AiErrorKind.QuotaExceeded, e.Kind);
    }

    [Fact]
    public async Task Google_sends_the_key_in_a_header_not_the_url()
    {
        var handler = new FakeHandler((_, _) => Json("{\"data\":{\"translations\":[{\"translatedText\":\"你好\"},{\"translatedText\":\"世界\"}]}}"));
        using var http = MachineTranslationEngine.CreateHttpClient(handler);
        var result = await new GoogleTranslationEngine(http, "g-key").TranslateAsync(["Hello", "World"], "Simplified Chinese", CancellationToken.None);
        Assert.Equal(new[] { "你好", "世界" }, result);
        var (request, body) = handler.Requests[0];
        Assert.Equal("https://translation.googleapis.com/language/translate/v2", request.RequestUri!.ToString());
        Assert.Equal("g-key", Header(request, "X-goog-api-key"));
        Assert.Contains("\"target\":\"zh-CN\"", body);
    }

    [Fact]
    public async Task Google_invalid_key_answer_is_unauthorized()
    {
        var handler = new FakeHandler((_, _) => Json(
            "{\"error\":{\"code\":400,\"message\":\"API key not valid. Please pass a valid API key.\",\"status\":\"INVALID_ARGUMENT\"}}", HttpStatusCode.BadRequest));
        using var http = MachineTranslationEngine.CreateHttpClient(handler);
        var e = await Assert.ThrowsAsync<AiException>(() => new GoogleTranslationEngine(http, "g").TranslateAsync(["a"], "English", CancellationToken.None));
        Assert.Equal(AiErrorKind.Unauthorized, e.Kind);
    }

    [Fact]
    public async Task Baidu_joins_paragraphs_with_newlines_and_signs_the_request()
    {
        var handler = new FakeHandler((_, _) => Json(
            "{\"from\":\"en\",\"to\":\"jp\",\"trans_result\":[{\"src\":\"Hello\",\"dst\":\"こんにちは\"},{\"src\":\"World\",\"dst\":\"世界\"}]}"));
        using var http = MachineTranslationEngine.CreateHttpClient(handler);
        var result = await new BaiduTranslationEngine(http, "2015063000000001", "12345678", TimeSpan.Zero).TranslateAsync(["Hello", "World"], "Japanese", CancellationToken.None);
        Assert.Equal(new[] { "こんにちは", "世界" }, result);
        var (request, body) = Assert.Single(handler.Requests);
        Assert.Equal("https://fanyi-api.baidu.com/api/trans/vip/translate", request.RequestUri!.ToString());
        var form = Form(body);
        Assert.Equal("Hello\nWorld", form["q"]);
        Assert.Equal("jp", form["to"]);
        Assert.Equal("auto", form["from"]);
        Assert.Equal(TranslationSigning.BaiduSign("2015063000000001", "Hello\nWorld", form["salt"], "12345678"), form["sign"]);
        Assert.DoesNotContain("12345678", body.Replace(form["salt"], ""));
    }

    [Fact]
    public async Task Baidu_falls_back_to_one_request_per_paragraph_when_lines_do_not_match()
    {
        var handler = new FakeHandler((_, body) =>
        {
            var q = Form(body)["q"];
            return q.Contains('\n')
                ? Json("{\"trans_result\":[{\"src\":\"x\",\"dst\":\"merged\"}]}") // the service merged the two lines
                : Json("{\"trans_result\":[{\"src\":\"" + q + "\",\"dst\":\"T-" + q + "\"}]}");
        });
        using var http = MachineTranslationEngine.CreateHttpClient(handler);
        var result = await new BaiduTranslationEngine(http, "id", "key", TimeSpan.Zero).TranslateAsync(["A", "B"], "English", CancellationToken.None);
        Assert.Equal(new[] { "T-A", "T-B" }, result);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task Baidu_error_in_a_200_answer_is_classified()
    {
        var handler = new FakeHandler((_, _) => Json("{\"error_code\":\"54001\",\"error_msg\":\"Invalid Sign\"}"));
        using var http = MachineTranslationEngine.CreateHttpClient(handler);
        var e = await Assert.ThrowsAsync<AiException>(() => new BaiduTranslationEngine(http, "id", "key", TimeSpan.Zero).TranslateAsync(["a"], "English", CancellationToken.None));
        Assert.Equal(AiErrorKind.Unauthorized, e.Kind);
        Assert.Contains("54001", e.Message);
    }

    [Fact]
    public async Task Tencent_signs_with_tc3_and_sends_the_batch_action()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1551113065);
        var handler = new FakeHandler((_, _) => Json("{\"Response\":{\"Source\":\"en\",\"Target\":\"zh\",\"TargetTextList\":[\"你好\",\"世界\"],\"RequestId\":\"r\"}}"));
        using var http = MachineTranslationEngine.CreateHttpClient(handler);
        var result = await new TencentTranslationEngine(http, "AKIDtest", "TestSecretKeyForClipNest", "", () => now)
            .TranslateAsync(["Hello", "World"], "Simplified Chinese", CancellationToken.None);
        Assert.Equal(new[] { "你好", "世界" }, result);

        var (request, body) = Assert.Single(handler.Requests);
        Assert.Equal("https://tmt.tencentcloudapi.com/", request.RequestUri!.ToString());
        Assert.Equal("{\"Source\":\"auto\",\"Target\":\"zh\",\"ProjectId\":0,\"SourceTextList\":[\"Hello\",\"World\"]}", body);
        Assert.Equal("TextTranslateBatch", Header(request, "X-TC-Action"));
        Assert.Equal("2018-03-21", Header(request, "X-TC-Version"));
        Assert.Equal("1551113065", Header(request, "X-TC-Timestamp"));
        Assert.Equal("ap-guangzhou", Header(request, "X-TC-Region"));
        Assert.Equal("application/json; charset=utf-8", Header(request, "Content-Type"));
        var expected = TranslationSigning.Tc3Authorization("AKIDtest", "TestSecretKeyForClipNest", "tmt", "tmt.tencentcloudapi.com",
            "TextTranslateBatch", "application/json; charset=utf-8", body, 1551113065);
        Assert.Equal(expected, Header(request, "Authorization"));
        Assert.StartsWith("TC3-HMAC-SHA256 Credential=AKIDtest/2019-02-25/tmt/tc3_request, SignedHeaders=content-type;host;x-tc-action, Signature=", expected);
    }

    [Theory]
    [InlineData("AuthFailure.SecretIdNotFound", AiErrorKind.Unauthorized)]
    [InlineData("FailedOperation.NoFreeAmount", AiErrorKind.QuotaExceeded)]
    [InlineData("FailedOperation.UserNotRegistered", AiErrorKind.ServiceNotEnabled)]
    [InlineData("RequestLimitExceeded", AiErrorKind.RateLimited)]
    public async Task Tencent_errors_are_classified(string code, AiErrorKind kind)
    {
        var handler = new FakeHandler((_, _) => Json("{\"Response\":{\"Error\":{\"Code\":\"" + code + "\",\"Message\":\"m\"},\"RequestId\":\"r\"}}"));
        using var http = MachineTranslationEngine.CreateHttpClient(handler);
        var e = await Assert.ThrowsAsync<AiException>(() => new TencentTranslationEngine(http, "id", "key", "ap-shanghai").TranslateAsync(["a"], "English", CancellationToken.None));
        Assert.Equal(kind, e.Kind);
    }

    [Fact]
    public async Task Network_failure_is_reported_as_network()
    {
        var handler = new FakeHandler((_, _) => throw new HttpRequestException("No such host is known."));
        using var http = MachineTranslationEngine.CreateHttpClient(handler);
        var e = await Assert.ThrowsAsync<AiException>(() => new GoogleTranslationEngine(http, "g").TranslateAsync(["a"], "English", CancellationToken.None));
        Assert.Equal(AiErrorKind.Network, e.Kind);
    }

    [Fact]
    public async Task Llm_engine_keeps_the_prompt_and_reply_format()
    {
        var handler = new FakeHandler((_, _) => Json("{\"choices\":[{\"message\":{\"content\":\"[\\\"你好\\\",\\\"世界\\\"]\"}}]}"));
        using var client = new AiClient(handler);
        var engine = new LlmTranslationEngine(client, new AiEndpoint("https://api.example.com/v1", "sk", "m"));
        Assert.True(engine.IsGenerativeAi);
        Assert.Equal("api.example.com", engine.Host);
        Assert.Equal(new[] { "你好", "世界" }, await engine.TranslateAsync(["Hello", "World"], "Simplified Chinese", CancellationToken.None));
        Assert.Contains("Simplified Chinese", handler.Requests[0].Body);
    }
}
