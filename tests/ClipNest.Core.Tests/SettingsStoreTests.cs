using ClipNest.Core.Settings;

namespace ClipNest.Core.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"clipnest-settings-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(_path)) File.Delete(_path);
    }

    [Fact]
    public void Missing_file_gives_defaults()
    {
        var s = new SettingsStore(_path).Load();
        Assert.Equal(RetentionPeriod.Month, s.Retention);
        Assert.Equal("Ctrl+Shift+V", s.PanelHotkey);
        Assert.True(s.IgnoreConfidential);
    }

    [Fact]
    public void Roundtrip()
    {
        var store = new SettingsStore(_path);
        var s = store.Load();
        s.AlwaysPlainText = true;
        s.Retention = RetentionPeriod.Year;
        s.IgnoredApps.Add(@"C:\x.exe");
        store.Save(s);

        var r = new SettingsStore(_path).Load();
        Assert.True(r.AlwaysPlainText);
        Assert.Equal(RetentionPeriod.Year, r.Retention);
        Assert.True(r.IsIgnored(@"c:\X.EXE"));
        Assert.Contains("\"Year\"", File.ReadAllText(_path));
    }

    [Fact]
    public void New_1_1_settings_roundtrip_and_default_for_old_files()
    {
        File.WriteAllText(_path, """{ "Theme": "dark" }""");
        var old = new SettingsStore(_path).Load();
        Assert.Equal(PanelEdge.Bottom, old.PanelEdge);
        Assert.False(old.UseWinV);
        Assert.Null(old.FontFamily);

        old.PanelEdge = PanelEdge.Right;
        old.PanelWidth = 400;
        old.UseWinV = true;
        old.FontFamily = "微软雅黑";
        new SettingsStore(_path).Save(old);

        var r = new SettingsStore(_path).Load();
        Assert.Equal(PanelEdge.Right, r.PanelEdge);
        Assert.Equal(400, r.PanelWidth);
        Assert.True(r.UseWinV);
        Assert.Equal("微软雅黑", r.FontFamily);
        Assert.Contains("\"Right\"", File.ReadAllText(_path));
    }

    [Fact]
    public void Corrupt_file_gives_defaults()
    {
        File.WriteAllText(_path, "{nope");
        Assert.Equal(RetentionPeriod.Month, new SettingsStore(_path).Load().Retention);
    }

    [Fact]
    public void Out_of_range_values_are_sanitized()
    {
        File.WriteAllText(_path, """{ "PanelHeight": 9999, "PanelHotkey": "V", "IgnoredApps": null }""");
        var s = new SettingsStore(_path).Load();
        Assert.Equal(520, s.PanelHeight);
        Assert.Equal("Ctrl+Shift+V", s.PanelHotkey);
        Assert.NotNull(s.IgnoredApps);
    }

    [Fact]
    public void Launcher_defaults()
    {
        var s = new SettingsStore(_path).Load();
        Assert.True(s.LauncherDoubleCtrl);
        Assert.Equal(300, s.DoubleCtrlIntervalMs);
        Assert.Equal("", s.LauncherHotkey);
        Assert.Equal("Ctrl+G", s.DialogJumpHotkey);
        Assert.Contains(s.WebSearches, e => e.Keyword == "bd");
        Assert.True(s.IsLauncherSourceOn("files"));
    }

    [Fact]
    public void Launcher_settings_roundtrip_and_sanitize()
    {
        var store = new SettingsStore(_path);
        var s = store.Load();
        var defaultCount = s.WebSearches.Count;
        s.DoubleCtrlIntervalMs = 5000;
        s.WebSearches.Add(new Core.Launcher.WebSearchEngine { Keyword = "bad", Name = "x", Url = "no-placeholder" });
        s.WebSearches.Add(new Core.Launcher.WebSearchEngine { Keyword = "ok", Name = "Ok", Url = "https://example.com/?q={q}" });
        s.CustomCommands.Add(new Core.Launcher.CustomCommand { Name = "notes", Program = "notepad.exe", Arguments = "{query}" });
        s.LauncherDisabledSources.Add("ai");
        s.DialogJumpHotkey = "nonsense";
        store.Save(s);

        var back = new SettingsStore(_path).Load();
        Assert.Equal(600, back.DoubleCtrlIntervalMs);
        Assert.DoesNotContain(back.WebSearches, e => e.Keyword == "bad");
        Assert.Equal(defaultCount + 1, back.WebSearches.Count); // defaults not duplicated by the deserializer
        Assert.Equal("notepad.exe", back.CustomCommands.Single().Program);
        Assert.False(back.IsLauncherSourceOn("ai"));
        Assert.Equal("Ctrl+G", back.DialogJumpHotkey);
    }

    [Fact]
    public void Blank_and_null_entries_are_dropped_from_launcher_lists()
    {
        File.WriteAllText(_path, """
            {"FileIndexFolders":[null,"","  ","C:\\Work"],"FileIndexExcludes":["node_modules",null," "],"LauncherDisabledSources":[null,"files",""]}
            """);
        var s = new SettingsStore(_path).Load();
        Assert.Equal(["C:\\Work"], s.FileIndexFolders);
        Assert.Equal(["node_modules"], s.FileIndexExcludes);
        Assert.Equal(["files"], s.LauncherDisabledSources);
    }

    [Fact]
    public void Launch_at_startup_is_off_until_the_user_agrees()
    {
        Assert.False(new SettingsStore(_path).Load().LaunchAtStartup); // no file: a fresh install
        File.WriteAllText(_path, """{ "LaunchAtStartup": true, "FetchLinkTitles": false }"""); // written by the installer
        var s = new SettingsStore(_path).Load();
        Assert.True(s.LaunchAtStartup);
        Assert.False(s.FetchLinkTitles);
        Assert.False(s.OnboardingDone);
    }

    [Fact]
    public void Existing_settings_keep_launch_at_startup()
    {
        var store = new SettingsStore(_path);
        var s = store.Load();
        s.LaunchAtStartup = true;
        store.Save(s);
        Assert.True(new SettingsStore(_path).Load().LaunchAtStartup);
    }
}
