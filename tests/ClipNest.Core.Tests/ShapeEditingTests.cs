using ClipNest.Core.Capture;

namespace ClipNest.Core.Tests;

public class ShapeEditingTests
{
    private static readonly ShapeStyle Style = new(0xFFFF0000, 4, 24);

    [Fact]
    public void Arrow_has_end_grips_and_dragging_the_end_keeps_the_start()
    {
        var arrow = new Shape { Kind = ShapeKind.Arrow, Points = [new(10, 10), new(100, 10)], Style = Style };
        Assert.Equal(ShapeGrip.End, ShapeEditing.GripAt(arrow, new PointI(98, 12), 4));
        Assert.Equal(ShapeGrip.Start, ShapeEditing.GripAt(arrow, new PointI(10, 10), 4));
        Assert.Null(ShapeEditing.GripAt(arrow, new PointI(50, 10), 4));

        var moved = ShapeEditing.Drag(arrow, ShapeGrip.End, new PointI(100, 10), new PointI(150, 60), constrain: false);
        Assert.Equal(new PointI(10, 10), moved.Start);
        Assert.Equal(new PointI(150, 60), moved.End);
        Assert.Equal(new PointI(100, 10), arrow.End); // original untouched
    }

    [Fact]
    public void Dragging_a_rectangle_corner_keeps_the_opposite_corner()
    {
        var rect = new Shape { Kind = ShapeKind.Rectangle, Points = [new(10, 10), new(59, 39)], Style = Style };
        var r = ShapeEditing.Drag(rect, ShapeGrip.TopLeft, new PointI(10, 10), new PointI(0, 5), constrain: false);
        Assert.Equal(new RectI(0, 5, 60, 35), RectI.FromPoints(r.Start, r.End));
    }

    [Fact]
    public void Move_translates()
    {
        var rect = new Shape { Kind = ShapeKind.Ellipse, Points = [new(10, 10), new(20, 20)], Style = Style };
        var m = ShapeEditing.Drag(rect, ShapeGrip.Move, new PointI(15, 15), new PointI(25, 5), false);
        Assert.Equal(new PointI(20, 0), m.Start);
    }

    [Fact]
    public void Text_grows_with_its_size_grip()
    {
        var text = new Shape { Kind = ShapeKind.Text, Points = [new(0, 0)], Style = Style, Text = "Hi", TextWidth = 40, TextHeight = 30 };
        Assert.Equal(ShapeGrip.Size, ShapeEditing.GripAt(text, new PointI(39, 29), 3));
        var bigger = ShapeEditing.Drag(text, ShapeGrip.Size, new PointI(39, 29), new PointI(39, 59), false);
        Assert.Equal(48, bigger.Style.FontSize);
        Assert.Equal(0, bigger.TextWidth); // to be measured again
    }

    [Fact]
    public void Sizes_step_and_clamp()
    {
        Assert.Equal(26, ShapeEditing.Step(ShapeKind.Text, 24, 1));
        Assert.Equal(10, ShapeEditing.Step(ShapeKind.Text, 12, -5));
        Assert.Equal(30, ShapeEditing.Step(ShapeKind.Pen, 29, 3));
        Assert.Equal(4, ShapeEditing.DefaultSize(ShapeKind.Arrow));
        var pen = new Shape { Kind = ShapeKind.Pen, Points = [new(0, 0)], Style = Style };
        Assert.Equal(9, ShapeEditing.SizeOf(ShapeEditing.WithSize(pen, 9)));
        Assert.Equal(24, ShapeEditing.SizeOf(new Shape { Kind = ShapeKind.Step, Points = [new(0, 0)], Style = Style }));
    }

    [Fact]
    public void Wheel_resizing_is_one_undo_step()
    {
        var doc = new AnnotationDocument();
        var a = new Shape { Kind = ShapeKind.Rectangle, Points = [new(0, 0), new(9, 9)], Style = Style };
        doc.Add(a);
        var b = ShapeEditing.WithSize(a, 5);
        doc.Replace(a, b, coalesce: true);
        var c = ShapeEditing.WithSize(b, 6);
        doc.Replace(b, c, coalesce: true);
        var d = ShapeEditing.WithSize(c, 7);
        doc.Replace(c, d, coalesce: true);
        Assert.Equal(7, doc.Shapes[0].Style.Width);
        doc.Undo();
        Assert.Same(a, doc.Shapes[0]);
        doc.Undo();
        Assert.Empty(doc.Shapes);
    }

    [Fact]
    public void A_normal_edit_ends_the_merge()
    {
        var doc = new AnnotationDocument();
        var a = new Shape { Kind = ShapeKind.Rectangle, Points = [new(0, 0), new(9, 9)], Style = Style };
        doc.Add(a);
        var b = ShapeEditing.WithSize(a, 5);
        doc.Replace(a, b, coalesce: true);
        var moved = b.Translated(5, 5);
        doc.Replace(b, moved);
        var c = ShapeEditing.WithSize(moved, 8);
        doc.Replace(moved, c, coalesce: true);
        doc.Undo();
        Assert.Same(moved, doc.Shapes[0]);
        doc.Undo();
        Assert.Same(b, doc.Shapes[0]);
    }
}
