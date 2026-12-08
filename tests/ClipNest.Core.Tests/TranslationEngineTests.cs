using System.Text.Json;
using ClipNest.Core.Ai;
using ClipNest.Core.Settings;

namespace ClipNest.Core.Tests;

public class TranslationEngineTests
{
    // ---------- signing: the providers' documented example vectors ----------

    [Fact]
    public void Baidu_sign_matches_the_documented_example()
    {
        // Baidu Translate "通用文本翻译 API 接入文档" (https://fanyi-api.baidu.com/doc/21), 签名生成方法 example:
        // appid=2015063000000001, q=apple, salt=1435660288, 密钥=12345678
        // → string "2015063000000001apple143566028812345678" → sign=f89f9594663708c1605f3d736d01d2d4
        Assert.Equal("f89f9594663708c1605f3d736d01d2d4", TranslationSigning.BaiduSign("2015063000000001", "apple", "1435660288", "12345678"));
    }

    // Tencent Cloud "签名方法 v3" (https://cloud.tencent.com/document/api/213/30654), DescribeInstances example:
    // timestamp 1551113065 (2019-02-25), service cvm, host cvm.tencentcloudapi.com, payload below
    // (json.dumps of {"Limit": 1, "Filters": [{"Values": ["未命名"], "Name": "instance-name"}]}).
    private const string TencentDocPayload = "{\"Limit\": 1, \"Filters\": [{\"Values\": [\"\\u672a\\u547d\\u540d\"], \"Name\": \"instance-name\"}]}";

    [Fact]
    public void Tc3_payload_hash_matches_the_documented_example()
    {
        Assert.Equal("35e9c5b0e3ae67532d3c9f17ead6c90222632e5b1ff7f6e89887f1398934f064", TranslationSigning.Sha256Hex(TencentDocPayload));
    }

    [Fact]
    public void Tc3_canonical_request_and_string_to_sign_match_the_documented_example()
    {
        var canonical = TranslationSigning.Tc3CanonicalRequest("cvm.tencentcloudapi.com", "DescribeInstances", "application/json; charset=utf-8", TencentDocPayload);
        Assert.Equal(
            "POST\n/\n\ncontent-type:application/json; charset=utf-8\nhost:cvm.tencentcloudapi.com\nx-tc-action:describeinstances\n\n" +
            "content-type;host;x-tc-action\n35e9c5b0e3ae67532d3c9f17ead6c90222632e5b1ff7f6e89887f1398934f064",
            canonical);
        Assert.Equal(
            "TC3-HMAC-SHA256\n1551113065\n2019-02-25/cvm/tc3_request\n7019a55be8395899b900fb5564e4200d984910f34794a27cb3fb7d10ff6a1e84",
            TranslationSigning.Tc3StringToSign(1551113065, "cvm", canonical));
    }

    [Fact]
    public void Tc3_signature_follows_the_hmac_chain()
    {
        // The documentation masks its SecretKey, so its final signature can't be reproduced. This vector was computed
        // independently with Python's hmac/hashlib following the same document (key "TestSecretKeyForClipNest").
        var canonical = TranslationSigning.Tc3CanonicalRequest("cvm.tencentcloudapi.com", "DescribeInstances", "application/json; charset=utf-8", TencentDocPayload);
        var sts = TranslationSigning.Tc3StringToSign(1551113065, "cvm", canonical);
        Assert.Equal("94e42d5f9a687b2215ea42a30086575490cf8db45a2e1643e96143d19392fcd7",
            TranslationSigning.Tc3Signature("TestSecretKeyForClipNest", 1551113065, "cvm", sts));

        var auth = TranslationSigning.Tc3Authorization("AKIDtest", "TestSecretKeyForClipNest", "cvm", "cvm.tencentcloudapi.com",
            "DescribeInstances", "application/json; charset=utf-8", TencentDocPayload, 1551113065);
        Assert.Equal("TC3-HMAC-SHA256 Credential=AKIDtest/2019-02-25/cvm/tc3_request, SignedHeaders=content-type;host;x-tc-action, " +
                     "Signature=94e42d5f9a687b2215ea42a30086575490cf8db45a2e1643e96143d19392fcd7", auth);
    }

    [Fact]
    public void Tc3_date_is_utc()
    {
        // 2019-02-25 23:59:59 UTC is already the 26th in China; the scope uses UTC.
        Assert.Equal("2019-02-25", TranslationSigning.Tc3Date(new DateTimeOffset(2019, 2, 25, 23, 59, 59, TimeSpan.Zero).ToUnixTimeSeconds()));
    }

    // ---------- languages ----------

    [Theory]
    [InlineData("azure", "Simplified Chinese", "zh-Hans")]
    [InlineData("deepl", "Simplified Chinese", "ZH-HANS")]
    [InlineData("google", "Simplified Chinese", "zh-CN")]
    [InlineData("baidu", "Simplified Chinese", "zh")]
    [InlineData("tencent", "Simplified Chinese", "zh")]
    [InlineData("azure", "English", "en")]
    [InlineData("deepl", "English", "EN-US")]
    [InlineData("baidu", "Japanese", "jp")]
    [InlineData("baidu", "Korean", "kor")]
    [InlineData("baidu", "French", "fra")]
    [InlineData("baidu", "Spanish", "spa")]
    [InlineData("tencent", "Japanese", "ja")]
    [InlineData("deepl", "German", "DE")]
    [InlineData("google", "Korean", "ko")]
    [InlineData("google", "unknown", "en")]
    public void Language_names_map_to_engine_codes(string engine, string name, string code) =>
        Assert.Equal(code, TranslationEngines.LanguageCode(engine, name));

    [Fact]
    public void Every_setting_language_has_a_code_for_every_engine()
    {
        foreach (var engine in TranslationEngines.All.Where(e => e != TranslationEngines.Ai))
        foreach (var name in new[] { "Simplified Chinese", "English", "Japanese", "Korean", "French", "German", "Spanish" })
            Assert.False(string.IsNullOrEmpty(TranslationEngines.LanguageCode(engine, name)));
    }

    [Fact]
    public void Auto_target_then_maps_per_engine()
    {
        Assert.Equal("zh-Hans", TranslationEngines.LanguageCode("azure", Translation.TargetLanguage("auto", "Hello world")));
        Assert.Equal("EN-US", TranslationEngines.LanguageCode("deepl", Translation.TargetLanguage("auto", "你好世界")));
    }

    // ---------- engines, hosts, credentials ----------

    [Fact]
    public void DeepL_free_keys_use_the_free_host()
    {
        Assert.Equal("api-free.deepl.com", TranslationEngines.DeepLHost("abc-123:fx"));
        Assert.Equal("api.deepl.com", TranslationEngines.DeepLHost("abc-123"));
        Assert.Equal("https://api-free.deepl.com/v2/translate", MachineTranslationProtocol.DeepLUrl(" k:fx "));
    }

    [Fact]
    public void Credentials_are_complete_per_engine()
    {
        var s = new AppSettings();
        foreach (var id in TranslationEngines.All) Assert.False(TranslationEngines.HasCredentials(s, id));
        s.BaiduAppId = "2015";
        Assert.False(TranslationEngines.HasCredentials(s, TranslationEngines.Baidu));
        s.BaiduSecret = "enc";
        Assert.True(TranslationEngines.HasCredentials(s, TranslationEngines.Baidu));
        s.TencentSecretId = "enc";
        Assert.False(TranslationEngines.HasCredentials(s, TranslationEngines.Tencent));
        s.TencentSecretKey = "enc";
        Assert.True(TranslationEngines.HasCredentials(s, TranslationEngines.Tencent));
        s.AzureTranslatorKey = "enc";
        Assert.True(TranslationEngines.HasCredentials(s, TranslationEngines.Azure));
    }

    [Fact]
    public void Unknown_engine_in_settings_falls_back_to_ai()
    {
        var path = Path.Combine(Path.GetTempPath(), "clipnest-te-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, "{\"TranslateEngine\":\"bogus\",\"TencentRegion\":\"\"}");
            var s = new SettingsStore(path).Load();
            Assert.Equal("ai", s.TranslateEngine);
            Assert.Equal("ap-guangzhou", s.TencentRegion);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---------- batching ----------

    [Fact]
    public void Batches_respect_item_and_char_limits()
    {
        var texts = new[] { "aaaa", "bb", "cccccc", "d", "eeeeeeeeeeee", "f" };
        Assert.Equal(new[] { (0, 2), (2, 2), (4, 2) }, TranslationEngines.Batches(texts, 2, 100));
        // 4+2 = 6 ≤ 7, +6 > 7 → new batch; 6+1 = 7; the 12-char item goes alone; then "f".
        Assert.Equal(new[] { (0, 2), (2, 2), (4, 1), (5, 1) }, TranslationEngines.Batches(texts, 10, 7));
        Assert.Empty(TranslationEngines.Batches([], 10, 10));
        Assert.Equal(new[] { (0, 6) }, TranslationEngines.Batches(texts, 1000, 50000));
    }

    // ---------- request bodies and answers ----------

    [Fact]
    public void Azure_body_and_answer()
    {
        Assert.Equal("[{\"Text\":\"Hello\"},{\"Text\":\"a \\\"b\\\"\"}]", MachineTranslationProtocol.AzureBody(["Hello", "a \"b\""]));
        Assert.Equal("https://api.cognitive.microsofttranslator.com/translate?api-version=3.0&to=zh-Hans", MachineTranslationProtocol.AzureUrl("zh-Hans"));
        Assert.Equal(new[] { "你好", "世界" }, MachineTranslationProtocol.AzureParse(
            "[{\"detectedLanguage\":{\"language\":\"en\",\"score\":1.0},\"translations\":[{\"text\":\"你好\",\"to\":\"zh-Hans\"}]}," +
            "{\"translations\":[{\"text\":\"世界\",\"to\":\"zh-Hans\"}]}]"));
        Assert.Null(MachineTranslationProtocol.AzureParse("{\"error\":{}}"));
        Assert.Null(MachineTranslationProtocol.AzureParse("not json"));
    }

    [Theory]
    [InlineData(401, "{\"error\":{\"code\":401000,\"message\":\"The request is not authorized because credentials are missing or invalid.\"}}", TranslationErrorCategory.Auth)]
    [InlineData(403, "{\"error\":{\"code\":403001,\"message\":\"The operation is not allowed because the subscription has exceeded its free quota.\"}}", TranslationErrorCategory.Quota)]
    [InlineData(429, "{\"error\":{\"code\":429000,\"message\":\"Too many requests\"}}", TranslationErrorCategory.RateLimit)]
    [InlineData(500, "oops", TranslationErrorCategory.Other)]
    public void Azure_errors(int status, string body, TranslationErrorCategory category)
    {
        var e = MachineTranslationProtocol.AzureError(status, body);
        Assert.Equal(category, e.Category);
        Assert.False(string.IsNullOrEmpty(e.Message));
    }

    [Fact]
    public void DeepL_body_and_answer()
    {
        using var doc = JsonDocument.Parse(MachineTranslationProtocol.DeepLBody(["one", "two"], "ZH-HANS"));
        Assert.Equal(2, doc.RootElement.GetProperty("text").GetArrayLength());
        Assert.Equal("ZH-HANS", doc.RootElement.GetProperty("target_lang").GetString());
        Assert.Equal(new[] { "一", "二" }, MachineTranslationProtocol.DeepLParse(
            "{\"translations\":[{\"detected_source_language\":\"EN\",\"text\":\"一\"},{\"detected_source_language\":\"EN\",\"text\":\"二\"}]}"));
        Assert.Equal(TranslationErrorCategory.Quota, MachineTranslationProtocol.DeepLError(456, "{\"message\":\"Quota exceeded\"}").Category);
        Assert.Equal(TranslationErrorCategory.Auth, MachineTranslationProtocol.DeepLError(403, "{\"message\":\"Wrong endpoint\"}").Category);
        Assert.Equal("Wrong endpoint", MachineTranslationProtocol.DeepLError(403, "{\"message\":\"Wrong endpoint\"}").Message);
    }

    [Fact]
    public void Google_body_and_answer()
    {
        using var doc = JsonDocument.Parse(MachineTranslationProtocol.GoogleBody(["one", "two"], "zh-CN"));
        Assert.Equal("two", doc.RootElement.GetProperty("q")[1].GetString());
        Assert.Equal("text", doc.RootElement.GetProperty("format").GetString());
        Assert.Equal(new[] { "一", "二" }, MachineTranslationProtocol.GoogleParse(
            "{\"data\":{\"translations\":[{\"translatedText\":\"一\",\"detectedSourceLanguage\":\"en\"},{\"translatedText\":\"二\"}]}}"));
    }

    [Theory]
    [InlineData(400, "{\"error\":{\"code\":400,\"message\":\"API key not valid. Please pass a valid API key.\",\"status\":\"INVALID_ARGUMENT\",\"details\":[{\"@type\":\"type.googleapis.com/google.rpc.ErrorInfo\",\"reason\":\"API_KEY_INVALID\"}]}}", TranslationErrorCategory.Auth)]
    [InlineData(403, "{\"error\":{\"code\":403,\"message\":\"Cloud Translation API has not been used in project 1 before or it is disabled.\",\"status\":\"PERMISSION_DENIED\",\"details\":[{\"reason\":\"SERVICE_DISABLED\"}]}}", TranslationErrorCategory.NotEnabled)]
    [InlineData(403, "{\"error\":{\"code\":403,\"message\":\"This API method requires billing to be enabled.\",\"status\":\"PERMISSION_DENIED\",\"details\":[{\"reason\":\"BILLING_DISABLED\"}]}}", TranslationErrorCategory.NotEnabled)]
    [InlineData(429, "{\"error\":{\"code\":429,\"message\":\"Quota exceeded\",\"status\":\"RESOURCE_EXHAUSTED\"}}", TranslationErrorCategory.RateLimit)]
    [InlineData(403, "{\"error\":{\"code\":403,\"message\":\"Daily Limit Exceeded\",\"errors\":[{\"reason\":\"dailyLimitExceeded\"}]}}", TranslationErrorCategory.Quota)]
    public void Google_errors(int status, string body, TranslationErrorCategory category) =>
        Assert.Equal(category, MachineTranslationProtocol.GoogleError(status, body).Category);

    [Fact]
    public void Baidu_form_and_answer()
    {
        var form = MachineTranslationProtocol.BaiduForm("2015063000000001", "12345678", "apple", "zh", "1435660288");
        var map = form.ToDictionary(p => p.Key, p => p.Value);
        Assert.Equal("auto", map["from"]);
        Assert.Equal("zh", map["to"]);
        Assert.Equal("f89f9594663708c1605f3d736d01d2d4", map["sign"]);
        Assert.Equal(new[] { "你好", "世界" }, MachineTranslationProtocol.BaiduParse(
            "{\"from\":\"en\",\"to\":\"zh\",\"trans_result\":[{\"src\":\"Hello\",\"dst\":\"你好\"},{\"src\":\"World\",\"dst\":\"世界\"}]}"));
        Assert.Null(MachineTranslationProtocol.BaiduParse("{\"error_code\":\"54001\",\"error_msg\":\"Invalid Sign\"}"));
        Assert.Null(MachineTranslationProtocol.BaiduError(200, "{\"from\":\"en\",\"to\":\"zh\",\"trans_result\":[]}"));
    }

    [Theory]
    [InlineData("{\"error_code\":\"54001\",\"error_msg\":\"Invalid Sign\"}", TranslationErrorCategory.Auth)]
    [InlineData("{\"error_code\":\"52003\",\"error_msg\":\"UNAUTHORIZED USER\"}", TranslationErrorCategory.Auth)]
    [InlineData("{\"error_code\":54004,\"error_msg\":\"balance insufficient\"}", TranslationErrorCategory.Quota)]
    [InlineData("{\"error_code\":\"54003\",\"error_msg\":\"Invalid Access Limit\"}", TranslationErrorCategory.RateLimit)]
    [InlineData("{\"error_code\":\"58001\",\"error_msg\":\"lang not supported\"}", TranslationErrorCategory.Other)]
    public void Baidu_errors(string body, TranslationErrorCategory category)
    {
        var e = MachineTranslationProtocol.BaiduError(200, body);
        Assert.NotNull(e);
        Assert.Equal(category, e.Category);
    }

    [Fact]
    public void Tencent_body_and_answer()
    {
        var body = MachineTranslationProtocol.TencentBody(["Hello", "World"], "zh");
        Assert.Equal("{\"Source\":\"auto\",\"Target\":\"zh\",\"ProjectId\":0,\"SourceTextList\":[\"Hello\",\"World\"]}", body);
        Assert.Equal(new[] { "你好", "世界" }, MachineTranslationProtocol.TencentParse(
            "{\"Response\":{\"Source\":\"en\",\"Target\":\"zh\",\"TargetTextList\":[\"你好\",\"世界\"],\"RequestId\":\"x\"}}"));
        Assert.Null(MachineTranslationProtocol.TencentError(200, "{\"Response\":{\"TargetTextList\":[],\"RequestId\":\"x\"}}"));
    }

    [Theory]
    [InlineData("AuthFailure.SignatureFailure", TranslationErrorCategory.Auth)]
    [InlineData("AuthFailure.SecretIdNotFound", TranslationErrorCategory.Auth)]
    [InlineData("AuthFailure.SignatureExpire", TranslationErrorCategory.Other)]
    [InlineData("FailedOperation.NoFreeAmount", TranslationErrorCategory.Quota)]
    [InlineData("FailedOperation.UserNotRegistered", TranslationErrorCategory.NotEnabled)]
    [InlineData("RequestLimitExceeded", TranslationErrorCategory.RateLimit)]
    [InlineData("InternalError", TranslationErrorCategory.Other)]
    public void Tencent_errors(string code, TranslationErrorCategory category)
    {
        var e = MachineTranslationProtocol.TencentError(200, "{\"Response\":{\"Error\":{\"Code\":\"" + code + "\",\"Message\":\"m\"},\"RequestId\":\"x\"}}");
        Assert.NotNull(e);
        Assert.Equal(category, e.Category);
        Assert.StartsWith(code, e.Message);
    }
}
