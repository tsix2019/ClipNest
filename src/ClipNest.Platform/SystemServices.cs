using ClipNest.Platform.Native;
using Microsoft.Win32;
using static ClipNest.Platform.Native.User32;

namespace ClipNest.Platform;

/// <summary>"Launch at startup" via the per-user Run key (GitHub build; the packaged build uses <see cref="PackagedStartup"/>).</summary>
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "ClipNest";
    public const string AutostartArgument = "--autostart";

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) is string;
    }

    public static void SetEnabled(bool enabled, string exePath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(ValueName, $"\"{exePath}\" {AutostartArgument}");
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}

/// <summary>What the packaged build's startup task (<c>windows.startupTask</c> in the package manifest) is doing.</summary>
public enum StartupTaskStatus
{
    Disabled,
    Enabled,

    /// <summary>Turned off in Task Manager or Settings → Apps → Startup; only the user can turn it back on there.</summary>
    DisabledByUser,

    /// <summary>Turned off (or on) by group policy.</summary>
    DisabledByPolicy,
    EnabledByPolicy,

    /// <summary>Not packaged, or the task could not be read.</summary>
    Unavailable,
}

/// <summary>
/// "Launch at startup" for the packaged (Microsoft Store) build: the startup task declared in the manifest. Writes to
/// the Run key are virtualized for packaged apps, so they would never take effect.
/// </summary>
public static class PackagedStartup
{
    public const string TaskId = "ClipNestStartup";

    public static async Task<StartupTaskStatus> GetStatusAsync()
    {
        if (!AppEnvironment.IsPackaged) return StartupTaskStatus.Unavailable;
        try
        {
            var task = await Windows.ApplicationModel.StartupTask.GetAsync(TaskId);
            return Map(task.State);
        }
        catch (Exception e)
        {
            Log.Warn($"Reading the startup task: {e.GetType().Name}: {e.Message}");
            return StartupTaskStatus.Unavailable;
        }
    }

    /// <summary>Enables or disables the task; returns the resulting status (a user's "disabled" choice is never overridden).</summary>
    public static async Task<StartupTaskStatus> SetEnabledAsync(bool enabled)
    {
        if (!AppEnvironment.IsPackaged) return StartupTaskStatus.Unavailable;
        try
        {
            var task = await Windows.ApplicationModel.StartupTask.GetAsync(TaskId);
            if (enabled)
            {
                // No consent dialog for packaged desktop apps; the caller only gets here after the user agreed.
                if (task.State == Windows.ApplicationModel.StartupTaskState.Disabled) return Map(await task.RequestEnableAsync());
            }
            else if (task.State == Windows.ApplicationModel.StartupTaskState.Enabled)
            {
                task.Disable();
            }
            return Map(task.State);
        }
        catch (Exception e)
        {
            Log.Warn($"Changing the startup task: {e.GetType().Name}: {e.Message}");
            return StartupTaskStatus.Unavailable;
        }
    }

    private static StartupTaskStatus Map(Windows.ApplicationModel.StartupTaskState state) => state switch
    {
        Windows.ApplicationModel.StartupTaskState.Enabled => StartupTaskStatus.Enabled,
        Windows.ApplicationModel.StartupTaskState.DisabledByUser => StartupTaskStatus.DisabledByUser,
        Windows.ApplicationModel.StartupTaskState.DisabledByPolicy => StartupTaskStatus.DisabledByPolicy,
        Windows.ApplicationModel.StartupTaskState.EnabledByPolicy => StartupTaskStatus.EnabledByPolicy,
        _ => StartupTaskStatus.Disabled,
    };
}

/// <summary>Ensures one ClipNest per user session; a second launch asks the first to show its panel.</summary>
public sealed class SingleInstance : IDisposable
{
    /// <summary>Posted to the running instance's <see cref="MessageWindow"/>.</summary>
    public static readonly uint ActivateMessage = RegisterWindowMessageW("ClipNest.Activate");

    private readonly Mutex _mutex;

    private SingleInstance(Mutex mutex) => _mutex = mutex;

    public static SingleInstance? TryAcquire(string name)
    {
        Mutex mutex;
        try
        {
            mutex = new Mutex(initiallyOwned: true, @"Local\" + name, out var created);
            if (created) return new SingleInstance(mutex);
        }
        catch (UnauthorizedAccessException)
        {
            return null; // an elevated instance owns it: it is running
        }
        mutex.Dispose();
        return null;
    }

    /// <param name="toggle">True: show the panel if hidden, hide it if shown. False: always show.</param>
    /// <returns>False when no instance was found or it could not be reached.</returns>
    public static bool SignalExisting(bool toggle = false)
    {
        var hwnd = FindWindowW(MessageWindow.ClassName, null);
        if (hwnd == 0) return false;
        // We were just launched by the user, so we may set the foreground: hand that right to the running instance.
        GetWindowThreadProcessId(hwnd, out var pid);
        AllowSetForegroundWindow(pid);
        return PostMessageW(hwnd, ActivateMessage, toggle ? 1 : 0, 0);
    }

    /// <summary>Waits for a starting instance to come up, then signals it.</summary>
    public static bool SignalWhenRunning(bool toggle, TimeSpan timeout)
    {
        var deadline = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        while (Environment.TickCount64 < deadline)
        {
            if (SignalExisting(toggle)) return true;
            Thread.Sleep(100);
        }
        return false;
    }

    public void Dispose()
    {
        try { _mutex.ReleaseMutex(); } catch (ApplicationException) { }
        _mutex.Dispose();
    }
}

/// <summary>Physical-pixel rectangle.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height);

public static class DisplayHelper
{
    /// <summary>Mouse position in physical screen pixels.</summary>
    public static (int X, int Y) CursorPosition()
    {
        GetCursorPos(out var pt);
        return (pt.X, pt.Y);
    }

    /// <summary>Work area (excluding the taskbar) and DPI scale of the monitor under the mouse cursor.</summary>
    public static (PixelRect WorkArea, double Scale) GetCursorMonitor()
    {
        GetCursorPos(out var pt);
        var monitor = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfoW(monitor, ref info);
        var dpi = Shcore.GetDpiForMonitor(monitor, Shcore.MDT_EFFECTIVE_DPI, out var dx, out _) == 0 ? dx : 96u;
        var r = info.rcWork;
        return (new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top), dpi / 96.0);
    }
}

public static class WindowStyler
{
    /// <summary>Gives the window keyboard focus (allowed right after a hotkey or tray click).</summary>
    /// <returns>True when <paramref name="hwnd"/> ended up in the foreground.</returns>
    public static bool BringToFront(nint hwnd)
    {
        if (GetForegroundWindow() == hwnd || SetForegroundWindow(hwnd)) return true;

        // Foreground lock: borrow the current foreground thread's input state.
        var fgThread = GetWindowThreadProcessId(GetForegroundWindow(), out _);
        var self = Kernel32.GetCurrentThreadId();
        if (fgThread != 0 && fgThread != self && AttachThreadInput(self, fgThread, true))
        {
            BringWindowToTop(hwnd);
            SetForegroundWindow(hwnd);
            AttachThreadInput(self, fgThread, false);
        }
        if (GetForegroundWindow() == hwnd) return true;

        // Last resort: a synthetic Alt tap counts as "last input" and lifts the lock.
        // Release Alt only after switching, so the old app does not enter menu mode.
        PasteInjector.SendAlt(up: false);
        SetForegroundWindow(hwnd);
        PasteInjector.SendAlt(up: true);
        return GetForegroundWindow() == hwnd;
    }

    /// <summary>Hides the window from the taskbar and Alt+Tab.</summary>
    public static void MakeToolWindow(nint hwnd)
    {
        var ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, (ex | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW);
    }

    /// <summary>Clicking the window will not activate it (keeps focus in the panel).</summary>
    public static void MakeNoActivate(nint hwnd)
    {
        var ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, ex | WS_EX_NOACTIVATE);
    }

    /// <summary>
    /// Strips the frame styles a borderless WinUI window keeps (WS_DLGFRAME, window edge). Otherwise Windows
    /// draws a light 1px frame just inside the rounded corners, which glares on a dark theme.
    /// </summary>
    public static unsafe void RemoveFrame(nint hwnd)
    {
        var style = GetWindowLongPtr(hwnd, GWL_STYLE);
        var ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        var newStyle = style & ~(WS_CAPTION | WS_THICKFRAME);
        var newEx = ex & ~(WS_EX_DLGMODALFRAME | WS_EX_WINDOWEDGE | WS_EX_CLIENTEDGE | WS_EX_STATICEDGE);
        // Even with the styles gone, a 1px light non-client strip survived inside the rounded DWM border
        // (and showed as light wedges in the corners). Answering WM_NCCALCSIZE with "no frame" makes the
        // client area, and with it the backdrop, cover the whole window.
        var firstTime = !FramelessWindows.ContainsKey(hwnd);
        if (firstTime) FramelessWindows[hwnd] = SetWindowLongPtr(hwnd, GWLP_WNDPROC, (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&FramelessProc);
        if (!firstTime && newStyle == style && newEx == ex) return;
        SetWindowLongPtr(hwnd, GWL_STYLE, newStyle);
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, newEx);
        SetWindowPos(hwnd, 0, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    }

    private const uint WM_NCCALCSIZE = 0x0083;
    private const uint WM_NCDESTROY = 0x0082;
    private static readonly Dictionary<nint, nint> FramelessWindows = []; // hwnd -> previous window procedure

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static nint FramelessProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        if (!FramelessWindows.TryGetValue(hwnd, out var prev)) return 0;
        if (msg == WM_NCCALCSIZE && wParam != 0) return 0; // client rect = window rect: no frame strip left
        if (msg == WM_NCDESTROY)
        {
            SetWindowLongPtr(hwnd, GWLP_WNDPROC, prev);
            FramelessWindows.Remove(hwnd);
        }
        return CallWindowProc(prev, hwnd, msg, wParam, lParam);
    }

    /// <summary>Windows 11 rounded corners; ignored on Windows 10.</summary>
    /// <summary>
    /// Moves a pre-created, not yet shown window off every monitor at 1x1. DWM can draw the rounded border of
    /// such a window at its default position even though it is hidden, which left empty outlined frames on the
    /// desktop. The window is placed properly when it is first shown.
    /// </summary>
    public static void ParkOffscreen(nint hwnd) =>
        SetWindowPos(hwnd, 0, -32000, -32000, 1, 1, SWP_NOZORDER | SWP_NOACTIVATE);

    public static void SetRoundedCorners(nint hwnd)
    {
        var pref = Dwmapi.DWMWCP_ROUND;
        Dwmapi.DwmSetWindowAttribute(hwnd, Dwmapi.DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
    }

    /// <summary>
    /// Colors the 1px border Windows 11 draws around every window, borderless ones included. Its default is a
    /// light grey that glares around a dark popup. <paramref name="rgb"/> is 0xRRGGBB; null restores the
    /// system default (light theme, high contrast). Ignored on Windows 10.
    /// </summary>
    public static void SetBorderColor(nint hwnd, uint? rgb)
    {
        var color = rgb is { } c
            ? ((c & 0xFF) << 16) | (c & 0xFF00) | ((c >> 16) & 0xFF) // COLORREF is 0x00BBGGRR
            : Dwmapi.DWMWA_COLOR_DEFAULT;
        Dwmapi.DwmSetWindowAttribute(hwnd, Dwmapi.DWMWA_BORDER_COLOR, ref color, sizeof(uint));
    }

    /// <summary>Keeps the window out of screenshots, recordings and screen sharing.</summary>
    public static void SetCaptureExcluded(nint hwnd, bool exclude)
    {
        if (!SetWindowDisplayAffinity(hwnd, exclude ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE) && exclude)
            SetWindowDisplayAffinity(hwnd, WDA_MONITOR); // pre-2004 Windows 10: shows black instead
    }
}

public static class MemoryTrimmer
{
    /// <summary>Compacts the managed heap and returns unused pages to the OS.</summary>
    public static void Trim()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        Kernel32.SetProcessWorkingSetSize(Kernel32.GetCurrentProcess(), -1, -1);
    }
}

public static class NativeIcon
{
    /// <summary>Loads an .ico file at the given pixel size (caller destroys with <see cref="Destroy"/>).</summary>
    public static nint Load(string icoPath, int size) =>
        LoadImageW(0, icoPath, IMAGE_ICON, size, size, LR_LOADFROMFILE);

    public static void Destroy(nint icon)
    {
        if (icon != 0) DestroyIcon(icon);
    }

    public static int SmallIconSize() =>
        GetSystemMetricsForDpi(49 /* SM_CXSMICON */, GetDpiForSystem());
}
