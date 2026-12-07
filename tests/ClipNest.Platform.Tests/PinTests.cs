using ClipNest.Core.Capture;
using ClipNest.Platform.Capture;
using ZXing;
using ZXing.QrCode;

namespace ClipNest.Platform.Tests;

public class QrAndCardTests
{
    [Fact]
    public void Qr_code_round_trip()
    {
        var matrix = new QRCodeWriter().encode("https://example.com/clipnest", BarcodeFormat.QR_CODE, 200, 200);
        var (w, h) = (matrix.Width, matrix.Height);
        var px = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var v = matrix[x, y] ? (byte)0 : (byte)255;
            var i = (y * w + x) * 4;
            px[i] = px[i + 1] = px[i + 2] = v;
            px[i + 3] = 255;
        }
        Assert.Equal("https://example.com/clipnest", QrDecoder.TryDecode(px, w, h));
    }

    [Fact]
    public void No_qr_code_gives_null()
    {
        var px = new byte[50 * 50 * 4];
        Array.Fill(px, (byte)200);
        Assert.Null(QrDecoder.TryDecode(px, 50, 50));
    }

    [Fact]
    public void Text_card_wraps_long_text()
    {
        var shortCard = CardRenderer.Text("hello", 1, dark: false);
        var longCard = CardRenderer.Text(string.Join(' ', Enumerable.Repeat("剪贴板 clipboard", 40)), 1, dark: true);
        Assert.True(shortCard.Width < longCard.Width);
        Assert.True(longCard.Width <= 460 + 2 * 14 + 4, longCard.Width.ToString());
        Assert.True(longCard.Height > shortCard.Height * 2);
        Assert.Equal(longCard.Width * longCard.Height * 4, longCard.Bgra.Length);
    }

    [Fact]
    public void Color_card_shows_the_color()
    {
        var card = CardRenderer.Color(0xFF1E90FF, "#1E90FF", 1);
        var i = (10 * card.Width + 10) * 4;
        Assert.Equal((byte)0xFF, card.Bgra[i]);     // B
        Assert.Equal((byte)0x90, card.Bgra[i + 1]); // G
        Assert.Equal((byte)0x1E, card.Bgra[i + 2]); // R
        Assert.Equal(0xFF1E90FFu, CardRenderer.ParseColor("#1E90FF"));
        Assert.Null(CardRenderer.ParseColor("hello"));
    }
}

public class PinWindowTests
{
    private sealed class Host : IPinHost
    {
        public int ClosedCount;
        public List<string> Texts { get; } = [];

        public void CopyImage(PinWindow pin) { }
        public void CopyText(string text) => Texts.Add(text);
        public void Save(PinWindow pin) { }
        public void OpenLink(string url) { }
        public void Closed(PinWindow pin) => ClosedCount++;
        public IReadOnlyList<(int Id, string Text)> ExtraMenuItems(PinWindow pin) => [];
        public void ExtraMenuCommand(PinWindow pin, int id) { }
        public string Text(string key) => key;
    }

    private static PinImage Image(int w, int h)
    {
        var px = new byte[w * h * 4];
        for (var i = 0; i < px.Length; i += 4) { px[i] = 50; px[i + 1] = 100; px[i + 2] = 150; px[i + 3] = 255; }
        return new PinImage(px, w, h);
    }

    [Fact]
    public void Shows_zooms_and_closes()
    {
        var host = new Host();
        var pin = new PinWindow(Image(200, 100), new PointI(100, 100), host);
        pin.Show();
        Assert.Equal(new RectI(100, 100, 200, 100), pin.ScreenRect);

        pin.SetZoom(2, new PointI(100, 100));
        Assert.Equal(new RectI(100, 100, 400, 200), pin.ScreenRect);
        pin.SetZoom(0.5);
        Assert.Equal(100, pin.ScreenRect.Width);

        pin.ClickThrough = true;
        Assert.True(pin.ClickThrough);

        pin.Close();
        Assert.True(pin.IsClosed);
        Assert.Equal(1, host.ClosedCount);
        Assert.Equal(100, pin.LastRect.Width);
    }

    [Fact]
    public void Selected_text_comes_from_ocr_lines()
    {
        var host = new Host();
        var pin = new PinWindow(Image(300, 80), new PointI(0, 0), host);
        Assert.Null(pin.AllText);
        pin.SetText([new OcrLine([new OcrWord("Hello", new RectI(5, 5, 50, 20)), new OcrWord("world", new RectI(60, 5, 50, 20))])]);
        Assert.Equal("Hello world", pin.AllText);
        pin.Dispose();
    }
}

public class OcrLinesTests
{
    [Fact]
    public async Task Several_recognitions_at_once_queue_up()
    {
        var ocr = new OcrService();
        if (!ocr.IsAvailable) return;
        using var surface = new DibSurface(300, 60);
        using (var p = new Painter(surface.Hdc))
        {
            p.FillRect(0, 0, 300, 60, 0xFFFFFFFF);
            p.Text("Queue test", 10, 10, 28, 0xFF000000, family: Painter.FallbackFamily);
        }
        surface.MakeOpaque();
        var px = surface.ToArray();
        var all = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => ocr.RecognizeLinesAsync(px, 300, 60))));
        Assert.All(all, lines => Assert.NotEmpty(lines));
    }

    [Fact]
    public async Task Recognizes_rendered_text_with_positions()
    {
        var ocr = new OcrService();
        if (!ocr.IsAvailable) return; // no OCR language on this machine
        using var surface = new DibSurface(600, 120);
        using (var p = new Painter(surface.Hdc))
        {
            p.FillRect(0, 0, 600, 120, 0xFFFFFFFF);
            p.Text("ClipNest screenshot", 20, 30, 32, 0xFF000000, family: Painter.FallbackFamily);
        }
        surface.MakeOpaque();
        var lines = await ocr.RecognizeLinesAsync(surface.ToArray(), 600, 120);
        var line = Assert.Single(lines);
        Assert.Contains("ClipNest", line.Text, StringComparison.OrdinalIgnoreCase);
        Assert.InRange(line.Box.X, 5, 60);
        Assert.InRange(line.Box.Y, 15, 60);
    }
}
