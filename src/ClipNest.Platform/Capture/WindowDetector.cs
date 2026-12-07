using System.Runtime.InteropServices;
using ClipNest.Core.Capture;
using ClipNest.Platform.Native;
using static ClipNest.Platform.Native.User32;

namespace ClipNest.Platform.Capture;

/// <summary>A window or child control the overlay can snap to.</summary>
public sealed class DetectedWindow(nint hwnd, RectI rect, DetectedWindow? parent)
{
    public nint Hwnd { get; } = hwnd;

    public RectI Rect { get; } = rect;

    public DetectedWindow? Parent { get; } = parent;

    /// <summary>Children in z-order, topmost first (top-level windows list theirs on first use).</summary>
    public List<DetectedWindow> Children { get; } = [];

    internal bool ChildrenListed { get; set; }
}

/// <summary>
/// Visible windows and their child controls, listed once when a capture starts (the screen is frozen, so the list
/// stays valid). Level 0 is the top-level window under the mouse, 1 its child under the mouse, and so on.
/// </summary>
public sealed unsafe class WindowDetector
{
    private const int MaxChildren = 4000;
    private const int MinSize = 8;

    private static readonly HashSet<string> SkippedClasses = new(StringComparer.Ordinal)
    {
        "Progman", "WorkerW", "SysShadow", "IME", "MSCTFIME UI",
    };

    [ThreadStatic] private static List<nint>? _found;

    private readonly List<DetectedWindow> _topLevel; // topmost first

    private WindowDetector(List<DetectedWindow> topLevel) => _topLevel = topLevel;

    public IReadOnlyList<DetectedWindow> TopLevel => _topLevel;

    /// <param name="exclude">A window to leave out (the overlay itself).</param>
    public static WindowDetector Snapshot(nint exclude)
    {
        var top = new List<DetectedWindow>();
        foreach (var hwnd in Enumerate(0))
        {
            if (hwnd == exclude || !IsCandidate(hwnd, topLevel: true)) continue;
            var rect = FrameRect(hwnd);
            if (rect.Width < MinSize || rect.Height < MinSize) continue;
            top.Add(new DetectedWindow(hwnd, rect, null));
        }
        return new WindowDetector(top);
    }

    /// <summary>The window at <paramref name="p"/> at <paramref name="level"/> (deepest available when deeper).</summary>
    public DetectedWindow? At(PointI p, int level)
    {
        var current = _topLevel.FirstOrDefault(w => w.Rect.Contains(p));
        if (current is not null && level > 0) EnsureChildren(current);
        for (var i = 0; current is not null && i < level; i++)
        {
            var child = current.Children.FirstOrDefault(c => c.Rect.Contains(p));
            if (child is null) break;
            current = child;
        }
        return current;
    }

    /// <summary>How many levels below the top-level window exist at <paramref name="p"/>.</summary>
    public int MaxLevel(PointI p)
    {
        var current = _topLevel.FirstOrDefault(w => w.Rect.Contains(p));
        if (current is not null) EnsureChildren(current);
        var level = 0;
        while (current?.Children.FirstOrDefault(c => c.Rect.Contains(p)) is { } child)
        {
            current = child;
            level++;
        }
        return level;
    }

    /// <summary>Lists a top-level window's controls the first time someone looks inside it.</summary>
    private static void EnsureChildren(DetectedWindow window)
    {
        if (window.ChildrenListed) return;
        window.ChildrenListed = true;
        AddChildren(window, MaxChildren);
    }

    private static int AddChildren(DetectedWindow window, int budget)
    {
        var byHandle = new Dictionary<nint, DetectedWindow> { [window.Hwnd] = window };
        var added = 0;
        // EnumChildWindows walks all descendants, parents before their children, each level in z-order.
        foreach (var child in Enumerate(window.Hwnd))
        {
            if (added >= budget) break;
            if (!IsCandidate(child, topLevel: false)) continue;
            if (!byHandle.TryGetValue(GetParent(child), out var parent)) continue; // parent was skipped
            if (!GetWindowRect(child, out var r)) continue;
            var rect = Monitors.ToRect(r).Intersect(parent.Rect);
            if (rect.Width < MinSize || rect.Height < MinSize || rect == parent.Rect) continue;
            var node = new DetectedWindow(child, rect, parent);
            parent.Children.Add(node);
            byHandle[child] = node;
            added++;
        }
        return added;
    }

    private static List<nint> Enumerate(nint parent)
    {
        _found = [];
        try
        {
            if (parent == 0) EnumWindows(&OnWindow, 0);
            else EnumChildWindows(parent, &OnWindow, 0);
            return _found;
        }
        finally
        {
            _found = null;
        }
    }

    [UnmanagedCallersOnly]
    private static int OnWindow(nint hwnd, nint data)
    {
        _found?.Add(hwnd);
        return 1;
    }

    private static bool IsCandidate(nint hwnd, bool topLevel)
    {
        if (!IsWindowVisible(hwnd)) return false;
        if (topLevel)
        {
            if (IsIconic(hwnd)) return false;
            var ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
            if ((ex & WS_EX_TRANSPARENT) != 0) return false; // click-through overlays
            int cloaked = 0;
            if (Dwmapi.DwmGetWindowAttribute(hwnd, Dwmapi.DWMWA_CLOAKED, &cloaked, sizeof(int)) == 0 && cloaked != 0) return false;
        }
        var name = stackalloc char[64];
        var len = GetClassNameW(hwnd, name, 64);
        return len <= 0 || !SkippedClasses.Contains(new string(name, 0, len));
    }

    /// <summary>The visible frame (without the invisible resize border Windows 10+ adds).</summary>
    private static RectI FrameRect(nint hwnd)
    {
        RECT r;
        if (Dwmapi.DwmGetWindowAttribute(hwnd, Dwmapi.DWMWA_EXTENDED_FRAME_BOUNDS, &r, sizeof(RECT)) == 0)
            return Monitors.ToRect(r);
        return GetWindowRect(hwnd, out r) ? Monitors.ToRect(r) : default;
    }
}
