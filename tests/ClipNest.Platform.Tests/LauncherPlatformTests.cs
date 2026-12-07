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

    /// <summary>Opens a real dialog, jumps it to another folder with a file name, presses OK, and always closes it.</summary>
    private static async Task AssertDialogJumps(bool open)
    {
        var start = Directory.CreateTempSubdirectory("clipnest-dlg-a-").FullName;
        var target = Directory.CreateTempSubdirectory("clipnest-dlg-b-").FullName;
        var picked = Path.Combine(target, "picked.txt");
        if (open) File.WriteAllText(picked, "");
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
            Assert.False(Shell.FileDialogDetector.IsFileDialog(ShellNative.FindWindowW("Shell_TrayWnd", null)));

            Assert.Equal(Shell.DialogJumpOutcome.Jumped, await Shell.FileDialogNavigator.SelectFileAsync(dialog, picked));
            ShellNative.SendMessageTimeoutW(dialog, ShellNative.WM_COMMAND, ShellNative.IDOK, 0, ShellNative.SMTO_ABORTIFHUNG, 2000, out _);

            var chosen = await result.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.Equal(picked, chosen, ignoreCase: true);
        }
        finally
        {
            const int IDCANCEL = 2;
            if (dialog != 0 && ShellNative.IsWindow(dialog))
            {
                User32.PostMessageW(dialog, ShellNative.WM_COMMAND, IDCANCEL, 0);
                if (!WaitUntil(() => !ShellNative.IsWindow(dialog), 2000)) User32.PostMessageW(dialog, User32.WM_CLOSE, 0, 0);
                WaitUntil(() => !ShellNative.IsWindow(dialog), 2000);
            }
            try { await result.WaitAsync(TimeSpan.FromSeconds(3)); } catch (TimeoutException) { }
            foreach (var dir in new[] { start, target })
                try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }

    [Fact]
    public Task Save_dialog_is_detected_and_jumps() => AssertDialogJumps(open: false);

    [Fact]
    public Task Open_dialog_is_detected_and_jumps() => AssertDialogJumps(open: true);
}
