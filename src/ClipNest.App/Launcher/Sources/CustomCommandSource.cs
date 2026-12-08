using ClipNest.Core.Launcher;

namespace ClipNest.App.Launcher.Sources;

/// <summary>User-defined commands: "notes todo.txt" runs the command named "notes" with {query} = "todo.txt".</summary>
internal sealed class CustomCommandSource(AppHost host) : ILauncherSource
{
    public string Id => "custom";

    public bool Handles(LauncherMode mode) => mode is LauncherMode.All or LauncherMode.Commands;

    public Task<IReadOnlyList<LauncherItem>> SearchAsync(LauncherQuery query, int limit, CancellationToken ct)
    {
        var text = query.Text.Trim();
        var space = text.IndexOf(' ');
        var head = space < 0 ? text : text[..space];
        var rest = space < 0 ? "" : text[(space + 1)..].Trim();
        var list = new List<LauncherItem>();
        foreach (var command in host.Settings.CustomCommands.Where(c => c.IsValid))
        {
            MatchResult? match = null;
            if (head.Length > 0 && (match = Matcher.Match(head, new MatchTarget(command.Name))) is null) continue;
            if (head.Length == 0 && query.Mode != LauncherMode.Commands) continue;
            list.Add(new LauncherItem
            {
                Key = "custom:" + command.Name,
                Kind = LauncherItemKind.Custom,
                Title = command.Name,
                Subtitle = $"{command.Program} {command.ExpandArguments(rest, "{clipboard}")}".Trim(),
                Glyph = "\uE756",
                Score = (match?.Score ?? 0) + 15,
                Highlights = match?.Positions ?? [],
                Payload = (command, rest),
            });
        }
        return Task.FromResult<IReadOnlyList<LauncherItem>>(list);
    }

    public IReadOnlyList<LauncherAction> Actions(LauncherItem item)
    {
        var (command, rest) = ((CustomCommand, string))item.Payload!;
        return [new LauncherAction(Loc.Get("Launcher_Open"), "\uE756", "Enter", () => host.RunCustomCommand(command, rest))];
    }
}
