namespace ClipNest.Core.Capture;

/// <summary>Whole-image operations on BGRA buffers (top-down, stride = width × 4).</summary>
public static class ImageOps
{
    /// <summary>Rotates 90° clockwise; the result is <paramref name="height"/> wide.</summary>
    public static byte[] RotateClockwise(byte[] src, int width, int height)
    {
        var dst = new byte[src.Length];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            // (x, y) → (height − 1 − y, x) in a height × width image.
            var s = (y * width + x) * 4;
            var d = (x * height + (height - 1 - y)) * 4;
            dst[d] = src[s];
            dst[d + 1] = src[s + 1];
            dst[d + 2] = src[s + 2];
            dst[d + 3] = src[s + 3];
        }
        return dst;
    }

    /// <summary>Rotates 90° counter-clockwise; the result is <paramref name="height"/> wide.</summary>
    public static byte[] RotateCounterClockwise(byte[] src, int width, int height)
    {
        var dst = new byte[src.Length];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var s = (y * width + x) * 4;
            var d = ((width - 1 - x) * height + y) * 4;
            dst[d] = src[s];
            dst[d + 1] = src[s + 1];
            dst[d + 2] = src[s + 2];
            dst[d + 3] = src[s + 3];
        }
        return dst;
    }

    public static byte[] FlipHorizontal(byte[] src, int width, int height)
    {
        var dst = new byte[src.Length];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
            Array.Copy(src, (y * width + x) * 4, dst, (y * width + width - 1 - x) * 4, 4);
        return dst;
    }

    public static byte[] FlipVertical(byte[] src, int width, int height)
    {
        var dst = new byte[src.Length];
        var stride = width * 4;
        for (var y = 0; y < height; y++) Array.Copy(src, y * stride, dst, (height - 1 - y) * stride, stride);
        return dst;
    }

    /// <summary>Bilinear resize (used to enlarge small text before OCR).</summary>
    public static byte[] Resize(byte[] src, int width, int height, int newWidth, int newHeight)
    {
        var dst = new byte[newWidth * newHeight * 4];
        var sx = (double)width / newWidth;
        var sy = (double)height / newHeight;
        for (var y = 0; y < newHeight; y++)
        {
            var fy = Math.Max(0, (y + 0.5) * sy - 0.5);
            var y0 = Math.Min((int)fy, height - 1);
            var y1 = Math.Min(y0 + 1, height - 1);
            var wy = fy - y0;
            for (var x = 0; x < newWidth; x++)
            {
                var fx = Math.Max(0, (x + 0.5) * sx - 0.5);
                var x0 = Math.Min((int)fx, width - 1);
                var x1 = Math.Min(x0 + 1, width - 1);
                var wx = fx - x0;
                int i00 = (y0 * width + x0) * 4, i01 = (y0 * width + x1) * 4, i10 = (y1 * width + x0) * 4, i11 = (y1 * width + x1) * 4;
                var d = (y * newWidth + x) * 4;
                for (var c = 0; c < 4; c++)
                {
                    var top = src[i00 + c] * (1 - wx) + src[i01 + c] * wx;
                    var bottom = src[i10 + c] * (1 - wx) + src[i11 + c] * wx;
                    dst[d + c] = (byte)Math.Round(top * (1 - wy) + bottom * wy);
                }
            }
        }
        return dst;
    }
}
