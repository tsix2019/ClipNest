using ClipNest.Core.Launcher;

namespace ClipNest.Core.Tests;

public class LauncherUsageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Unknown_key_has_no_boost() => Assert.Equal(0, new UsageRanker([]).Boost("app:x", "x", Now));

    [Fact]
    public void Same_prefix_boosts_more_than_general_use()
    {
        var r = new UsageRanker([]);
        for (var i = 0; i < 5; i++) r.Record("app:code", "vsc", Now);
        Assert.True(r.Boost("app:code", "vs", Now) < r.Boost("app:code", "vsc", Now));
        Assert.True(r.Boost("app:code", "zzz", Now) > 0);
    }

    [Fact]
    public void Old_use_decays()
    {
        var r = new UsageRanker([new UsageStat("app:a", "", 10, Now.AddDays(-60)), new UsageStat("app:b", "", 10, Now)]);
        Assert.True(r.Boost("app:a", "", Now) < r.Boost("app:b", "", Now));
    }

    [Fact]
    public void Boost_is_capped()
    {
        var r = new UsageRanker([new UsageStat("k", "", 100000, Now), new UsageStat("k", "abc", 100000, Now)]);
        Assert.Equal(60, r.Boost("k", "abc", Now));
    }

    [Fact]
    public void Recommend_orders_by_weighted_use()
    {
        var r = new UsageRanker([new UsageStat("a", "", 3, Now), new UsageStat("b", "", 9, Now), new UsageStat("c", "", 9, Now.AddDays(-40))]);
        Assert.Equal(["b", "a", "c"], r.Recommend(3, Now));
    }

    [Fact]
    public void Old_heavy_use_plus_one_new_pick_ranks_below_steady_recent_use()
    {
        var r = new UsageRanker([new UsageStat("A", "", 10, Now.AddDays(-60)), new UsageStat("B", "", 5, Now)]);
        var rowsA = r.Record("A", "", Now);
        Assert.Equal(2, rowsA.Single().Count);
        Assert.True(r.Boost("A", "", Now) < r.Boost("B", "", Now));
    }

    [Fact]
    public void Record_returns_overall_and_prefix_rows()
    {
        var r = new UsageRanker([]);
        var rows = r.Record("k", "vsc", Now);
        Assert.Equal(2, rows.Count);
        Assert.Equal(new UsageStat("k", "", 1, Now), rows[0]);
        Assert.Equal(new UsageStat("k", "vsc", 1, Now), rows[1]);
    }

    [Fact]
    public void Record_with_empty_query_returns_only_overall_row()
    {
        var r = new UsageRanker([]);
        var rows = r.Record("k", "", Now);
        Assert.Equal(new UsageStat("k", "", 1, Now), rows.Single());
    }

    [Fact]
    public void Record_counts_a_fresh_key_up_from_one()
    {
        var r = new UsageRanker([]);
        r.Record("k", "", Now);
        Assert.Equal(2, r.Record("k", "", Now).Single().Count);
    }

    [Theory]
    [InlineData("  VSCode ", "vsc")]
    [InlineData("微信", "微信")]
    [InlineData("", "")]
    public void Prefix(string query, string expected) => Assert.Equal(expected, UsageRanker.PrefixOf(query));

    [Fact]
    public void Prefix_does_not_split_a_surrogate_pair()
    {
        var result = UsageRanker.PrefixOf("𠀀𠀁x");
        Assert.Equal("𠀀", result);
        Assert.False(char.IsHighSurrogate(result[^1]));
    }
}
