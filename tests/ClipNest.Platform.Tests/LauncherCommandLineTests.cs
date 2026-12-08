using System.Runtime.InteropServices;
using ClipNest.Core.Launcher;
using ClipNest.Platform.Shell;

namespace ClipNest.Platform.Tests;

/// <summary>The custom command argument builder against the real CommandLineToArgvW.</summary>
public unsafe partial class LauncherCommandLineTests
{
    [LibraryImport("shell32.dll", EntryPoint = "CommandLineToArgvW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial char** CommandLineToArgv(string commandLine, out int count);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(void* memory);

    private static void EndsWith(string suffix, string? actual) => Assert.EndsWith(suffix, actual, StringComparison.OrdinalIgnoreCase);

    private static string? Exe(string program) => "C:\\x\\" + program;

    [Fact]
    public void Resolver_finds_programs_the_way_ShellExecute_does()
    {
        var dir = Path.Combine(Path.GetTempPath(), "clipnest-resolve-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "run.bat"), "@echo off");
            File.WriteAllText(Path.Combine(dir, "tool.exe"), "");
            File.WriteAllText(Path.Combine(dir, "both.exe"), "");
            File.WriteAllText(Path.Combine(dir, "both.exe.cmd"), "");
            var dirs = new[] { dir };
            const string ext = ".COM;.EXE;.BAT;.CMD";
            EndsWith("run.bat", ProgramResolver.Resolve("run", dirs, ext));
            EndsWith("run.bat", ProgramResolver.Resolve("run.bat.", dirs, ext)); // trailing dot
            EndsWith("run.bat", ProgramResolver.Resolve("run.bat ", dirs, ext)); // trailing space
            EndsWith("run.bat", ProgramResolver.Resolve(Path.Combine(dir, "run"), [], ext)); // rooted, extension added
            EndsWith("tool.exe", ProgramResolver.Resolve("tool", dirs, ext));
            EndsWith("tool.exe", ProgramResolver.Resolve("\"" + Path.Combine(dir, "tool.exe") + "\"", [], ext));
            EndsWith("both.exe.cmd", ProgramResolver.Resolve("both.exe", dirs, ext)); // ambiguous: the unsafe one wins
            Assert.Null(ProgramResolver.Resolve("ghost", dirs, ext));

            // End to end: the batch file refuses cmd metacharacters, the exe accepts them as data.
            var batch = new CustomCommand { Program = "run", Arguments = "{query}" };
            Assert.False(batch.TryBuildLaunch("a & b", "", p => ProgramResolver.Resolve(p, dirs, ext), out _, out _));
            var exe = new CustomCommand { Program = "tool", Arguments = "{query}" };
            Assert.True(exe.TryBuildLaunch("a & b", "", p => ProgramResolver.Resolve(p, dirs, ext), out _, out var args));
            Assert.Equal("\"a & b\"", args);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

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
            Assert.True(c.TryBuildLaunch(text, "", Exe, out _, out var args));
            Assert.Equal([expected], RealArgv(args!));
        }
        var two = new CustomCommand { Program = "x.exe", Arguments = "--find \"{query}\" --from {clipboard}x" };
        Assert.True(two.TryBuildLaunch(text, text, Exe, out _, out var line));
        Assert.Equal(["--find", text, "--from", text + "x"], RealArgv(line!));
    }

    [Fact]
    public void Adjacent_placeholders_after_a_backslash()
    {
        var c = new CustomCommand { Program = "x.exe", Arguments = "\"{query}{clipboard}\"" };
        Assert.True(c.TryBuildLaunch("a\\", "\" --evil x", Exe, out _, out var args));
        Assert.Equal(["a\\\" --evil x"], RealArgv(args!));
    }
}
