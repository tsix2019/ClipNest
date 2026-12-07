using System.Net;
using System.Text;
using ClipNest.Core.Ai;
using ClipNest.Core.Capture;
using ClipNest.Platform.Ai;
using ClipNest.Platform.Capture;

namespace ClipNest.Platform.Tests;

public class AiClientTests
{
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? Last { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Last = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return respond(request);
        }
    }

    private static readonly AiEndpoint Endpoint = new("https://api.example.com/v1", "sk-test", "test-model");

    private static HttpResponseMessage Sse(params string[] lines) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(string.Join("\n", lines) + "\n", Encoding.UTF8, "text/event-stream"),
    };

    [Fact]
    public async Task Streams_deltas_with_the_key_and_model()
    {
        var handler = new FakeHandler(_ => Sse(
            "data: {\"choices\":[{\"delta\":{\"content\":\"Hel\"}}]}",
            "",
            "data: {\"choices\":[{\"delta\":{\"content\":\"lo\"}}]}",
            "data: [DONE]"));
        using var client = new AiClient(handler);
        var parts = new List<string>();
        await foreach (var d in client.StreamAsync(Endpoint, [ChatMessage.User("hi")], CancellationToken.None)) parts.Add(d);
        Assert.Equal(new[] { "Hel", "lo" }, parts);
        Assert.Equal("https://api.example.com/v1/chat/completions", handler.Last!.RequestUri!.ToString());
        Assert.Equal("Bearer sk-test", handler.Last.Headers.Authorization!.ToString());
        Assert.Contains("\"model\":\"test-model\"", handler.LastBody);
    }

    [Fact]
    public async Task Json_answer_to_a_stream_request_still_works()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"choices\":[{\"message\":{\"content\":\"whole\"}}]}", Encoding.UTF8, "application/json"),
        });
        using var client = new AiClient(handler);
        var parts = new List<string>();
        await foreach (var d in client.StreamAsync(Endpoint, [ChatMessage.User("hi")], CancellationToken.None)) parts.Add(d);
        Assert.Equal(new[] { "whole" }, parts);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "{\"error\":{\"message\":\"bad key\"}}", AiErrorKind.Unauthorized)]
    [InlineData(HttpStatusCode.NotFound, "{\"error\":{\"message\":\"model not found\"}}", AiErrorKind.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests, "{}", AiErrorKind.RateLimited)]
    [InlineData(HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"image input is not supported\"}}", AiErrorKind.ImageNotSupported)]
    [InlineData(HttpStatusCode.InternalServerError, "oops", AiErrorKind.Server)]
    public async Task Errors_are_classified(HttpStatusCode status, string body, AiErrorKind expected)
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(status) { Content = new StringContent(body) });
        using var client = new AiClient(handler);
        var e = await Assert.ThrowsAsync<AiException>(() => client.CompleteAsync(Endpoint, [ChatMessage.User("hi")], CancellationToken.None));
        Assert.Equal(expected, e.Kind);
    }

    [Fact]
    public async Task Complete_returns_the_message()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"choices\":[{\"message\":{\"content\":\"[\\\"你好\\\"]\"}}]}", Encoding.UTF8, "application/json"),
        });
        using var client = new AiClient(handler);
        Assert.Equal("[\"你好\"]", await client.CompleteAsync(Endpoint, [ChatMessage.User("hi")], CancellationToken.None));
        Assert.DoesNotContain("\"stream\":true", handler.LastBody);
    }

    [Fact]
    public async Task Lists_models_with_the_key()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"data\":[{\"id\":\"b-model\"},{\"id\":\"a-model\"}]}", Encoding.UTF8, "application/json"),
        });
        using var client = new AiClient(handler);
        var models = await client.ListModelsAsync(Endpoint, CancellationToken.None);
        Assert.Equal(new[] { "a-model", "b-model" }, models);
        Assert.Equal(HttpMethod.Get, handler.Last!.Method);
        Assert.Equal("https://api.example.com/v1/models", handler.Last.RequestUri!.ToString());
        Assert.Equal("Bearer sk-test", handler.Last.Headers.Authorization!.ToString());
    }

    [Fact]
    public void Secrets_round_trip_and_garbage_is_empty()
    {
        var p = SecretStore.Protect("sk-123 密钥");
        Assert.NotEqual("sk-123 密钥", p);
        Assert.Equal("sk-123 密钥", SecretStore.Unprotect(p));
        Assert.Equal("", SecretStore.Unprotect("not base64!"));
        Assert.Equal("", SecretStore.Protect(""));
    }
}

public class TranslationRendererTests
{
    [Fact]
    public void Covers_the_original_text_with_its_background()
    {
        const int w = 300, h = 80;
        var px = new byte[w * h * 4];
        for (var i = 0; i < px.Length; i += 4) { px[i] = 240; px[i + 1] = 240; px[i + 2] = 240; px[i + 3] = 255; }
        // "Text": a dark bar where the original line was.
        for (var y = 20; y < 40; y++)
        for (var x = 20; x < 200; x++)
        {
            var i = (y * w + x) * 4;
            px[i] = px[i + 1] = px[i + 2] = 20;
        }
        var line = new OcrLine([new OcrWord("Hello", new RectI(20, 20, 180, 20))]);
        var result = TranslationRenderer.Render(new PinImage(px, w, h), [new OcrParagraph([line])], ["你好"]);
        Assert.Equal(w * h * 4, result.Bgra.Length);
        // Somewhere far right inside the old bar the dark pixels are gone (covered by the background, no glyph there).
        var j = (30 * w + 190) * 4;
        Assert.True(result.Bgra[j] > 200, result.Bgra[j].ToString());
    }
}
