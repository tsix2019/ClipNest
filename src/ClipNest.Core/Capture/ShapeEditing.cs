namespace ClipNest.Core.Capture;

/// <summary>A draggable point on a selected shape.</summary>
public enum ShapeGrip
{
    /// <summary>The shape itself (move).</summary>
    Move,
    Start,
    End,
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,

    /// <summary>Text and step numbers: drag to change the font size.</summary>
    Size,
}

/// <summary>Sizes and grips of annotation shapes: what the wheel and the handles change.</summary>
public static class ShapeEditing
{
    /// <summary>
    /// The size a tool uses — stroke width, font size, mosaic block or blur radius — with its range, wheel step and the
    /// three quick presets shown in the style bar.
    /// </summary>
    public static (int Min, int Max, int Step, int[] Presets) SizeRange(ShapeKind kind) => kind switch
    {
        ShapeKind.Highlighter => (6, 60, 2, [12, 20, 32]),
        ShapeKind.Text => (10, 120, 2, [16, 24, 36]),
        ShapeKind.Step => (10, 80, 2, [16, 24, 36]),
        ShapeKind.Mosaic => (4, 60, 2, [8, 14, 24]),
        ShapeKind.Blur => (2, 40, 1, [4, 8, 16]),
        _ => (1, 30, 1, [2, 4, 8]),
    };

    public static int DefaultSize(ShapeKind kind) => SizeRange(kind).Presets[1];

    /// <summary>Font size for text and step numbers, otherwise the stroke width / effect strength.</summary>
    public static bool SizeIsFont(ShapeKind kind) => kind is ShapeKind.Text or ShapeKind.Step;

    public static int SizeOf(Shape s) => SizeIsFont(s.Kind) ? s.Style.FontSize : s.Style.Width;

    public static int Clamp(ShapeKind kind, int size)
    {
        var (min, max, _, _) = SizeRange(kind);
        return Math.Clamp(size, min, max);
    }

    /// <summary>The size after <paramref name="notches"/> wheel steps (positive = bigger).</summary>
    public static int Step(ShapeKind kind, int size, int notches) => Clamp(kind, size + notches * SizeRange(kind).Step);

    /// <summary>A copy of <paramref name="s"/> with another size (text is re-measured by whoever draws it).</summary>
    public static Shape WithSize(Shape s, int size)
    {
        var copy = s.Clone();
        size = Clamp(s.Kind, size);
        copy.Style = SizeIsFont(s.Kind) ? s.Style with { FontSize = size } : s.Style with { Width = size };
        if (s.Kind == ShapeKind.Text) copy.TextWidth = copy.TextHeight = 0;
        return copy;
    }

    /// <summary>The handles shown on a selected shape.</summary>
    public static IReadOnlyList<(ShapeGrip Grip, PointI At)> Grips(Shape s)
    {
        if (s.Points.Count == 0) return [];
        switch (s.Kind)
        {
            case ShapeKind.Line or ShapeKind.Arrow:
                return [(ShapeGrip.Start, s.Start), (ShapeGrip.End, s.End)];
            case ShapeKind.Rectangle or ShapeKind.Ellipse or ShapeKind.Mosaic or ShapeKind.Blur:
            {
                var r = RectI.FromPoints(s.Start, s.End);
                return
                [
                    (ShapeGrip.TopLeft, new PointI(r.X, r.Y)), (ShapeGrip.TopRight, new PointI(r.Right - 1, r.Y)),
                    (ShapeGrip.BottomLeft, new PointI(r.X, r.Bottom - 1)), (ShapeGrip.BottomRight, new PointI(r.Right - 1, r.Bottom - 1)),
                ];
            }
            case ShapeKind.Text or ShapeKind.Step:
            {
                var b = s.Bounds;
                return [(ShapeGrip.Size, new PointI(b.Right - 1, b.Bottom - 1))];
            }
            default:
                return [];
        }
    }

    /// <summary>The grip of <paramref name="s"/> within <paramref name="radius"/> of <paramref name="p"/>.</summary>
    public static ShapeGrip? GripAt(Shape s, PointI p, int radius)
    {
        foreach (var (grip, at) in Grips(s))
        {
            if (Math.Abs(at.X - p.X) <= radius && Math.Abs(at.Y - p.Y) <= radius) return grip;
        }
        return null;
    }

    /// <summary>
    /// The shape after dragging <paramref name="grip"/> from <paramref name="from"/> to <paramref name="to"/>.
    /// <paramref name="constrain"/> (Shift) keeps 45° lines and square boxes.
    /// </summary>
    public static Shape Drag(Shape original, ShapeGrip grip, PointI from, PointI to, bool constrain)
    {
        switch (grip)
        {
            case ShapeGrip.Move:
                return original.Translated(to.X - from.X, to.Y - from.Y);

            case ShapeGrip.Start or ShapeGrip.End:
            {
                var copy = original.Clone();
                var fixedEnd = grip == ShapeGrip.Start ? original.End : original.Start;
                var moved = constrain ? Shape.Constrain(original.Kind, fixedEnd, to) : to;
                if (grip == ShapeGrip.Start) copy.Points[0] = moved;
                else copy.Points[^1] = moved;
                return copy;
            }

            case ShapeGrip.TopLeft or ShapeGrip.TopRight or ShapeGrip.BottomLeft or ShapeGrip.BottomRight:
            {
                var r = RectI.FromPoints(original.Start, original.End);
                var opposite = grip switch
                {
                    ShapeGrip.TopLeft => new PointI(r.Right - 1, r.Bottom - 1),
                    ShapeGrip.TopRight => new PointI(r.X, r.Bottom - 1),
                    ShapeGrip.BottomLeft => new PointI(r.Right - 1, r.Y),
                    _ => new PointI(r.X, r.Y),
                };
                var corner = constrain ? Shape.Constrain(original.Kind, opposite, to) : to;
                var copy = original.Clone();
                copy.Points.Clear();
                copy.Points.Add(opposite);
                copy.Points.Add(corner);
                return copy;
            }

            default: // Size: text and step numbers grow with the drag
            {
                var b = original.Bounds;
                double factor;
                if (original.Kind == ShapeKind.Step)
                {
                    var r0 = Shape.StepRadius(original.Style.FontSize);
                    var r1 = Math.Max(Math.Abs(to.X - original.Start.X), Math.Abs(to.Y - original.Start.Y));
                    factor = (double)r1 / Math.Max(1, r0);
                }
                else
                {
                    factor = (double)(to.Y - b.Y + 1) / Math.Max(1, b.Height);
                }
                return WithSize(original, (int)Math.Round(original.Style.FontSize * factor));
            }
        }
    }
}
