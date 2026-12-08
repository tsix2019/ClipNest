using System.Text.Json;
using System.Text.Json.Serialization;
using ClipNest.Core.Launcher;

namespace ClipNest.Core.Tests;

public class LauncherQueryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);
    private static LauncherQuery P(string s) => LauncherQuery.Parse(s, Now, WebSearchEngine.Defaults());

    [Fact]
    public void Plain_text_searches_everything()
    {
        var q = P("  vs code ");
        Assert.Equal(LauncherMode.All, q.Mode);
        Assert.Equal("vs code", q.Text);
        Assert.False(q.IsEmpty);
        Assert.True(P("").IsEmpty);
    }

    [Theory]
    [InlineData("=1+2", LauncherMode.Calculator, "1+2")]
    [InlineData(">lock", LauncherMode.Commands, "lock")]
    [InlineData("ai what is rust", LauncherMode.Ai, "what is rust")]
    [InlineData("clip invoice", LauncherMode.Clipboard, "invoice")]
    [InlineData("f report", LauncherMode.Files, "report")]
    public void Prefixes_pick_a_mode(string input, LauncherMode mode, string text)
    {
        var q = P(input);
        Assert.Equal(mode, q.Mode);
        Assert.Equal(text, q.Text);
    }

    [Fact]
    public void Web_keyword_needs_a_space()
    {
        var q = P("g rust ownership");
        Assert.Equal(LauncherMode.Web, q.Mode);
        Assert.Equal("g", q.Engine!.Keyword);
        Assert.Equal("rust ownership", q.Text);
        Assert.Equal(LauncherMode.All, P("gimp").Mode);
    }

    [Fact]
    public void Filters_switch_to_files()
    {
        var q = P("budget doc: date:7d");
        Assert.Equal(LauncherMode.Files, q.Mode);
        Assert.Equal(FileKindFilter.Document, q.Kind);
        Assert.Equal(Now.AddDays(-7), q.Since);
        Assert.Equal("budget", q.Text);
        Assert.Equal(FileKindFilter.Folder, P("FOLDER: src").Kind);
    }

    [Fact]
    public void Web_url_is_escaped()
    {
        var g = WebSearchEngine.Defaults().Single(e => e.Keyword == "g");
        Assert.Equal("https://www.google.com/search?q=a%20%26%20b", g.BuildUrl("a & b"));
    }

    [Fact]
    public void Custom_command_arguments_expand()
    {
        var c = new CustomCommand { Name = "grep", Program = "rg.exe", Arguments = "\"{query}\" --from {clipboard}" };
        Assert.Equal("\"todo\" --from C:\\src", c.ExpandArguments("todo", "C:\\src"));
    }

    [Theory]
    [InlineData(FileKindFilter.Picture, "a.PNG", false, true)]
    [InlineData(FileKindFilter.Picture, "a.txt", false, false)]
    [InlineData(FileKindFilter.Folder, "C:\\x", true, true)]
    [InlineData(FileKindFilter.File, "C:\\x", true, false)]
    [InlineData(FileKindFilter.Any, "C:\\x", true, true)]
    public void File_kinds(FileKindFilter kind, string path, bool dir, bool expected) =>
        Assert.Equal(expected, FileKinds.Matches(kind, path, dir));

    [Fact]
    public void Expanded_text_is_not_expanded_again()
    {
        var c = new CustomCommand { Arguments = "{query}" };
        Assert.Equal("{clipboard}", c.ExpandArguments("{clipboard}", "X"));
    }

    [Fact]
    public void IsValid_is_not_serialized()
    {
        var e = JsonSerializer.Serialize(WebSearchEngine.Defaults()[0], LauncherJsonTestContext.Default.WebSearchEngine);
        var c = JsonSerializer.Serialize(new CustomCommand { Name = "n", Program = "p" }, LauncherJsonTestContext.Default.CustomCommand);
        Assert.DoesNotContain("IsValid", e);
        Assert.DoesNotContain("IsValid", c);
        Assert.Contains("Keyword", e);
    }
}

[JsonSerializable(typeof(WebSearchEngine))]
[JsonSerializable(typeof(CustomCommand))]
internal partial class LauncherJsonTestContext : JsonSerializerContext;
