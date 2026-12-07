using ClipNest.Core.Capture;

namespace ClipNest.Platform.Capture;

public enum ToolbarCommand
{
    Tool,
    Redact,
    Watermark,
    Ask,
    Translate,
    Scroll,
    Record,
    Undo,
    Redo,
    Pin,
    Save,
    Copy,
    Close,
}

/// <param name="Glyph">Icon font character; empty = drawn by hand (step number, blur).</param>
/// <param name="TextKey">Localized tooltip key.</param>
/// <param name="Shortcut">Shown in the tooltip.</param>
public sealed record ToolbarItem(ToolbarCommand Command, ShapeKind? Tool, string Glyph, string TextKey, string Shortcut);

/// <summary>What the style bar was clicked on: a size preset, −/+ (Delta), or a color.</summary>
public readonly record struct StyleHit(int SizeIndex, int ColorIndex, int Delta = 0);

/// <summary>Colors of the capture overlay, toolbar, pins and capture frames.</summary>
public sealed record CaptureTheme(
    uint Accent, uint Background, uint Border, uint Foreground, uint Disabled, uint HoverFill, uint LabelBackground, uint LabelText)
{
    /// <summary>ClipNest's violet (the logo), used for selections, handles and the active tool.</summary>
    public const uint AccentColor = 0xFF6C5CE7;

    /// <summary>Text drawn on the accent color.</summary>
    public const uint OnAccent = 0xFFFFFFFF;

    public static readonly CaptureTheme Dark = new(AccentColor, 0xF22B2B2E, 0x33FFFFFF, 0xFFEDEDED, 0x55EDEDED, 0x24FFFFFF, 0xD92B2B2E, 0xFFFFFFFF);

    public static readonly CaptureTheme Light = new(AccentColor, 0xF7FBFBFD, 0x22000000, 0xFF2B2B2E, 0x552B2B2E, 0x14000000, 0xEBFBFBFD, 0xFF2B2B2E);
}

/// <summary>The capture toolbar and the style bar under it: layout, hit testing and drawing.</summary>
public sealed class OverlayToolbar
{
    public static readonly uint[] Palette =
    [
        0xFFFF3B30, 0xFFFF9500, 0xFFFFCC00, 0xFF34C759, 0xFF007AFF, 0xFF6C5CE7, 0xFFFFFFFF, 0xFF000000,
    ];

    public static readonly ToolbarItem[] Items =
    [
        new(ToolbarCommand.Tool, ShapeKind.Rectangle, "", "Capture_Rectangle", "Ctrl+1"),
        new(ToolbarCommand.Tool, ShapeKind.Ellipse, "", "Capture_Ellipse", "Ctrl+2"),
        new(ToolbarCommand.Tool, ShapeKind.Arrow, "", "Capture_Arrow", "Ctrl+3"),
        new(ToolbarCommand.Tool, ShapeKind.Line, "", "Capture_Line", "Ctrl+4"),
        new(ToolbarCommand.Tool, ShapeKind.Pen, "", "Capture_Pen", "Ctrl+5"),
        new(ToolbarCommand.Tool, ShapeKind.Highlighter, "", "Capture_Highlighter", "Ctrl+6"),
        new(ToolbarCommand.Tool, ShapeKind.Text, "", "Capture_Text", "Ctrl+7"),
        new(ToolbarCommand.Tool, ShapeKind.Step, "", "Capture_Step", "Ctrl+8"),
        new(ToolbarCommand.Tool, ShapeKind.Mosaic, "", "Capture_Mosaic", "Ctrl+9"),
        new(ToolbarCommand.Tool, ShapeKind.Blur, "", "Capture_Blur", "Ctrl+0"),
        new(ToolbarCommand.Watermark, null, "", "Capture_Watermark", ""),
        new(ToolbarCommand.Redact, null, "", "Capture_Redact", ""),
        new(ToolbarCommand.Undo, null, "", "Capture_Undo", "Ctrl+Z"),
        new(ToolbarCommand.Redo, null, "", "Capture_Redo", "Ctrl+Y"),
        new(ToolbarCommand.Pin, null, "", "Capture_Pin", "Ctrl+T"),
        new(ToolbarCommand.Ask, null, "", "Capture_Ask", ""),
        new(ToolbarCommand.Translate, null, "", "Capture_Translate", ""),
        new(ToolbarCommand.Scroll, null, "", "Capture_Scroll", ""),
        new(ToolbarCommand.Record, null, "", "Capture_Record", ""),
        new(ToolbarCommand.Save, null, "", "Capture_Save", "Ctrl+S"),
        new(ToolbarCommand.Close, null, "", "Capture_Close", "Esc"),
        new(ToolbarCommand.Copy, null, "", "Capture_Copy", "Enter"),
    ];

    /// <summary>Indexes after which a separator is drawn.</summary>
    private static readonly int[] SeparatorsAfter = [11, 13];

    private readonly List<(ToolbarItem Item, RectI Rect)> _buttons = [];
    private readonly List<(StyleHit Hit, RectI Rect)> _styleButtons = [];
    private RectI _valueBox;

    public RectI Bounds { get; private set; }

    public RectI StyleBounds { get; private set; }

    public double Scale { get; private set; } = 1;

    public static bool UsesColor(ShapeKind kind) => kind is not (ShapeKind.Mosaic or ShapeKind.Blur);

    private int S(double v) => (int)Math.Round(v * Scale);

    /// <summary>Lays out the toolbar for a selection; <paramref name="styleFor"/> (null = no style bar) adds the style bar.</summary>
    public void Layout(RectI selection, RectI screen, double scale, ShapeKind? styleFor)
    {
        Scale = scale;
        int button = S(32), pad = S(4), sep = S(9);
        var width = pad * 2 + Items.Length * button + SeparatorsAfter.Length * sep;
        var height = button + pad * 2;
        var styleHeight = styleFor is null ? 0 : S(36);
        var block = height + (styleHeight > 0 ? styleHeight + S(4) : 0);
        var origin = ToolbarPlacement.Place(selection, width, block, screen, S(8));
        Bounds = new RectI(origin.X, origin.Y, width, height);

        _buttons.Clear();
        var x = origin.X + pad;
        for (var i = 0; i < Items.Length; i++)
        {
            _buttons.Add((Items[i], new RectI(x, origin.Y + pad, button, button)));
            x += button;
            if (SeparatorsAfter.Contains(i)) x += sep;
        }

        _styleButtons.Clear();
        if (styleFor is not { } kind)
        {
            StyleBounds = default;
            _valueBox = default;
            return;
        }
        // [3 presets] | [− value +] | [colors]
        int cell = S(28), spad = S(4), valueWidth = S(40);
        var colors = UsesColor(kind) ? Palette.Length : 0;
        var styleWidth = spad * 2 + 3 * cell + sep + cell + valueWidth + cell + (colors > 0 ? sep + colors * cell : 0);
        StyleBounds = new RectI(Bounds.Right - styleWidth, Bounds.Bottom + S(4), styleWidth, styleHeight);
        var sx = StyleBounds.X + spad;
        var sy = StyleBounds.Y + (styleHeight - cell) / 2;
        for (var i = 0; i < 3; i++, sx += cell) _styleButtons.Add((new StyleHit(i, -1), new RectI(sx, sy, cell, cell)));
        sx += sep;
        _styleButtons.Add((new StyleHit(-1, -1, -1), new RectI(sx, sy, cell, cell)));
        sx += cell;
        _valueBox = new RectI(sx, sy, valueWidth, cell);
        sx += valueWidth;
        _styleButtons.Add((new StyleHit(-1, -1, 1), new RectI(sx, sy, cell, cell)));
        sx += cell + sep;
        for (var i = 0; i < colors; i++, sx += cell) _styleButtons.Add((new StyleHit(-1, i), new RectI(sx, sy, cell, cell)));
    }

    public ToolbarItem? HitTest(PointI p)
    {
        if (!Bounds.Contains(p)) return null;
        foreach (var (item, rect) in _buttons)
        {
            if (rect.Contains(p)) return item;
        }
        return null;
    }

    public StyleHit? HitTestStyle(PointI p)
    {
        if (!StyleBounds.Contains(p)) return null;
        foreach (var (hit, rect) in _styleButtons)
        {
            if (rect.Contains(p)) return hit;
        }
        return null;
    }

    /// <summary>Everything the toolbar may draw, including a tooltip above it.</summary>
    public RectI DrawBounds => Bounds.IsEmpty ? default : Bounds.Union(StyleBounds).Inflate(S(4)).Union(new RectI(Bounds.X - S(120), Bounds.Y - S(40), Bounds.Width + S(240), S(40)));

    /// <param name="size">The current size of the style bar's tool or selected shape (shown as a number).</param>
    /// <param name="isChecked">Toggle buttons that are on (watermark).</param>
    public void Draw(Painter p, CaptureTheme theme, ShapeKind? activeTool, Func<ToolbarCommand, bool> isEnabled, Func<ToolbarCommand, bool> isChecked,
        ToolbarItem? hover, ShapeKind? styleKind, int size, uint color, Func<string, string> text)
    {
        if (Bounds.IsEmpty) return;
        p.RoundRect(Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height, S(8), theme.Background, theme.Border);
        var iconFamily = Painter.IconFamily;
        var iconSize = S(16);
        for (var i = 0; i < _buttons.Count; i++)
        {
            var (item, r) = _buttons[i];
            var enabled = isEnabled(item.Command);
            var active = item.Command == ToolbarCommand.Tool ? item.Tool == activeTool : isChecked(item.Command);
            if (active) p.RoundRect(r.X + S(2), r.Y + S(2), r.Width - S(4), r.Height - S(4), S(6), theme.Accent);
            else if (enabled && ReferenceEquals(item, hover)) p.RoundRect(r.X + S(2), r.Y + S(2), r.Width - S(4), r.Height - S(4), S(6), theme.HoverFill);
            var fg = !enabled ? theme.Disabled : active ? CaptureTheme.OnAccent : item.Command == ToolbarCommand.Copy ? theme.Accent : theme.Foreground;
            var box = new RectF(r.X, r.Y, r.Width, r.Height);
            if (item.Tool == ShapeKind.Step)
            {
                var d = S(16);
                p.Ellipse(r.X + (r.Width - d) / 2f, r.Y + (r.Height - d) / 2f, d, d, fg, Math.Max(1, S(1.5)));
                p.TextCentered("1", box, S(10), fg, bold: true, family: Painter.FallbackFamily);
            }
            else if (item.Command == ToolbarCommand.Watermark)
            {
                p.TextCentered("©", box, S(17), fg, family: Painter.FallbackFamily);
            }
            else if (item.Tool == ShapeKind.Blur)
            {
                for (var k = 3; k >= 1; k--)
                {
                    var d = S(5 * k + 2);
                    var alpha = (uint)(0x50 * (4 - k)) << 24;
                    p.FillEllipse(r.X + (r.Width - d) / 2f, r.Y + (r.Height - d) / 2f, d, d, (fg & 0x00FFFFFF) | alpha);
                }
            }
            else
            {
                p.TextCentered(item.Glyph, box, iconSize, fg, family: iconFamily);
            }
            if (SeparatorsAfter.Contains(i))
                p.Line(r.Right + S(4.5), Bounds.Y + S(10), r.Right + S(4.5), Bounds.Bottom - S(10), theme.Border, 1);
        }

        if (styleKind is { } kind && !StyleBounds.IsEmpty)
        {
            var sb = StyleBounds;
            p.RoundRect(sb.X, sb.Y, sb.Width, sb.Height, S(8), theme.Background, theme.Border);
            var presets = ShapeEditing.SizeRange(kind).Presets;
            foreach (var (hit, r) in _styleButtons)
            {
                var cellBox = new RectF(r.X, r.Y, r.Width, r.Height);
                if (hit.Delta != 0)
                {
                    p.TextCentered(hit.Delta < 0 ? "−" : "+", cellBox, S(14), theme.Foreground, family: Painter.FallbackFamily);
                }
                else if (hit.SizeIndex >= 0)
                {
                    if (presets[hit.SizeIndex] == size)
                        p.RoundRect(r.X + S(2), r.Y + S(2), r.Width - S(4), r.Height - S(4), S(6), theme.HoverFill);
                    if (ShapeEditing.SizeIsFont(kind))
                    {
                        p.TextCentered("A", cellBox, S(9 + hit.SizeIndex * 4), theme.Foreground, family: Painter.FallbackFamily);
                    }
                    else
                    {
                        var dot = S(4 + hit.SizeIndex * 4);
                        var dotColor = UsesColor(kind) ? color | 0xFF000000 : theme.Foreground;
                        p.FillEllipse(r.X + (r.Width - dot) / 2f, r.Y + (r.Height - dot) / 2f, dot, dot, dotColor);
                    }
                }
                else
                {
                    var c = Palette[hit.ColorIndex];
                    var d = S(16);
                    float cx = r.X + (r.Width - d) / 2f, cy = r.Y + (r.Height - d) / 2f;
                    p.FillEllipse(cx, cy, d, d, c);
                    p.Ellipse(cx, cy, d, d, theme.Border, 1);
                    if (c == (color | 0xFF000000)) p.Ellipse(cx - S(3), cy - S(3), d + S(6), d + S(6), theme.Accent, Math.Max(1, S(1.5)));
                }
            }
            // The current size as a number (the wheel changes it).
            var vb = _valueBox;
            p.RoundRect(vb.X + S(2), vb.Y + S(3), vb.Width - S(4), vb.Height - S(6), S(5), theme.HoverFill);
            p.TextCentered(size.ToString(System.Globalization.CultureInfo.InvariantCulture), new RectF(vb.X, vb.Y, vb.Width, vb.Height),
                S(12), theme.Foreground, bold: true, family: Painter.FallbackFamily);
        }

        if (hover is not null)
        {
            var r = _buttons.First(b => ReferenceEquals(b.Item, hover)).Rect;
            var label = hover.Shortcut.Length > 0 ? $"{text(hover.TextKey)}  {hover.Shortcut}" : text(hover.TextKey);
            var labelSize = S(12);
            var (tw, th) = p.Measure(label, labelSize);
            float w = tw + S(16), h = th + S(8);
            var x = Math.Clamp(r.X + r.Width / 2f - w / 2, Bounds.X - S(110), Bounds.Right + S(110) - w);
            var y = Bounds.Y - h - S(6);
            p.RoundRect(x, y, w, h, S(6), theme.LabelBackground, theme.Border);
            p.Text(label, x + S(8), y + S(4), labelSize, theme.LabelText);
        }
    }
}
