using System.Text;
using ClipNest.Core.Launcher;

namespace ClipNest.Data;

public sealed record FileEntry(string Path, string Name, bool IsDirectory, DateTimeOffset Modified);

/// <param name="Terms">Every term must appear in the name, its pinyin initials or its full pinyin.</param>
public sealed record FileSearch(IReadOnlyList<string> Terms, FileKindFilter Kind = FileKindFilter.Any, DateTimeOffset? Since = null, int Limit = 200);

public sealed partial class ClipRepository
{
    // ---------- launcher usage ----------

    /// <summary>Stores rows exactly as <see cref="UsageRanker.Record"/> computed them (count already decayed + 1).</summary>
    public void SaveUsage(IReadOnlyList<UsageStat> rows)
    {
        if (rows.Count == 0) return;
        lock (_lock)
        {
            _db.InTransaction(() =>
            {
                foreach (var r in rows)
                {
                    _db.Execute("INSERT INTO launcher_usage(key, prefix, count, last_at) VALUES (?,?,?,?) " +
                                "ON CONFLICT(key, prefix) DO UPDATE SET count = excluded.count, last_at = excluded.last_at",
                        r.Key, r.Prefix, r.Count, r.LastAt);
                }
            });
        }
    }

    public IReadOnlyList<UsageStat> LoadUsage()
    {
        lock (_lock)
        {
            var list = new List<UsageStat>();
            using var stmt = _db.Prepare("SELECT key, prefix, count, last_at FROM launcher_usage");
            while (stmt.Step())
                list.Add(new UsageStat(stmt.GetString(0)!, stmt.GetString(1)!, stmt.GetInt32(2), DateTimeOffset.FromUnixTimeMilliseconds(stmt.GetInt64(3))));
            return list;
        }
    }

    public void ClearUsage()
    {
        lock (_lock) _db.Execute("DELETE FROM launcher_usage");
    }

    // ---------- file index ----------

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
        lock (_lock)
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
        }
    }

    public void DeleteFiles(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        lock (_lock)
        {
            _db.InTransaction(() =>
            {
                foreach (var p in paths)
                {
                    var trimmed = p.TrimEnd('\\');
                    _db.Execute("DELETE FROM file_index WHERE path = ? OR path LIKE ? ESCAPE '\\'", trimmed, EscapeLike(trimmed + "\\") + "%");
                }
            });
        }
    }

    public void DeleteStaleFiles(string root, long scanId)
    {
        lock (_lock) _db.Execute("DELETE FROM file_index WHERE root = ? AND scan_id <> ?", root, scanId);
    }

    public void DeleteFilesUnderRoot(string root)
    {
        lock (_lock) _db.Execute("DELETE FROM file_index WHERE root = ?", root);
    }

    public int CountFiles()
    {
        lock (_lock) return (int)_db.Scalar<long>("SELECT COUNT(*) FROM file_index");
    }

    public IReadOnlyList<string> FileIndexRoots()
    {
        lock (_lock)
        {
            var list = new List<string>();
            using var stmt = _db.Prepare("SELECT DISTINCT root FROM file_index");
            while (stmt.Step()) list.Add(stmt.GetString(0)!);
            return list;
        }
    }

    public IReadOnlyList<FileEntry> SearchFiles(FileSearch search)
    {
        var where = new List<string>();
        var args = new List<object?>();
        foreach (var term in search.Terms)
        {
            if (string.IsNullOrWhiteSpace(term)) continue;
            where.Add("search_key LIKE ? ESCAPE '\\'");
            args.Add("%" + EscapeLike(term.Trim().ToLowerInvariant()) + "%");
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

        lock (_lock)
        {
            var list = new List<FileEntry>();
            using var stmt = _db.Prepare(sql.ToString());
            stmt.Bind([.. args]);
            while (stmt.Step())
                list.Add(new FileEntry(stmt.GetString(0)!, stmt.GetString(1)!, stmt.GetInt64(2) != 0, DateTimeOffset.FromUnixTimeMilliseconds(stmt.GetInt64(3))));
            return list;
        }
    }
}
