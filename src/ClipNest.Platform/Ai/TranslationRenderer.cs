using ClipNest.Core;
using ClipNest.Core.Ai;
using ClipNest.Core.Capture;
using ClipNest.Platform.Capture;

namespace ClipNest.Platform.Ai;

/// <summary>Draws translations over the original text of a screenshot.</summary>
public static class TranslationRenderer
{
    /// <param name="blocks">Paragraphs (OCR lines in image pixels).</param>
    /// <param name="translations">One translation per paragraph.</param>
    public static PinImage Render(PinImage image, IReadOnlyList<OcrParagraph> blocks, IReadOnlyList<string> translations)
    {
        using var surface = new DibSurface(image.Width, image.Height);
        surface.CopyFrom(image.Bgra, image.Width, new RectI(0, 0, image.Width, image.Height), default);
        using (var p = new Painter(surface.Hdc))
        {
            for (var i = 0; i < blocks.Count && i < translations.Count; i++)
            {
                var block = blocks[i];
                var text = translations[i].Trim();
                if (text.Length == 0) continue;

                // Cover the original lines with the color around them.
                (byte R, byte G, byte B) bg = default;
                foreach (var line in block.Lines)
                {
                    bg = Translation.Background(image.Bgra, image.Width, image.Height, line.Box);
                    var cover = line.Box.Inflate(1);
                    p.FillRect(cover, ColorMath.Argb(bg.R, bg.G, bg.B));
                }

                var box = block.Box.Inflate(1);
                var lineHeight = (int)block.Lines.Average(l => l.Box.Height);
                var size = Fit(p, text, box, Math.Max(9, (int)(lineHeight * 0.85)));
                var fg = ColorMath.PrefersDarkText(ColorMath.Argb(bg.R, bg.G, bg.B)) ? 0xFF000000u : 0xFFFFFFFFu;
                p.TextWrapped(text, new RectF(box.X, box.Y, box.Width + 4, Math.Max(box.Height, size * 1.6f)), size, fg);
            }
        }
        surface.MakeOpaque();
        return new PinImage(surface.ToArray(), image.Width, image.Height);
    }

    /// <summary>The largest font size (≤ <paramref name="start"/>, ≥ 8) at which the text fits the box when wrapped.</summary>
    private static int Fit(Painter p, string text, RectI box, int start)
    {
        for (var size = start; size > 8; size--)
        {
            var (_, h) = p.MeasureWrapped(text, size, box.Width + 4);
            if (h <= box.Height + size * 0.3) return size;
        }
        return 8;
    }
}
