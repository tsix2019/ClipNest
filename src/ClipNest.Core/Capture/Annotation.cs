namespace ClipNest.Core.Capture;

public enum ShapeKind
{
    Rectangle,
    Ellipse,
    Arrow,
    Line,
    Pen,
    Highlighter,
    Text,
    Step,
    Mosaic,
    Blur,
}

/// <param name="Color">0xAARRGGBB.</param>
/// <param name="Width">Stroke width in pixels; for mosaic the block size, for blur the radius.</param>
/// <param name="FontSize">Text and step-number size in pixels.</param>
public readonly record struct ShapeStyle(uint Color, int Width, int FontSize);

/// <summary>
/// One annotation. Treat shapes that are in an <see cref="AnnotationDocument"/> as read-only: change one by
/// <see cref="AnnotationDocument.Replace"/> with an edited <see cref="Clone"/>, so undo can restore the old one.
/// </summary>
public sealed class Shape
{
    public required ShapeKind Kind { get; init; }

    /// <summary>
    /// Two corners for rectangle / ellipse / mosaic / blur; start and end for line / arrow; the whole stroke for
    /// pen / highlighter; the top-left corner for text; the center for a step number.
    /// </summary>
    public List<PointI> Points { get; init; } = [];

    public ShapeStyle Style { get; set; }

    public string Text { get; set; } = "";

    /// <summary>Step number (1-based), set by the document.</summary>
    public int Number { get; set; }

    /// <summary>Measured text size, set by whoever renders it (estimated until then).</summary>
    public int TextWidth { get; set; }

    public int TextHeight { get; set; }

    /// <summary>Mosaic and blur change the pixels under them instead of drawing on top.</summary>
    public bool IsPixelEffect => Kind is ShapeKind.Mosaic or ShapeKind.Blur;

    public PointI Start => Points.Count > 0 ? Points[0] : default;

    public PointI End => Points.Count > 0 ? Points[^1] : default;

    public static int StepRadius(int fontSize) => Math.Max(10, fontSize * 3 / 4 + 4);

    public RectI Bounds
    {
        get
        {
            if (Points.Count == 0) return default;
            var pad = Math.Max(1, Style.Width / 2 + 1);
            switch (Kind)
            {
                case ShapeKind.Rectangle or ShapeKind.Ellipse:
                    return RectI.FromPoints(Start, End).Inflate(pad);
                case ShapeKind.Mosaic or ShapeKind.Blur:
                    return RectI.FromPoints(Start, End);
                case ShapeKind.Line:
                    return RectI.FromPoints(Start, End).Inflate(pad);
                case ShapeKind.Arrow:
                    return RectI.FromPoints(Start, End).Inflate(ArrowHeadLength(Style.Width));
                case ShapeKind.Text:
                {
                    var (w, h) = TextWidth > 0 ? (TextWidth, TextHeight) : EstimateText();
                    return new RectI(Start.X, Start.Y, Math.Max(w, 1), Math.Max(h, 1));
                }
                case ShapeKind.Step:
                {
                    var r = StepRadius(Style.FontSize);
                    return new RectI(Start.X - r, Start.Y - r, 2 * r + 1, 2 * r + 1);
                }
                default: // pen, highlighter
                    return RectI.Bounding(Points).Inflate(pad);
            }
        }
    }

    public static int ArrowHeadLength(int width) => Math.Max(10, width * 4 + 4);

    private (int, int) EstimateText()
    {
        var lines = Text.Split('\n');
        var longest = lines.Max(l => l.Sum(c => c > 0x2E80 ? 2 : 1));
        var size = Math.Max(8, Style.FontSize);
        return (Math.Max(size, longest * size * 6 / 10), lines.Length * size * 14 / 10);
    }

    public Shape Clone() => new()
    {
        Kind = Kind,
        Points = [.. Points],
        Style = Style,
        Text = Text,
        Number = Number,
        TextWidth = TextWidth,
        TextHeight = TextHeight,
    };

    /// <summary>A copy moved by (dx, dy).</summary>
    public Shape Translated(int dx, int dy)
    {
        var copy = Clone();
        for (var i = 0; i < copy.Points.Count; i++) copy.Points[i] = copy.Points[i].Offset(dx, dy);
        return copy;
    }

    /// <summary>True when <paramref name="p"/> is on the shape (lines and outlines) or inside it (filled kinds).</summary>
    public bool HitTest(PointI p, int tolerance)
    {
        if (Points.Count == 0) return false;
        var reach = tolerance + Style.Width / 2.0;
        switch (Kind)
        {
            case ShapeKind.Line or ShapeKind.Arrow:
                return DistanceToSegment(p, Start, End) <= reach;

            case ShapeKind.Pen or ShapeKind.Highlighter:
                if (Points.Count == 1) return PointI.Distance(p, Start) <= reach;
                for (var i = 1; i < Points.Count; i++)
                {
                    if (DistanceToSegment(p, Points[i - 1], Points[i]) <= reach) return true;
                }
                return false;

            case ShapeKind.Rectangle:
            {
                var r = RectI.FromPoints(Start, End);
                var outer = r.Inflate((int)Math.Ceiling(reach));
                var inner = r.Inflate(-(int)Math.Ceiling(reach));
                return outer.Contains(p) && (inner.IsEmpty || !inner.Contains(p));
            }

            case ShapeKind.Ellipse:
            {
                var r = RectI.FromPoints(Start, End);
                double a = r.Width / 2.0, b = r.Height / 2.0;
                if (a < 1 || b < 1) return RectI.FromPoints(Start, End).Inflate(tolerance).Contains(p);
                double cx = r.X + a - 0.5, cy = r.Y + b - 0.5;
                var d = Math.Sqrt(Math.Pow((p.X - cx) / a, 2) + Math.Pow((p.Y - cy) / b, 2));
                return Math.Abs(d - 1) * Math.Min(a, b) <= reach;
            }

            default: // text, step, mosaic, blur: anywhere inside
                return Bounds.Inflate(tolerance).Contains(p);
        }
    }

    public static double DistanceToSegment(PointI p, PointI a, PointI b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        var len2 = dx * dx + dy * dy;
        if (len2 == 0) return PointI.Distance(p, a);
        var t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2, 0, 1);
        double x = a.X + t * dx - p.X, y = a.Y + t * dy - p.Y;
        return Math.Sqrt(x * x + y * y);
    }

    /// <summary>
    /// The end point when Shift is held: lines and arrows snap to multiples of 45°, rectangles and ellipses become
    /// squares and circles.
    /// </summary>
    public static PointI Constrain(ShapeKind kind, PointI start, PointI end)
    {
        int dx = end.X - start.X, dy = end.Y - start.Y;
        if (kind is ShapeKind.Line or ShapeKind.Arrow)
        {
            var len = Math.Sqrt(dx * dx + dy * dy);
            if (len == 0) return end;
            var angle = Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4)) * (Math.PI / 4);
            return new PointI(start.X + (int)Math.Round(Math.Cos(angle) * len), start.Y + (int)Math.Round(Math.Sin(angle) * len));
        }
        if (kind is ShapeKind.Rectangle or ShapeKind.Ellipse or ShapeKind.Mosaic or ShapeKind.Blur)
        {
            var side = Math.Max(Math.Abs(dx), Math.Abs(dy));
            return new PointI(start.X + (dx < 0 ? -side : side), start.Y + (dy < 0 ? -side : side));
        }
        return end;
    }
}

/// <summary>The annotations on a screenshot, with undo/redo. Every change is one undo step.</summary>
public sealed class AnnotationDocument
{
    private List<Shape> _shapes = [];
    private readonly Stack<List<Shape>> _undo = new();
    private readonly Stack<List<Shape>> _redo = new();
    private Shape? _coalesceTarget;

    /// <summary>Raised after any change, undo or redo.</summary>
    public event Action? Changed;

    /// <summary>Bottom to top (drawing order).</summary>
    public IReadOnlyList<Shape> Shapes => _shapes;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public int NextNumber => _shapes.Where(s => s.Kind == ShapeKind.Step).Select(s => s.Number).DefaultIfEmpty(0).Max() + 1;

    /// <summary>Adds a shape on top. A step number gets the next number.</summary>
    public void Add(Shape shape)
    {
        if (shape.Kind == ShapeKind.Step) shape.Number = NextNumber;
        Commit([.. _shapes, shape]);
    }

    /// <summary>Adds several shapes as one undo step (auto-redact).</summary>
    public void AddRange(IEnumerable<Shape> shapes)
    {
        var added = shapes.ToList();
        if (added.Count == 0) return;
        var next = new List<Shape>(_shapes);
        foreach (var s in added)
        {
            if (s.Kind == ShapeKind.Step) s.Number = next.Where(x => x.Kind == ShapeKind.Step).Select(x => x.Number).DefaultIfEmpty(0).Max() + 1;
            next.Add(s);
        }
        Commit(next);
    }

    /// <summary>Removes a shape; later step numbers move down by one.</summary>
    public void Remove(Shape shape)
    {
        if (!_shapes.Contains(shape)) return;
        var next = new List<Shape>(_shapes.Count);
        foreach (var s in _shapes)
        {
            if (ReferenceEquals(s, shape)) continue;
            if (shape.Kind == ShapeKind.Step && s.Kind == ShapeKind.Step && s.Number > shape.Number)
            {
                var renumbered = s.Clone();
                renumbered.Number--;
                next.Add(renumbered);
            }
            else
            {
                next.Add(s);
            }
        }
        Commit(next);
    }

    /// <summary>Swaps a shape for an edited copy at the same place in the drawing order.</summary>
    /// <param name="coalesce">
    /// Merge with the previous replacement of the same shape into one undo step (wheel-resizing sends many).
    /// </param>
    public void Replace(Shape oldShape, Shape newShape, bool coalesce = false)
    {
        var i = _shapes.IndexOf(oldShape);
        if (i < 0) return;
        var next = new List<Shape>(_shapes) { [i] = newShape };
        if (coalesce && ReferenceEquals(_coalesceTarget, oldShape) && _undo.Count > 0)
        {
            _shapes = next;
            _redo.Clear();
            _coalesceTarget = newShape;
            Changed?.Invoke();
            return;
        }
        Commit(next);
        _coalesceTarget = coalesce ? newShape : null;
    }

    public void Clear()
    {
        if (_shapes.Count > 0) Commit([]);
    }

    public void Undo()
    {
        if (_undo.Count == 0) return;
        _coalesceTarget = null;
        _redo.Push(_shapes);
        _shapes = _undo.Pop();
        Changed?.Invoke();
    }

    public void Redo()
    {
        if (_redo.Count == 0) return;
        _coalesceTarget = null;
        _undo.Push(_shapes);
        _shapes = _redo.Pop();
        Changed?.Invoke();
    }

    /// <summary>The topmost shape at <paramref name="p"/>.</summary>
    public Shape? HitTest(PointI p, int tolerance)
    {
        for (var i = _shapes.Count - 1; i >= 0; i--)
        {
            if (_shapes[i].HitTest(p, tolerance)) return _shapes[i];
        }
        return null;
    }

    private void Commit(List<Shape> next)
    {
        _coalesceTarget = null;
        _undo.Push(_shapes);
        _redo.Clear();
        _shapes = next;
        Changed?.Invoke();
    }
}
