using System.Runtime.CompilerServices;
using ClipNest.App.Launcher.Sources;
using ClipNest.Core.Launcher;
using ClipNest.Platform;
using ClipNest.Platform.Shell;

namespace ClipNest.App.Launcher;

/// <summary>Runs the result sources for a query, merges and ranks their items, and runs actions (learning from picks).</summary>
internal sealed class LauncherService : IDisposable
{
    public const int CompactLimit = 9;
    public const int ExpandedLimit = 200;

    private readonly AppHost _host;
    private readonly ConditionalWeakTable<LauncherItem, ILauncherSource> _owners = new();
    private readonly ShellIcons _icons;
    private UsageRanker? _usage;
    private readonly object _usageLock = new(); // loading the ranker
    private readonly object _writeLock = new(); // chaining usage writes
    private Task _usageWrites = Task.CompletedTask; // usage writes run strictly in order

    public LauncherService(AppHost host)
    {
        _host = host;
        _icons = new ShellIcons(Path.Combine(host.DataDirectory, "icons"), host.Images);
        Apps = new AppSource(host);
        Files = new FileSource(host);
        Sources = [Apps, new CommandSource(host), new CustomCommandSource(host), new CalculatorSource(host), new ClipSource(host), Files, new AiSource(host), new WebSearchSource(host)];
    }

    public List<ILauncherSource> Sources { get; }

    public AppSource Apps { get; }

    public FileSource Files { get; }

    /// <summary>The Open/Save dialog the launcher was opened over (0 = none). Set by the window.</summary>
    public nint DialogTarget { get; set; }

    public UsageRanker Usage
    {
        get
        {
            lock (_usageLock) return _usage ??= new UsageRanker(_host.Repository.LoadUsage());
        }
    }

    public LauncherQuery Parse(string text) => LauncherQuery.Parse(text, DateTimeOffset.Now, _host.Settings.WebSearches);

    /// <summary>Starts the app scan in the background (called once after startup).</summary>
    public void Warm()
    {
        Apps.Refresh();
        _ = Task.Run(() =>
        {
            try
            {
                _ = Usage; // the first search must not load the usage table on the UI thread
            }
            catch (Exception e)
            {
                Log.Warn("Launcher usage warm-up: " + e.Message);
            }
        });
    }

    /// <summary>Calls <paramref name="onUpdate"/> (on the calling thread) each time a source finishes.</summary>
    public async Task SearchAsync(LauncherQuery query, int limit, Action<IReadOnlyList<LauncherItem>> onUpdate, CancellationToken ct)
    {
        var now = DateTimeOffset.Now;
        var usage = Usage;
        var all = new List<LauncherItem>();
        var pending = Sources.Where(s => _host.Settings.IsLauncherSourceOn(s.Id) && s.Handles(query.Mode))
            .Select(s => RunSourceAsync(s, query, limit, ct)).ToList();
        if (pending.Count == 0) onUpdate([]);
        while (pending.Count > 0)
        {
            var done = await Task.WhenAny(pending);
            pending.Remove(done);
            var (source, items) = await done;
            ct.ThrowIfCancellationRequested();
            foreach (var item in items)
            {
                item.Score += usage.Boost(item.Key, query.Text, now);
                _owners.AddOrUpdate(item, source);
            }
            all.AddRange(items);
            onUpdate(Rank(all, limit));
        }
    }

    private static async Task<(ILauncherSource Source, IReadOnlyList<LauncherItem> Items)> RunSourceAsync(
        ILauncherSource source, LauncherQuery query, int limit, CancellationToken ct)
    {
        try
        {
            return (source, await source.SearchAsync(query, limit, ct));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            Log.Error($"Launcher source {source.Id}", e);
            return (source, []);
        }
    }

    private static IReadOnlyList<LauncherItem> Rank(List<LauncherItem> items, int limit) =>
        items.GroupBy(i => i.Key).Select(g => g.MaxBy(i => i.Score)!)
            .OrderByDescending(i => i.Score).ThenBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase)
            .Take(limit).ToList();

    /// <summary>Fills <see cref="LauncherItem.IconPath"/> for items with a path and no icon yet (on the shell thread).</summary>
    public async Task ResolveIconsAsync(IReadOnlyList<LauncherItem> items)
    {
        foreach (var item in items)
        {
            if (item.IconPath is not null || item.Path is null) continue;
            try
            {
                var path = item.Path;
                var dir = item.Kind == LauncherItemKind.Folder;
                item.IconPath = await _host.Shell.RunAsync(() => _icons.IconFor(path, dir)).WaitAsync(TimeSpan.FromSeconds(1));
            }
            catch (Exception e)
            {
                Log.Warn($"Icon for {item.Path}: {e.Message}");
            }
        }
    }

    public IReadOnlyList<LauncherAction> ActionsFor(LauncherItem item) =>
        _owners.TryGetValue(item, out var source) ? source.Actions(item) : [];

    public async Task RunAsync(LauncherItem item, LauncherAction action, string queryText)
    {
        var now = DateTimeOffset.Now;
        if (item.Kind is not (LauncherItemKind.Calculator or LauncherItemKind.Web or LauncherItemKind.Ai))
        {
            var changed = Usage.Record(item.Key, queryText, now); // decayed counts, persisted as computed
            QueueUsageWrite(() => _host.Repository.SaveUsage(changed));
        }
        try
        {
            await action.Run();
        }
        catch (Exception e)
        {
            Log.Error($"Launcher action {action.Title} on {item.Key}", e);
            _host.Tray.ShowNotification("ClipNest", Loc.Format("Launcher_ActionFailed", e.Message));
        }
    }

    public void ClearUsage()
    {
        Usage.Clear();
        QueueUsageWrite(() => _host.Repository.ClearUsage());
    }

    private void QueueUsageWrite(Action write)
    {
        lock (_writeLock)
        {
            _usageWrites = _usageWrites.ContinueWith(_ =>
            {
                try
                {
                    write();
                }
                catch (Exception e)
                {
                    Log.Warn("Launcher usage write: " + e.Message);
                }
            }, TaskScheduler.Default);
        }
    }

    public void Dispose()
    {
        foreach (var source in Sources.OfType<IDisposable>()) source.Dispose();
    }
}
