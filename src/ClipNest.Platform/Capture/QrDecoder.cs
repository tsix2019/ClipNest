using ZXing;
using ZXing.Common;
using ZXing.QrCode;

namespace ClipNest.Platform.Capture;

/// <summary>Finds a QR code in a screenshot (ZXing.Net).</summary>
public static class QrDecoder
{
    private static readonly Dictionary<DecodeHintType, object> Hints = new() { [DecodeHintType.TRY_HARDER] = true };

    /// <returns>The decoded text, or null when there is no readable QR code.</returns>
    public static string? TryDecode(byte[] bgra, int width, int height)
    {
        try
        {
            var source = new RGBLuminanceSource(bgra, width, height, RGBLuminanceSource.BitmapFormat.BGRA32);
            var result = new QRCodeReader().decode(new BinaryBitmap(new HybridBinarizer(source)), Hints);
            return string.IsNullOrEmpty(result?.Text) ? null : result.Text;
        }
        catch (Exception e) when (e is ReaderException or ArgumentException or IndexOutOfRangeException)
        {
            return null;
        }
    }
}
