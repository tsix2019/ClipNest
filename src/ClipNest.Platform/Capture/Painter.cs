using System.Runtime.InteropServices;
using ClipNest.Core;
using ClipNest.Core.Capture;
using static ClipNest.Platform.Native.Gdiplus;

namespace ClipNest.Platform.Capture;

/// <summary>A point with fractional coordinates (GDI+ PointF layout).</summary>
[StructLayout(LayoutKind.Sequential)]
public record struct PointF(float X, float Y);

/// <summary>A rectangle with fractional coordinates (GDI+ RectF layout).</summary>
[StructLayout(LayoutKind.Sequential)]
public record struct RectF(float X, float Y, float Width, float Height);

/// <summary>Antialiased drawing on an HDC through GDI+ (flat API). Colors are 0xAARRGGBB.</summary>
public sealed unsafe class Painter : IDisposable
{
    public const string TextFamily = "Microsoft YaHei UI";
    public const string FallbackFamily = "Segoe UI";

    private static readonly Lock StartGate = new();
    private static bool _started;
    private static readonly Dictionary<(string, int, bool), nint> Fonts = [];
    private static nint _format;
    private static string? _iconFamily;

    private nint _graphics;

    public Painter(nint hdc)
    {
        EnsureStarted();
        GdipCreateFromHDC(hdc, out _graphics);
        GdipSetSmoothingMode(_graphics, SmoothingModeAntiAlias);
        GdipSetPixelOffsetMode(_graphics, PixelOffsetModeHalf);
        GdipSetTextRenderingHint(_graphics, TextRenderingHintAntiAliasGridFit);
    }

    /// <summary>Segoe Fluent Icons on Windows 11, Segoe MDL2 Assets on Windows 10.</summary>
    public static string IconFamily
    {
        get
        {
            if (_iconFamily is not null) return _iconFamily;
            EnsureStarted();
            _iconFamily = FamilyExists("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
            return _iconFamily;
        }
    }

    /// <summary>Starts GDI+ and loads the fonts the capture overlay uses, so the first screenshot opens faster.</summary>
    public static void Warm()
    {
        using var surface = new DibSurface(8, 8);
        using var p = new Painter(surface.Hdc);
        p.Measure("Ag 截图", 12);
        p.Measure("Ag", 12, family: FallbackFamily);
        _ = IconFamily;
    }

    private static void EnsureStarted()
    {
        lock (StartGate)
        {
            if (_started) return;
            var input = new StartupInput { GdiplusVersion = 1 };
            var status = GdiplusStartup(out _, in input, 0);
            if (status != 0) throw new InvalidOperationException($"GdiplusStartup failed: {status}");
            GdipCreateStringFormat(StringFormatFlagsNoClip, 0, out _format);
            _started = true;
        }
    }

    private static bool FamilyExists(string name)
    {
        if (GdipCreateFontFamilyFromName(name, 0, out var family) != 0 || family == 0) return false;
        GdipDeleteFontFamily(family);
        return true;
    }

    private static nint Font(string family, int sizePx, bool bold)
    {
        var key = (family, sizePx, bold);
        lock (Fonts)
        {
            if (Fonts.TryGetValue(key, out var font)) return font;
            if (GdipCreateFontFamilyFromName(family, 0, out var fam) != 0 || fam == 0)
                GdipCreateFontFamilyFromName(FallbackFamily, 0, out fam);
            GdipCreateFont(fam, Math.Max(1, sizePx), bold ? FontStyleBold : FontStyleRegular, UnitPixel, out font);
            GdipDeleteFontFamily(fam);
            Fonts[key] = font;
            return font;
        }
    }

    public void Clip(RectI r) => GdipSetClipRectI(_graphics, r.X, r.Y, r.Width, r.Height, CombineModeReplace);

    public void ResetClip() => GdipResetClip(_graphics);

    private static nint Pen(uint argb, float width, bool roundCaps = true, bool dashed = false)
    {
        GdipCreatePen1(argb, Math.Max(0.5f, width), UnitPixel, out var pen);
        if (roundCaps)
        {
            GdipSetPenStartCap(pen, LineCapRound);
            GdipSetPenEndCap(pen, LineCapRound);
            GdipSetPenLineJoin(pen, LineJoinRound);
        }
        if (dashed) GdipSetPenDashStyle(pen, 1);
        return pen;
    }

    private static nint Brush(uint argb)
    {
        GdipCreateSolidFill(argb, out var brush);
        return brush;
    }

    public void Line(float x1, float y1, float x2, float y2, uint argb, float width, bool roundCaps = true)
    {
        var pen = Pen(argb, width, roundCaps);
        GdipDrawLine(_graphics, pen, x1, y1, x2, y2);
        GdipDeletePen(pen);
    }

    public void Polyline(ReadOnlySpan<PointF> points, uint argb, float width)
    {
        if (points.Length == 0) return;
        if (points.Length == 1)
        {
            FillEllipse(points[0].X - width / 2, points[0].Y - width / 2, width, width, argb);
            return;
        }
        var pen = Pen(argb, width);
        fixed (PointF* p = points) GdipDrawLines(_graphics, pen, p, points.Length);
        GdipDeletePen(pen);
    }

    public void Rect(float x, float y, float w, float h, uint argb, float width, bool dashed = false)
    {
        var pen = Pen(argb, width, roundCaps: false, dashed);
        GdipSetPenLineJoin(pen, LineJoinRound);
        GdipDrawRectangle(_graphics, pen, x, y, w, h);
        GdipDeletePen(pen);
    }

    public void FillRect(float x, float y, float w, float h, uint argb)
    {
        var brush = Brush(argb);
        GdipFillRectangle(_graphics, brush, x, y, w, h);
        GdipDeleteBrush(brush);
    }

    public void FillRect(RectI r, uint argb) => FillRect(r.X, r.Y, r.Width, r.Height, argb);

    public void Ellipse(float x, float y, float w, float h, uint argb, float width)
    {
        var pen = Pen(argb, width);
        GdipDrawEllipse(_graphics, pen, x, y, w, h);
        GdipDeletePen(pen);
    }

    public void FillEllipse(float x, float y, float w, float h, uint argb)
    {
        var brush = Brush(argb);
        GdipFillEllipse(_graphics, brush, x, y, w, h);
        GdipDeleteBrush(brush);
    }

    public void FillPolygon(ReadOnlySpan<PointF> points, uint argb)
    {
        var brush = Brush(argb);
        fixed (PointF* p = points) GdipFillPolygon(_graphics, brush, p, points.Length, FillModeAlternate);
        GdipDeleteBrush(brush);
    }

    /// <summary>A rounded rectangle, filled and/or outlined (0 = skip).</summary>
    public void RoundRect(float x, float y, float w, float h, float radius, uint fill, uint stroke = 0, float strokeWidth = 1)
    {
        var d = Math.Min(radius * 2, Math.Min(w, h));
        GdipCreatePath(FillModeAlternate, out var path);
        if (d <= 0)
        {
            GdipAddPathArc(path, x, y, 0.01f, 0.01f, 180, 90);
            GdipAddPathArc(path, x + w, y, 0.01f, 0.01f, 270, 90);
            GdipAddPathArc(path, x + w, y + h, 0.01f, 0.01f, 0, 90);
            GdipAddPathArc(path, x, y + h, 0.01f, 0.01f, 90, 90);
        }
        else
        {
            GdipAddPathArc(path, x, y, d, d, 180, 90);
            GdipAddPathArc(path, x + w - d, y, d, d, 270, 90);
            GdipAddPathArc(path, x + w - d, y + h - d, d, d, 0, 90);
            GdipAddPathArc(path, x, y + h - d, d, d, 90, 90);
        }
        GdipClosePathFigure(path);
        if (fill != 0)
        {
            var brush = Brush(fill);
            GdipFillPath(_graphics, brush, path);
            GdipDeleteBrush(brush);
        }
        if (stroke != 0)
        {
            var pen = Pen(stroke, strokeWidth, roundCaps: false);
            GdipDrawPath(_graphics, pen, path);
            GdipDeletePen(pen);
        }
        GdipDeletePath(path);
    }

    /// <summary>Draws text with its top-left at (x, y); lines split on '\n'.</summary>
    public void Text(string text, float x, float y, int sizePx, uint argb, bool bold = false, string family = TextFamily)
    {
        if (text.Length == 0) return;
        var brush = Brush(argb);
        var layout = new RectF(x, y, 0, 0);
        fixed (char* t = text) GdipDrawString(_graphics, t, text.Length, Font(family, sizePx, bold), in layout, _format, brush);
        GdipDeleteBrush(brush);
    }

    /// <summary>Draws text centered in a box (single line).</summary>
    public void TextCentered(string text, RectF box, int sizePx, uint argb, bool bold = false, string family = TextFamily)
    {
        if (text.Length == 0) return;
        var (w, h) = Measure(text, sizePx, bold, family);
        Text(text, box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, sizePx, argb, bold, family);
    }

    /// <summary>Draws text wrapped inside <paramref name="box"/>.</summary>
    public void TextWrapped(string text, RectF box, int sizePx, uint argb, string family = TextFamily)
    {
        if (text.Length == 0) return;
        var brush = Brush(argb);
        fixed (char* t = text) GdipDrawString(_graphics, t, text.Length, Font(family, sizePx, false), in box, _format, brush);
        GdipDeleteBrush(brush);
    }

    /// <summary>Size of <paramref name="text"/> wrapped at <paramref name="maxWidth"/>.</summary>
    public (float Width, float Height) MeasureWrapped(string text, int sizePx, float maxWidth, string family = TextFamily)
    {
        if (text.Length == 0) text = " ";
        var layout = new RectF(0, 0, maxWidth, 0);
        RectF bounds;
        fixed (char* t = text)
            GdipMeasureString(_graphics, t, text.Length, Font(family, sizePx, false), in layout, _format, out bounds, out _, out _);
        return (bounds.Width, bounds.Height);
    }

    public (float Width, float Height) Measure(string text, int sizePx, bool bold = false, string family = TextFamily)
    {
        if (text.Length == 0) text = " ";
        var layout = new RectF(0, 0, 0, 0);
        RectF bounds;
        fixed (char* t = text)
            GdipMeasureString(_graphics, t, text.Length, Font(family, sizePx, bold), in layout, _format, out bounds, out _, out _);
        return (bounds.Width, bounds.Height);
    }

    public void Dispose()
    {
        if (_graphics == 0) return;
        GdipDeleteGraphics(_graphics);
        _graphics = 0;
    }
}

/// <summary>Draws annotation shapes. Mosaic and blur are pixel effects (see <see cref="PixelEffects"/>), not drawn here.</summary>
public static class AnnotationRenderer
{
    /// <summary>Draws <paramref name="shape"/> moved by (dx, dy) (screen → surface coordinates).</summary>
    public static void Draw(Painter p, Shape shape, int dx, int dy)
    {
        if (shape.Points.Count == 0) return;
        var s = shape.Style;
        float sx = shape.Start.X + dx, sy = shape.Start.Y + dy, ex = shape.End.X + dx, ey = shape.End.Y + dy;
        switch (shape.Kind)
        {
            case ShapeKind.Rectangle:
            {
                var r = RectI.FromPoints(shape.Start, shape.End);
                p.Rect(r.X + dx, r.Y + dy, r.Width - 1, r.Height - 1, s.Color, s.Width);
                break;
            }
            case ShapeKind.Ellipse:
            {
                var r = RectI.FromPoints(shape.Start, shape.End);
                p.Ellipse(r.X + dx, r.Y + dy, r.Width - 1, r.Height - 1, s.Color, s.Width);
                break;
            }
            case ShapeKind.Line:
                p.Line(sx, sy, ex, ey, s.Color, s.Width);
                break;
            case ShapeKind.Arrow:
                DrawArrow(p, sx, sy, ex, ey, s.Color, s.Width);
                break;
            case ShapeKind.Pen:
                p.Polyline(ToPoints(shape, dx, dy), s.Color, s.Width);
                break;
            case ShapeKind.Highlighter:
                p.Polyline(ToPoints(shape, dx, dy), (s.Color & 0x00FFFFFF) | 0x66000000, s.Width);
                break;
            case ShapeKind.Text:
                Measure(p, shape);
                p.Text(shape.Text, sx, sy, s.FontSize, s.Color);
                break;
            case ShapeKind.Step:
            {
                var r = Shape.StepRadius(s.FontSize);
                p.FillEllipse(sx - r, sy - r, 2 * r + 1, 2 * r + 1, s.Color);
                var text = shape.Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var textColor = ColorMath.PrefersDarkText(s.Color) ? 0xFF000000u : 0xFFFFFFFFu;
                p.TextCentered(text, new RectF(sx - r, sy - r, 2 * r + 1, 2 * r + 1), Math.Max(8, s.FontSize * 3 / 4), textColor, bold: true);
                break;
            }
        }
    }

    /// <summary>Stores the rendered text size on the shape (used for hit testing and bounds).</summary>
    public static void Measure(Painter p, Shape shape)
    {
        if (shape.Kind != ShapeKind.Text) return;
        var (w, h) = p.Measure(shape.Text.Length == 0 ? " " : shape.Text, shape.Style.FontSize);
        shape.TextWidth = (int)Math.Ceiling(w);
        shape.TextHeight = (int)Math.Ceiling(h);
    }

    private static PointF[] ToPoints(Shape shape, int dx, int dy)
    {
        var pts = new PointF[shape.Points.Count];
        for (var i = 0; i < pts.Length; i++) pts[i] = new(shape.Points[i].X + dx, shape.Points[i].Y + dy);
        return pts;
    }

    /// <summary>A shaft that ends inside a solid triangular head.</summary>
    public static void DrawArrow(Painter p, float sx, float sy, float ex, float ey, uint color, int width)
    {
        float vx = ex - sx, vy = ey - sy;
        var len = MathF.Sqrt(vx * vx + vy * vy);
        if (len < 1) return;
        float ux = vx / len, uy = vy / len;
        var head = Math.Min(Shape.ArrowHeadLength(width), len);
        var half = head * 0.45f;
        float bx = ex - ux * head, by = ey - uy * head; // head base center
        p.Line(sx, sy, ex - ux * head * 0.6f, ey - uy * head * 0.6f, color, width);
        Span<PointF> tri =
        [
            new(ex, ey),
            new(bx - uy * half, by + ux * half),
            new(bx + uy * half, by - ux * half),
        ];
        p.FillPolygon(tri, color);
    }
}
