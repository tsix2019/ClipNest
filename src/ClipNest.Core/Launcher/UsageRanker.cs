namespace ClipNest.Core.Launcher;

/// <param name="Prefix">The first characters of the query it was picked for; "" = counted for every query.</param>
public sealed record UsageStat(string Key, string Prefix, int Count, DateTimeOffset LastAt);

/// <summary>Ranks launcher items by how often and how recently they were picked (overall and for a query prefix).</summary>
public sealed class UsageRanker
{
    public const double HalfLifeDays = 14;
    private const double MaxBoost = 60;

    private readonly Lock _lock = new();
    private readonly Dictionary<(string Key, string Prefix), UsageStat> _stats = [];

    public UsageRanker(IEnumerable<UsageStat> stats)
    {
        foreach (var s in stats) _stats[(s.Key, s.Prefix)] = s;
    }

    public static string PrefixOf(string query)
    {
        var q = query.Trim().ToLowerInvariant();
        return q.Length <= 3 ? q : q[..3];
    }

    public double Boost(string key, string query, DateTimeOffset now)
    {
        lock (_lock)
        {
            double boost = 0;
            if (_stats.TryGetValue((key, ""), out var all)) boost += 10 * Math.Log2(1 + Weight(all, now));
            var prefix = PrefixOf(query);
            if (prefix.Length > 0 && _stats.TryGetValue((key, prefix), out var p)) boost += 25 * Math.Log2(1 + Weight(p, now));
            return Math.Min(boost, MaxBoost);
        }
    }

    public void Record(string key, string query, DateTimeOffset now)
    {
        lock (_lock)
        {
            Bump(key, "", now);
            var prefix = PrefixOf(query);
            if (prefix.Length > 0) Bump(key, prefix, now);
        }
    }

    public IReadOnlyList<string> Recommend(int count, DateTimeOffset now)
    {
        lock (_lock)
        {
            return _stats.Values.Where(s => s.Prefix.Length == 0)
                .OrderByDescending(s => Weight(s, now)).ThenByDescending(s => s.LastAt)
                .Take(count).Select(s => s.Key).ToList();
        }
    }

    public void Clear()
    {
        lock (_lock) _stats.Clear();
    }

    private void Bump(string key, string prefix, DateTimeOffset now)
    {
        var count = _stats.TryGetValue((key, prefix), out var s) ? s.Count + 1 : 1;
        _stats[(key, prefix)] = new UsageStat(key, prefix, count, now);
    }

    private static double Weight(UsageStat s, DateTimeOffset now) =>
        s.Count * Math.Pow(0.5, Math.Max(0, (now - s.LastAt).TotalDays) / HalfLifeDays);
}
