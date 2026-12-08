using System.Runtime.InteropServices;
using ClipNest.Platform.Native;
using static ClipNest.Platform.Native.User32;

namespace ClipNest.Platform;

/// <summary>
/// A WH_KEYBOARD_LL hook on a dedicated high-priority thread that only pumps messages, reinstalled every few
/// seconds because Windows silently removes hooks that answer too slowly (LowLevelHooksTimeout).
/// Subclasses decide per key event whether to swallow it; keep that decision fast.
/// </summary>
public abstract unsafe class LowLevelKeyboardHook : IDisposable
{
    private const uint WM_REFRESH = WM_APP + 1;
    private const uint SlowDelayMs = 300;

    [ThreadStatic] private static LowLevelKeyboardHook? t_current;

    private readonly Thread _thread;
    private readonly uint _refreshMs;
    private readonly string _name;
    private uint _threadId;
    private volatile nint _hook;
    private int _recoveries;
    private uint _worstDelayMs; // hook thread only
    private int _eventsSeen;

    protected LowLevelKeyboardHook(string name, TimeSpan refreshEvery)
    {
        _name = name;
        _refreshMs = (uint)Math.Max(10, refreshEvery.TotalMilliseconds);
        var ready = new ManualResetEventSlim();
        _thread = new Thread(() => Run(ready)) { IsBackground = true, Name = name, Priority = ThreadPriority.Highest };
        _thread.Start();
        ready.Wait();
    }

    public bool IsInstalled => _hook != 0;

    internal nint HookHandle => _hook;

    internal uint HookThreadId => _threadId;

    /// <summary>How many times the hook was found removed by Windows and put back.</summary>
    internal int Recoveries => Volatile.Read(ref _recoveries);

    /// <summary>Key events delivered to this instance (lets tests prove the per-thread dispatch).</summary>
    internal int EventsSeen => Volatile.Read(ref _eventsSeen);

    /// <summary>Reinstalls the hook now instead of at the next tick.</summary>
    internal void RefreshNow() => PostThreadMessageW(_threadId, WM_REFRESH, 0, 0);

    /// <summary>True when the key event must not reach other apps. Runs on the hook thread.</summary>
    private protected abstract bool Handle(uint message, KBDLLHOOKSTRUCT* data);

    private void Run(ManualResetEventSlim ready)
    {
        t_current = this;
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

    private nint Install()
    {
        var hook = SetWindowsHookExW(WH_KEYBOARD_LL, &HookProc, Kernel32.GetModuleHandleW(null), 0);
        if (hook == 0) Log.Warn($"{_name}: SetWindowsHookEx failed: {Marshal.GetLastPInvokeError()}");
        return hook;
    }

    private void Refresh()
    {
        try
        {
            if (_worstDelayMs >= SlowDelayMs) Log.Warn($"{_name}: key presses reached the hook up to {_worstDelayMs} ms late");
            _worstDelayMs = 0;

            // The replacement goes in first, so there is never a moment without a hook.
            var old = _hook;
            var fresh = Install();
            if (fresh == 0) return; // keep what we have and try again next tick
            _hook = fresh;
            if (old != 0 && !UnhookWindowsHookEx(old))
            {
                Interlocked.Increment(ref _recoveries);
                Log.Warn($"{_name} had been removed by Windows (error {Marshal.GetLastPInvokeError()}); reinstalled it");
            }
        }
        catch (Exception e)
        {
            Log.Error(_name + " refresh", e);
        }
    }

    [UnmanagedCallersOnly]
    private static nint HookProc(int code, nint wParam, nint lParam)
    {
        var self = t_current;
        if (code >= 0 && self is not null)
        {
            try
            {
                var data = (KBDLLHOOKSTRUCT*)lParam;
                var delay = unchecked((uint)Environment.TickCount - data->time);
                if (delay > self._worstDelayMs && delay < 60_000) self._worstDelayMs = delay;
                Interlocked.Increment(ref self._eventsSeen);
                if (self.Handle((uint)wParam, data)) return 1; // swallow
            }
            catch (Exception e)
            {
                Log.Error(self._name, e);
            }
        }
        return CallNextHookEx(0, code, wParam, lParam);
    }

    public void Dispose()
    {
        if (_thread.IsAlive && PostThreadMessageW(_threadId, WM_QUIT, 0, 0))
            _thread.Join(TimeSpan.FromSeconds(2));
        GC.SuppressFinalize(this);
    }
}
