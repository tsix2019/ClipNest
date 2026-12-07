using ClipNest.Core.Capture;

namespace ClipNest.Core.Tests;

public class GeometryTests
{
    [Fact]
    public void FromPoints_includes_both_corners_in_any_order()
    {
        Assert.Equal(new RectI(10, 20, 6, 11), RectI.FromPoints(new PointI(15, 30), new PointI(10, 20)));
        Assert.Equal(new RectI(5, 5, 1, 1), RectI.FromPoints(new PointI(5, 5), new PointI(5, 5)));
    }

    [Fact]
    public void Intersect_and_union()
    {
        var a = new RectI(0, 0, 10, 10);
        var b = new RectI(5, 5, 10, 10);
        Assert.Equal(new RectI(5, 5, 5, 5), a.Intersect(b));
        Assert.Equal(new RectI(0, 0, 15, 15), a.Union(b));
        Assert.True(a.Intersect(new RectI(20, 20, 5, 5)).IsEmpty);
        Assert.Equal(b, default(RectI).Union(b));
    }

    [Fact]
    public void Contains_excludes_right_and_bottom()
    {
        var r = new RectI(0, 0, 10, 10);
        Assert.True(r.Contains(new PointI(9, 9)));
        Assert.False(r.Contains(new PointI(10, 9)));
        Assert.True(r.Contains(new RectI(2, 2, 8, 8)));
        Assert.False(r.Contains(new RectI(2, 2, 9, 8)));
    }

    [Fact]
    public void Bounding_box_of_points()
    {
        Assert.Equal(new RectI(1, 2, 5, 7), RectI.Bounding([new PointI(1, 8), new PointI(5, 2), new PointI(3, 4)]));
        Assert.True(RectI.Bounding([]).IsEmpty);
    }
}

public class SelectionMathTests
{
    private static readonly RectI Screen = new(0, 0, 1000, 800);
    private static readonly RectI Sel = new(100, 100, 200, 100); // inclusive edges 100..299, 100..199

    [Theory]
    [InlineData(100, 100, Handle.TopLeft)]
    [InlineData(299, 100, Handle.TopRight)]
    [InlineData(100, 199, Handle.BottomLeft)]
    [InlineData(299, 199, Handle.BottomRight)]
    [InlineData(200, 101, Handle.Top)]
    [InlineData(200, 198, Handle.Bottom)]
    [InlineData(102, 150, Handle.Left)]
    [InlineData(297, 150, Handle.Right)]
    [InlineData(200, 150, Handle.Move)]
    [InlineData(50, 50, Handle.None)]
    [InlineData(200, 210, Handle.None)]
    public void HitTest(int x, int y, Handle expected) =>
        Assert.Equal(expected, SelectionMath.HitTest(Sel, new PointI(x, y), 4));

    [Fact]
    public void HitTest_on_empty_selection_is_none() =>
        Assert.Equal(Handle.None, SelectionMath.HitTest(default, new PointI(0, 0), 4));

    [Fact]
    public void Resize_bottom_right_grows()
    {
        var r = SelectionMath.Resize(Sel, Handle.BottomRight, new PointI(299, 199), new PointI(349, 219), Screen);
        Assert.Equal(new RectI(100, 100, 250, 120), r);
    }

    [Fact]
    public void Resize_left_edge_past_right_edge_flips()
    {
        var r = SelectionMath.Resize(Sel, Handle.Left, new PointI(100, 150), new PointI(350, 150), Screen);
        Assert.Equal(new RectI(299, 100, 52, 100), r);
    }

    [Fact]
    public void Resize_top_only_changes_top()
    {
        var r = SelectionMath.Resize(Sel, Handle.Top, new PointI(200, 100), new PointI(500, 80), Screen);
        Assert.Equal(new RectI(100, 80, 200, 120), r);
    }

    [Fact]
    public void Move_is_clamped_to_the_screen()
    {
        var r = SelectionMath.Resize(Sel, Handle.Move, new PointI(200, 150), new PointI(2000, -500), Screen);
        Assert.Equal(new RectI(800, 0, 200, 100), r);
    }

    [Fact]
    public void Resize_is_clamped_to_the_screen()
    {
        var r = SelectionMath.Resize(Sel, Handle.BottomRight, new PointI(299, 199), new PointI(5000, 5000), Screen);
        Assert.Equal(new RectI(100, 100, 900, 700), r);
    }

    [Fact]
    public void Nudge_move()
    {
        Assert.Equal(new RectI(101, 100, 200, 100), SelectionMath.Nudge(Sel, 1, 0, NudgeMode.Move, Screen));
        Assert.Equal(new RectI(100, 99, 200, 100), SelectionMath.Nudge(Sel, 0, -1, NudgeMode.Move, Screen));
    }

    [Fact]
    public void Nudge_grow_pushes_the_edge_in_the_arrow_direction()
    {
        Assert.Equal(new RectI(100, 100, 201, 100), SelectionMath.Nudge(Sel, 1, 0, NudgeMode.Grow, Screen));
        Assert.Equal(new RectI(99, 100, 201, 100), SelectionMath.Nudge(Sel, -1, 0, NudgeMode.Grow, Screen));
        Assert.Equal(new RectI(100, 99, 200, 101), SelectionMath.Nudge(Sel, 0, -1, NudgeMode.Grow, Screen));
    }

    [Fact]
    public void Nudge_shrink_never_goes_below_one_pixel()
    {
        Assert.Equal(new RectI(101, 100, 199, 100), SelectionMath.Nudge(Sel, 1, 0, NudgeMode.Shrink, Screen));
        Assert.Equal(new RectI(100, 100, 199, 100), SelectionMath.Nudge(Sel, -1, 0, NudgeMode.Shrink, Screen));
        var tiny = new RectI(5, 5, 1, 1);
        Assert.Equal(tiny, SelectionMath.Nudge(tiny, 1, 1, NudgeMode.Shrink, Screen));
    }

    [Fact]
    public void Clamp_outside_gives_a_pixel_on_the_edge() =>
        Assert.Equal(new RectI(999, 0, 1, 1), SelectionMath.Clamp(new RectI(2000, -50, 10, 10), Screen));
}

public class ToolbarPlacementTests
{
    private static readonly RectI Screen = new(0, 0, 1000, 800);

    [Fact]
    public void Below_and_right_aligned_when_there_is_room() =>
        Assert.Equal(new PointI(200, 208), ToolbarPlacement.Place(new RectI(100, 100, 400, 100), 300, 40, Screen, 8));

    [Fact]
    public void Above_when_the_bottom_is_full() =>
        Assert.Equal(new PointI(200, 652), ToolbarPlacement.Place(new RectI(100, 700, 400, 100), 300, 40, Screen, 8));

    [Fact]
    public void Inside_when_the_selection_fills_the_screen() =>
        Assert.Equal(new PointI(692, 752), ToolbarPlacement.Place(Screen, 300, 40, Screen, 8));

    [Fact]
    public void Kept_on_screen_horizontally() =>
        Assert.Equal(new PointI(8, 68), ToolbarPlacement.Place(new RectI(0, 10, 50, 50), 300, 40, Screen, 8));
}

public class RegionHistoryTests
{
    [Fact]
    public void Last_and_dedupe()
    {
        var h = new RegionHistory(3);
        Assert.Null(h.Last);
        h.Add(new RectI(0, 0, 1, 1));
        h.Add(new RectI(1, 1, 1, 1));
        h.Add(new RectI(0, 0, 1, 1));
        Assert.Equal(2, h.Count);
        Assert.Equal(new RectI(0, 0, 1, 1), h.Last);
    }

    [Fact]
    public void Capacity_drops_the_oldest()
    {
        var h = new RegionHistory(2);
        for (var i = 1; i <= 3; i++) h.Add(new RectI(i, i, 1, 1));
        Assert.Equal(2, h.Count);
        Assert.Equal(new RectI(3, 3, 1, 1), h.Step(-1));
        Assert.Equal(new RectI(2, 2, 1, 1), h.Step(-1));
        Assert.Equal(new RectI(2, 2, 1, 1), h.Step(-1)); // oldest kept: (1,1) was dropped
    }

    [Fact]
    public void Step_back_and_forward()
    {
        var h = new RegionHistory(5);
        for (var i = 1; i <= 3; i++) h.Add(new RectI(i, i, 1, 1));
        Assert.Equal(new RectI(3, 3, 1, 1), h.Step(-1));
        Assert.Equal(new RectI(2, 2, 1, 1), h.Step(-1));
        Assert.Equal(new RectI(1, 1, 1, 1), h.Step(-1));
        Assert.Equal(new RectI(1, 1, 1, 1), h.Step(-1));
        Assert.Equal(new RectI(2, 2, 1, 1), h.Step(1));
        h.ResetCursor();
        Assert.Equal(new RectI(3, 3, 1, 1), h.Step(-1));
    }
}
