using System.Net.Http.Headers;
using System.Text;
using ClipNest.Core.Ai;

namespace ClipNest.Platform.Ai;

/// <summary>Screenshot translation through the user's AI model (prompt with numbered paragraphs, JSON array reply).</summary>
public sealed class LlmTranslationEngine(AiClient client, AiEndpoint endpoint) : ITranslationEngine
{
    public string Id => TranslationEngines.Ai;
    public string Host => endpoint.Host;
    public bool IsGenerativeAi => true;

    public async Task<IReadOnlyList<string>> TranslateAsync(IReadOnlyList<string> paragraphs, string targetLanguage, CancellationToken ct)
    {
        var reply = await client.CompleteAsync(endpoint, Translation.Prompt(paragraphs, targetLanguage), ct);
        return Translation.ParseReply(reply, paragraphs.Count) ?? throw new AiException(AiErrorKind.BadReply, reply.Length > 200 ? reply[..200] : reply);
    }
}

/// <summary>
/// A machine translation API called with the user's own key. Blank paragraphs are kept as is, the rest are sent in
/// batches within the service's limits, and the result lines up 1:1 with the input. Each request has its own
/// <see cref="RequestTimeout"/>. Keys and signatures never go into exceptions or logs.
/// </summary>
public abstract class MachineTranslationEngine(HttpClient http, TimeSpan minInterval) : ITranslationEngine
{
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);

    private DateTime _lastRequest = DateTime.MinValue;

    public abstract string Id { get; }
    public abstract string Host { get; }
    public bool IsGenerativeAi => false;

    protected abstract int MaxItems { get; }
    protected abstract int MaxChars { get; }

    /// <summary>An HttpClient for the engines (no overall timeout: each request has its own).</summary>
    public static HttpClient CreateHttpClient(HttpMessageHandler? handler = null)
    {
        var http = handler is null
            ? new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
            : new HttpClient(handler);
        http.Timeout = Timeout.InfiniteTimeSpan;
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ClipNest");
        return http;
    }

    public async Task<IReadOnlyList<string>> TranslateAsync(IReadOnlyList<string> paragraphs, string targetLanguage, CancellationToken ct)
    {
        var code = TranslationEngines.LanguageCode(Id, targetLanguage);
        var result = paragraphs.ToArray();
        var indices = new List<int>();
        var texts = new List<string>();
        for (var i = 0; i < paragraphs.Count; i++)
        {
            var t = paragraphs[i].Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (t.Length == 0) continue;
            indices.Add(i);
            texts.Add(t);
        }
        foreach (var (start, count) in TranslationEngines.Batches(texts, MaxItems, MaxChars))
        {
            var batch = texts.GetRange(start, count);
            var translated = await TranslateBatchAsync(batch, code, ct);
            if (translated.Count != batch.Count)
                throw new AiException(AiErrorKind.BadReply, $"{Id}: {translated.Count} results for {batch.Count} paragraphs");
            for (var j = 0; j < count; j++) result[indices[start + j]] = translated[j];
        }
        return result;
    }

    /// <summary>Translates non-blank, single-line texts that fit one request.</summary>
    protected abstract Task<IReadOnlyList<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string code, CancellationToken ct);

    /// <summary>
    /// Sends a request and returns the body. <paramref name="error"/> reads a failure from the status and body (some
    /// services answer errors with HTTP 200); a non-success status it does not recognize is a server error.
    /// </summary>
    protected async Task<string> SendAsync(Func<HttpRequestMessage> build, Func<int, string, TranslationError?> error, CancellationToken ct)
    {
        if (minInterval > TimeSpan.Zero)
        {
            var wait = _lastRequest + minInterval - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
        }
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(RequestTimeout);
        using var request = build();
        HttpResponseMessage response;
        try
        {
            _lastRequest = DateTime.UtcNow;
            response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cts.Token);
        }
        catch (HttpRequestException e)
        {
            throw new AiException(AiErrorKind.Network, e.Message);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new AiException(AiErrorKind.Timeout, "timeout");
        }
        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            var status = (int)response.StatusCode;
            if (error(status, body) is { } e) throw ToException(e);
            if (!response.IsSuccessStatusCode) throw new AiException(AiErrorKind.Server, $"HTTP {status}");
            return body;
        }
    }

    /// <summary>Error answers of services that use HTTP status codes (nothing to read from a success).</summary>
    protected static Func<int, string, TranslationError?> OnFailure(Func<int, string, TranslationError> read) =>
        (status, body) => status is >= 200 and < 300 ? null : read(status, body);

    public static AiException ToException(TranslationError e) => new(e.Category switch
    {
        TranslationErrorCategory.Auth => AiErrorKind.Unauthorized,
        TranslationErrorCategory.Quota => AiErrorKind.QuotaExceeded,
        TranslationErrorCategory.RateLimit => AiErrorKind.RateLimited,
        TranslationErrorCategory.NotEnabled => AiErrorKind.ServiceNotEnabled,
        _ => AiErrorKind.Server,
    }, e.Message);

    protected static AiException BadReply(string body) => new(AiErrorKind.BadReply, body.Length > 200 ? body[..200] : body);

    protected static HttpContent JsonContent(string json, string contentType = "application/json")
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(json));
        content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        return content;
    }
}

/// <summary>Microsoft Azure AI Translator, Translate v3: an array of up to 1000 texts / 50,000 characters per request.</summary>
public sealed class AzureTranslationEngine(HttpClient http, string key, string region) : MachineTranslationEngine(http, TimeSpan.Zero)
{
    public override string Id => TranslationEngines.Azure;
    public override string Host => TranslationEngines.Host(Id);
    protected override int MaxItems => 1000;
    protected override int MaxChars => 50_000;

    protected override async Task<IReadOnlyList<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string code, CancellationToken ct)
    {
        var body = await SendAsync(() =>
        {
            var r = new HttpRequestMessage(HttpMethod.Post, MachineTranslationProtocol.AzureUrl(code))
            {
                Content = JsonContent(MachineTranslationProtocol.AzureBody(texts)),
            };
            r.Headers.TryAddWithoutValidation("Ocp-Apim-Subscription-Key", key.Trim());
            if (region.Trim() is { Length: > 0 } reg && !reg.Equals("global", StringComparison.OrdinalIgnoreCase))
                r.Headers.TryAddWithoutValidation("Ocp-Apim-Subscription-Region", reg);
            return r;
        }, OnFailure(MachineTranslationProtocol.AzureError), ct);
        return MachineTranslationProtocol.AzureParse(body) ?? throw BadReply(body);
    }
}

/// <summary>DeepL API v2: up to 50 texts per request; Free keys (":fx") go to api-free.deepl.com.</summary>
public sealed class DeepLTranslationEngine(HttpClient http, string key) : MachineTranslationEngine(http, TimeSpan.Zero)
{
    public override string Id => TranslationEngines.DeepL;
    public override string Host => TranslationEngines.DeepLHost(key);
    protected override int MaxItems => 50;
    protected override int MaxChars => 30_000; // request bodies are limited to 128 KiB

    protected override async Task<IReadOnlyList<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string code, CancellationToken ct)
    {
        var body = await SendAsync(() =>
        {
            var r = new HttpRequestMessage(HttpMethod.Post, MachineTranslationProtocol.DeepLUrl(key))
            {
                Content = JsonContent(MachineTranslationProtocol.DeepLBody(texts, code)),
            };
            r.Headers.TryAddWithoutValidation("Authorization", "DeepL-Auth-Key " + key.Trim());
            return r;
        }, OnFailure(MachineTranslationProtocol.DeepLError), ct);
        return MachineTranslationProtocol.DeepLParse(body) ?? throw BadReply(body);
    }
}

/// <summary>Google Cloud Translation Basic (v2) with an API key: up to 128 texts, ~5,000 characters per request.</summary>
public sealed class GoogleTranslationEngine(HttpClient http, string key) : MachineTranslationEngine(http, TimeSpan.Zero)
{
    public override string Id => TranslationEngines.Google;
    public override string Host => TranslationEngines.Host(Id);
    protected override int MaxItems => 128;
    protected override int MaxChars => 5_000;

    protected override async Task<IReadOnlyList<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string code, CancellationToken ct)
    {
        var body = await SendAsync(() =>
        {
            var r = new HttpRequestMessage(HttpMethod.Post, MachineTranslationProtocol.GoogleUrl)
            {
                Content = JsonContent(MachineTranslationProtocol.GoogleBody(texts, code)),
            };
            r.Headers.TryAddWithoutValidation("X-goog-api-key", key.Trim()); // not in the URL, so it can't leak into a log
            return r;
        }, OnFailure(MachineTranslationProtocol.GoogleError), ct);
        return MachineTranslationProtocol.GoogleParse(body) ?? throw BadReply(body);
    }
}

/// <summary>
/// Baidu Translate (通用文本翻译): paragraphs joined with '\n' in one q (≤1000 characters, the standard plan's limit) and
/// one trans_result entry per line. When the count does not match, each paragraph is sent alone. The standard plan
/// allows one request per second, so requests are spaced.
/// </summary>
public sealed class BaiduTranslationEngine(HttpClient http, string appId, string secret, TimeSpan? minInterval = null)
    : MachineTranslationEngine(http, minInterval ?? TimeSpan.FromMilliseconds(1100))
{
    public override string Id => TranslationEngines.Baidu;
    public override string Host => TranslationEngines.Host(Id);
    protected override int MaxItems => 100;
    protected override int MaxChars => 1000;

    protected override async Task<IReadOnlyList<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string code, CancellationToken ct)
    {
        var joined = await RequestAsync(string.Join('\n', texts), code, ct);
        if (joined.Length == texts.Count || texts.Count == 1) return joined;
        var result = new List<string>(texts.Count);
        foreach (var t in texts)
        {
            var one = await RequestAsync(t, code, ct);
            result.Add(string.Join(' ', one));
        }
        return result;
    }

    private async Task<string[]> RequestAsync(string q, string code, CancellationToken ct)
    {
        var salt = Random.Shared.Next(10_000_000, int.MaxValue).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var body = await SendAsync(() => new HttpRequestMessage(HttpMethod.Post, MachineTranslationProtocol.BaiduUrl)
        {
            Content = new FormUrlEncodedContent(MachineTranslationProtocol.BaiduForm(appId.Trim(), secret.Trim(), q, code, salt)),
        }, MachineTranslationProtocol.BaiduError, ct);
        return MachineTranslationProtocol.BaiduParse(body) ?? throw BadReply(body);
    }
}

/// <summary>
/// Tencent Cloud Machine Translation TextTranslateBatch (API 3.0, TC3-HMAC-SHA256 signed): the texts of one request
/// must total under 2000 characters; 5 requests per second.
/// </summary>
public sealed class TencentTranslationEngine(HttpClient http, string secretId, string secretKey, string region, Func<DateTimeOffset>? clock = null)
    : MachineTranslationEngine(http, TimeSpan.FromMilliseconds(220))
{
    public override string Id => TranslationEngines.Tencent;
    public override string Host => MachineTranslationProtocol.TencentHost;
    protected override int MaxItems => 100;
    protected override int MaxChars => 1800;

    protected override async Task<IReadOnlyList<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string code, CancellationToken ct)
    {
        var payload = MachineTranslationProtocol.TencentBody(texts, code);
        var body = await SendAsync(() =>
        {
            var timestamp = (clock ?? (() => DateTimeOffset.UtcNow))().ToUnixTimeSeconds();
            var r = new HttpRequestMessage(HttpMethod.Post, "https://" + MachineTranslationProtocol.TencentHost + "/")
            {
                Content = JsonContent(payload, MachineTranslationProtocol.TencentContentType),
            };
            r.Headers.TryAddWithoutValidation("Authorization", TranslationSigning.Tc3Authorization(secretId.Trim(), secretKey.Trim(),
                MachineTranslationProtocol.TencentService, MachineTranslationProtocol.TencentHost, MachineTranslationProtocol.TencentBatchAction,
                MachineTranslationProtocol.TencentContentType, payload, timestamp));
            r.Headers.TryAddWithoutValidation("X-TC-Action", MachineTranslationProtocol.TencentBatchAction);
            r.Headers.TryAddWithoutValidation("X-TC-Version", MachineTranslationProtocol.TencentVersion);
            r.Headers.TryAddWithoutValidation("X-TC-Timestamp", timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            r.Headers.TryAddWithoutValidation("X-TC-Region", region.Trim().Length > 0 ? region.Trim() : TranslationEngines.DefaultTencentRegion);
            return r;
        }, MachineTranslationProtocol.TencentError, ct);
        return MachineTranslationProtocol.TencentParse(body) ?? throw BadReply(body);
    }
}
