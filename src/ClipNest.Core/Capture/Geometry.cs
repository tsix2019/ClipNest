namespace ClipNest.Core.Capture;

/// <summary>A point in physical pixels on the virtual desktop.</summary>
public readonly record struct PointI(int X, int Y)
{
    public PointI Offset(int dx, int dy) => new(X + dx, Y + dy);

    public static double Distance(PointI a, PointI b) => Math.Sqrt(Square(a.X - b.X) + Square(a.Y - b.Y));

    private static double Square(double v) => v * v;
}

/// <summary>An axis-aligned rectangle in physical pixels. Right and Bottom are exclusive.</summary>
public readonly record struct RectI(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool IsEmpty => Width <= 0 || Height <= 0;
    public PointI Center => new(X + Width / 2, Y + Height / 2);

    public bool Contains(PointI p) => p.X >= X && p.X < Right && p.Y >= Y && p.Y < Bottom;

    public bool Contains(RectI r) => r.X >= X && r.Y >= Y && r.Right <= Right && r.Bottom <= Bottom;

    public RectI Intersect(RectI o)
    {
        var x = Math.Max(X, o.X);
        var y = Math.Max(Y, o.Y);
        var r = Math.Min(Right, o.Right);
        var b = Math.Min(Bottom, o.Bottom);
        return r <= x || b <= y ? default : new RectI(x, y, r - x, b - y);
    }

    public RectI Union(RectI o)
    {
        if (IsEmpty) return o;
        if (o.IsEmpty) return this;
        var x = Math.Min(X, o.X);
        var y = Math.Min(Y, o.Y);
        return new RectI(x, y, Math.Max(Right, o.Right) - x, Math.Max(Bottom, o.Bottom) - y);
    }

    public RectI Inflate(int d) => new(X - d, Y - d, Width + 2 * d, Height + 2 * d);

    public RectI Offset(int dx, int dy) => this with { X = X + dx, Y = Y + dy };

    /// <summary>The rectangle spanned by two corner points, both included (a click gives a 1×1 rectangle).</summary>
    public static RectI FromPoints(PointI a, PointI b)
    {
        var x = Math.Min(a.X, b.X);
        var y = Math.Min(a.Y, b.Y);
        return new RectI(x, y, Math.Abs(a.X - b.X) + 1, Math.Abs(a.Y - b.Y) + 1);
    }

    /// <summary>Smallest rectangle containing all points (each point is one pixel).</summary>
    public static RectI Bounding(IEnumerable<PointI> points)
    {
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        foreach (var p in points)
        {
            minX = Math.Min(minX, p.X);
            minY = Math.Min(minY, p.Y);
            maxX = Math.Max(maxX, p.X);
            maxY = Math.Max(maxY, p.Y);
        }
        return minX == int.MaxValue ? default : new RectI(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    public override string ToString() => $"{X},{Y} {Width}×{Height}";
}
