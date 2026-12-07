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

    public bool IsScanning { get; private set; } // written on the scan thread, read on the UI thread

    public event Action? StateChanged;

    /// <summary>(Re)starts watching and a full scan of <see cref="Roots"/>; drops rows of roots no longer configured.</summary>
    public void Restart()
    {
        StopWatching();
        _scan?.Cancel();
        if (!_host.Settings.IsLauncherSourceOn("files")) return;

        var roots = Roots.Where(Directory.Exists).ToList();
        foreach (var root in roots) Watch(root);
        _flush.Start();

        var cts = _scan = new CancellationTokenSource();
        var excludes = _host.Settings.FileIndexExcludes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var thread = new Thread(() => ScanAll(roots, excludes, cts.Token)) { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "File index" };
        thread.Start();
    }

    private void ScanAll(List<string> roots, HashSet<string> excludes, CancellationToken ct)
    {
        SetScanning(true);
        try
        {
            foreach (var old in _host.Repository.FileIndexRoots().Where(r => !roots.Contains(r, StringComparer.OrdinalIgnoreCase)))
                _host.Repository.DeleteFilesUnderRoot(old);

            var scanId = DateTime.UtcNow.Ticks;
            Interlocked.Exchange(ref _scanId, scanId); // watcher updates during the scan get the same id, so they survive DeleteStaleFiles
            var total = 0;
            foreach (var root in roots)
            {
                var batch = new List<FileEntry>(BatchSize);
                foreach (var entry in Enumerate(root, excludes, ct))
                {
                    batch.Add(entry);
                    if (batch.Count == BatchSize)
                    {
                        _host.Repository.UpsertFiles(batch, root, scanId);
                        batch.Clear();
                    }
                    if (++total >= MaxEntries) break;
                }
                _host.Repository.UpsertFiles(batch, root, scanId);
                if (total < MaxEntries) _host.Repository.DeleteStaleFiles(root, scanId); // a capped scan keeps older rows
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
        catch (Exception e)
        {
            Log.Error("File index scan", e);
        }
        finally
        {
            if (!ct.IsCancellationRequested) SetScanning(false); // a superseded scan leaves the flag to its successor
        }
    }

    private static IEnumerable<FileEntry> Enumerate(string root, HashSet<string> excludes, CancellationToken ct)
    {
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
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
                if (isDir) pending.Push(child.FullName);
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
                _host.UI.TryEnqueue(Restart);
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
        if (_changed.IsEmpty && _deleted.IsEmpty) return;
        var deleted = _deleted.Keys.ToList();
        foreach (var d in deleted) _deleted.TryRemove(d, out _);
        var changed = _changed.ToList();
        foreach (var c in changed) _changed.TryRemove(c.Key, out _);
        var excludes = _host.Settings.FileIndexExcludes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var scanId = Interlocked.Read(ref _scanId);
        _ = Task.Run(() =>
        {
            try
            {
                _host.Repository.DeleteFiles(deleted);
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
                    _host.Repository.UpsertFiles(entries, group.Key, scanId);
                }
            }
            catch (Exception e)
            {
                Log.Error("File index update", e);
            }
        });
    }

    private void SetScanning(bool value)
    {
        IsScanning = value;
        _host.UI.TryEnqueue(() => StateChanged?.Invoke());
    }

    private void StopWatching()
    {
        foreach (var w in _watchers) w.Dispose();
        _watchers.Clear();
        _flush.Stop();
    }

    public void Dispose()
    {
        _scan?.Cancel();
        StopWatching();
    }
}
