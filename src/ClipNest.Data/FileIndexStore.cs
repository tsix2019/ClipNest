using System.Text;
using ClipNest.Core.Launcher;
using ClipNest.Data.Sqlite;

namespace ClipNest.Data;

public sealed record FileEntry(string Path, string Name, bool IsDirectory, DateTimeOffset Modified);

/// <param name="Terms">Every term must appear in the name, its pinyin initials or its full pinyin.</param>
public sealed record FileSearch(IReadOnlyList<string> Terms, FileKindFilter Kind = FileKindFilter.Any, DateTimeOffset? Since = null, int Limit = 200);

/// <summary>
/// ClipNest's own file index, in its own <c>fileindex.db</c>: a rebuildable cache, so it is neither backed up nor integrity-checked,
/// and a damaged file is simply deleted and recreated (the next scan refills it). Kept apart from <c>clipnest.db</c> so a big index
/// can't slow its start-up check, bloat backups, endanger clipboard history or share its lock.
/// </summary>
public sealed class FileIndexStore : IDisposable
{
    public const int SchemaVersion = 1;

    private SqliteConnection _db;
    private readonly Lock _lock = new();
    private readonly string _path;
    private readonly Action<string>? _warn;
    private bool _needsRecreate;
    private bool _corruptionLogged;

    private FileIndexStore(SqliteConnection connection, string path, Action<string>? warn)
    {
        _db = connection;
        _path = path;
        _warn = warn;
    }

    /// <summary>True while the index lives only in memory because the file could not be opened or recreated.</summary>
    public bool IsInMemory { get; private set; }

    /// <summary>
    /// Opens (creating if needed) the index. Any failure to open or migrate deletes the file and starts empty; if even that fails
    /// (file locked, no access) the index falls back to memory for this session, so start-up never throws.
    /// </summary>
    /// <param name="onRecreated">Called with the reason when the file had to be thrown away or could not be used.</param>
    public static FileIndexStore Open(string path, Action<string>? onRecreated = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        try
        {
            return new FileIndexStore(OpenAndMigrate(path), path, onRecreated);
        }
        catch (Exception e)
        {
            onRecreated?.Invoke($"{Path.GetFileName(path)} unusable ({e.Message}); recreating it");
            DeleteFiles(path);
            return OpenFresh(path, onRecreated);
        }
    }

    private static FileIndexStore OpenFresh(string path, Action<string>? warn)
    {
        try
        {
            return new FileIndexStore(OpenAndMigrate(path), path, warn);
        }
        catch (Exception e)
        {
            warn?.Invoke($"{Path.GetFileName(path)} still unusable ({e.Message}); the file index lives in memory this session");
            return new FileIndexStore(OpenAndMigrate(":memory:"), path, warn) { IsInMemory = true };
        }
    }

    /// <summary>Deletes and recreates the file after corruption was seen at run time. Call before a rescan; no-op when healthy.</summary>
    public void RecreateIfNeeded()
    {
        lock (_lock)
        {
            if (!_needsRecreate) return;
            _needsRecreate = false;
            _corruptionLogged = false;
            _db.Dispose();
            DeleteFiles(_path);
            var fresh = OpenFresh(_path, _warn);
            _db = fresh._db;
            IsInMemory = fresh.IsInMemory;
        }
    }

    /// <summary>Runs a store operation; a corrupt or not-a-database error marks the file for recreation instead of throwing.</summary>
    private T Guard<T>(Func<T> action, T fallback)
    {
        try
        {
            return action();
        }
        catch (SqliteException e) when (e.Code is 11 or 26)
        {
            _needsRecreate = true;
            if (!_corruptionLogged)
            {
                _corruptionLogged = true;
                _warn?.Invoke($"{Path.GetFileName(_path)} is damaged ({e.Message}); it is recreated on the next scan");
            }
            return fallback;
        }
    }

    private void Guard(Action action) => Guard(() => { action(); return 0; }, 0);

    private static SqliteConnection OpenAndMigrate(string path)
    {
        var conn = SqliteConnection.Open(path);
        try
        {
            conn.Execute("PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA temp_store=MEMORY;");
            conn.Execute("CREATE TABLE IF NOT EXISTS schema_version(v INTEGER NOT NULL)");
            var version = conn.Scalar<long>("SELECT v FROM schema_version LIMIT 1");
            if (version < SchemaVersion)
            {
                conn.InTransaction(() =>
                {
                    if (version < 1) conn.Execute(V1);
                    conn.Execute("DELETE FROM schema_version");
                    conn.Execute("INSERT INTO schema_version(v) VALUES (?)", SchemaVersion);
                });
            }
            return conn;
        }
        catch
        {
            conn.Dispose();
            throw;
        }
    }

    private static void DeleteFiles(string path)
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            try { File.Delete(path + suffix); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private const string V1 = """
        CREATE TABLE file_index(
            path        TEXT PRIMARY KEY COLLATE NOCASE,
            name        TEXT NOT NULL,
            search_key  TEXT NOT NULL,
            is_dir      INTEGER NOT NULL,
            ext         TEXT NOT NULL,
            modified_at INTEGER NOT NULL,
            root        TEXT NOT NULL COLLATE NOCASE,
            scan_id     INTEGER NOT NULL
        );
        CREATE INDEX ix_file_index_root ON file_index(root, scan_id);
        """;

    public void UpsertFiles(IReadOnlyList<FileEntry> entries, string root, long scanId)
    {
        if (entries.Count == 0) return;
        // Search keys (pinyin) are the expensive part: compute them before taking the lock.
        var keys = new string[entries.Count];
        var exts = new string[entries.Count];
        for (var i = 0; i < entries.Count; i++)
        {
            keys[i] = Pinyin.SearchKey(entries[i].Name);
            exts[i] = entries[i].IsDirectory ? "" : Path.GetExtension(entries[i].Name).ToLowerInvariant();
        }
        lock (_lock) Guard(() =>
        {
            _db.InTransaction(() =>
            {
                var stmt = _db.Cached(
                    "INSERT INTO file_index(path, name, search_key, is_dir, ext, modified_at, root, scan_id) VALUES (?,?,?,?,?,?,?,?) " +
                    "ON CONFLICT(path) DO UPDATE SET name = excluded.name, search_key = excluded.search_key, is_dir = excluded.is_dir, " +
                    "ext = excluded.ext, modified_at = excluded.modified_at, root = excluded.root, scan_id = excluded.scan_id");
                for (var i = 0; i < entries.Count; i++)
                {
                    var e = entries[i];
                    stmt.Bind(e.Path, e.Name, keys[i], e.IsDirectory, exts[i], e.Modified, root, scanId);
                    stmt.Step();
                    stmt.Reset();
                }
            });
        });
    }

    public void DeleteFiles(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        lock (_lock) Guard(() =>
        {
            _db.InTransaction(() =>
            {
                foreach (var p in paths)
                {
                    var trimmed = p.TrimEnd('\\');
                    _db.Execute("DELETE FROM file_index WHERE path = ? OR path LIKE ? ESCAPE '\\'", trimmed, ClipRepository.EscapeLike(trimmed + "\\") + "%");
                }
            });
        });
    }

    public void DeleteStaleFiles(string root, long scanId)
    {
        lock (_lock) Guard(() => _db.Execute("DELETE FROM file_index WHERE root = ? AND scan_id <> ?", root, scanId));
    }

    public void DeleteFilesUnderRoot(string root)
    {
        lock (_lock) Guard(() => _db.Execute("DELETE FROM file_index WHERE root = ?", root));
    }

    public int CountFiles()
    {
        lock (_lock) return Guard(() => (int)_db.Scalar<long>("SELECT COUNT(*) FROM file_index"), 0);
    }

    public IReadOnlyList<string> FileIndexRoots()
    {
        lock (_lock) return Guard<IReadOnlyList<string>>(() =>
        {
            var list = new List<string>();
            using var stmt = _db.Prepare("SELECT DISTINCT root FROM file_index");
            while (stmt.Step()) list.Add(stmt.GetString(0)!);
            return list;
        }, []);
    }

    public IReadOnlyList<FileEntry> SearchFiles(FileSearch search)
    {
        var where = new List<string>();
        var args = new List<object?>();
        foreach (var term in search.Terms)
        {
            if (string.IsNullOrWhiteSpace(term)) continue;
            where.Add("search_key LIKE ? ESCAPE '\\'");
            args.Add("%" + ClipRepository.EscapeLike(term.Trim().ToLowerInvariant()) + "%");
        }
        switch (search.Kind)
        {
            case FileKindFilter.Folder:
                where.Add("is_dir = 1");
                break;
            case FileKindFilter.File:
                where.Add("is_dir = 0");
                break;
            case FileKindFilter.Any:
                break;
            default:
                var exts = FileKinds.Extensions(search.Kind).ToList();
                where.Add($"is_dir = 0 AND ext IN ({string.Join(',', exts.Select(_ => "?"))})");
                args.AddRange(exts);
                break;
        }
        if (search.Since is { } since)
        {
            where.Add("modified_at >= ?");
            args.Add(since);
        }

        var sql = new StringBuilder("SELECT path, name, is_dir, modified_at FROM file_index");
        if (where.Count > 0) sql.Append(" WHERE ").AppendJoin(" AND ", where);
        sql.Append(" ORDER BY length(name), name LIMIT ?");
        args.Add(search.Limit);

        lock (_lock) return Guard<IReadOnlyList<FileEntry>>(() =>
        {
            var list = new List<FileEntry>();
            using var stmt = _db.Prepare(sql.ToString());
            stmt.Bind([.. args]);
            while (stmt.Step())
                list.Add(new FileEntry(stmt.GetString(0)!, stmt.GetString(1)!, stmt.GetInt64(2) != 0, DateTimeOffset.FromUnixTimeMilliseconds(stmt.GetInt64(3))));
            return list;
        }, []);
    }

    /// <summary>Runs raw SQL (tests: checkpoint the WAL, empty the page cache).</summary>
    internal void Raw(string sql)
    {
        lock (_lock) _db.Execute(sql);
    }

    public void Dispose()
    {
        lock (_lock) _db.Dispose();
    }
}
