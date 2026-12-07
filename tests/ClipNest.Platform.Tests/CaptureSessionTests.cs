using ClipNest.Core.Capture;
using ClipNest.Platform.Capture;

namespace ClipNest.Platform.Tests;

public class CaptureSessionTests
{
    private sealed class FakeOutput : ICaptureOutput
    {
        public List<(CaptureAction Action, CaptureImage Image)> Delivered { get; } = [];
        public List<string> Texts { get; } = [];
        public int ClosedCount { get; private set; }

        public bool Deliver(CaptureAction action, CaptureImage image, OverlayWindow? owner)
        {
            Delivered.Add((action, image));
            return true;
        }

        public void CopyText(string text) => Texts.Add(text);

        public void Closed() => ClosedCount++;
    }

    private const int W = 400, H = 300;

    private static Frame MakeFrame()
    {
        var px = new byte[W * H * 4];
        for (var y = 0; y < H; y++)
        for (var x = 0; x < W; x++)
        {
            var i = (y * W + x) * 4;
            px[i] = (byte)(x % 256);
            px[i + 1] = (byte)(y % 256);
            px[i + 2] = 200;
            px[i + 3] = 255;
        }
        return new Frame(px, new RectI(0, 0, W, H));
    }

    private static (CaptureSession Session, FakeOutput Output, Frame Frame) Start()
    {
        var frame = MakeFrame();
        var output = new FakeOutput();
        var monitors = new[] { new MonitorInfo(frame.Bounds, frame.Bounds, 96) };
        var session = new CaptureSession(frame, null, monitors, output, new CaptureOptions(), new RegionHistory(5));
        return (session, output, frame);
    }

    private static (byte B, byte G, byte R) At(byte[] px, int x, int y)
    {
        var i = (y * W + x) * 4;
        return (px[i], px[i + 1], px[i + 2]);
    }

    [Fact]
    public void Selection_is_bright_and_the_rest_dimmed()
    {
        var (session, _, frame) = Start();
        session.Select(new RectI(100, 100, 150, 100));
        var px = session.Render();
        Assert.Equal(At(frame.Bgra, 170, 150), At(px, 170, 150));
        var outside = At(px, 390, 20); // away from the toolbar and the size label
        Assert.True(outside.R < 200, $"outside not dimmed: {outside}");
        session.Dispose();
    }

    [Fact]
    public void Dragging_selects_and_drawing_adds_shapes()
    {
        var (session, _, _) = Start();
        session.OnMouseDown(new PointI(50, 50), MouseButton.Left, false);
        session.OnMouseMove(new PointI(250, 200));
        session.OnMouseUp(new PointI(250, 200), MouseButton.Left);
        Assert.Equal(new RectI(50, 50, 201, 151), session.Selection);

        session.Tool = ShapeKind.Rectangle;
        session.OnMouseDown(new PointI(80, 80), MouseButton.Left, false);
        session.OnMouseMove(new PointI(150, 140));
        session.OnMouseUp(new PointI(150, 140), MouseButton.Left);
        Assert.Single(session.Document.Shapes);
        Assert.Equal(ShapeKind.Rectangle, session.Document.Shapes[0].Kind);

        // A click without dragging does not leave an empty rectangle behind.
        session.OnMouseDown(new PointI(200, 100), MouseButton.Left, false);
        session.OnMouseUp(new PointI(200, 100), MouseButton.Left);
        Assert.Single(session.Document.Shapes);
        session.Dispose();
    }

    [Fact]
    public void Mosaic_changes_the_exported_pixels()
    {
        var (session, _, frame) = Start();
        session.Select(new RectI(0, 0, 200, 200));
        session.Tool = ShapeKind.Mosaic;
        session.OnMouseDown(new PointI(20, 20), MouseButton.Left, false);
        session.OnMouseMove(new PointI(120, 120));
        session.OnMouseUp(new PointI(120, 120), MouseButton.Left);
        var image = session.Export();
        Assert.Equal(200, image.Width);
        Assert.Equal(200, image.Height);
        // Inside the mosaic two neighbouring pixels of one 14px cell share a color; the original gradient differs.
        int i1 = (30 * 200 + 29) * 4, i2 = (30 * 200 + 30) * 4;
        Assert.Equal(image.Bgra[i1], image.Bgra[i2]);
        Assert.NotEqual(frame.Bgra[(30 * W + 29) * 4], frame.Bgra[(30 * W + 30) * 4]);
        // Outside: untouched.
        Assert.Equal(frame.Bgra[(150 * W + 150) * 4], image.Bgra[(150 * 200 + 150) * 4]);
        session.Dispose();
    }

    [Fact]
    public void Text_is_typed_and_committed()
    {
        var (session, _, _) = Start();
        session.Select(new RectI(10, 10, 300, 200));
        session.Tool = ShapeKind.Text;
        session.OnMouseDown(new PointI(40, 40), MouseButton.Left, false);
        foreach (var c in "Hi 你") session.OnChar(c);
        session.OnChar('\b');
        session.OnKeyDown(0x1B, false); // Esc ends typing (does not close)
        Assert.False(session.IsClosed);
        var text = Assert.Single(session.Document.Shapes);
        Assert.Equal("Hi ", text.Text);
        Assert.True(text.TextWidth > 0);
        session.Dispose();
    }

    [Fact]
    public void Enter_copies_the_selection_and_closes()
    {
        var (session, output, _) = Start();
        session.Select(new RectI(10, 20, 30, 40));
        session.OnKeyDown(0x0D, false);
        Assert.True(session.IsClosed);
        Assert.Equal(1, output.ClosedCount);
        var (action, image) = Assert.Single(output.Delivered);
        Assert.Equal(CaptureAction.Copy, action);
        Assert.Equal(new RectI(10, 20, 30, 40), image.ScreenRect);
        Assert.Equal(30 * 40 * 4, image.Bgra.Length);
    }

    [Fact]
    public void C_copies_the_color_under_the_mouse()
    {
        var (session, output, _) = Start();
        session.OnMouseMove(new PointI(26, 43));
        session.OnKeyDown(0x43, false);
        Assert.True(session.IsClosed);
        Assert.Equal("#C82B1A", Assert.Single(output.Texts)); // R = 200, G = 43, B = 26
    }

    [Fact]
    public void Esc_cancels_without_output()
    {
        var (session, output, _) = Start();
        session.OnKeyDown(0x1B, false);
        Assert.True(session.IsClosed);
        Assert.Empty(output.Delivered);
        Assert.Equal(1, output.ClosedCount);
    }
}
