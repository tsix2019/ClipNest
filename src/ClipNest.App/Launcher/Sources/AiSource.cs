using ClipNest.Core.Ai;
using ClipNest.Core.Launcher;

namespace ClipNest.App.Launcher.Sources;

/// <summary>"ai &lt;question&gt;": streams the answer into the launcher window.</summary>
internal sealed class AiSource(AppHost host) : ILauncherSource
{
    public string Id => "ai";

    public bool Handles(LauncherMode mode) => mode == LauncherMode.Ai;

    public Task<IReadOnlyList<LauncherItem>> SearchAsync(LauncherQuery query, int limit, CancellationToken ct)
    {
        LauncherItem item = !host.Ai.IsConfigured
            ? new() { Key = "ai:setup", Kind = LauncherItemKind.Ai, Title = Loc.Get("Launcher_AiSetup"), Glyph = "\uE713", Score = 1000 }
            : query.Text.Length == 0
                ? new() { Key = "ai:hint", Kind = LauncherItemKind.Ai, Title = Loc.Get("Launcher_AiHint"), Glyph = "\uE8F2", Score = 1000 }
                : new() { Key = "ai:ask", Kind = LauncherItemKind.Ai, Title = Loc.Format("Launcher_AiAsk", query.Text), Subtitle = host.Settings.AiModel, Glyph = "\uE8F2", Score = 1000, Payload = query.Text };
        return Task.FromResult<IReadOnlyList<LauncherItem>>([item]);
    }

    public IReadOnlyList<LauncherAction> Actions(LauncherItem item)
    {
        if (item.Key == "ai:setup") return [LauncherActions.Simple("Launcher_AiSetup", "\uE713", "Enter", () => host.OpenSettingsPage("Ai"))];
        if (item.Payload is not string question) return [];
        return
        [
            new LauncherAction(Loc.Get("Launcher_AiAsk").Replace("{0}", "").Trim(), "\uE8F2", "Enter", () =>
            {
                // The consent prompt is owned by the launcher, which must not hide while it is open.
                if (!host.LauncherWindow.RunModal(owner => host.Ai.EnsureConsent(owner, forQuestions: true))) return Task.CompletedTask;
                host.LauncherWindow.ShowAnswer(host.Ai.Client.StreamAsync(host.Ai.Endpoint, [ChatMessage.User(question)], CancellationToken.None));
                return Task.CompletedTask;
            }) { KeepOpen = true },
        ];
    }
}
