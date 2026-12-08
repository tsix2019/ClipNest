namespace ClipNest.Data.Tests;

public sealed class DataFolderImportTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "clipnest-tests", "import-" + Guid.NewGuid().ToString("N"));
    private string Legacy => Path.Combine(_root, "legacy");
    private string Target => Path.Combine(_root, "LocalState");

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private void Write(string dir, string relative, string text = "x")
    {
        var path = Path.Combine(dir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [Fact]
    public void Offered_only_when_old_data_exists_and_the_new_folder_has_none()
    {
        Assert.False(DataFolderImport.ShouldOffer(Legacy, Target)); // nothing anywhere
        Write(Legacy, "settings.json", "{}");
        Assert.True(DataFolderImport.ShouldOffer(Legacy, Target)); // target missing
        Write(Target, "logs/clipnest.log");
        Assert.True(DataFolderImport.ShouldOffer(Legacy, Target)); // only logs: still empty
        Write(Target, "settings.json", "{}");
        Assert.False(DataFolderImport.ShouldOffer(Legacy, Target)); // already has its own data
    }

    [Fact]
    public void Same_folder_is_never_offered()
    {
        Write(Legacy, "clipnest.db");
        Assert.False(DataFolderImport.ShouldOffer(Legacy, Legacy + "\\"));
    }

    [Fact]
    public void Copy_takes_data_but_not_logs_and_leaves_the_old_folder_alone()
    {
        Write(Legacy, "settings.json", "{\"Theme\":\"dark\"}");
        Write(Legacy, "clipnest.db", "db");
        Write(Legacy, "clipnest.db-wal", "wal");
        Write(Legacy, "blobs/ab.png", "png");
        Write(Legacy, "logs/clipnest.log", "log");
        Write(Legacy, "settings.json.tmp", "partial");

        var copied = DataFolderImport.Copy(Legacy, Target);

        Assert.Equal(4, copied);
        Assert.Equal("{\"Theme\":\"dark\"}", File.ReadAllText(Path.Combine(Target, "settings.json")));
        Assert.Equal("wal", File.ReadAllText(Path.Combine(Target, "clipnest.db-wal")));
        Assert.Equal("png", File.ReadAllText(Path.Combine(Target, "blobs", "ab.png")));
        Assert.False(Directory.Exists(Path.Combine(Target, "logs")));
        Assert.False(File.Exists(Path.Combine(Target, "settings.json.tmp")));
        Assert.False(Directory.Exists(Path.Combine(Target, ".import-staging")));
        Assert.True(File.Exists(Path.Combine(Legacy, "clipnest.db")));
        Assert.True(File.Exists(Path.Combine(Legacy, "logs", "clipnest.log")));
        Assert.False(DataFolderImport.ShouldOffer(Legacy, Target));
    }

    [Fact]
    public void Copy_reads_a_database_that_is_still_open()
    {
        Write(Legacy, "clipnest.db", "db");
        using (new FileStream(Path.Combine(Legacy, "clipnest.db"), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            Assert.Equal(1, DataFolderImport.Copy(Legacy, Target));
        Assert.Equal("db", File.ReadAllText(Path.Combine(Target, "clipnest.db")));
    }
}
