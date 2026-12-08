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
    private int _picks;
    private long _suppressAutoUntil;
    private readonly HashSet<nint> _autoJumped = []; // dialogs already auto-jumped: coming back to one must not undo the user's navigation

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

    /// <summary>Creates the (hidden) bar window ahead of time so the first dialog does not pay for it.</summary>
    public void Prewarm() => _ = Bar;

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
        try
        {
            for (var i = 0; i < 6; i++)
            {
                await Task.Delay(50);
                if (generation != _generation || ForegroundInfo.Foreground() != hwnd) return; // a newer change took over
                if (!FileDialogDetector.IsFileDialog(hwnd)) continue;
                Attach(hwnd);
                return;
            }
        }
        catch (Exception e)
        {
            Log.Error("Dialog jump recheck", e);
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
        try
        {
            var candidates = await CollectAsync();
            if (generation != _generation) return; // the user moved on meanwhile
            _candidates = candidates;
            _next = 0;
            if (candidates.Count == 0) return;
            RegisterHotkey();
            Bar.Show(dialog, candidates, 0);
            _follow.Start();
            if (_host.Settings.DialogJumpAuto && !AutoJumpSuppressed && TryMarkAutoJumped(dialog)) await JumpAsync(candidates[0]);
        }
        catch (Exception e)
        {
            Log.Error("Dialog jump attach", e);
        }
    }

    /// <summary>True the first time this dialog is seen; also forgets windows that no longer exist.</summary>
    internal bool TryMarkAutoJumped(nint dialog)
    {
        _autoJumped.RemoveWhere(h => !ForegroundInfo.Exists(h));
        return _autoJumped.Add(dialog);
    }

    /// <summary>True while a launcher pick is in flight (and shortly after): the pick must not be overridden by an auto-jump.</summary>
    private bool AutoJumpSuppressed => _picks > 0 || Environment.TickCount64 < _suppressAutoUntil;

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
        try
        {
            var index = _next++ % _candidates.Count;
            Bar.Show(_dialog, _candidates, index);
            _ = JumpAsync(_candidates[index]);
        }
        catch (Exception e)
        {
            Log.Error("Dialog jump hotkey", e);
        }
    }

    public Task JumpAsync(string folder) => RunAsync(folder, d => FileDialogNavigator.JumpToAsync(d, folder));

    public Task SelectFileAsync(string file) =>
        RunAsync(Path.GetDirectoryName(file) ?? file, d => FileDialogNavigator.SelectFileAsync(d, file));

    /// <summary>
    /// Launcher pick: navigates the given (captured) dialog to a folder, or selects a file in it. Independent of the
    /// attach state, so a focus change while the launcher closes cannot make it silently do nothing.
    /// </summary>
    public async Task PickAsync(nint dialog, string path, bool isDirectory)
    {
        if (dialog == 0) return;
        _picks++;
        try
        {
            if (!await PasteInjector.ActivateAsync(dialog))
            {
                Report(dialog, DialogJumpOutcome.Failed);
                return;
            }
            var outcome = await Task.Run(() => isDirectory
                ? FileDialogNavigator.JumpToAsync(dialog, path)
                : FileDialogNavigator.SelectFileAsync(dialog, path));
            if (outcome == DialogJumpOutcome.Jumped) RecordJump(isDirectory ? path : Path.GetDirectoryName(path) ?? path);
            else Report(dialog, outcome);
        }
        catch (Exception e)
        {
            Log.Error("Dialog pick", e);
        }
        finally
        {
            _picks--;
            _suppressAutoUntil = Environment.TickCount64 + 1000;
        }
    }

    private async Task RunAsync(string folder, Func<nint, Task<DialogJumpOutcome>> go)
    {
        var dialog = _dialog;
        var generation = _generation;
        if (dialog == 0) return;
        DialogJumpOutcome outcome;
        try
        {
            outcome = await Task.Run(() => go(dialog));
        }
        catch (Exception e)
        {
            Log.Error("Dialog jump", e);
            return;
        }
        if (generation != _generation) return; // the dialog changed or closed meanwhile
        if (outcome == DialogJumpOutcome.Jumped) RecordJump(folder);
        else Report(dialog, outcome);
    }

    private void RecordJump(string folder)
    {
        _recentJumps.Remove(folder);
        _recentJumps.Insert(0, folder);
        if (_recentJumps.Count > MaxCandidates) _recentJumps.RemoveAt(_recentJumps.Count - 1);
    }

    /// <summary>Failure message on the bar when it is attached to that dialog, otherwise a tray notification.</summary>
    private void Report(nint dialog, DialogJumpOutcome outcome)
    {
        var message = Loc.Get(outcome switch
        {
            DialogJumpOutcome.Blocked => "Jump_Blocked",
            DialogJumpOutcome.NoFileNameBox => "Jump_NoNameBox",
            _ => "Jump_Failed",
        });
        if (dialog == _dialog) Bar.ShowMessage(message);
        else _host.Tray.ShowNotification("ClipNest", message);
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
