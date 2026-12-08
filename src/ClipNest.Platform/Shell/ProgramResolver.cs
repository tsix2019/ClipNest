namespace ClipNest.Platform.Shell;

/// <summary>Finds the file ShellExecute would run for a program name (as given, the working directory, then PATH with PATHEXT).</summary>
public static class ProgramResolver
{
    /// <returns>The full path, or null when the program is not found (registered App Paths names are not resolved).</returns>
    public static string? Resolve(string program) =>
        Resolve(program, [Environment.CurrentDirectory, .. (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)],
            Environment.GetEnvironmentVariable("PATHEXT"));

    /// <param name="searchDirectories">Directories tried, in order, for a name without a directory part.</param>
    /// <param name="pathExt">Extensions appended to a name that is not a file as given (";"-separated).</param>
    public static string? Resolve(string program, IEnumerable<string> searchDirectories, string? pathExt)
    {
        // Windows ignores trailing dots and spaces in file names ("run.bat." is run.bat).
        var name = program.Trim().Trim('"').TrimEnd('.', ' ');
        if (name.Length == 0) return null;
        var extensions = (string.IsNullOrWhiteSpace(pathExt) ? ".COM;.EXE;.BAT;.CMD" : pathExt)
            .Split(';', StringSplitOptions.RemoveEmptyEntries).Select(e => e.StartsWith('.') ? e : "." + e).ToList();
        try
        {
            if (Path.IsPathRooted(name) || name.Contains('\\') || name.Contains('/'))
                return Probe(Path.GetFullPath(name), extensions);
            foreach (var dir in searchDirectories)
            {
                if (dir.Length == 0 || !Directory.Exists(dir)) continue;
                if (Probe(Path.Combine(dir.Trim('"'), name), extensions) is { } found) return found;
            }
        }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
        }
        return null;
    }

    /// <summary>The file as given and with each PATHEXT extension; when several exist, one that is not a plain .exe/.com is preferred (the safe answer).</summary>
    private static string? Probe(string path, List<string> extensions)
    {
        var hits = new List<string>();
        if (File.Exists(path)) hits.Add(path);
        hits.AddRange(extensions.Select(e => path + e).Where(File.Exists));
        return hits.FirstOrDefault(h => !IsPlain(h)) ?? hits.FirstOrDefault();
    }

    private static bool IsPlain(string path) =>
        path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".com", StringComparison.OrdinalIgnoreCase);
}
