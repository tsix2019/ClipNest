using ClipNest.Core.Capture;
using ClipNest.Platform;
using ClipNest.Platform.Capture;
using Microsoft.UI.Dispatching;

namespace ClipNest.App.Capture;

/// <summary>
/// Scrolling screenshot of a region: turns the mouse wheel over it, grabs it after each step and stitches the frames.
/// Ends by itself when nothing moves any more (or at the maximum height), or with Enter / Done; Esc / Cancel drops it.
/// The user may also scroll by hand meanwhile. The result is copied, added to the history and pinned.
/// </summary>
internal sealed class ScrollCaptureService(AppHost host)
{
    public const int DoneHotkeyId = 20;
    public const int CancelHotkeyId = 21;
    private const int StepMs = 450;
    private const int WheelNotches = -3;
    private const int UnchangedToFinish = 3;
    private const uint Accent = CaptureTheme.AccentColor;

    private ScrollStitcher? _stitcher;
    private RectI _rect;
    private DispatcherQueueTimer? _timer;
    private readonly List<SimpleWindow> _frame = [];
    private SimpleWindow? _bar;
    private int _unchanged;
    private PointI _cursorBefore;
    private RectI _doneButton;
    private RectI _cancelButton;

    public bool IsRunning => _stitcher is not null;

    public void Start(RectI screenRect)
    {
        if (IsRunning || screenRect.Width < 20 || screenRect.Height < 40) return;
        _rect = screenRect;
        _stitcher = new ScrollStitcher(screenRect.Width, screenRect.Height);
        _unchanged = 0;
        _cursorBefore = OverlayWindow.CursorPosition();
        ShowUi();
        host.Hotkeys.RegisterKey(DoneHotkeyId, 0x0D);   // Enter
        host.Hotkeys.RegisterKey(CancelHotkeyId, 0x1B); // Esc

        _timer = host.UI.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(StepMs);
        _timer.Tick += (_, _) => Step();
        _timer.Start(); // the first tick grabs the starting frame (the overlay has gone by then)
        Log.Info($"Scroll capture started: {screenRect}");
    }

    private void Step()
    {
        if (_stitcher is null) return;
        var frame = ScrollInput.GrabRegion(_rect);
        if (frame is null)
        {
            Cancel();
            return;
        }
        var first = _stitcher.Frames == 0;
        var moved = _stitcher.Add(frame);
        _unchanged = moved || first ? 0 : _unchanged + 1;
        _bar?.Invalidate();
        if (_stitcher.IsFull || _unchanged >= UnchangedToFinish)
        {
            Finish();
            return;
        }
        ScrollInput.Wheel(_rect.Center, WheelNotches);
    }

    private void ShowUi()
    {
        const int t = 2; // frame thickness, outside the region so it is never captured
        RectI[] edges =
        [
            new(_rect.X - t, _rect.Y - t, _rect.Width + 2 * t, t),
            new(_rect.X - t, _rect.Bottom, _rect.Width + 2 * t, t),
            new(_rect.X - t, _rect.Y, t, _rect.Height),
            new(_rect.Right, _rect.Y, t, _rect.Height),
        ];
        foreach (var e in edges)
        {
            var w = new SimpleWindow(e, (p, width, height) => p.FillRect(0, 0, width, height, Accent), clickThrough: true);
            w.Show();
            _frame.Add(w);
        }

        var monitor = Monitors.At(Monitors.All(), _rect.Center);
        var s = monitor.Scale;
        int barW = (int)(380 * s), barH = (int)(40 * s);
        var x = Math.Clamp(_rect.X + (_rect.Width - barW) / 2, monitor.WorkArea.X, monitor.WorkArea.Right - barW);
        var y = _rect.Bottom + t + (int)(8 * s);
        if (y + barH > monitor.WorkArea.Bottom) y = _rect.Y - t - (int)(8 * s) - barH;
        if (y < monitor.WorkArea.Y) y = _rect.Bottom - barH - (int)(8 * s); // inside, at the bottom
        int button = (int)(64 * s), pad = (int)(6 * s);
        _cancelButton = new RectI(barW - pad - button, pad, button, barH - 2 * pad);
        _doneButton = new RectI(_cancelButton.X - pad - button, pad, button, barH - 2 * pad);
        _bar = new SimpleWindow(new RectI(x, y, barW, barH), PaintBar, clickThrough: false);
        _bar.Clicked += p =>
        {
            if (_doneButton.Contains(p)) Finish();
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
        var text = Loc.Format("Scroll_Status", _stitcher?.Height ?? 0);
        p.Text(text, S(12), (h - S(16)) / 2f, S(12), 0xFFEDEDED);
        p.RoundRect(_doneButton.X, _doneButton.Y, _doneButton.Width, _doneButton.Height, S(5), Accent);
        p.TextCentered(Loc.Get("Scroll_Done"), new RectF(_doneButton.X, _doneButton.Y, _doneButton.Width, _doneButton.Height), S(12), 0xFFFFFFFF);
        p.RoundRect(_cancelButton.X, _cancelButton.Y, _cancelButton.Width, _cancelButton.Height, S(5), 0x33FFFFFF);
        p.TextCentered(Loc.Get("Scroll_Cancel"), new RectF(_cancelButton.X, _cancelButton.Y, _cancelButton.Width, _cancelButton.Height), S(12), 0xFFEDEDED);
    }

    public void OnHotkey(int id)
    {
        if (id == DoneHotkeyId) Finish();
        else if (id == CancelHotkeyId) Cancel();
    }

    /// <summary>Stitches what was captured so far and delivers it.</summary>
    public void Finish()
    {
        var stitcher = _stitcher;
        if (stitcher is null) return;
        Stop();
        if (stitcher.Frames == 0) return;
        var (bgra, width, height) = stitcher.Result();
        Log.Info($"Scroll capture: {stitcher.Frames} frames, {width}×{height}");
        var image = new PinImage(bgra, width, height);
        _ = DeliverAsync(image);
    }

    private async Task DeliverAsync(PinImage image)
    {
        try
        {
            var png = await Task.Run(() => host.Images.EncodePng(image.Bgra, image.Width, image.Height));
            host.Writer.Write(new ClipboardPayload { Png = png }, plainText: false);
            host.Capture.AddToHistory(png, image.Width, image.Height);
        }
        catch (Exception e)
        {
            Log.Error("Scroll capture: copy", e);
        }
        // Show it: a pin scaled to fit the screen (Ctrl+S on the pin saves the full image).
        var monitor = Monitors.At(Monitors.All(), _rect.Center).WorkArea;
        var pin = host.Pins.Pin(image, new PointI(_rect.X, monitor.Y + 8));
        var fit = Math.Min(1.0, (monitor.Height - 16) / (double)image.Height);
        if (fit < 1) pin.SetZoom(fit, new PointI(_rect.X, monitor.Y + 8));
    }

    public void Cancel()
    {
        if (_stitcher is null) return;
        Stop();
        Log.Info("Scroll capture cancelled");
    }

    private void Stop()
    {
        _timer?.Stop();
        _timer = null;
        _stitcher = null;
        host.Hotkeys.Unregister(DoneHotkeyId);
        host.Hotkeys.Unregister(CancelHotkeyId);
        foreach (var w in _frame) w.Dispose();
        _frame.Clear();
        _bar?.Dispose();
        _bar = null;
        OverlayWindow.MoveCursorTo(_cursorBefore); // the wheel steps moved the pointer onto the region
        host.ScheduleTrim();
    }
}
