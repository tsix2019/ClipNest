using System.Runtime.InteropServices;
using ClipNest.Core.Capture;
using ClipNest.Platform.Native;
using static ClipNest.Platform.Native.User32;

namespace ClipNest.Platform.Capture;

public enum MouseButton
{
    Left,
    Right,
    Middle,
}

/// <summary>Receives the overlay window's input and paint requests (client coordinates, physical pixels).</summary>
public interface IOverlayInput
{
    void OnPaint(nint hdc, RectI dirty);

    void OnMouseDown(PointI p, MouseButton button, bool doubleClick);

    void OnMouseMove(PointI p);

    void OnMouseUp(PointI p, MouseButton button);

    void OnWheel(PointI p, int delta);

    void OnKeyDown(int vk, bool repeat);

    void OnChar(char c);

    /// <summary>Returns the IDC_* cursor to show at <paramref name="p"/>.</summary>
    int CursorAt(PointI p);

    /// <summary>The window lost mouse capture or was deactivated: cancel any drag.</summary>
    void OnCaptureLost();
}

/// <summary>
/// A borderless topmost popup covering <c>bounds</c> (the virtual desktop), painted entirely by its
/// <see cref="IOverlayInput"/>. Lives on the creating thread, which must pump messages (the UI thread).
/// </summary>
public sealed unsafe class OverlayWindow : IDisposable
{
    private const string ClassName = "ClipNest.CaptureOverlay";
    private static readonly Dictionary<nint, OverlayWindow> Windows = [];
    private static bool _registered;

    private const nuint FadeTimer = 1;
    private const int FadeMs = 110;

    private readonly IOverlayInput _input;
    private readonly RectI _bounds;
    private readonly Tween _alpha = new(0);
    private nint _previousForeground;
    private bool _textInput;
    private PointI _imeCaret;
    private int _imeLineHeight;

    public OverlayWindow(RectI bounds, IOverlayInput input)
    {
        _bounds = bounds;
        _input = input;
        var hInstance = Kernel32.GetModuleHandleW(null);
        if (!_registered)
        {
            fixed (char* name = ClassName)
            {
                var wc = new WNDCLASSEXW
                {
                    cbSize = (uint)sizeof(WNDCLASSEXW),
                    style = CS_DBLCLKS,
                    lpfnWndProc = &WndProc,
                    hInstance = hInstance,
                    lpszClassName = name,
                };
                if (RegisterClassExW(in wc) == 0)
                    throw new InvalidOperationException($"RegisterClassEx failed: {Marshal.GetLastPInvokeError()}");
            }
            _registered = true;
        }
        Handle = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_LAYERED, ClassName, "ClipNest Capture", WS_POPUP,
            bounds.X, bounds.Y, bounds.Width, bounds.Height, 0, 0, hInstance, 0);
        if (Handle == 0) throw new InvalidOperationException($"CreateWindowEx failed: {Marshal.GetLastPInvokeError()}");
        Windows[Handle] = this;
    }

    public nint Handle { get; private set; }

    public void Show()
    {
        _previousForeground = GetForegroundWindow();
        // Fade in: the frozen frame looks like the live screen, so this reads as the screen dimming smoothly.
        SetLayeredWindowAttributes(Handle, 0, 0, LWA_ALPHA);
        _alpha.Set(0);
        _alpha.Animate(255, FadeMs, Environment.TickCount64);
        SetTimer(Handle, FadeTimer, 10, 0);
        SetWindowPos(Handle, HWND_TOPMOST, _bounds.X, _bounds.Y, _bounds.Width, _bounds.Height, SWP_SHOWWINDOW);
        UpdateWindow(Handle);
        WindowStyler.BringToFront(Handle);
        SetFocus(Handle);
    }

    public void Invalidate(RectI r)
    {
        if (Handle == 0 || r.IsEmpty) return;
        var rect = new RECT { Left = r.X, Top = r.Y, Right = r.Right, Bottom = r.Bottom };
        InvalidateRect(Handle, &rect, false);
    }

    public void InvalidateAll()
    {
        if (Handle != 0) InvalidateRect(Handle, null, false);
    }

    public void CaptureMouse(bool on)
    {
        if (on) SetCapture(Handle);
        else ReleaseCapture();
    }

    /// <summary>
    /// Text is being typed at <paramref name="caret"/> (client coordinates): the keyboard moves to
    /// <see cref="ImeInputWindow"/> so input methods work, with the IME shown at the caret.
    /// </summary>
    public void SetImePosition(PointI caret, int lineHeight)
    {
        if (Handle == 0) return;
        _textInput = true;
        _imeCaret = caret;
        _imeLineHeight = lineHeight;
        // Not in the middle of a click or drag: taking the keyboard then would end the overlay's mouse capture.
        // The button-up handler does it instead.
        PlaceIme(activate: !MouseButtonDown());
    }

    /// <summary>Text editing ended: the overlay takes the keyboard back.</summary>
    public void EndTextInput()
    {
        if (!_textInput) return;
        _textInput = false;
        ImeInputWindow.Shared.Stop();
        if (Handle != 0 && GetForegroundWindow() == ImeInputWindow.Shared.Handle) TakeFocus();
    }

    private void PlaceIme(bool activate)
    {
        var screen = new PointI(_bounds.X + _imeCaret.X, _bounds.Y + _imeCaret.Y);
        ImeInputWindow.Shared.Place(Handle, screen, _imeLineHeight, activate);
    }

    private static bool MouseButtonDown() => (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0;

    /// <summary>
    /// Takes the keyboard back when clicked: if something else became the foreground window meanwhile, typed text, Esc
    /// and Enter would go there instead of the overlay.
    /// </summary>
    private void TakeFocus()
    {
        if (GetForegroundWindow() == Handle) return;
        WindowStyler.BringToFront(Handle);
        SetFocus(Handle);
    }

    // Async state: while text is typed the keys go to ImeInputWindow's thread, so this thread's key state is stale.
    public static bool IsKeyDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    public static bool Ctrl => IsKeyDown(0x11);

    public static bool Shift => IsKeyDown(0x10);

    public static bool Alt => IsKeyDown(0x12);

    /// <summary>Moves the mouse pointer by (dx, dy) pixels (arrow keys before a selection exists).</summary>
    public static void NudgeCursor(int dx, int dy)
    {
        if (GetCursorPos(out var p)) SetCursorPos(p.X + dx, p.Y + dy);
    }

    public static void MoveCursorTo(PointI p) => SetCursorPos(p.X, p.Y);

    public static PointI CursorPosition() => GetCursorPos(out var p) ? new PointI(p.X, p.Y) : default;

    public void ShowError(string text) => MessageBoxW(Handle, text, "ClipNest", 0x10 /* MB_ICONERROR */);

    public void Dispose()
    {
        if (Handle == 0) return;
        var h = Handle;
        Handle = 0;
        Windows.Remove(h);
        var typing = _textInput && GetForegroundWindow() == ImeInputWindow.Shared.Handle;
        if (_textInput)
        {
            _textInput = false;
            ImeInputWindow.Shared.Stop();
        }
        // Give the keyboard back to the app that had it before the screenshot (otherwise Windows may pick the
        // taskbar, and typing right after a screenshot goes nowhere). We are foreground, so this is allowed.
        var previous = _previousForeground;
        if (previous != 0 && previous != h && IsWindow(previous) && (typing || GetForegroundWindow() == h)) SetForegroundWindow(previous);
        DestroyWindow(h);
    }

    private static PointI Point(nint lParam) => new((short)(lParam & 0xFFFF), (short)((lParam >> 16) & 0xFFFF));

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
                    var r = ps.rcPaint;
                    w._input.OnPaint(hdc, new RectI(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top));
                    EndPaint(hwnd, in ps);
                    return 0;
                }
                case WM_ERASEBKGND:
                    return 1;
                case WM_TIMER when wParam == (nint)FadeTimer:
                {
                    var now = Environment.TickCount64;
                    SetLayeredWindowAttributes(hwnd, 0, (byte)Math.Round(w._alpha.Value(now)), LWA_ALPHA);
                    if (!w._alpha.IsRunning(now)) KillTimer(hwnd, FadeTimer);
                    return 0;
                }
                case WM_LBUTTONDOWN:
                    w.TakeFocus();
                    w._input.OnMouseDown(Point(lParam), MouseButton.Left, false);
                    return 0;
                case WM_LBUTTONDBLCLK:
                    w._input.OnMouseDown(Point(lParam), MouseButton.Left, true);
                    return 0;
                case WM_RBUTTONDOWN:
                    w.TakeFocus();
                    w._input.OnMouseDown(Point(lParam), MouseButton.Right, false);
                    return 0;
                case WM_MBUTTONDOWN:
                    w._input.OnMouseDown(Point(lParam), MouseButton.Middle, false);
                    return 0;
                case WM_MOUSEMOVE:
                    w._input.OnMouseMove(Point(lParam));
                    return 0;
                case WM_LBUTTONUP:
                    w._input.OnMouseUp(Point(lParam), MouseButton.Left);
                    if (w._textInput && w.Handle != 0) w.PlaceIme(activate: true);
                    return 0;
                case WM_RBUTTONUP:
                    w._input.OnMouseUp(Point(lParam), MouseButton.Right);
                    if (w._textInput && w.Handle != 0) w.PlaceIme(activate: true);
                    return 0;
                case ImeInputWindow.WM_TEXT_CHAR:
                    w._input.OnChar((char)wParam);
                    return 0;
                case ImeInputWindow.WM_TEXT_KEY:
                    w._input.OnKeyDown((int)wParam, lParam != 0);
                    return 0;
                case WM_MOUSEWHEEL:
                {
                    // Wheel coordinates are screen coordinates.
                    var screen = Point(lParam);
                    w._input.OnWheel(new PointI(screen.X - w._bounds.X, screen.Y - w._bounds.Y), (short)((wParam >> 16) & 0xFFFF));
                    return 0;
                }
                case WM_KEYDOWN or WM_SYSKEYDOWN:
                    w._input.OnKeyDown((int)wParam, (lParam & (1 << 30)) != 0);
                    return 0;
                case WM_CHAR:
                    w._input.OnChar((char)wParam);
                    return 0;
                case WM_SETCURSOR:
                {
                    if ((lParam & 0xFFFF) != 1 /* HTCLIENT */) break;
                    var p = CursorPosition();
                    var id = w._input.CursorAt(new PointI(p.X - w._bounds.X, p.Y - w._bounds.Y));
                    SetCursor(LoadCursorW(0, id));
                    return 1;
                }
                case WM_CAPTURECHANGED:
                    w._input.OnCaptureLost();
                    return 0;
                case WM_IME_STARTCOMPOSITION:
                    break; // the session already placed the IME window; let Windows show it
            }
        }
        catch (Exception e)
        {
            Log.Error("Capture overlay", e);
        }
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }
}
