using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.RegularExpressions;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace ClipNest.Platform;

/// <summary>On-device text recognition with the Windows OCR engine (user profile languages).</summary>
public sealed partial class OcrService
{
    private readonly OcrEngine? _engine = OcrEngine.TryCreateFromUserProfileLanguages();

    // The engine runs one recognition at a time ("Another RecognizeAsync operation is already running"): two pins,
    // or a pin and auto-redact, queue up here.
    private readonly SemaphoreSlim _gate = new(1, 1);

    public bool IsAvailable => _engine is not null;

    /// <summary>Recognizes text in a PNG. Returns "" when nothing is found or OCR is unavailable.</summary>
    public async Task<string> RecognizeAsync(byte[] png)
    {
        if (_engine is null) return "";

        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(png.AsBuffer());
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);

        var max = OcrEngine.MaxImageDimension;
        var transform = new BitmapTransform();
        uint w = decoder.PixelWidth, h = decoder.PixelHeight;
        if (Math.Max(w, h) > max)
        {
            var scale = (double)max / Math.Max(w, h);
            transform.ScaledWidth = Math.Max(1, (uint)(w * scale));
            transform.ScaledHeight = Math.Max(1, (uint)(h * scale));
            transform.InterpolationMode = BitmapInterpolationMode.Fant;
        }

        using var bitmap = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
            ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
        OcrResult result;
        await _gate.WaitAsync();
        try
        {
            result = await _engine.RecognizeAsync(bitmap);
        }
        finally
        {
            _gate.Release();
        }
        var lines = result.Lines.Select(l => JoinCjk(l.Text)).Where(t => t.Length > 0);
        return string.Join('\n', lines);
    }

    /// <summary>
    /// Recognizes text with word positions (image pixels). Small screenshots are enlarged first: the engine misses
    /// text under about 10 px tall, which is common at 100% scaling.
    /// </summary>
    public async Task<IReadOnlyList<Core.Capture.OcrLine>> RecognizeLinesAsync(byte[] bgra, int width, int height)
    {
        if (_engine is null || width <= 0 || height <= 0) return [];
        var max = (int)OcrEngine.MaxImageDimension;
        double scale = Math.Max(width, height) * 2 <= max ? 2 : Math.Min(1.0, (double)max / Math.Max(width, height));
        int w = Math.Max(1, (int)Math.Round(width * scale)), h = Math.Max(1, (int)Math.Round(height * scale));
        var pixels = scale == 1 ? bgra : Core.Capture.ImageOps.Resize(bgra, width, height, w, h);

        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(pixels.AsBuffer(), BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Premultiplied);
        OcrResult result;
        await _gate.WaitAsync();
        try
        {
            result = await _engine.RecognizeAsync(bitmap);
        }
        finally
        {
            _gate.Release();
        }
        var lines = new List<Core.Capture.OcrLine>();
        foreach (var line in result.Lines)
        {
            var words = new List<Core.Capture.OcrWord>();
            foreach (var word in line.Words)
            {
                var r = word.BoundingRect;
                var box = new Core.Capture.RectI(
                    (int)Math.Floor(r.X / scale), (int)Math.Floor(r.Y / scale),
                    Math.Max(1, (int)Math.Ceiling(r.Width / scale)), Math.Max(1, (int)Math.Ceiling(r.Height / scale)));
                words.Add(new Core.Capture.OcrWord(word.Text, box));
            }
            if (words.Count > 0) lines.Add(new Core.Capture.OcrLine(words));
        }
        return lines;
    }

    /// <summary>The engine separates CJK characters with spaces; remove them so "剪贴板" is searchable.</summary>
    internal static string JoinCjk(string text) => CjkSpaces().Replace(text.Trim(), "");

    [GeneratedRegex(@"(?<=[぀-ヿ㐀-鿿豈-﫿가-힯＀-￯])\s+(?=[぀-ヿ㐀-鿿豈-﫿가-힯＀-￯])")]
    private static partial Regex CjkSpaces();
}
