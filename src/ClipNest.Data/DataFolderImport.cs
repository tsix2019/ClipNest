namespace ClipNest.Data;

/// <summary>
/// One-time copy of the GitHub build's data folder (%LocalAppData%\ClipNest) into the Store build's own folder. The
/// old folder is only read, never changed or deleted, so the GitHub build keeps working until the user removes it.
/// </summary>
public static class DataFolderImport
{
    private const string StagingFolder = ".import-staging";
    private static readonly string[] Markers = ["settings.json", "clipnest.db"];
    private static readonly string[] SkippedFolders = ["logs", "import-pending", StagingFolder];

    /// <summary>
    /// True when <paramref name="legacyDirectory"/> holds ClipNest data and <paramref name="targetDirectory"/> has none
    /// yet (missing, empty, or only logs).
    /// </summary>
    public static bool ShouldOffer(string legacyDirectory, string targetDirectory)
    {
        try
        {
            if (string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(legacyDirectory)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(targetDirectory)), StringComparison.OrdinalIgnoreCase))
                return false;
            if (!Markers.Any(m => File.Exists(Path.Combine(legacyDirectory, m)))) return false;
            return !Markers.Any(m => File.Exists(Path.Combine(targetDirectory, m)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// Copies everything except logs and temporary files. The copy is staged first and moved into place only when it
    /// is complete, so a failure leaves the target as it was. Returns the number of files copied; throws on failure.
    /// </summary>
    public static int Copy(string legacyDirectory, string targetDirectory)
    {
        Directory.CreateDirectory(targetDirectory);
        var staging = Path.Combine(targetDirectory, StagingFolder);
        if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        var count = 0;
        try
        {
            count = CopyTree(legacyDirectory, staging, top: true);
            foreach (var entry in Directory.EnumerateFileSystemEntries(staging))
            {
                var destination = Path.Combine(targetDirectory, Path.GetFileName(entry));
                if (Directory.Exists(entry))
                {
                    if (Directory.Exists(destination)) Directory.Delete(destination, recursive: true);
                    Directory.Move(entry, destination);
                }
                else
                {
                    File.Move(entry, destination, overwrite: true);
                }
            }
        }
        finally
        {
            try
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
            }
            catch (IOException)
            {
            }
        }
        return count;
    }

    private static int CopyTree(string source, string destination, bool top)
    {
        Directory.CreateDirectory(destination);
        var count = 0;
        foreach (var file in Directory.EnumerateFiles(source))
        {
            if (file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
            // FileShare.ReadWrite: the database may still be open in a running GitHub build.
            using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var output = new FileStream(Path.Combine(destination, Path.GetFileName(file)), FileMode.CreateNew, FileAccess.Write))
                input.CopyTo(output);
            count++;
        }
        foreach (var dir in Directory.EnumerateDirectories(source))
        {
            var name = Path.GetFileName(dir);
            if (top && SkippedFolders.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
            count += CopyTree(dir, Path.Combine(destination, name), top: false);
        }
        return count;
    }
}
