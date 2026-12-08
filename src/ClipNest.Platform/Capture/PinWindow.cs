using System.Runtime.InteropServices;
using ClipNest.Core.Capture;
using ClipNest.Platform.Native;
using static ClipNest.Platform.Native.User32;

namespace ClipNest.Platform.Capture;

/// <summary>What a pin asks of the app.</summary>
public interface IPinHost
{
    void CopyImage(PinWindow pin);

    void CopyText(string text);

    void Save(PinWindow pin);

    void OpenLink(string url);

    /// <summary>The pin closed itself (Esc, double-click, menu). It is already destroyed.</summary>
    void Closed(PinWindow pin);

    /// <summary>Extra context-menu entries (id ≥ 1000), e.g. "Ask AI".</summary>
    IReadOnlyList<(int Id, string Text)> ExtraMenuItems(PinWindow pin);

    void ExtraMenuCommand(PinWindow pin, int id);

    string Text(string key);
}

/// <summary>
/// An image floating above everything (a "pin"). Drag to move, wheel to zoom (Alt: fine steps), Ctrl+wheel for
/// opacity, middle click to reset, 1–4 to rotate and flip, Esc or double-click to close, right-click for the menu.
/// When OCR results arrive (<see cref="SetText"/>) its text can be selected by dragging and copied with Ctrl+C.
/// </summary>
public sealed unsafe class PinWindow : IDisposable
{
    private const string ClassName = "ClipNest.Pin";
    private const uint Accent = CaptureTheme.AccentColor;
    private const int ResizeBorder = 6;
    private const int ThumbnailSide = 96;

    private static readonly Dictionary<nint, PinWindow> Windows = [];
    private static bool _registered;

    private readonly IPinHost _host;
    private DibSurface? _source;
    private DibSurface? _back;
    private double _zoom = 1;
    private double _opacity = 1;
    private bool _clickThrough;
    private bool _thumbnail;
    private double _zoomBeforeThumbnail = 1;
    private bool _transformed;
    private IReadOnlyList<OcrLine>? _lines;
    private OcrText.WordRef? _selA;
    private OcrText.WordRef? _selB;
    private bool _selecting;
    private bool _hovered;
    private bool _tracking;
    private bool _sizing;

    // Animations (one 10 ms timer drives them): fade in/out and smooth zoom.
    private const nuint AnimationTimer = 1;
    private const int FadeInMs = 150, FadeOutMs = 120, ZoomMs = 130;
    private readonly Tween _fade = new(0);
    private readonly Tween _zoomTween = new(1);
    private RectI _zoomFrom;
    private PointI _zoomAnchor;
    private bool _animating;
    private bool _closing;
    private PinImage? _alternate;
    private bool _swapped;
    private string? _status;

    public PinWindow(PinImage image, PointI screenPosition, IPinHost host)
    {
        _host = host;
        Original = image;
        Current = image;
        _source = Surface(image);
        var hInstance = Kernel32.GetModuleHandleW(null);
        if (!_registered)
        {
            fixed (char* name = ClassName)
            {
                var wc = new WNDCLASSEXW
                {
                    cbSize = (uint)sizeof(WNDCLASSEXW),
                    style = CS_DBLCLKS | CS_DROPSHADOW,
                    lpfnWndProc = &WndProc,
                    hInstance = hInstance,
                    lpszClassName = name,
                };
                if (RegisterClassExW(in wc) == 0)
                    throw new InvalidOperationException($"RegisterClassEx failed: {Marshal.GetLastPInvokeError()}");
            }
            _registered = true;
        }
        Handle = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_LAYERED, ClassName, "ClipNest Pin", WS_POPUP,
            screenPosition.X, screenPosition.Y, image.Width, image.Height, 0, 0, hInstance, 0);
        if (Handle == 0) throw new InvalidOperationException($"CreateWindowEx failed: {Marshal.GetLastPInvokeError()}");
        Windows[Handle] = this;
        ApplyOpacity();
    }

    public nint Handle { get; private set; }

    /// <summary>The image as it was pinned.</summary>
    public PinImage Original { get; }

    /// <summary>The image as shown (after rotating and flipping).</summary>
    public PinImage Current { get; private set; }

    public double Zoom => _zoom;

    public bool IsClosed => Handle == 0 || _closing;

    /// <summary>Text recognized in the image (null until OCR finishes).</summary>
    public IReadOnlyList<OcrLine>? Lines => _lines;

    /// <summary>A short note shown on the pin (e.g. "Translating…"); null hides it.</summary>
    public string? Status
    {
        get => _status;
        set
        {
            _status = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Shows <paramref name="image"/> (same size, e.g. a translation) and keeps the current one as the alternate the
    /// menu can switch back to. <paramref name="aiGenerated"/>: the image's text was written by a generative AI model
    /// (not machine translation), see <see cref="ShowsAiContent"/>.
    /// </summary>
    public void ShowAlternate(PinImage image, bool aiGenerated = false)
    {
        _alternate = Current;
        Replace(image);
        _swapped = true;
        AlternateIsAiGenerated = aiGenerated;
    }

    /// <summary>The translation this pin holds came from a generative AI model (false for machine translation or none).</summary>
    public bool AlternateIsAiGenerated { get; private set; }

    /// <summary>The pin currently shows AI-generated content (e.g. for a "report AI content" menu item).</summary>
    public bool ShowsAiContent => _swapped && AlternateIsAiGenerated;

    private void SwapAlternate()
    {
        if (_alternate is null) return;
        var other = _alternate;
        _alternate = Current;
        Replace(other);
        _swapped = !_swapped;
    }

    private void Replace(PinImage image)
    {
        Current = image;
        _source?.Dispose();
        _source = Surface(image);
        _selA = _selB = null;
        var r = ScreenRect;
        var (w, h) = WindowSize();
        SetWindowPos(Handle, 0, r.X, r.Y, w, h, SWP_NOZORDER | SWP_NOACTIVATE);
        Invalidate();
    }

    /// <summary>Decoded QR code text, if any.</summary>
    public string? QrText { get; private set; }

    public RectI ScreenRect
    {
        get
        {
            if (Handle == 0 || !GetWindowRect(Handle, out var r)) return default;
            return new RectI(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        }
    }

    public bool ClickThrough
    {
        get => _clickThrough;
        set
        {
            if (_clickThrough == value || Handle == 0) return;
            _clickThrough = value;
            var ex = GetWindowLongPtr(Handle, GWL_EXSTYLE);
            SetWindowLongPtr(Handle, GWL_EXSTYLE, value ? ex | WS_EX_TRANSPARENT : ex & ~WS_EX_TRANSPARENT);
            ApplyOpacity();
            Invalidate();
        }
    }

    public void Show(bool activate = false)
    {
        var size = WindowSize();
        var r = ScreenRect;
        _fade.Set(0);
        ApplyOpacity();
        SetWindowPos(Handle, HWND_TOPMOST, r.X, r.Y, size.Width, size.Height, SWP_SHOWWINDOW | (activate ? 0 : SWP_NOACTIVATE));
        if (activate) WindowStyler.BringToFront(Handle);
        _fade.Animate(1, FadeInMs, Environment.TickCount64);
        StartAnimation();
    }

    private void StartAnimation()
    {
        if (_animating || Handle == 0) return;
        _animating = true;
        SetTimer(Handle, AnimationTimer, 10, 0);
    }

    /// <summary>One animation frame: opacity, zoom, and the end of a closing fade.</summary>
    private void Animate()
    {
        var now = Environment.TickCount64;
        ApplyOpacity();
        if (_zoomTween.IsRunning(now) || _zoomTween.Value(now) != _zoom) ApplyZoomFrame(_zoomTween.Value(now));
        if (_closing && !_fade.IsRunning(now))
        {
            Destroy();
            return;
        }
        if (!_fade.IsRunning(now) && !_zoomTween.IsRunning(now) && Handle != 0)
        {
            KillTimer(Handle, AnimationTimer);
            _animating = false;
        }
    }

    private void ApplyZoomFrame(double zoom)
    {
        var from = _zoomFrom;
        _zoom = zoom;
        var (w, h) = WindowSize();
        var a = _zoomAnchor;
        var x = a.X - (int)Math.Round((a.X - from.X) * (double)w / Math.Max(1, from.Width));
        var y = a.Y - (int)Math.Round((a.Y - from.Y) * (double)h / Math.Max(1, from.Height));
        SetWindowPos(Handle, 0, x, y, w, h, SWP_NOZORDER | SWP_NOACTIVATE);
        Invalidate();
    }

    public void SetText(IReadOnlyList<OcrLine> lines)
    {
        _lines = lines;
        Invalidate();
    }

    public void SetQr(string? text)
    {
        QrText = text;
        Invalidate();
    }

    /// <summary>The selected text, or all recognized text when nothing is selected.</summary>
    public string? SelectedText => _lines is null || _lines.Count == 0 ? null
        : _selA is { } a && _selB is { } b ? OcrText.RangeText(_lines, a, b) : null;

    public string? AllText => _lines is null || _lines.Count == 0 ? null : OcrText.Join(_lines);

    /// <summary>Where the pin was when it closed (to restore it there).</summary>
    public RectI LastRect { get; private set; }

    /// <summary>Fades the pin out and destroys it. It counts as closed right away.</summary>
    public void Close()
    {
        if (Handle == 0 || _closing) return;
        LastRect = ScreenRect;
        _closing = true;
        _host.Closed(this);
        _fade.Animate(0, FadeOutMs, Environment.TickCount64);
        StartAnimation();
    }

    private void Destroy()
    {
        if (Handle != 0 && _animating) KillTimer(Handle, AnimationTimer);
        _animating = false;
        Dispose();
    }

    public void Dispose()
    {
        _source?.Dispose();
        _back?.Dispose();
        _source = _back = null;
        if (Handle != 0)
        {
            var h = Handle;
            Handle = 0;
            Windows.Remove(h);
            DestroyWindow(h);
        }
    }

    // ---------- state changes ----------

    private static DibSurface Surface(PinImage image)
    {
        var s = new DibSurface(image.Width, image.Height);
        s.CopyFrom(image.Bgra, image.Width, new RectI(0, 0, image.Width, image.Height), default);
        return s;
    }

    private (int Width, int Height) WindowSize() =>
        (Math.Max(8, (int)Math.Round(Current.Width * _zoom)), Math.Max(8, (int)Math.Round(Current.Height * _zoom)));

    private void ApplyOpacity()
    {
        if (Handle == 0) return;
        var alpha = (_clickThrough ? Math.Min(_opacity, 0.55) : _opacity) * Math.Clamp(_fade.Value(Environment.TickCount64), 0, 1);
        SetLayeredWindowAttributes(Handle, 0, (byte)Math.Round(alpha * 255), LWA_ALPHA);
    }

    private void Invalidate()
    {
        if (Handle != 0) InvalidateRect(Handle, null, false);
    }

    /// <summary>Zooms to <paramref name="zoom"/>, keeping the screen point <paramref name="anchor"/> where it is.</summary>
    /// <param name="animate">Glide there (wheel, reset); otherwise jump (restore, thumbnail, tests).</param>
    public void SetZoom(double zoom, PointI? anchor = null, bool animate = false)
    {
        zoom = Math.Clamp(zoom, 0.05, 10);
        if (animate && Handle != 0)
        {
            var now = Environment.TickCount64;
            _zoomFrom = ScreenRect;
            _zoomAnchor = anchor ?? _zoomFrom.Center;
            _zoomTween.Set(_zoom);
            _zoomTween.Animate(zoom, ZoomMs, now);
            StartAnimation();
            return;
        }
        _zoomTween.Set(zoom);
        var r = ScreenRect;
        var a = anchor ?? r.Center;
        var oldW = Math.Max(1, r.Width);
        var oldH = Math.Max(1, r.Height);
        _zoom = zoom;
        var (w, h) = WindowSize();
        var x = a.X - (int)Math.Round((a.X - r.X) * (double)w / oldW);
        var y = a.Y - (int)Math.Round((a.Y - r.Y) * (double)h / oldH);
        SetWindowPos(Handle, 0, x, y, w, h, SWP_NOZORDER | SWP_NOACTIVATE);
        Invalidate();
    }

    private void Transform(Func<byte[], int, int, byte[]> op, bool swapsSides)
    {
        var c = Current;
        var bgra = op(c.Bgra, c.Width, c.Height);
        Current = swapsSides ? new PinImage(bgra, c.Height, c.Width) : new PinImage(bgra, c.Width, c.Height);
        _source?.Dispose();
        _source = Surface(Current);
        _transformed = true;
        _selA = _selB = null;
        var center = ScreenRect.Center;
        var (w, h) = WindowSize();
        SetWindowPos(Handle, 0, center.X - w / 2, center.Y - h / 2, w, h, SWP_NOZORDER | SWP_NOACTIVATE);
        Invalidate();
    }

    private void ToggleThumbnail()
    {
        if (_thumbnail)
        {
            _thumbnail = false;
            SetZoom(_zoomBeforeThumbnail);
            return;
        }
        _zoomBeforeThumbnail = _zoom;
        _thumbnail = true;
        SetZoom(Math.Min(_zoom, (double)ThumbnailSide / Math.Max(Current.Width, Current.Height)));
    }

    private bool TextSelectable => _lines is { Count: > 0 } && !_transformed && !_thumbnail && !_swapped;

    private PointI ToImage(PointI client) => new((int)(client.X / _zoom), (int)(client.Y / _zoom));

    private OcrText.WordRef? WordAt(PointI client) =>
        TextSelectable ? OcrText.WordAt(_lines!, ToImage(client), 2) : null;

    // ---------- painting ----------

    private void Paint(nint hdc)
    {
        if (_source is null) return;
        var (w, h) = WindowSize();
        if (_back is null || _back.Width != w || _back.Height != h)
        {
            _back?.Dispose();
            _back = new DibSurface(w, h);
        }
        var src = new RectI(0, 0, Current.Width, Current.Height);
        _source.StretchTo(_back.Hdc, src, new RectI(0, 0, w, h), smooth: _zoom < 1);
        using (var p = new Painter(_back.Hdc))
        {
            if (TextSelectable && _selA is { } a && _selB is { } b)
            {
                foreach (var (_, word) in OcrText.Range(_lines!, a, b))
                {
                    var r = word.Box;
                    p.FillRect((float)(r.X * _zoom), (float)(r.Y * _zoom), (float)(r.Width * _zoom), (float)(r.Height * _zoom), 0x663399FF);
                }
            }
            if (_hovered && !_clickThrough) p.Rect(0.5f, 0.5f, w - 1, h - 1, Accent, 1);
            var chipText = _status ?? (_hovered && QrText is { } qr && !_thumbnail ? "QR  " + (qr.Length > 32 ? qr[..32] + "…" : qr) : null);
            if (chipText is not null)
            {
                var label = chipText;
                var (tw, th) = p.Measure(label, 12, family: Painter.FallbackFamily);
                var chip = new RectF(6, h - th - 14, tw + 14, th + 8);
                p.RoundRect(chip.X, chip.Y, chip.Width, chip.Height, 6, 0xE6202124);
                p.Text(label, chip.X + 7, chip.Y + 4, 12, 0xFFFFFFFF, family: Painter.FallbackFamily);
            }
        }
        _back.BlitTo(hdc, new RectI(0, 0, w, h), default);
    }

    // ---------- input ----------

    private void OnLeftDown(PointI p, bool doubleClick)
    {
        if (doubleClick)
        {
            if (_thumbnail) ToggleThumbnail();
            else Close();
            return;
        }
        if (WordAt(p) is { } word)
        {
            _selA = _selB = word;
            _selecting = true;
            SetCapture(Handle);
            Invalidate();
            return;
        }
        _selA = _selB = null;
        Invalidate();
        // Let Windows move the window (as if dragging a title bar).
        ReleaseCapture();
        SendMessageW(Handle, WM_NCLBUTTONDOWN, HTCAPTION, 0);
    }

    private void OnMouseMove(PointI p)
    {
        if (!_tracking)
        {
            var tme = new TRACKMOUSEEVENT { cbSize = (uint)sizeof(TRACKMOUSEEVENT), dwFlags = TME_LEAVE, hwndTrack = Handle };
            TrackMouseEvent(ref tme);
            _tracking = true;
        }
        if (!_hovered)
        {
            _hovered = true;
            Invalidate();
        }
        if (_selecting && WordAt(p) is { } word && word != _selB)
        {
            _selB = word;
            Invalidate();
        }
    }

    private void OnWheel(int delta)
    {
        var steps = delta / 120.0;
        if (OverlayWindow.Ctrl)
        {
            _opacity = Math.Clamp(_opacity + 0.05 * steps, 0.1, 1);
            ApplyOpacity();
            return;
        }
        var step = OverlayWindow.Alt ? 0.01 : 0.1;
        _thumbnail = false;
        // Steps add up from where the zoom is heading, so fast wheel turns are not lost mid-animation.
        var target = _zoomTween.Target;
        SetZoom(Math.Round((target + step * steps) / step) * step, OverlayWindow.CursorPosition(), animate: true);
    }

    private void OnKey(int vk)
    {
        var ctrl = OverlayWindow.Ctrl;
        switch (vk)
        {
            case 0x1B or 0x2E: // Esc, Delete
                Close();
                break;
            case 0x31 when !ctrl: // 1
                Transform(ImageOps.RotateCounterClockwise, true);
                break;
            case 0x32 when !ctrl: // 2
                Transform(ImageOps.RotateClockwise, true);
                break;
            case 0x33 when !ctrl: // 3
                Transform(ImageOps.FlipHorizontal, false);
                break;
            case 0x34 when !ctrl: // 4
                Transform(ImageOps.FlipVertical, false);
                break;
            case 0x43 when ctrl: // Ctrl+C
                if (SelectedText is { Length: > 0 } text) _host.CopyText(text);
                else _host.CopyImage(this);
                break;
            case 0x41 when ctrl: // Ctrl+A
                if (TextSelectable)
                {
                    _selA = new OcrText.WordRef(0, 0);
                    _selB = new OcrText.WordRef(_lines!.Count - 1, _lines[^1].Words.Count - 1);
                    Invalidate();
                }
                break;
            case 0x53 when ctrl: // Ctrl+S
                _host.Save(this);
                break;
        }
    }

    private void ShowMenu()
    {
        var menu = CreatePopupMenu();
        string T(string key) => _host.Text(key);
        void Add(int id, string text, bool enabled = true, bool check = false) =>
            AppendMenuW(menu, MF_STRING | (enabled ? 0 : MF_GRAYED) | (check ? MF_CHECKED : 0), id, text);

        Add(1, T("Pin_Copy") + "\tCtrl+C");
        var hasText = _lines is { Count: > 0 };
        Add(2, _lines is null ? T("Pin_ReadingText") : hasText ? T("Pin_CopyText") : T("Pin_NoText"), hasText);
        Add(3, T("Pin_Save") + "\tCtrl+S");
        if (QrText is not null) Add(11, T("Pin_OpenQr"));
        if (_alternate is not null) Add(13, _swapped ? T("Pin_ShowOriginal") : T("Pin_ShowTranslation"));
        var extras = _host.ExtraMenuItems(this);
        if (extras.Count > 0)
        {
            AppendMenuW(menu, MF_SEPARATOR, 0, null);
            foreach (var (id, text) in extras) Add(id, text);
        }
        AppendMenuW(menu, MF_SEPARATOR, 0, null);
        Add(4, T("Pin_Zoom100"), Math.Abs(_zoom - 1) > 0.001);
        Add(5, T("Pin_RotateLeft") + "\t1");
        Add(6, T("Pin_RotateRight") + "\t2");
        Add(7, T("Pin_FlipH") + "\t3");
        Add(8, T("Pin_FlipV") + "\t4");
        Add(9, T("Pin_Thumbnail"), check: _thumbnail);
        Add(10, T("Pin_ClickThrough"), check: _clickThrough);
        AppendMenuW(menu, MF_SEPARATOR, 0, null);
        Add(12, T("Pin_Close") + "\tEsc");

        var pos = OverlayWindow.CursorPosition();
        SetForegroundWindow(Handle);
        var cmd = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON, pos.X, pos.Y, Handle, 0);
        DestroyMenu(menu);
        switch (cmd)
        {
            case 1: _host.CopyImage(this); break;
            case 2: if ((SelectedText ?? AllText) is { } t) _host.CopyText(t); break;
            case 3: _host.Save(this); break;
            case 4: _thumbnail = false; SetZoom(1, animate: true); break;
            case 5: Transform(ImageOps.RotateCounterClockwise, true); break;
            case 6: Transform(ImageOps.RotateClockwise, true); break;
            case 7: Transform(ImageOps.FlipHorizontal, false); break;
            case 8: Transform(ImageOps.FlipVertical, false); break;
            case 9: ToggleThumbnail(); break;
            case 10: ClickThrough = !_clickThrough; break;
            case 11: if (QrText is { } qr) _host.OpenLink(qr); break;
            case 12: Close(); break;
            case 13: SwapAlternate(); break;
            case >= 1000: _host.ExtraMenuCommand(this, cmd); break;
        }
    }

    /// <summary>HT* code for a screen point on the border (0 = inside: normal handling).</summary>
    private nint HitTestEdges(PointI screen)
    {
        if (_clickThrough) return 0;
        var r = ScreenRect;
        // The grab band follows the display scaling (8 px at 100%, 14 px at 175%).
        var border = Math.Max(ResizeBorder, (int)Math.Round(8 * GetDpiForWindow(Handle) / 96.0));
        if (r.Width < 4 * border || r.Height < 4 * border || !r.Contains(screen)) return 0;
        bool left = screen.X < r.X + border, right = screen.X >= r.Right - border;
        bool top = screen.Y < r.Y + border, bottom = screen.Y >= r.Bottom - border;
        return (top, bottom, left, right) switch
        {
            (true, _, true, _) => 13,  // HTTOPLEFT
            (true, _, _, true) => 14,  // HTTOPRIGHT
            (_, true, true, _) => 16,  // HTBOTTOMLEFT
            (_, true, _, true) => 17,  // HTBOTTOMRIGHT
            (true, _, _, _) => 12,     // HTTOP
            (_, true, _, _) => 15,     // HTBOTTOM
            (_, _, true, _) => 10,     // HTLEFT
            (_, _, _, true) => 11,     // HTRIGHT
            _ => 0,
        };
    }

    /// <summary>Adjusts the rectangle being dragged (WM_SIZING) so the pin keeps the image's proportions.</summary>
    private void KeepAspect(int edge, RECT* r)
    {
        if (Current.Width <= 0 || Current.Height <= 0) return;
        var aspect = (double)Current.Width / Current.Height;
        int w = Math.Max(16, r->Right - r->Left), h = Math.Max(16, r->Bottom - r->Top);
        if (edge is 3 or 6) w = (int)Math.Round(h * aspect); // top / bottom edge: height leads
        else h = (int)Math.Round(w / aspect);
        if (edge is 1 or 4 or 7) r->Left = r->Right - w; else r->Right = r->Left + w; // left edges move the left side
        if (edge is 3 or 4 or 5) r->Top = r->Bottom - h; else r->Bottom = r->Top + h;  // top edges move the top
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
                    w.Paint(hdc);
                    EndPaint(hwnd, in ps);
                    return 0;
                }
                case WM_ERASEBKGND:
                    return 1;
                case WM_TIMER when wParam == (nint)AnimationTimer:
                    w.Animate();
                    return 0;
                case 0x0084: // WM_NCHITTEST: the edges resize the pin
                {
                    var hit = w.HitTestEdges(Point(lParam));
                    if (hit != 0) return hit;
                    break;
                }
                case 0x0214: // WM_SIZING: keep the image's aspect ratio
                    w._sizing = true;
                    w.KeepAspect((int)wParam, (RECT*)lParam);
                    return 1;
                case 0x0005: // WM_SIZE
                    if (w._sizing && w.Current.Width > 0)
                    {
                        w._zoom = Math.Clamp((lParam & 0xFFFF) / (double)w.Current.Width, 0.05, 10);
                        w._zoomTween.Set(w._zoom); // the wheel continues from the dragged size
                        w._thumbnail = false;
                        w.Invalidate();
                    }
                    return 0;
                case 0x0232: // WM_EXITSIZEMOVE
                    w._sizing = false;
                    return 0;
                case WM_LBUTTONDOWN:
                    w.OnLeftDown(Point(lParam), false);
                    return 0;
                case WM_LBUTTONDBLCLK:
                    w.OnLeftDown(Point(lParam), true);
                    return 0;
                case WM_LBUTTONUP:
                    if (w._selecting)
                    {
                        w._selecting = false;
                        ReleaseCapture();
                    }
                    return 0;
                case WM_MOUSEMOVE:
                    w.OnMouseMove(Point(lParam));
                    return 0;
                case WM_MOUSELEAVE:
                    w._tracking = false;
                    w._hovered = false;
                    w.Invalidate();
                    return 0;
                case WM_MBUTTONUP:
                    w._opacity = 1;
                    w.ApplyOpacity();
                    w._thumbnail = false;
                    w.SetZoom(1, animate: true);
                    return 0;
                case WM_MOUSEWHEEL:
                    w.OnWheel((short)((wParam >> 16) & 0xFFFF));
                    return 0;
                case WM_RBUTTONUP:
                    w.ShowMenu();
                    return 0;
                case WM_KEYDOWN:
                    w.OnKey((int)wParam);
                    return 0;
                case WM_SETCURSOR:
                {
                    if ((lParam & 0xFFFF) != 1) break;
                    var screen = OverlayWindow.CursorPosition();
                    var r = w.ScreenRect;
                    var overText = w.WordAt(new PointI(screen.X - r.X, screen.Y - r.Y)) is not null;
                    SetCursor(LoadCursorW(0, overText ? IDC_IBEAM : 32646 /* IDC_SIZEALL */));
                    return 1;
                }
            }
        }
        catch (Exception e)
        {
            Log.Error("Pin window", e);
        }
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }
}
