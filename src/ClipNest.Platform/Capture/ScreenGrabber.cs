using ClipNest.Core.Capture;
using ClipNest.Platform.Native;
using static ClipNest.Platform.Native.User32;

namespace ClipNest.Platform.Capture;

/// <summary>A frozen copy of the screen: BGRA pixels (top-down, opaque) covering <see cref="Bounds"/>.</summary>
public sealed class Frame(byte[] bgra, RectI bounds)
{
    public byte[] Bgra { get; } = bgra;

    /// <summary>Where the frame sits on the virtual desktop (physical pixels; X/Y may be negative).</summary>
    public RectI Bounds { get; } = bounds;

    public int Width => Bounds.Width;

    public int Height => Bounds.Height;
}

/// <summary>Grabs the whole virtual desktop (every monitor) in one GDI BitBlt.</summary>
public static unsafe class ScreenGrabber
{
    public static RectI VirtualBounds() => new(
        GetSystemMetrics(SM_XVIRTUALSCREEN), GetSystemMetrics(SM_YVIRTUALSCREEN),
        GetSystemMetrics(SM_CXVIRTUALSCREEN), GetSystemMetrics(SM_CYVIRTUALSCREEN));

    /// <returns>Null when the desktop can't be read (secure desktop: UAC prompt, lock screen).</returns>
    public static Frame? Grab(bool withCursor)
    {
        var bounds = VirtualBounds();
        if (bounds.IsEmpty) return null;
        var screen = GetDC(0);
        if (screen == 0) return null;
        try
        {
            using var surface = new DibSurface(bounds.Width, bounds.Height);
            if (!Gdi32.BitBlt(surface.Hdc, 0, 0, bounds.Width, bounds.Height, screen, bounds.X, bounds.Y, Gdi32.SRCCOPY | Gdi32.CAPTUREBLT))
            {
                Log.Warn("Screen grab: BitBlt failed");
                return null;
            }
            if (withCursor) DrawCursor(surface.Hdc, bounds);
            surface.MakeOpaque();
            return new Frame(surface.ToArray(), bounds);
        }
        catch (OutOfMemoryException e)
        {
            Log.Error("Screen grab", e);
            return null;
        }
        finally
        {
            ReleaseDC(0, screen);
        }
    }

    /// <summary>Draws the mouse pointer onto a grab of <paramref name="bounds"/>.</summary>
    internal static void DrawCursor(nint hdc, RectI bounds)
    {
        var info = new CURSORINFO { cbSize = (uint)sizeof(CURSORINFO) };
        if (!GetCursorInfo(ref info) || (info.flags & CURSOR_SHOWING) == 0 || info.hCursor == 0) return;
        int hotX = 0, hotY = 0;
        if (GetIconInfo(info.hCursor, out var icon))
        {
            hotX = icon.xHotspot;
            hotY = icon.yHotspot;
            if (icon.hbmMask != 0) Gdi32.DeleteObject(icon.hbmMask);
            if (icon.hbmColor != 0) Gdi32.DeleteObject(icon.hbmColor);
        }
        DrawIconEx(hdc, info.ptScreenPos.X - bounds.X - hotX, info.ptScreenPos.Y - bounds.Y - hotY, info.hCursor, 0, 0, 0, 0, DI_NORMAL);
    }
}

/// <param name="Bounds">The monitor in physical pixels.</param>
/// <param name="WorkArea">Without the taskbar.</param>
/// <param name="Dpi">Effective DPI (96 = 100%).</param>
public sealed record MonitorInfo(RectI Bounds, RectI WorkArea, int Dpi)
{
    public double Scale => Dpi / 96.0;
}

public static unsafe class Monitors
{
    [ThreadStatic] private static List<nint>? _found;

    public static IReadOnlyList<MonitorInfo> All()
    {
        _found = [];
        try
        {
            EnumDisplayMonitors(0, null, &OnMonitor, 0);
            var list = new List<MonitorInfo>(_found.Count);
            foreach (var handle in _found)
            {
                var mi = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
                if (!GetMonitorInfoW(handle, ref mi)) continue;
                var dpi = Shcore.GetDpiForMonitor(handle, Shcore.MDT_EFFECTIVE_DPI, out var dx, out _) == 0 ? (int)dx : 96;
                list.Add(new MonitorInfo(ToRect(mi.rcMonitor), ToRect(mi.rcWork), dpi));
            }
            return list;
        }
        finally
        {
            _found = null;
        }
    }

    /// <summary>The monitor containing <paramref name="p"/>, else the nearest one.</summary>
    public static MonitorInfo At(IReadOnlyList<MonitorInfo> monitors, PointI p)
    {
        foreach (var m in monitors)
        {
            if (m.Bounds.Contains(p)) return m;
        }
        MonitorInfo? best = null;
        var bestDistance = double.MaxValue;
        foreach (var m in monitors)
        {
            var d = PointI.Distance(m.Bounds.Center, p);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = m;
            }
        }
        return best ?? new MonitorInfo(ScreenGrabber.VirtualBounds(), ScreenGrabber.VirtualBounds(), 96);
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static int OnMonitor(nint monitor, nint hdc, RECT* rect, nint data)
    {
        _found?.Add(monitor);
        return 1;
    }

    internal static RectI ToRect(RECT r) => new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
}
