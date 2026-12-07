using System.Diagnostics;
using ClipNest.Core;
using ClipNest.Core.Capture;
using ClipNest.Platform;
using ClipNest.Platform.Capture;
using Microsoft.UI.Dispatching;

namespace ClipNest.App.Capture;

/// <summary>
/// Records a screen region to an animated GIF (10 fps, up to 60 s). Enter or Stop saves it to the screenshot folder,
/// puts the file on the clipboard (so it lands in the history) and shows a notification; Esc or Cancel drops it.
/// </summary>
internal sealed class GifRecorder(AppHost host)
{
    public const int StopHotkeyId = 22;
    public const int CancelHotkeyId = 23;
    private const int FrameMs = 100;
    private const int MaxSeconds = 60;
    private const int MaxSide = 960; // bigger regions are scaled down: GIFs grow fast
    private const uint Red = 0xFFFF3B30;

    private DispatcherQueueTimer? _timer;
    private readonly List<SimpleWindow> _frame = [];
    private SimpleWindow? _bar;
    private RectI _rect;
    private (int Width, int Height) _size;
    private GifWriter? _writer;
    private Task _encoding = Task.CompletedTask;
    private readonly Stopwatch _clock = new();
    private RectI _stopButton;
    private RectI _cancelButton;

    public bool IsRecording => _writer is not null;

    public async void Start(RectI screenRect)
    {
        if (IsRecording || screenRect.Width < 16 || screenRect.Height < 16) return;
        _rect = screenRect;
        var scale = Math.Min(1.0, (double)MaxSide / Math.Max(screenRect.Width, screenRect.Height));
        _size = (Math.Max(1, (int)(screenRect.Width * scale)), Math.Max(1, (int)(screenRect.Height * scale)));
        try
        {
            _writer = await GifWriter.CreateAsync(_size.Width, _size.Height);
        }
        catch (Exception e)
        {
            Log.Error("GIF recorder", e);
            return;
        }
        _encoding = Task.CompletedTask;
        ShowUi();
        host.Hotkeys.RegisterKey(StopHotkeyId, 0x0D);   // Enter
        host.Hotkeys.RegisterKey(CancelHotkeyId, 0x1B); // Esc
        _clock.Restart();
        _timer = host.UI.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(FrameMs);
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Log.Info($"GIF recording started: {screenRect} → {_size.Width}×{_size.Height}");
    }

    private void Tick()
    {
        var writer = _writer;
        if (writer is null) return;
        if (_clock.Elapsed.TotalSeconds >= MaxSeconds)
        {
            Stop();
            return;
        }
        var pixels = ScrollInput.GrabRegion(_rect, withCursor: true);
        if (pixels is not null)
        {
            var (w, h) = _size;
            var frame = w == _rect.Width && h == _rect.Height ? pixels : ImageOps.Resize(pixels, _rect.Width, _rect.Height, w, h);
            // Frames are encoded one after another in the background.
            _encoding = _encoding.ContinueWith(_ => writer.AddAsync(frame, FrameMs / 10), TaskScheduler.Default).Unwrap();
        }
        _bar?.Invalidate();
    }

    private void ShowUi()
    {
        const int t = 2;
        RectI[] edges =
        [
            new(_rect.X - t, _rect.Y - t, _rect.Width + 2 * t, t),
            new(_rect.X - t, _rect.Bottom, _rect.Width + 2 * t, t),
            new(_rect.X - t, _rect.Y, t, _rect.Height),
            new(_rect.Right, _rect.Y, t, _rect.Height),
        ];
        foreach (var e in edges)
        {
            var w = new SimpleWindow(e, (p, width, height) => p.FillRect(0, 0, width, height, Red), clickThrough: true);
            w.Show();
            _frame.Add(w);
        }
        var monitor = Monitors.At(Monitors.All(), _rect.Center);
        var s = monitor.Scale;
        int barW = (int)(340 * s), barH = (int)(40 * s), pad = (int)(6 * s), button = (int)(64 * s);
        var x = Math.Clamp(_rect.X + (_rect.Width - barW) / 2, monitor.WorkArea.X, monitor.WorkArea.Right - barW);
        var y = _rect.Bottom + t + (int)(8 * s);
        if (y + barH > monitor.WorkArea.Bottom) y = _rect.Y - t - (int)(8 * s) - barH;
        if (y < monitor.WorkArea.Y) y = monitor.WorkArea.Y + (int)(8 * s);
        _cancelButton = new RectI(barW - pad - button, pad, button, barH - 2 * pad);
        _stopButton = new RectI(_cancelButton.X - pad - button, pad, button, barH - 2 * pad);
        _bar = new SimpleWindow(new RectI(x, y, barW, barH), PaintBar, clickThrough: false);
        _bar.Clicked += p =>
        {
            if (_stopButton.Contains(p)) Stop();
            else if (_cancelButton.Contains(p)) Cancel();
        };
        _bar.Show();
    }

    private void PaintBar(Painter p, int w, int h)
    {
        var s = h / 40.0;
        int S(double v) => (int)Math.Round(v * s);
        p.FillRect(0, 0, w, h, 0xFF202124);
        p.Rect(0.5f, 0.5f, w - 1, h - 1, 0x40FFFFFF, 1);
        var blink = (_clock.ElapsedMilliseconds / 500) % 2 == 0;
        p.FillEllipse(S(12), (h - S(10)) / 2f, S(10), S(10), blink ? Red : 0x80FF3B30);
        var elapsed = _clock.Elapsed;
        p.Text(Loc.Format("Record_Status", $"{(int)elapsed.TotalMinutes:00}:{elapsed.Seconds:00}"), S(30), (h - S(16)) / 2f, S(12), 0xFFEDEDED);
        p.RoundRect(_stopButton.X, _stopButton.Y, _stopButton.Width, _stopButton.Height, S(5), Red);
        p.TextCentered(Loc.Get("Record_Stop"), new RectF(_stopButton.X, _stopButton.Y, _stopButton.Width, _stopButton.Height), S(12), 0xFFFFFFFF);
        p.RoundRect(_cancelButton.X, _cancelButton.Y, _cancelButton.Width, _cancelButton.Height, S(5), 0x33FFFFFF);
        p.TextCentered(Loc.Get("Scroll_Cancel"), new RectF(_cancelButton.X, _cancelButton.Y, _cancelButton.Width, _cancelButton.Height), S(12), 0xFFEDEDED);
    }

    public void OnHotkey(int id)
    {
        if (id == StopHotkeyId) Stop();
        else if (id == CancelHotkeyId) Cancel();
    }

    /// <summary>Finishes the GIF and delivers it.</summary>
    public void Stop() => _ = StopAsync();

    internal async Task<string?> StopAsync()
    {
        var writer = _writer;
        if (writer is null) return null;
        TearDown();
        try
        {
            await _encoding;
            var bytes = await Task.Run(writer.FinishAsync);
            writer.Dispose();
            if (bytes.Length == 0) return null;
            var folder = host.Capture.Folder;
            Directory.CreateDirectory(folder);
            var path = CaptureService.NextPath(folder, ".gif");
            await File.WriteAllBytesAsync(path, bytes);
            Log.Info($"GIF saved: {path} ({writer.Frames} frames, {bytes.Length / 1024} KB)");
            host.Writer.Write(new ClipboardPayload { Files = [path] }, plainText: false);
            if (host.Settings.ScreenshotsToHistory)
                host.AddToHistory(new ClipboardSnapshot { Files = [path], SourceAppPath = host.ExePath });
            host.Tray.ShowNotification(Loc.Get("Record_Saved"), path);
            return path;
        }
        catch (Exception e)
        {
            Log.Error("GIF recorder: save", e);
            host.Tray.ShowNotification(Loc.Get("Capture_SaveFailed"), e.Message);
            return null;
        }
    }

    public void Cancel()
    {
        var writer = _writer;
        if (writer is null) return;
        TearDown();
        _ = _encoding.ContinueWith(_ => writer.Dispose(), TaskScheduler.Default);
        Log.Info("GIF recording cancelled");
    }

    private void TearDown()
    {
        _timer?.Stop();
        _timer = null;
        _writer = null;
        _clock.Stop();
        host.Hotkeys.Unregister(StopHotkeyId);
        host.Hotkeys.Unregister(CancelHotkeyId);
        foreach (var w in _frame) w.Dispose();
        _frame.Clear();
        _bar?.Dispose();
        _bar = null;
        host.ScheduleTrim();
    }
}
