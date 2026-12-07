using ClipNest.Core;
using ClipNest.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace ClipNest.App.Views;

public sealed partial class SettingsWindow : Window
{
    private const string ContactEmail = "tsix2019@gmail.com";

    private static readonly Core.Settings.PanelEdge[] EdgeOrder =
        [Core.Settings.PanelEdge.Bottom, Core.Settings.PanelEdge.Top, Core.Settings.PanelEdge.Left, Core.Settings.PanelEdge.Right];

    private static readonly RetentionPeriod[] RetentionOrder =
        [RetentionPeriod.Day, RetentionPeriod.Week, RetentionPeriod.Month, RetentionPeriod.Year, RetentionPeriod.Forever];

    private readonly AppHost _host;
    private bool _loading = true;

    public SettingsWindow(AppHost host)
    {
        _host = host;
        InitializeComponent();
        Title = Loc.Get("Settings_Title");
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        SystemBackdrop = new MicaBackdrop();
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "ClipNest.ico"));
        WindowStyler.SetCaptureExcluded(WindowNative.GetWindowHandle(this), host.Settings.HideFromCapture);

        var (work, scale) = DisplayHelper.GetCursorMonitor();
        var w = (int)(900 * scale);
        var h = (int)(640 * scale);
        AppWindow.MoveAndResize(new RectInt32(work.X + (work.Width - w) / 2, work.Y + (work.Height - h) / 2, w, h));

        PanelHotkeyBox.GestureChanged += PanelHotkeyBox_GestureChanged;
        StackHotkeyBox.GestureChanged += StackHotkeyBox_GestureChanged;
        CaptureHotkeyBox.GestureChanged += CaptureHotkeyBox_GestureChanged;
        DelayCaptureHotkeyBox.GestureChanged += (_, g) =>
            ApplyHotkey(DelayCaptureHotkeyBox, g, () => _host.Settings.DelayCaptureHotkey, v => _host.Settings.DelayCaptureHotkey = v);
        PinHotkeyBox.GestureChanged += (_, g) => ApplyHotkey(PinHotkeyBox, g, () => _host.Settings.PinHotkey, v => _host.Settings.PinHotkey = v);
        PinClickThroughHotkeyBox.GestureChanged += (_, g) =>
            ApplyHotkey(PinClickThroughHotkeyBox, g, () => _host.Settings.PinClickThroughHotkey, v => _host.Settings.PinClickThroughHotkey = v);
        HotkeyBox.RecordingChanged += OnHotkeyRecording;
        host.PauseChanged += SyncPause;
        ThemeManager.Changed += RefreshIgnoredApps; // rows use code-built brushes
        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated) CancelHotkeyRecording();
        };
        Closed += (_, _) =>
        {
            // Recording unregisters the global hotkeys; make sure they are back whatever happens.
            CancelHotkeyRecording();
            HotkeyBox.RecordingChanged -= OnHotkeyRecording;
            ThemeManager.Changed -= RefreshIgnoredApps;
            host.PauseChanged -= SyncPause;
            _host.RegisterHotkeys();
        };

        ThemeManager.Register(this);
        LoadValues();
        _loading = false;
    }

    private void LoadValues()
    {
        var s = _host.Settings;

        LanguageBox.Items.Add(Loc.Get("Settings_LangSystem"));
        LanguageBox.Items.Add("English");
        LanguageBox.Items.Add("简体中文");
        LanguageBox.SelectedIndex = s.Language switch { "en-US" => 1, "zh-CN" => 2, _ => 0 };

        ThemeBox.Items.Add(Loc.Get("Theme_System"));
        ThemeBox.Items.Add(Loc.Get("Theme_Light"));
        ThemeBox.Items.Add(Loc.Get("Theme_Dark"));
        ThemeBox.SelectedIndex = ThemeManager.Normalize(s.Theme) switch { ThemeManager.Light => 1, ThemeManager.Dark => 2, _ => 0 };

        foreach (var edge in EdgeOrder) EdgeBox.Items.Add(Loc.Get("Edge_" + edge));
        EdgeBox.SelectedIndex = Math.Max(0, Array.IndexOf(EdgeOrder, s.PanelEdge));

        // The installed fonts are listed when the box opens (a few hundred items, not needed until then).
        FontBox.Items.Add(Loc.Get("Settings_FontSystem"));
        if (!string.IsNullOrWhiteSpace(s.FontFamily)) FontBox.Items.Add(s.FontFamily);
        FontBox.SelectedIndex = FontBox.Items.Count - 1;
        FontBox.DropDownOpened += (_, _) => FillFonts();
        FontRestartBar.IsOpen = false;

        StartupToggle.IsOn = s.LaunchAtStartup;

        foreach (var p in RetentionOrder) RetentionBox.Items.Add(Loc.Get("Retention_" + p));
        RetentionBox.SelectedIndex = Array.IndexOf(RetentionOrder, s.Retention);

        PasteModeBox.Items.Add(Loc.Get("Settings_PasteToApp"));
        PasteModeBox.Items.Add(Loc.Get("Settings_PasteToClipboard"));
        PasteModeBox.SelectedIndex = s.PasteToActiveApp ? 0 : 1;

        PlainTextToggle.IsOn = s.AlwaysPlainText;
        LinkTitlesToggle.IsOn = s.FetchLinkTitles;
        OcrToggle.IsOn = s.OcrImages;

        HotkeyGesture.TryParse(s.PanelHotkey, out var panel);
        HotkeyGesture.TryParse(s.StackHotkey, out var stack);
        PanelHotkeyBox.Gesture = panel;
        StackHotkeyBox.Gesture = stack;
        HotkeyError.IsOpen = false;
        WinVToggle.IsOn = s.UseWinV;
        AdminToggle.IsOn = s.RunAsAdmin && AppHost.CanRunAsAdmin;
        AdminToggle.IsEnabled = AppHost.CanRunAsAdmin;
        HotkeyGesture.TryParse(s.CaptureHotkey, out var capture);
        CaptureHotkeyBox.Gesture = capture;
        HotkeyGesture.TryParse(s.DelayCaptureHotkey, out var delayKey);
        DelayCaptureHotkeyBox.Gesture = delayKey;
        LoadScreenshotExtras(s);
        HotkeyGesture.TryParse(s.PinHotkey, out var pinKey);
        PinHotkeyBox.Gesture = pinKey;
        HotkeyGesture.TryParse(s.PinClickThroughHotkey, out var clickThrough);
        PinClickThroughHotkeyBox.Gesture = clickThrough;
        ShowScreenshotFolder();
        ScreenshotFormatBox.SelectedIndex = string.Equals(s.ScreenshotFormat, "jpg", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        ScreenshotHistoryToggle.IsOn = s.ScreenshotsToHistory;
        CaptureCursorToggle.IsOn = s.CaptureCursor;
        MagnifierToggle.IsOn = s.ShowMagnifier;
        CaptureKeysHelp.Text = Loc.Get("Settings_CaptureKeysHelp");
        LoadAi(s);
        KeysHelp.Text = Loc.Get("Settings_KeysHelp");

        ConfidentialToggle.IsOn = s.IgnoreConfidential;
        SecretsToggle.IsOn = s.DetectSecrets;
        ImagesToggle.IsOn = s.RecordImages;
        CaptureToggle.IsOn = s.HideFromCapture;
        SyncPause();
        RefreshIgnoredApps();

        VersionText.Text = Loc.Format("Settings_Version", typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3));
        DataFolderRow.Description = _host.DataDirectory;
        GitHubRow.Description = UpdateChecker.RepositoryUrl;
        ContactRow.Description = ContactEmail;
        StatsRow.Description = Loc.Format("Settings_StatsValue", _host.Repository.Count(), _host.Repository.GetPinboards().Count);
    }

    private void Save() => _host.SaveSettings();

    private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        var tag = (args.SelectedItem as NavigationViewItem)?.Tag as string;
        GeneralPage.Visibility = tag == "General" ? Visibility.Visible : Visibility.Collapsed;
        ShortcutsPage.Visibility = tag == "Shortcuts" ? Visibility.Visible : Visibility.Collapsed;
        ScreenshotPage.Visibility = tag == "Screenshot" ? Visibility.Visible : Visibility.Collapsed;
        AiPage.Visibility = tag == "Ai" ? Visibility.Visible : Visibility.Collapsed;
        foreach (var page in new UIElement[] { GeneralPage, ShortcutsPage, ScreenshotPage, AiPage, PrivacyPage, AboutPage })
        {
            if (page.Visibility == Visibility.Visible) AnimateIn(page);
        }
        PrivacyPage.Visibility = tag == "Privacy" ? Visibility.Visible : Visibility.Collapsed;
        AboutPage.Visibility = tag == "About" ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The page that just appeared slides up a little and fades in.</summary>
    private static void AnimateIn(UIElement page)
    {
        var shift = new Microsoft.UI.Xaml.Media.TranslateTransform { Y = 14 };
        page.RenderTransform = shift;
        page.Opacity = 0;
        var ease = new Microsoft.UI.Xaml.Media.Animation.CubicEase { EasingMode = Microsoft.UI.Xaml.Media.Animation.EasingMode.EaseOut };
        var duration = new Duration(TimeSpan.FromMilliseconds(220));
        var fade = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation { From = 0, To = 1, Duration = duration, EasingFunction = ease };
        var slide = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation { From = 14, To = 0, Duration = duration, EasingFunction = ease };
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(fade, page);
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(fade, "Opacity");
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(slide, shift);
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(slide, "Y");
        var story = new Microsoft.UI.Xaml.Media.Animation.Storyboard { Children = { fade, slide } };
        story.Begin();
    }

    // ---------- general ----------

    private void LanguageBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.Language = LanguageBox.SelectedIndex switch { 1 => "en-US", 2 => "zh-CN", _ => "system" };
        Save();
    }

    private void ThemeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.Theme = ThemeBox.SelectedIndex switch { 1 => ThemeManager.Light, 2 => ThemeManager.Dark, _ => ThemeManager.System };
        Save();
        ThemeManager.SetMode(_host.Settings.Theme);
    }

    private void EdgeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || EdgeBox.SelectedIndex < 0) return;
        _host.Settings.PanelEdge = EdgeOrder[EdgeBox.SelectedIndex];
        Save(); // used from the next time the panel opens
    }

    private bool _fontsFilled;

    private void FillFonts()
    {
        if (_fontsFilled) return;
        _fontsFilled = true;
        var current = _host.Settings.FontFamily;
        _loading = true;
        FontBox.Items.Clear();
        FontBox.Items.Add(Loc.Get("Settings_FontSystem"));
        foreach (var family in FontList.SystemFamilies()) FontBox.Items.Add(family);
        var index = string.IsNullOrWhiteSpace(current) ? 0 : FontBox.Items.IndexOf(current);
        if (index < 0)
        {
            FontBox.Items.Add(current); // no longer installed: keep showing the saved choice
            index = FontBox.Items.Count - 1;
        }
        FontBox.SelectedIndex = index;
        _loading = false;
    }

    private void FontBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || FontBox.SelectedIndex < 0) return;
        var family = FontBox.SelectedIndex == 0 ? null : FontBox.SelectedItem as string;
        if (family == _host.Settings.FontFamily) return;
        _host.Settings.FontFamily = family;
        Save();
        FontRestartBar.IsOpen = true;
    }

    private void Restart_Click(object sender, RoutedEventArgs e) => _host.Restart();

    private void StartupToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.LaunchAtStartup = StartupToggle.IsOn;
        Save();
        _host.SyncStartupRegistration();
    }

    private async void RetentionBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || RetentionBox.SelectedIndex < 0) return;
        var next = RetentionOrder[RetentionBox.SelectedIndex];
        var current = _host.Settings.Retention;
        if (next == current) return;

        if (RetentionPolicy.IsShrinking(current, next))
        {
            var ok = await ConfirmAsync(Loc.Get("Settings_RetentionConfirmTitle"),
                Loc.Format("Settings_RetentionConfirmBody", Loc.Get("Retention_" + next)), Loc.Get("Common_Delete"));
            if (!ok)
            {
                _loading = true;
                RetentionBox.SelectedIndex = Array.IndexOf(RetentionOrder, current);
                _loading = false;
                return;
            }
        }

        _host.Settings.Retention = next;
        Save();
        await _host.ApplyRetentionAsync();
        _ = _host.Panel.ViewModel.ReloadAsync();
    }

    private void PasteModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.PasteToActiveApp = PasteModeBox.SelectedIndex == 0;
        Save();
    }

    private void PlainTextToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.AlwaysPlainText = PlainTextToggle.IsOn;
        Save();
    }

    private void LinkTitlesToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.FetchLinkTitles = LinkTitlesToggle.IsOn;
        Save();
    }

    private void OcrToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.OcrImages = OcrToggle.IsOn;
        Save();
    }

    private async void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        var count = _host.Repository.Count() - _host.Repository.GetPinboards().Sum(p => _host.Repository.Count(p.Id));
        var ok = await ConfirmAsync(Loc.Get("Settings_ClearConfirmTitle"), Loc.Format("Settings_ClearConfirmBody", count), Loc.Get("Common_Delete"));
        if (!ok) return;
        await Task.Run(_host.ClearHistory);
        _ = _host.Panel.ViewModel.ReloadAsync();
        StatsRow.Description = Loc.Format("Settings_StatsValue", _host.Repository.Count(), _host.Repository.GetPinboards().Count);
    }

    private async Task<bool> ConfirmAsync(string title, string body, string primary)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            RequestedTheme = ((FrameworkElement)Content).ActualTheme,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            Title = title,
            Content = body,
            PrimaryButtonText = primary,
            CloseButtonText = Loc.Get("Common_Cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    // ---------- shortcuts ----------

    private void OnHotkeyRecording(bool recording)
    {
        if (recording)
        {
            _host.Hotkeys.Unregister(AppHost.PanelHotkeyId);
            _host.Hotkeys.Unregister(AppHost.StackHotkeyId);
            _host.Hotkeys.Unregister(AppHost.CaptureHotkeyId);
            _host.Hotkeys.Unregister(AppHost.PinHotkeyId);
            _host.Hotkeys.Unregister(AppHost.PinClickThroughHotkeyId);
            _host.Hotkeys.Unregister(AppHost.DelayCaptureHotkeyId);
        }
        else
        {
            HotkeyError.IsOpen = _host.RegisterHotkeys().Count > 0;
        }
    }

    private void CancelHotkeyRecording()
    {
        PanelHotkeyBox.CancelRecording();
        StackHotkeyBox.CancelRecording();
        CaptureHotkeyBox.CancelRecording();
        PinHotkeyBox.CancelRecording();
        PinClickThroughHotkeyBox.CancelRecording();
        DelayCaptureHotkeyBox.CancelRecording();
    }

    private void CaptureHotkeyBox_GestureChanged(object? sender, HotkeyGesture gesture) =>
        ApplyHotkey(CaptureHotkeyBox, gesture, () => _host.Settings.CaptureHotkey, v => _host.Settings.CaptureHotkey = v);

    private void PanelHotkeyBox_GestureChanged(object? sender, HotkeyGesture gesture) =>
        ApplyHotkey(PanelHotkeyBox, gesture, () => _host.Settings.PanelHotkey, v => _host.Settings.PanelHotkey = v);

    private void StackHotkeyBox_GestureChanged(object? sender, HotkeyGesture gesture) =>
        ApplyHotkey(StackHotkeyBox, gesture, () => _host.Settings.StackHotkey, v => _host.Settings.StackHotkey = v);

    /// <summary>Switches to <paramref name="gesture"/>; if another app owns it, keeps the previous shortcut.</summary>
    private void ApplyHotkey(HotkeyBox box, HotkeyGesture gesture, Func<string> get, Action<string> set)
    {
        var previous = get();
        var text = gesture.IsValid ? gesture.ToString() : ""; // invalid = cleared (Delete while recording)
        set(text);
        // Only this shortcut matters here: another one may already be taken by some other app.
        var failed = _host.RegisterHotkeys().Contains(text) && text.Length > 0;
        if (failed)
        {
            set(previous);
            if (HotkeyGesture.TryParse(previous, out var old)) box.Gesture = old;
            _host.RegisterHotkeys();
        }
        else
        {
            Save();
        }
        HotkeyError.IsOpen = failed;
    }

    private void WinVToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.UseWinV = WinVToggle.IsOn;
        Save();
        _host.ApplyWinV();
    }

    private void AdminToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (_host.SetRunAsAdmin(AdminToggle.IsOn)) return;
        // The UAC prompt was declined: the setting stayed off.
        _loading = true;
        AdminToggle.IsOn = false;
        _loading = false;
    }

    private void ResetShortcuts_Click(object sender, RoutedEventArgs e)
    {
        var defaults = new Core.Settings.AppSettings();
        _host.Settings.PanelHotkey = defaults.PanelHotkey;
        _host.Settings.StackHotkey = defaults.StackHotkey;
        _host.Settings.CaptureHotkey = defaults.CaptureHotkey;
        _host.Settings.PinHotkey = defaults.PinHotkey;
        _host.Settings.PinClickThroughHotkey = defaults.PinClickThroughHotkey;
        _host.Settings.DelayCaptureHotkey = defaults.DelayCaptureHotkey;
        Save();
        HotkeyGesture.TryParse(defaults.PanelHotkey, out var panel);
        HotkeyGesture.TryParse(defaults.StackHotkey, out var stack);
        HotkeyGesture.TryParse(defaults.CaptureHotkey, out var capture);
        PanelHotkeyBox.Gesture = panel;
        StackHotkeyBox.Gesture = stack;
        CaptureHotkeyBox.Gesture = capture;
        HotkeyGesture.TryParse(defaults.PinHotkey, out var pinKey);
        PinHotkeyBox.Gesture = pinKey;
        PinClickThroughHotkeyBox.Gesture = default;
        DelayCaptureHotkeyBox.Gesture = default;
        HotkeyError.IsOpen = _host.RegisterHotkeys().Count > 0;
    }

    // ---------- screenshot ----------

    private void ShowScreenshotFolder()
    {
        ScreenshotFolderText.Text = _host.Capture.Folder;
        ToolTipService.SetToolTip(ScreenshotFolderText, _host.Capture.Folder);
    }

    private async void ScreenshotFolderChange_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.PicturesLibrary };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        var folder = await picker.PickSingleFolderAsync();
        if (folder is null) return;
        _host.Settings.ScreenshotFolder = folder.Path;
        Save();
        ShowScreenshotFolder();
    }

    private void ScreenshotFolderOpen_Click(object sender, RoutedEventArgs e)
    {
        var folder = _host.Capture.Folder;
        try
        {
            Directory.CreateDirectory(folder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + folder + "\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Platform.Log.Error("Open screenshot folder", ex);
        }
    }

    private void ScreenshotFormatBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.ScreenshotFormat = ScreenshotFormatBox.SelectedIndex == 1 ? "jpg" : "png";
        Save();
    }

    private void ScreenshotHistoryToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.ScreenshotsToHistory = ScreenshotHistoryToggle.IsOn;
        Save();
    }

    private void CaptureCursorToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.CaptureCursor = CaptureCursorToggle.IsOn;
        Save();
    }

    private void MagnifierToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.ShowMagnifier = MagnifierToggle.IsOn;
        Save();
    }

    // ---------- AI ----------

    /// <summary>(label key, base URL, model, vision) — suggestions; every field stays editable.</summary>
    private static readonly (string Key, string Url, string Model, bool Vision)[] AiPresets =
    [
        ("Settings_AiPresetCustom", "", "", false),
        ("Settings_AiPresetDeepSeek", "https://api.deepseek.com/v1", "deepseek-chat", true),
        ("Settings_AiPresetQwen", "https://dashscope.aliyuncs.com/compatible-mode/v1", "qwen-vl-plus", true),
        ("Settings_AiPresetKimi", "https://api.moonshot.cn/v1", "moonshot-v1-8k-vision-preview", true),
        ("Settings_AiPresetZhipu", "https://open.bigmodel.cn/api/paas/v4", "glm-4v-flash", true),
        ("Settings_AiPresetOpenAI", "https://api.openai.com/v1", "gpt-4o-mini", true),
        ("Settings_AiPresetOllama", "http://localhost:11434/v1", "llava", true),
    ];

    private static readonly (string Value, string Key)[] AiLanguages =
    [
        ("auto", "Settings_AiLangAuto"), ("Simplified Chinese", "Settings_AiLangZh"), ("English", "Settings_AiLangEn"),
        ("Japanese", "Settings_AiLangJa"), ("Korean", "Settings_AiLangKo"), ("French", "Settings_AiLangFr"),
        ("German", "Settings_AiLangDe"), ("Spanish", "Settings_AiLangEs"),
    ];

    private void LoadAi(Core.Settings.AppSettings s)
    {
        AiPresetBox.Items.Clear();
        foreach (var p in AiPresets) AiPresetBox.Items.Add(Loc.Get(p.Key));
        var preset = Array.FindIndex(AiPresets, p => p.Url.Length > 0 && string.Equals(p.Url, s.AiBaseUrl.Trim(), StringComparison.OrdinalIgnoreCase));
        AiPresetBox.SelectedIndex = Math.Max(0, preset);
        AiBaseUrlBox.Text = s.AiBaseUrl;
        AiKeyBox.Password = Platform.Ai.SecretStore.Unprotect(s.AiKey);
        FillModels(s.AiModels, s.AiModel);
        AiVisionToggle.IsOn = s.AiVision;
        AiTranslateBox.Items.Clear();
        foreach (var l in AiLanguages) AiTranslateBox.Items.Add(Loc.Get(l.Key));
        AiTranslateBox.SelectedIndex = Math.Max(0, Array.FindIndex(AiLanguages, l => string.Equals(l.Value, s.AiTranslateTo, StringComparison.OrdinalIgnoreCase)));
    }

    private void AiPresetBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || AiPresetBox.SelectedIndex <= 0) return;
        var p = AiPresets[AiPresetBox.SelectedIndex];
        AiBaseUrlBox.Text = p.Url;
        AiModelBox.Text = p.Model;
        AiVisionToggle.IsOn = p.Vision; // saves through its handler
        SaveAi();
    }

    private void AiBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var urlChanged = AiBaseUrlBox.Text.Trim() != _host.Settings.AiBaseUrl;
        SaveAi();
        if (urlChanged) _ = RefreshModelsAsync(quiet: true);
    }

    private void AiKey_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var keyChanged = AiKeyBox.Password.Trim() != Platform.Ai.SecretStore.Unprotect(_host.Settings.AiKey);
        SaveAi();
        // With a key in place, fetch the service's models so they can be picked instead of typed.
        if (keyChanged || _host.Settings.AiModels.Count == 0) _ = RefreshModelsAsync(quiet: true);
    }

    private void FillModels(IReadOnlyList<string> models, string current)
    {
        var was = _loading;
        _loading = true;
        AiModelBox.Items.Clear();
        foreach (var m in models) AiModelBox.Items.Add(m);
        if (current.Length > 0 && !models.Contains(current)) AiModelBox.Items.Insert(0, current);
        AiModelBox.SelectedItem = current.Length > 0 ? current : null;
        AiModelBox.Text = current;
        _loading = was;
    }

    private void AiModelBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || AiModelBox.SelectedItem is not string model) return;
        _host.Settings.AiModel = model;
        Save();
    }

    private void AiModelBox_TextSubmitted(ComboBox sender, ComboBoxTextSubmittedEventArgs e)
    {
        var model = e.Text.Trim();
        if (model.Length == 0) return;
        _host.Settings.AiModel = model;
        Save();
    }

    private void AiRefreshModels_Click(object sender, RoutedEventArgs e)
    {
        SaveAi();
        _ = RefreshModelsAsync(quiet: false);
    }

    /// <summary>Loads the model list from the service into the picker; picks one when none is chosen yet.</summary>
    private async Task RefreshModelsAsync(bool quiet)
    {
        if (_host.Settings.AiBaseUrl.Length == 0) return;
        AiRefreshModels.IsEnabled = false;
        AiTestProgress.IsActive = true;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var models = await _host.Ai.RefreshModelsAsync(cts.Token);
            if (models.Count == 0)
            {
                if (!quiet) AiTestResult.Text = Loc.Get("Settings_AiNoModels");
                return;
            }
            if (_host.Settings.AiModel.Length == 0)
            {
                // None chosen yet: prefer a general chat or vision model over embeddings, audio and the like.
                _host.Settings.AiModel = models.FirstOrDefault(m => m.Contains("chat", StringComparison.OrdinalIgnoreCase) || m.Contains("vl", StringComparison.OrdinalIgnoreCase))
                    ?? models[0];
                Save();
            }
            FillModels(models, _host.Settings.AiModel);
            AiTestResult.Text = Loc.Format("Settings_AiModelsLoaded", models.Count);
        }
        catch (Exception ex)
        {
            if (!quiet) AiTestResult.Text = Ai.AiService.Describe(ex);
        }
        finally
        {
            AiRefreshModels.IsEnabled = true;
            AiTestProgress.IsActive = false;
        }
    }

    private void AiVisionToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.AiVision = AiVisionToggle.IsOn;
        Save();
    }

    private void AiTranslateBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || AiTranslateBox.SelectedIndex < 0) return;
        _host.Settings.AiTranslateTo = AiLanguages[AiTranslateBox.SelectedIndex].Value;
        Save();
    }

    private void SaveAi()
    {
        var s = _host.Settings;
        var url = AiBaseUrlBox.Text.Trim();
        if (s.AiBaseUrl != url) s.AiConsent = false; // a new service: ask again before sending anything
        s.AiBaseUrl = url;
        var typed = (AiModelBox.SelectedItem as string ?? AiModelBox.Text ?? "").Trim();
        if (typed.Length > 0) s.AiModel = typed;
        s.AiKey = Platform.Ai.SecretStore.Protect(AiKeyBox.Password.Trim());
        Save();
    }

    private async void AiTestButton_Click(object sender, RoutedEventArgs e)
    {
        SaveAi();
        if (!_host.Ai.IsConfigured)
        {
            AiTestResult.Text = Loc.Get("Settings_AiTestIncomplete");
            return;
        }
        AiTestButton.IsEnabled = false;
        AiTestProgress.IsActive = true;
        AiTestResult.Text = "";
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            var endpoint = _host.Ai.Endpoint;
            var reply = await _host.Ai.Client.CompleteAsync(endpoint, [Core.Ai.ChatMessage.User("Reply with the single word: OK")], cts.Token);
            if (_host.Settings.AiVision)
            {
                // A tiny image: does the model accept pictures?
                var png = await Task.Run(() => _host.Images.EncodePng(new byte[8 * 8 * 4], 8, 8));
                await _host.Ai.Client.CompleteAsync(endpoint, [Core.Ai.ChatMessage.User("Reply with the single word: OK", png)], cts.Token);
            }
            AiTestResult.Text = Loc.Format("Settings_AiTestOk", reply.Trim().Length > 40 ? reply.Trim()[..40] + "…" : reply.Trim());
        }
        catch (Exception ex)
        {
            AiTestResult.Text = Ai.AiService.Describe(ex);
        }
        finally
        {
            AiTestButton.IsEnabled = true;
            AiTestProgress.IsActive = false;
        }
    }

    // ---------- screenshot extras: delay, watermark ----------

    private static readonly int[] Delays = [1, 2, 3, 5, 10];
    private static readonly string[] WatermarkModes = ["off", "always", "optional"];

    private void LoadScreenshotExtras(Core.Settings.AppSettings s)
    {
        CaptureDelayBox.Items.Clear();
        foreach (var d in Delays) CaptureDelayBox.Items.Add(Loc.Format("Settings_Seconds", d));
        var delayIndex = Array.IndexOf(Delays, s.CaptureDelaySeconds);
        CaptureDelayBox.SelectedIndex = delayIndex >= 0 ? delayIndex : 2;
        WatermarkModeBox.Items.Clear();
        foreach (var key in new[] { "Settings_WatermarkOff", "Settings_WatermarkAlways", "Settings_WatermarkOptional" }) WatermarkModeBox.Items.Add(Loc.Get(key));
        WatermarkModeBox.SelectedIndex = Math.Max(0, Array.IndexOf(WatermarkModes, s.WatermarkMode));
        WatermarkTextBox.Text = s.WatermarkText;
        WatermarkTiledToggle.IsOn = s.WatermarkTiled;
        ShowWatermarkRows();
    }

    private void ShowWatermarkRows()
    {
        var on = WatermarkModeBox.SelectedIndex > 0;
        WatermarkTextRow.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        WatermarkTiledRow.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CaptureDelayBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || CaptureDelayBox.SelectedIndex < 0) return;
        _host.Settings.CaptureDelaySeconds = Delays[CaptureDelayBox.SelectedIndex];
        Save();
    }

    private void WatermarkModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ShowWatermarkRows();
        if (_loading || WatermarkModeBox.SelectedIndex < 0) return;
        _host.Settings.WatermarkMode = WatermarkModes[WatermarkModeBox.SelectedIndex];
        Save();
    }

    private void WatermarkTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.WatermarkText = WatermarkTextBox.Text.Trim();
        Save();
    }

    private void WatermarkTiledToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.WatermarkTiled = WatermarkTiledToggle.IsOn;
        Save();
    }

    // ---------- privacy ----------

    private void ConfidentialToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.IgnoreConfidential = ConfidentialToggle.IsOn;
        Save();
    }

    private void SecretsToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.DetectSecrets = SecretsToggle.IsOn;
        Save();
    }

    private void ImagesToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.RecordImages = ImagesToggle.IsOn;
        Save();
    }

    // ---------- backup ----------

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary, SuggestedFileName = $"ClipNest-{DateTime.Now:yyyyMMdd}" };
        picker.FileTypeChoices.Add("ZIP", [".zip"]);
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        var file = await picker.PickSaveFileAsync();
        if (file is null) return;
        try
        {
            await _host.ExportBackupAsync(file.Path);
            await InfoAsync(Loc.Get("Settings_Backup"), Loc.Format("Settings_ExportDone", file.Path));
        }
        catch (Exception ex)
        {
            Log.Error("Export backup", ex);
            await InfoAsync(Loc.Get("Settings_Backup"), ex.Message);
        }
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add(".zip");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        if (!await ConfirmAsync(Loc.Get("Settings_ImportConfirmTitle"), Loc.Get("Settings_ImportConfirmBody"), Loc.Get("Settings_Import"))) return;
        try
        {
            await _host.ImportBackupAndRestartAsync(file.Path);
        }
        catch (InvalidDataException)
        {
            await InfoAsync(Loc.Get("Settings_Backup"), Loc.Get("Settings_ImportInvalid"));
        }
        catch (Exception ex)
        {
            Log.Error("Import backup", ex);
            await InfoAsync(Loc.Get("Settings_Backup"), ex.Message);
        }
    }

    private async Task InfoAsync(string title, string body)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            RequestedTheme = ((FrameworkElement)Content).ActualTheme,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            Title = title,
            Content = new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true },
            CloseButtonText = Loc.Get("Common_OK"),
        };
        await dialog.ShowAsync();
    }

    private void CaptureToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.HideFromCapture = CaptureToggle.IsOn;
        Save();
        _host.Panel.ApplyCaptureSetting();
        WindowStyler.SetCaptureExcluded(WindowNative.GetWindowHandle(this), CaptureToggle.IsOn);
    }

    private void PauseToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading || PauseToggle.IsOn == _host.IsPaused) return;
        if (PauseToggle.IsOn) _host.Pause(null);
        else _host.Resume();
    }

    private void SyncPause()
    {
        var was = _loading;
        _loading = true;
        PauseToggle.IsOn = _host.IsPaused;
        _loading = was;
    }

    private void RefreshIgnoredApps()
    {
        IgnoredList.Items.Clear();
        foreach (var path in _host.Settings.IgnoredApps.OrderBy(Path.GetFileName))
        {
            var row = new Grid { ColumnSpacing = 12, Padding = new Thickness(8, 6, 4, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var view = _host.AppView(path);
            var icon = new Image { Width = 24, Height = 24, VerticalAlignment = VerticalAlignment.Center };
            if (view.IconFile is not null) icon.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(view.IconFile));
            row.Children.Add(icon);

            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = view.Name.Length > 0 ? view.Name : Path.GetFileNameWithoutExtension(path) });
            text.Children.Add(new TextBlock
            {
                Text = path,
                Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
                Foreground = ThemeManager.Brush("TextFillColorSecondaryBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            Grid.SetColumn(text, 1);
            row.Children.Add(text);

            var remove = new Button { Content = Loc.Get("Settings_Remove") };
            remove.Click += (_, _) =>
            {
                _host.Settings.IgnoredApps.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
                Save();
                RefreshIgnoredApps();
            };
            Grid.SetColumn(remove, 2);
            row.Children.Add(remove);
            IgnoredList.Items.Add(row);
        }
        NoIgnoredText.Visibility = _host.Settings.IgnoredApps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AddIgnored(string path)
    {
        if (_host.Settings.IsIgnored(path)) return;
        _host.Settings.IgnoredApps.Add(path);
        _host.Apps.Resolve(path); // cache name + icon for the list
        Save();
        RefreshIgnoredApps();
    }

    private async void AddApp_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add(".exe");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        var file = await picker.PickSingleFileAsync();
        if (file is not null) AddIgnored(file.Path);
    }

    private void RunningAppsMenu_Opening(object sender, object e)
    {
        RunningAppsMenu.Items.Clear();
        var paths = System.Diagnostics.Process.GetProcesses()
            .Where(p => p.MainWindowHandle != 0)
            .Select(p => ProcessInfo.ExePathOf((uint)p.Id))
            .OfType<string>()
            .Where(p => !_host.Settings.IsIgnored(p) && !p.Equals(_host.ExePath, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(p => (Path: p, Name: AppInfoProviderName(p)))
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase);

        foreach (var (path, name) in paths)
        {
            var item = new MenuFlyoutItem { Text = name };
            ToolTipService.SetToolTip(item, path);
            item.Click += (_, _) => AddIgnored(path);
            RunningAppsMenu.Items.Add(item);
        }
    }

    private static string AppInfoProviderName(string path) => AppInfoProvider.DisplayName(path);

    // ---------- about ----------

    private void OpenFolder_Click(object sender, RoutedEventArgs e) => _host.OpenDataFolder();

    private string? _updateUrl;

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        UpdateButton.IsEnabled = false;
        UpdateProgress.IsActive = true;
        UpdateLink.Visibility = Visibility.Collapsed;
        try
        {
            var current = typeof(SettingsWindow).Assembly.GetName().Version ?? new Version(0, 0);
            var update = await UpdateChecker.CheckAsync(current);
            if (update is null)
            {
                UpdateRow.Description = Loc.Get("Settings_UpToDate");
            }
            else
            {
                _updateUrl = update.PageUrl;
                UpdateRow.Description = Loc.Format("Settings_UpdateAvailable", update.Version.ToString(3));
                UpdateLink.Content = Loc.Get("Settings_OpenRelease");
                UpdateLink.Visibility = Visibility.Visible;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Update check failed: {ex.Message}");
            UpdateRow.Description = Loc.Get("Settings_UpdateFailed");
        }
        finally
        {
            UpdateProgress.IsActive = false;
            UpdateButton.IsEnabled = true;
        }
    }

    private void UpdateLink_Click(object sender, RoutedEventArgs e) => OpenUrl(_updateUrl ?? UpdateChecker.ReleasesUrl);

    private void GitHub_Click(object sender, RoutedEventArgs e) => OpenUrl(UpdateChecker.RepositoryUrl);

    private void SendEmail_Click(object sender, RoutedEventArgs e) => OpenUrl("mailto:" + ContactEmail);

    private void CopyEmail_Click(object sender, RoutedEventArgs e)
    {
        var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
        package.SetText(ContactEmail);
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
        ContactRow.Description = Loc.Format("Settings_EmailCopied", ContactEmail);
    }

    private static void OpenUrl(string url) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
}
