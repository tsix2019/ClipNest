using ClipNest.Core.Capture;
using ClipNest.Platform.Capture;

namespace ClipNest.Platform.Tests;

public class ScreenCaptureTests
{
    [Fact]
    public void Grab_covers_the_virtual_desktop()
    {
        var bounds = ScreenGrabber.VirtualBounds();
        Assert.False(bounds.IsEmpty);
        var frame = ScreenGrabber.Grab(withCursor: true);
        Assert.NotNull(frame);
        Assert.Equal(bounds, frame.Bounds);
        Assert.Equal(bounds.Width * bounds.Height * 4, frame.Bgra.Length);
        Assert.Equal(255, frame.Bgra[3]); // opaque
    }

    [Fact]
    public void Monitors_are_listed_and_found_by_point()
    {
        var all = Monitors.All();
        Assert.NotEmpty(all);
        var first = all[0];
        Assert.Same(first, Monitors.At(all, first.Bounds.Center));
        Assert.True(first.Dpi >= 96);
        Assert.True(first.Bounds.Contains(first.WorkArea));
    }

    [Fact]
    public void Window_detector_returns_windows_containing_the_point()
    {
        var detector = WindowDetector.Snapshot(0);
        foreach (var w in detector.TopLevel.Take(5))
        {
            var p = w.Rect.Center;
            var hit = detector.At(p, 0);
            Assert.NotNull(hit);
            Assert.True(hit.Rect.Contains(p));
            var deepest = detector.At(p, 99);
            Assert.NotNull(deepest);
            Assert.True(deepest.Rect.Contains(p));
            Assert.True(detector.MaxLevel(p) >= 0);
        }
    }
}

public class PainterTests
{
    private static uint Pixel(DibSurface s, int x, int y)
    {
        s.Flush();
        var i = (y * s.Width + x) * 4;
        var p = s.Pixels;
        return (uint)(p[i + 2] << 16 | p[i + 1] << 8 | p[i]); // 0xRRGGBB
    }

    [Fact]
    public void Fill_rect_sets_pixels()
    {
        using var surface = new DibSurface(40, 30);
        using (var p = new Painter(surface.Hdc)) p.FillRect(new RectI(10, 10, 10, 10), 0xFFFF0000);
        Assert.Equal(0xFF0000u, Pixel(surface, 15, 15));
        Assert.Equal(0x000000u, Pixel(surface, 2, 2));
    }

    [Fact]
    public void Shapes_and_text_draw_something()
    {
        using var surface = new DibSurface(200, 120);
        var doc = new AnnotationDocument();
        var style = new ShapeStyle(0xFF00C000, 4, 24);
        doc.Add(new Shape { Kind = ShapeKind.Arrow, Points = [new(10, 10), new(150, 60)], Style = style });
        doc.Add(new Shape { Kind = ShapeKind.Step, Points = [new(40, 80)], Style = style });
        var text = new Shape { Kind = ShapeKind.Text, Points = [new(100, 80)], Style = style, Text = "Hi 你好" };
        doc.Add(text);
        using (var p = new Painter(surface.Hdc))
        {
            foreach (var s in doc.Shapes) AnnotationRenderer.Draw(p, s, 0, 0);
        }
        Assert.NotEqual(0u, Pixel(surface, 28, 80));   // step circle, left of the number
        Assert.True(text.TextWidth > 20 && text.TextHeight > 10, $"{text.TextWidth}×{text.TextHeight}");
        var nonBlack = 0;
        var px = surface.Pixels;
        for (var i = 0; i < px.Length; i += 4) if (px[i + 1] > 100) nonBlack++;
        Assert.True(nonBlack > 300, nonBlack.ToString());
    }

    [Fact]
    public void CopyFrom_places_pixels_and_clips()
    {
        var src = new byte[4 * 4 * 4];
        for (var i = 0; i < src.Length; i += 4) { src[i] = 0x11; src[i + 1] = 0x22; src[i + 2] = 0x33; src[i + 3] = 255; }
        using var surface = new DibSurface(6, 6);
        surface.CopyFrom(src, 4, new RectI(0, 0, 4, 4), new PointI(4, 4)); // only 2×2 fits
        Assert.Equal(0x332211u, Pixel(surface, 5, 5));
        Assert.Equal(0x332211u, Pixel(surface, 4, 4));
        Assert.Equal(0u, Pixel(surface, 3, 3));
    }
}
