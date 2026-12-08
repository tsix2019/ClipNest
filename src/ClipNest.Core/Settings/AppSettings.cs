using ClipNest.Core.Launcher;

namespace ClipNest.Core.Settings;

/// <summary>User preferences persisted as <c>settings.json</c>.</summary>
public sealed class AppSettings
{
    /// <summary>"system", "en-US" or "zh-CN". Applied on next launch.</summary>
    public string Language { get; set; } = "system";

    /// <summary>"system", "light" or "dark".</summary>
    public string Theme { get; set; } = "system";

    /// <summary>
    /// Off until the user agrees (onboarding or Settings). Existing settings files keep their stored value; the
    /// GitHub installer writes the choice made in its wizard.
    /// </summary>
    public bool LaunchAtStartup { get; set; }
    public RetentionPeriod Retention { get; set; } = RetentionPeriod.Month;

    /// <summary>True: Enter pastes into the previously active app. False: only copies to the clipboard.</summary>
    public bool PasteToActiveApp { get; set; } = true;

    public bool AlwaysPlainText { get; set; }
    public bool FetchLinkTitles { get; set; } = true;
    public bool OcrImages { get; set; } = true;

    public string PanelHotkey { get; set; } = "Ctrl+Shift+V";

    /// <summary>Win+V opens ClipNest instead of Windows' clipboard history (keyboard hook while on).</summary>
    public bool UseWinV { get; set; }

    /// <summary>Run elevated (through a highest-privilege scheduled task) so Win+V and paste also work in admin windows.</summary>
    public bool RunAsAdmin { get; set; }
    public string StackHotkey { get; set; } = "Ctrl+Shift+C";

    /// <summary>Starts a screenshot (empty = no hotkey).</summary>
    public string CaptureHotkey { get; set; } = "F1";

    /// <summary>Where Ctrl+Shift+S saves screenshots; empty = Pictures\ClipNest.</summary>
    public string ScreenshotFolder { get; set; } = "";

    /// <summary>"png" or "jpg".</summary>
    public string ScreenshotFormat { get; set; } = "png";

    /// <summary>Copied and saved screenshots are recorded in the history.</summary>
    public bool ScreenshotsToHistory { get; set; } = true;

    /// <summary>Include the mouse pointer in screenshots.</summary>
    public bool CaptureCursor { get; set; }

    /// <summary>Show the pixel magnifier while selecting.</summary>
    public bool ShowMagnifier { get; set; } = true;

    /// <summary>Pins the clipboard to the screen (or brings back the last closed pin).</summary>
    public string PinHotkey { get; set; } = "F3";

    /// <summary>Turns click-through on or off for all pins (empty = no hotkey).</summary>
    public string PinClickThroughHotkey { get; set; } = "";

    /// <summary>OpenAI-compatible base URL for AI features, e.g. "https://api.deepseek.com/v1". Empty = AI off.</summary>
    public string AiBaseUrl { get; set; } = "";

    public string AiModel { get; set; } = "";

    /// <summary>The API key, encrypted with Windows DPAPI (current user only).</summary>
    public string AiKey { get; set; } = "";

    /// <summary>The model accepts images; otherwise screenshots are sent as OCR text.</summary>
    public bool AiVision { get; set; }

    /// <summary>"auto" (Chinese ⇄ English) or a language name such as "Japanese".</summary>
    public string AiTranslateTo { get; set; } = "auto";

    /// <summary>The user agreed that screenshots may be sent to the configured service.</summary>
    public bool AiConsent { get; set; }

    /// <summary>Models the service offers (fetched with the key), for the model pickers.</summary>
    public List<string> AiModels { get; set; } = [];

    // ---------- screenshot translation engines ----------

    /// <summary>
    /// Who translates screenshots: "ai" (the AI service above), "azure", "deepl", "google", "baidu" or "tencent"
    /// (see <see cref="Ai.TranslationEngines"/>). Fields marked DPAPI hold Windows-encrypted text like <see cref="AiKey"/>.
    /// </summary>
    public string TranslateEngine { get; set; } = "ai";

    /// <summary>The machine translation engine the user agreed to send recognized text to (asked again for another engine).</summary>
    public string TranslateConsentEngine { get; set; } = "";

    /// <summary>Azure AI Translator key (DPAPI).</summary>
    public string AzureTranslatorKey { get; set; } = "";

    /// <summary>Azure resource region such as "eastasia"; empty for a global resource.</summary>
    public string AzureTranslatorRegion { get; set; } = "";

    /// <summary>DeepL API key (DPAPI); Free keys end in ":fx".</summary>
    public string DeepLKey { get; set; } = "";

    /// <summary>Google Cloud API key for Cloud Translation Basic (DPAPI).</summary>
    public string GoogleTranslateKey { get; set; } = "";

    /// <summary>Baidu Translate APP ID (not secret).</summary>
    public string BaiduAppId { get; set; } = "";

    /// <summary>Baidu Translate secret key (DPAPI).</summary>
    public string BaiduSecret { get; set; } = "";

    /// <summary>Tencent Cloud SecretId (DPAPI).</summary>
    public string TencentSecretId { get; set; } = "";

    /// <summary>Tencent Cloud SecretKey (DPAPI).</summary>
    public string TencentSecretKey { get; set; } = "";

    /// <summary>Tencent Cloud region for machine translation.</summary>
    public string TencentRegion { get; set; } = "ap-guangzhou";

    // ---------- end of screenshot translation engines ----------

    /// <summary>Seconds a delayed screenshot waits (tray menu, delayed-capture hotkey).</summary>
    public int CaptureDelaySeconds { get; set; } = 3;

    /// <summary>Starts a delayed screenshot (empty = no hotkey).</summary>
    public string DelayCaptureHotkey { get; set; } = "";

    /// <summary>"off", "always" (every screenshot) or "optional" (a toolbar button turns it on).</summary>
    public string WatermarkMode { get; set; } = "off";

    public string WatermarkText { get; set; } = "";

    /// <summary>Repeat the watermark over the whole image instead of one corner mark.</summary>
    public bool WatermarkTiled { get; set; }

    /// <summary>Executable paths (case-insensitive) whose copies are never recorded.</summary>
    public List<string> IgnoredApps { get; set; } = [];

    /// <summary>Skip content that apps flag as sensitive (password managers etc.).</summary>
    public bool IgnoreConfidential { get; set; } = true;

    /// <summary>Skip text that looks like a credential (private keys, API tokens, JWTs).</summary>
    public bool DetectSecrets { get; set; } = true;

    /// <summary>Record copied images (screenshots etc.).</summary>
    public bool RecordImages { get; set; } = true;

    /// <summary>Hide ClipNest windows from screenshots, recordings and screen sharing.</summary>
    public bool HideFromCapture { get; set; } = true;

    /// <summary>Panel height in device-independent pixels (top/bottom edge).</summary>
    public double PanelHeight { get; set; } = 320;

    /// <summary>Screen edge the panel docks to.</summary>
    public PanelEdge PanelEdge { get; set; } = PanelEdge.Bottom;

    /// <summary>Panel width in device-independent pixels (left/right edge).</summary>
    public double PanelWidth { get; set; } = 340;

    /// <summary>Interface font family; null = the system font.</summary>
    public string? FontFamily { get; set; }

    // ---------- launcher ----------

    /// <summary>Double-tapping Ctrl opens the launcher.</summary>
    public bool LauncherDoubleCtrl { get; set; } = true;

    /// <summary>Longest gap between the two Ctrl taps (150–600 ms).</summary>
    public int DoubleCtrlIntervalMs { get; set; } = 300;

    /// <summary>Optional global hotkey for the launcher ("" = none).</summary>
    public string LauncherHotkey { get; set; } = "";

    /// <summary>Ignore the double Ctrl while a full-screen app (game, video, presentation) is in front.</summary>
    public bool LauncherOffInFullScreen { get; set; } = true;

    /// <summary>Result sources switched off: apps, commands, clipboard, calculator, web, files, custom, ai.</summary>
    public List<string> LauncherDisabledSources { get; set; } = [];

    public List<WebSearchEngine> WebSearches { get; set; } = WebSearchEngine.Defaults();

    /// <summary>Keyword of the engine used by "Search the web for …" when nothing else matches.</summary>
    public string DefaultWebSearch { get; set; } = "bing";

    public List<CustomCommand> CustomCommands { get; set; } = [];

    /// <summary>Search files with Everything (voidtools) when it is running.</summary>
    public bool UseEverything { get; set; } = true;

    /// <summary>Folders ClipNest indexes itself; empty = Desktop, Documents, Downloads and the Start menu.</summary>
    public List<string> FileIndexFolders { get; set; } = [];

    /// <summary>Folder names skipped while indexing (case-insensitive).</summary>
    public List<string> FileIndexExcludes { get; set; } = ["node_modules", ".git", ".svn", ".hg", "__pycache__", "$RECYCLE.BIN"];

    // ---------- dialog jump ----------

    /// <summary>Open/Save dialogs show a bar with folders to jump to.</summary>
    public bool DialogJumpEnabled { get; set; } = true;

    /// <summary>Jumps the dialog to the first suggested folder (registered only while a dialog is in front).</summary>
    public string DialogJumpHotkey { get; set; } = "Ctrl+G";

    /// <summary>Jump to the first suggestion as soon as a dialog opens.</summary>
    public bool DialogJumpAuto { get; set; }

    /// <summary>Folders of recently copied files are suggested too.</summary>
    public bool DialogJumpFromClips { get; set; } = true;

    public bool OnboardingDone { get; set; }

    /// <summary>Store build: the "uninstall the GitHub version" notice was shown once.</summary>
    public bool LegacyInstallNoticeShown { get; set; }

    public bool IsIgnored(string? exePath) =>
        exePath is not null && IgnoredApps.Exists(p => string.Equals(p, exePath, StringComparison.OrdinalIgnoreCase));

    public bool IsLauncherSourceOn(string id) =>
        !LauncherDisabledSources.Exists(s => string.Equals(s, id, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Where the panel docks. Persisted by name.</summary>
public enum PanelEdge
{
    Bottom,
    Top,
    Left,
    Right,
}
