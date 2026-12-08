using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using ClipNest.Core.Ai;

namespace ClipNest.Platform.Ai;

/// <summary>Where requests go: an OpenAI-compatible base URL, the user's key (may be empty for local servers) and a model.</summary>
public sealed record AiEndpoint(string BaseUrl, string Key, string Model)
{
    public bool IsComplete => BaseUrl.Length > 0 && Model.Length > 0 && Uri.TryCreate(BaseUrl.Trim(), UriKind.Absolute, out _);

    /// <summary>Host shown in the privacy notice.</summary>
    public string Host => Uri.TryCreate(BaseUrl.Trim(), UriKind.Absolute, out var u) ? u.Host : BaseUrl;
}

public enum AiErrorKind
{
    Network,
    Unauthorized,
    NotFound,
    RateLimited,
    ImageNotSupported,
    BadReply,
    Server,
    Timeout,

    /// <summary>A translation service's free quota or balance is used up.</summary>
    QuotaExceeded,

    /// <summary>The translation service (or its billing) is not enabled for the account.</summary>
    ServiceNotEnabled,
}

public sealed class AiException(AiErrorKind kind, string detail) : Exception(detail)
{
    public AiErrorKind Kind { get; } = kind;
}

/// <summary>Chat completions against an OpenAI-compatible API, streamed or in one piece.</summary>
public sealed class AiClient : IDisposable
{
    private readonly HttpClient _http;

    public AiClient(HttpMessageHandler? handler = null)
    {
        _http = handler is null
            ? new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
            : new HttpClient(handler);
        _http.Timeout = Timeout.InfiniteTimeSpan; // callers pass cancellation tokens with their own deadlines
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("ClipNest");
    }

    private static HttpRequestMessage Request(AiEndpoint endpoint, IEnumerable<ChatMessage> messages, bool stream)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, AiProtocol.ChatUrl(endpoint.BaseUrl))
        {
            Content = new StringContent(AiProtocol.BuildRequest(endpoint.Model, messages, stream), Encoding.UTF8, "application/json"),
        };
        if (endpoint.Key.Length > 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", endpoint.Key.Trim());
        if (stream) request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        return request;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (HttpRequestException e)
        {
            throw new AiException(AiErrorKind.Network, e.Message);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new AiException(AiErrorKind.Timeout, "timeout");
        }
        if (response.IsSuccessStatusCode) return response;

        var body = await response.Content.ReadAsStringAsync(ct);
        var detail = AiProtocol.ParseError(body) ?? $"{(int)response.StatusCode} {response.ReasonPhrase}";
        var status = response.StatusCode;
        response.Dispose();
        throw new AiException(Classify(status, detail), detail);
    }

    /// <summary>Maps an HTTP failure to something the user can act on.</summary>
    public static AiErrorKind Classify(HttpStatusCode status, string detail) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => AiErrorKind.Unauthorized,
        HttpStatusCode.NotFound => AiErrorKind.NotFound,
        HttpStatusCode.TooManyRequests or HttpStatusCode.PaymentRequired => AiErrorKind.RateLimited,
        HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity when
            detail.Contains("image", StringComparison.OrdinalIgnoreCase) || detail.Contains("vision", StringComparison.OrdinalIgnoreCase)
            || detail.Contains("multimodal", StringComparison.OrdinalIgnoreCase) => AiErrorKind.ImageNotSupported,
        _ => AiErrorKind.Server,
    };

    /// <summary>Streams the answer as it is generated.</summary>
    public async IAsyncEnumerable<string> StreamAsync(AiEndpoint endpoint, IReadOnlyList<ChatMessage> messages,
        [EnumeratorCancellation] CancellationToken ct)
    {
        using var request = Request(endpoint, messages, stream: true);
        using var response = await SendAsync(request, ct);

        // Some servers ignore "stream" and answer in one piece.
        if (response.Content.Headers.ContentType?.MediaType is "application/json")
        {
            var json = await response.Content.ReadAsStringAsync(ct);
            yield return AiProtocol.ParseCompletion(json) ?? throw new AiException(AiErrorKind.BadReply, json.Length > 200 ? json[..200] : json);
            yield break;
        }

        using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            var ev = AiProtocol.ParseStreamLine(line);
            if (ev.Error is { } error) throw new AiException(AiErrorKind.Server, error);
            if (!string.IsNullOrEmpty(ev.Delta)) yield return ev.Delta;
            if (ev.Done) yield break;
        }
    }

    /// <summary>The whole answer at once (translation, connection test).</summary>
    public async Task<string> CompleteAsync(AiEndpoint endpoint, IReadOnlyList<ChatMessage> messages, CancellationToken ct)
    {
        using var request = Request(endpoint, messages, stream: false);
        using var response = await SendAsync(request, ct);
        var json = await response.Content.ReadAsStringAsync(ct);
        return AiProtocol.ParseCompletion(json) ?? throw new AiException(AiErrorKind.BadReply, json.Length > 200 ? json[..200] : json);
    }

    /// <summary>The models the service offers (GET /models), sorted; empty when it has no such list.</summary>
    public async Task<List<string>> ListModelsAsync(AiEndpoint endpoint, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, AiProtocol.ModelsUrl(endpoint.BaseUrl));
        if (endpoint.Key.Length > 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", endpoint.Key.Trim());
        using var response = await SendAsync(request, ct);
        return AiProtocol.ParseModels(await response.Content.ReadAsStringAsync(ct));
    }

    public void Dispose() => _http.Dispose();
}
