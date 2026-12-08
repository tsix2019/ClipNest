using ClipNest.Core.Capture;

namespace ClipNest.Platform.Capture;

/// <summary>A finished screenshot: BGRA pixels plus where it was on the screen (virtual desktop pixels).</summary>
public sealed record CaptureImage(byte[] Bgra, int Width, int Height, RectI ScreenRect);

public enum CaptureAction
{
    Copy,
    Save,
    QuickSave,
    Pin,
    Ask,
    Translate,
    Scroll,
    Record,
}

/// <summary>What happens to a screenshot (clipboard, file, history, pin). Implemented by the app.</summary>
public interface ICaptureOutput
{
    /// <summary>
    /// Delivers the image. For <see cref="CaptureAction.Save"/> the overlay is still open (<paramref name="owner"/> owns
    /// the save dialog); return false to keep it open (dialog cancelled, save failed).
    /// </summary>
    bool Deliver(CaptureAction action, CaptureImage image, OverlayWindow? owner);

    /// <summary>The C key: a picked color as text.</summary>
    void CopyText(string text);

    /// <summary>The overlay closed (done or cancelled); buffers are already released.</summary>
    void Closed();
}

public sealed record CaptureOptions
{
    public bool ShowMagnifier { get; init; } = true;

    public bool PinEnabled { get; init; }

    /// <summary>Watermark text; null or empty = no watermark (the toolbar button is off).</summary>
    public string? WatermarkText { get; init; }

    /// <summary>Repeat the watermark over the image instead of one corner mark.</summary>
    public bool WatermarkTiled { get; init; }

    /// <summary>The watermark starts switched on (setting "always"); otherwise the toolbar button turns it on.</summary>
    public bool WatermarkOn { get; init; }

    /// <summary>Toolbar and label colors (light or dark, following the app).</summary>
    public CaptureTheme Theme { get; init; } = CaptureTheme.Dark;

    /// <summary>"Ask AI" is available (an AI service is configured).</summary>
    public bool AiEnabled { get; init; }

    /// <summary>"Translate" is available (the selected translation engine is configured: the AI service or a translation service).</summary>
    public bool TranslateEnabled { get; init; }

    /// <summary>OCR with word positions (auto-redact); null hides the button.</summary>
    public Func<byte[], int, int, Task<IReadOnlyList<OcrLine>>>? Recognize { get; init; }

    /// <summary>Credential check for auto-redact (keys, tokens).</summary>
    public Func<string, bool>? LooksSecret { get; init; }

    /// <summary>Localized text by key.</summary>
    public Func<string, string> Text { get; init; } = key => key;
}

/// <summary>
/// One screenshot from the frozen screen to the output: hover detection, selection, annotation, magnifier, toolbar.
/// All coordinates are client pixels of the overlay (virtual desktop minus its origin). Works without a window too
/// (tests render it with <see cref="Render"/>).
/// </summary>
public sealed class CaptureSession : IOverlayInput, IDisposable
{
    private enum Mode
    {
        Hover,
        Selecting,
        Selected,
        Adjusting,
        Drawing,
        MovingShape,
    }

    private uint Accent => _options.Theme.Accent;
    private const int DimKeep = 150; // of 256

    private readonly Frame _frame;
    private readonly WindowDetector? _windows;
    private readonly List<(RectI Bounds, double Scale)> _monitors;
    private readonly ICaptureOutput _output;
    private readonly CaptureOptions _options;
    private readonly RegionHistory _history;
    private readonly RectI _client;
    private readonly OverlayToolbar _toolbar = new();
    private readonly Dictionary<ShapeKind, int> _sizes = [];

    private DibSurface? _effected; // frame + mosaic/blur
    private DibSurface? _dimmed;
    private DibSurface? _back;

    private Mode _mode = Mode.Hover;
    private RectI _sel;
    private RectI _hover;
    private int _level;
    private PointI _mouse;
    private PointI _down;
    private RectI _selAtDown;
    private Handle _handle;
    private ShapeGrip _grip;
    private bool _draftMoving;
    private bool _watermarkOn;
    private ShapeKind? _tool;
    private Shape? _draft;
    private Shape? _selected;
    private Shape? _moveOriginal;
    private Shape? _movePreview;
    private Shape? _textDraft;
    private Shape? _textOriginal;
    private uint _color = OverlayToolbar.Palette[0];
    private ColorFormat _colorFormat;
    private ToolbarItem? _hoverItem;
    private RectI _lastBrightArea;
    private RectI _lastMagnifier;
    private RectI _lastToolbar;
    private RectI _lastEffectArea;
    private bool _closed;
    private bool _redacting;

    public CaptureSession(Frame frame, WindowDetector? windows, IReadOnlyList<MonitorInfo> monitors, ICaptureOutput output,
        CaptureOptions options, RegionHistory history)
    {
        _frame = frame;
        _windows = windows;
        _output = output;
        _options = options;
        _history = history;
        _client = new RectI(0, 0, frame.Width, frame.Height);
        _monitors = monitors.Select(m => (m.Bounds.Offset(-frame.Bounds.X, -frame.Bounds.Y), m.Scale)).ToList();
        if (_monitors.Count == 0) _monitors.Add((_client, 1.0));

        _effected = new DibSurface(frame.Width, frame.Height);
        _effected.CopyFrom(frame.Bgra, frame.Width, _client, default);
        _dimmed = new DibSurface(frame.Width, frame.Height);
        PixelEffects.Dim(frame.Bgra, _dimmed.Pixels, DimKeep);
        _back = new DibSurface(frame.Width, frame.Height);
        Document.Changed += RecomputeEffects;

        _mouse = OverlayWindow.CursorPosition().Offset(-frame.Bounds.X, -frame.Bounds.Y);
        _watermarkOn = options.WatermarkOn && !string.IsNullOrWhiteSpace(options.WatermarkText);
        UpdateHover();
    }

    public AnnotationDocument Document { get; } = new();

    public OverlayWindow? Window { get; private set; }

    public RectI Selection => _sel;

    public bool IsClosed => _closed;

    public ShapeKind? Tool
    {
        get => _tool;
        set
        {
            CommitText();
            _tool = value;
            _selected = null;
            Refresh();
        }
    }

    private bool HasSelection => !_sel.IsEmpty && _mode is not Mode.Hover;

    private bool ToolbarVisible => HasSelection && _mode is Mode.Selected or Mode.Drawing or Mode.MovingShape;

    /// <summary>Creates the overlay window and shows it.</summary>
    public void Show()
    {
        Window = new OverlayWindow(_frame.Bounds, this);
        Window.Show();
    }

    /// <summary>Selects a region (client coordinates), as if dragged.</summary>
    public void Select(RectI region)
    {
        _sel = SelectionMath.Clamp(region, _client);
        _mode = Mode.Selected;
        RecomputeEffects();
        Refresh();
    }

    // ---------- helpers ----------

    private (RectI Bounds, double Scale) MonitorAt(PointI p)
    {
        foreach (var m in _monitors)
        {
            if (m.Bounds.Contains(p)) return m;
        }
        return _monitors.MinBy(m => PointI.Distance(m.Bounds.Center, p));
    }

    private double UiScale => MonitorAt(HasSelection ? _sel.Center : _mouse).Scale;

    private int S(double v) => (int)Math.Round(v * UiScale);

    private RectI ToClient(RectI screen) => screen.Offset(-_frame.Bounds.X, -_frame.Bounds.Y);

    private RectI ToScreen(RectI client) => client.Offset(_frame.Bounds.X, _frame.Bounds.Y);

    private PointI ToScreen(PointI p) => p.Offset(_frame.Bounds.X, _frame.Bounds.Y);

    private int SizeFor(ShapeKind kind) => _sizes.TryGetValue(kind, out var v) ? v : ShapeEditing.DefaultSize(kind);

    /// <summary>The size shown in the style bar: the selected shape's, the text being typed, or the tool's.</summary>
    private int CurrentSize(ShapeKind kind) =>
        _selected is not null ? ShapeEditing.SizeOf(_selected)
        : kind == ShapeKind.Text && _textDraft is not null ? _textDraft.Style.FontSize
        : SizeFor(kind);

    private ShapeStyle StyleFor(ShapeKind kind)
    {
        var size = SizeFor(kind);
        return kind switch
        {
            ShapeKind.Text or ShapeKind.Step => new ShapeStyle(_color, 2, size),
            _ => new ShapeStyle(_color, size, 0),
        };
    }

    /// <summary>The shapes as currently shown: a shape being moved or edited is replaced by its preview.</summary>
    private IEnumerable<Shape> DrawList()
    {
        foreach (var s in Document.Shapes)
        {
            if (ReferenceEquals(s, _textOriginal)) continue;
            yield return ReferenceEquals(s, _moveOriginal) && _movePreview is not null ? _movePreview : s;
        }
        if (_draft is not null) yield return _draft;
        if (_textDraft is not null) yield return _textDraft;
    }

    private void UpdateHover()
    {
        var monitor = MonitorAt(_mouse).Bounds;
        if (_level < 0 || _windows is null)
        {
            _hover = monitor;
            return;
        }
        var w = _windows.At(ToScreen(_mouse), _level);
        _hover = w is null ? monitor : ToClient(w.Rect).Intersect(_client);
        if (_hover.IsEmpty) _hover = monitor;
    }

    /// <summary>Re-applies mosaic and blur inside the selection, restoring pixels they no longer cover.</summary>
    private void RecomputeEffects()
    {
        if (_effected is null) return;
        var area = default(RectI);
        var effects = DrawList().Where(s => s.IsPixelEffect).ToList();
        foreach (var s in effects) area = area.Union(s.Bounds.Intersect(_sel));
        var restore = area.Union(_lastEffectArea).Intersect(_client);
        if (!restore.IsEmpty) _effected.CopyFrom(_frame.Bgra, _frame.Width, restore, new PointI(restore.X, restore.Y));
        foreach (var s in effects)
        {
            var a = s.Bounds.Intersect(_sel);
            if (a.IsEmpty) continue;
            if (s.Kind == ShapeKind.Mosaic) PixelEffects.Mosaic(_effected.Pixels, _frame.Width, _frame.Height, a, s.Style.Width);
            else PixelEffects.Blur(_effected.Pixels, _frame.Width, _frame.Height, a, s.Style.Width);
        }
        _lastEffectArea = area;
        Window?.Invalidate(restore);
    }

    // ---------- painting ----------

    private RectI MagnifierBounds()
    {
        if (!_options.ShowMagnifier || _textDraft is not null || _mode is not (Mode.Hover or Mode.Selecting or Mode.Adjusting)) return default;
        int cells = 15, zoom = Math.Max(4, S(8));
        int box = cells * zoom, info = S(52);
        var monitor = MonitorAt(_mouse).Bounds;
        int x = _mouse.X + S(24), y = _mouse.Y + S(24);
        if (x + box > monitor.Right) x = _mouse.X - S(24) - box;
        if (y + box + info > monitor.Bottom) y = _mouse.Y - S(24) - box - info;
        return new RectI(x, y, box, box + info);
    }

    /// <summary>Lays out the toolbar for the current selection and returns everything it may draw on.</summary>
    private RectI LayoutToolbar()
    {
        if (!ToolbarVisible) return default;
        var styleKind = _selected?.Kind ?? _tool;
        _toolbar.Layout(_sel, MonitorAt(_sel.Center).Bounds, UiScale, styleKind);
        return _toolbar.DrawBounds.Intersect(_client);
    }

    /// <summary>
    /// Repaints what changed. <paramref name="content"/> = the selection, its shapes or the toolbar state changed;
    /// false = only the mouse moved (just the magnifier, and the highlight if it moved to another window).
    /// </summary>
    private void Refresh(bool content = true)
    {
        if (Window is null || _closed) return;
        var brightArea = (_mode == Mode.Hover ? _hover : _sel).Inflate(S(44)).Intersect(_client);
        var toolbar = LayoutToolbar();
        var magnifier = MagnifierBounds().Inflate(2).Intersect(_client);
        var dirty = magnifier.Union(_lastMagnifier);
        if (content || brightArea != _lastBrightArea) dirty = dirty.Union(brightArea).Union(_lastBrightArea);
        if (content || toolbar != _lastToolbar) dirty = dirty.Union(toolbar).Union(_lastToolbar);
        Window.Invalidate(dirty);
        _lastBrightArea = brightArea;
        _lastMagnifier = magnifier;
        _lastToolbar = toolbar;
    }

    public void OnPaint(nint hdc, RectI dirty)
    {
        if (_back is null) return;
        var d = dirty.Intersect(_client);
        if (d.IsEmpty) return;
        Compose(d);
        _back.BlitTo(hdc, d, new PointI(d.X, d.Y));
    }

    /// <summary>Renders the whole overlay and returns its pixels (tests and snapshots).</summary>
    public byte[] Render()
    {
        LayoutToolbar();
        Compose(_client);
        return _back!.ToArray();
    }

    private void Compose(RectI d)
    {
        if (_back is null || _dimmed is null || _effected is null) return;
        var hdc = _back.Hdc;
        _dimmed.BlitTo(hdc, d, new PointI(d.X, d.Y));
        var bright = (_mode == Mode.Hover ? _hover : _sel).Intersect(d);
        if (!bright.IsEmpty) _effected.BlitTo(hdc, bright, new PointI(bright.X, bright.Y));

        using var p = new Painter(hdc);
        p.Clip(d);
        if (_mode == Mode.Hover)
        {
            if (!_hover.IsEmpty) p.Rect(_hover.X + 1, _hover.Y + 1, _hover.Width - 2, _hover.Height - 2, Accent, S(2));
        }
        else if (!_sel.IsEmpty)
        {
            var clip = _sel.Intersect(d);
            if (!clip.IsEmpty)
            {
                p.Clip(clip);
                foreach (var s in DrawList())
                {
                    if (!s.IsPixelEffect) AnnotationRenderer.Draw(p, s, 0, 0);
                    else if (ReferenceEquals(s, _draft)) p.Rect(s.Bounds.X, s.Bounds.Y, s.Bounds.Width - 1, s.Bounds.Height - 1, 0xC0FFFFFF, 1, dashed: true);
                }
                if (_watermarkOn) Watermark.Draw(p, _sel, _options.WatermarkText!, _options.WatermarkTiled, UiScale);
                if (_selected is not null) DrawShapeSelection(p, ReferenceEquals(_selected, _moveOriginal) && _movePreview is not null ? _movePreview : _selected);
                if (_textDraft is not null) DrawCaret(p, _textDraft);
                p.Clip(d);
            }
            p.Rect(_sel.X - 0.5f, _sel.Y - 0.5f, _sel.Width, _sel.Height, Accent, 1);
            if (_tool is null && _mode is Mode.Selected or Mode.Adjusting or Mode.Selecting) DrawHandles(p);
            DrawSizeLabel(p);
        }

        if (ToolbarVisible)
        {
            var styleKind = _selected?.Kind ?? _tool;
            var size = styleKind is { } k ? CurrentSize(k) : 0;
            var color = _selected?.Style.Color ?? _color;
            _toolbar.Draw(p, _options.Theme, _tool, IsEnabled, c => c == ToolbarCommand.Watermark && _watermarkOn, _hoverItem, styleKind, size, color, _options.Text);
        }
        DrawMagnifier(p, hdc);
    }

    private bool IsEnabled(ToolbarCommand command) => command switch
    {
        ToolbarCommand.Undo => Document.CanUndo,
        ToolbarCommand.Redo => Document.CanRedo,
        ToolbarCommand.Pin => _options.PinEnabled,
        ToolbarCommand.Redact => _options.Recognize is not null && !_redacting,
        ToolbarCommand.Watermark => !string.IsNullOrWhiteSpace(_options.WatermarkText),
        ToolbarCommand.Ask => _options.AiEnabled,
        ToolbarCommand.Translate => _options.TranslateEnabled,
        _ => true,
    };

    /// <summary>A selected annotation: a dashed outline (boxes) and its grips.</summary>
    private void DrawShapeSelection(Painter p, Shape shape)
    {
        if (shape.Kind is not (ShapeKind.Line or ShapeKind.Arrow))
        {
            var b = shape.Bounds.Inflate(S(3));
            p.Rect(b.X, b.Y, b.Width, b.Height, Accent, 1, dashed: true);
        }
        var h = Math.Max(6, S(7));
        foreach (var (_, at) in ShapeEditing.Grips(shape))
        {
            p.FillEllipse(at.X - h / 2f, at.Y - h / 2f, h, h, 0xFFFFFFFF);
            p.Ellipse(at.X - h / 2f, at.Y - h / 2f, h, h, Accent, Math.Max(1, S(1.5)));
        }
    }

    private void DrawHandles(Painter p)
    {
        var h = Math.Max(5, S(6));
        int l = _sel.X, t = _sel.Y, r = _sel.Right - 1, b = _sel.Bottom - 1, cx = _sel.X + _sel.Width / 2, cy = _sel.Y + _sel.Height / 2;
        foreach (var (x, y) in new[] { (l, t), (cx, t), (r, t), (r, cy), (r, b), (cx, b), (l, b), (l, cy) })
        {
            p.FillRect(x - h / 2f, y - h / 2f, h, h, 0xFFFFFFFF);
            p.Rect(x - h / 2f, y - h / 2f, h, h, Accent, 1);
        }
    }

    private void DrawSizeLabel(Painter p)
    {
        var text = $"{_sel.Width} × {_sel.Height}";
        var size = S(12);
        var (w, h) = p.Measure(text, size, family: Painter.FallbackFamily);
        float bw = w + S(12), bh = h + S(6);
        float x = _sel.X, y = _sel.Y - bh - S(4);
        if (y < MonitorAt(_sel.Center).Bounds.Y) y = _sel.Y + S(4);
        p.RoundRect(x, y, bw, bh, S(4), _options.Theme.LabelBackground, _options.Theme.Border);
        p.Text(text, x + S(6), y + S(3), size, _options.Theme.LabelText, family: Painter.FallbackFamily);
    }

    private void DrawCaret(Painter p, Shape text)
    {
        var lines = text.Text.Split('\n');
        var (w, _) = p.Measure(lines[^1].Length == 0 ? "" : lines[^1], text.Style.FontSize);
        if (lines[^1].Length == 0) w = 0;
        var lineHeight = text.TextHeight > 0 ? (float)text.TextHeight / lines.Length : text.Style.FontSize * 1.3f;
        float x = text.Start.X + w + 1, y = text.Start.Y + lineHeight * (lines.Length - 1);
        p.Line(x, y + 2, x, y + lineHeight - 2, text.Style.Color | 0xFF000000, Math.Max(1, S(1.5)), roundCaps: false);
        var box = text.Bounds.Inflate(S(4));
        p.Rect(box.X, box.Y, Math.Max(box.Width, S(40)), box.Height, Accent, 1, dashed: true);
    }

    private void DrawMagnifier(Painter p, nint hdc)
    {
        var m = MagnifierBounds();
        if (m.IsEmpty || _effected is null) return;
        const int cells = 15;
        var zoom = m.Width / cells;
        var src = new RectI(_mouse.X - cells / 2, _mouse.Y - cells / 2, cells, cells);
        var clipped = src.Intersect(_client);
        var box = new RectI(m.X, m.Y, m.Width, m.Width);
        p.FillRect(box, 0xFF000000);
        if (!clipped.IsEmpty)
        {
            var dest = new RectI(box.X + (clipped.X - src.X) * zoom, box.Y + (clipped.Y - src.Y) * zoom, clipped.Width * zoom, clipped.Height * zoom);
            _effected.StretchTo(hdc, clipped, dest);
        }
        // Crosshair on the center pixel.
        var c = new RectI(box.X + cells / 2 * zoom, box.Y + cells / 2 * zoom, zoom, zoom);
        p.FillRect(box.X, c.Y + zoom / 2f - 0.5f, box.Width, 1, (Accent & 0x00FFFFFF) | 0x80000000);
        p.FillRect(c.X + zoom / 2f - 0.5f, box.Y, 1, box.Height, (Accent & 0x00FFFFFF) | 0x80000000);
        p.Rect(c.X, c.Y, c.Width, c.Height, 0xFFFFFFFF, 1);
        p.Rect(box.X, box.Y, box.Width, box.Height, 0xFFFFFFFF, 1);

        var info = new RectI(m.X, box.Bottom, m.Width, m.Height - box.Height);
        var theme = _options.Theme;
        p.Clip(m);
        p.FillRect(info, theme.LabelBackground | 0xFF000000);
        var size = S(11);
        var pos = ToScreen(_mouse);
        p.Text($"{pos.X}, {pos.Y}", info.X + S(6), info.Y + S(4), size, theme.LabelText, family: Painter.FallbackFamily);
        if (_client.Contains(_mouse))
        {
            var (r, g, b) = PixelEffects.ColorAt(_frame.Bgra, _frame.Width, _mouse.X, _mouse.Y);
            var swatch = S(12);
            p.FillRect(info.X + S(6), info.Y + S(20), swatch, swatch, 0xFF000000 | (uint)(r << 16 | g << 8 | b));
            p.Rect(info.X + S(6), info.Y + S(20), swatch, swatch, theme.Border, 1);
            p.Text(ColorText.Format(r, g, b, _colorFormat), info.X + S(24), info.Y + S(18), size, theme.LabelText, family: Painter.FallbackFamily);
        }
        // The hint shrinks to fit the box (long translations, high scaling).
        var hint = _options.Text("Capture_MagnifierHint");
        var hintSize = S(10);
        while (hintSize > 7 && p.Measure(hint, hintSize).Width > info.Width - S(10)) hintSize--;
        p.Text(hint, info.X + S(6), info.Y + S(35), hintSize, (theme.LabelText & 0x00FFFFFF) | 0xA0000000);
        p.ResetClip();
    }

    // ---------- input ----------

    public int CursorAt(PointI p)
    {
        if (ToolbarVisible && (_toolbar.HitTest(p) is not null || _toolbar.HitTestStyle(p) is not null)) return 32649; // IDC_HAND
        switch (_mode)
        {
            case Mode.Hover or Mode.Selecting:
                return 32515; // IDC_CROSS
            case Mode.Adjusting:
                return SelectionMath.CursorFor(_handle);
            case Mode.MovingShape:
                return 32646; // IDC_SIZEALL
        }
        if (_textDraft is not null && _textDraft.Bounds.Inflate(S(4)).Contains(p)) return 32646; // drag to move the text box
        if (_selected is not null && ShapeEditing.GripAt(_selected, p, S(6)) is { } grip)
            return grip switch
            {
                ShapeGrip.TopLeft or ShapeGrip.BottomRight or ShapeGrip.Size => 32642, // IDC_SIZENWSE
                ShapeGrip.TopRight or ShapeGrip.BottomLeft => 32643,                 // IDC_SIZENESW
                _ => 32646,
            };
        if (_sel.Contains(p) && Document.HitTest(p, S(4)) is { } shape)
            return _tool == ShapeKind.Text && shape.Kind == ShapeKind.Text ? 32513 : 32646;
        var handle = SelectionMath.HitTest(_sel, p, S(6));
        if (_tool is { } tool && _sel.Contains(p) && handle == Handle.Move) return tool == ShapeKind.Text ? 32513 : 32515;
        if (_tool is null && _sel.Contains(p) && Document.HitTest(p, S(4)) is not null) return 32646;
        if (handle == Handle.Move && _tool is not null) return 32515;
        return handle == Handle.None ? 32512 : SelectionMath.CursorFor(handle);
    }

    public void OnMouseDown(PointI p, MouseButton button, bool doubleClick)
    {
        _mouse = p;
        if (button == MouseButton.Right)
        {
            RightClick();
            return;
        }
        if (button == MouseButton.Middle)
        {
            // Middle click pins (the selection, or the highlighted window before selecting).
            if (!_options.PinEnabled) return;
            CommitText();
            if (!HasSelection) _sel = _hover;
            Finish(CaptureAction.Pin);
            return;
        }
        if (button != MouseButton.Left) return;

        if (ToolbarVisible)
        {
            if (_toolbar.HitTest(p) is { } item)
            {
                Execute(item);
                return;
            }
            if (_toolbar.HitTestStyle(p) is { } style)
            {
                ApplyStyle(style);
                return;
            }
        }

        if (_textDraft is not null)
        {
            if (_textDraft.Bounds.Inflate(S(4)).Contains(p))
            {
                // Drag the text box while typing.
                _draftMoving = true;
                _down = p;
                Window?.CaptureMouse(true);
                return;
            }
            CommitText();
            if (_tool == ShapeKind.Text && _sel.Contains(p)) StartText(p);
            Refresh();
            return;
        }

        if (doubleClick)
        {
            if (_mode == Mode.Hover)
            {
                _sel = _hover;
                _mode = Mode.Selected;
                Finish(CaptureAction.Copy);
                return;
            }
            if (HasSelection && _sel.Contains(p))
            {
                if (_tool is null && Document.HitTest(p, S(4)) is { Kind: ShapeKind.Text } text)
                {
                    EditText(text);
                    return;
                }
                if (_tool is null or not (ShapeKind.Text or ShapeKind.Step))
                {
                    Finish(CaptureAction.Copy);
                    return;
                }
            }
        }

        switch (_mode)
        {
            case Mode.Hover:
                _down = p;
                _mode = Mode.Selecting;
                _sel = default;
                Window?.CaptureMouse(true);
                break;

            case Mode.Selected:
                MouseDownSelected(p);
                break;
        }
        Refresh();
    }

    private void MouseDownSelected(PointI p)
    {
        // A grip of the selected annotation, then any annotation under the mouse: these win over drawing.
        if (_selected is not null && ShapeEditing.GripAt(_selected, p, S(6)) is { } grip)
        {
            StartShapeDrag(_selected, grip, p);
            return;
        }
        if (_sel.Contains(p) && Document.HitTest(p, S(4)) is { } hit)
        {
            if (_tool == ShapeKind.Text && hit.Kind == ShapeKind.Text)
            {
                EditText(hit);
                return;
            }
            StartShapeDrag(hit, ShapeGrip.Move, p);
            return;
        }
        _selected = null;

        var handle = SelectionMath.HitTest(_sel, p, S(6));
        if (_tool is { } tool)
        {
            if (handle is not (Handle.Move or Handle.None) || !_sel.Contains(p))
            {
                if (handle != Handle.None) StartAdjust(p, handle);
                return;
            }
            switch (tool)
            {
                case ShapeKind.Text:
                    StartText(p);
                    return;
                case ShapeKind.Step:
                    Document.Add(new Shape { Kind = ShapeKind.Step, Points = [p], Style = StyleFor(ShapeKind.Step) });
                    return;
                default:
                    _draft = new Shape
                    {
                        Kind = tool,
                        Points = tool is ShapeKind.Pen or ShapeKind.Highlighter ? [p] : [p, p],
                        Style = StyleFor(tool),
                    };
                    _down = p;
                    _mode = Mode.Drawing;
                    Window?.CaptureMouse(true);
                    return;
            }
        }

        if (handle != Handle.None)
        {
            StartAdjust(p, handle);
            return;
        }
        if (Document.Shapes.Count == 0)
        {
            // A fresh drag outside starts over.
            _down = p;
            _mode = Mode.Selecting;
            _sel = default;
            Window?.CaptureMouse(true);
        }
    }

    private void StartShapeDrag(Shape shape, ShapeGrip grip, PointI p)
    {
        _selected = shape;
        _moveOriginal = shape;
        _movePreview = null;
        _grip = grip;
        _down = p;
        _mode = Mode.MovingShape;
        Window?.CaptureMouse(true);
    }

    private void StartAdjust(PointI p, Handle handle)
    {
        _handle = handle;
        _down = p;
        _selAtDown = _sel;
        _mode = Mode.Adjusting;
        Window?.CaptureMouse(true);
    }

    public void OnMouseMove(PointI p)
    {
        _mouse = p;
        if (_draftMoving && _textDraft is not null)
        {
            var dx = p.X - _down.X;
            var dy = p.Y - _down.Y;
            for (var i = 0; i < _textDraft.Points.Count; i++) _textDraft.Points[i] = _textDraft.Points[i].Offset(dx, dy);
            _down = p;
            PlaceIme();
            Refresh();
            return;
        }
        var content = _mode is not (Mode.Hover or Mode.Selected);
        switch (_mode)
        {
            case Mode.Hover:
                UpdateHover();
                break;
            case Mode.Selecting:
                if (Math.Abs(p.X - _down.X) >= 3 || Math.Abs(p.Y - _down.Y) >= 3)
                    _sel = SelectionMath.Clamp(OverlayWindow.Shift ? SelectionMath.Square(_down, p) : RectI.FromPoints(_down, p), _client);
                break;
            case Mode.Adjusting:
                _sel = OverlayWindow.Shift
                    ? SelectionMath.ResizeKeepingAspect(_selAtDown, _handle, _down, p, _client)
                    : SelectionMath.Resize(_selAtDown, _handle, _down, p, _client);
                RecomputeEffects();
                break;
            case Mode.Drawing:
                UpdateDraft(p);
                break;
            case Mode.MovingShape:
                if (_moveOriginal is not null && (p.X != _down.X || p.Y != _down.Y))
                {
                    _movePreview = ShapeEditing.Drag(_moveOriginal, _grip, _down, p, OverlayWindow.Shift);
                    MeasureText(_movePreview);
                    if (_moveOriginal.IsPixelEffect) RecomputeEffects();
                }
                break;
            case Mode.Selected:
                var item = ToolbarVisible ? _toolbar.HitTest(p) : null;
                content = !ReferenceEquals(item, _hoverItem);
                _hoverItem = item;
                break;
        }
        Refresh(content);
    }

    private void UpdateDraft(PointI p)
    {
        if (_draft is null) return;
        if (_draft.Kind is ShapeKind.Pen or ShapeKind.Highlighter)
        {
            if (OverlayWindow.Shift && _draft.Points.Count >= 1)
            {
                // Shift: a straight segment from the first point.
                var end = Shape.Constrain(ShapeKind.Line, _draft.Start, p);
                _draft.Points.RemoveRange(1, _draft.Points.Count - 1);
                _draft.Points.Add(end);
            }
            else if (PointI.Distance(_draft.End, p) >= 2)
            {
                _draft.Points.Add(p);
            }
        }
        else
        {
            _draft.Points[1] = OverlayWindow.Shift ? Shape.Constrain(_draft.Kind, _draft.Start, p) : p;
        }
        if (_draft.IsPixelEffect) RecomputeEffects();
    }

    public void OnMouseUp(PointI p, MouseButton button)
    {
        if (button != MouseButton.Left) return;
        _mouse = p;
        if (_draftMoving)
        {
            _draftMoving = false;
            Window?.CaptureMouse(false);
            Refresh();
            return;
        }
        EndDrag();
        Window?.CaptureMouse(false);
        Refresh();
    }

    public void OnCaptureLost()
    {
        _draftMoving = false;
        if (_mode is Mode.Selecting or Mode.Adjusting or Mode.Drawing or Mode.MovingShape) EndDrag();
        Refresh();
    }

    private void EndDrag()
    {
        switch (_mode)
        {
            case Mode.Selecting:
                if (_sel.IsEmpty) _sel = _hover.IsEmpty ? MonitorAt(_mouse).Bounds : _hover; // a click takes the highlighted window
                _mode = Mode.Selected;
                _history.ResetCursor();
                RecomputeEffects();
                break;
            case Mode.Adjusting:
                _mode = Mode.Selected;
                break;
            case Mode.Drawing:
                CommitDraft();
                _mode = Mode.Selected;
                break;
            case Mode.MovingShape:
                if (_moveOriginal is not null && _movePreview is not null)
                {
                    Document.Replace(_moveOriginal, _movePreview);
                    _selected = _movePreview;
                }
                _moveOriginal = null;
                _movePreview = null;
                _mode = Mode.Selected;
                break;
        }
    }

    private void CommitDraft()
    {
        var d = _draft;
        _draft = null;
        if (d is null) return;
        var valid = d.Kind switch
        {
            ShapeKind.Pen or ShapeKind.Highlighter => d.Points.Count >= 1,
            ShapeKind.Line or ShapeKind.Arrow => PointI.Distance(d.Start, d.End) >= 4,
            _ => RectI.FromPoints(d.Start, d.End) is { Width: >= 4, Height: >= 4 },
        };
        if (valid) Document.Add(d);
        else RecomputeEffects();
    }

    public void OnWheel(PointI p, int delta)
    {
        _mouse = p;
        // One event can carry several notches (fast wheels, touchpads).
        var notches = Math.Max(1, Math.Abs(delta) / 120) * Math.Sign(delta);
        if (_mode == Mode.Hover)
        {
            var max = _windows?.MaxLevel(ToScreen(p)) ?? 0;
            _level = Math.Clamp(_level - notches, -1, max); // wheel up = bigger (parent), down = smaller (child)
            UpdateHover();
        }
        else if (HasSelection && (_selected?.Kind ?? _tool) is not null)
        {
            // Wheel up = bigger. Turning the wheel on a shape is one undo step.
            ApplyStyle(new StyleHit(-1, -1, notches), coalesce: true);
        }
        Refresh();
    }

    public void OnKeyDown(int vk, bool repeat)
    {
        bool ctrl = OverlayWindow.Ctrl, shift = OverlayWindow.Shift;
        if (_textDraft is not null)
        {
            if (vk == 0x1B || (vk == 0x0D && ctrl)) CommitText();
            Refresh();
            return;
        }

        switch (vk)
        {
            case 0x1B: // Esc
                Close();
                return;
            case 0x0D: // Enter
                if (!HasSelection) _sel = _hover;
                _mode = _mode == Mode.Hover ? Mode.Selected : _mode;
                Finish(CaptureAction.Copy);
                return;
            case 0x43 when ctrl: // Ctrl+C
                if (HasSelection) Finish(CaptureAction.Copy);
                else CopyColor();
                return;
            case 0x43: // C
                CopyColor();
                return;
            case 0x10 when !repeat: // Shift
                // Only before dragging: during a drag Shift keeps the proportions.
                if (_mode is Mode.Hover) _colorFormat = ColorText.Next(_colorFormat);
                break;
            case 0x25 or 0x26 or 0x27 or 0x28:
                Arrow(vk, ctrl, shift);
                break;
            case 0x41 when ctrl: // Ctrl+A
                var monitor = MonitorAt(_mouse).Bounds;
                Select(HasSelection && _sel == monitor ? _client : monitor);
                break;
            case 0x52 when !ctrl: // R
                if (_history.Last is { } last && Document.Shapes.Count == 0) Select(ToClient(last));
                break;
            case 0xBC or 0xBE: // , .
                if (Document.Shapes.Count == 0 && _history.Step(vk == 0xBC ? -1 : 1) is { } region) Select(ToClient(region));
                break;
            case 0x09: // Tab
                if (_mode == Mode.Hover)
                {
                    var max = _windows?.MaxLevel(ToScreen(_mouse)) ?? 0;
                    _level = _level == 0 ? max : 0;
                    UpdateHover();
                }
                break;
            case 0x5A when ctrl: // Ctrl+Z / Ctrl+Shift+Z
                _selected = null;
                if (shift) Document.Redo();
                else Document.Undo();
                break;
            case 0x59 when ctrl: // Ctrl+Y
                _selected = null;
                Document.Redo();
                break;
            case 0x2E or 0x08: // Delete, Backspace
                if (_selected is not null)
                {
                    Document.Remove(_selected);
                    _selected = null;
                }
                break;
            case 0x53 when ctrl: // Ctrl+S
                Finish(shift ? CaptureAction.QuickSave : CaptureAction.Save);
                return;
            case 0x54 when ctrl: // Ctrl+T
                if (_options.PinEnabled) Finish(CaptureAction.Pin);
                return;
            case >= 0x30 and <= 0x39 when ctrl: // Ctrl+1..9, Ctrl+0
                if (HasSelection)
                {
                    var index = vk == 0x30 ? 9 : vk - 0x31;
                    var item = OverlayToolbar.Items[index];
                    Tool = _tool == item.Tool ? null : item.Tool;
                }
                break;
        }
        Refresh();
    }

    private void Arrow(int vk, bool ctrl, bool shift)
    {
        var (dx, dy) = vk switch
        {
            0x25 => (-1, 0),
            0x26 => (0, -1),
            0x27 => (1, 0),
            _ => (0, 1),
        };
        if (!HasSelection)
        {
            OverlayWindow.NudgeCursor(dx, dy);
            return;
        }
        if (_selected is not null)
        {
            var moved = _selected.Translated(dx, dy);
            Document.Replace(_selected, moved);
            _selected = moved;
            return;
        }
        _sel = SelectionMath.Nudge(_sel, dx, dy, ctrl ? NudgeMode.Grow : shift ? NudgeMode.Shrink : NudgeMode.Move, _client);
        RecomputeEffects();
    }

    public void OnChar(char c)
    {
        if (_textDraft is null) return;
        var text = _textDraft.Text;
        switch (c)
        {
            case '\b':
                if (text.Length > 0)
                {
                    var cut = text.Length >= 2 && char.IsLowSurrogate(text[^1]) ? 2 : 1;
                    _textDraft.Text = text[..^cut];
                }
                break;
            case '\r':
                if (!OverlayWindow.Ctrl) _textDraft.Text = text + "\n";
                break;
            default:
                if (c >= ' ') _textDraft.Text = text + c;
                break;
        }
        MeasureText(_textDraft);
        PlaceIme();
        Refresh();
    }

    private void RightClick()
    {
        if (_textDraft is not null) CommitText();
        else if (_draft is not null)
        {
            _draft = null;
            _mode = Mode.Selected;
            RecomputeEffects();
        }
        else if (_tool is not null) _tool = null;
        else if (_selected is not null) _selected = null;
        else if (HasSelection && Document.Shapes.Count == 0)
        {
            _sel = default;
            _mode = Mode.Hover;
            UpdateHover();
        }
        else if (!HasSelection)
        {
            Close();
            return;
        }
        Refresh();
    }

    private void Execute(ToolbarItem item)
    {
        switch (item.Command)
        {
            case ToolbarCommand.Tool:
                Tool = _tool == item.Tool ? null : item.Tool;
                return;
            case ToolbarCommand.Undo:
                _selected = null;
                Document.Undo();
                break;
            case ToolbarCommand.Redo:
                _selected = null;
                Document.Redo();
                break;
            case ToolbarCommand.Pin:
                if (_options.PinEnabled) Finish(CaptureAction.Pin);
                return;
            case ToolbarCommand.Redact:
                _ = RedactAsync();
                return;
            case ToolbarCommand.Watermark:
                if (!string.IsNullOrWhiteSpace(_options.WatermarkText)) _watermarkOn = !_watermarkOn;
                break;
            case ToolbarCommand.Ask:
                if (_options.AiEnabled) Finish(CaptureAction.Ask);
                return;
            case ToolbarCommand.Translate:
                if (_options.TranslateEnabled) Finish(CaptureAction.Translate);
                return;
            case ToolbarCommand.Scroll:
                Finish(CaptureAction.Scroll);
                return;
            case ToolbarCommand.Record:
                Finish(CaptureAction.Record);
                return;
            case ToolbarCommand.Save:
                Finish(CaptureAction.Save);
                return;
            case ToolbarCommand.Copy:
                Finish(CaptureAction.Copy);
                return;
            case ToolbarCommand.Close:
                Close();
                return;
        }
        Refresh();
    }

    private void ApplyStyle(StyleHit hit, bool coalesce = false)
    {
        var kind = _selected?.Kind ?? _tool;
        if (kind is not { } k) return;
        if (hit.SizeIndex >= 0 || hit.Delta != 0)
        {
            var size = hit.SizeIndex >= 0
                ? ShapeEditing.SizeRange(k).Presets[hit.SizeIndex]
                : ShapeEditing.Step(k, CurrentSize(k), hit.Delta);
            _sizes[k] = size;
            if (_selected is not null)
            {
                ReplaceSelected(ShapeEditing.WithSize(_selected, size), coalesce);
            }
            else if (k == ShapeKind.Text && _textDraft is not null)
            {
                _textDraft.Style = _textDraft.Style with { FontSize = size };
                MeasureText(_textDraft);
                PlaceIme();
            }
        }
        if (hit.ColorIndex >= 0)
        {
            _color = OverlayToolbar.Palette[hit.ColorIndex];
            if (_selected is not null && OverlayToolbar.UsesColor(_selected.Kind))
            {
                var recolored = _selected.Clone();
                recolored.Style = recolored.Style with { Color = _color };
                ReplaceSelected(recolored, coalesce: false);
            }
            else if (_textDraft is not null)
            {
                _textDraft.Style = _textDraft.Style with { Color = _color };
            }
        }
        Refresh();
    }

    private void ReplaceSelected(Shape next, bool coalesce)
    {
        MeasureText(next);
        Document.Replace(_selected!, next, coalesce);
        _selected = next;
    }

    /// <summary>
    /// Finds emails, phone numbers, ID / card numbers and credentials in the selection (OCR) and covers them with
    /// mosaic, as one undo step.
    /// </summary>
    public async Task<int> RedactAsync()
    {
        if (_options.Recognize is not { } recognize || _redacting || _effected is null || _sel.IsEmpty) return 0;
        _redacting = true;
        Refresh();
        try
        {
            var sel = _sel.Intersect(_client);
            var pixels = PixelEffects.Crop(_effected.Pixels, _frame.Width, sel);
            var lines = await recognize(pixels, sel.Width, sel.Height);
            if (_closed) return 0;
            var boxes = OcrText.FindSensitive(lines, _options.LooksSecret);
            var block = SizeFor(ShapeKind.Mosaic);
            Document.AddRange(boxes.Select(b =>
            {
                var r = b.Offset(sel.X, sel.Y).Inflate(2);
                return new Shape
                {
                    Kind = ShapeKind.Mosaic,
                    Points = [new PointI(r.X, r.Y), new PointI(r.Right - 1, r.Bottom - 1)],
                    Style = new ShapeStyle(0, Math.Max(6, Math.Min(block, r.Height / 2)), 0),
                };
            }));
            return boxes.Count;
        }
        catch (Exception e)
        {
            Log.Error("Auto-redact", e);
            return 0;
        }
        finally
        {
            _redacting = false;
            Refresh();
        }
    }

    // ---------- text ----------

    private void StartText(PointI p)
    {
        _textOriginal = null;
        _textDraft = new Shape { Kind = ShapeKind.Text, Points = [p], Style = StyleFor(ShapeKind.Text) };
        MeasureText(_textDraft);
        PlaceIme();
    }

    private void EditText(Shape shape)
    {
        _textOriginal = shape;
        _textDraft = shape.Clone();
        _selected = null;
        PlaceIme();
        Refresh();
    }

    private void CommitText()
    {
        var draft = _textDraft;
        if (draft is null) return;
        var original = _textOriginal;
        _textDraft = null;
        _textOriginal = null;
        Window?.EndTextInput();
        var empty = draft.Text.Trim().Length == 0;
        if (original is not null)
        {
            if (empty) Document.Remove(original);
            else Document.Replace(original, draft);
        }
        else if (!empty)
        {
            Document.Add(draft);
        }
    }

    private void MeasureText(Shape shape)
    {
        if (shape.Kind != ShapeKind.Text || _back is null) return;
        using var p = new Painter(_back.Hdc);
        AnnotationRenderer.Measure(p, shape);
    }

    private void PlaceIme()
    {
        if (_textDraft is null || Window is null) return;
        var lines = _textDraft.Text.Split('\n').Length;
        var lineHeight = _textDraft.TextHeight > 0 ? _textDraft.TextHeight / lines : _textDraft.Style.FontSize;
        Window.SetImePosition(new PointI(_textDraft.Start.X + _textDraft.TextWidth, _textDraft.Start.Y + lineHeight * (lines - 1)), lineHeight);
    }

    // ---------- output ----------

    private void CopyColor()
    {
        if (!_client.Contains(_mouse)) return;
        var (r, g, b) = PixelEffects.ColorAt(_frame.Bgra, _frame.Width, _mouse.X, _mouse.Y);
        var text = ColorText.Format(r, g, b, _colorFormat);
        Close();
        _output.CopyText(text);
    }

    /// <summary>The selection with its annotations, as pixels.</summary>
    public CaptureImage Export()
    {
        CommitText();
        var sel = _sel.Intersect(_client);
        var pixels = PixelEffects.Crop(_effected!.Pixels, _frame.Width, sel);
        using var surface = new DibSurface(sel.Width, sel.Height);
        surface.CopyFrom(pixels, sel.Width, new RectI(0, 0, sel.Width, sel.Height), default);
        using (var p = new Painter(surface.Hdc))
        {
            foreach (var s in Document.Shapes)
            {
                if (!s.IsPixelEffect) AnnotationRenderer.Draw(p, s, -sel.X, -sel.Y);
            }
            if (_watermarkOn) Watermark.Draw(p, new RectI(0, 0, sel.Width, sel.Height), _options.WatermarkText!, _options.WatermarkTiled, UiScale);
        }
        surface.MakeOpaque();
        return new CaptureImage(surface.ToArray(), sel.Width, sel.Height, ToScreen(sel));
    }

    private void Finish(CaptureAction action)
    {
        if (_sel.IsEmpty || _closed) return;
        _mode = Mode.Selected;
        var image = Export();
        _history.Add(image.ScreenRect);
        if (action == CaptureAction.Save)
        {
            if (!_output.Deliver(action, image, Window))
            {
                Refresh();
                return;
            }
            Close();
            return;
        }
        Close();
        _output.Deliver(action, image, null);
    }

    public void Close()
    {
        if (_closed) return;
        _closed = true;
        Window?.CaptureMouse(false);
        Window?.Dispose();
        Window = null;
        Dispose();
        _output.Closed();
    }

    public void Dispose()
    {
        Document.Changed -= RecomputeEffects;
        _effected?.Dispose();
        _dimmed?.Dispose();
        _back?.Dispose();
        _effected = _dimmed = _back = null;
    }
}
