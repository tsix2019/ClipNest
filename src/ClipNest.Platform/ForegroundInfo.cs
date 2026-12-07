using ClipNest.Platform.Native;

namespace ClipNest.Platform;

/// <summary>Public window queries for the App layer (the interop classes are internal to Platform).</summary>
public static unsafe class ForegroundInfo
{
    public static nint Foreground() => User32.GetForegroundWindow();

    /// <summary>The window still exists (minimized counts).</summary>
    public static bool Exists(nint hwnd) => hwnd != 0 && ShellNative.IsWindow(hwnd);

    /// <summary>The window still exists and is not minimized.</summary>
    public static bool IsAlive(nint hwnd) => hwnd != 0 && ShellNative.IsWindow(hwnd) && !ShellNative.IsIconic(hwnd);

    public static string ClassName(nint hwnd)
    {
        if (hwnd == 0) return "";
        var buffer = stackalloc char[256];
        var len = ShellNative.GetClassNameW(hwnd, buffer, 256);
        return len > 0 ? new string(buffer, 0, len) : "";
    }

    /// <summary>
    /// A borderless window covering its whole monitor (games, video players, presentations). Maximized windows
    /// keep their caption, so they never count, even with an auto-hiding taskbar.
    /// </summary>
    public static bool IsFullScreen(nint hwnd)
    {
        if (hwnd == 0 || !ShellNative.IsWindow(hwnd)) return false;
        if (ShellNative.IsZoomed(hwnd)) return false; // maximized, even a frameless one (VS Code, Discord), is not full screen
        if (ClassName(hwnd) is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;
        if ((ShellNative.GetWindowLongPtr(hwnd, User32.GWL_STYLE) & ShellNative.WS_CAPTION) == ShellNative.WS_CAPTION) return false;
        if (!ShellNative.GetWindowRect(hwnd, out var r)) return false;
        var info = new User32.MONITORINFO { cbSize = (uint)sizeof(User32.MONITORINFO) };
        if (!User32.GetMonitorInfoW(ShellNative.MonitorFromWindow(hwnd, ShellNative.MONITOR_DEFAULTTONEAREST), ref info)) return false;
        var m = info.rcMonitor;
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }

    /// <summary>DPI scale of the monitor showing <paramref name="hwnd"/> (1.0 = 96 DPI).</summary>
    public static double MonitorScale(nint hwnd)
    {
        var monitor = ShellNative.MonitorFromWindow(hwnd, ShellNative.MONITOR_DEFAULTTONEAREST);
        return Shcore.GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1.0;
    }

    public static (int Left, int Top, int Right, int Bottom)? WindowRect(nint hwnd) =>
        ShellNative.GetWindowRect(hwnd, out var r) ? (r.Left, r.Top, r.Right, r.Bottom) : null;

    /// <summary>Work area (physical pixels) of the monitor showing <paramref name="hwnd"/>.</summary>
    public static PixelRect WorkAreaOf(nint hwnd)
    {
        var info = new User32.MONITORINFO { cbSize = (uint)sizeof(User32.MONITORINFO) };
        User32.GetMonitorInfoW(ShellNative.MonitorFromWindow(hwnd, ShellNative.MONITOR_DEFAULTTONEAREST), ref info);
        var w = info.rcWork;
        return new PixelRect(w.Left, w.Top, w.Right - w.Left, w.Bottom - w.Top);
    }
}
