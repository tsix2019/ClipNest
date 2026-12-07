using ClipNest.Core.Launcher;

namespace ClipNest.Core.Tests;

public class LauncherCustomCommandTests
{
    private static string Expand(string program, string template, string query, string clipboard = "")
    {
        var c = new CustomCommand { Program = program, Arguments = template };
        Assert.True(c.TryExpandForLaunch(query, clipboard, out var args));
        return args;
    }

    [Fact]
    public void Unquoted_placeholder_becomes_one_quoted_argument() =>
        Assert.Equal("\"todo.txt --evil\"", Expand("notepad.exe", "{query}", "todo.txt --evil"));

    [Fact]
    public void Inner_quotes_and_backslashes_are_escaped()
    {
        Assert.Equal("\"a\\\"b\"", Expand("x.exe", "{query}", "a\"b"));
        Assert.Equal("\"C:\\dir\\\\\"", Expand("x.exe", "{query}", "C:\\dir\\"));
        Assert.Equal("\"a\\\\\\\"b\"", Expand("x.exe", "{query}", "a\\\"b"));
    }

    [Fact]
    public void Placeholder_inside_template_quotes_is_escaped_in_place()
    {
        Assert.Equal("--find \"a\\\" --x\" --from \"C:\\src\\\\\"", Expand("rg.exe", "--find \"{query}\" --from \"{clipboard}\"", "a\" --x", "C:\\src\\"));
        Assert.Equal("\"C:\\src\\x\"", Expand("rg.exe", "\"{clipboard}\\x\"", "", "C:\\src"));
    }

    [Fact]
    public void Inserted_text_is_not_expanded_again() =>
        Assert.Equal("\"{clipboard}\"", Expand("x.exe", "{query}", "{clipboard}", "X"));

    [Fact]
    public void Url_targets_encode_the_text() =>
        Assert.Equal("?q=a%20%26%20b%22", Expand("https://example.com/s", "?q={query}", "a & b\""));

    [Theory]
    [InlineData("cmd.exe")]
    [InlineData("C:\\Windows\\System32\\CMD.EXE")]
    [InlineData("C:\\tools\\run.bat")]
    [InlineData("\"C:\\tools\\run.cmd\"")]
    public void Cmd_targets_refuse_metacharacters(string program)
    {
        var c = new CustomCommand { Program = program, Arguments = "/c echo {query}" };
        foreach (var bad in new[] { "a & calc", "a|b", "%PATH%", "a\"b", "a^b", "x\ny", "!x!", "(x)" })
            Assert.False(c.TryExpandForLaunch(bad, "", out _), bad);
        Assert.False(c.TryExpandForLaunch("ok", "a > b", out _));
        Assert.True(c.TryExpandForLaunch("hello world", "", out var args));
        Assert.Equal("/c echo \"hello world\"", args);
    }

    [Fact]
    public void Non_cmd_targets_accept_metacharacters_as_data() =>
        Assert.Equal("\"a & calc | b\"", Expand("notepad.exe", "{query}", "a & calc | b"));
}
