using ClipNest.Core.Launcher;
using ClipNest.Data;
using ClipNest.Platform.Files;

namespace ClipNest.App.Launcher.Sources;

/// <summary>Files and folders: Everything when it runs (and is enabled), otherwise ClipNest's own index.</summary>
internal sealed class FileSource(AppHost host) : ILauncherSource, IDisposable
{
    private static readonly TimeSpan EverythingTimeout = TimeSpan.FromMilliseconds(80);
    private static readonly TimeSpan EverythingBackoff = TimeSpan.FromSeconds(3);
    private EverythingClient? _everything;
    private const int EverythingFetch = 200; // name-sorted: fetch plenty so ranking, not the sort order, picks the best match
    private long _skipEverythingUntil; // Environment.TickCount64
    private int _everythingTimeouts; // consecutive slow replies

    public string Id => "files";

    /// <summary>Whether the last search could use Everything (null = not tried yet). Shown in settings.</summary>
    public bool? EverythingRunning { get; private set; }

    public bool Handles(LauncherMode mode) => mode is LauncherMode.All or LauncherMode.Files;

    public async Task<IReadOnlyList<LauncherItem>> SearchAsync(LauncherQuery query, int limit, CancellationToken ct)
    {
        if (host.Launcher.DialogTarget != 0 && query.IsEmpty)
        {
            var folders = await host.DialogJump.CollectAsync();
            return folders.Select((f, i) => new LauncherItem
            {
                Key = "file:" + f.ToLowerInvariant(),
                Kind = LauncherItemKind.Folder,
                Title = Path.GetFileName(f.TrimEnd('\\')) is { Length: > 0 } n ? n : f,
                Subtitle = f,
                Glyph = "\uE8B7",
                Score = 100 - i,
                Path = f,
            }).ToList();
        }

        var terms = query.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var filesMode = query.Mode == LauncherMode.Files;
        if (!filesMode && query.Text.Length < 2) return []; // short input: apps and commands only
        if (filesMode && terms.Length == 0 && query.Kind == FileKindFilter.Any && query.Since is null) return [];
        var max = filesMode ? Math.Max(limit, 50) : 20;

        List<(string Path, bool IsDir)>? found = null;
        if (host.Settings.UseEverything && Environment.TickCount64 >= _skipEverythingUntil)
        {
            _everything ??= new EverythingClient(host.Messages);
            var results = await _everything.SearchAsync(EverythingClient.BuildSearch(terms, query.Kind, query.Since), EverythingFetch, EverythingTimeout, ct);
            EverythingRunning = results is not null;
            if (results is not null) _everythingTimeouts = 0;
            else if (EverythingClient.IsEverythingRunning)
            {
                // Running but slow: one slow reply is fine, two in a row send us to the own index for a moment.
                if (++_everythingTimeouts >= 2)
                {
                    _skipEverythingUntil = Environment.TickCount64 + (long)EverythingBackoff.TotalMilliseconds;
                    _everythingTimeouts = 0;
                }
            }
            else _everythingTimeouts = 0; // not running: the own index answers right away, no backoff needed
            found = results?.Select(r => (r.Path, r.IsDirectory)).ToList();
        }
        if (found is null)
        {
            var rows = await Task.Run(() => host.Repository.SearchFiles(new FileSearch(terms, query.Kind, query.Since, 200)), ct);
            found = rows.Select(r => (r.Path, r.IsDirectory)).ToList();
        }

        var items = new List<LauncherItem>(found.Count);
        foreach (var (path, isDir) in found)
        {
            var name = Path.GetFileName(path.TrimEnd('\\'));
            if (name.Length == 0) name = path;
            var match = Matcher.Match(query.Text, new MatchTarget(name));
            var band = filesMode ? 50 : isDir ? -8 : -10;
            items.Add(new LauncherItem
            {
                Key = "file:" + path.ToLowerInvariant(),
                Kind = isDir ? LauncherItemKind.Folder : LauncherItemKind.File,
                Title = name,
                Subtitle = Path.GetDirectoryName(path) ?? "",
                Glyph = isDir ? "\uE8B7" : "\uE8A5",
                Score = (match?.Score ?? 0) + band,
                Highlights = match?.Positions ?? [],
                Path = path,
            });
        }
        return items.OrderByDescending(i => i.Score).Take(max).ToList();
    }

    public IReadOnlyList<LauncherAction> Actions(LauncherItem item) =>
        LauncherActions.ForPath(host, item.Path!, item.Kind == LauncherItemKind.Folder);

    public void Dispose() => _everything?.Dispose();
}
