using ClipNest.Core.Launcher;

namespace ClipNest.Core.Tests;

public class LauncherCustomCommandTests
{
    private static List<string> Argv(string program, string template, string query, string clipboard = "")
    {
        var c = new CustomCommand { Program = program, Arguments = template };
        Assert.True(c.TryBuildLaunch(query, clipboard, out _, out var args));
        var argv = CommandLine.Split(args!);
        Assert.Equal(argv, CommandLine.Split(CommandLine.Join(argv))); // quoting round-trips
        return argv;
    }

    [Theory]
    [InlineData("a --evil b")]
    [InlineData("todo")]
    [InlineData("a\" --evil x")]
    [InlineData("a\\")]
    [InlineData("a\\\" --evil x")]
    [InlineData("two  spaces\ttab")]
    [InlineData("line1\nline2\r\nline3")]
    [InlineData("nul\0inside")]
    [InlineData("a & calc | b > c")]
    public void Text_stays_one_argument_whatever_the_template(string text)
    {
        Assert.Equal(["C:\\notes\\" + text + ".txt"], Argv("notepad.exe", "C:\\notes\\{query}.txt", text));
        Assert.Equal(["C:\\dir\\" + text], Argv("notepad.exe", "\"C:\\dir\\{query}\"", text));
        Assert.Equal([text], Argv("notepad.exe", "{query}", text));
        Assert.Equal([text], Argv("notepad.exe", "\"{query}\"", text));
        Assert.Equal(["--find", text, "--from", text + "x"], Argv("rg.exe", "--find \"{query}\" --from {clipboard}x", text, text));
    }

    [Fact]
    public void Adjacent_placeholders_after_a_backslash_stay_one_argument() =>
        Assert.Equal(["a\\\" --evil xb c"], Argv("x.exe", "\"{query}{clipboard}\"", "a\\", "\" --evil xb c"));

    [Fact]
    public void Template_tokens_are_kept()
    {
        Assert.Equal(["-d", "C:\\a b", "x y"], Argv("wt.exe", "-d \"C:\\a b\" \"{query}\"", "x y"));
        Assert.Equal(["{clipboard}"], Argv("x.exe", "{query}", "{clipboard}", "X"));
    }

    [Fact]
    public void A_lone_empty_placeholder_is_dropped()
    {
        var c = new CustomCommand { Program = "notepad.exe", Arguments = "{query}" };
        Assert.True(c.TryBuildLaunch("", "", out _, out var args));
        Assert.Equal("", args);
        Assert.Equal(["-x"], Argv("x.exe", "-x \"{clipboard}\"", "q"));
        Assert.Equal(["a", ""], Argv("x.exe", "a \"\"", ""));
    }

    [Fact]
    public void Splitter_follows_CommandLineToArgvW()
    {
        Assert.Equal(["a b", "c\"d", "e\\\\", "f\"g"], CommandLine.Split("\"a b\" c\\\"d \"e\\\\\\\\\" \"f\"\"g\""));
        Assert.Equal(["a\\\\b", "x"], CommandLine.Split("a\\\\b   x"));
    }

    [Fact]
    public void Url_command_with_a_query_placeholder_builds_one_encoded_url()
    {
        var c = new CustomCommand { Program = "https://example.com/s", Arguments = "?q={query}&c={clipboard}" };
        Assert.True(c.TryBuildLaunch("a & b\"", "x y", out var target, out var args));
        Assert.Equal("https://example.com/s?q=a%20%26%20b%22&c=x%20y", target);
        Assert.Null(args);
    }

    [Fact]
    public void Url_command_with_a_path_placeholder_builds_one_encoded_url()
    {
        var c = new CustomCommand { Program = "https://example.com/wiki/{query}", Arguments = "/edit" };
        Assert.True(c.TryBuildLaunch("a/b ?", "", out var target, out var args));
        Assert.Equal("https://example.com/wiki/a%2Fb%20%3F/edit", target);
        Assert.Null(args);
    }

    [Theory]
    [InlineData("cmd.exe")]
    [InlineData("C:\\Windows\\System32\\CMD.EXE")]
    [InlineData("C:\\tools\\run.bat")]
    [InlineData("\"C:\\tools\\run.cmd\"")]
    public void Cmd_targets_refuse_metacharacters(string program)
    {
        var c = new CustomCommand { Program = program, Arguments = "/c echo {query}" };
        foreach (var bad in new[] { "a & calc", "a|b", "%PATH%", "a\"b", "a^b", "x\ny", "!x!", "(x)" })
            Assert.False(c.TryBuildLaunch(bad, "", out _, out _), bad);
        Assert.False(c.TryBuildLaunch("ok", "a > b", out _, out _));
        Assert.True(c.TryBuildLaunch("hello world", "", out _, out var args));
        Assert.Equal("/c echo \"hello world\"", args);
    }
}
