using ClipNest.Core.Launcher;

namespace ClipNest.Core.Tests;

public class LauncherCustomCommandTests
{
    /// <summary>Stands in for ShellExecute's lookup: "run" is a batch file on PATH, "tool" a real program, the rest resolve as given.</summary>
    private static string? Resolve(string program) => program.Trim('"') switch
    {
        "run" or "run.bat." => "C:\\x\\run.bat",
        "tool" => "C:\\x\\tool.exe",
        "ghost" => null,
        var p => p.Contains('\\') ? p : "C:\\x\\" + p,
    };

    private static List<string> Argv(string program, string template, string query, string clipboard = "")
    {
        var c = new CustomCommand { Program = program, Arguments = template };
        Assert.True(c.TryBuildLaunch(query, clipboard, Resolve, out _, out var args));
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
    public void An_unquoted_lone_empty_placeholder_is_dropped_but_a_quoted_one_stays()
    {
        var c = new CustomCommand { Program = "notepad.exe", Arguments = "{query}" };
        Assert.True(c.TryBuildLaunch("", "", Resolve, out _, out var args));
        Assert.Equal("", args);
        Assert.Equal(["-x"], Argv("x.exe", "-x {clipboard}", "q"));
        Assert.Equal(["-x", "", "-y"], Argv("x.exe", "-x \"{clipboard}\" -y", "q"));
        Assert.Equal(["a", ""], Argv("x.exe", "a \"\"", ""));
    }

    [Fact]
    public void Splitter_follows_CommandLineToArgvW()
    {
        Assert.Equal(["a b", "c\"d", "e\\\\", "f\"g"], CommandLine.Split("\"a b\" c\\\"d \"e\\\\\\\\\" \"f\"\"g\""));
        Assert.Equal(["a\\\\b", "x"], CommandLine.Split("a\\\\b   x"));
        Assert.Equal([("a", false), ("", true), ("b c", true)], CommandLine.SplitTokens("a \"\" \"b c\""));
    }

    [Fact]
    public void Url_command_with_a_query_placeholder_builds_one_encoded_url()
    {
        var c = new CustomCommand { Program = "https://example.com/s", Arguments = "?q={query}&c={clipboard}" };
        Assert.True(c.TryBuildLaunch("a & b\"", "x y", Resolve, out var target, out var args));
        Assert.Equal("https://example.com/s?q=a%20%26%20b%22&c=x%20y", target);
        Assert.Null(args);
    }

    [Fact]
    public void Url_command_with_a_path_placeholder_builds_one_encoded_url()
    {
        var c = new CustomCommand { Program = "https://example.com/wiki/{query}", Arguments = "/edit" };
        Assert.True(c.TryBuildLaunch("a/b ?", "", Resolve, out var target, out var args));
        Assert.Equal("https://example.com/wiki/a%2Fb%20%3F/edit", target);
        Assert.Null(args);
    }

    [Theory]
    [InlineData("cmd.exe")]
    [InlineData("cmd")]
    [InlineData("C:\\Windows\\System32\\CMD.EXE")]
    [InlineData("C:\\tools\\run.bat")]
    [InlineData("\"C:\\tools\\run.cmd\"")]
    [InlineData("run")] // resolves to run.bat through PATH
    [InlineData("run.bat.")] // trailing dot: still run.bat
    [InlineData("ghost")] // not found: unknown, so refused
    [InlineData("C:\\tools\\a.lnk")]
    [InlineData("C:\\tools\\a.vbs")]
    [InlineData("C:\\tools\\a.ps1")]
    public void Metacharacters_are_refused_unless_the_program_is_a_resolved_exe_or_com(string program)
    {
        var c = new CustomCommand { Program = program, Arguments = "/c echo {query}" };
        foreach (var bad in new[] { "a & calc", "a|b", "%PATH%", "a\"b", "a^b", "x\ny", "!x!", "(x)" })
            Assert.False(c.TryBuildLaunch(bad, "", Resolve, out _, out _), bad);
        Assert.False(c.TryBuildLaunch("ok", "a > b", Resolve, out _, out _));
        Assert.False(c.TryBuildLaunch("a & b", "", null, out _, out _)); // no resolver: nothing is trusted
        // Plain text is fine for every target.
        Assert.True(c.TryBuildLaunch("hello world", "", Resolve, out _, out var args));
        Assert.Equal("/c echo \"hello world\"", args);
    }

    [Theory]
    [InlineData("tool")]
    [InlineData("tool.exe")]
    [InlineData("C:\\tools\\a.com")]
    public void Metacharacters_are_data_for_a_resolved_exe_or_com(string program)
    {
        var c = new CustomCommand { Program = program, Arguments = "{query}" };
        Assert.True(c.TryBuildLaunch("a & calc | b", "", Resolve, out _, out var args));
        Assert.Equal("\"a & calc | b\"", args);
    }

    [Fact]
    public void Nul_is_refused_for_every_non_url_target()
    {
        var c = new CustomCommand { Program = "tool.exe", Arguments = "{query} -x" };
        Assert.False(c.TryBuildLaunch("a\0b", "", Resolve, out _, out _));
        Assert.False(c.TryBuildLaunch("a", "b\0", Resolve, out _, out _));
    }

    [Fact]
    public void Overlong_command_lines_and_urls_are_refused()
    {
        var c = new CustomCommand { Program = "tool.exe", Arguments = "{query}" };
        Assert.True(c.TryBuildLaunch(new string('a', 1000), "", Resolve, out _, out _));
        Assert.False(c.TryBuildLaunch(new string('a', CustomCommand.MaxCommandLength), "", Resolve, out _, out _));
        var url = new CustomCommand { Program = "https://example.com/", Arguments = "{query}" };
        Assert.False(url.TryBuildLaunch(new string('a', CustomCommand.MaxCommandLength), "", Resolve, out _, out _));
    }

    [Fact]
    public void Refusals_say_why()
    {
        var shell = new CustomCommand { Program = "run", Arguments = "{query}" }; // a batch file
        Assert.False(shell.TryBuildLaunch("a & b", "", Resolve, out _, out _, out var reason));
        Assert.Equal(LaunchRefusal.UnsafeText, reason);

        var ghost = new CustomCommand { Program = "ghost", Arguments = "{query}" };
        Assert.False(ghost.TryBuildLaunch("a & b", "", Resolve, out _, out _, out reason));
        Assert.Equal(LaunchRefusal.ProgramNotFound, reason);

        var tool = new CustomCommand { Program = "tool", Arguments = "{query}" };
        Assert.False(tool.TryBuildLaunch("a\0b", "", Resolve, out _, out _, out reason));
        Assert.Equal(LaunchRefusal.TooLongOrNul, reason);
        Assert.True(tool.TryBuildLaunch("fine", "", Resolve, out _, out _, out reason));
        Assert.Equal(LaunchRefusal.None, reason);
    }
}
