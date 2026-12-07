using System.Runtime.InteropServices;
using ClipNest.Core.Capture;
using ClipNest.Platform.Native;
using static ClipNest.Platform.Native.User32;

namespace ClipNest.Platform.Capture;

/// <summary>Live grabs of one screen region and scroll-wheel input, for scrolling screenshots.</summary>
public static unsafe class ScrollInput
{
    /// <summary>The region as it is on screen right now (BGRA).</summary>
    public static byte[]? GrabRegion(RectI screenRect, bool withCursor = false)
    {
        var screen = GetDC(0);
        if (screen == 0) return null;
        try
        {
            using var surface = new DibSurface(screenRect.Width, screenRect.Height);
            if (!Gdi32.BitBlt(surface.Hdc, 0, 0, screenRect.Width, screenRect.Height, screen, screenRect.X, screenRect.Y, Gdi32.SRCCOPY))
                return null;
            if (withCursor) ScreenGrabber.DrawCursor(surface.Hdc, screenRect);
            surface.MakeOpaque();
            return surface.ToArray();
        }
        finally
        {
            ReleaseDC(0, screen);
        }
    }

    /// <summary>Moves the pointer to <paramref name="at"/> and turns the wheel (negative = scroll down).</summary>
    public static void Wheel(PointI at, int notches)
    {
        SetCursorPos(at.X, at.Y);
        var input = new MOUSE_INPUT { type = INPUT_MOUSE, mouseData = unchecked((uint)(notches * 120)), dwFlags = MOUSEEVENTF_WHEEL };
        SendMouseInput(1, &input, sizeof(MOUSE_INPUT));
    }
}

/// <summary>
/// A plain topmost popup painted by a callback: the frame around a scrolling region and the status bar under it.
/// Never takes focus, so the app being scrolled keeps it.
/// </summary>
public sealed unsafe class SimpleWindow : IDisposable
{
    private const string ClassName = "ClipNest.Simple";
    private static readonly Dictionary<nint, SimpleWindow> Windows = [];
    private static bool _registered;

    private const nuint FadeTimer = 1;
    private readonly Action<Painter, int, int>? _paint;
    private readonly Tween _fade = new(0);
    private DibSurface? _back;

    /// <param name="clickThrough">Clicks pass to the windows below (frame edges).</param>
    public SimpleWindow(RectI bounds, Action<Painter, int, int>? paint, bool clickThrough)
    {
        _paint = paint;
        var hInstance = Kernel32.GetModuleHandleW(null);
        if (!_registered)
        {
            fixed (char* name = ClassName)
            {
                var wc = new WNDCLASSEXW
                {
                    cbSize = (uint)sizeof(WNDCLASSEXW),
                    lpfnWndProc = &WndProc,
                    hInstance = hInstance,
                    lpszClassName = name,
                };
                if (RegisterClassExW(in wc) == 0)
                    throw new InvalidOperationException($"RegisterClassEx failed: {Marshal.GetLastPInvokeError()}");
            }
            _registered = true;
        }
        var ex = WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED | (clickThrough ? WS_EX_TRANSPARENT : 0);
        Handle = CreateWindowExW(ex, ClassName, "ClipNest", WS_POPUP, bounds.X, bounds.Y, bounds.Width, bounds.Height, 0, 0, hInstance, 0);
        if (Handle == 0) throw new InvalidOperationException($"CreateWindowEx failed: {Marshal.GetLastPInvokeError()}");
        SetLayeredWindowAttributes(Handle, 0, 0, LWA_ALPHA);
        Windows[Handle] = this;
        Size = (bounds.Width, bounds.Height);
    }

    public nint Handle { get; private set; }

    public (int Width, int Height) Size { get; }

    /// <summary>A left click at a point (client pixels).</summary>
    public event Action<PointI>? Clicked;

    /// <summary>Shows the window, fading in.</summary>
    public void Show()
    {
        SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_SHOWWINDOW | SWP_NOACTIVATE | SWP_NOMOVE | SWP_NOSIZE);
        _fade.Animate(255, 140, Environment.TickCount64);
        SetTimer(Handle, FadeTimer, 10, 0);
    }

    public void Invalidate()
    {
        if (Handle != 0) InvalidateRect(Handle, null, false);
    }

    public void Dispose()
    {
        _back?.Dispose();
        _back = null;
        if (Handle == 0) return;
        var h = Handle;
        Handle = 0;
        Windows.Remove(h);
        DestroyWindow(h);
    }

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        if (!Windows.TryGetValue(hwnd, out var w)) return DefWindowProcW(hwnd, msg, wParam, lParam);
        try
        {
            switch (msg)
            {
                case WM_PAINT:
                {
                    var hdc = BeginPaint(hwnd, out var ps);
                    var (width, height) = w.Size;
                    w._back ??= new DibSurface(width, height);
                    using (var p = new Painter(w._back.Hdc)) w._paint?.Invoke(p, width, height);
                    w._back.BlitTo(hdc, new RectI(0, 0, width, height), default);
                    EndPaint(hwnd, in ps);
                    return 0;
                }
                case WM_ERASEBKGND:
                    return 1;
                case WM_TIMER when wParam == (nint)FadeTimer:
                {
                    var now = Environment.TickCount64;
                    SetLayeredWindowAttributes(hwnd, 0, (byte)Math.Round(w._fade.Value(now)), LWA_ALPHA);
                    if (!w._fade.IsRunning(now)) KillTimer(hwnd, FadeTimer);
                    return 0;
                }
                case WM_LBUTTONUP:
                    w.Clicked?.Invoke(new PointI((short)(lParam & 0xFFFF), (short)((lParam >> 16) & 0xFFFF)));
                    return 0;
                case 0x0021: // WM_MOUSEACTIVATE: never take focus
                    return 3; // MA_NOACTIVATE
            }
        }
        catch (Exception e)
        {
            Log.Error("Simple window", e);
        }
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }
}
