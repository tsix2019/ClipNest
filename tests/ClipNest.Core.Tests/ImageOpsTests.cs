using ClipNest.Core.Capture;

namespace ClipNest.Core.Tests;

public class ImageOpsTests
{
    // 3×2 image, each pixel's blue channel = its index: 0 1 2 / 3 4 5
    private static byte[] Sample()
    {
        var px = new byte[3 * 2 * 4];
        for (var i = 0; i < 6; i++) px[i * 4] = (byte)i;
        return px;
    }

    private static int[] Blue(byte[] px) => Enumerable.Range(0, px.Length / 4).Select(i => (int)px[i * 4]).ToArray();

    [Fact]
    public void Rotate_clockwise() => Assert.Equal(new[] { 3, 0, 4, 1, 5, 2 }, Blue(ImageOps.RotateClockwise(Sample(), 3, 2)));

    [Fact]
    public void Rotate_counter_clockwise() => Assert.Equal(new[] { 2, 5, 1, 4, 0, 3 }, Blue(ImageOps.RotateCounterClockwise(Sample(), 3, 2)));

    [Fact]
    public void Rotations_undo_each_other() =>
        Assert.Equal(Sample(), ImageOps.RotateCounterClockwise(ImageOps.RotateClockwise(Sample(), 3, 2), 2, 3));

    [Fact]
    public void Flips()
    {
        Assert.Equal(new[] { 2, 1, 0, 5, 4, 3 }, Blue(ImageOps.FlipHorizontal(Sample(), 3, 2)));
        Assert.Equal(new[] { 3, 4, 5, 0, 1, 2 }, Blue(ImageOps.FlipVertical(Sample(), 3, 2)));
    }

    [Fact]
    public void Resize_keeps_flat_color_and_size()
    {
        var px = new byte[4 * 4 * 4];
        for (var i = 0; i < px.Length; i += 4) { px[i] = 10; px[i + 1] = 20; px[i + 2] = 30; px[i + 3] = 255; }
        var big = ImageOps.Resize(px, 4, 4, 8, 8);
        Assert.Equal(8 * 8 * 4, big.Length);
        Assert.All(Enumerable.Range(0, 64), i => Assert.Equal((byte)20, big[i * 4 + 1]));
    }
}
