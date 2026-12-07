using System.Runtime.InteropServices.WindowsRuntime;
using ClipNest.Platform.Capture;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace ClipNest.Platform.Tests;

public class GifWriterTests
{
    private static byte[] Solid(int w, int h, byte r, byte g, byte b)
    {
        var px = new byte[w * h * 4];
        for (var i = 0; i < px.Length; i += 4) { px[i] = b; px[i + 1] = g; px[i + 2] = r; px[i + 3] = 255; }
        return px;
    }

    [Fact]
    public async Task Writes_an_animation_and_merges_repeated_frames()
    {
        using var writer = await GifWriter.CreateAsync(32, 24);
        await writer.AddAsync(Solid(32, 24, 255, 0, 0), 10);
        await writer.AddAsync(Solid(32, 24, 255, 0, 0), 10); // same as before: longer delay, no new frame
        await writer.AddAsync(Solid(32, 24, 0, 255, 0), 10);
        await writer.AddAsync(Solid(32, 24, 0, 0, 255), 10);
        var bytes = await writer.FinishAsync();

        Assert.Equal(3, writer.Frames);
        Assert.Equal((byte)'G', bytes[0]);
        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(bytes.AsBuffer());
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        Assert.Equal(3u, decoder.FrameCount);
        Assert.Equal(32u, decoder.PixelWidth);

        var first = await decoder.GetFrameAsync(0);
        var props = await first.BitmapProperties.GetPropertiesAsync(["/grctlext/Delay"]);
        Assert.Equal((ushort)20, (ushort)props["/grctlext/Delay"].Value);
    }
}
