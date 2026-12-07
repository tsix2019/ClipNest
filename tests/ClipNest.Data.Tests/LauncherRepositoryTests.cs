using ClipNest.Core.Launcher;

namespace ClipNest.Data.Tests;

public class LauncherRepositoryTests
{
    private static readonly DateTimeOffset T0 = TestDb.T0;

    private static FileEntry F(string path, bool dir = false, int daysAgo = 0) =>
        new(path, Path.GetFileName(path), dir, T0.AddDays(-daysAgo));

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

    [Fact]
    public void Files_are_found_by_name_initials_and_pinyin()
    {
        using var db = new TestDb();
        db.Repo.UpsertFiles([F(@"C:\d\季度报告.docx"), F(@"C:\d\notes.txt"), F(@"C:\d\src", dir: true)], @"C:\d", 1);
        Assert.Equal(3, db.Repo.CountFiles());
        Assert.Single(db.Repo.SearchFiles(new FileSearch(["jdbg"])));
        Assert.Single(db.Repo.SearchFiles(new FileSearch(["baogao"])));
        Assert.Single(db.Repo.SearchFiles(new FileSearch(["报告"])));
        Assert.Single(db.Repo.SearchFiles(new FileSearch(["NOTES"])));
        Assert.Empty(db.Repo.SearchFiles(new FileSearch(["notes", "docx"])));
    }

    [Fact]
    public void Kind_and_date_filters()
    {
        using var db = new TestDb();
        db.Repo.UpsertFiles([F(@"C:\d\a.png", daysAgo: 10), F(@"C:\d\b.png"), F(@"C:\d\c.txt"), F(@"C:\d\pics", dir: true)], @"C:\d", 1);
        Assert.Equal(2, db.Repo.SearchFiles(new FileSearch([], FileKindFilter.Picture)).Count);
        Assert.Single(db.Repo.SearchFiles(new FileSearch([], FileKindFilter.Picture, T0.AddDays(-1))));
        Assert.Single(db.Repo.SearchFiles(new FileSearch([], FileKindFilter.Folder)));
    }

    [Fact]
    public void Deleting_a_folder_removes_its_contents()
    {
        using var db = new TestDb();
        db.Repo.UpsertFiles([F(@"C:\d\x", dir: true), F(@"C:\d\x\1.txt"), F(@"C:\d\xy.txt")], @"C:\d", 1);
        db.Repo.DeleteFiles([@"C:\d\x"]);
        Assert.Equal(["xy.txt"], db.Repo.SearchFiles(new FileSearch([])).Select(f => f.Name));
    }

    [Fact]
    public void Roots_are_listed()
    {
        using var db = new TestDb();
        db.Repo.UpsertFiles([F(@"C:\d\a.txt")], @"C:\d", 1);
        db.Repo.UpsertFiles([F(@"E:\x\b.txt")], @"E:\x", 1);
        Assert.Equal([@"C:\d", @"E:\x"], db.Repo.FileIndexRoots().Order());
    }

    [Fact]
    public void Stale_rows_of_a_rescan_are_removed()
    {
        using var db = new TestDb();
        db.Repo.UpsertFiles([F(@"C:\d\old.txt"), F(@"C:\d\keep.txt")], @"C:\d", 1);
        db.Repo.UpsertFiles([F(@"C:\d\keep.txt"), F(@"C:\e\other.txt")], @"C:\d", 2);
        db.Repo.DeleteStaleFiles(@"C:\d", 2);
        Assert.Equal(["keep.txt", "other.txt"], db.Repo.SearchFiles(new FileSearch([])).Select(f => f.Name).Order());
        db.Repo.DeleteFilesUnderRoot(@"C:\d");
        Assert.Equal(0, db.Repo.CountFiles());
    }

    [Fact]
    public void Like_wildcards_in_terms_are_literal()
    {
        using var db = new TestDb();
        db.Repo.UpsertFiles([F(@"C:\d\100%.txt"), F(@"C:\d\1000.txt")], @"C:\d", 1);
        Assert.Single(db.Repo.SearchFiles(new FileSearch(["100%"])));
    }
}
