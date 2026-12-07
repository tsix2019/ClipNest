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
}
