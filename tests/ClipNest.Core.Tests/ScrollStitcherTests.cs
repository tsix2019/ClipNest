using ClipNest.Core.Capture;

namespace ClipNest.Core.Tests;

public class ScrollStitcherTests
{
    private const int W = 16;

    /// <summary>A row whose pixels encode its document index (distinct, not flat); every 7th row is blank.</summary>
    private static byte[] DocRow(int index)
    {
        var row = new byte[W * 4];
        if (index % 7 == 6)
        {
            Array.Fill(row, (byte)255);
            return row;
        }
        for (var x = 0; x < W; x++)
        {
            row[x * 4] = (byte)(index & 0xFF);
            row[x * 4 + 1] = (byte)(index >> 8);
            row[x * 4 + 2] = (byte)(x * 13 + index);
            row[x * 4 + 3] = 255;
        }
        return row;
    }

    private static byte[] FixedRow(byte tag)
    {
        var row = new byte[W * 4];
        for (var x = 0; x < W; x++)
        {
            row[x * 4] = tag;
            row[x * 4 + 1] = (byte)x;
            row[x * 4 + 2] = 77;
            row[x * 4 + 3] = 255;
        }
        return row;
    }

    /// <summary>A viewport: header rows, the document from <paramref name="offset"/>, footer rows.</summary>
    private static byte[] Frame(int offset, int height, int header, int footer)
    {
        var rows = new List<byte[]>();
        for (var i = 0; i < header; i++) rows.Add(FixedRow((byte)(10 + i)));
        for (var i = 0; i < height - header - footer; i++) rows.Add(DocRow(offset + i));
        for (var i = 0; i < footer; i++) rows.Add(FixedRow((byte)(200 + i)));
        return rows.SelectMany(r => r).ToArray();
    }

    private static byte[] Row(byte[] image, int y) => image.AsSpan(y * W * 4, W * 4).ToArray();

    [Fact]
    public void Stitches_a_scrolling_page_with_sticky_header_and_footer()
    {
        const int h = 100, header = 10, footer = 8;
        var s = new ScrollStitcher(W, h);
        var offsets = new[] { 0, 37, 74, 111, 150, 180 };
        foreach (var o in offsets) Assert.True(s.Add(Frame(o, h, header, footer)), $"offset {o}");

        var (bgra, width, height) = s.Result();
        var content = 180 + (h - header - footer); // last document row shown + 1
        Assert.Equal(W, width);
        Assert.Equal(header + content + footer, height);
        Assert.Equal(FixedRow(10), Row(bgra, 0));
        for (var i = 0; i < content; i++) Assert.Equal(DocRow(i), Row(bgra, header + i));
        Assert.Equal(FixedRow(200), Row(bgra, header + content));
    }

    [Fact]
    public void Same_frame_twice_means_the_end()
    {
        var s = new ScrollStitcher(W, 60);
        Assert.True(s.Add(Frame(0, 60, 0, 0)));
        Assert.True(s.Add(Frame(20, 60, 0, 0)));
        Assert.False(s.Add(Frame(20, 60, 0, 0)));
        Assert.Equal(80, s.Result().Height);
    }

    [Fact]
    public void A_single_frame_is_returned_as_is()
    {
        var s = new ScrollStitcher(W, 30);
        s.Add(Frame(5, 30, 0, 0));
        var (bgra, _, height) = s.Result();
        Assert.Equal(30, height);
        Assert.Equal(DocRow(5), Row(bgra, 0));
    }

    [Fact]
    public void Stops_at_the_maximum_height()
    {
        var s = new ScrollStitcher(W, 50, maxHeight: 120);
        for (var o = 0; o < 400; o += 30) s.Add(Frame(o, 50, 0, 0));
        Assert.True(s.IsFull);
        Assert.InRange(s.Result().Height, 120, 125);
    }
}
