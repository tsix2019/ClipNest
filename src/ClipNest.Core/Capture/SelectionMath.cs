namespace ClipNest.Core.Capture;

/// <summary>What part of a selection the mouse is on.</summary>
public enum Handle
{
    None,
    Move,
    TopLeft,
    Top,
    TopRight,
    Right,
    BottomRight,
    Bottom,
    BottomLeft,
    Left,
}

public enum NudgeMode
{
    /// <summary>Arrow keys: move the selection.</summary>
    Move,

    /// <summary>Ctrl + arrow: push the edge in that direction outwards.</summary>
    Grow,

    /// <summary>Shift + arrow: pull the opposite edge in, towards that direction.</summary>
    Shrink,
}

/// <summary>Selection rectangle editing: hit testing, dragging handles, keyboard nudging.</summary>
public static class SelectionMath
{
    /// <param name="grip">Half the size of a handle's hit area, in pixels.</param>
    public static Handle HitTest(RectI sel, PointI p, int grip)
    {
        if (sel.IsEmpty) return Handle.None;
        int l = sel.X, t = sel.Y, r = sel.Right - 1, b = sel.Bottom - 1;
        bool nearL = Math.Abs(p.X - l) <= grip, nearR = Math.Abs(p.X - r) <= grip;
        bool nearT = Math.Abs(p.Y - t) <= grip, nearB = Math.Abs(p.Y - b) <= grip;
        bool inX = p.X >= l - grip && p.X <= r + grip, inY = p.Y >= t - grip && p.Y <= b + grip;
        if (!inX || !inY) return Handle.None;

        if (nearT && nearL) return Handle.TopLeft;
        if (nearT && nearR) return Handle.TopRight;
        if (nearB && nearL) return Handle.BottomLeft;
        if (nearB && nearR) return Handle.BottomRight;
        if (nearT) return Handle.Top;
        if (nearB) return Handle.Bottom;
        if (nearL) return Handle.Left;
        if (nearR) return Handle.Right;
        return sel.Contains(p) ? Handle.Move : Handle.None;
    }

    /// <summary>
    /// The selection after dragging <paramref name="handle"/> from <paramref name="from"/> to <paramref name="to"/>,
    /// starting from <paramref name="start"/>. Dragging an edge past the opposite one flips the rectangle.
    /// </summary>
    public static RectI Resize(RectI start, Handle handle, PointI from, PointI to, RectI bounds)
    {
        int dx = to.X - from.X, dy = to.Y - from.Y;
        if (handle == Handle.Move)
        {
            var x = Math.Clamp(start.X + dx, bounds.X, Math.Max(bounds.X, bounds.Right - start.Width));
            var y = Math.Clamp(start.Y + dy, bounds.Y, Math.Max(bounds.Y, bounds.Bottom - start.Height));
            return start with { X = x, Y = y };
        }

        // Work with inclusive edges so a flip keeps the pixel under the mouse.
        int l = start.X, t = start.Y, r = start.Right - 1, b = start.Bottom - 1;
        if (handle is Handle.Left or Handle.TopLeft or Handle.BottomLeft) l += dx;
        if (handle is Handle.Right or Handle.TopRight or Handle.BottomRight) r += dx;
        if (handle is Handle.Top or Handle.TopLeft or Handle.TopRight) t += dy;
        if (handle is Handle.Bottom or Handle.BottomLeft or Handle.BottomRight) b += dy;
        return Clamp(RectI.FromPoints(new PointI(l, t), new PointI(r, b)), bounds);
    }

    /// <summary>
    /// <see cref="Resize"/> that keeps <paramref name="start"/>'s proportions (Shift while dragging a corner): the
    /// corner follows the mouse along the diagonal, the opposite corner stays put. Edges and moves are unchanged.
    /// </summary>
    public static RectI ResizeKeepingAspect(RectI start, Handle handle, PointI from, PointI to, RectI bounds)
    {
        if (handle is not (Handle.TopLeft or Handle.TopRight or Handle.BottomLeft or Handle.BottomRight) || start.IsEmpty)
            return Resize(start, handle, from, to, bounds);
        int l = start.X, t = start.Y, r = start.Right - 1, b = start.Bottom - 1;
        var (fixedPoint, corner) = handle switch
        {
            Handle.TopLeft => (new PointI(r, b), new PointI(l, t)),
            Handle.TopRight => (new PointI(l, b), new PointI(r, t)),
            Handle.BottomLeft => (new PointI(r, t), new PointI(l, b)),
            _ => (new PointI(l, t), new PointI(r, b)),
        };
        // Where the dragged corner would go, relative to the fixed one.
        var dx = corner.X + (to.X - from.X) - fixedPoint.X;
        var dy = corner.Y + (to.Y - from.Y) - fixedPoint.Y;
        var sx = dx != 0 ? Math.Sign(dx) : Math.Sign(corner.X - fixedPoint.X) is var a && a != 0 ? a : 1;
        var sy = dy != 0 ? Math.Sign(dy) : Math.Sign(corner.Y - fixedPoint.Y) is var c && c != 0 ? c : 1;
        var aspect = (double)start.Width / start.Height;
        int w = Math.Abs(dx) + 1, h = Math.Abs(dy) + 1;
        // The larger of the two proportional boxes, so the corner always reaches the mouse.
        if (w / aspect >= h) h = Math.Max(1, (int)Math.Round(w / aspect));
        else w = Math.Max(1, (int)Math.Round(h * aspect));
        var moved = new PointI(fixedPoint.X + sx * (w - 1), fixedPoint.Y + sy * (h - 1));
        return Clamp(RectI.FromPoints(fixedPoint, moved), bounds);
    }

    /// <summary>A square from <paramref name="anchor"/> towards <paramref name="to"/> (Shift while drawing a selection).</summary>
    public static RectI Square(PointI anchor, PointI to)
    {
        var side = Math.Max(Math.Abs(to.X - anchor.X), Math.Abs(to.Y - anchor.Y));
        var corner = new PointI(anchor.X + (to.X < anchor.X ? -side : side), anchor.Y + (to.Y < anchor.Y ? -side : side));
        return RectI.FromPoints(anchor, corner);
    }

    public static RectI Nudge(RectI sel, int dx, int dy, NudgeMode mode, RectI bounds)
    {
        switch (mode)
        {
            case NudgeMode.Move:
                return Resize(sel, Handle.Move, default, new PointI(dx, dy), bounds);

            case NudgeMode.Grow:
            {
                int l = sel.X, t = sel.Y, r = sel.Right, b = sel.Bottom;
                if (dx < 0) l += dx; else r += dx;
                if (dy < 0) t += dy; else b += dy;
                return Clamp(new RectI(l, t, r - l, b - t), bounds);
            }

            default:
            {
                // Shrink towards the arrow: the opposite edge moves in; never below 1×1.
                int l = sel.X, t = sel.Y, r = sel.Right, b = sel.Bottom;
                if (dx > 0) l = Math.Min(l + dx, r - 1); else if (dx < 0) r = Math.Max(r + dx, l + 1);
                if (dy > 0) t = Math.Min(t + dy, b - 1); else if (dy < 0) b = Math.Max(b + dy, t + 1);
                return new RectI(l, t, r - l, b - t);
            }
        }
    }

    /// <summary>The part of <paramref name="r"/> inside <paramref name="bounds"/> (at least 1×1 when they touch).</summary>
    public static RectI Clamp(RectI r, RectI bounds)
    {
        var c = r.Intersect(bounds);
        return c.IsEmpty ? new RectI(Math.Clamp(r.X, bounds.X, bounds.Right - 1), Math.Clamp(r.Y, bounds.Y, bounds.Bottom - 1), 1, 1) : c;
    }

    /// <summary>Win32 cursor id (IDC_*) for a handle.</summary>
    public static int CursorFor(Handle h) => h switch
    {
        Handle.TopLeft or Handle.BottomRight => 32642, // IDC_SIZENWSE
        Handle.TopRight or Handle.BottomLeft => 32643, // IDC_SIZENESW
        Handle.Left or Handle.Right => 32644,          // IDC_SIZEWE
        Handle.Top or Handle.Bottom => 32645,          // IDC_SIZENS
        Handle.Move => 32646,                          // IDC_SIZEALL
        _ => 32515,                                    // IDC_CROSS
    };
}

/// <summary>Where the toolbar goes: below the selection, else above, else inside its bottom edge.</summary>
public static class ToolbarPlacement
{
    public static PointI Place(RectI sel, int width, int height, RectI screen, int gap)
    {
        var x = Math.Clamp(sel.Right - width, screen.X + gap, Math.Max(screen.X + gap, screen.Right - width - gap));
        if (sel.Bottom + gap + height <= screen.Bottom) return new PointI(x, sel.Bottom + gap);
        if (sel.Y - gap - height >= screen.Y) return new PointI(x, sel.Y - gap - height);
        var y = Math.Clamp(sel.Bottom - gap - height, screen.Y + gap, Math.Max(screen.Y + gap, screen.Bottom - height - gap));
        return new PointI(x, y);
    }
}

/// <summary>Earlier selections: <c>R</c> takes the last one, <c>,</c> / <c>.</c> step through them.</summary>
public sealed class RegionHistory(int capacity)
{
    private readonly List<RectI> _items = []; // newest last
    private int _cursor = -1;

    public int Count => _items.Count;

    public RectI? Last => _items.Count == 0 ? null : _items[^1];

    public void Add(RectI r)
    {
        if (r.IsEmpty) return;
        _items.Remove(r);
        _items.Add(r);
        if (_items.Count > capacity) _items.RemoveAt(0);
        ResetCursor();
    }

    /// <summary>delta −1 = older (<c>,</c>), +1 = newer (<c>.</c>). The first step back gives the newest.</summary>
    public RectI? Step(int delta)
    {
        if (_items.Count == 0) return null;
        _cursor = _cursor < 0
            ? (delta < 0 ? _items.Count - 1 : 0)
            : Math.Clamp(_cursor + delta, 0, _items.Count - 1);
        return _items[_cursor];
    }

    public void ResetCursor() => _cursor = -1;
}
