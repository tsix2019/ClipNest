using ClipNest.App.Services;
using ClipNest.App.Views;
using ClipNest.Core;
using ClipNest.Core.Settings;
using ClipNest.Data;
using ClipNest.Platform;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace ClipNest.App;

/// <summary>Display data for a source app (falls back to a neutral header when unknown).</summary>
public sealed record AppInfoView(string Name, uint Color, string? IconFile);

/// <summary>Composition root: owns every service and coordinates capture, paste, tray, hotkeys and windows.</summary>
public sealed class AppHost : IDisposable
{
    public const int PanelHotkeyId = 1;
    public const int StackHotkeyId = 2;
    public const int CaptureHotkeyId = 3;
    public const int PinHotkeyId = 4;
    public const int PinClickThroughHotkeyId = 5;
    public const int DelayCaptureHotkeyId = 6;
    public const int LauncherHotkeyId = 7;
    public const int DialogJumpHotkeyId = 8;
    public const int CustomCommandHotkeyBase = 100; // ids 100…199, one per custom command
    public const int CustomCommandHotkeyCount = 100;

    private static readonly AppInfoView UnknownApp = new("", ColorMath.NeutralHeader, null);

    private readonly bool _autostart;
    private readonly SemaphoreSlim _ingestGate = new(1, 1);
    private readonly List<ClipItem> _undo = []; // newest last
    private readonly Dictionary<string, AppInfoView> _appViews = new(StringComparer.OrdinalIgnoreCase);
    private DispatcherQueueTimer? _maintenanceTimer;
    private DispatcherQueueTimer? _resumeTimer;
    private DispatcherQueueTimer? _backfillTimer;
    private DispatcherQueueTimer? _indexTimer;
    private DispatcherQueueTimer? _startupTrimTimer;
    private nint _trayIcon;
    private SettingsWindow? _settingsWindow;
    private WinVHook? _winV;
    private DoubleCtrlHook? _doubleCtrl;
    private Views.LauncherWindow? _launcherWindow;

    public AppHost(bool autostart)
    {
        _autostart = autostart;
        DataDirectory = ResolveDataDirectory();
    }

    /// <summary>
    /// CLIPNEST_DATA lets tests and portable setups use another folder. The Store build keeps its data in the package's
    /// own LocalState folder (removed with the app); the GitHub build in %LocalAppData%\ClipNest.
    /// </summary>
    internal static string ResolveDataDirectory() =>
        Environment.GetEnvironmentVariable("CLIPNEST_DATA") is { Length: > 0 } custom
            ? custom
            : AppEnvironment.PackageLocalFolder() ?? LegacyDataDirectory;

    /// <summary>The GitHub build's data folder.</summary>
    internal static string LegacyDataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClipNest");

    /// <summary>
    /// Store build, first start: when the GitHub build's data exists and ours is still empty, offers to copy it over
    /// (once: after either answer our folder has a database). Runs before any window, so the copied theme applies.
    /// </summary>
    internal static void OfferLegacyImport()
    {
        if (!AppEnvironment.IsPackaged || Environment.GetEnvironmentVariable("CLIPNEST_DATA") is { Length: > 0 }) return;
        var target = ResolveDataDirectory();
        var legacy = LegacyDataDirectory;
        if (!DataFolderImport.ShouldOffer(legacy, target)) return;
        Log.Initialize(Path.Combine(target, "logs"));
        var language = "system";
        try
        {
            language = new SettingsStore(Path.Combine(legacy, "settings.json")).Load().Language;
        }
        catch (Exception)
        {
            // keep "system"
        }
        Loc.Initialize(language);
        if (!Platform.Capture.NativeDialogs.Confirm(0, Loc.Format("Import_LegacyBody", legacy), Loc.Get("Import_LegacyTitle")))
        {
            // Not asked again: this start creates clipnest.db in our folder. Settings are left to onboarding, so the
            // startup checkbox shows the fresh-install default.
            Log.Info("Legacy data import declined");
            return;
        }
        try
        {
            var count = DataFolderImport.Copy(legacy, target);
            Log.Info($"Imported {count} files from {legacy}");
        }
        catch (Exception e)
        {
            Log.Error("Legacy data import", e);
            Platform.Capture.NativeDialogs.Info(0, Loc.Format("Import_LegacyFailed", e.Message), "ClipNest");
        }
    }

    /// <summary>The saved settings, readable before any window exists (theme and font, see <see cref="App"/>).</summary>
    public static AppSettings PeekSettings()
    {
        try
        {
            return new SettingsStore(Path.Combine(ResolveDataDirectory(), "settings.json")).Load();
        }
        catch (Exception)
        {
            return new AppSettings();
        }
    }

    public string DataDirectory { get; }

    /// <summary>settings.json was there at start (an earlier run, or written by the installer).</summary>
    public bool SettingsFileExisted { get; private set; }
    public DispatcherQueue UI { get; private set; } = null!;
    public SettingsStore SettingsStore { get; private set; } = null!;
    public AppSettings Settings { get; private set; } = null!;
    public ClipRepository Repository { get; private set; } = null!;
    /// <summary>The launcher's file index (fileindex.db): a rebuildable cache, separate from the clipboard database.</summary>
    internal FileIndexStore FileStore { get; private set; } = null!;
    public BlobStore Blobs { get; private set; } = null!;
    public ImageProcessor Images { get; private set; } = null!;
    public AppInfoProvider Apps { get; private set; } = null!;
    public ClipIngestor Ingestor { get; private set; } = null!;
    public MessageWindow Messages { get; private set; } = null!;
    public ClipboardMonitor Monitor { get; private set; } = null!;
    public ClipboardReader Reader { get; private set; } = null!;
    public ClipboardWriter Writer { get; private set; } = null!;
    public HotkeyManager Hotkeys { get; private set; } = null!;
    public PasteInjector Injector { get; private set; } = null!;
    public TrayIcon Tray { get; private set; } = null!;
    public PanelWindow Panel { get; private set; } = null!;
    public Enricher Enricher { get; private set; } = null!;
    public PasteStack Stack { get; private set; } = null!;
    internal Capture.CaptureService Capture { get; private set; } = null!;
    internal Capture.PinManager Pins { get; private set; } = null!;
    internal Ai.AiService Ai { get; private set; } = null!;
    internal Capture.ScrollCaptureService Scroll { get; private set; } = null!;
    internal Capture.GifRecorder Recorder { get; private set; } = null!;
    internal Platform.Shell.StaThread Shell { get; private set; } = null!;
    internal Launcher.DialogJumpService DialogJump { get; private set; } = null!;
    internal Launcher.LauncherService Launcher { get; private set; } = null!;
    internal Launcher.FileIndexer FileIndex { get; private set; } = null!;

    public bool IsPaused => Monitor.Paused;
    public DateTimeOffset? PausedUntil { get; private set; }

    /// <summary>A copy was recorded. Raised on the UI thread.</summary>
    public event Action<IngestResult>? Ingested;

    /// <summary>An item changed (rename, pin, OCR…) or was restored. Raised on the UI thread.</summary>
    public event Action<ClipItem>? ItemChanged;

    public event Action? PauseChanged;

    public string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "ClipNest.exe");

    // ---------- startup ----------

    public void Start()
    {
        UI = DispatcherQueue.GetForCurrentThread();
        Log.Initialize(Path.Combine(DataDirectory, "logs"));
        Log.Info($"Starting ClipNest {typeof(AppHost).Assembly.GetName().Version} (sqlite {Data.Sqlite.SqliteConnection.LibVersion})");

        SettingsStore = new SettingsStore(Path.Combine(DataDirectory, "settings.json"));
        SettingsFileExisted = File.Exists(SettingsStore.FilePath);
        Settings = SettingsStore.Load();
        Loc.Initialize(Settings.Language);
        ThemeManager.Initialize(Settings.Theme);

        var imported = false;
        try
        {
            imported = BackupService.ApplyPendingImport(DataDirectory);
        }
        catch (Exception e)
        {
            Log.Error("Applying backup import", e);
        }
        Repository = ClipRepository.Open(Path.Combine(DataDirectory, "clipnest.db"), out var recovered);
        FileStore = FileIndexStore.Open(Path.Combine(DataDirectory, "fileindex.db"), Log.Warn);
        Blobs = new BlobStore(DataDirectory);
        Images = new ImageProcessor();
        Apps = new AppInfoProvider(Path.Combine(DataDirectory, "icons"), Repository, Images);
        Ingestor = new ClipIngestor(Repository, Blobs, Images, Apps.Resolve);

        Messages = new MessageWindow();
        Messages.AddHandler(OnMessage);
        Reader = new ClipboardReader(Images, () => Settings.IgnoreConfidential);
        Writer = new ClipboardWriter(Messages, Images);
        Monitor = new ClipboardMonitor(Messages);
        Monitor.Changed += OnClipboardChanged;
        Hotkeys = new HotkeyManager(Messages);
        Hotkeys.Pressed += OnHotkey;
        Injector = new PasteInjector();

        _trayIcon = NativeIcon.Load(Path.Combine(AppContext.BaseDirectory, "Assets", "ClipNest.ico"), NativeIcon.SmallIconSize());
        Tray = new TrayIcon(Messages, _trayIcon, TrayTooltip()) { MenuFactory = BuildTrayMenu };
        Tray.Clicked += TogglePanel;

        Panel = new PanelWindow(this);
        Injector.ForegroundChanged += Panel.OnForegroundChanged;
        Enricher = new Enricher(this);
        Stack = new PasteStack(this);
        Capture = new Capture.CaptureService(this);
        Pins = new Capture.PinManager(this);
        Ai = new Ai.AiService(this);
        Scroll = new Capture.ScrollCaptureService(this);
        Recorder = new Capture.GifRecorder(this);
        Shell = new Platform.Shell.StaThread("Shell");
        DialogJump = new Launcher.DialogJumpService(this);
        Launcher = new Launcher.LauncherService(this);
        FileIndex = new Launcher.FileIndexer(this);
        Injector.ForegroundChanged += DialogJump.OnForegroundChanged;

        var failed = RegisterHotkeys();
        ApplyWinV();
        ApplyLauncherTrigger();
        if (failed.Count > 0)
            Tray.ShowNotification(Loc.Get("Notify_HotkeyFailedTitle"), Loc.Format("Notify_HotkeyFailed", string.Join(", ", failed)));
        else if (!Settings.OnboardingDone && !_autostart && Environment.GetEnvironmentVariable("CLIPNEST_SNAPSHOT") is null)
            new OnboardingWindow(this).Activate();
        else
            Tray.ShowNotification("ClipNest", Loc.Format("Notify_Running", Settings.PanelHotkey)); // every start, sign-in start included

        if (recovered)
            Tray.ShowNotification("ClipNest", Loc.Get("Notify_DbRecovered"));
        if (imported)
            Tray.ShowNotification("ClipNest", Loc.Get("Notify_Imported"));

        // Sign-in start changes Windows: nothing is registered before onboarding is finished (see OnboardingWindow).
        if (FirstRun.MaySyncStartup(Settings)) SyncStartupRegistration();
        if (AppEnvironment.IsPackaged) UI.TryEnqueue(DispatcherQueuePriority.Low, NoticeLegacyInstall);

        // Retention + orphan cleanup now and hourly, off the UI thread.
        _ = Task.Run(() => RunMaintenance(sweepOrphans: true));
        _maintenanceTimer = UI.CreateTimer();
        _maintenanceTimer.Interval = TimeSpan.FromHours(1);
        _maintenanceTimer.Tick += (_, _) => Task.Run(() => RunMaintenance(sweepOrphans: false));
        _maintenanceTimer.Start();

        // OCR older images once things have settled.
        // Timers are kept in fields: an unreferenced DispatcherQueueTimer can be collected before it fires.
        _backfillTimer = UI.CreateTimer();
        var backfill = _backfillTimer;
        backfill.Interval = TimeSpan.FromSeconds(20);
        backfill.IsRepeating = false;
        backfill.Tick += (_, _) => Enricher.Backfill();
        backfill.Start();

        // Index files once startup has settled.
        _indexTimer = UI.CreateTimer();
        var index = _indexTimer;
        index.Interval = TimeSpan.FromMinutes(2);
        index.IsRepeating = false;
        index.Tick += (_, _) => FileIndex.Restart();
        index.Start();

        // Startup touched a lot of code once; give those pages back while we sit in the tray.
        _startupTrimTimer = UI.CreateTimer();
        var trim = _startupTrimTimer;
        trim.Interval = TimeSpan.FromSeconds(25);
        trim.IsRepeating = false;
        trim.Tick += (_, _) =>
        {
            if (Panel.IsShown)
            {
                // Don't skip the warm-up for the whole session: look again shortly.
                trim.Interval = TimeSpan.FromSeconds(10);
                trim.Start();
                return;
            }
            try
            {
                Platform.Capture.Painter.Warm(); // one-time GDI+ start, so the first screenshot opens quickly
            }
            catch (Exception e)
            {
                Log.Error("GDI+ warm-up", e);
            }
            try
            {
                Launcher.Warm();
                if (Settings.LauncherDoubleCtrl || Settings.LauncherHotkey.Length > 0) _ = LauncherWindow; // created hidden, so the first double Ctrl only has to show it
                if (Settings.DialogJumpEnabled) DialogJump.Prewarm();
            }
            catch (Exception e)
            {
                Log.Error("Launcher warm-up", e);
            }
            MemoryTrimmer.Trim();
            using var p = System.Diagnostics.Process.GetCurrentProcess();
            Log.Info($"Startup trim: workingSet={p.WorkingSet64 / 1048576} MB private={p.PrivateMemorySize64 / 1048576} MB");
        };
        trim.Start();

        if (Environment.GetEnvironmentVariable("CLIPNEST_SNAPSHOT") is { Length: > 0 } snapshotDir)
            DevTools.RunSnapshot(this, snapshotDir);
        else if (Environment.GetEnvironmentVariable("CLIPNEST_DEMO") is { Length: > 0 })
            DevTools.RunDemo(this);
    }

    /// <summary>Registers hotkeys from settings; returns the gestures that could not be registered.</summary>
    public List<string> RegisterHotkeys()
    {
        var failed = new List<string>();
        // Every shortcut may be cleared in settings (the panel still opens from the tray or Win+V).
        RegisterOptional(PanelHotkeyId, Settings.PanelHotkey, failed);
        RegisterOptional(StackHotkeyId, Settings.StackHotkey, failed);
        RegisterOptional(CaptureHotkeyId, Settings.CaptureHotkey, failed);
        RegisterOptional(DelayCaptureHotkeyId, Settings.DelayCaptureHotkey, failed);
        RegisterOptional(PinHotkeyId, Settings.PinHotkey, failed);
        RegisterOptional(PinClickThroughHotkeyId, Settings.PinClickThroughHotkey, failed);
        RegisterOptional(LauncherHotkeyId, Settings.LauncherHotkey, failed);
        UnregisterCustomCommandHotkeys();
        for (var i = 0; i < Math.Min(Settings.CustomCommands.Count, CustomCommandHotkeyCount); i++)
            RegisterOptional(CustomCommandHotkeyBase + i, Settings.CustomCommands[i].Hotkey, failed);
        return failed;
    }

    /// <summary>Releases every custom command hotkey (while a shortcut is being recorded, and before re-registering).</summary>
    public void UnregisterCustomCommandHotkeys()
    {
        for (var id = CustomCommandHotkeyBase; id < CustomCommandHotkeyBase + CustomCommandHotkeyCount; id++) Hotkeys.Unregister(id);
    }

    /// <summary>
    /// Runs a custom command. Text inserted for {query}/{clipboard} is quoted or URL-encoded so it stays data
    /// (see <see cref="Core.Launcher.CustomCommand.TryBuildLaunch"/>); cmd.exe/batch targets refuse unsafe text.
    /// </summary>
    public async Task RunCustomCommand(Core.Launcher.CustomCommand command, string query)
    {
        try
        {
            var clipboard = "";
            if (command.Arguments.Contains("{clipboard}", StringComparison.Ordinal) || command.Program.Contains("{clipboard}", StringComparison.Ordinal))
            {
                var (read, text) = await Task.Run(() => (Reader.TryReadText(out var t), t));
                if (!read)
                {
                    Tray.ShowNotification("ClipNest", Loc.Format("Launcher_ClipboardBusy", command.Name)); // a busy clipboard is not an empty one: don't run with ""
                    return;
                }
                clipboard = text ?? "";
            }
            if (!command.TryBuildLaunch(query, clipboard, Platform.Shell.ProgramResolver.Resolve, out var target, out var arguments, out var refusal))
                Tray.ShowNotification("ClipNest", Loc.Format(refusal switch
                {
                    Core.Launcher.LaunchRefusal.ProgramNotFound => "Launcher_CustomNotFound",
                    Core.Launcher.LaunchRefusal.TooLongOrNul => "Launcher_CustomTooLong",
                    _ => "Launcher_CustomRefused",
                }, command.Name));
            else if (!Platform.Shell.ShellLauncher.Open(target, arguments))
                Tray.ShowNotification("ClipNest", Loc.Format("Launcher_ActionFailed", command.Program));
        }
        catch (Exception e)
        {
            Log.Error($"Custom command {command.Name}", e);
            Tray.ShowNotification("ClipNest", Loc.Format("Launcher_ActionFailed", e.Message));
        }
    }

    internal Views.LauncherWindow LauncherWindow => _launcherWindow ??= new Views.LauncherWindow(this);

    public void ToggleLauncher() => LauncherWindow.Toggle();

    /// <summary>Installs, updates or removes the double-Ctrl hook to match the settings.</summary>
    public void ApplyLauncherTrigger()
    {
        if (!Settings.LauncherDoubleCtrl)
        {
            _doubleCtrl?.Dispose();
            _doubleCtrl = null;
            return;
        }
        if (_doubleCtrl is null)
        {
            _doubleCtrl = new DoubleCtrlHook(Settings.DoubleCtrlIntervalMs);
            _doubleCtrl.Triggered += () => UI.TryEnqueue(OnDoubleCtrl);
        }
        _doubleCtrl.IntervalMs = Settings.DoubleCtrlIntervalMs;
    }

    private void OnDoubleCtrl()
    {
        if (Settings.LauncherOffInFullScreen && ForegroundInfo.IsFullScreen(ForegroundInfo.Foreground())) return;
        ToggleLauncher();
    }

    /// <summary>Installs or removes the Win+V hook to match the setting.</summary>
    public void ApplyWinV()
    {
        if (Settings.UseWinV == (_winV is not null)) return;
        if (Settings.UseWinV)
        {
            _winV = new WinVHook();
            _winV.Pressed += () => UI.TryEnqueue(TogglePanel);
        }
        else
        {
            _winV!.Dispose();
            _winV = null;
        }
    }

    /// <summary>
    /// The elevated scheduled task is tied to one exe and the default data folder; a portable or test copy with its
    /// own CLIPNEST_DATA can't use it. Never in the Store build: a packaged app does not create elevated tasks.
    /// </summary>
    public static bool CanRunAsAdmin =>
        !AppEnvironment.IsPackaged && Environment.GetEnvironmentVariable("CLIPNEST_DATA") is not { Length: > 0 };

    /// <summary>Store build: state of the startup task after the last read or change (shown in Settings).</summary>
    public StartupTaskStatus StartupTaskStatus { get; private set; } = StartupTaskStatus.Unavailable;

    /// <summary>The startup task's state was read or changed. Raised on the UI thread.</summary>
    public event Action? StartupStatusChanged;

    /// <summary>Store build: reads the startup task (the user may have changed it in Task Manager) and reports it.</summary>
    public async Task RefreshStartupStatusAsync()
    {
        if (!AppEnvironment.IsPackaged) return;
        StartupTaskStatus = await PackagedStartup.GetStatusAsync();
        StartupStatusChanged?.Invoke();
    }

    /// <summary>
    /// Store build, once: the GitHub build's Run entry still starts the old copy at sign-in (and it would take the
    /// single-instance lock), so suggest uninstalling it. Nothing is changed for the user.
    /// </summary>
    private void NoticeLegacyInstall()
    {
        try
        {
            if (Settings.LegacyInstallNoticeShown || !StartupRegistration.IsEnabled()) return;
            Settings.LegacyInstallNoticeShown = true;
            SaveSettings();
            Log.Info("GitHub build's Run entry found");
            Platform.Capture.NativeDialogs.Info(0, Loc.Get("Notice_LegacyInstallBody"), Loc.Get("Notice_LegacyInstallTitle"));
        }
        catch (Exception e)
        {
            Log.Error("Legacy install check", e);
        }
    }

    private readonly Lock _startupGate = new();

    /// <summary>
    /// Matches sign-in start to the settings: the Run key normally; the elevated scheduled task (and no Run key)
    /// when running as administrator. Only an elevated ClipNest can create or delete the task, so this also
    /// finishes switching the setting after the elevated restart. Runs in the background (schtasks is slow).
    /// </summary>
    public void SyncStartupRegistration()
    {
        if (AppEnvironment.IsPackaged)
        {
            // The Run key is virtualized for packaged apps; the manifest's startup task is the supported way.
            var on = Settings.LaunchAtStartup;
            UI.TryEnqueue(async () =>
            {
                StartupTaskStatus = await PackagedStartup.SetEnabledAsync(on);
                StartupStatusChanged?.Invoke();
            });
            return;
        }
        // A copy with its own data folder (portable, test build) must not take over the installed copy's
        // sign-in entry: both use the same Run value and task name.
        if (!CanRunAsAdmin) return;
        var runAsAdmin = Settings.RunAsAdmin && CanRunAsAdmin;
        var atSignIn = Settings.LaunchAtStartup;
        var exe = ExePath;
        _ = Task.Run(() =>
        {
            lock (_startupGate)
            {
                try
                {
                    var viaTask = false;
                    if (AdminLaunch.IsElevated && CanRunAsAdmin)
                    {
                        if (runAsAdmin) viaTask = AdminLaunch.CreateTask(exe, atSignIn);
                        else AdminLaunch.DeleteTask();
                    }
                    var runKey = atSignIn && !viaTask;
                    if (StartupRegistration.IsEnabled() != runKey) StartupRegistration.SetEnabled(runKey, exe);
                }
                catch (Exception e)
                {
                    Log.Error("Startup registration", e);
                }
            }
        });
    }

    /// <summary>
    /// Turns "run as administrator" on or off. Turning it on without admin rights restarts ClipNest elevated (one UAC
    /// prompt); returns false when the user declined, with the setting left off.
    /// </summary>
    public bool SetRunAsAdmin(bool on)
    {
        if (!CanRunAsAdmin) return false;
        Settings.RunAsAdmin = on;
        SaveSettings();
        if (on && !AdminLaunch.IsElevated)
        {
            if (AdminLaunch.StartElevated(ExePath, $"--restart-after {Environment.ProcessId}"))
            {
                Quit();
                return true;
            }
            Settings.RunAsAdmin = false;
            SaveSettings();
            return false;
        }
        SyncStartupRegistration();
        return true;
    }

    public void SaveSettings() => SettingsStore.Save(Settings);

    /// <summary>Opens a new GitHub issue for reporting AI output (policy 11.16). Nothing is attached automatically.</summary>
    public void ReportAiContent(string where) => Platform.Shell.ShellLauncher.Open(ContentReport.IssueUrl(where));

    private bool OnMessage(uint msg, nint wParam, nint lParam, out nint result)
    {
        result = 0;
        if (msg != SingleInstance.ActivateMessage) return false;
        if (wParam == 1) TogglePanel();
        else ShowPanel();
        return true;
    }

    private void OnHotkey(int id)
    {
        if (id == PanelHotkeyId) TogglePanel();
        else if (id == StackHotkeyId) Stack.Toggle();
        else if (id == CaptureHotkeyId) StartCapture();
        else if (id == PinHotkeyId) Pins.PinClipboard();
        else if (id == PinClickThroughHotkeyId) Pins.ToggleClickThrough();
        else if (id == DelayCaptureHotkeyId) Capture.StartDelayed(Settings.CaptureDelaySeconds);
        else if (id == global::ClipNest.App.Capture.CaptureService.CancelDelayHotkeyId) Capture.CancelDelay();
        else if (id == LauncherHotkeyId) ToggleLauncher();
        else if (id == DialogJumpHotkeyId) DialogJump.OnHotkey();
        else if (id >= CustomCommandHotkeyBase && id - CustomCommandHotkeyBase < Settings.CustomCommands.Count)
            _ = RunCustomCommand(Settings.CustomCommands[id - CustomCommandHotkeyBase], "");
        else if (id is global::ClipNest.App.Capture.ScrollCaptureService.DoneHotkeyId or global::ClipNest.App.Capture.ScrollCaptureService.CancelHotkeyId) Scroll.OnHotkey(id);
        else if (id is global::ClipNest.App.Capture.GifRecorder.StopHotkeyId or global::ClipNest.App.Capture.GifRecorder.CancelHotkeyId) Recorder.OnHotkey(id);
    }

    // ---------- capture ----------

    /// <summary>Demo mode: never record the real clipboard (screenshots must only show sample data).</summary>
    internal bool IgnoreClipboard { get; set; }

    private void OnClipboardChanged()
    {
        if (IsPaused || IgnoreClipboard) return;
        _ = Task.Run(async () =>
        {
            await _ingestGate.WaitAsync();
            try
            {
                var snapshot = Reader.Read();
                if (snapshot is null || Settings.IsIgnored(snapshot.SourceAppPath)) return;
                if (Writer.IsEcho(snapshot.Text))
                {
                    Log.Info($"Ignored an echo of our own write by {Path.GetFileName(snapshot.SourceAppPath)}");
                    return;
                }
                if (_ignoreNext)
                {
                    _ignoreNext = false;
                    return;
                }
                if (Settings.DetectSecrets && SecretDetector.LooksSecret(snapshot.Text))
                {
                    Log.Info("Skipped a copy that looks like a credential");
                    return;
                }
                if (!Settings.RecordImages && snapshot.HasImage && !snapshot.HasText && !snapshot.HasFiles) return;
                var result = Ingestor.Ingest(snapshot, DateTimeOffset.Now);
                if (result is null) return;
                if (result.IsNew) Enricher.Enqueue(result.Item);
                UI.TryEnqueue(() => Ingested?.Invoke(result));
            }
            catch (Exception e)
            {
                Log.Error("Ingest", e);
            }
            finally
            {
                _ingestGate.Release();
            }
        });
    }

    /// <summary>Records a snapshot that did not come through the clipboard (a saved screenshot).</summary>
    public void AddToHistory(ClipboardSnapshot snapshot)
    {
        _ = Task.Run(async () =>
        {
            await _ingestGate.WaitAsync();
            try
            {
                var result = Ingestor.Ingest(snapshot, DateTimeOffset.Now);
                if (result is null) return;
                if (result.IsNew) Enricher.Enqueue(result.Item);
                UI.TryEnqueue(() => Ingested?.Invoke(result));
            }
            catch (Exception e)
            {
                Log.Error("Ingest", e);
            }
            finally
            {
                _ingestGate.Release();
            }
        });
    }

    public AppInfoView AppView(string? exePath)
    {
        if (string.IsNullOrEmpty(exePath)) return UnknownApp;
        if (_appViews.TryGetValue(exePath, out var view)) return view;
        var info = Repository.GetApp(exePath);
        view = info is null ? UnknownApp with { Name = Path.GetFileNameWithoutExtension(exePath) } : new AppInfoView(info.Name, info.Color, info.IconFile);
        if (info is not null) _appViews[exePath] = view;
        return view;
    }

    public string? ThumbnailPath(ClipItem item)
    {
        if (item.Blobs.HasFlag(BlobFlags.Thumb)) return Blobs.PathFor(item.ContentHash, BlobFlags.Thumb);
        if (item.Blobs.HasFlag(BlobFlags.Png)) return Blobs.PathFor(item.ContentHash, BlobFlags.Png);
        return null;
    }

    // ---------- paste / copy ----------

    public ClipboardPayload BuildPayload(IReadOnlyList<ClipItem> items)
    {
        if (items.Count == 1)
        {
            var item = items[0];
            return item.Kind switch
            {
                ClipKind.Image => new ClipboardPayload { Png = Blobs.Read(item.ContentHash, BlobFlags.Png) },
                ClipKind.File => new ClipboardPayload { Files = item.FilePaths, Text = string.Join("\r\n", item.FilePaths) },
                ClipKind.RichText => new ClipboardPayload
                {
                    Text = item.Text,
                    Rtf = item.Blobs.HasFlag(BlobFlags.Rtf) ? Blobs.ReadText(item.ContentHash, BlobFlags.Rtf) : null,
                    Html = item.Blobs.HasFlag(BlobFlags.Html) ? Blobs.ReadText(item.ContentHash, BlobFlags.Html) : null,
                },
                _ when item.IsPinned && Placeholders.HasAny(item.Text) => new ClipboardPayload
                {
                    Text = Placeholders.Expand(item.Text!, DateTimeOffset.Now, Reader.ReadText),
                },
                _ => new ClipboardPayload { Text = item.Text },
            };
        }

        // Several items: files merge into one file list, everything else into newline-joined text.
        if (items.All(i => i.Kind == ClipKind.File))
        {
            var files = items.SelectMany(i => i.FilePaths).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return new ClipboardPayload { Files = files, Text = string.Join("\r\n", files) };
        }
        var texts = items.Where(i => i.Text is not null && i.Kind != ClipKind.Image).Select(i => i.Text!);
        return new ClipboardPayload { Text = string.Join("\r\n", texts) };
    }

    /// <summary>Puts items on the clipboard and (by default) pastes them into the previously active app.</summary>
    public async Task PasteAsync(IReadOnlyList<ClipItem> items, bool plainText, bool pasteIntoApp = true)
    {
        if (items.Count == 0) return;
        var payload = await Task.Run(() => BuildPayload(items));
        var plain = plainText || Settings.AlwaysPlainText;
        var written = await Task.Run(() => Writer.Write(payload, plain));
        Panel.HideNow();
        if (!written) return;

        TouchAsync(items[0]);

        if (!pasteIntoApp || !Settings.PasteToActiveApp) return;
        var outcome = await Injector.PasteAsync();
        if (outcome != PasteOutcome.Pasted) Log.Warn($"Paste into 0x{Injector.Target:X}: {outcome}");
        switch (outcome)
        {
            case PasteOutcome.Blocked:
                Tray.ShowNotification(Loc.Get("Notify_CopiedTitle"), Loc.Get("Notify_PasteBlocked"));
                break;
            case PasteOutcome.FocusFailed:
                Tray.ShowNotification(Loc.Get("Notify_CopiedTitle"), Loc.Get("Notify_PasteFailed"));
                break;
        }
    }

    /// <summary>Moves a used item to the front of history.</summary>
    private void TouchAsync(ClipItem item)
    {
        var now = DateTimeOffset.Now;
        item.CreatedAt = now;
        Repository.Touch(item.Id, now, null, null);
        ItemChanged?.Invoke(item);
    }

    /// <summary>Announces an item update made off the UI thread (OCR, link title).</summary>
    public void NotifyItemChanged(ClipItem item) => UI.TryEnqueue(() => ItemChanged?.Invoke(item));

    // ---------- edit operations ----------

    public void Delete(IEnumerable<ClipItem> items)
    {
        foreach (var item in items)
        {
            Repository.Delete(item.Id);
            _undo.Add(item);
        }
        if (_undo.Count > 50) _undo.RemoveRange(0, _undo.Count - 50);
    }

    public ClipItem? Undo()
    {
        if (_undo.Count == 0) return null;
        var item = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        var restored = Exclusive(() =>
        {
            if (Repository.FindByHash(item.ContentHash) is not null) return false; // copied again meanwhile
            Repository.Restore(item);
            return true;
        });
        if (!restored) return null;
        ItemChanged?.Invoke(item);
        return item;
    }

    public void Rename(ClipItem item, string? title)
    {
        Repository.Rename(item.Id, title);
        item.Title = string.IsNullOrWhiteSpace(title) ? null : title.Trim();
        ItemChanged?.Invoke(item);
    }

    public void UpdateText(ClipItem item, ClipKind kind, string text)
    {
        // Same normalization as ClipIngestor, so re-copying the edited content dedupes against it.
        text = kind switch
        {
            ClipKind.Color when ClipClassifier.TryParseColor(text, out var hex) => hex,
            ClipKind.Link => text.Trim(),
            _ => ContentHasher.NormalizeText(text),
        };
        var hash = ContentHasher.ForText(kind, text);
        Exclusive(() =>
        {
            Repository.UpdateText(item.Id, kind, text, hash, text.Length);
            return true;
        });
        item.Kind = kind;
        item.Text = text;
        item.ContentHash = hash;
        item.CharCount = text.Length;
        item.Blobs &= ~(BlobFlags.Rtf | BlobFlags.Html);
        ItemChanged?.Invoke(item);
        UI.TryEnqueue(() => _ = Panel.ViewModel.ReloadAsync()); // kind/template may have changed
    }

    public void SetPinboard(IEnumerable<ClipItem> items, long? pinboardId)
    {
        foreach (var item in items)
        {
            Repository.SetPinboard(item.Id, pinboardId);
            item.PinboardId = pinboardId;
            ItemChanged?.Invoke(item);
        }
    }

    /// <summary>
    /// Saves user-written text into a pinboard (null: the "Snippets" pinboard, created on first use).
    /// Text that already exists is moved into the pinboard instead of duplicated.
    /// </summary>
    public ClipItem CreateSnippet(string text, string? title, long? pinboardId)
    {
        var kind = ClipClassifier.TryClassify(new ClipboardSnapshot { Text = text }) ?? ClipKind.Text;
        if (kind is ClipKind.Image or ClipKind.File) kind = ClipKind.Text;
        text = kind switch
        {
            ClipKind.Color when ClipClassifier.TryParseColor(text, out var hex) => hex,
            ClipKind.Link => text.Trim(),
            _ => ContentHasher.NormalizeText(text),
        };
        var board = pinboardId ?? SnippetsPinboard();
        var hash = ContentHasher.ForText(kind, text);
        var item = Exclusive(() =>
        {
            if (Repository.FindByHash(hash) is { } existing)
            {
                Repository.SetPinboard(existing.Id, board);
                if (!string.IsNullOrWhiteSpace(title)) Repository.Rename(existing.Id, title);
                return Repository.Get(existing.Id)!;
            }
            var created = new ClipItem
            {
                Kind = kind,
                Title = string.IsNullOrWhiteSpace(title) ? null : title.Trim(),
                Text = text,
                ContentHash = hash,
                SourceAppName = "ClipNest",
                CreatedAt = DateTimeOffset.Now,
                PinboardId = board,
                CharCount = text.Length,
            };
            Repository.Insert(created);
            return created;
        });
        Panel.ViewModel.ReloadTabs();
        ItemChanged?.Invoke(item);
        return item;
    }

    /// <summary>The pinboard that "New text" on the history tab writes to.</summary>
    private long SnippetsPinboard()
    {
        var name = Loc.Get("Snippets_Pinboard");
        return Repository.GetPinboards().FirstOrDefault(p => p.Name == name)?.Id
            ?? Repository.AddPinboard(name, colorIndex: 2);
    }

    /// <summary>Pins items to the top of every list, or unpins them.</summary>
    public void SetTop(IEnumerable<ClipItem> items, bool top)
    {
        var now = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        foreach (var item in items.Reverse()) // the first selected ends up first
        {
            item.TopAt = top ? now++ : 0;
            Repository.SetTop(item.Id, item.TopAt);
            ItemChanged?.Invoke(item);
        }
    }

    /// <summary>Deletes all unpinned items. Blocks while a capture is in progress; call off the UI thread.</summary>
    public void ClearHistory()
    {
        Exclusive(() =>
        {
            DeleteBlobs(Repository.ClearHistory());
            return true;
        });
        UI.TryEnqueue(_undo.Clear);
    }

    /// <summary>Deletes a pinboard with its items. Call off the UI thread.</summary>
    public void DeletePinboard(long id) => Exclusive(() =>
    {
        DeleteBlobs(Repository.DeletePinboard(id));
        return true;
    });

    /// <summary>Runs <paramref name="body"/> while no capture is in progress (captures write blobs before rows).</summary>
    private T Exclusive<T>(Func<T> body)
    {
        _ingestGate.Wait();
        try
        {
            return body();
        }
        finally
        {
            _ingestGate.Release();
        }
    }

    /// <summary>Blob files are shared by content hash: only delete those no remaining item uses.</summary>
    private void DeleteBlobs(IEnumerable<string> hashes)
    {
        foreach (var hash in hashes)
        {
            if (!Repository.IsHashReferenced(hash)) Blobs.DeleteAll(hash);
        }
    }

    // ---------- pause ----------

    public void Pause(TimeSpan? duration)
    {
        Monitor.Paused = true;
        PausedUntil = duration is { } d ? DateTimeOffset.Now + d : null;
        _resumeTimer?.Stop();
        if (duration is { } span)
        {
            _resumeTimer = UI.CreateTimer();
            _resumeTimer.Interval = span;
            _resumeTimer.IsRepeating = false;
            _resumeTimer.Tick += (_, _) => Resume();
            _resumeTimer.Start();
        }
        Tray.SetTooltip(TrayTooltip());
        PauseChanged?.Invoke();
    }

    public void Resume()
    {
        _resumeTimer?.Stop();
        Monitor.Paused = false;
        PausedUntil = null;
        Tray.SetTooltip(TrayTooltip());
        PauseChanged?.Invoke();
    }

    private string TrayTooltip() =>
        IsPaused ? Loc.Get("Tray_TooltipPaused") : Loc.Format("Tray_Tooltip", Settings.PanelHotkey);

    // ---------- maintenance ----------

    private void RunMaintenance(bool sweepOrphans)
    {
        try
        {
            Exclusive(() =>
            {
                RunMaintenanceCore(sweepOrphans);
                return true;
            });
        }
        catch (Exception e)
        {
            Log.Error("Maintenance", e);
        }
    }

    private void RunMaintenanceCore(bool sweepOrphans)
    {
        var removed = new List<string>();
        if (RetentionPolicy.Cutoff(Settings.Retention, DateTimeOffset.Now) is { } cutoff)
            removed.AddRange(Repository.PurgeOlderThan(cutoff));
        removed.AddRange(Repository.EnforceCap(RetentionPolicy.HardCap));
        DeleteBlobs(removed);
        if (removed.Count > 0) Log.Info($"Retention removed {removed.Count} items");

        if (sweepOrphans)
        {
            var swept = Blobs.SweepOrphans(Repository.IsHashReferenced);
            if (swept > 0) Log.Info($"Removed {swept} orphaned blob files");
        }
    }

    /// <summary>Applies a new retention period immediately (after the UI confirmed shrinking).</summary>
    public Task ApplyRetentionAsync() => Task.Run(() => RunMaintenance(sweepOrphans: false));

    // ---------- windows ----------

    public void ShowPanel() => Panel.ShowPanel();

    public void TogglePanel()
    {
        if (Panel.IsShown) Panel.HidePanel();
        else Panel.ShowPanel();
    }

    public void OpenSettings()
    {
        Panel.HideNow();
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(this);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        }
        _settingsWindow.Activate();
    }

    /// <summary>Opens Settings on one page (the tag of its navigation item, e.g. "Ai").</summary>
    public void OpenSettingsPage(string tag)
    {
        OpenSettings();
        _settingsWindow?.ShowPage(tag);
    }

    internal SettingsWindow? SettingsWindowForTests => _settingsWindow;

    /// <summary>The sponsor section of the website (WeChat Pay / Alipay / GitHub Sponsors). Voluntary; unlocks nothing.</summary>
    public const string SponsorUrl = "https://tsix2019.github.io/ClipNest/#sponsor";

    public static void OpenSponsorPage() =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SponsorUrl) { UseShellExecute = true });

    public void OpenDataFolder() =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{DataDirectory}\"") { UseShellExecute = true });

    private IReadOnlyList<TrayMenuItem> BuildTrayMenu()
    {
        TrayMenuItem pause = IsPaused
            ? new TrayMenuItem(Loc.Get("Tray_Resume"), Resume)
            : new TrayMenuItem(Loc.Get("Tray_Pause"), Children:
            [
                new TrayMenuItem(Loc.Get("Tray_Pause15"), () => Pause(TimeSpan.FromMinutes(15))),
                new TrayMenuItem(Loc.Get("Tray_Pause60"), () => Pause(TimeSpan.FromHours(1))),
                new TrayMenuItem(Loc.Get("Tray_PauseIndef"), () => Pause(null)),
            ]);

        return
        [
            new TrayMenuItem(Loc.Format("Tray_Open", Settings.PanelHotkey), ShowPanel),
            new TrayMenuItem(Loc.Get("Tray_Launcher"), ToggleLauncher),
            new TrayMenuItem(Loc.Format("Tray_Screenshot", Settings.CaptureHotkey), () => StartCapture(TimeSpan.FromMilliseconds(250))),
            new TrayMenuItem(Loc.Get("Tray_DelayedScreenshot"), Children:
            [
                new TrayMenuItem(Loc.Format("Tray_DelaySeconds", 3), () => Capture.StartDelayed(3)),
                new TrayMenuItem(Loc.Format("Tray_DelaySeconds", 5), () => Capture.StartDelayed(5)),
                new TrayMenuItem(Loc.Format("Tray_DelaySeconds", 10), () => Capture.StartDelayed(10)),
            ]),
            new TrayMenuItem(Loc.Get("Tray_Pins"), Children:
            [
                new TrayMenuItem(Loc.Format("Tray_PinClipboard", Settings.PinHotkey), Pins.PinClipboard),
                new TrayMenuItem(Loc.Get("Tray_RestorePin"), Pins.RestoreLast, Enabled: Pins.CanRestore),
                new TrayMenuItem(Loc.Get("Tray_ClickThroughOff"), Pins.ToggleClickThrough, Enabled: Pins.AnyClickThrough),
                new TrayMenuItem(Loc.Get("Tray_CloseAllPins"), Pins.CloseAll, Enabled: Pins.Count > 0),
            ]),
            TrayMenuItem.Separator,
            pause,
            new TrayMenuItem(Loc.Get("Tray_IgnoreNext"), IgnoreNextCopy, Checked: _ignoreNext),
            new TrayMenuItem(Loc.Get("Tray_Settings"), OpenSettings),
            new TrayMenuItem(Loc.Get("Tray_Sponsor"), OpenSponsorPage),
            TrayMenuItem.Separator,
            new TrayMenuItem(Loc.Get("Tray_Quit"), Quit),
        ];
    }

    // ---------- extras ----------

    private volatile bool _ignoreNext;

    /// <summary>The next copy is not recorded (e.g. before copying a password by hand).</summary>
    public void IgnoreNextCopy() => _ignoreNext = !_ignoreNext;

    /// <summary>The next clipboard change is ours and stays out of the history.</summary>
    internal void SkipNextCopy() => _ignoreNext = true;

    /// <summary>Hides the panel (so it is not in the picture) and starts a screenshot.</summary>
    public void StartCapture() => StartCapture(TimeSpan.Zero);

    /// <param name="delay">Wait first (a closing menu must leave the screen before the grab).</param>
    public void StartCapture(TimeSpan delay)
    {
        if (Panel.IsShown)
        {
            Panel.HideNow();
            delay = TimeSpan.FromMilliseconds(Math.Max(180, delay.TotalMilliseconds));
        }
        if (delay > TimeSpan.Zero)
        {
            var timer = UI.CreateTimer();
            timer.Interval = delay;
            timer.IsRepeating = false;
            timer.Tick += (t, _) =>
            {
                t.Stop();
                Capture.Start();
            };
            timer.Start();
            _captureDelay = timer;
            return;
        }
        Capture.Start();
    }

    private DispatcherQueueTimer? _captureDelay;
    private DispatcherQueueTimer? _trimAfterCapture;

    /// <summary>Gives memory back a few seconds after a screenshot or the last pin closes.</summary>
    internal void ScheduleTrim()
    {
        _trimAfterCapture ??= UI.CreateTimer();
        var timer = _trimAfterCapture;
        timer.Stop();
        timer.Interval = TimeSpan.FromSeconds(3);
        timer.IsRepeating = false;
        timer.Tick -= OnTrimAfterCapture;
        timer.Tick += OnTrimAfterCapture;
        timer.Start();
    }

    private void OnTrimAfterCapture(DispatcherQueueTimer sender, object args)
    {
        if (Capture.IsOpen || Panel.IsShown || Pins.Count > 0) return;
        MemoryTrimmer.Trim();
    }

    /// <summary>Registers a hotkey that may be left empty.</summary>
    private void RegisterOptional(int id, string text, List<string> failed)
    {
        if (!HotkeyGesture.TryParse(text, out var gesture))
        {
            Hotkeys.Unregister(id);
            return;
        }
        if (!Hotkeys.Register(id, gesture)) failed.Add(text);
    }

    /// <summary>Pastes arbitrary text (a "Paste as…" result) into the previously active app.</summary>
    public async Task PasteTextAsync(string text)
    {
        var written = await Task.Run(() => Writer.Write(new ClipboardPayload { Text = text }, plainText: true));
        Panel.HideNow();
        if (!written || !Settings.PasteToActiveApp) return;
        var outcome = await Injector.PasteAsync();
        if (outcome == PasteOutcome.Blocked) Tray.ShowNotification(Loc.Get("Notify_CopiedTitle"), Loc.Get("Notify_PasteBlocked"));
        else if (outcome == PasteOutcome.FocusFailed) Tray.ShowNotification(Loc.Get("Notify_CopiedTitle"), Loc.Get("Notify_PasteFailed"));
    }

    public Task ExportBackupAsync(string zipPath) =>
        Task.Run(() => Exclusive(() =>
        {
            BackupService.Export(Repository, DataDirectory, zipPath);
            return true;
        }));

    /// <summary>Stages a backup and restarts ClipNest to apply it (throws InvalidDataException for foreign files).</summary>
    public async Task ImportBackupAndRestartAsync(string zipPath)
    {
        await Task.Run(() => BackupService.StageImport(zipPath, DataDirectory));
        Restart();
    }

    public void Restart()
    {
        if (AppEnvironment.IsPackaged)
        {
            // A packaged exe can't simply be started by path; let the app model start the new instance.
            var args = $"--restart-after {Environment.ProcessId}";
            Dispose();
            var reason = Microsoft.Windows.AppLifecycle.AppInstance.Restart(args); // returns only on failure
            Log.Warn($"Restart failed: {reason}");
            Application.Current.Exit();
            return;
        }
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ExePath, $"--restart-after {Environment.ProcessId}") { UseShellExecute = false });
        Quit();
    }

    public void Quit()
    {
        Dispose();
        Application.Current.Exit();
    }

    public void Dispose()
    {
        _doubleCtrl?.Dispose();
        _launcherWindow?.Close();
        _indexTimer?.Stop();
        FileIndex?.Dispose();
        Launcher?.Dispose();
        DialogJump?.Dispose();
        Shell?.Dispose();
        Stack?.Dispose();
        Scroll?.Cancel();
        Recorder?.Cancel();
        Ai?.Dispose();
        _winV?.Dispose();
        Enricher?.Dispose();
        Injector?.Dispose();
        // Let an in-flight capture or maintenance pass finish before closing the database.
        var idle = _ingestGate.Wait(TimeSpan.FromSeconds(2));
        _maintenanceTimer?.Stop();
        _resumeTimer?.Stop();
        Tray?.Dispose();
        Hotkeys?.Dispose();
        Monitor?.Dispose();
        Messages?.Dispose();
        NativeIcon.Destroy(_trayIcon);
        Repository?.Dispose();
        FileStore?.Dispose();
        if (idle) _ingestGate.Release();
    }
}
