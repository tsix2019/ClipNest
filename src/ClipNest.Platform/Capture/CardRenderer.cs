using ClipNest.Core;

namespace ClipNest.Platform.Capture;

/// <summary>An image to pin: BGRA pixels (top-down, opaque).</summary>
public sealed record PinImage(byte[] Bgra, int Width, int Height);

/// <summary>Renders text and colors as small card images, so anything in the history can be pinned to the screen.</summary>
public static class CardRenderer
{
    private const int MaxChars = 4000;

    public static PinImage Text(string text, double scale, bool dark)
    {
        text = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\t", "    ").TrimEnd();
        if (text.Length > MaxChars) text = text[..MaxChars] + "…";
        if (text.Length == 0) text = " ";
        var size = (int)Math.Round(14 * scale);
        var pad = (int)Math.Round(14 * scale);
        var maxWidth = (float)(460 * scale);

        float w, h;
        using (var probe = new DibSurface(1, 1))
        using (var p = new Painter(probe.Hdc))
            (w, h) = p.MeasureWrapped(text, size, maxWidth);

        var width = (int)Math.Ceiling(w) + 2 * pad;
        var height = Math.Min((int)Math.Ceiling(h) + 2 * pad, (int)(1200 * scale));
        using var surface = new DibSurface(width, height);
        using (var p = new Painter(surface.Hdc))
        {
            p.FillRect(0, 0, width, height, dark ? 0xFF2B2B2Bu : 0xFFFFFFFFu);
            p.Rect(0.5f, 0.5f, width - 1, height - 1, dark ? 0x40FFFFFFu : 0x30000000u, 1);
            p.TextWrapped(text, new RectF(pad, pad, width - 2 * pad + 2, height - 2 * pad), size, dark ? 0xFFEDEDEDu : 0xFF1F1F1Fu);
        }
        surface.MakeOpaque();
        return new PinImage(surface.ToArray(), width, height);
    }

    /// <param name="argb">The color (alpha ignored).</param>
    /// <param name="label">Shown under the swatch, e.g. "#1E90FF".</param>
    public static PinImage Color(uint argb, string label, double scale)
    {
        int width = (int)Math.Round(180 * scale), swatch = (int)Math.Round(96 * scale), strip = (int)Math.Round(32 * scale);
        using var surface = new DibSurface(width, swatch + strip);
        using (var p = new Painter(surface.Hdc))
        {
            p.FillRect(0, 0, width, swatch, argb | 0xFF000000);
            p.FillRect(0, swatch, width, strip, 0xFFFFFFFF);
            p.TextCentered(label, new RectF(0, swatch, width, strip), (int)Math.Round(14 * scale), 0xFF1F1F1F, family: Painter.FallbackFamily);
            p.Rect(0.5f, 0.5f, width - 1, swatch + strip - 1, 0x30000000, 1);
        }
        surface.MakeOpaque();
        return new PinImage(surface.ToArray(), width, swatch + strip);
    }

    /// <summary>Parses "#RRGGBB" (as stored for color items) into 0xFFRRGGBB.</summary>
    public static uint? ParseColor(string? hex)
    {
        if (!ClipClassifier.TryParseColor(hex ?? "", out var normalized)) return null;
        return 0xFF000000 | Convert.ToUInt32(normalized.TrimStart('#')[..6], 16);
    }
}
