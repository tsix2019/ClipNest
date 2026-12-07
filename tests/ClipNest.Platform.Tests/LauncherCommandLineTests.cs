using System.Runtime.InteropServices;
using ClipNest.Core.Launcher;

namespace ClipNest.Platform.Tests;

/// <summary>The custom command argument builder against the real CommandLineToArgvW.</summary>
public unsafe partial class LauncherCommandLineTests
{
    [LibraryImport("shell32.dll", EntryPoint = "CommandLineToArgvW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial char** CommandLineToArgv(string commandLine, out int count);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(void* memory);

    private static List<string> RealArgv(string arguments)
    {
        var argv = CommandLineToArgv("prog.exe " + arguments, out var count);
        Assert.True(argv != null);
        try
        {
            var list = new List<string>();
            for (var i = 1; i < count; i++) list.Add(new string(argv[i]));
            return list;
        }
        finally
        {
            LocalFree(argv);
        }
    }

    [Theory]
    [InlineData("a --evil b")]
    [InlineData("todo")]
    [InlineData("a\" --evil x")]
    [InlineData("a\\")]
    [InlineData("a\\\" --evil x")]
    [InlineData("tab\there  two spaces")]
    [InlineData("line1\nline2\r\nline3")]
    [InlineData("a & calc | b")]
    [InlineData("\"\"\"")]
    public void Substituted_text_is_exactly_one_argument(string text)
    {
        var cases = new (string Template, string Expected)[]
        {
            ("C:\\notes\\{query}.txt", "C:\\notes\\" + text + ".txt"),
            ("\"C:\\dir\\{query}\"", "C:\\dir\\" + text),
            ("{query}", text),
            ("\"{query}\"", text),
        };
        foreach (var (template, expected) in cases)
        {
            var c = new CustomCommand { Program = "x.exe", Arguments = template };
            Assert.True(c.TryBuildLaunch(text, "", out _, out var args));
            Assert.Equal([expected], RealArgv(args!));
        }
        var two = new CustomCommand { Program = "x.exe", Arguments = "--find \"{query}\" --from {clipboard}x" };
        Assert.True(two.TryBuildLaunch(text, text, out _, out var line));
        Assert.Equal(["--find", text, "--from", text + "x"], RealArgv(line!));
    }

    [Fact]
    public void Adjacent_placeholders_after_a_backslash()
    {
        var c = new CustomCommand { Program = "x.exe", Arguments = "\"{query}{clipboard}\"" };
        Assert.True(c.TryBuildLaunch("a\\", "\" --evil x", out _, out var args));
        Assert.Equal(["a\\\" --evil x"], RealArgv(args!));
    }
}
