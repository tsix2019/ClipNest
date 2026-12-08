using System.Diagnostics;
using ClipNest.Core;
using ClipNest.Core.Capture;
using ClipNest.Platform;
using ClipNest.Platform.Capture;

namespace ClipNest.App.Capture;

/// <summary>Starts screenshots and delivers them: clipboard, files, history.</summary>
internal sealed class CaptureService(AppHost host) : ICaptureOutput
{
    private readonly RegionHistory _history = new(20);
    private CaptureSession? _session;

    public bool IsOpen => _session is not null;

    internal CaptureSession? SessionForTests => _session;

    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "ClipNest");

    public string Folder => string.IsNullOrWhiteSpace(host.Settings.ScreenshotFolder) ? DefaultFolder : host.Settings.ScreenshotFolder;

    private bool Jpeg => string.Equals(host.Settings.ScreenshotFormat, "jpg", StringComparison.OrdinalIgnoreCase);

    public const int CancelDelayHotkeyId = 24;
    private SimpleWindow? _countdown;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _countdownTimer;
    private int _secondsLeft;

    /// <summary>
    /// Screenshot after <paramref name="seconds"/> (to open a menu or hover something first). A countdown shows in the
    /// middle of the screen; Esc cancels.
    /// </summary>
    public void StartDelayed(int seconds)
    {
        if (_session is not null || _countdown is not null) return;
        _secondsLeft = Math.Clamp(seconds, 1, 60);
        var monitor = Monitors.At(Monitors.All(), OverlayWindow.CursorPosition());
        var side = (int)(112 * monitor.Scale);
        var area = monitor.WorkArea;
        _countdown = new SimpleWindow(new RectI(area.X + (area.Width - side) / 2, area.Y + (area.Height - side) / 2, side, side), PaintCountdown, clickThrough: true);
        _countdown.Show();
        host.Hotkeys.RegisterKey(CancelDelayHotkeyId, 0x1B); // Esc
        _countdownTimer = host.UI.CreateTimer();
        _countdownTimer.Interval = TimeSpan.FromSeconds(1);
        _countdownTimer.Tick += (_, _) =>
        {
            _secondsLeft--;
            if (_secondsLeft > 0)
            {
                _countdown?.Invalidate();
                return;
            }
            EndCountdown();
            // Let the countdown leave the screen before the grab.
            var go = host.UI.CreateTimer();
            go.Interval = TimeSpan.FromMilliseconds(150);
            go.IsRepeating = false;
            go.Tick += (t, _) =>
            {
                t.Stop();
                Start();
            };
            go.Start();
            _countdownTimer = go;
        };
        _countdownTimer.Start();
    }

    public void CancelDelay()
    {
        if (_countdown is null) return;
        EndCountdown();
        Log.Info("Delayed screenshot cancelled");
    }

    private void EndCountdown()
    {
        _countdownTimer?.Stop();
        host.Hotkeys.Unregister(CancelDelayHotkeyId);
        _countdown?.Dispose();
        _countdown = null;
    }

    private void PaintCountdown(Painter p, int w, int h)
    {
        p.FillRect(0, 0, w, h, 0xFF2B2B2E);
        var ring = Math.Max(2, w / 36);
        p.Rect(ring / 2f, ring / 2f, w - ring, h - ring, CaptureTheme.AccentColor, ring);
        p.TextCentered(_secondsLeft.ToString(System.Globalization.CultureInfo.InvariantCulture), new RectF(0, 0, w, h * 0.92f), h / 2, 0xFFFFFFFF, bold: true,
            family: Painter.FallbackFamily);
    }

    /// <summary>Freezes the screen and opens the capture overlay.</summary>
    public void Start()
    {
        if (_session is not null) return;
        var watch = Stopwatch.StartNew();
        var frame = ScreenGrabber.Grab(host.Settings.CaptureCursor);
        if (frame is null)
        {
            Log.Warn("Capture: the screen could not be read (secure desktop?)");
            return;
        }
        var grabMs = watch.ElapsedMilliseconds;
        WindowDetector? windows = null;
        try
        {
            windows = WindowDetector.Snapshot(0);
        }
        catch (Exception e)
        {
            Log.Error("Capture: window detection", e);
        }
        Open(frame, windows, Monitors.All(), show: true);
        Log.Info($"Capture opened in {watch.ElapsedMilliseconds} ms (grab {grabMs} ms, {frame.Width}×{frame.Height})");
    }

    /// <summary>Opens a session on a given frame without a window (smoke test).</summary>
    internal CaptureSession OpenForTests(Frame frame, int dpi = 96) =>
        Open(frame, null, [new MonitorInfo(frame.Bounds, frame.Bounds, dpi)], show: false);

    private CaptureSession Open(Frame frame, WindowDetector? windows, IReadOnlyList<MonitorInfo> monitors, bool show)
    {
        var options = new CaptureOptions
        {
            ShowMagnifier = host.Settings.ShowMagnifier,
            Theme = ThemeManager.IsDark ? CaptureTheme.Dark : CaptureTheme.Light,
            WatermarkText = host.Settings.WatermarkMode is "always" or "optional" ? host.Settings.WatermarkText : null,
            WatermarkTiled = host.Settings.WatermarkTiled,
            WatermarkOn = host.Settings.WatermarkMode == "always",
            PinEnabled = true,
            AiEnabled = host.Ai.IsConfigured,
            TranslateEnabled = host.Ai.IsTranslationConfigured,
            Recognize = host.Pins.RecognizeAsync,
            LooksSecret = SecretDetector.LooksSecret,
            Text = Loc.Get,
        };
        _session = new CaptureSession(frame, windows, monitors, this, options, _history);
        if (show) _session.Show();
        return _session;
    }

    // ---------- ICaptureOutput ----------

    public bool Deliver(CaptureAction action, CaptureImage image, OverlayWindow? owner)
    {
        switch (action)
        {
            case CaptureAction.Copy:
                _ = CopyAsync(image);
                return true;
            case CaptureAction.QuickSave:
                _ = QuickSaveAsync(image);
                return true;
            case CaptureAction.Save:
                return SaveAs(image, owner?.Handle ?? 0, owner is null ? null : owner.ShowError);
            case CaptureAction.Pin:
                host.Pins.PinCapture(image);
                return true;
            case CaptureAction.Ask:
                host.Ai.Ask(new PinImage(image.Bgra, image.Width, image.Height));
                return true;
            case CaptureAction.Record:
                host.Recorder.Start(image.ScreenRect);
                return true;
            case CaptureAction.Scroll:
                host.Scroll.Start(image.ScreenRect);
                return true;
            case CaptureAction.Translate:
                _ = host.Ai.TranslateAsync(new PinImage(image.Bgra, image.Width, image.Height), new PointI(image.ScreenRect.X, image.ScreenRect.Y), null);
                return true;
            default:
                return true;
        }
    }

    public void CopyText(string text) => host.Writer.Write(new ClipboardPayload { Text = text }, plainText: true);

    public void Closed()
    {
        _session = null;
        host.ScheduleTrim(); // the frame buffers are large
    }

    // ---------- outputs ----------

    private async Task CopyAsync(CaptureImage image)
    {
        try
        {
            var png = await Task.Run(() => host.Images.EncodePng(image.Bgra, image.Width, image.Height));
            if (!host.Writer.Write(new ClipboardPayload { Png = png }, plainText: false))
                Log.Warn("Capture: could not write to the clipboard");
            // ClipNest's own clipboard writes are not recorded by the monitor: add the screenshot here.
            AddToHistory(png, image.Width, image.Height);
        }
        catch (Exception e)
        {
            Log.Error("Capture: copy", e);
        }
    }

    private async Task QuickSaveAsync(CaptureImage image)
    {
        try
        {
            var path = NextPath(Folder, Jpeg ? ".jpg" : ".png");
            var png = await Task.Run(() => Write(image, path));
            AddToHistory(image, png);
            host.Tray.ShowNotification(Loc.Get("Capture_SavedTitle"), path);
        }
        catch (Exception e)
        {
            Log.Error("Capture: quick save", e);
            host.Tray.ShowNotification(Loc.Get("Capture_SaveFailed"), e.Message);
        }
    }

    /// <summary>Save As dialog owned by <paramref name="owner"/>; false when cancelled or failed.</summary>
    /// <param name="showError">Shows a failure (null: a tray notification).</param>
    public bool SaveAs(CaptureImage image, nint owner, Action<string>? showError)
    {
        var folder = Folder;
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            folder = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        }
        var filterIndex = Jpeg ? 2 : 1;
        var path = FileDialogs.SaveFile(owner, folder, FileName(Jpeg ? ".jpg" : ".png"),
            [("PNG", "*.png"), ("JPEG", "*.jpg")], Jpeg ? "jpg" : "png", ref filterIndex);
        if (path is null) return false;
        try
        {
            if (Path.GetExtension(path).Length == 0) path += filterIndex == 2 ? ".jpg" : ".png";
            var png = Write(image, path);
            AddToHistory(image, png);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("Capture: save", e);
            var message = Loc.Format("Capture_SaveFailedDetail", e.Message);
            if (showError is not null) showError(message);
            else host.Tray.ShowNotification(Loc.Get("Capture_SaveFailed"), message);
            return false;
        }
    }

    /// <summary>Writes the file and returns PNG bytes for the history.</summary>
    private byte[] Write(CaptureImage image, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var png = host.Images.EncodePng(image.Bgra, image.Width, image.Height);
        var isJpeg = Path.GetExtension(path) is { } ext && (ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) || ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase));
        File.WriteAllBytes(path, isJpeg ? host.Images.EncodeJpeg(image.Bgra, image.Width, image.Height) : png);
        Log.Info($"Capture saved: {path}");
        return png;
    }

    private void AddToHistory(CaptureImage image, byte[] png) => AddToHistory(png, image.Width, image.Height);

    /// <summary>Records a screenshot in the history (unless turned off in settings).</summary>
    public void AddToHistory(byte[] png, int width, int height)
    {
        if (!host.Settings.ScreenshotsToHistory || !host.Settings.RecordImages) return;
        host.AddToHistory(new ClipboardSnapshot { Png = png, ImageWidth = width, ImageHeight = height, SourceAppPath = host.ExePath });
    }

    private static string FileName(string extension) => $"ClipNest_{DateTime.Now:yyyyMMdd_HHmmss}{extension}";

    internal static string NextPath(string folder, string extension)
    {
        var name = Path.GetFileNameWithoutExtension(FileName(extension));
        var path = Path.Combine(folder, name + extension);
        for (var i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{name}_{i}{extension}");
        return path;
    }
}
