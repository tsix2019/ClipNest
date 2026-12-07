using ClipNest.Core.Capture;

namespace ClipNest.Platform.Capture;

/// <summary>
/// Draws the screenshot watermark: one mark in the bottom-right corner, or a faint repeated pattern. The caller clips
/// to the image.
/// </summary>
public static class Watermark
{
    /// <param name="area">The image area (surface pixels).</param>
    /// <param name="tiled">Repeat over the whole image instead of one corner mark.</param>
    public static void Draw(Painter p, RectI area, string text, bool tiled, double scale)
    {
        text = text.Trim();
        if (text.Length == 0 || area.IsEmpty) return;
        var shortSide = Math.Min(area.Width, area.Height);
        if (tiled)
        {
            var size = Math.Clamp(shortSide / 16, (int)(12 * scale), (int)(28 * scale));
            var (tw, th) = p.Measure(text, size);
            int stepX = (int)tw + (int)(80 * scale), stepY = (int)th + (int)(56 * scale);
            var row = 0;
            for (var y = area.Y + (int)(16 * scale); y < area.Bottom; y += stepY, row++)
            {
                for (var x = area.X - (row % 2 == 1 ? stepX / 2 : 0) + (int)(16 * scale); x < area.Right; x += stepX)
                {
                    p.Text(text, x + 1, y + 1, size, 0x26000000);
                    p.Text(text, x, y, size, 0x40FFFFFF);
                }
            }
            return;
        }
        var cornerSize = Math.Clamp(shortSide / 14, (int)(12 * scale), (int)(32 * scale));
        var (w, h) = p.Measure(text, cornerSize);
        var margin = (int)(Math.Max(8, cornerSize * 0.6));
        float tx = area.Right - w - margin, ty = area.Bottom - h - margin;
        if (tx < area.X || ty < area.Y) return; // too small to carry a watermark
        p.Text(text, tx + 1, ty + 1, cornerSize, 0x66000000);
        p.Text(text, tx, ty, cornerSize, 0xB3FFFFFF);
    }
}
