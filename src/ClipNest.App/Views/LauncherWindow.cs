using System.Diagnostics;
using ClipNest.App.Launcher;
using ClipNest.Core.Launcher;
using ClipNest.Platform;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;
using Windows.System;
using Windows.UI.Core;
using WinRT.Interop;

namespace ClipNest.App.Views;

/// <summary>The keyboard launcher: a search box with ranked results and an action menu. Created once, then shown/hidden.</summary>
public sealed partial class LauncherWindow : Window
{
    private enum Filter { All, Apps, Files, Folders, Clipboard }

    private const double WidthDip = 680, BoxDip = 56, RowDip = 48, FooterDip = 28;
    private const double ExpandedWidthDip = 960, ExpandedHeightDip = 620, PreviewDip = 320;

    private readonly AppHost _host;
    private readonly LauncherService _service;
    private readonly nint _hwnd;
    private readonly TextBox _box = new() { FontSize = 20, BorderThickness = new Thickness(0), Background = null, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _rows = new();
    private readonly ScrollViewer _scroll = new();
    private readonly TextBlock _footer = new() { FontSize = 12, Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 16, 0) };
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _debounce;

    private IReadOnlyList<LauncherItem> _items = [];
    private IReadOnlyList<LauncherAction>? _menu; // non-null while the action menu is open
    private LauncherItem? _menuItem;
    private int _selected;
    private CancellationTokenSource? _search;
    private (string Key, string Title, string Shortcut, long At)? _pendingConfirm;
    private readonly Stopwatch _sinceShow = new();
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _confirmTimer;
    private bool _shown;
    private readonly StackPanel _filters = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(14, 0, 14, 6), Visibility = Visibility.Collapsed };
    private readonly Border _preview = new() { Width = PreviewDip, Padding = new Thickness(12), Visibility = Visibility.Collapsed };
    private Filter _filter;
    private bool _showPreview = true;
    private CancellationTokenSource? _previewCts;
    private CancellationTokenSource? _answerCts;
    private string? _answer; // the finished AI answer; non-null only while it is on screen
    private bool _flushing; // Enter is waiting for the pending search
    private bool _modalOpen; // a dialog owned by the launcher is open: losing focus must not hide it

    public bool Expanded { get; private set; }

    /// <summary>Keeps the launcher open when it loses focus (screenshot snapshots only).</summary>
    public bool SuppressAutoHide { get; set; }

    public LauncherWindow(AppHost host)
    {
        _host = host;
        _service = host.Launcher;
        _hwnd = WindowNative.GetWindowHandle(this);

        var presenter = OverlappedPresenter.Create();
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.IsAlwaysOnTop = true;
        presenter.SetBorderAndTitleBar(false, false);
        AppWindow.SetPresenter(presenter);
        AppWindow.IsShownInSwitchers = false;
        WindowStyler.MakeToolWindow(_hwnd);
        WindowStyler.SetRoundedCorners(_hwnd);
        WindowStyler.RemoveFrame(_hwnd);
        WindowStyler.SetCaptureExcluded(_hwnd, host.Settings.HideFromCapture);
        WindowStyler.ParkOffscreen(_hwnd); // created hidden at startup: see ParkOffscreen
        // The acrylic backdrop is attached on first show (see PanelWindow): the window is pre-created hidden at
        // startup, and set on a never-shown window DWM draws it as a blank topmost rectangle at the default position.
        AppWindow.Changed += (sender, args) =>
        {
            if (!args.DidVisibilityChange || !sender.IsVisible || _shown) return;
            Log.Warn("Launcher was made visible outside ShowLauncher; hiding it");
            sender.Hide();
        };

        _debounce = host.UI.CreateTimer();
        _debounce.Interval = TimeSpan.FromMilliseconds(40);
        _debounce.IsRepeating = false;
        _debounce.Tick += (_, _) => Fire(SearchAsync(), "Launcher search");

        _box.PlaceholderText = Loc.Get("Launcher_Placeholder");
        _box.TextChanged += (_, _) =>
        {
            ClearAnswer();
            _debounce.Start();
        };
        _box.PreviewKeyDown += OnKey;
        _scroll.Content = _rows;
        _footer.Text = Loc.Get("Launcher_Footer");

        var boxRow = new Grid { Height = BoxDip, Padding = new Thickness(12, 0, 12, 0), ColumnSpacing = 8 };
        boxRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        boxRow.ColumnDefinitions.Add(new ColumnDefinition());
        boxRow.Children.Add(new FontIcon { Glyph = "\uE721", FontSize = 18, Opacity = 0.7 });
        Grid.SetColumn(_box, 1);
        boxRow.Children.Add(_box);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition());
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        body.Children.Add(_scroll);
        Grid.SetColumn(_preview, 1);
        body.Children.Add(_preview);

        foreach (var f in Enum.GetValues<Filter>())
        {
            var chip = new ToggleButton { Content = Loc.Get("Launcher_Filter" + f), IsChecked = f == Filter.All, Padding = new Thickness(10, 3, 10, 3) };
            chip.Click += (_, _) => SetFilter(f);
            _filters.Children.Add(chip);
        }

        var expand = new Button { Content = new FontIcon { Glyph = "\uE740", FontSize = 14 }, Background = null, BorderThickness = new Thickness(0) };
        ToolTipService.SetToolTip(expand, Loc.Get("Launcher_Expand"));
        expand.Click += (_, _) => ToggleExpanded();
        boxRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(expand, 2);
        boxRow.Children.Add(expand);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // box
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // filters
        root.RowDefinitions.Add(new RowDefinition());                            // results + preview
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(FooterDip) });
        root.Children.Add(boxRow);
        Grid.SetRow(_filters, 1);
        root.Children.Add(_filters);
        Grid.SetRow(body, 2);
        root.Children.Add(body);
        Grid.SetRow(_footer, 3);
        root.Children.Add(_footer);
        Content = root;
        ThemeManager.RegisterPopup(this);

        _confirmTimer = host.UI.CreateTimer();
        _confirmTimer.Interval = TimeSpan.FromMilliseconds(3000);
        _confirmTimer.IsRepeating = false;
        _confirmTimer.Tick += (_, _) =>
        {
            if (_pendingConfirm is null) return;
            _pendingConfirm = null;
            if (_shown && _menu is null) Render();
        };

        // The foreground lock can refuse us the focus; then no Deactivated ever comes.
        host.Injector.ForegroundChanged += hwnd =>
        {
            if (!_shown || _modalOpen || SuppressAutoHide || hwnd == 0 || ProcessInfo.IsOwnWindow(hwnd)) return;
            if (_sinceShow.ElapsedMilliseconds < 500) return; // focus may still settle (tray menu closing)
            HideNow();
        };

        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated && _shown && !_modalOpen && !SuppressAutoHide) HideNow();
        };
    }

    public bool IsShown => _shown;

    public void Toggle()
    {
        if (_shown) HideNow();
        else ShowLauncher();
    }

    public void ShowLauncher()
    {
        _host.Injector.CaptureTarget(); // paste results go back to the app the user was in
        WindowStyler.SetCaptureExcluded(_hwnd, _host.Settings.HideFromCapture); // the setting may have changed since creation
        _service.Apps.RefreshIfStale();
        CloseMenu();
        Expanded = false;
        _filter = Filter.All;
        _showPreview = true;
        _filters.Visibility = Visibility.Collapsed;
        _preview.Visibility = Visibility.Collapsed;
        _preview.Child = null;
        foreach (var (chip, f) in _filters.Children.OfType<ToggleButton>().Zip(Enum.GetValues<Filter>())) chip.IsChecked = f == Filter.All;
        _service.DialogTarget = _host.DialogJump.CurrentDialog;
        _box.PlaceholderText = Loc.Get(_service.DialogTarget != 0 ? "Launcher_ForDialog" : "Launcher_Placeholder");
        _box.Text = "";
        _items = [];
        Render();
        Resize(1);
        WindowStyler.RemoveFrame(_hwnd);
        SystemBackdrop ??= new Microsoft.UI.Xaml.Media.DesktopAcrylicBackdrop();
        _shown = true; // before Show: the visibility guard hides the window while this is false
        _sinceShow.Restart();
        AppWindow.Show(true);
        Activate();
        if (!WindowStyler.BringToFront(_hwnd)) Log.Warn("Launcher could not take the foreground");
        _box.Focus(FocusState.Programmatic);
        Fire(SearchAsync(), "Launcher search"); // empty box: recommendations
    }

    internal void SetQueryForTests(string text) => _box.Text = text;

    public void HideNow()
    {
        if (!_shown) return;
        _shown = false;
        _search?.Cancel();
        _previewCts?.Cancel();
        ClearAnswer();
        _pendingConfirm = null;
        _confirmTimer.Stop();
        _service.DialogTarget = 0;
        AppWindow.Hide();
    }

    // ---------- search ----------

    private async Task SearchAsync()
    {
        ClearAnswer(); // a new query replaces the answer view
        _search?.Cancel();
        var cts = _search = new CancellationTokenSource();
        var query = _service.Parse(EffectiveText());
        try
        {
            await _service.SearchAsync(query, Expanded ? LauncherService.ExpandedLimit : LauncherService.CompactLimit, items =>
            {
                if (cts.IsCancellationRequested) return;
                if (Expanded && _filter == Filter.Apps) items = items.Where(i => i.Kind == LauncherItemKind.App).ToList();
                var selectedKey = _selected < _items.Count ? _items[_selected].Key : null;
                _items = items;
                _selected = Math.Max(0, items.ToList().FindIndex(i => i.Key == selectedKey));
                if (_menu is null) Render();
                UpdatePreview();
            }, cts.Token);
            if (cts.IsCancellationRequested) return;
            await _service.ResolveIconsAsync(_items);
            if (!cts.IsCancellationRequested && _menu is null)
            {
                Render();
                UpdatePreview();
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            Log.Error("Launcher search", e);
        }
    }

    /// <summary>Runs a task nobody awaits; anything but cancellation is logged instead of escaping.</summary>
    private static void Fire(Task task, string what) => _ = ObserveAsync(task, what);

    private static async Task ObserveAsync(Task task, string what)
    {
        try
        {
            await task;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            Log.Error(what, e);
        }
    }

    // ---------- AI answer ----------

    /// <summary>
    /// Runs a blocking dialog owned by the launcher (it gets the window handle) without the launcher hiding itself
    /// meanwhile; afterwards the launcher takes the focus back. False when the dialog said no or the launcher was closed.
    /// </summary>
    public bool RunModal(Func<nint, bool> dialog)
    {
        if (!_shown) return false;
        _modalOpen = true;
        bool result;
        try
        {
            result = dialog(_hwnd);
        }
        finally
        {
            _modalOpen = false;
        }
        if (!_shown) return false;
        _sinceShow.Restart(); // focus settles again after the dialog
        Activate();
        WindowStyler.BringToFront(_hwnd);
        _box.Focus(FocusState.Programmatic);
        return result;
    }

    /// <summary>Shows a streamed AI answer in place of the results; Enter copies, Ctrl+Enter pastes, Esc closes.</summary>
    public void ShowAnswer(IAsyncEnumerable<string> chunks)
    {
        if (!_shown) return; // closed meanwhile: nothing to stream into
        ClearAnswer(); // cancels a previous stream
        var cts = _answerCts = new CancellationTokenSource();
        CloseMenu();
        var block = new TextBlock { Text = Loc.Get("Launcher_AiThinking"), TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Margin = new Thickness(20, 8, 20, 8) };
        _rows.Children.Clear();
        _rows.Children.Add(block);
        _items = [];
        _selected = 0;
        _previewCts?.Cancel();
        _preview.Child = null;
        Resize(LauncherService.CompactLimit);
        Fire(StreamAnswerAsync(chunks, block, cts), "Launcher AI answer");
    }

    private async Task StreamAnswerAsync(IAsyncEnumerable<string> chunks, TextBlock block, CancellationTokenSource cts)
    {
        var text = new System.Text.StringBuilder();
        try
        {
            await foreach (var chunk in chunks.WithCancellation(cts.Token))
            {
                if (cts.IsCancellationRequested) return;
                text.Append(chunk);
                block.Text = text.ToString();
            }
            if (cts.IsCancellationRequested) return;
            if (text.Length == 0) block.Text = Loc.Get("Ai_ErrorReply");
            else
            {
                _answer = text.ToString();
                _footer.Text = Loc.Get("Launcher_AiDone");
                var report = new HyperlinkButton { Content = Loc.Get("Ai_ReportContent"), FontSize = 12, Padding = new Thickness(0), Margin = new Thickness(20, 0, 20, 8) };
                ToolTipService.SetToolTip(report, Loc.Get("Ai_ReportContentTip"));
                report.Click += (_, _) => _host.ReportAiContent("AI launcher");
                _rows.Children.Add(report);
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
        }
        catch (Exception e)
        {
            Log.Warn($"Launcher AI answer: {e.GetType().Name}: {e.Message}");
            if (cts.IsCancellationRequested) return;
            var message = Ai.AiService.Describe(e);
            block.Text = text.Length > 0 ? text + "\n\n" + message : message;
        }
    }

    /// <summary>Stops a running stream and drops the answer; the footer returns to its normal text.</summary>
    private void ClearAnswer()
    {
        if (_answerCts is { } running)
        {
            _answerCts = null;
            running.Cancel();
            running.Dispose();
        }
        if (_answer is null) return;
        _answer = null;
        _footer.Text = Loc.Get("Launcher_Footer");
    }

    // ---------- rendering ----------

    private void Render()
    {
        _rows.Children.Clear();
        if (_menu is not null)
        {
            _rows.Children.Add(Header(_menuItem!));
            for (var i = 0; i < _menu.Count; i++) _rows.Children.Add(ActionRow(_menu[i], i == _selected));
            Resize(_menu.Count + 1);
            return;
        }
        if (_items.Count == 0 && _box.Text.Trim().Length > 0)
        {
            _rows.Children.Add(new TextBlock { Text = Loc.Get("Launcher_NoResults"), Opacity = 0.6, Margin = new Thickness(20, 14, 20, 14) });
            Resize(1);
            return;
        }
        for (var i = 0; i < _items.Count; i++) _rows.Children.Add(ResultRow(_items[i], i));
        Resize(Math.Max(1, _items.Count));
    }

    private UIElement ResultRow(LauncherItem item, int index)
    {
        var selected = index == _selected;
        var row = new Grid
        {
            Height = RowDip,
            Padding = new Thickness(14, 4, 14, 4),
            ColumnSpacing = 12,
            Background = selected ? ThemeManager.Brush("TabSelectedBrush") : null,
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(6, 0, 6, 0),
        };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(Icon(item));

        var title = new TextBlock { FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis };
        AddHighlighted(title, item.Title, item.Highlights);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(title);
        var subtitle = _pendingConfirm is not null && selected ? Loc.Get("Launcher_ConfirmAgain") : item.Subtitle;
        if (subtitle.Length > 0) texts.Children.Add(new TextBlock { Text = subtitle, FontSize = 12, Opacity = 0.6, TextTrimming = TextTrimming.CharacterEllipsis });
        Grid.SetColumn(texts, 1);
        row.Children.Add(texts);

        if (index < 9)
        {
            var badge = new TextBlock { Text = $"Ctrl+{index + 1}", FontSize = 11, Opacity = 0.5, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(badge, 2);
            row.Children.Add(badge);
        }
        row.PointerPressed += (_, _) =>
        {
            _selected = index;
            Fire(RunDefaultAsync(), "Launcher run");
        };
        return row;
    }

    private static UIElement Icon(LauncherItem item)
    {
        if (item.IconPath is { } file && File.Exists(file))
            return new Image { Source = new BitmapImage(new Uri(file)) { DecodePixelWidth = 56 }, Width = 28, Height = 28, VerticalAlignment = VerticalAlignment.Center };
        return new FontIcon { Glyph = item.Glyph, FontSize = 20, VerticalAlignment = VerticalAlignment.Center };
    }

    private static void AddHighlighted(TextBlock block, string text, int[] positions)
    {
        var marks = new HashSet<int>(positions);
        var i = 0;
        while (i < text.Length)
        {
            var bold = marks.Contains(i);
            var start = i;
            while (i < text.Length && marks.Contains(i) == bold) i++;
            var run = new Run { Text = text[start..i] };
            if (bold) run.FontWeight = FontWeights.Bold;
            block.Inlines.Add(run);
        }
    }

    private UIElement Header(LauncherItem item) => new TextBlock
    {
        Text = "‹  " + item.Title + "  ·  " + Loc.Get("Launcher_Actions"),
        Height = RowDip,
        Padding = new Thickness(20, 14, 20, 0),
        Opacity = 0.7,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };

    private UIElement ActionRow(LauncherAction action, bool selected)
    {
        var row = new Grid
        {
            Height = RowDip,
            Padding = new Thickness(14, 4, 14, 4),
            ColumnSpacing = 12,
            Background = selected ? ThemeManager.Brush("TabSelectedBrush") : null,
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(6, 0, 6, 0),
        };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(new FontIcon { Glyph = action.Glyph, FontSize = 18 });
        var title = new TextBlock { Text = action.Title, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(title, 1);
        row.Children.Add(title);
        var key = new TextBlock { Text = action.Shortcut, Opacity = 0.5, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(key, 2);
        row.Children.Add(key);
        row.PointerPressed += (_, _) => Fire(RunAsync(_menuItem!, action), "Launcher run");
        return row;
    }

    private void Resize(int rows)
    {
        var (work, scale) = DisplayHelper.GetCursorMonitor();
        var visibleRows = Math.Min(rows, LauncherService.CompactLimit);
        var w = (int)((Expanded ? ExpandedWidthDip : WidthDip) * scale);
        var h = (int)((Expanded ? ExpandedHeightDip : BoxDip + visibleRows * RowDip + FooterDip + 8) * scale);
        var x = work.X + (work.Width - w) / 2;
        var y = work.Y + (int)(work.Height * 0.22);
        AppWindow.MoveAndResize(new RectInt32(x, y, w, h));
    }

    // ---------- keys ----------

    private static bool Down(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        var ctrl = Down(VirtualKey.Control);
        var shift = Down(VirtualKey.Shift);
        var alt = Down(VirtualKey.Menu);
        var count = _menu?.Count ?? _items.Count;

        if (_answer is { } answer && e.Key == VirtualKey.Enter && !alt)
        {
            HideNow();
            if (ctrl) Fire(_host.PasteTextAsync(answer), "Launcher paste answer");
            else Fire(Task.Run(() => _host.Writer.Write(new ClipboardPayload { Text = answer }, plainText: true)), "Launcher copy answer");
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.Escape:
                if (_menu is not null) CloseMenu();
                else HideNow();
                break;
            case VirtualKey.Down:
            case VirtualKey.N when ctrl:
                Move(+1, count);
                break;
            case VirtualKey.Up:
            case VirtualKey.P when ctrl:
                Move(-1, count);
                break;
            case VirtualKey.Enter when alt:
                ToggleExpanded();
                break;
            case VirtualKey.P when alt && Expanded:
                _showPreview = !_showPreview;
                _preview.Visibility = _showPreview ? Visibility.Visible : Visibility.Collapsed;
                UpdatePreview();
                break;
            case VirtualKey.Enter when _menu is not null:
                if (_selected < _menu.Count) Fire(RunAsync(_menuItem!, _menu[_selected]), "Launcher run");
                break;
            case VirtualKey.Enter:
                Fire(RunShortcutAfterSearchAsync(ctrl && shift ? "Ctrl+Shift+Enter" : ctrl ? "Ctrl+Enter" : "Enter"), "Launcher run");
                break;
            case VirtualKey.Right when _menu is null && _box.SelectionStart == _box.Text.Length && _box.SelectionLength == 0:
            case VirtualKey.O when ctrl && _menu is null:
                OpenMenu();
                break;
            case VirtualKey.Left when _menu is not null:
                CloseMenu();
                break;
            case VirtualKey.C when ctrl && _box.SelectionLength == 0:
                Fire(RunShortcutAsync(shift ? "Ctrl+Shift+C" : "Ctrl+C"), "Launcher run");
                break;
            case VirtualKey.T when ctrl:
                Fire(RunShortcutAsync("Ctrl+T"), "Launcher run");
                break;
            case VirtualKey.Tab when _menu is null && _selected < _items.Count:
                _box.Text = _items[_selected].Title;
                _box.SelectionStart = _box.Text.Length;
                break;
            case >= VirtualKey.Number1 and <= VirtualKey.Number9 when ctrl:
            case >= VirtualKey.NumberPad1 and <= VirtualKey.NumberPad9 when ctrl:
                var n = e.Key >= VirtualKey.NumberPad1 ? e.Key - VirtualKey.NumberPad1 : e.Key - VirtualKey.Number1;
                if (n < _items.Count)
                {
                    _selected = n;
                    Fire(RunShortcutAsync("Enter"), "Launcher run");
                }
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void Move(int delta, int count)
    {
        if (count == 0) return;
        _selected = (_selected + delta + count) % count;
        _pendingConfirm = null;
        Render();
        if (_menu is null && _selected < _rows.Children.Count) ((FrameworkElement)_rows.Children[_selected]).StartBringIntoView();
        UpdatePreview();
    }

    private void OpenMenu()
    {
        if (_selected >= _items.Count) return;
        _menuItem = _items[_selected];
        _menu = _service.ActionsFor(_menuItem);
        _selected = 0;
        Render();
    }

    private void CloseMenu()
    {
        if (_menu is null) return;
        _selected = Math.Max(0, _items.ToList().IndexOf(_menuItem!));
        _menu = null;
        _menuItem = null;
        Render();
        UpdatePreview();
    }

    /// <summary>Enter right after typing: finish the pending (debounced) search first so the item that runs matches the text.</summary>
    private async Task RunShortcutAfterSearchAsync(string shortcut)
    {
        if (_flushing) return; // a second Enter while the search finishes must not run the item twice
        if (_debounce.IsRunning)
        {
            _flushing = true;
            try
            {
                _debounce.Stop();
                await SearchAsync();
            }
            finally
            {
                _flushing = false;
            }
        }
        await RunShortcutAsync(shortcut);
    }

    private Task RunDefaultAsync() => RunShortcutAsync("Enter");

    private Task RunShortcutAsync(string shortcut)
    {
        if (_selected >= _items.Count) return Task.CompletedTask;
        var item = _items[_selected];
        var actions = _service.ActionsFor(item);
        var action = shortcut == "Enter" ? actions.FirstOrDefault() : actions.FirstOrDefault(a => a.Shortcut == shortcut);
        return action is null ? Task.CompletedTask : RunAsync(item, action);
    }

    private async Task RunAsync(LauncherItem item, LauncherAction action)
    {
        if (action.Confirm)
        {
            var now = Environment.TickCount64;
            if (_pendingConfirm is not { } p || p.Key != item.Key || p.Title != action.Title || p.Shortcut != action.Shortcut || now - p.At > 3000)
            {
                _pendingConfirm = (item.Key, action.Title, action.Shortcut, now);
                _confirmTimer.Stop();
                _confirmTimer.Start();
                CloseMenu();
                Render();
                return;
            }
        }
        _pendingConfirm = null;
        _confirmTimer.Stop();
        var text = _box.Text;
        if (!action.KeepOpen) HideNow();
        await _service.RunAsync(item, action, text);
    }

    // ---------- expanded mode ----------

    private void ToggleExpanded()
    {
        Expanded = !Expanded;
        _filters.Visibility = Expanded ? Visibility.Visible : Visibility.Collapsed;
        _preview.Visibility = Expanded && _showPreview ? Visibility.Visible : Visibility.Collapsed;
        if (!Expanded) _preview.Child = null;
        Resize(Math.Max(1, _items.Count));
        Fire(SearchAsync(), "Launcher search");
        _box.Focus(FocusState.Programmatic); // the expand button must not keep the keyboard
    }

    private void SetFilter(Filter filter)
    {
        _filter = filter;
        foreach (var (chip, f) in _filters.Children.OfType<ToggleButton>().Zip(Enum.GetValues<Filter>())) chip.IsChecked = f == filter;
        Fire(SearchAsync(), "Launcher search");
        _box.Focus(FocusState.Programmatic);
    }

    private string EffectiveText() => (Expanded ? _filter : Filter.All) switch
    {
        Filter.Files => "f " + _box.Text,
        Filter.Folders => "folder: " + _box.Text,
        Filter.Clipboard => "clip " + _box.Text,
        _ => _box.Text,
    };

    // ---------- preview ----------

    private static readonly HashSet<string> ImageExts = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp" };
    private static readonly HashSet<string> TextExts = new(StringComparer.OrdinalIgnoreCase)
        { ".txt", ".md", ".json", ".xml", ".cs", ".py", ".js", ".ts", ".log", ".ini", ".yaml", ".yml", ".csv" };

    private void UpdatePreview()
    {
        if (_menu is not null) return; // the preview stays on the item whose menu is open
        _previewCts?.Cancel();
        if (!Expanded || !_showPreview || _selected >= _items.Count)
        {
            _preview.Child = null;
            return;
        }
        var cts = _previewCts = new CancellationTokenSource();
        Fire(ShowPreviewAsync(_items[_selected], cts), "Launcher preview");
    }

    private async Task ShowPreviewAsync(LauncherItem item, CancellationTokenSource cts)
    {
        UIElement content;
        try
        {
            content = await BuildPreviewAsync(item, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception e)
        {
            Log.Warn($"Launcher preview of {item.Path ?? item.Key} failed: {e.Message}");
            content = new TextBlock { Text = e.Message, TextWrapping = TextWrapping.Wrap, Opacity = 0.6 };
        }
        if (!cts.IsCancellationRequested && _shown) _preview.Child = content;
    }

    private async Task<UIElement> BuildPreviewAsync(LauncherItem item, CancellationToken ct)
    {
        if (item.Payload is Core.ClipItem clip)
        {
            if (clip.Kind == Core.ClipKind.Image && _host.ThumbnailPath(clip) is { } thumb && File.Exists(thumb)) return Picture(thumb);
            return Text(clip.Text is { Length: > 4096 } t ? t[..4096] : clip.Text ?? "");
        }
        if (item.Path is not { } path) return Text(item.Subtitle);
        if (item.Kind == LauncherItemKind.Folder)
        {
            var names = await Task.Run(() =>
            {
                var list = new List<string>();
                foreach (var entry in new DirectoryInfo(path).EnumerateFileSystemInfos())
                {
                    ct.ThrowIfCancellationRequested();
                    list.Add(entry is DirectoryInfo ? entry.Name + "\\" : entry.Name);
                    if (list.Count == 50) break;
                }
                return list;
            }, ct);
            return Text(string.Join('\n', names));
        }
        var ext = Path.GetExtension(path);
        if (ImageExts.Contains(ext) && await Task.Run(() => File.Exists(path), ct)) return Picture(path);
        if (TextExts.Contains(ext))
        {
            var text = await Task.Run(() =>
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
                var buffer = new char[4096];
                return new string(buffer, 0, reader.ReadBlock(buffer, 0, buffer.Length));
            }, ct);
            return Text(text);
        }
        var (size, modified) = await Task.Run(() => new FileInfo(path) is { Exists: true } f ? (f.Length, (DateTime?)f.LastWriteTime) : (0L, null), ct);
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Icon(item));
        panel.Children.Add(new TextBlock { Text = path, TextWrapping = TextWrapping.Wrap });
        if (modified is { } time)
            panel.Children.Add(new TextBlock { Text = Loc.Format("Launcher_PreviewSize", FormatSize(size), time.ToString("g", Loc.Culture)), Opacity = 0.6 });
        return panel;
    }

    private static UIElement Picture(string file) =>
        new Image { Source = new BitmapImage(new Uri(file)) { DecodePixelWidth = 600 }, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top };

    private static UIElement Text(string text) => new ScrollViewer
    {
        Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12, IsTextSelectionEnabled = true },
    };

    private static string FormatSize(long bytes) =>
        bytes < 1024 ? $"{bytes} B" : bytes < 1 << 20 ? $"{bytes / 1024.0:0.#} KB" : bytes < 1 << 30 ? $"{bytes / 1048576.0:0.#} MB" : $"{bytes / 1073741824.0:0.##} GB";
}
