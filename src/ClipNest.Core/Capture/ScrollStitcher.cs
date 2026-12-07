using System.Runtime.InteropServices;

namespace ClipNest.Core.Capture;

/// <summary>
/// Joins frames of a scrolling region into one tall image. Each new frame is compared with the previous one: rows
/// that stay put (sticky headers and footers) are recognized, and the shift of the scrolling part is found by
/// matching row hashes. Only the rows that scrolled into view are appended.
/// </summary>
public sealed class ScrollStitcher(int width, int height, int maxHeight = 30000)
{
    private readonly int _stride = width * 4;
    private readonly List<byte[]> _rows = [];   // the scrolled content so far (without the footer)
    private byte[][]? _footer;                    // sticky rows at the bottom of the last frame
    private byte[][]? _previous;
    private ulong[]? _previousHashes;

    public int Width => width;

    /// <summary>Height of the image so far.</summary>
    public int Height => _rows.Count + (_footer?.Length ?? 0) + (_rows.Count == 0 && _previous is not null ? _previous.Length : 0);

    public int Frames { get; private set; }

    public bool IsFull => Height >= maxHeight;

    /// <summary>
    /// Adds a frame (BGRA, width × height). Returns false when nothing new scrolled into view (the end was reached, or
    /// the frame could not be matched).
    /// </summary>
    public bool Add(ReadOnlySpan<byte> frame)
    {
        var rows = SplitRows(frame);
        var hashes = rows.Select(Hash).ToArray();
        var flat = rows.Select(IsFlat).ToArray();
        Frames++;
        if (_previous is null)
        {
            _previous = rows;
            _previousHashes = hashes;
            return true;
        }

        var prev = _previousHashes!;
        int top = 0, bottom = 0;
        while (top < height && prev[top] == hashes[top]) top++;
        if (top == height) return false; // identical: nothing moved
        while (bottom < height - top && prev[height - 1 - bottom] == hashes[height - 1 - bottom]) bottom++;

        var shift = FindShift(prev, hashes, flat, top, height - bottom);
        if (shift <= 0) return false;

        if (_rows.Count == 0)
        {
            // Second frame: the first one up to its footer is the start of the image.
            for (var y = 0; y < height - bottom; y++) _rows.Add(_previous[y]);
        }
        var end = height - bottom;
        for (var y = Math.Max(top, end - shift); y < end && !IsFull; y++) _rows.Add(rows[y]);
        _footer = rows[end..];
        _previous = rows;
        _previousHashes = hashes;
        return true;
    }

    /// <summary>
    /// How far the region between <paramref name="top"/> and <paramref name="end"/> scrolled up: the shift s with the
    /// most matching rows (new[y] == old[y + s]). Rows of a single color count for nothing, since they match anywhere.
    /// </summary>
    private static int FindShift(ulong[] old, ulong[] cur, bool[] flat, int top, int end)
    {
        var span = end - top;
        var best = 0;
        var bestScore = 0;
        for (var s = 1; s < span; s++)
        {
            int score = 0, compared = 0;
            for (var y = top; y + s < end; y++)
            {
                if (flat[y]) continue;
                compared++;
                if (cur[y] == old[y + s]) score++;
            }
            // Most of the overlap has to agree, and the overlap must not be trivially small.
            if (compared < 4 || score < compared * 0.9) continue;
            if (score > bestScore)
            {
                bestScore = score;
                best = s;
            }
        }
        return best;
    }

    private byte[][] SplitRows(ReadOnlySpan<byte> frame)
    {
        var rows = new byte[height][];
        for (var y = 0; y < height; y++) rows[y] = frame.Slice(y * _stride, _stride).ToArray();
        return rows;
    }

    private static bool IsFlat(byte[] row)
    {
        var first = MemoryMarshal.Read<uint>(row);
        var pixels = MemoryMarshal.Cast<byte, uint>(row);
        foreach (var p in pixels)
        {
            if (p != first) return false;
        }
        return true;
    }

    private static ulong Hash(byte[] row)
    {
        // FNV-1a over 64-bit words: fast and good enough to tell rows apart.
        var h = 14695981039346656037UL;
        foreach (var word in MemoryMarshal.Cast<byte, ulong>(row))
        {
            h ^= word;
            h *= 1099511628211UL;
        }
        for (var i = row.Length & ~7; i < row.Length; i++)
        {
            h ^= row[i];
            h *= 1099511628211UL;
        }
        return h;
    }

    /// <summary>The stitched image (BGRA).</summary>
    public (byte[] Bgra, int Width, int Height) Result()
    {
        var all = new List<byte[]>(_rows.Count + (_footer?.Length ?? 0));
        if (_rows.Count == 0 && _previous is not null) all.AddRange(_previous);
        else
        {
            all.AddRange(_rows);
            if (_footer is not null) all.AddRange(_footer);
        }
        var result = new byte[all.Count * _stride];
        for (var y = 0; y < all.Count; y++) Buffer.BlockCopy(all[y], 0, result, y * _stride, _stride);
        return (result, width, all.Count);
    }
}
