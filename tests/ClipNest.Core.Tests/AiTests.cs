using System.Text.Json;
using ClipNest.Core.Ai;
using ClipNest.Core.Capture;

namespace ClipNest.Core.Tests;

public class AiProtocolTests
{
    [Theory]
    [InlineData("https://api.deepseek.com/v1", "https://api.deepseek.com/v1/chat/completions")]
    [InlineData("https://api.deepseek.com/v1/", "https://api.deepseek.com/v1/chat/completions")]
    [InlineData("http://localhost:11434/v1/chat/completions", "http://localhost:11434/v1/chat/completions")]
    public void Chat_url(string baseUrl, string expected) => Assert.Equal(expected, AiProtocol.ChatUrl(baseUrl).ToString());

    [Fact]
    public void Request_with_text_and_image()
    {
        var json = AiProtocol.BuildRequest("qwen-vl-max", [ChatMessage.System("be brief"), ChatMessage.User("what is this?", [1, 2, 3])], stream: true);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal("qwen-vl-max", root.GetProperty("model").GetString());
        Assert.True(root.GetProperty("stream").GetBoolean());
        var messages = root.GetProperty("messages");
        Assert.Equal("be brief", messages[0].GetProperty("content").GetString());
        var parts = messages[1].GetProperty("content");
        Assert.Equal("data:image/png;base64,AQID", parts[0].GetProperty("image_url").GetProperty("url").GetString());
        Assert.Equal("what is this?", parts[1].GetProperty("text").GetString());
    }

    [Fact]
    public void Stream_lines()
    {
        Assert.Equal("Hel", AiProtocol.ParseStreamLine("data: {\"choices\":[{\"delta\":{\"content\":\"Hel\"}}]}").Delta);
        Assert.True(AiProtocol.ParseStreamLine("data: [DONE]").Done);
        Assert.True(AiProtocol.ParseStreamLine("data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"stop\"}]}").Done);
        Assert.Equal(default, AiProtocol.ParseStreamLine(": keep-alive"));
        Assert.Equal(default, AiProtocol.ParseStreamLine("data: {not json"));
        var error = AiProtocol.ParseStreamLine("data: {\"error\":{\"message\":\"bad key\"}}");
        Assert.Equal("bad key", error.Error);
        Assert.True(error.Done);
    }

    [Fact]
    public void Completion_and_error_bodies()
    {
        Assert.Equal("ok", AiProtocol.ParseCompletion("{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"ok\"}}]}"));
        Assert.Null(AiProtocol.ParseCompletion("{}"));
        Assert.Equal("Invalid API key", AiProtocol.ParseError("{\"error\":{\"message\":\"Invalid API key\",\"type\":\"auth\"}}"));
        Assert.Equal("quota", AiProtocol.ParseError("{\"error\":\"quota\"}"));
        Assert.Null(AiProtocol.ParseError("<html>"));
    }
}

public class TranslationTests
{
    private static OcrLine Line(int x, int y, int h, string text) =>
        new([new OcrWord(text, new RectI(x, y, text.Length * h / 2, h))]);

    [Fact]
    public void Lines_group_into_paragraphs()
    {
        IReadOnlyList<OcrLine> lines =
        [
            Line(10, 10, 20, "Title"),
            Line(10, 60, 14, "First paragraph line one"),
            Line(10, 78, 14, "continues here"),
            Line(10, 130, 14, "Second paragraph"),
            Line(400, 60, 14, "side column"),
        ];
        var blocks = Translation.Group(lines);
        Assert.Equal(4, blocks.Count);
        Assert.Equal("First paragraph line one continues here", blocks.Single(b => b.Lines.Count == 2).Text);
    }

    [Fact]
    public void Cjk_lines_join_without_spaces() =>
        Assert.Equal("剪贴板历史很好用", new OcrParagraph([Line(0, 0, 14, "剪贴板历史"), Line(0, 16, 14, "很好用")]).Text);

    [Theory]
    [InlineData("auto", "Hello world", "Simplified Chinese")]
    [InlineData("auto", "你好世界 hi", "English")]
    [InlineData("Japanese", "Hello", "Japanese")]
    public void Target_language(string setting, string sample, string expected) =>
        Assert.Equal(expected, Translation.TargetLanguage(setting, sample));

    [Fact]
    public void Prompt_numbers_the_paragraphs()
    {
        var messages = Translation.Prompt(["Hello", "Bye\nnow"], "Simplified Chinese");
        Assert.Equal("system", messages[0].Role);
        Assert.Contains("Simplified Chinese", messages[0].Text);
        Assert.Equal("1. Hello\n2. Bye now\n", messages[1].Text.Replace("\r\n", "\n"));
    }

    [Theory]
    [InlineData("[\"你好\", \"再见\"]")]
    [InlineData("```json\n[\"你好\", \"再见\"]\n```")]
    [InlineData("Here you go: [\"你好\",\"再见\"]")]
    [InlineData("1. 你好\n2. 再见")]
    public void Reply_parsing(string reply) => Assert.Equal(new[] { "你好", "再见" }, Translation.ParseReply(reply, 2));

    [Fact]
    public void Reply_with_the_wrong_count_is_rejected() => Assert.Null(Translation.ParseReply("[\"only one\"]", 2));

    [Fact]
    public void Background_is_the_median_around_the_box()
    {
        const int w = 20, h = 20;
        var px = new byte[w * h * 4];
        for (var i = 0; i < px.Length; i += 4) { px[i] = 10; px[i + 1] = 20; px[i + 2] = 30; px[i + 3] = 255; }
        px[(7 * w + 7) * 4 + 2] = 255; // one odd pixel on the ring
        Assert.Equal(((byte)30, (byte)20, (byte)10), Translation.Background(px, w, h, new RectI(9, 9, 4, 4)));
    }
}
