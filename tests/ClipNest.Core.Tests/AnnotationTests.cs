using ClipNest.Core.Capture;

namespace ClipNest.Core.Tests;

public class AnnotationDocumentTests
{
    private static readonly ShapeStyle Red = new(0xFFFF0000, 4, 20);

    private static Shape Rect(int x, int y, int w, int h) =>
        new() { Kind = ShapeKind.Rectangle, Points = [new(x, y), new(x + w - 1, y + h - 1)], Style = Red };

    private static Shape Step(int x, int y) => new() { Kind = ShapeKind.Step, Points = [new(x, y)], Style = Red };

    [Fact]
    public void Add_undo_redo()
    {
        var doc = new AnnotationDocument();
        var changes = 0;
        doc.Changed += () => changes++;
        var a = Rect(0, 0, 10, 10);
        doc.Add(a);
        Assert.Single(doc.Shapes);
        Assert.True(doc.CanUndo);
        doc.Undo();
        Assert.Empty(doc.Shapes);
        Assert.True(doc.CanRedo);
        doc.Redo();
        Assert.Same(a, doc.Shapes[0]);
        Assert.Equal(3, changes);
    }

    [Fact]
    public void New_edit_clears_redo()
    {
        var doc = new AnnotationDocument();
        doc.Add(Rect(0, 0, 10, 10));
        doc.Undo();
        doc.Add(Rect(5, 5, 10, 10));
        Assert.False(doc.CanRedo);
    }

    [Fact]
    public void Replace_keeps_order_and_undoes()
    {
        var doc = new AnnotationDocument();
        var a = Rect(0, 0, 10, 10);
        var b = Rect(20, 20, 10, 10);
        doc.Add(a);
        doc.Add(b);
        var moved = a.Translated(5, 5);
        doc.Replace(a, moved);
        Assert.Same(moved, doc.Shapes[0]);
        Assert.Same(b, doc.Shapes[1]);
        Assert.Equal(new PointI(5, 5), moved.Start);
        Assert.Equal(new PointI(0, 0), a.Start); // the original is untouched
        doc.Undo();
        Assert.Same(a, doc.Shapes[0]);
    }

    [Fact]
    public void Steps_number_themselves_and_renumber_on_remove()
    {
        var doc = new AnnotationDocument();
        var s1 = Step(0, 0);
        var s2 = Step(50, 0);
        var s3 = Step(100, 0);
        doc.Add(s1);
        doc.Add(Rect(0, 0, 5, 5));
        doc.Add(s2);
        doc.Add(s3);
        Assert.Equal(new[] { 1, 2, 3 }, new[] { s1.Number, s2.Number, s3.Number });
        Assert.Equal(4, doc.NextNumber);

        doc.Remove(s2);
        var numbers = doc.Shapes.Where(s => s.Kind == ShapeKind.Step).Select(s => s.Number).ToArray();
        Assert.Equal(new[] { 1, 2 }, numbers);
        Assert.Equal(3, s3.Number); // renumbered as a copy; the original keeps its number for undo

        doc.Undo();
        numbers = doc.Shapes.Where(s => s.Kind == ShapeKind.Step).Select(s => s.Number).ToArray();
        Assert.Equal(new[] { 1, 2, 3 }, numbers);
    }

    [Fact]
    public void AddRange_is_one_undo_step()
    {
        var doc = new AnnotationDocument();
        doc.Add(Rect(0, 0, 5, 5));
        doc.AddRange([Rect(10, 10, 5, 5), Rect(20, 20, 5, 5), Step(1, 1)]);
        Assert.Equal(4, doc.Shapes.Count);
        Assert.Equal(1, doc.Shapes[3].Number);
        doc.Undo();
        Assert.Single(doc.Shapes);
        doc.AddRange([]); // nothing to add: no new undo step
        Assert.Single(doc.Shapes);
        Assert.True(doc.CanRedo);
    }

    [Fact]
    public void Clear_is_one_undo_step()
    {
        var doc = new AnnotationDocument();
        doc.Add(Rect(0, 0, 5, 5));
        doc.Add(Rect(10, 10, 5, 5));
        doc.Clear();
        Assert.Empty(doc.Shapes);
        doc.Undo();
        Assert.Equal(2, doc.Shapes.Count);
    }

    [Fact]
    public void HitTest_prefers_the_topmost()
    {
        var doc = new AnnotationDocument();
        var under = new Shape { Kind = ShapeKind.Mosaic, Points = [new(0, 0), new(99, 99)], Style = Red };
        var over = new Shape { Kind = ShapeKind.Mosaic, Points = [new(50, 50), new(149, 149)], Style = Red };
        doc.Add(under);
        doc.Add(over);
        Assert.Same(over, doc.HitTest(new PointI(60, 60), 2));
        Assert.Same(under, doc.HitTest(new PointI(10, 10), 2));
        Assert.Null(doc.HitTest(new PointI(300, 300), 2));
    }
}

public class ShapeTests
{
    private static readonly ShapeStyle Style = new(0xFFFF0000, 4, 20);

    [Fact]
    public void Rectangle_is_hit_on_its_border_only()
    {
        var r = new Shape { Kind = ShapeKind.Rectangle, Points = [new(0, 0), new(99, 99)], Style = Style };
        Assert.True(r.HitTest(new PointI(0, 50), 2));
        Assert.True(r.HitTest(new PointI(101, 50), 2));
        Assert.False(r.HitTest(new PointI(50, 50), 2));
        Assert.False(r.HitTest(new PointI(120, 50), 2));
    }

    [Fact]
    public void Ellipse_is_hit_near_its_outline()
    {
        var e = new Shape { Kind = ShapeKind.Ellipse, Points = [new(0, 0), new(99, 49)], Style = Style };
        Assert.True(e.HitTest(new PointI(0, 25), 3));
        Assert.True(e.HitTest(new PointI(50, 0), 3));
        Assert.False(e.HitTest(new PointI(50, 25), 3));
        Assert.False(e.HitTest(new PointI(0, 0), 3));
    }

    [Fact]
    public void Line_hit_by_distance()
    {
        var l = new Shape { Kind = ShapeKind.Arrow, Points = [new(0, 0), new(100, 0)], Style = Style };
        Assert.True(l.HitTest(new PointI(50, 3), 2));
        Assert.False(l.HitTest(new PointI(50, 10), 2));
        Assert.False(l.HitTest(new PointI(120, 0), 2));
    }

    [Fact]
    public void Pen_hit_along_the_stroke()
    {
        var p = new Shape { Kind = ShapeKind.Pen, Points = [new(0, 0), new(10, 10), new(20, 0)], Style = Style };
        Assert.True(p.HitTest(new PointI(15, 5), 2));
        Assert.False(p.HitTest(new PointI(10, 0), 2));
    }

    [Fact]
    public void Bounds()
    {
        var arrow = new Shape { Kind = ShapeKind.Arrow, Points = [new(10, 10), new(110, 10)], Style = Style };
        var head = Shape.ArrowHeadLength(4);
        Assert.Equal(new RectI(10 - head, 10 - head, 101 + 2 * head, 1 + 2 * head), arrow.Bounds);

        var step = new Shape { Kind = ShapeKind.Step, Points = [new(50, 50)], Style = Style };
        var r = Shape.StepRadius(20);
        Assert.Equal(new RectI(50 - r, 50 - r, 2 * r + 1, 2 * r + 1), step.Bounds);

        var text = new Shape { Kind = ShapeKind.Text, Points = [new(5, 5)], Style = Style, Text = "ab\ncd", TextWidth = 40, TextHeight = 30 };
        Assert.Equal(new RectI(5, 5, 40, 30), text.Bounds);

        var mosaic = new Shape { Kind = ShapeKind.Mosaic, Points = [new(30, 30), new(10, 10)], Style = Style };
        Assert.Equal(new RectI(10, 10, 21, 21), mosaic.Bounds);
        Assert.True(mosaic.IsPixelEffect);
    }

    [Fact]
    public void Unmeasured_text_gets_an_estimate()
    {
        var text = new Shape { Kind = ShapeKind.Text, Points = [new(0, 0)], Style = Style, Text = "hello\nhi" };
        var b = text.Bounds;
        Assert.True(b.Width >= 50 && b.Height >= 40, b.ToString());
    }

    [Theory]
    [InlineData(ShapeKind.Line, 100, 10, 100, 0)]
    [InlineData(ShapeKind.Line, 70, 75, 73, 73)]
    [InlineData(ShapeKind.Arrow, -5, 100, 0, 100)]
    [InlineData(ShapeKind.Rectangle, 30, -50, 50, -50)]
    [InlineData(ShapeKind.Ellipse, -20, 10, -20, 20)]
    [InlineData(ShapeKind.Pen, 33, 44, 33, 44)]
    public void Shift_constrains(ShapeKind kind, int ex, int ey, int x, int y) =>
        Assert.Equal(new PointI(x, y), Shape.Constrain(kind, new PointI(0, 0), new PointI(ex, ey)));
}
