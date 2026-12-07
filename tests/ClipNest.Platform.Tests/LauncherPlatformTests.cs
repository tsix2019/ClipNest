using System.Runtime.InteropServices;
using ClipNest.Platform;
using ClipNest.Platform.Native;

namespace ClipNest.Platform.Tests;

public class LauncherPlatformTests
{
    internal static bool WaitUntil(Func<bool> condition, int timeoutMs = 3000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < deadline)
        {
            if (condition()) return true;
            Thread.Sleep(20);
        }
        return condition();
    }

    [Fact]
    public void Double_ctrl_hook_runs_on_its_own_thread()
    {
        using var hook = new DoubleCtrlHook(300);
        Assert.True(hook.IsInstalled);
        Assert.NotEqual(Kernel32.GetCurrentThreadId(), hook.HookThreadId);
    }

    [Fact]
    public void Injected_ctrl_taps_do_not_trigger()
    {
        using var hook = new DoubleCtrlHook(300);
        var fired = false;
        hook.Triggered += () => fired = true;
        for (var i = 0; i < 2; i++) PasteInjector.TapKey(User32.VK_LCONTROL);
        Thread.Sleep(300);
        Assert.False(fired);
    }

    [Fact]
    public void Two_hooks_can_live_side_by_side()
    {
        using var a = new WinVHook();
        using var b = new DoubleCtrlHook(300);
        Assert.True(a.IsInstalled && b.IsInstalled);
        Assert.NotEqual(a.HookThreadId, b.HookThreadId);
    }

    [Fact]
    public void No_window_is_not_full_screen()
    {
        Assert.False(ForegroundInfo.IsFullScreen(0));
        Assert.False(ForegroundInfo.IsFullScreen(ShellNative.FindWindowW("Progman", null)));
        Assert.Equal("", ForegroundInfo.ClassName(0));
    }

    [Fact]
    public void Interop_struct_layouts_match_native()
    {
        Assert.Equal(16, Marshal.SizeOf<ShellNative.TOKEN_PRIVILEGES>());
        Assert.Equal(4, (int)Marshal.OffsetOf<ShellNative.TOKEN_PRIVILEGES>("Luid"));
        Assert.Equal(12, (int)Marshal.OffsetOf<ShellNative.TOKEN_PRIVILEGES>("Attributes"));
        Assert.Equal(696, Marshal.SizeOf<ShellNative.SHFILEINFOW>());
        Assert.Equal(112, Marshal.SizeOf<ShellNative.SHELLEXECUTEINFOW>());
    }

    [Fact]
    public void Each_hook_receives_its_own_events()
    {
        using var a = new WinVHook();
        using var b = new DoubleCtrlHook(300);
        PasteInjector.TapKey(0xFF);
        Assert.True(WaitUntil(() => a.EventsSeen > 0 && b.EventsSeen > 0, 2000));
    }

    [Fact]
    public async Task Sta_thread_runs_work_in_an_sta()
    {
        using var sta = new Shell.StaThread("test");
        Assert.Equal(ApartmentState.STA, await sta.RunAsync(() => Thread.CurrentThread.GetApartmentState()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => sta.RunAsync<int>(() => throw new InvalidOperationException()));
    }

    [Fact]
    public async Task Explorer_list_never_throws()
    {
        using var sta = new Shell.StaThread("test");
        var list = await sta.RunAsync(Shell.ExplorerWindows.List);
        Assert.All(list, f => Assert.True(Path.IsPathRooted(f.Path)));
    }

    [Fact]
    public async Task Opened_explorer_folder_is_listed()
    {
        var dir = Directory.CreateTempSubdirectory("clipnest-explorer-").FullName;
        using var sta = new Shell.StaThread("test");
        // Windows that were open before: never close those (the folder may open as a tab of one of them).
        var before = new HashSet<nint>();
        for (var h = ShellNative.FindWindowExW(0, 0, "CabinetWClass", null); h != 0; h = ShellNative.FindWindowExW(0, h, "CabinetWClass", null))
            before.Add(h);
        using var explorer = System.Diagnostics.Process.Start("explorer.exe", $"\"{dir}\"");
        Shell.ExplorerFolder? found = null;
        try
        {
            WaitUntil(() => (found = sta.RunAsync(Shell.ExplorerWindows.List).Result.FirstOrDefault(f =>
                string.Equals(f.Path.TrimEnd('\\'), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) is not null, 8000);
            if (found is null) Assert.Skip("No Explorer shell on this machine (CI runner without a desktop session).");
            Assert.True(found.ActiveTab);
        }
        finally
        {
            if (found is not null && !before.Contains(found.Window))
            {
                User32.PostMessageW(found.Window, User32.WM_CLOSE, 0, 0);
                await Task.Delay(200, TestContext.Current.CancellationToken);
            }
            try { Directory.Delete(dir); } catch (IOException) { }
        }
    }

    [Fact]
    public void Directory_opus_info_is_parsed_active_tab_first()
    {
        const string xml = """
            <?xml version="1.0"?>
            <results command="paths" result="ok">
              <path lister="0x1" side="1" tab="0x2">C:\Other</path>
              <path active_lister="1" active_tab="1" lister="0x3" side="1" tab="0x4">C:\A &amp; B</path>
              <path active_tab="1" lister="0x1" side="1" tab="0x5">D:\Second</path>
            </results>
            """;
        Assert.Equal([@"C:\A & B", @"D:\Second", @"C:\Other"], Shell.DirectoryOpus.Parse(xml));
    }

    /// <summary>Runs the classic Open / Save As dialog on an STA thread; returns the chosen path (null = cancelled).</summary>
    private static unsafe Task<string?> ShowFileDialog(string title, string initialDir, bool open)
    {
        var tcs = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var buffer = new char[1024];
            fixed (char* file = buffer)
            fixed (char* dir = initialDir)
            fixed (char* caption = title)
            {
                var ofn = new Comdlg32.OPENFILENAMEW
                {
                    lStructSize = (uint)sizeof(Comdlg32.OPENFILENAMEW),
                    lpstrFile = file,
                    nMaxFile = (uint)buffer.Length,
                    lpstrInitialDir = dir,
                    lpstrTitle = caption,
                    Flags = Comdlg32.OFN_PATHMUSTEXIST | Comdlg32.OFN_NOCHANGEDIR | Comdlg32.OFN_EXPLORER,
                };
                var ok = open ? Comdlg32.GetOpenFileNameW(ref ofn) : Comdlg32.GetSaveFileNameW(ref ofn);
                tcs.SetResult(ok ? new string(file) : null);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return tcs.Task;
    }

    /// <summary>Class name and control id of every descendant, indented by depth (for diagnosing dialog layouts).</summary>
    private static string DumpTree(nint parent, int depth = 0)
    {
        var sb = new System.Text.StringBuilder();
        for (var child = ShellNative.FindWindowExW(parent, 0, null, null); child != 0; child = ShellNative.FindWindowExW(parent, child, null, null))
        {
            sb.Append(' ', depth * 2).Append(ForegroundInfo.ClassName(child)).Append('#').Append(ShellNative.GetDlgCtrlID(child))
                .Append(ShellNative.IsWindowVisible(child) ? "" : " (hidden)").AppendLine();
            sb.Append(DumpTree(child, depth + 1));
        }
        return sb.ToString();
    }

    /// <summary>A real dialog opened in <see cref="Start"/>; <see cref="Target"/> is a second, empty folder.</summary>
    private sealed record DialogUnderTest(nint Dialog, nint NameBox, string Start, string Target, Task<string?> Result)
    {
        /// <summary>Presses OK the way a user would and returns the path the dialog handed back.</summary>
        public async Task<string?> PressOk()
        {
            ShellNative.SendMessageTimeoutW(Dialog, ShellNative.WM_COMMAND, ShellNative.IDOK, 0, ShellNative.SMTO_ABORTIFHUNG, 2000, out _);
            return await Result.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Opens a real Open / Save As dialog, runs <paramref name="body"/> on it, and always closes it.</summary>
    private static async Task WithDialog(bool open, Func<DialogUnderTest, Task> body)
    {
        var start = Directory.CreateTempSubdirectory("clipnest-dlg-a-").FullName;
        var target = Directory.CreateTempSubdirectory("clipnest-dlg-b-").FullName;
        var title = "ClipNest dialog test " + Guid.NewGuid().ToString("N");
        var result = ShowFileDialog(title, start, open);

        nint dialog = 0;
        try
        {
            if (!WaitUntil(() => (dialog = ShellNative.FindWindowW("#32770", title)) != 0, 8000))
                Assert.Skip("The dialog did not appear (no interactive desktop).");
            // The dialog starts from a classic template (whose name box already exists) and builds its shell view afterwards.
            WaitUntil(() => Shell.FileDialogDetector.IsFileDialog(dialog), 3000);
            TestContext.Current.TestOutputHelper?.WriteLine(DumpTree(dialog));
            Assert.True(Shell.FileDialogDetector.IsFileDialog(dialog), DumpTree(dialog));

            await body(new DialogUnderTest(dialog, Shell.FileDialogDetector.FindFileNameEdit(dialog), start, target, result));
        }
        finally
        {
            // Also catches a dialog that showed up only after the wait above gave up.
            for (var left = ShellNative.FindWindowW("#32770", title); left != 0; left = ShellNative.FindWindowW("#32770", title))
            {
                const int IDCANCEL = 2;
                User32.PostMessageW(left, ShellNative.WM_COMMAND, IDCANCEL, 0);
                if (!WaitUntil(() => !ShellNative.IsWindow(left), 2000)) User32.PostMessageW(left, User32.WM_CLOSE, 0, 0);
                if (!WaitUntil(() => !ShellNative.IsWindow(left), 2000)) break;
            }
            try { await result.WaitAsync(TimeSpan.FromSeconds(3)); } catch (TimeoutException) { }
            foreach (var dir in new[] { start, target })
                try { Directory.Delete(dir, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    [Fact]
    public Task Save_dialog_is_detected_and_jumps() => WithDialog(open: false, async d =>
    {
        Assert.False(Shell.FileDialogDetector.IsFileDialog(ShellNative.FindWindowW("Shell_TrayWnd", null)));
        var picked = Path.Combine(d.Target, "picked.txt");
        Assert.Equal(Shell.DialogJumpOutcome.Jumped, await Shell.FileDialogNavigator.SelectFileAsync(d.Dialog, picked));
        Assert.Equal(picked, await d.PressOk(), ignoreCase: true);
    });

    [Fact]
    public Task Open_dialog_is_detected_and_jumps() => WithDialog(open: true, async d =>
    {
        var picked = Path.Combine(d.Target, "picked.txt");
        File.WriteAllText(picked, "");
        Assert.Equal(Shell.DialogJumpOutcome.Jumped, await Shell.FileDialogNavigator.SelectFileAsync(d.Dialog, picked));
        Assert.Equal(picked, await d.PressOk(), ignoreCase: true);
    });

    [Fact]
    public Task Jump_keeps_the_typed_file_name() => WithDialog(open: false, async d =>
    {
        Assert.True(Shell.FileDialogNavigator.SetText(d.NameBox, "keep.txt"));
        Assert.Equal(Shell.DialogJumpOutcome.Jumped, await Shell.FileDialogNavigator.JumpToAsync(d.Dialog, d.Target));
        Assert.Equal("keep.txt", Shell.FileDialogNavigator.GetText(d.NameBox));
        Assert.Equal(Path.Combine(d.Target, "keep.txt"), await d.PressOk(), ignoreCase: true);
    });

    [Fact]
    public Task Jump_to_a_missing_folder_fails_and_leaves_the_dialog_alone() => WithDialog(open: false, async d =>
    {
        Assert.True(Shell.FileDialogNavigator.SetText(d.NameBox, "keep.txt"));
        var missing = Path.Combine(d.Target, "does-not-exist");
        Assert.Equal(Shell.DialogJumpOutcome.Failed, await Shell.FileDialogNavigator.JumpToAsync(d.Dialog, missing));
        Assert.True(ShellNative.IsWindow(d.Dialog));
        Assert.Equal("keep.txt", Shell.FileDialogNavigator.GetText(d.NameBox));
    });

    [Fact]
    public Task Selecting_a_relative_name_fails() => WithDialog(open: false, async d =>
    {
        Assert.True(Shell.FileDialogNavigator.SetText(d.NameBox, "keep.txt"));
        Assert.Equal(Shell.DialogJumpOutcome.Failed, await Shell.FileDialogNavigator.SelectFileAsync(d.Dialog, "x.txt"));
        Assert.True(ShellNative.IsWindow(d.Dialog));
        Assert.Equal("keep.txt", Shell.FileDialogNavigator.GetText(d.NameBox));
    });

    [Fact]
    public void Everything_search_syntax()
    {
        var since = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal("folder: src \"my docs\"", Files.EverythingClient.BuildSearch(["src", "my docs"], Core.Launcher.FileKindFilter.Folder, null));
        Assert.StartsWith("ext:", Files.EverythingClient.BuildSearch([], Core.Launcher.FileKindFilter.Picture, null));
        Assert.Equal("file: dm:>=2026-12-01 a", Files.EverythingClient.BuildSearch(["a"], Core.Launcher.FileKindFilter.File, since));
    }

    private static byte[] BuildEverythingReply(out string first, out string second)
    {
        var data = new List<byte>();
        void U32(uint v) => data.AddRange(BitConverter.GetBytes(v));
        var header = 5 * 4 + 2 * 8;
        first = "C:\\a.txt";
        second = "C:\\dir";
        var firstSize = 4 + (first.Length + 1) * 2 + 8;
        U32(2); U32(2); U32(0); U32(0x44); U32(1);
        U32(0); U32((uint)header);
        U32(1); U32((uint)(header + firstSize));
        U32((uint)first.Length); data.AddRange(System.Text.Encoding.Unicode.GetBytes(first + "\0")); data.AddRange(BitConverter.GetBytes(new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc()));
        U32((uint)second.Length); data.AddRange(System.Text.Encoding.Unicode.GetBytes(second + "\0")); data.AddRange(BitConverter.GetBytes(0L));
        return data.ToArray();
    }

    [Fact]
    public unsafe void Everything_reply_is_parsed()
    {
        var bytes = BuildEverythingReply(out var first, out _);
        fixed (byte* p = bytes)
        {
            var list = Files.EverythingClient.ParseList(p, bytes.Length);
            Assert.Equal(2, list.Count);
            Assert.Equal(first, list[0].Path);
            Assert.False(list[0].IsDirectory);
            Assert.Equal(new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero), list[0].Modified);
            Assert.True(list[1].IsDirectory);
            Assert.Null(list[1].Modified);
        }
    }

    [Fact]
    public unsafe void Everything_truncated_reply_stays_within_bounds()
    {
        var bytes = BuildEverythingReply(out var first, out var second);
        for (var cut = 0; cut < bytes.Length; cut++)
        {
            // Exact-size copy: any read past `cut` would be out of the array, not just past the logical length.
            var part = new byte[cut];
            Array.Copy(bytes, part, cut);
            fixed (byte* p = part)
            {
                var list = Files.EverythingClient.ParseList(p, cut);
                Assert.True(list.Count <= 2);
                foreach (var r in list) Assert.True(r.Path == first || r.Path == second);
            }
        }
    }

    [Fact]
    public async Task Everything_absent_returns_null()
    {
        using var window = new MessageWindow();
        using var client = new Files.EverythingClient(window);
        if (client.IsAvailable) Assert.Skip("Everything is running on this machine.");
        Assert.Null(await client.SearchAsync("x", 10, TimeSpan.FromMilliseconds(200), CancellationToken.None));
    }

    [Fact]
    public void Start_menu_shortcuts_are_listed_without_uninstallers()
    {
        var apps = Shell.AppCatalog.ScanShortcuts();
        Assert.All(apps, a => Assert.DoesNotContain("uninstall", a.Name, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(apps.Count, apps.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public async Task Packaged_apps_scan_never_throws()
    {
        var dir = Directory.CreateTempSubdirectory("clipnest-logos-").FullName;
        var apps = await Shell.AppCatalog.ScanPackagesAsync(dir);
        Assert.All(apps, a => Assert.False(string.IsNullOrEmpty(a.AppUserModelId)));
    }

    [Fact]
    public async Task Shell_icons_are_cached_as_png()
    {
        var dir = Directory.CreateTempSubdirectory("clipnest-icons-").FullName;
        using var sta = new Shell.StaThread("test");
        var icons = new Shell.ShellIcons(dir, new ImageProcessor());
        var folder = await sta.RunAsync(() => icons.IconFor(Path.GetTempPath(), isDirectory: true));
        var txt = await sta.RunAsync(() => icons.IconFor(@"C:\does-not-exist\a.txt", isDirectory: false));
        Assert.True(File.Exists(folder));
        Assert.True(File.Exists(txt));
        Assert.Equal(txt, await sta.RunAsync(() => icons.IconFor(@"D:\other\b.TXT", isDirectory: false))); // one icon per extension
    }

    [Fact]
    public unsafe void Icon_pixels_match_the_icons_real_size()
    {
        var info = default(ShellNative.SHFILEINFOW);
        var ok = ShellNative.SHGetFileInfoW(@"C:\x.txt", ShellNative.FILE_ATTRIBUTE_NORMAL, &info, (uint)sizeof(ShellNative.SHFILEINFOW),
            ShellNative.SHGFI_ICON | ShellNative.SHGFI_LARGEICON | ShellNative.SHGFI_USEFILEATTRIBUTES);
        Assert.NotEqual(0, ok);
        try
        {
            var pixels = AppInfoProvider.IconPixels(info.hIcon, out var size);
            Assert.NotNull(pixels);
            Assert.True(size >= 16);
            Assert.Equal(size * size * 4, pixels.Length);
        }
        finally
        {
            User32.DestroyIcon(info.hIcon);
        }
    }

    [Fact]
    public void Shell_arguments_survive_drive_roots()
    {
        Assert.Equal("/select,\"C:\\Program Files\\a b.txt\"", Shell.ShellLauncher.RevealArguments("C:\\Program Files\\a b.txt"));
        Assert.Equal("-d \"C:\\Work\"", Shell.ShellLauncher.TerminalArguments("C:\\Work"));
        // A trailing backslash is doubled inside quotes, so it cannot escape the closing quote.
        Assert.Equal("-d \"D:\\My Files\\\\\"", Shell.ShellLauncher.TerminalArguments("D:\\My Files\\"));
        Assert.Equal("-d \"C:\\\\\"", Shell.ShellLauncher.TerminalArguments("C:\\"));
        Assert.Equal("/select,\"C:\\\\\"", Shell.ShellLauncher.RevealArguments("C:\\"));
        // Explorer splits on commas and wt on semicolons, so those paths are quoted too.
        Assert.Equal("/select,\"C:\\a\\report,v2.docx\"", Shell.ShellLauncher.RevealArguments("C:\\a\\report,v2.docx"));
        Assert.Equal("-d \"C:\\a;b\"", Shell.ShellLauncher.TerminalArguments("C:\\a;b"));
    }

    [Fact]
    public void Everything_dates_out_of_range_are_dropped_not_fatal()
    {
        Assert.Null(Files.EverythingClient.TryFileTime(long.MaxValue));
        Assert.Null(Files.EverythingClient.TryFileTime(-1));
        Assert.Null(Files.EverythingClient.TryFileTime(0));
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero), Files.EverythingClient.TryFileTime(new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc()));
    }

    [Fact]
    public void Everything_replies_only_count_from_the_queried_window()
    {
        Assert.True(Files.EverythingClient.IsFromTarget(0x1234, 0x1234));
        Assert.False(Files.EverythingClient.IsFromTarget(0, 0x1234));
        Assert.False(Files.EverythingClient.IsFromTarget(0x1234, 0));
        Assert.False(Files.EverythingClient.IsFromTarget(0x7FFF0, 0x7FFF2)); // two non-windows: no shared process
    }
}
