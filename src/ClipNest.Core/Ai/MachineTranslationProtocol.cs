using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ClipNest.Core.Ai;

/// <summary>
/// Request bodies and answers of the machine translation APIs, written with <see cref="Utf8JsonWriter"/> and read with
/// <see cref="JsonDocument"/> (no reflection, Native AOT). Parsers return null when the answer is not what was expected.
/// </summary>
public static class MachineTranslationProtocol
{
    private static string Json(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        // Relaxed escaping keeps CJK text as UTF-8 instead of \u escapes (a third of the size); the body never goes into HTML.
        using (var w = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping })) write(w);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static JsonDocument? TryParse(string json)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.ValueKind is JsonValueKind.Number ? v.GetRawText() : null
            : null;

    private static string Short(string body) => body.Length > 200 ? body[..200] : body;

    private static TranslationErrorCategory ByStatus(int status) => status switch
    {
        401 or 403 => TranslationErrorCategory.Auth,
        429 => TranslationErrorCategory.RateLimit,
        _ => TranslationErrorCategory.Other,
    };

    // ---------- Microsoft Azure AI Translator (v3) ----------

    /// <summary>POST https://api.cognitive.microsofttranslator.com/translate?api-version=3.0&amp;to=…</summary>
    public static string AzureUrl(string to) => "https://api.cognitive.microsofttranslator.com/translate?api-version=3.0&to=" + Uri.EscapeDataString(to);

    /// <summary>[{"Text":"…"},…]</summary>
    public static string AzureBody(IReadOnlyList<string> texts) => Json(w =>
    {
        w.WriteStartArray();
        foreach (var t in texts)
        {
            w.WriteStartObject();
            w.WriteString("Text", t);
            w.WriteEndObject();
        }
        w.WriteEndArray();
    });

    /// <summary>[{"translations":[{"text":"…","to":"…"}]},…] → texts.</summary>
    public static string[]? AzureParse(string json)
    {
        using var doc = TryParse(json);
        if (doc?.RootElement is not { ValueKind: JsonValueKind.Array } root) return null;
        var result = new List<string>();
        foreach (var item in root.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("translations", out var tr) || tr.ValueKind != JsonValueKind.Array
                || tr.GetArrayLength() == 0 || Str(tr[0], "text") is not { } text)
                return null;
            result.Add(text);
        }
        return [.. result];
    }

    /// <summary>{"error":{"code":401000,"message":"…"}}; 403001 = free quota used up.</summary>
    public static TranslationError AzureError(int status, string body)
    {
        using var doc = TryParse(body);
        string? code = null, message = null;
        if (doc?.RootElement is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty("error", out var e))
        {
            code = Str(e, "code");
            message = Str(e, "message");
        }
        var category = code switch
        {
            "403001" => TranslationErrorCategory.Quota,
            _ when status == 429 => TranslationErrorCategory.RateLimit,
            _ => ByStatus(status),
        };
        return new TranslationError(category, message ?? $"HTTP {status} {Short(body)}");
    }

    // ---------- DeepL (v2) ----------

    /// <summary>POST https://api(-free).deepl.com/v2/translate</summary>
    public static string DeepLUrl(string key) => "https://" + TranslationEngines.DeepLHost(key) + "/v2/translate";

    /// <summary>{"text":[…],"target_lang":"…"}</summary>
    public static string DeepLBody(IReadOnlyList<string> texts, string target) => Json(w =>
    {
        w.WriteStartObject();
        w.WriteStartArray("text");
        foreach (var t in texts) w.WriteStringValue(t);
        w.WriteEndArray();
        w.WriteString("target_lang", target);
        w.WriteEndObject();
    });

    /// <summary>{"translations":[{"detected_source_language":"EN","text":"…"}]}</summary>
    public static string[]? DeepLParse(string json)
    {
        using var doc = TryParse(json);
        if (doc?.RootElement is not { ValueKind: JsonValueKind.Object } root || !root.TryGetProperty("translations", out var tr)
            || tr.ValueKind != JsonValueKind.Array)
            return null;
        var result = new List<string>();
        foreach (var item in tr.EnumerateArray())
        {
            if (Str(item, "text") is not { } text) return null;
            result.Add(text);
        }
        return [.. result];
    }

    /// <summary>403 = bad key, 456 = quota used up, 429 = too many requests; body {"message":"…"}.</summary>
    public static TranslationError DeepLError(int status, string body)
    {
        using var doc = TryParse(body);
        var message = doc?.RootElement is { ValueKind: JsonValueKind.Object } root ? Str(root, "message") : null;
        var category = status == 456 ? TranslationErrorCategory.Quota : ByStatus(status);
        return new TranslationError(category, message ?? $"HTTP {status} {Short(body)}");
    }

    // ---------- Google Cloud Translation (Basic, v2) ----------

    /// <summary>POST with the key in the X-goog-api-key header (so it never appears in a URL).</summary>
    public const string GoogleUrl = "https://translation.googleapis.com/language/translate/v2";

    /// <summary>{"q":[…],"target":"…","format":"text"}</summary>
    public static string GoogleBody(IReadOnlyList<string> texts, string target) => Json(w =>
    {
        w.WriteStartObject();
        w.WriteStartArray("q");
        foreach (var t in texts) w.WriteStringValue(t);
        w.WriteEndArray();
        w.WriteString("target", target);
        w.WriteString("format", "text");
        w.WriteEndObject();
    });

    /// <summary>{"data":{"translations":[{"translatedText":"…"}]}}</summary>
    public static string[]? GoogleParse(string json)
    {
        using var doc = TryParse(json);
        if (doc?.RootElement is not { ValueKind: JsonValueKind.Object } root || !root.TryGetProperty("data", out var data)
            || data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("translations", out var tr) || tr.ValueKind != JsonValueKind.Array)
            return null;
        var result = new List<string>();
        foreach (var item in tr.EnumerateArray())
        {
            if (Str(item, "translatedText") is not { } text) return null;
            result.Add(text);
        }
        return [.. result];
    }

    /// <summary>
    /// {"error":{"code":400,"message":"API key not valid…","status":"INVALID_ARGUMENT","details":[{"reason":"API_KEY_INVALID"}]}};
    /// 403 with SERVICE_DISABLED / BILLING_DISABLED when the API or billing is not enabled.
    /// </summary>
    public static TranslationError GoogleError(int status, string body)
    {
        using var doc = TryParse(body);
        string? message = null;
        var reasons = new List<string>();
        if (doc?.RootElement is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.Object)
        {
            message = Str(e, "message");
            if (Str(e, "status") is { } st) reasons.Add(st);
            foreach (var listName in new[] { "details", "errors" })
            {
                if (!e.TryGetProperty(listName, out var list) || list.ValueKind != JsonValueKind.Array) continue;
                foreach (var d in list.EnumerateArray())
                    if (Str(d, "reason") is { } r) reasons.Add(r);
            }
        }
        bool Has(string s) => reasons.Exists(r => r.Contains(s, StringComparison.OrdinalIgnoreCase))
                              || (message?.Contains(s, StringComparison.OrdinalIgnoreCase) ?? false);
        var category =
            Has("API_KEY_INVALID") || Has("API key not valid") || Has("API_KEY_SERVICE_BLOCKED") || Has("keyInvalid") ? TranslationErrorCategory.Auth
            : Has("SERVICE_DISABLED") || Has("BILLING_DISABLED") || Has("accessNotConfigured") || Has("has not been used") ? TranslationErrorCategory.NotEnabled
            : status == 429 || Has("RATE_LIMIT_EXCEEDED") || Has("rateLimitExceeded") ? TranslationErrorCategory.RateLimit
            : Has("RESOURCE_EXHAUSTED") || Has("dailyLimitExceeded") || Has("quotaExceeded") ? TranslationErrorCategory.Quota
            : ByStatus(status);
        return new TranslationError(category, message ?? $"HTTP {status} {Short(body)}");
    }

    // ---------- Baidu Translate (通用文本翻译) ----------

    public const string BaiduUrl = "https://fanyi-api.baidu.com/api/trans/vip/translate";

    /// <summary>The form fields of a request; <paramref name="q"/> holds the paragraphs joined with '\n'.</summary>
    public static List<KeyValuePair<string, string>> BaiduForm(string appId, string secret, string q, string to, string salt) =>
    [
        new("q", q),
        new("from", "auto"),
        new("to", to),
        new("appid", appId),
        new("salt", salt),
        new("sign", TranslationSigning.BaiduSign(appId, q, salt, secret)),
    ];

    /// <summary>{"from":"en","to":"zh","trans_result":[{"src":"…","dst":"…"}]} → dst per line. Null on an error answer.</summary>
    public static string[]? BaiduParse(string json)
    {
        using var doc = TryParse(json);
        if (doc?.RootElement is not { ValueKind: JsonValueKind.Object } root || !root.TryGetProperty("trans_result", out var tr)
            || tr.ValueKind != JsonValueKind.Array)
            return null;
        var result = new List<string>();
        foreach (var item in tr.EnumerateArray())
        {
            if (Str(item, "dst") is not { } text) return null;
            result.Add(text);
        }
        return [.. result];
    }

    /// <summary>{"error_code":"54001","error_msg":"Invalid Sign"} (HTTP 200); null when the body is not an error.</summary>
    public static TranslationError? BaiduError(int status, string body)
    {
        using var doc = TryParse(body);
        var root = doc?.RootElement;
        var code = root is { ValueKind: JsonValueKind.Object } r ? Str(r, "error_code") : null;
        if (code is null or "52000")
            return status is >= 200 and < 300 ? null : new TranslationError(ByStatus(status), $"HTTP {status} {Short(body)}");
        var message = (root is { ValueKind: JsonValueKind.Object } r2 ? Str(r2, "error_msg") : null) ?? "";
        var category = code switch
        {
            "52003" or "54001" => TranslationErrorCategory.Auth, // unauthorized user (wrong APPID) / invalid sign (wrong key)
            "54004" => TranslationErrorCategory.Quota, // account balance insufficient
            "54003" or "54005" => TranslationErrorCategory.RateLimit,
            "58002" or "90107" => TranslationErrorCategory.NotEnabled, // service turned off / verification not passed
            _ => TranslationErrorCategory.Other,
        };
        return new TranslationError(category, $"{code} {message}".Trim());
    }

    // ---------- Tencent Cloud Machine Translation (TMT, API 3.0) ----------

    public const string TencentHost = "tmt.tencentcloudapi.com";
    public const string TencentService = "tmt";
    public const string TencentVersion = "2018-03-21";
    public const string TencentBatchAction = "TextTranslateBatch";
    public const string TencentContentType = "application/json; charset=utf-8";

    /// <summary>{"Source":"auto","Target":"…","ProjectId":0,"SourceTextList":[…]}</summary>
    public static string TencentBody(IReadOnlyList<string> texts, string target) => Json(w =>
    {
        w.WriteStartObject();
        w.WriteString("Source", "auto");
        w.WriteString("Target", target);
        w.WriteNumber("ProjectId", 0);
        w.WriteStartArray("SourceTextList");
        foreach (var t in texts) w.WriteStringValue(t);
        w.WriteEndArray();
        w.WriteEndObject();
    });

    /// <summary>{"Response":{"TargetTextList":[…],"RequestId":"…"}}</summary>
    public static string[]? TencentParse(string json)
    {
        using var doc = TryParse(json);
        if (doc?.RootElement is not { ValueKind: JsonValueKind.Object } root || !root.TryGetProperty("Response", out var resp)
            || resp.ValueKind != JsonValueKind.Object || !resp.TryGetProperty("TargetTextList", out var list) || list.ValueKind != JsonValueKind.Array)
            return null;
        var result = new List<string>();
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String) return null;
            result.Add(item.GetString() ?? "");
        }
        return [.. result];
    }

    /// <summary>{"Response":{"Error":{"Code":"AuthFailure.SignatureFailure","Message":"…"}}} (HTTP 200); null when not an error.</summary>
    public static TranslationError? TencentError(int status, string body)
    {
        using var doc = TryParse(body);
        string? code = null, message = null;
        if (doc?.RootElement is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty("Response", out var resp)
            && resp.ValueKind == JsonValueKind.Object && resp.TryGetProperty("Error", out var e))
        {
            code = Str(e, "Code");
            message = Str(e, "Message");
        }
        if (code is null)
            return status is >= 200 and < 300 ? null : new TranslationError(ByStatus(status), $"HTTP {status} {Short(body)}");
        var category =
            code is "AuthFailure.SignatureExpire" ? TranslationErrorCategory.Other // the PC clock is off; the message says so
            : code.StartsWith("AuthFailure", StringComparison.Ordinal) || code.StartsWith("UnauthorizedOperation", StringComparison.Ordinal)
                ? TranslationErrorCategory.Auth
            : code is "FailedOperation.NoFreeAmount" or "FailedOperation.ServiceIsolate" or "LimitExceeded" ? TranslationErrorCategory.Quota
            : code is "FailedOperation.UserNotRegistered" or "FailedOperation.StopUsing" ? TranslationErrorCategory.NotEnabled
            : code.StartsWith("RequestLimitExceeded", StringComparison.Ordinal) ? TranslationErrorCategory.RateLimit
            : TranslationErrorCategory.Other;
        return new TranslationError(category, $"{code}: {message}");
    }
}
