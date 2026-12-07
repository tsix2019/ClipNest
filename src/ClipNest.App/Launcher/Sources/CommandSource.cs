using ClipNest.Core.Launcher;
using ClipNest.Platform.Shell;

namespace ClipNest.App.Launcher.Sources;

/// <summary>ClipNest's own commands and a few system commands. Matched on the localized title and English aliases.</summary>
internal sealed class CommandSource : ILauncherSource
{
    private sealed record Command(string Id, string TitleKey, string Glyph, string Aliases, Action Run, bool Confirm = false)
    {
        public MatchTarget Title { get; } = new(Loc.Get(TitleKey));
        public MatchTarget Alias { get; } = new(Aliases);
    }

    private readonly List<Command> _commands;

    public CommandSource(AppHost host)
    {
        _commands =
        [
            new("panel", "Cmd_Panel", "", "clipboard history panel", host.ShowPanel),
            new("capture", "Cmd_Capture", "", "screenshot capture snip", () => host.StartCapture(TimeSpan.FromMilliseconds(200))),
            new("pin", "Cmd_Pin", "", "pin clipboard screen", host.Pins.PinClipboard),
            new("stack", "Cmd_Stack", "", "paste stack", host.Stack.Toggle),
            new("pause", "Cmd_Pause", "", "pause resume recording", () =>
            {
                if (host.IsPaused) host.Resume();
                else host.Pause(null);
            }),
            new("settings", "Cmd_Settings", "", "settings options preferences", host.OpenSettings),
            new("lock", "Cmd_Lock", "", "lock computer", SystemCommands.Lock),
            new("sleep", "Cmd_Sleep", "", "sleep suspend", SystemCommands.Sleep),
            new("signout", "Cmd_SignOut", "", "sign out log off logout", SystemCommands.SignOut, Confirm: true),
            new("restart", "Cmd_Restart", "", "restart reboot", SystemCommands.Restart, Confirm: true),
            new("shutdown", "Cmd_ShutDown", "", "shut down shutdown power off", SystemCommands.ShutDown, Confirm: true),
            new("recycle", "Cmd_EmptyRecycleBin", "", "empty recycle bin trash", () => SystemCommands.EmptyRecycleBin(0)),
        ];
    }

    public string Id => "commands";

    public bool Handles(LauncherMode mode) => mode is LauncherMode.All or LauncherMode.Commands;

    public Task<IReadOnlyList<LauncherItem>> SearchAsync(LauncherQuery query, int limit, CancellationToken ct)
    {
        var list = new List<LauncherItem>();
        for (var i = 0; i < _commands.Count; i++)
        {
            var c = _commands[i];
            if (query.Text.Length == 0)
            {
                if (query.Mode == LauncherMode.Commands) list.Add(Item(c, null, 10 - i * 0.01));
                continue;
            }
            var byTitle = Matcher.Match(query.Text, c.Title);
            var byAlias = Matcher.Match(query.Text, c.Alias);
            var best = Math.Max(byTitle?.Score ?? double.MinValue, byAlias?.Score ?? double.MinValue);
            if (best > double.MinValue) list.Add(Item(c, byTitle, best + 10));
        }
        return Task.FromResult<IReadOnlyList<LauncherItem>>(list);
    }

    private static LauncherItem Item(Command c, MatchResult? titleMatch, double score) => new()
    {
        Key = "cmd:" + c.Id,
        Kind = LauncherItemKind.Command,
        Title = c.Title.Text,
        Subtitle = Loc.Get("Launcher_Command"),
        Glyph = c.Glyph,
        Score = score,
        Highlights = titleMatch?.Positions ?? [],
        Payload = c,
    };

    public IReadOnlyList<LauncherAction> Actions(LauncherItem item)
    {
        var c = (Command)item.Payload!;
        return [LauncherActions.Simple("Launcher_Open", c.Glyph, "Enter", c.Run, c.Confirm)];
    }
}
