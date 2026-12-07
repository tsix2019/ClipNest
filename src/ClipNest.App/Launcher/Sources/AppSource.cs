using ClipNest.Core.Launcher;
using ClipNest.Platform;
using ClipNest.Platform.Shell;

namespace ClipNest.App.Launcher.Sources;

/// <summary>Start-menu shortcuts and packaged apps, matched in memory (scanned in the background, refreshed when stale).</summary>
internal sealed class AppSource(AppHost host) : ILauncherSource
{
    private static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(10);
    private IReadOnlyList<(AppEntry App, MatchTarget Target)> _apps = [];
    private DateTime _loadedAt = DateTime.MinValue;
    private Task? _loading;

    public string Id => "apps";

    public bool Handles(LauncherMode mode) => mode == LauncherMode.All;

    public void Refresh()
    {
        if (_loading is { IsCompleted: false }) return;
        _loading = LoadAsync();
    }

    public void RefreshIfStale()
    {
        if (DateTime.UtcNow - _loadedAt > StaleAfter) Refresh();
    }

    private async Task LoadAsync()
    {
        try
        {
            var shortcuts = await Task.Run(AppCatalog.ScanShortcuts);
            var packages = await Task.Run(() => AppCatalog.ScanPackagesAsync(Path.Combine(host.DataDirectory, "icons")));
            var names = new HashSet<string>(shortcuts.Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
            var all = shortcuts.Concat(packages.Where(p => names.Add(p.Name))).ToList();
            _apps = all.Select(a => (a, new MatchTarget(a.Name))).ToList();
            _loadedAt = DateTime.UtcNow;
            Log.Info($"Launcher: {shortcuts.Count} shortcuts, {packages.Count} packaged apps");
        }
        catch (Exception e)
        {
            Log.Error("App scan", e);
        }
    }

    public async Task<IReadOnlyList<LauncherItem>> SearchAsync(LauncherQuery query, int limit, CancellationToken ct)
    {
        if (_apps.Count == 0 && _loading is { } loading) await loading.WaitAsync(ct);
        var apps = _apps;
        if (query.Text.Length == 0)
        {
            // Empty box: the most used apps.
            var keys = host.Launcher.Usage.Recommend(20, DateTimeOffset.Now).Where(k => k.StartsWith("app:", StringComparison.Ordinal)).Take(6).ToList();
            return keys.Select((k, i) => apps.FirstOrDefault(a => Key(a.App) == k))
                .Where(a => a.App is not null)
                .Select((a, i) => Item(a.App, null, 6 - i))
                .ToList();
        }
        var list = new List<LauncherItem>();
        foreach (var (app, target) in apps)
        {
            if (Matcher.Match(query.Text, target) is { } m) list.Add(Item(app, m, m.Score + 20));
        }
        return list;
    }

    private static string Key(AppEntry app) => "app:" + (app.Path ?? app.AppUserModelId);

    private static LauncherItem Item(AppEntry app, MatchResult? match, double score) => new()
    {
        Key = Key(app),
        Kind = LauncherItemKind.App,
        Title = app.Name,
        Subtitle = Loc.Get(app.AppUserModelId is null ? "Launcher_App" : "Launcher_StoreApp"),
        IconPath = app.LogoPath,
        Glyph = "\uE721",
        Score = score,
        Highlights = match?.Positions ?? [],
        Path = app.Path,
        Payload = app,
    };

    public IReadOnlyList<LauncherAction> Actions(LauncherItem item)
    {
        var app = (AppEntry)item.Payload!;
        if (app.AppUserModelId is { } aumid)
            return [LauncherActions.Simple("Launcher_Open", "\uE8E5", "Enter", () => ShellLauncher.OpenPackagedApp(aumid))];
        var path = app.Path!;
        return
        [
            LauncherActions.Simple("Launcher_Open", "\uE8E5", "Enter", () => ShellLauncher.Open(path)),
            LauncherActions.Simple("Launcher_RunAsAdmin", "\uE7EF", "Ctrl+Shift+Enter", () => ShellLauncher.Open(path, asAdmin: true)),
            LauncherActions.Simple("Launcher_Reveal", "\uE838", "Ctrl+Enter", () => ShellLauncher.Reveal(path)),
            LauncherActions.CopyText(host, "Launcher_CopyPath", path, "Ctrl+Shift+C"),
        ];
    }
}
