using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace ClipNest.Platform.Capture;

/// <summary>
/// Writes an animated, looping GIF with the Windows imaging encoder. Frames that repeat the previous one are merged
/// into a longer delay, so idle moments cost nothing. Not thread-safe: call it from one task at a time.
/// </summary>
public sealed class GifWriter : IDisposable
{
    private readonly InMemoryRandomAccessStream _stream = new();
    private readonly int _width;
    private readonly int _height;
    private BitmapEncoder? _encoder;
    private byte[]? _pending;
    private int _pendingDelay;

    private GifWriter(int width, int height)
    {
        _width = width;
        _height = height;
    }

    public int Frames { get; private set; }

    public static async Task<GifWriter> CreateAsync(int width, int height)
    {
        var writer = new GifWriter(width, height);
        writer._encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.GifEncoderId, writer._stream);
        // NETSCAPE2.0 application extension: loop forever.
        await writer._encoder.BitmapContainerProperties.SetPropertiesAsync(new BitmapPropertySet
        {
            { "/appext/Application", new BitmapTypedValue(Encoding.ASCII.GetBytes("NETSCAPE2.0"), PropertyType.UInt8Array) },
            { "/appext/Data", new BitmapTypedValue(new byte[] { 3, 1, 0, 0, 0 }, PropertyType.UInt8Array) },
        });
        return writer;
    }

    /// <param name="bgra">width × height BGRA pixels.</param>
    /// <param name="delayCentiseconds">How long this frame shows (1/100 s).</param>
    public async Task AddAsync(byte[] bgra, int delayCentiseconds)
    {
        if (_pending is not null && bgra.AsSpan().SequenceEqual(_pending))
        {
            _pendingDelay += delayCentiseconds;
            return;
        }
        await FlushPendingAsync();
        _pending = bgra;
        _pendingDelay = delayCentiseconds;
    }

    private async Task FlushPendingAsync()
    {
        if (_pending is null || _encoder is null) return;
        if (Frames > 0) await _encoder.GoToNextFrameAsync();
        _encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)_width, (uint)_height, 96, 96, _pending);
        await _encoder.BitmapProperties.SetPropertiesAsync(new BitmapPropertySet
        {
            { "/grctlext/Delay", new BitmapTypedValue((ushort)Math.Clamp(_pendingDelay, 2, 65535), PropertyType.UInt16) },
        });
        Frames++;
        _pending = null;
    }

    /// <summary>Writes the last frame and returns the GIF file bytes.</summary>
    public async Task<byte[]> FinishAsync()
    {
        await FlushPendingAsync();
        if (_encoder is null || Frames == 0) return [];
        await _encoder.FlushAsync();
        _encoder = null;
        var size = (uint)_stream.Size;
        var buffer = new Windows.Storage.Streams.Buffer(size);
        _stream.Seek(0);
        var read = await _stream.ReadAsync(buffer, size, InputStreamOptions.None);
        return read.ToArray();
    }

    public void Dispose() => _stream.Dispose();
}
