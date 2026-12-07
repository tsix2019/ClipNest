using ClipNest.Core.Capture;

namespace ClipNest.Core.Tests;

public class PixelEffectsTests
{
    /// <summary>A w×h image where pixel (x, y) has B = x, G = y, R = x + y.</summary>
    private static byte[] Gradient(int w, int h)
    {
        var px = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var i = (y * w + x) * 4;
            px[i] = (byte)x;
            px[i + 1] = (byte)y;
            px[i + 2] = (byte)(x + y);
            px[i + 3] = 255;
        }
        return px;
    }

    [Fact]
    public void Crop_copies_the_right_rows()
    {
        var img = Gradient(10, 8);
        var c = PixelEffects.Crop(img, 10, new RectI(2, 3, 4, 2));
        Assert.Equal(4 * 2 * 4, c.Length);
        Assert.Equal((byte)2, c[0]);     // B = x of the first pixel
        Assert.Equal((byte)3, c[1]);     // G = y
        Assert.Equal((byte)2, c[4 * 4]);     // second row starts at x = 2 again
        Assert.Equal((byte)4, c[4 * 4 + 1]); // … at y = 4
    }

    [Fact]
    public void Crop_is_clipped_to_the_image()
    {
        var c = PixelEffects.Crop(Gradient(10, 8), 10, new RectI(8, 6, 10, 10));
        Assert.Equal(2 * 2 * 4, c.Length);
    }

    [Fact]
    public void Mosaic_fills_each_cell_with_its_average_and_leaves_the_rest()
    {
        var img = Gradient(16, 16);
        var before = (byte[])img.Clone();
        PixelEffects.Mosaic(img, 16, 16, new RectI(0, 0, 8, 8), 4);

        // Cell (0..3, 0..3): average B = 1 (0+1+2+3)/4 = 1.5 → 1; G likewise.
        for (var y = 0; y < 4; y++)
        for (var x = 0; x < 4; x++)
        {
            Assert.Equal((byte)1, img[(y * 16 + x) * 4]);
            Assert.Equal((byte)1, img[(y * 16 + x) * 4 + 1]);
        }
        // Outside the area: untouched.
        for (var y = 0; y < 16; y++)
        for (var x = 0; x < 16; x++)
        {
            if (x < 8 && y < 8) continue;
            var i = (y * 16 + x) * 4;
            Assert.Equal(before[i], img[i]);
        }
    }

    [Fact]
    public void Blur_keeps_a_flat_image_flat()
    {
        var img = new byte[20 * 20 * 4];
        for (var i = 0; i < img.Length; i += 4) { img[i] = 50; img[i + 1] = 100; img[i + 2] = 150; img[i + 3] = 255; }
        var before = (byte[])img.Clone();
        PixelEffects.Blur(img, 20, 20, new RectI(5, 5, 10, 10), 3);
        Assert.Equal(before, img);
    }

    [Fact]
    public void Blur_smooths_an_edge_inside_the_area_only()
    {
        const int w = 40, h = 10;
        var img = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var i = (y * w + x) * 4;
            var v = (byte)(x < 20 ? 0 : 255);
            img[i] = img[i + 1] = img[i + 2] = v;
            img[i + 3] = 255;
        }
        PixelEffects.Blur(img, w, h, new RectI(10, 0, 20, h), 2);

        byte At(int x) => img[(5 * w + x) * 4];
        Assert.True(At(19) is > 0 and < 255, $"left of the edge: {At(19)}");
        Assert.True(At(20) is > 0 and < 255, $"right of the edge: {At(20)}");
        Assert.True(At(19) < At(20));
        Assert.Equal((byte)0, At(5));    // outside the area
        Assert.Equal((byte)255, At(35)); // outside the area
    }

    [Fact]
    public void Dim_scales_color_and_keeps_alpha_opaque()
    {
        byte[] src = [200, 100, 50, 255];
        var dst = new byte[4];
        PixelEffects.Dim(src, dst, 128);
        Assert.Equal(new byte[] { 100, 50, 25, 255 }, dst);
    }

    [Fact]
    public void ColorAt_reads_rgb()
    {
        var img = Gradient(10, 10);
        Assert.Equal(((byte)7, (byte)3, (byte)4), PixelEffects.ColorAt(img, 10, 4, 3));
    }

    [Theory]
    [InlineData(ColorFormat.Hex, "#1A2B3C")]
    [InlineData(ColorFormat.Rgb, "rgb(26, 43, 60)")]
    [InlineData(ColorFormat.Hsl, "hsl(210, 40%, 17%)")]
    public void Color_text(ColorFormat format, string expected) =>
        Assert.Equal(expected, ColorText.Format(0x1A, 0x2B, 0x3C, format));

    [Fact]
    public void Color_format_cycles() =>
        Assert.Equal(ColorFormat.Hex, ColorText.Next(ColorText.Next(ColorText.Next(ColorFormat.Hex))));
}
