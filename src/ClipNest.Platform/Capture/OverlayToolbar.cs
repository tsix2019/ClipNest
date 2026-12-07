using ClipNest.Core.Capture;

namespace ClipNest.Platform.Capture;

public enum ToolbarCommand
{
    Tool,
    Redact,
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

/// <summary>What the style bar was clicked on.</summary>
public readonly record struct StyleHit(int SizeIndex, int ColorIndex);

/// <summary>The capture toolbar and the style bar under it: layout, hit testing and drawing.</summary>
public sealed class OverlayToolbar
{
    public static readonly uint[] Palette =
    [
        0xFFFF3B30, 0xFFFF9500, 0xFFFFCC00, 0xFF34C759, 0xFF007AFF, 0xFFAF52DE, 0xFFFFFFFF, 0xFF000000,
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
        new(ToolbarCommand.Redact, null, "", "Capture_Redact", ""),
        new(ToolbarCommand.Undo, null, "", "Capture_Undo", "Ctrl+Z"),
        new(ToolbarCommand.Redo, null, "", "Capture_Redo", "Ctrl+Y"),
        new(ToolbarCommand.Pin, null, "", "Capture_Pin", "Ctrl+T"),
        new(ToolbarCommand.Ask, null, "\uE8F2", "Capture_Ask", ""),
        new(ToolbarCommand.Translate, null, "\uF2B7", "Capture_Translate", ""),
        new(ToolbarCommand.Scroll, null, "\uE70D", "Capture_Scroll", ""),
        new(ToolbarCommand.Record, null, "\uE7C8", "Capture_Record", ""),
        new(ToolbarCommand.Save, null, "", "Capture_Save", "Ctrl+S"),
        new(ToolbarCommand.Close, null, "", "Capture_Close", "Esc"),
        new(ToolbarCommand.Copy, null, "", "Capture_Copy", "Enter"),
    ];

    /// <summary>Indexes after which a separator is drawn.</summary>
    private static readonly int[] SeparatorsAfter = [10, 12];

    private const uint Background = 0xF2202124;
    private const uint Border = 0x40FFFFFF;
    private const uint Foreground = 0xFFEDEDED;
    private const uint Disabled = 0x66EDEDED;
    private const uint Accent = 0xFF0A84FF;
    private const uint HoverFill = 0x33FFFFFF;

    private readonly List<(ToolbarItem Item, RectI Rect)> _buttons = [];
    private readonly List<(StyleHit Hit, RectI Rect)> _styleButtons = [];

    public RectI Bounds { get; private set; }

    public RectI StyleBounds { get; private set; }

    public double Scale { get; private set; } = 1;

    /// <summary>The three sizes offered for a tool: stroke width, font size, mosaic block or blur radius.</summary>
    public static int[] SizesFor(ShapeKind kind) => kind switch
    {
        ShapeKind.Highlighter => [12, 20, 32],
        ShapeKind.Text or ShapeKind.Step => [16, 24, 36],
        ShapeKind.Mosaic => [8, 14, 24],
        ShapeKind.Blur => [4, 8, 16],
        _ => [2, 4, 8],
    };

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
            return;
        }
        int cell = S(28), spad = S(4);
        var colors = UsesColor(kind) ? Palette.Length : 0;
        var styleWidth = spad * 2 + 3 * cell + (colors > 0 ? sep + colors * cell : 0);
        StyleBounds = new RectI(Bounds.Right - styleWidth, Bounds.Bottom + S(4), styleWidth, styleHeight);
        var sx = StyleBounds.X + spad;
        var sy = StyleBounds.Y + (styleHeight - cell) / 2;
        for (var i = 0; i < 3; i++, sx += cell) _styleButtons.Add((new StyleHit(i, -1), new RectI(sx, sy, cell, cell)));
        sx += sep;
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

    public void Draw(Painter p, ShapeKind? activeTool, Func<ToolbarCommand, bool> isEnabled, ToolbarItem? hover,
        ShapeKind? styleKind, int sizeIndex, uint color, Func<string, string> text)
    {
        if (Bounds.IsEmpty) return;
        p.RoundRect(Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height, S(8), Background, Border);
        var iconFamily = Painter.IconFamily;
        var iconSize = S(16);
        for (var i = 0; i < _buttons.Count; i++)
        {
            var (item, r) = _buttons[i];
            var enabled = isEnabled(item.Command);
            var active = item.Command == ToolbarCommand.Tool && item.Tool == activeTool;
            if (active) p.RoundRect(r.X + S(2), r.Y + S(2), r.Width - S(4), r.Height - S(4), S(6), Accent);
            else if (enabled && ReferenceEquals(item, hover)) p.RoundRect(r.X + S(2), r.Y + S(2), r.Width - S(4), r.Height - S(4), S(6), HoverFill);
            var fg = enabled ? (item.Command == ToolbarCommand.Copy && !active ? 0xFF4CD964 : Foreground) : Disabled;
            var box = new RectF(r.X, r.Y, r.Width, r.Height);
            if (item.Tool == ShapeKind.Step)
            {
                var d = S(16);
                p.Ellipse(r.X + (r.Width - d) / 2f, r.Y + (r.Height - d) / 2f, d, d, fg, Math.Max(1, S(1.5)));
                p.TextCentered("1", box, S(10), fg, bold: true, family: Painter.FallbackFamily);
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
                p.Line(r.Right + S(4.5), Bounds.Y + S(10), r.Right + S(4.5), Bounds.Bottom - S(10), Border, 1);
        }

        if (styleKind is { } kind && !StyleBounds.IsEmpty)
        {
            var sb = StyleBounds;
            p.RoundRect(sb.X, sb.Y, sb.Width, sb.Height, S(8), Background, Border);
            foreach (var (hit, r) in _styleButtons)
            {
                if (hit.SizeIndex >= 0)
                {
                    if (hit.SizeIndex == sizeIndex) p.RoundRect(r.X + S(2), r.Y + S(2), r.Width - S(4), r.Height - S(4), S(6), HoverFill);
                    var dot = S(4 + hit.SizeIndex * 4);
                    var dotColor = UsesColor(kind) ? color | 0xFF000000 : Foreground;
                    if (kind is ShapeKind.Text or ShapeKind.Step)
                        p.TextCentered("A", new RectF(r.X, r.Y, r.Width, r.Height), S(9 + hit.SizeIndex * 4), Foreground, family: Painter.FallbackFamily);
                    else
                        p.FillEllipse(r.X + (r.Width - dot) / 2f, r.Y + (r.Height - dot) / 2f, dot, dot, dotColor);
                }
                else
                {
                    var c = Palette[hit.ColorIndex];
                    var d = S(16);
                    float cx = r.X + (r.Width - d) / 2f, cy = r.Y + (r.Height - d) / 2f;
                    p.FillEllipse(cx, cy, d, d, c);
                    p.Ellipse(cx, cy, d, d, 0x60FFFFFF, 1);
                    if (c == (color | 0xFF000000)) p.Ellipse(cx - S(3), cy - S(3), d + S(6), d + S(6), Foreground, Math.Max(1, S(1.5)));
                }
            }
        }

        if (hover is not null)
        {
            var r = _buttons.First(b => ReferenceEquals(b.Item, hover)).Rect;
            var label = hover.Shortcut.Length > 0 ? $"{text(hover.TextKey)}  {hover.Shortcut}" : text(hover.TextKey);
            var size = S(12);
            var (tw, th) = p.Measure(label, size);
            float w = tw + S(16), h = th + S(8);
            var x = Math.Clamp(r.X + r.Width / 2f - w / 2, Bounds.X - S(110), Bounds.Right + S(110) - w);
            var y = Bounds.Y - h - S(6);
            p.RoundRect(x, y, w, h, S(6), Background, Border);
            p.Text(label, x + S(8), y + S(4), size, Foreground);
        }
    }
}
