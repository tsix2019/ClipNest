using System.Buffers;
using System.Text;
using System.Text.Json;

namespace ClipNest.Core.Ai;

/// <summary>A chat message. <paramref name="ImagePng"/> is sent as an inline image (vision models only).</summary>
public sealed record ChatMessage(string Role, string Text, byte[]? ImagePng = null)
{
    public static ChatMessage System(string text) => new("system", text);

    public static ChatMessage User(string text, byte[]? imagePng = null) => new("user", text, imagePng);

    public static ChatMessage Assistant(string text) => new("assistant", text);
}

/// <summary>One parsed line of a streamed (server-sent events) chat completion.</summary>
public readonly record struct StreamEvent(string? Delta, bool Done, string? Error);

/// <summary>
/// The OpenAI-compatible <c>/chat/completions</c> wire format, which DeepSeek, Qwen (DashScope), Kimi, Zhipu,
/// OpenRouter, Ollama and others accept. Written with <see cref="Utf8JsonWriter"/> / <see cref="JsonDocument"/>,
/// so it needs no reflection (Native AOT).
/// </summary>
public static class AiProtocol
{
    /// <summary>The endpoint for a base URL such as "https://api.deepseek.com/v1" (a full URL is kept as is).</summary>
    public static Uri ChatUrl(string baseUrl)
    {
        var b = baseUrl.Trim().TrimEnd('/');
        if (!b.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)) b += "/chat/completions";
        return new Uri(b);
    }

    /// <summary>The model list endpoint for a base URL ("…/v1" → "…/v1/models").</summary>
    public static Uri ModelsUrl(string baseUrl)
    {
        var b = baseUrl.Trim().TrimEnd('/');
        if (b.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)) b = b[..^"/chat/completions".Length];
        return new Uri(b + "/models");
    }

    /// <summary>Model ids from a <c>/models</c> answer ({"data":[{"id":…}]}, or Ollama's {"models":[{"name":…}]}).</summary>
    public static List<string> ParseModels(string json)
    {
        var ids = new List<string>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            JsonElement list;
            if (root.ValueKind == JsonValueKind.Array) list = root;
            else if (root.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Array) list = d;
            else if (root.TryGetProperty("models", out var m) && m.ValueKind == JsonValueKind.Array) list = m;
            else return ids;
            foreach (var item in list.EnumerateArray())
            {
                string? id = item.ValueKind == JsonValueKind.String ? item.GetString()
                    : item.TryGetProperty("id", out var i) && i.ValueKind == JsonValueKind.String ? i.GetString()
                    : item.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString()
                    : null;
                if (!string.IsNullOrWhiteSpace(id) && !ids.Contains(id)) ids.Add(id);
            }
        }
        catch (JsonException)
        {
        }
        ids.Sort(StringComparer.OrdinalIgnoreCase);
        return ids;
    }

    public static string BuildRequest(string model, IEnumerable<ChatMessage> messages, bool stream, double? temperature = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            w.WriteString("model", model);
            w.WriteBoolean("stream", stream);
            if (temperature is { } t) w.WriteNumber("temperature", t);
            w.WriteStartArray("messages");
            foreach (var m in messages)
            {
                w.WriteStartObject();
                w.WriteString("role", m.Role);
                if (m.ImagePng is { Length: > 0 } png)
                {
                    w.WriteStartArray("content");
                    w.WriteStartObject();
                    w.WriteString("type", "image_url");
                    w.WriteStartObject("image_url");
                    w.WriteString("url", "data:image/png;base64," + Convert.ToBase64String(png));
                    w.WriteEndObject();
                    w.WriteEndObject();
                    w.WriteStartObject();
                    w.WriteString("type", "text");
                    w.WriteString("text", m.Text);
                    w.WriteEndObject();
                    w.WriteEndArray();
                }
                else
                {
                    w.WriteString("content", m.Text);
                }
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Parses one SSE line ("data: {...}"). Lines that carry nothing return an empty event.</summary>
    public static StreamEvent ParseStreamLine(string line)
    {
        if (!line.StartsWith("data:", StringComparison.Ordinal)) return default;
        var data = line[5..].Trim();
        if (data == "[DONE]") return new StreamEvent(null, true, null);
        if (data.Length == 0) return default;
        try
        {
            using var doc = JsonDocument.Parse(data);
            var root = doc.RootElement;
            if (ErrorMessage(root) is { } error) return new StreamEvent(null, true, error);
            if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
                return default;
            var choice = choices[0];
            string? delta = null;
            if (choice.TryGetProperty("delta", out var d) && d.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String)
                delta = c.GetString();
            var finished = choice.TryGetProperty("finish_reason", out var f) && f.ValueKind == JsonValueKind.String;
            return new StreamEvent(delta, finished, null);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    /// <summary>The answer text of a non-streamed completion, or null.</summary>
    public static string? ParseCompletion(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array && choices.GetArrayLength() > 0
                && choices[0].TryGetProperty("message", out var m) && m.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String)
                return c.GetString();
        }
        catch (JsonException)
        {
        }
        return null;
    }

    /// <summary>The "error.message" of an error response body, if it is one.</summary>
    public static string? ParseError(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return ErrorMessage(doc.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ErrorMessage(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("error", out var e)) return null;
        if (e.ValueKind == JsonValueKind.String) return e.GetString();
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String) return m.GetString();
        return e.ToString();
    }
}
