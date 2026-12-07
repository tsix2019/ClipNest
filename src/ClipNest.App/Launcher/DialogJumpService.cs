using ClipNest.App.Views;
using ClipNest.Core;
using ClipNest.Core.Abstractions;
using ClipNest.Platform;
using ClipNest.Platform.Shell;
using Microsoft.UI.Dispatching;

namespace ClipNest.App.Launcher;

/// <summary>
/// Watches the foreground window; when an Open/Save dialog comes to the front it collects folders (Explorer tabs,
/// Directory Opus tabs, folders of recently copied files, recent jumps), shows the bar and owns the jump hotkey.
/// </summary>
internal sealed class DialogJumpService : IDisposable
{
    private const int MaxCandidates = 5;
    private readonly AppHost _host;
    private readonly DispatcherQueueTimer _follow;
    private readonly List<string> _recentJumps = [];
    private DialogJumpBar? _bar;
    private nint _dialog;
    private IReadOnlyList<string> _candidates = [];
    private int _next;
    private int _generation;

    public DialogJumpService(AppHost host)
    {
        _host = host;
        _follow = host.UI.CreateTimer();
        _follow.Interval = TimeSpan.FromMilliseconds(100);
        _follow.Tick += (_, _) => OnFollowTick();
    }

    /// <summary>The attached dialog (0 = none).</summary>
    public nint CurrentDialog => _dialog;

    private DialogJumpBar Bar => _bar ??= new DialogJumpBar(_host, JumpAsync);

    public void OnForegroundChanged(nint hwnd)
    {
        if (!_host.Settings.DialogJumpEnabled)
        {
            Detach();
            return;
        }
        if (hwnd == 0 || hwnd == _dialog || ProcessInfo.IsOwnWindow(hwnd)) return; // our bar and launcher keep the dialog attached
        if (FileDialogDetector.IsFileDialog(hwnd))
        {
            Attach(hwnd);
            return;
        }
        Detach();
        // The dialog's file view often isn't there yet when the foreground event fires: look again for a moment.
        _ = RecheckAsync(hwnd, _generation);
    }

    private async Task RecheckAsync(nint hwnd, int generation)
    {
        for (var i = 0; i < 3; i++)
        {
            await Task.Delay(100);
            if (generation != _generation || ForegroundInfo.Foreground() != hwnd) return; // a newer change took over
            if (!FileDialogDetector.IsFileDialog(hwnd)) continue;
            Attach(hwnd);
            return;
        }
    }

    /// <summary>Settings changed (enabled / hotkey): start over with whatever is in front now.</summary>
    public void Apply()
    {
        Detach();
        OnForegroundChanged(ForegroundInfo.Foreground());
    }

    private async void Attach(nint dialog)
    {
        Detach();
        _dialog = dialog;
        var generation = ++_generation;
        RegisterHotkey();
        IReadOnlyList<string> candidates;
        try
        {
            candidates = await CollectAsync();
        }
        catch (Exception e)
        {
            Log.Error("Dialog jump candidates", e);
            return;
        }
        if (generation != _generation) return; // the user moved on meanwhile
        _candidates = candidates;
        _next = 0;
        if (candidates.Count == 0) return;
        Bar.Show(dialog, candidates, 0);
        _follow.Start();
        if (_host.Settings.DialogJumpAuto) await JumpAsync(candidates[0]);
    }

    public async Task<IReadOnlyList<string>> CollectAsync()
    {
        var list = new List<string>();
        try
        {
            var explorer = await _host.Shell.RunAsync(ExplorerWindows.List).WaitAsync(TimeSpan.FromSeconds(1));
            list.AddRange(explorer.Select(f => f.Path));
        }
        catch (Exception e)
        {
            Log.Warn("Explorer folders: " + e.Message);
        }
        try
        {
            list.AddRange(await Task.Run(DirectoryOpus.ActiveTabs).WaitAsync(TimeSpan.FromSeconds(2)));
        }
        catch (Exception e)
        {
            Log.Warn("Directory Opus folders: " + e.Message);
        }
        if (_host.Settings.DialogJumpFromClips) list.AddRange(await Task.Run(RecentClipFolders));
        list.AddRange(_recentJumps);
        return await Task.Run(() => list.Where(p => p.Length > 0 && Directory.Exists(p))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxCandidates).ToList());
    }

    private List<string> RecentClipFolders()
    {
        var items = _host.Repository.Query(new ClipQuery(new SearchQuery("", ClipKind.File), Limit: 10));
        return items.SelectMany(i => i.FilePaths)
            .Select(p => Directory.Exists(p) ? p : Path.GetDirectoryName(p))
            .OfType<string>()
            .ToList();
    }

    public void OnHotkey()
    {
        if (_dialog == 0 || _candidates.Count == 0) return;
        var index = _next++ % _candidates.Count;
        Bar.Show(_dialog, _candidates, index);
        _ = JumpAsync(_candidates[index]);
    }

    public Task JumpAsync(string folder) => RunAsync(folder, () => FileDialogNavigator.JumpToAsync(_dialog, folder));

    public Task SelectFileAsync(string file) =>
        RunAsync(Path.GetDirectoryName(file) ?? file, () => FileDialogNavigator.SelectFileAsync(_dialog, file));

    private async Task RunAsync(string folder, Func<Task<DialogJumpOutcome>> go)
    {
        if (_dialog == 0) return;
        var outcome = await Task.Run(go);
        switch (outcome)
        {
            case DialogJumpOutcome.Jumped:
                _recentJumps.Remove(folder);
                _recentJumps.Insert(0, folder);
                if (_recentJumps.Count > MaxCandidates) _recentJumps.RemoveAt(_recentJumps.Count - 1);
                break;
            case DialogJumpOutcome.Blocked:
                Bar.ShowMessage(Loc.Get("Jump_Blocked"));
                break;
            case DialogJumpOutcome.NoFileNameBox:
                Bar.ShowMessage(Loc.Get("Jump_NoNameBox"));
                break;
            default:
                Bar.ShowMessage(Loc.Get("Jump_Failed"));
                break;
        }
    }

    private void OnFollowTick()
    {
        if (_dialog == 0 || !ForegroundInfo.IsAlive(_dialog))
        {
            Detach();
            return;
        }
        _bar?.Follow(_dialog);
    }

    private void RegisterHotkey()
    {
        if (HotkeyGesture.TryParse(_host.Settings.DialogJumpHotkey, out var g) && !_host.Hotkeys.Register(AppHost.DialogJumpHotkeyId, g))
            Log.Warn($"Dialog jump hotkey {g} is taken");
    }

    private void Detach()
    {
        _generation++;
        _dialog = 0;
        _candidates = [];
        _host.Hotkeys.Unregister(AppHost.DialogJumpHotkeyId);
        _follow.Stop();
        _bar?.HideBar();
    }

    public void Dispose()
    {
        Detach();
        _bar?.Close();
    }
}
