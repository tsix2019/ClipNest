using ClipNest.Core.Launcher;

namespace ClipNest.Data;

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
}
