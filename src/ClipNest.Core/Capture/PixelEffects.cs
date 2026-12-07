namespace ClipNest.Core.Capture;

/// <summary>Operations on 32-bit BGRA, top-down, tightly packed (stride = width × 4) pixel buffers.</summary>
public static class PixelEffects
{
    /// <summary>Copies <paramref name="area"/> (clipped to the image) into a new buffer.</summary>
    public static byte[] Crop(ReadOnlySpan<byte> bgra, int width, RectI area)
    {
        var height = bgra.Length / 4 / width;
        var a = area.Intersect(new RectI(0, 0, width, height));
        var result = new byte[a.Width * a.Height * 4];
        for (var y = 0; y < a.Height; y++)
            bgra.Slice(((a.Y + y) * width + a.X) * 4, a.Width * 4).CopyTo(result.AsSpan(y * a.Width * 4));
        return result;
    }

    /// <summary>Replaces each <paramref name="block"/>-sized cell of <paramref name="area"/> with its average color.</summary>
    public static void Mosaic(Span<byte> bgra, int width, int height, RectI area, int block)
    {
        var a = area.Intersect(new RectI(0, 0, width, height));
        if (a.IsEmpty) return;
        block = Math.Max(2, block);
        // Cells are aligned to the image, not the area, so neighbouring mosaics line up.
        var startX = a.X / block * block;
        var startY = a.Y / block * block;
        for (var cy = startY; cy < a.Bottom; cy += block)
        {
            for (var cx = startX; cx < a.Right; cx += block)
            {
                var cell = new RectI(cx, cy, block, block).Intersect(a);
                if (cell.IsEmpty) continue;
                long b = 0, g = 0, r = 0, n = 0;
                for (var y = cell.Y; y < cell.Bottom; y++)
                {
                    var i = (y * width + cell.X) * 4;
                    for (var x = 0; x < cell.Width; x++, i += 4)
                    {
                        b += bgra[i];
                        g += bgra[i + 1];
                        r += bgra[i + 2];
                        n++;
                    }
                }
                byte bb = (byte)(b / n), gg = (byte)(g / n), rr = (byte)(r / n);
                for (var y = cell.Y; y < cell.Bottom; y++)
                {
                    var i = (y * width + cell.X) * 4;
                    for (var x = 0; x < cell.Width; x++, i += 4)
                    {
                        bgra[i] = bb;
                        bgra[i + 1] = gg;
                        bgra[i + 2] = rr;
                        bgra[i + 3] = 255;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Blurs <paramref name="area"/> with three box-blur passes (close to a Gaussian). Pixels outside the area are read
    /// at the edges but never written.
    /// </summary>
    public static void Blur(Span<byte> bgra, int width, int height, RectI area, int radius)
    {
        var a = area.Intersect(new RectI(0, 0, width, height));
        if (a.IsEmpty || radius < 1) return;
        var buf = Crop(bgra, width, a);
        var tmp = new byte[buf.Length];
        for (var pass = 0; pass < 3; pass++)
        {
            BoxHorizontal(buf, tmp, a.Width, a.Height, radius);
            BoxVertical(tmp, buf, a.Width, a.Height, radius);
        }
        for (var y = 0; y < a.Height; y++)
        {
            var row = y * a.Width * 4;
            for (var x = 0; x < a.Width; x++) buf[row + x * 4 + 3] = 255;
            buf.AsSpan(row, a.Width * 4).CopyTo(bgra.Slice(((a.Y + y) * width + a.X) * 4));
        }
    }

    private static void BoxHorizontal(byte[] src, byte[] dst, int w, int h, int r)
    {
        var span = 2 * r + 1;
        for (var y = 0; y < h; y++)
        {
            var row = y * w * 4;
            for (var c = 0; c < 3; c++)
            {
                // Edge pixels repeat past the ends.
                int sum = 0;
                for (var k = -r; k <= r; k++) sum += src[row + Math.Clamp(k, 0, w - 1) * 4 + c];
                for (var x = 0; x < w; x++)
                {
                    dst[row + x * 4 + c] = (byte)(sum / span);
                    var add = Math.Min(x + r + 1, w - 1);
                    var drop = Math.Max(x - r, 0);
                    sum += src[row + add * 4 + c] - src[row + drop * 4 + c];
                }
            }
        }
    }

    private static void BoxVertical(byte[] src, byte[] dst, int w, int h, int r)
    {
        var span = 2 * r + 1;
        var stride = w * 4;
        for (var x = 0; x < w; x++)
        {
            for (var c = 0; c < 3; c++)
            {
                var col = x * 4 + c;
                int sum = 0;
                for (var k = -r; k <= r; k++) sum += src[Math.Clamp(k, 0, h - 1) * stride + col];
                for (var y = 0; y < h; y++)
                {
                    dst[y * stride + col] = (byte)(sum / span);
                    var add = Math.Min(y + r + 1, h - 1);
                    var drop = Math.Max(y - r, 0);
                    sum += src[add * stride + col] - src[drop * stride + col];
                }
            }
        }
    }

    /// <summary>Darkens every pixel to <paramref name="keep"/>/256 of its value (the dim layer outside a selection).</summary>
    public static void Dim(ReadOnlySpan<byte> src, Span<byte> dst, int keep)
    {
        for (var i = 0; i < src.Length; i += 4)
        {
            dst[i] = (byte)(src[i] * keep >> 8);
            dst[i + 1] = (byte)(src[i + 1] * keep >> 8);
            dst[i + 2] = (byte)(src[i + 2] * keep >> 8);
            dst[i + 3] = 255;
        }
    }

    /// <summary>The color at (x, y) as (r, g, b).</summary>
    public static (byte R, byte G, byte B) ColorAt(ReadOnlySpan<byte> bgra, int width, int x, int y)
    {
        var i = (y * width + x) * 4;
        return (bgra[i + 2], bgra[i + 1], bgra[i]);
    }
}

public enum ColorFormat
{
    Hex,
    Rgb,
    Hsl,
}

/// <summary>Text forms of a picked color (the overlay's C key copies the current one, Shift cycles).</summary>
public static class ColorText
{
    public static string Format(byte r, byte g, byte b, ColorFormat format)
    {
        var forms = ColorFormats.All($"#{r:X2}{g:X2}{b:X2}");
        return format switch
        {
            ColorFormat.Rgb => forms[2],
            ColorFormat.Hsl => forms[3],
            _ => forms[0],
        };
    }

    public static ColorFormat Next(ColorFormat f) => f switch
    {
        ColorFormat.Hex => ColorFormat.Rgb,
        ColorFormat.Rgb => ColorFormat.Hsl,
        _ => ColorFormat.Hex,
    };
}
