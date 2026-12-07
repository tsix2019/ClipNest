using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using ClipNest.Core.Launcher;
using ClipNest.Platform.Native;

namespace ClipNest.Platform.Files;

public sealed record EverythingResult(string Path, bool IsDirectory, DateTimeOffset? Modified);

/// <summary>Queries a running Everything (voidtools) through its documented WM_COPYDATA protocol. No DLL needed.</summary>
public sealed class EverythingClient : IDisposable
{
    private const nint CopyDataQuery2W = 18;
    private const uint RequestFullPath = 0x4, RequestDateModified = 0x40;
    private const uint SortNameAscending = 1;
    private const uint ItemFolder = 0x1;

    private readonly MessageWindow _window;
    private readonly ConcurrentDictionary<uint, (nint Target, TaskCompletionSource<IReadOnlyList<EverythingResult>> Tcs)> _pending = new();
    private int _nextId = 0x434E0000; // reply ids; any value that is not a real dwData Everything would send

    public EverythingClient(MessageWindow window)
    {
        _window = window;
        _window.AllowFromLowerIntegrity(ShellNative.WM_COPYDATA); // Everything may run unelevated while we run as admin
        _window.AddHandler(OnMessage);
    }

    public bool IsAvailable => FindEverything() != 0;

    /// <summary>Same check without a client (settings page status).</summary>
    public static bool IsEverythingRunning => FindEverything() != 0;

    private static nint FindEverything()
    {
        var h = ShellNative.FindWindowW("EVERYTHING_TASKBAR_NOTIFICATION", null);
        return h != 0 ? h : ShellNative.FindWindowW("EVERYTHING_TASKBAR_NOTIFICATION_(1.5a)", null);
    }

    /// <summary>"folder: ext:png;jpg dm:>=2026-12-01 term1 term2" (terms with spaces are quoted).</summary>
    public static string BuildSearch(IReadOnlyList<string> terms, FileKindFilter kind, DateTimeOffset? since)
    {
        var parts = new List<string>();
        switch (kind)
        {
            case FileKindFilter.Folder: parts.Add("folder:"); break;
            case FileKindFilter.File: parts.Add("file:"); break;
            case FileKindFilter.Any: break;
            default: parts.Add("ext:" + string.Join(';', FileKinds.Extensions(kind).Select(e => e.TrimStart('.')))); break;
        }
        if (since is { } s) parts.Add("dm:>=" + s.LocalDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        foreach (var raw in terms)
        {
            var t = raw.Replace("\"", "", StringComparison.Ordinal).Trim();
            if (t.Length > 0) parts.Add(t.Contains(' ') ? $"\"{t}\"" : t);
        }
        return string.Join(' ', parts);
    }

    public async Task<IReadOnlyList<EverythingResult>?> SearchAsync(string search, int max, TimeSpan timeout, CancellationToken ct)
    {
        var target = FindEverything();
        if (target == 0) return null;

        var id = (uint)Interlocked.Increment(ref _nextId);
        var tcs = new TaskCompletionSource<IReadOnlyList<EverythingResult>>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = (target, tcs);
        try
        {
            var text = Encoding.Unicode.GetBytes(search + "\0");
            var payload = new byte[7 * 4 + text.Length];
            uint[] header =
            [
                (uint)_window.Handle,                      // reply_hwnd (HWNDs fit in 32 bits)
                id,                                        // reply_copydata_message
                0,                                         // search_flags
                0,                                         // offset
                (uint)max,                                 // max_results
                RequestFullPath | RequestDateModified,     // request_flags
                SortNameAscending,                         // sort_type
            ];
            for (var i = 0; i < header.Length; i++) BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(i * 4), header[i]);
            text.CopyTo(payload, 28);

            // Everything answers with its own WM_COPYDATA to our message window (UI thread), possibly before Send returns.
            // One budget for send + reply: the reply wait only gets what the send left over.
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            var sent = await Task.Run(() => Send(target, payload, timeout), ct);
            if (!sent) return tcs.Task.IsCompletedSuccessfully ? tcs.Task.Result : null; // a reply that arrived before the timeout still counts
            var left = timeout - System.Diagnostics.Stopwatch.GetElapsedTime(started);
            if (left <= TimeSpan.Zero) return tcs.Task.IsCompletedSuccessfully ? tcs.Task.Result : null;
            return await tcs.Task.WaitAsync(left, ct);
        }
        catch (TimeoutException)
        {
            return null;
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    private unsafe bool Send(nint target, byte[] payload, TimeSpan timeout)
    {
        fixed (byte* p = payload)
        {
            var cds = new ShellNative.COPYDATASTRUCT { dwData = CopyDataQuery2W, cbData = (uint)payload.Length, lpData = p };
            return ShellNative.SendMessageTimeoutW(target, ShellNative.WM_COPYDATA, _window.Handle, (nint)(&cds),
                ShellNative.SMTO_ABORTIFHUNG, (uint)timeout.TotalMilliseconds, out var ok) != 0 && ok != 0;
        }
    }

    private unsafe bool OnMessage(uint msg, nint wParam, nint lParam, out nint result)
    {
        result = 0;
        if (msg != ShellNative.WM_COPYDATA || lParam == 0) return false;
        var cds = (ShellNative.COPYDATASTRUCT*)lParam;
        if (!_pending.TryGetValue((uint)cds->dwData, out var entry)) return false;
        if (!IsFromTarget(wParam, entry.Target)) return false; // only the Everything we asked may answer
        var tcs = entry.Tcs;
        try
        {
            tcs.TrySetResult(ParseList((byte*)cds->lpData, (int)cds->cbData));
        }
        catch (Exception e)
        {
            tcs.TrySetException(e);
        }
        result = 1;
        return true;
    }

    /// <summary>The reply's sender is the window we queried, or another window of the same process.</summary>
    internal static bool IsFromTarget(nint sender, nint target)
    {
        if (sender == 0 || target == 0) return false;
        if (sender == target) return true;
        User32.GetWindowThreadProcessId(sender, out var senderPid);
        User32.GetWindowThreadProcessId(target, out var targetPid);
        return senderPid != 0 && senderPid == targetPid;
    }

    /// <summary>A FILETIME as a date; null when it is unset or outside the range DateTimeOffset can hold.</summary>
    internal static DateTimeOffset? TryFileTime(long ft)
    {
        if (ft <= 0 || ft == -1) return null;
        try
        {
            return DateTimeOffset.FromFileTime(ft).ToUniversalTime();
        }
        catch (ArgumentOutOfRangeException)
        {
            return null; // one bad date must not drop the whole reply
        }
    }

    /// <summary>Parses an EVERYTHING_IPC_LIST2 reply. Anything that points outside <paramref name="length"/> is skipped, never read.</summary>
    internal static unsafe IReadOnlyList<EverythingResult> ParseList(byte* data, int length)
    {
        if (length < 20) return [];
        var header = (uint*)data;
        var count = (long)header[1];
        var requested = header[3];
        count = Math.Min(count, (length - 20) / 8); // item table must fit in the buffer
        var list = new List<EverythingResult>((int)count);
        for (var i = 0; i < count; i++)
        {
            var itemAt = 20 + i * 8;
            var flags = *(uint*)(data + itemAt);
            long pos = *(uint*)(data + itemAt + 4);
            string? path = null;
            DateTimeOffset? modified = null;
            if ((requested & RequestFullPath) != 0)
            {
                if (pos + 4 > length) break;
                var len = (long)*(uint*)(data + pos);
                if (pos + 4 + (len + 1) * 2 > length) break;
                path = new string((char*)(data + pos + 4), 0, (int)len);
                pos += 4 + (len + 1) * 2;
            }
            if ((requested & RequestDateModified) != 0)
            {
                if (pos + 8 > length) break;
                var ft = *(long*)(data + pos);
                modified = TryFileTime(ft);
            }
            if (path is not null) list.Add(new EverythingResult(path, (flags & ItemFolder) != 0, modified));
        }
        return list;
    }

    public void Dispose()
    {
        _window.RemoveHandler(OnMessage);
        foreach (var entry in _pending.Values) entry.Tcs.TrySetCanceled();
    }
}
