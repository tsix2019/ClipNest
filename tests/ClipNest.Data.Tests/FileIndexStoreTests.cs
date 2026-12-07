using ClipNest.Core.Launcher;

namespace ClipNest.Data.Tests;

public class FileIndexStoreTests
{
    private static readonly DateTimeOffset T0 = TestDb.T0;

    private sealed class TestIndex : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "clipnest-tests", Guid.NewGuid().ToString("N"));
        public string DbPath => System.IO.Path.Combine(Root, "fileindex.db");
        public FileIndexStore Store { get; }

        public TestIndex()
        {
            Directory.CreateDirectory(Root);
            Store = FileIndexStore.Open(DbPath);
        }

        public void Dispose()
        {
            Store.Dispose();
            try { Directory.Delete(Root, recursive: true); } catch (IOException) { }
        }
    }

    private static FileEntry F(string path, bool dir = false, int daysAgo = 0) =>
        new(path, Path.GetFileName(path), dir, T0.AddDays(-daysAgo));

    [Fact]
    public void Files_are_found_by_name_initials_and_pinyin()
    {
        using var db = new TestIndex();
        db.Store.UpsertFiles([F(@"C:\d\季度报告.docx"), F(@"C:\d\notes.txt"), F(@"C:\d\src", dir: true)], @"C:\d", 1);
        Assert.Equal(3, db.Store.CountFiles());
        Assert.Single(db.Store.SearchFiles(new FileSearch(["jdbg"])));
        Assert.Single(db.Store.SearchFiles(new FileSearch(["baogao"])));
        Assert.Single(db.Store.SearchFiles(new FileSearch(["报告"])));
        Assert.Single(db.Store.SearchFiles(new FileSearch(["NOTES"])));
        Assert.Empty(db.Store.SearchFiles(new FileSearch(["notes", "docx"])));
    }

    [Fact]
    public void Kind_and_date_filters()
    {
        using var db = new TestIndex();
        db.Store.UpsertFiles([F(@"C:\d\a.png", daysAgo: 10), F(@"C:\d\b.png"), F(@"C:\d\c.txt"), F(@"C:\d\pics", dir: true)], @"C:\d", 1);
        Assert.Equal(2, db.Store.SearchFiles(new FileSearch([], FileKindFilter.Picture)).Count);
        Assert.Single(db.Store.SearchFiles(new FileSearch([], FileKindFilter.Picture, T0.AddDays(-1))));
        Assert.Single(db.Store.SearchFiles(new FileSearch([], FileKindFilter.Folder)));
    }

    [Fact]
    public void Deleting_a_folder_removes_its_contents()
    {
        using var db = new TestIndex();
        db.Store.UpsertFiles([F(@"C:\d\x", dir: true), F(@"C:\d\x\1.txt"), F(@"C:\d\xy.txt")], @"C:\d", 1);
        db.Store.DeleteFiles([@"C:\d\x"]);
        Assert.Equal(["xy.txt"], db.Store.SearchFiles(new FileSearch([])).Select(f => f.Name));
    }

    [Fact]
    public void Roots_are_listed()
    {
        using var db = new TestIndex();
        db.Store.UpsertFiles([F(@"C:\d\a.txt")], @"C:\d", 1);
        db.Store.UpsertFiles([F(@"E:\x\b.txt")], @"E:\x", 1);
        Assert.Equal([@"C:\d", @"E:\x"], db.Store.FileIndexRoots().Order());
    }

    [Fact]
    public void Stale_rows_of_a_rescan_are_removed()
    {
        using var db = new TestIndex();
        db.Store.UpsertFiles([F(@"C:\d\old.txt"), F(@"C:\d\keep.txt")], @"C:\d", 1);
        db.Store.UpsertFiles([F(@"C:\d\keep.txt"), F(@"C:\e\other.txt")], @"C:\d", 2);
        db.Store.DeleteStaleFiles(@"C:\d", 2);
        Assert.Equal(["keep.txt", "other.txt"], db.Store.SearchFiles(new FileSearch([])).Select(f => f.Name).Order());
        db.Store.DeleteFilesUnderRoot(@"C:\d");
        Assert.Equal(0, db.Store.CountFiles());
    }

    [Fact]
    public void Like_wildcards_in_terms_are_literal()
    {
        using var db = new TestIndex();
        db.Store.UpsertFiles([F(@"C:\d\100%.txt"), F(@"C:\d\1000.txt")], @"C:\d", 1);
        Assert.Single(db.Store.SearchFiles(new FileSearch(["100%"])));
    }

    [Fact]
    public void A_corrupt_index_file_is_recreated_empty_and_usable()
    {
        var root = Path.Combine(Path.GetTempPath(), "clipnest-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "fileindex.db");
        try
        {
            File.WriteAllBytes(path, [.. Enumerable.Range(0, 4096).Select(i => (byte)(i * 31 + 7))]);
            string? warned = null;
            using (var store = FileIndexStore.Open(path, m => warned = m))
            {
                Assert.NotNull(warned);
                Assert.Equal(0, store.CountFiles());
                store.UpsertFiles([F(@"C:\d.txt")], @"C:\d", 1);
                Assert.Equal(1, store.CountFiles());
            }
            using var reopened = FileIndexStore.Open(path, _ => Assert.Fail("healthy file must not be recreated"));
            Assert.Equal(1, reopened.CountFiles());
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public void A_locked_index_file_falls_back_to_memory_instead_of_throwing()
    {
        var root = Path.Combine(Path.GetTempPath(), "clipnest-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "fileindex.db");
        try
        {
            File.WriteAllBytes(path, [.. Enumerable.Range(0, 4096).Select(i => (byte)(i * 31 + 7))]);
            using var hold = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None); // can be neither opened by SQLite nor deleted
            var warnings = new List<string>();
            using var store = FileIndexStore.Open(path, warnings.Add);
            Assert.True(store.IsInMemory);
            Assert.NotEmpty(warnings);
            store.UpsertFiles([F(@"C:\d.txt")], @"C:\d", 1);
            Assert.Equal(1, store.CountFiles());
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public void Runtime_corruption_returns_empty_results_then_recreates_the_file()
    {
        var root = Path.Combine(Path.GetTempPath(), "clipnest-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "fileindex.db");
        try
        {
            var warnings = new List<string>();
            using var store = FileIndexStore.Open(path, warnings.Add);
            var many = Enumerable.Range(0, 3000).Select(i => F($@"C:\d\file{i}.txt")).ToList();
            store.UpsertFiles(many, @"C:\d", 1);
            Assert.Equal(3000, store.CountFiles());

            // Scribble over the pages of the live database (WAL checkpointed first) so reads hit garbage.
            store.Raw("PRAGMA wal_checkpoint(TRUNCATE); PRAGMA cache_size=0;");
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
            {
                fs.Position = 4096;
                fs.Write([.. Enumerable.Range(0, 20000).Select(i => (byte)(i * 13 + 5))]);
            }

            Assert.Empty(store.SearchFiles(new FileSearch(["file"])));
            Assert.Empty(store.SearchFiles(new FileSearch(["file"]))); // does not throw again
            Assert.Single(warnings, w => w.Contains("damaged")); // logged once

            store.RecreateIfNeeded();
            Assert.Equal(0, store.CountFiles());
            store.UpsertFiles([F(@"C:\d.txt")], @"C:\d", 2);
            Assert.Equal(1, store.CountFiles());
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public void Clipnest_db_has_no_file_index_table_even_if_an_early_V3_created_it()
    {
        using var db = new TestDb();
        db.Repo.Dispose();
        using (var raw = Sqlite.SqliteConnection.Open(db.DbPath))
        {
            raw.Execute("CREATE TABLE file_index(path TEXT)");
        }
        using var repo = ClipRepository.Open(db.DbPath, out _);
        repo.Dispose();
        using var check = Sqlite.SqliteConnection.Open(db.DbPath);
        Assert.Equal(0, check.Scalar<long>("SELECT COUNT(*) FROM sqlite_master WHERE name = 'file_index'"));
        Assert.Equal(1, check.Scalar<long>("SELECT COUNT(*) FROM sqlite_master WHERE name = 'launcher_usage'"));
    }
}
