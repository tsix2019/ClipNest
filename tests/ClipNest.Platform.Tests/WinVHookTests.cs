using ClipNest.Platform;
using ClipNest.Platform.Native;

namespace ClipNest.Platform.Tests;

public class WinVHookTests
{
    private static bool WaitUntil(Func<bool> condition, int timeoutMs = 3000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < deadline)
        {
            if (condition()) return true;
            Thread.Sleep(10);
        }
        return condition();
    }

    [Fact]
    public void Hook_lives_on_its_own_thread()
    {
        using var hook = new WinVHook();
        Assert.True(hook.IsInstalled);
        Assert.NotEqual(0u, hook.HookThreadId);
        Assert.NotEqual(Kernel32.GetCurrentThreadId(), hook.HookThreadId);
    }

    [Fact]
    public void Hook_removed_by_windows_is_reinstalled()
    {
        using var hook = new WinVHook(TimeSpan.FromHours(1)); // no timer tick during the test
        var removed = hook.HookHandle;
        Assert.NotEqual((nint)0, removed);

        // What Windows does to a hook that answered too slowly: it is gone, silently.
        Assert.True(User32.UnhookWindowsHookEx(removed));
        hook.RefreshNow();

        Assert.True(WaitUntil(() => hook.Recoveries == 1), "the removed hook was never noticed");
        Assert.True(hook.IsInstalled);
    }

    [Fact]
    public void Dispose_removes_the_hook_and_stops_the_thread()
    {
        var hook = new WinVHook();
        hook.Dispose();
        Assert.False(hook.IsInstalled);
        Assert.Equal((nint)0, hook.HookHandle);
    }
}
