using System.Collections.Concurrent;
using ClipNest.Data;
using ClipNest.Platform;
using ClipNest.Platform.Shell;
using Microsoft.UI.Dispatching;

namespace ClipNest.App.Launcher;

/// <summary>
/// ClipNest's own file index for when Everything isn't running: walks the configured folders on a low-priority thread,
/// then keeps them current with FileSystemWatcher. A full rescan on every start removes whatever changed while closed.
/// </summary>
internal sealed class FileIndexer : IDisposable
{
    private const int MaxEntries = 300_000;
    private const int BatchSize = 2000;

    private readonly AppHost _host;
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly ConcurrentDictionary<string, string> _changed = new(StringComparer.OrdinalIgnoreCase); // path → root
    private readonly ConcurrentDictionary<string, byte> _deleted = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherQueueTimer _flush;
    private CancellationTokenSource? _scan;
    private long _scanId;
    private volatile bool _scanning;
    private volatile bool _disposed;
    private int _flushing;
    private int _restartPending;

    public FileIndexer(AppHost host)
    {
        _host = host;
        _flush = host.UI.CreateTimer();
        _flush.Interval = TimeSpan.FromSeconds(2);
        _flush.Tick += (_, _) => Flush();
    }

    public static IReadOnlyList<string> DefaultRoots { get; } =
    [
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
        .. AppCatalog.StartMenuFolders,
    ];

    public IReadOnlyList<string> Roots => (_host.Settings.FileIndexFolders.Count > 0 ? _host.Settings.FileIndexFolders : DefaultRoots)
        .Where(r => r.Length > 0).Select(r => Path.TrimEndingDirectorySeparator(Path.GetFullPath(r))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public bool IsScanning => _scanning;

    public event Action? StateChanged;

    /// <summary>(Re)starts watching and a full scan of <see cref="Roots"/>; drops rows of roots no longer configured.</summary>
    public void Restart()
    {
        if (_disposed) return;
        _host.FileStore.RecreateIfNeeded(); // a file found corrupt at run time is replaced before the rescan refills it
        StopWatching();
        _scan?.Cancel();
        var scanId = DateTime.UtcNow.Ticks;
        Interlocked.Exchange(ref _scanId, scanId); // watcher updates get the id of the scan in progress, so they survive DeleteStaleFiles
        if (!_host.Settings.IsLauncherSourceOn("files"))
        {
            SetScanningNow(false);
            return;
        }

        var roots = Roots.Where(Directory.Exists).ToList();
        foreach (var root in roots) Watch(root);
        _flush.Start();

        SetScanningNow(true);
        var cts = _scan = new CancellationTokenSource();
        var excludes = _host.Settings.FileIndexExcludes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var thread = new Thread(() => ScanAll(roots, excludes, scanId, cts.Token)) { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "File index" };
        thread.Start();
    }

    private void ScanAll(List<string> roots, HashSet<string> excludes, long scanId, CancellationToken ct)
    {
        try
        {
            foreach (var old in _host.FileStore.FileIndexRoots().Where(r => !roots.Contains(r, StringComparer.OrdinalIgnoreCase)))
            {
                ct.ThrowIfCancellationRequested();
                Write(() => _host.FileStore.DeleteFilesUnderRoot(old));
            }

            var total = 0;
            foreach (var root in roots)
            {
                var batch = new List<FileEntry>(BatchSize);
                foreach (var entry in Enumerate(root, excludes, ct))
                {
                    batch.Add(entry);
                    if (batch.Count == BatchSize)
                    {
                        ct.ThrowIfCancellationRequested();
                        Write(() => _host.FileStore.UpsertFiles(batch, root, scanId));
                        batch.Clear();
                    }
                    if (++total >= MaxEntries) break;
                }
                ct.ThrowIfCancellationRequested();
                Write(() => _host.FileStore.UpsertFiles(batch, root, scanId));
                // Only the current scan may delete stale rows; a superseded one would remove what its successor wrote. A capped scan keeps older rows.
                if (total < MaxEntries && Interlocked.Read(ref _scanId) == scanId)
                {
                    ct.ThrowIfCancellationRequested();
                    Write(() => _host.FileStore.DeleteStaleFiles(root, scanId));
                }
                if (total >= MaxEntries)
                {
                    Log.Warn($"File index reached {MaxEntries} entries; remaining folders are skipped");
                    break;
                }
            }
            Log.Info($"File index: {total} entries in {roots.Count} folders");
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e) when (_disposed || ct.IsCancellationRequested)
        {
            Log.Warn("File index scan stopped: " + e.Message); // the database closed under us on shutdown
        }
        catch (Exception e)
        {
            Log.Error("File index scan", e);
        }
        finally
        {
            if (!ct.IsCancellationRequested && Interlocked.Read(ref _scanId) == scanId) SetScanning(false); // a superseded scan leaves the flag to its successor
        }
    }

    /// <summary>
    /// Directory enumeration runs at the lowest priority, but index writes hold the store's lock: a starved low-priority thread
    /// must not keep a search waiting, so they run at normal priority.
    /// </summary>
    private static void Write(Action action)
    {
        var thread = Thread.CurrentThread;
        var old = thread.Priority;
        thread.Priority = ThreadPriority.Normal;
        try { action(); }
        finally { thread.Priority = old; }
    }

    private static IEnumerable<FileEntry> Enumerate(string root, HashSet<string> excludes, CancellationToken ct)
    {
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System, // reparse points stay: OneDrive placeholders are indexed without being hydrated
        };
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var dir = pending.Pop();
            List<FileSystemInfo> children;
            try
            {
                children = new DirectoryInfo(dir).EnumerateFileSystemInfos("*", options).ToList();
            }
            catch (Exception)
            {
                continue;
            }
            foreach (var child in children)
            {
                var isDir = child is DirectoryInfo;
                if (isDir && excludes.Contains(child.Name)) continue;
                yield return new FileEntry(child.FullName, child.Name, isDir, new DateTimeOffset(child.LastWriteTimeUtc, TimeSpan.Zero));
                if (isDir && ((child.Attributes & FileAttributes.ReparsePoint) == 0 || child.LinkTarget is null)) pending.Push(child.FullName); // symlinks and junctions are listed but not followed (loops)
            }
        }
    }

    private void Watch(string root)
    {
        try
        {
            var w = new FileSystemWatcher(root)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite,
                InternalBufferSize = 64 * 1024,
            };
            w.Created += (_, e) => _changed[e.FullPath] = root;
            w.Changed += (_, e) => _changed[e.FullPath] = root;
            w.Deleted += (_, e) => _deleted[e.FullPath] = 0;
            w.Renamed += (_, e) =>
            {
                _deleted[e.OldFullPath] = 0;
                _changed[e.FullPath] = root;
            };
            w.Error += (_, e) =>
            {
                Log.Warn($"File watcher {root}: {e.GetException().Message}; rescanning");
                if (_disposed || Interlocked.Exchange(ref _restartPending, 1) == 1) return; // several overflowing roots restart once
                _host.UI.TryEnqueue(() =>
                {
                    Interlocked.Exchange(ref _restartPending, 0);
                    Restart();
                });
            };
            w.EnableRaisingEvents = true;
            _watchers.Add(w);
        }
        catch (Exception e)
        {
            Log.Warn($"Can't watch {root}: {e.Message}");
        }
    }

    private void Flush()
    {
        if (_disposed || (_changed.IsEmpty && _deleted.IsEmpty)) return;
        if (Interlocked.CompareExchange(ref _flushing, 1, 0) != 0) return; // the previous flush is still writing; the next tick picks these up
        var deleted = new List<string>();
        foreach (var key in _deleted.Keys)
            if (_deleted.TryRemove(key, out _)) deleted.Add(key);
        var changed = new List<KeyValuePair<string, string>>();
        foreach (var key in _changed.Keys)
            if (_changed.TryRemove(key, out var root)) changed.Add(new(key, root));
        var excludes = _host.Settings.FileIndexExcludes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var scanId = Interlocked.Read(ref _scanId);
        _ = Task.Run(() =>
        {
            try
            {
                _host.FileStore.DeleteFiles(deleted);
                foreach (var group in changed.GroupBy(c => c.Value, StringComparer.OrdinalIgnoreCase))
                {
                    var entries = new List<FileEntry>();
                    foreach (var (path, _) in group)
                    {
                        if (path.Split(Path.DirectorySeparatorChar).Any(excludes.Contains)) continue;
                        FileSystemInfo info = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
                        if (!info.Exists || (info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                        entries.Add(new FileEntry(info.FullName, info.Name, info is DirectoryInfo, new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero)));
                    }
                    _host.FileStore.UpsertFiles(entries, group.Key, scanId);
                }
            }
            catch (Exception e) when (_disposed)
            {
                Log.Warn("File index update stopped: " + e.Message);
            }
            catch (Exception e)
            {
                Log.Error("File index update", e);
            }
            finally
            {
                Interlocked.Exchange(ref _flushing, 0);
            }
        });
    }

    private void SetScanning(bool value)
    {
        _scanning = value;
        _host.UI.TryEnqueue(() => StateChanged?.Invoke());
    }

    /// <summary>For the UI thread.</summary>
    private void SetScanningNow(bool value)
    {
        if (_scanning == value) return;
        _scanning = value;
        StateChanged?.Invoke();
    }

    private void StopWatching()
    {
        foreach (var w in _watchers) w.Dispose();
        _watchers.Clear();
        _flush.Stop();
    }

    public void Dispose()
    {
        _disposed = true;
        _scan?.Cancel();
        StopWatching();
    }
}
