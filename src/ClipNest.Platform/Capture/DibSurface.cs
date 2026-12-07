using ClipNest.Core.Capture;
using ClipNest.Platform.Native;
using static ClipNest.Platform.Native.Gdi32;

namespace ClipNest.Platform.Capture;

/// <summary>
/// A 32-bit top-down DIB section selected into its own memory DC: GDI and GDI+ draw into <see cref="Hdc"/>, and the
/// pixels (BGRA, stride = width × 4) are directly readable and writable through <see cref="Pixels"/>.
/// </summary>
public sealed unsafe class DibSurface : IDisposable
{
    private nint _bitmap;
    private nint _oldBitmap;
    private byte* _bits;

    public DibSurface(int width, int height)
    {
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
        Hdc = CreateCompatibleDC(0);
        var bmi = new BITMAPINFOHEADER
        {
            biSize = (uint)sizeof(BITMAPINFOHEADER),
            biWidth = Width,
            biHeight = -Height, // top-down
            biPlanes = 1,
            biBitCount = 32,
            biCompression = BI_RGB,
        };
        _bitmap = CreateDIBSection(Hdc, &bmi, DIB_RGB_COLORS, out var bits, 0, 0);
        if (_bitmap == 0 || bits == null)
        {
            DeleteDC(Hdc);
            throw new OutOfMemoryException($"CreateDIBSection {Width}×{Height} failed");
        }
        _bits = (byte*)bits;
        _oldBitmap = SelectObject(Hdc, _bitmap);
    }

    public nint Hdc { get; private set; }

    public int Width { get; }

    public int Height { get; }

    public int ByteLength => Width * Height * 4;

    /// <summary>The pixels. Call <see cref="Gdi32.GdiFlush"/> (or <see cref="Flush"/>) after GDI drawing before reading.</summary>
    public Span<byte> Pixels => new(_bits, ByteLength);

    public void Flush() => GdiFlush();

    /// <summary>Copies a rectangle of a BGRA buffer to (<paramref name="dest"/>) on this surface (clipped).</summary>
    public void CopyFrom(ReadOnlySpan<byte> bgra, int srcWidth, RectI srcArea, PointI dest)
    {
        var srcHeight = bgra.Length / 4 / srcWidth;
        var area = srcArea.Intersect(new RectI(0, 0, srcWidth, srcHeight));
        var target = new RectI(dest.X + area.X - srcArea.X, dest.Y + area.Y - srcArea.Y, area.Width, area.Height)
            .Intersect(new RectI(0, 0, Width, Height));
        if (target.IsEmpty) return;
        int sx = area.X + target.X - (dest.X + area.X - srcArea.X), sy = area.Y + target.Y - (dest.Y + area.Y - srcArea.Y);
        var pixels = Pixels;
        for (var y = 0; y < target.Height; y++)
        {
            bgra.Slice(((sy + y) * srcWidth + sx) * 4, target.Width * 4)
                .CopyTo(pixels.Slice(((target.Y + y) * Width + target.X) * 4, target.Width * 4));
        }
    }

    /// <summary>Copies <paramref name="src"/> of this surface to <paramref name="dest"/> on another DC.</summary>
    public void BlitTo(nint hdc, RectI src, PointI dest)
    {
        if (src.IsEmpty) return;
        BitBlt(hdc, dest.X, dest.Y, src.Width, src.Height, Hdc, src.X, src.Y, SRCCOPY);
    }

    /// <summary>Scales <paramref name="src"/> into <paramref name="dest"/>.</summary>
    /// <param name="smooth">Average pixels when shrinking (pins zoomed out); otherwise keep them sharp.</param>
    public void StretchTo(nint hdc, RectI src, RectI dest, bool smooth = false)
    {
        SetStretchBltMode(hdc, smooth ? HALFTONE : COLORONCOLOR);
        StretchBlt(hdc, dest.X, dest.Y, dest.Width, dest.Height, Hdc, src.X, src.Y, src.Width, src.Height, SRCCOPY);
    }

    public byte[] ToArray()
    {
        Flush();
        return Pixels.ToArray();
    }

    /// <summary>GDI leaves alpha at 0 where it draws; PNG export needs opaque pixels.</summary>
    public void MakeOpaque()
    {
        Flush();
        var p = Pixels;
        for (var i = 3; i < p.Length; i += 4) p[i] = 255;
    }

    public void Dispose()
    {
        if (Hdc == 0) return;
        SelectObject(Hdc, _oldBitmap);
        DeleteObject(_bitmap);
        DeleteDC(Hdc);
        Hdc = 0;
        _bitmap = 0;
        _bits = null;
    }
}
