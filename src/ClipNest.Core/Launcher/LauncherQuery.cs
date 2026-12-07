namespace ClipNest.Core.Launcher;

public enum LauncherMode { All, Files, Commands, Calculator, Web, Clipboard, Ai }

public enum FileKindFilter { Any, Folder, File, Document, Picture, Video, Audio }

public static class FileKinds
{
    private static readonly HashSet<string> Documents = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".csv", ".rtf", ".odt", ".ods", ".odp",
        ".wps", ".et", ".dps", ".epub",
    };
    private static readonly HashSet<string> Pictures = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".svg", ".ico", ".heic", ".tif", ".tiff", ".psd", ".avif",
    };
    private static readonly HashSet<string> Videos = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".webm", ".m4v",
    };
    private static readonly HashSet<string> Audios = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".flac", ".aac", ".ogg", ".m4a", ".wma", ".opus",
    };
    private static readonly HashSet<string> None = [];

    public static IReadOnlySet<string> Extensions(FileKindFilter kind) => kind switch
    {
        FileKindFilter.Document => Documents,
        FileKindFilter.Picture => Pictures,
        FileKindFilter.Video => Videos,
        FileKindFilter.Audio => Audios,
        _ => None,
    };

    public static bool Matches(FileKindFilter kind, string path, bool isDirectory) => kind switch
    {
        FileKindFilter.Any => true,
        FileKindFilter.Folder => isDirectory,
        FileKindFilter.File => !isDirectory,
        _ => !isDirectory && Extensions(kind).Contains(System.IO.Path.GetExtension(path)),
    };
}

/// <summary>Parsed launcher input. <see cref="Text"/> is what remains after prefixes and filters.</summary>
public sealed record LauncherQuery(
    string Raw,
    string Text,
    LauncherMode Mode,
    FileKindFilter Kind = FileKindFilter.Any,
    DateTimeOffset? Since = null,
    WebSearchEngine? Engine = null)
{
    public bool IsEmpty => Text.Length == 0 && Mode == LauncherMode.All;

    public static LauncherQuery Parse(string input, DateTimeOffset now, IReadOnlyList<WebSearchEngine> engines)
    {
        var s = input.TrimStart();
        if (s.StartsWith('=') || s.StartsWith('＝')) return new(input, s[1..].Trim(), LauncherMode.Calculator);
        if (s.StartsWith('>') || s.StartsWith('》')) return new(input, s[1..].Trim(), LauncherMode.Commands);

        var filesPrefix = false;
        var space = s.IndexOf(' ');
        if (space > 0)
        {
            var head = s[..space];
            var rest = s[(space + 1)..].Trim();
            if (head.Equals("ai", StringComparison.OrdinalIgnoreCase)) return new(input, rest, LauncherMode.Ai);
            if (head.Equals("clip", StringComparison.OrdinalIgnoreCase)) return new(input, rest, LauncherMode.Clipboard);
            foreach (var engine in engines)
            {
                if (engine.IsValid && head.Equals(engine.Keyword.Trim(), StringComparison.OrdinalIgnoreCase))
                    return new(input, rest, LauncherMode.Web, Engine: engine);
            }
            if (head.Equals("f", StringComparison.OrdinalIgnoreCase))
            {
                filesPrefix = true;
                s = rest;
            }
        }

        var kind = FileKindFilter.Any;
        DateTimeOffset? since = null;
        var words = new List<string>();
        foreach (var word in s.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            switch (word.ToLowerInvariant())
            {
                case "folder:": kind = FileKindFilter.Folder; continue;
                case "file:": kind = FileKindFilter.File; continue;
                case "doc:": kind = FileKindFilter.Document; continue;
                case "pic:": kind = FileKindFilter.Picture; continue;
                case "video:": kind = FileKindFilter.Video; continue;
                case "audio:": kind = FileKindFilter.Audio; continue;
            }
            if (word.StartsWith("date:", StringComparison.OrdinalIgnoreCase)
                && SearchQuery.TryParseDate(word[5..], now, out var from, out _))
            {
                since = from;
                continue;
            }
            words.Add(word);
        }

        var mode = filesPrefix || kind != FileKindFilter.Any || since is not null ? LauncherMode.Files : LauncherMode.All;
        return new(input, string.Join(' ', words), mode, kind, since);
    }
}
