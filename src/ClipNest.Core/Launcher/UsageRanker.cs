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
        var n = Math.Min(3, q.Length);
        // Do not cut a surrogate pair in half: drop the lone high surrogate at the cut.
        if (n == 3 && char.IsHighSurrogate(q[2])) n = 2;
        return q[..n];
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

    /// <returns>The updated rows: the overall row, plus the prefix row when the query has a non-empty prefix.</returns>
    public IReadOnlyList<UsageStat> Record(string key, string query, DateTimeOffset now)
    {
        lock (_lock)
        {
            var rows = new List<UsageStat> { Bump(key, "", now) };
            var prefix = PrefixOf(query);
            if (prefix.Length > 0) rows.Add(Bump(key, prefix, now));
            return rows;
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

    /// <summary>Decays the existing count to its current weight, adds the new pick, and stores the row.</summary>
    private UsageStat Bump(string key, string prefix, DateTimeOffset now)
    {
        var count = _stats.TryGetValue((key, prefix), out var s) ? (int)Math.Round(Weight(s, now)) + 1 : 1;
        var updated = new UsageStat(key, prefix, count, now);
        _stats[(key, prefix)] = updated;
        return updated;
    }

    private static double Weight(UsageStat s, DateTimeOffset now) =>
        s.Count * Math.Pow(0.5, Math.Max(0, (now - s.LastAt).TotalDays) / HalfLifeDays);
}
