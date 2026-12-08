using ClipNest.Core.Launcher;

namespace ClipNest.Data.Tests;

public class LauncherRepositoryTests
{
    private static readonly DateTimeOffset T0 = TestDb.T0;

    [Fact]
    public void Usage_rows_are_upserted_as_given()
    {
        using var db = new TestDb();
        db.Repo.SaveUsage([new UsageStat("app:code", "", 1, T0), new UsageStat("app:code", "vsc", 1, T0)]);
        db.Repo.SaveUsage([new UsageStat("app:code", "", 2, T0.AddMinutes(1)), new UsageStat("app:code", "vsc", 2, T0.AddMinutes(1))]);
        var stats = db.Repo.LoadUsage();
        Assert.Equal(2, stats.Count);
        Assert.Equal(2, stats.Single(s => s.Prefix == "").Count);
        Assert.Equal(2, stats.Single(s => s.Prefix == "vsc").Count);
        Assert.Equal(T0.AddMinutes(1), stats.Single(s => s.Prefix == "").LastAt);
        db.Repo.ClearUsage();
        Assert.Empty(db.Repo.LoadUsage());
    }
}
