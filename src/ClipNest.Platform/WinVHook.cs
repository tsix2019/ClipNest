using System.Runtime.InteropServices;
using ClipNest.Platform.Native;
using static ClipNest.Platform.Native.User32;

namespace ClipNest.Platform;

/// <summary>
/// Takes Win+V over from Windows' clipboard history. The shell owns that hotkey, so RegisterHotKey fails;
/// a low-level keyboard hook sees the key first and swallows it. Installed only while the setting is on
/// (removing the hook gives Win+V back to Windows).
/// <para>
/// Every key press in the system waits for this hook, and Windows silently removes a low-level hook that
/// answers too slowly (LowLevelHooksTimeout) — after which Win+V opens Windows' own history again. So the
/// hook runs on a dedicated thread that does nothing but pump its messages (a busy UI thread, a blocking GC
/// or paged-out code can't stall it as much), and it is reinstalled every few seconds in case Windows
/// dropped it anyway.
/// </para>
/// </summary>
public sealed unsafe class WinVHook : IDisposable
{
    private const ushort VK_NONE = 0xFF; // unassigned: tapping it stops the Win key from opening Start
    private const uint WM_REFRESH = WM_APP + 1;
    private const uint SlowDelayMs = 300;
    private static readonly TimeSpan DefaultRefresh = TimeSpan.FromSeconds(10);

    private static WinVHook? _active;
    private readonly Thread _thread;
    private readonly uint _refreshMs;
    private uint _threadId;
    private volatile nint _hook;
    private int _recoveries;

    // Touched only on the hook thread.
    private bool _swallowingV;
    private uint _worstDelayMs;

    /// <summary>Raised on the hook's own thread after Win+V was pressed; keep handlers short (post work).</summary>
    public event Action? Pressed;

    public WinVHook() : this(DefaultRefresh) { }

    internal WinVHook(TimeSpan refreshEvery)
    {
        _refreshMs = (uint)Math.Max(10, refreshEvery.TotalMilliseconds);
        _active = this;
        var ready = new ManualResetEventSlim();
        _thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "Win+V hook", Priority = ThreadPriority.Highest };
        _thread.Start();
        ready.Wait();
    }

    public bool IsInstalled => _hook != 0;

    internal nint HookHandle => _hook;

    internal uint HookThreadId => _threadId;

    /// <summary>How many times the hook was found removed by Windows and put back.</summary>
    internal int Recoveries => Volatile.Read(ref _recoveries);

    /// <summary>Reinstalls the hook now instead of at the next tick.</summary>
    internal void RefreshNow() => PostThreadMessageW(_threadId, WM_REFRESH, 0, 0);

    private void Run(ManualResetEventSlim ready)
    {
        _threadId = Kernel32.GetCurrentThreadId();
        PeekMessageW(out _, 0, 0, 0, PM_NOREMOVE); // create the queue before anyone posts to it
        _hook = Install();
        var timer = SetTimer(0, 0, _refreshMs, 0);
        ready.Set();
        try
        {
            while (GetMessageW(out var msg, 0, 0, 0) > 0)
            {
                if (msg.message is WM_TIMER or WM_REFRESH) Refresh();
            }
        }
        finally
        {
            KillTimer(0, timer);
            var hook = _hook;
            _hook = 0;
            if (hook != 0) UnhookWindowsHookEx(hook);
        }
    }

    private static nint Install()
    {
        var hook = SetWindowsHookExW(WH_KEYBOARD_LL, &HookProc, Kernel32.GetModuleHandleW(null), 0);
        if (hook == 0) Log.Warn($"Win+V hook: SetWindowsHookEx failed: {Marshal.GetLastPInvokeError()}");
        return hook;
    }

    private void Refresh()
    {
        try
        {
            if (_worstDelayMs >= SlowDelayMs) Log.Warn($"Win+V hook: key presses reached the hook up to {_worstDelayMs} ms late");
            _worstDelayMs = 0;

            // The replacement goes in first, so there is never a moment without a hook.
            var old = _hook;
            var fresh = Install();
            if (fresh == 0) return; // keep what we have and try again next tick
            _hook = fresh;
            if (old != 0 && !UnhookWindowsHookEx(old))
            {
                Interlocked.Increment(ref _recoveries);
                Log.Warn($"Win+V hook had been removed by Windows (error {Marshal.GetLastPInvokeError()}); reinstalled it");
            }
        }
        catch (Exception e)
        {
            Log.Error("WinVHook refresh", e);
        }
    }

    [UnmanagedCallersOnly]
    private static nint HookProc(int code, nint wParam, nint lParam)
    {
        var self = _active;
        if (code >= 0 && self is not null)
        {
            try
            {
                var data = (KBDLLHOOKSTRUCT*)lParam;
                var delay = unchecked((uint)Environment.TickCount - data->time);
                if (delay > self._worstDelayMs && delay < 60_000) self._worstDelayMs = delay;
                if (self.Handle((uint)wParam, data)) return 1; // swallow
            }
            catch (Exception e)
            {
                Log.Error("WinVHook", e);
            }
        }
        return CallNextHookEx(0, code, wParam, lParam);
    }

    /// <summary>True when the key event must not reach other apps.</summary>
    private bool Handle(uint message, KBDLLHOOKSTRUCT* data)
    {
        if (data->vkCode != VK_V || data->dwExtraInfo == PasteInjector.InjectedTag) return false;
        var down = message is WM_KEYDOWN or WM_SYSKEYDOWN;

        if (!down)
        {
            // The V release that belongs to a swallowed press is swallowed too.
            if (!_swallowingV) return false;
            _swallowingV = false;
            return true;
        }

        var win = (GetAsyncKeyState(VK_LWIN) & 0x8000) != 0 || (GetAsyncKeyState(VK_RWIN) & 0x8000) != 0;
        if (!win) return false;
        if ((GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0 || (GetAsyncKeyState(VK_MENU) & 0x8000) != 0
            || (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0) return false; // Win+Ctrl+V etc. stay with Windows

        if (_swallowingV) return true; // auto-repeat while held
        _swallowingV = true;
        PasteInjector.TapKey(VK_NONE);
        Pressed?.Invoke();
        return true;
    }

    public void Dispose()
    {
        if (_thread.IsAlive && PostThreadMessageW(_threadId, WM_QUIT, 0, 0))
            _thread.Join(TimeSpan.FromSeconds(2));
        if (ReferenceEquals(_active, this)) _active = null;
    }
}
