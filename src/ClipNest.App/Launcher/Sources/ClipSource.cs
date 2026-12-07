using ClipNest.Core;
using ClipNest.Core.Abstractions;
using ClipNest.Core.Launcher;

namespace ClipNest.App.Launcher.Sources;

/// <summary>Clipboard history and Pinboard snippets, through the panel's own search.</summary>
internal sealed class ClipSource(AppHost host) : ILauncherSource
{
    public string Id => "clipboard";

    public bool Handles(LauncherMode mode) => mode is LauncherMode.All or LauncherMode.Clipboard;

    public async Task<IReadOnlyList<LauncherItem>> SearchAsync(LauncherQuery query, int limit, CancellationToken ct)
    {
        var clipboardMode = query.Mode == LauncherMode.Clipboard;
        if (!clipboardMode && query.Text.Length < 2) return [];
        var now = DateTimeOffset.Now;
        var count = clipboardMode ? limit : 5;
        var items = await Task.Run(() => host.Repository.Query(new ClipQuery(SearchQuery.Parse(query.Text, now), Limit: count)), ct);
        var list = new List<LauncherItem>(items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            var clip = items[i];
            var app = clip.SourceAppName is { Length: > 0 } a ? " · " + a : "";
            list.Add(new LauncherItem
            {
                Key = "clip:" + clip.Id,
                Kind = LauncherItemKind.Clip,
                Title = TitleOf(clip),
                Subtitle = $"{Loc.KindName(clip.Kind)} · {Loc.RelativeTime(clip.CreatedAt, now)}{app}",
                IconPath = clip.Kind == ClipKind.Image ? host.ThumbnailPath(clip) : host.AppView(clip.SourceAppPath).IconFile,
                Glyph = "\uE721",
                Score = (clipboardMode ? 100 : 5) - i,
                Payload = clip,
            });
        }
        return list;
    }

    private static string TitleOf(ClipItem clip)
    {
        var text = clip.Title
            ?? (clip.Kind == ClipKind.File ? string.Join(", ", clip.FilePaths.Select(Path.GetFileName)) : null)
            ?? (clip.Kind == ClipKind.Image ? clip.OcrText ?? Loc.KindName(clip.Kind) : clip.Text)
            ?? "";
        var line = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";
        return line.Length > 100 ? line[..100] + "…" : line;
    }

    public IReadOnlyList<LauncherAction> Actions(LauncherItem item)
    {
        var clip = (ClipItem)item.Payload!;
        return
        [
            new LauncherAction(Loc.Get("Launcher_Paste"), "\uE77F", "Enter", () => host.PasteAsync([clip], plainText: false)),
            new LauncherAction(Loc.Get("Launcher_PastePlain"), "\uE8E9", "Ctrl+Shift+Enter", () => host.PasteAsync([clip], plainText: true)),
            new LauncherAction(Loc.Get("Launcher_Copy"), "\uE8C8", "Ctrl+C", () => host.PasteAsync([clip], plainText: false, pasteIntoApp: false)),
            LauncherActions.Simple("Launcher_PinToScreen", "\uE718", "Ctrl+T", () => host.Pins.PinItem(clip)),
        ];
    }
}
