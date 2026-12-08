using ClipNest.Core.Launcher;
using ClipNest.Platform;
using ClipNest.Platform.Shell;

namespace ClipNest.App.Launcher;

/// <param name="Shortcut">"Enter", "Ctrl+Enter", "Ctrl+Shift+Enter", "Ctrl+C", "Ctrl+Shift+C", "Ctrl+T" or "" (menu only).</param>
internal sealed record LauncherAction(string Title, string Glyph, string Shortcut, Func<Task> Run)
{
    /// <summary>Needs a second Enter (sign out, restart, shut down).</summary>
    public bool Confirm { get; init; }

    /// <summary>The launcher stays open (e.g. the AI answer is shown in it).</summary>
    public bool KeepOpen { get; init; }
}

internal interface ILauncherSource
{
    /// <summary>Settings id (see <c>AppSettings.LauncherDisabledSources</c>).</summary>
    string Id { get; }

    bool Handles(LauncherMode mode);

    Task<IReadOnlyList<LauncherItem>> SearchAsync(LauncherQuery query, int limit, CancellationToken ct);

    /// <summary>Actions for an item this source returned; the first is the default.</summary>
    IReadOnlyList<LauncherAction> Actions(LauncherItem item);
}

internal static class LauncherActions
{
    private static readonly HashSet<string> Runnable = new(StringComparer.OrdinalIgnoreCase) { ".exe", ".lnk", ".bat", ".cmd", ".msi", ".ps1" };

    public static LauncherAction Simple(string titleKey, string glyph, string shortcut, Action run, bool confirm = false) =>
        new(Loc.Get(titleKey), glyph, shortcut, () =>
        {
            run();
            return Task.CompletedTask;
        }) { Confirm = confirm };

    public static LauncherAction CopyText(AppHost host, string titleKey, string text, string shortcut) =>
        new(Loc.Get(titleKey), "\uE8C8", shortcut, () => Task.Run(() => host.Writer.Write(new ClipboardPayload { Text = text }, plainText: true)));

    public static IReadOnlyList<LauncherAction> ForPath(AppHost host, string path, bool isDirectory)
    {
        var list = new List<LauncherAction>();
        if (host.Launcher.DialogTarget != 0) list.Add(ForDialog(host, path, isDirectory));
        var openShortcut = host.Launcher.DialogTarget != 0 ? "" : "Enter";
        list.Add(Simple("Launcher_Open", "\uE8E5", openShortcut, () => ShellLauncher.Open(path)));
        if (!isDirectory && Runnable.Contains(Path.GetExtension(path)))
            list.Add(Simple("Launcher_RunAsAdmin", "\uE7EF", "Ctrl+Shift+Enter", () => ShellLauncher.Open(path, asAdmin: true)));
        list.Add(Simple("Launcher_Reveal", "\uE838", "Ctrl+Enter", () => ShellLauncher.Reveal(path)));
        list.Add(new LauncherAction(Loc.Get("Launcher_CopyFile"), "\uE8C8", "Ctrl+C",
            () => Task.Run(() => host.Writer.Write(new ClipboardPayload { Files = [path] }, plainText: false))));
        list.Add(CopyText(host, "Launcher_CopyPath", path, "Ctrl+Shift+C"));
        list.Add(Simple("Launcher_TerminalHere", "\uE756", "Ctrl+T", () => ShellLauncher.TerminalHere(isDirectory ? path : Path.GetDirectoryName(path)!)));
        if (!isDirectory) list.Add(Simple("Launcher_OpenWith", "\uE7AC", "", () => ShellLauncher.OpenWith(path)));
        list.Add(Simple("Launcher_Properties", "\uE946", "", () => ShellLauncher.Properties(path)));
        return list;
    }

    private static LauncherAction ForDialog(AppHost host, string path, bool isDirectory)
    {
        // Captured now: the launcher hides before the action runs, and focus changes may detach the service meanwhile.
        // DialogTarget is the dialog the launcher window was opened over; CurrentDialog only as a fallback.
        var dialog = host.Launcher.DialogTarget != 0 ? host.Launcher.DialogTarget : host.DialogJump.CurrentDialog;
        return new(Loc.Get("Launcher_InDialog"), "\uE8DA", "Enter", () => host.DialogJump.PickAsync(dialog, path, isDirectory));
    }
}
