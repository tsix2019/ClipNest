using ClipNest.App.ViewModels;
using ClipNest.Platform;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;
using WinRT.Interop;

namespace ClipNest.App.Views;

/// <summary>A strip of folder buttons glued under an Open/Save dialog. Never takes focus from the dialog.</summary>
public sealed partial class DialogJumpBar : Window
{
    private const int HeightDip = 40;
    private readonly AppHost _host;
    private readonly Func<string, Task> _jump;
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
    private readonly TextBlock _message = new() { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8, Visibility = Visibility.Collapsed };
    private readonly nint _hwnd;
    private bool _shown;

    public DialogJumpBar(AppHost host, Func<string, Task> jump)
    {
        _host = host;
        _jump = jump;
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
        WindowStyler.MakeNoActivate(_hwnd);
        WindowStyler.SetRoundedCorners(_hwnd);
        WindowStyler.RemoveFrame(_hwnd);
        WindowStyler.SetCaptureExcluded(_hwnd, host.Settings.HideFromCapture);
        WindowStyler.ParkOffscreen(_hwnd); // created hidden at startup: see ParkOffscreen
        // The acrylic backdrop is attached on first show (see PanelWindow): set on a never-shown window, DWM
        // draws it as a blank topmost rectangle at the default window position.
        AppWindow.Changed += OnAppWindowChanged;

        var title = new TextBlock { Text = Loc.Get("Jump_Title"), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7, Margin = new Thickness(4, 0, 6, 0) };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Padding = new Thickness(8, 4, 8, 4) };
        row.Children.Add(new FontIcon { Glyph = "\uE8DA", FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(title);
        row.Children.Add(_buttons);
        row.Children.Add(_message);
        Content = row;
        ThemeManager.RegisterPopup(this);
    }

    public void Show(nint dialog, IReadOnlyList<string> folders, int highlighted)
    {
        _message.Visibility = Visibility.Collapsed;
        _buttons.Children.Clear();
        for (var i = 0; i < folders.Count; i++)
        {
            var folder = folders[i];
            var name = Path.GetFileName(folder.TrimEnd('\\'));
            var button = new Button
            {
                Content = name.Length > 0 ? name : folder,
                Padding = new Thickness(10, 3, 10, 3),
                Background = ThemeManager.Brush(i == highlighted ? "TabSelectedBrush" : "TabHoverBrush"),
                BorderThickness = new Thickness(0),
            };
            ToolTipService.SetToolTip(button, i == 0 && HotkeyText() is { } key ? $"{folder}\n{Loc.Format("Jump_Hint", key)}" : folder);
            button.Click += async (_, _) => await _jump(folder);
            _buttons.Children.Add(button);
        }
        Follow(dialog);
        WindowStyler.SetCaptureExcluded(_hwnd, _host.Settings.HideFromCapture); // the setting may have changed since creation
        if (!_shown)
        {
            SystemBackdrop ??= new Microsoft.UI.Xaml.Media.DesktopAcrylicBackdrop();
            _shown = true;
            AppWindow.Show(false);
        }
    }

    private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (!args.DidVisibilityChange || !sender.IsVisible || _shown) return;
        Log.Warn("Dialog jump bar was made visible outside Show; hiding it");
        sender.Hide();
    }

    /// <summary>Keeps the bar under the dialog (or just inside its bottom edge when there is no room below).</summary>
    public void Follow(nint dialog)
    {
        if (ForegroundInfo.WindowRect(dialog) is not { } r) return;
        var scale = ForegroundInfo.MonitorScale(dialog);
        var work = ForegroundInfo.WorkAreaOf(dialog);
        var height = (int)(HeightDip * scale);
        _buttons.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        var wanted = (int)((_buttons.DesiredSize.Width + 140) * scale);
        var width = Math.Clamp(wanted, (int)(200 * scale), Math.Max((int)(200 * scale), r.Right - r.Left));
        var y = r.Bottom + (int)(4 * scale);
        if (y + height > work.Y + work.Height) y = r.Bottom - height - (int)(8 * scale);
        AppWindow.MoveAndResize(new RectInt32(r.Left + (int)(8 * scale), y, width, height));
    }

    public void ShowMessage(string text)
    {
        _message.Text = text;
        _message.Visibility = Visibility.Visible;
    }

    public void HideBar()
    {
        if (!_shown) return;
        AppWindow.Hide();
        _shown = false;
    }

    private string? HotkeyText() => _host.Settings.DialogJumpHotkey is { Length: > 0 } k ? k : null;
}
