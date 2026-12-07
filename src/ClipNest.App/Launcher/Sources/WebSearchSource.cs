using System.Text.RegularExpressions;
using ClipNest.Core.Launcher;
using ClipNest.Platform.Shell;

namespace ClipNest.App.Launcher.Sources;

/// <summary>"g rust" → Google; a typed address → open it; otherwise a last-row "search the web" fallback.</summary>
internal sealed partial class WebSearchSource(AppHost host) : ILauncherSource
{
    public string Id => "web";

    public bool Handles(LauncherMode mode) => mode is LauncherMode.All or LauncherMode.Web;

    public Task<IReadOnlyList<LauncherItem>> SearchAsync(LauncherQuery query, int limit, CancellationToken ct)
    {
        var text = query.Text.Trim();
        var list = new List<LauncherItem>();
        if (text.Length == 0) return Task.FromResult<IReadOnlyList<LauncherItem>>(list);

        if (query.Mode == LauncherMode.Web && query.Engine is { } engine)
        {
            list.Add(Search(engine, text, 1000));
            return Task.FromResult<IReadOnlyList<LauncherItem>>(list);
        }

        if (AsUrl(text) is { } url)
        {
            list.Add(new LauncherItem
            {
                Key = "url:" + url, Kind = LauncherItemKind.Web, Title = Loc.Format("Launcher_OpenUrl", url), Glyph = "\uE774", Score = 300, Payload = url,
            });
        }
        var valid = host.Settings.WebSearches.Where(e => e.IsValid).ToList();
        var fallback = valid.FirstOrDefault(e => e.Keyword.Equals(host.Settings.DefaultWebSearch, StringComparison.OrdinalIgnoreCase))
            ?? valid.FirstOrDefault();
        if (fallback is not null) list.Add(Search(fallback, text, -1000));
        return Task.FromResult<IReadOnlyList<LauncherItem>>(list);
    }

    private static LauncherItem Search(WebSearchEngine engine, string text, double score) => new()
    {
        Key = "web:" + engine.Keyword,
        Kind = LauncherItemKind.Web,
        Title = Loc.Format("Launcher_WebSearch", engine.Name, text),
        Subtitle = engine.Keyword + " …",
        Glyph = "\uE721",
        Score = score,
        Payload = engine.BuildUrl(text),
    };

    private static readonly HashSet<string> FileLike = new(StringComparer.OrdinalIgnoreCase)
        { ".exe", ".txt", ".md", ".json", ".dll", ".lnk", ".bat", ".cmd", ".ps1", ".py", ".cs", ".js", ".png", ".jpg", ".pdf", ".docx", ".xlsx", ".zip" };

    internal static string? AsUrl(string text)
    {
        if (text.Contains(' ')) return null;
        if (FileLike.Contains(Path.GetExtension(text))) return null; // "notepad.exe" is a file name, not a domain
        if (Uri.TryCreate(text, UriKind.Absolute, out var u) && u.Scheme is "http" or "https") return u.ToString();
        return Domain().IsMatch(text) ? "https://" + text : null;
    }

    [GeneratedRegex(@"^(localhost|[\w-]+(\.[\w-]+)*\.[a-zA-Z]{2,})(:\d+)?(/\S*)?$")]
    private static partial Regex Domain();

    public IReadOnlyList<LauncherAction> Actions(LauncherItem item)
    {
        var url = (string)item.Payload!;
        return
        [
            LauncherActions.Simple("Launcher_Open", "\uE774", "Enter", () => ShellLauncher.Open(url)),
            LauncherActions.CopyText(host, "Launcher_CopyUrl", url, "Ctrl+Shift+C"),
        ];
    }
}
