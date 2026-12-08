using ClipNest.Core;
using ClipNest.Core.Capture;
using ClipNest.Platform;
using ClipNest.Platform.Capture;

namespace ClipNest.App.Capture;

/// <summary>
/// Pins on the screen: from a screenshot, from the clipboard (F3), or from a history card. Keeps the last closed
/// pins so F3 (with nothing to pin) or the tray can bring them back. Runs OCR and QR detection on each new pin.
/// </summary>
internal sealed class PinManager(AppHost host) : IPinHost
{
    private const int MaxClosed = 10;
    private const int CloseAllId = 1000;

    private readonly List<PinWindow> _pins = [];
    private readonly List<ClosedPin> _closed = [];
    private readonly Lazy<OcrService> _ocr = new(() => new OcrService());
    private bool _closingAll;

    private sealed record ClosedPin(PinImage Image, RectI Rect, IReadOnlyList<OcrLine>? Lines, string? Qr);

    /// <summary>Extra pin menu entries (AI features plug in here).</summary>
    public List<(int Id, string TextKey, Action<PinWindow> Run, Func<bool> Visible)> MenuExtensions { get; } = [];

    /// <summary>Extra entries shown only on some pins (e.g. "Report content" on an AI translation).</summary>
    public List<(int Id, string TextKey, Action<PinWindow> Run, Func<PinWindow, bool> Visible)> PinMenuExtensions { get; } = [];

    public int Count => _pins.Count;

    public bool CanRestore => _closed.Count > 0;

    public bool AnyClickThrough => _pins.Any(p => p.ClickThrough);

    internal IReadOnlyList<PinWindow> PinsForTests => _pins;

    public PinWindow Pin(PinImage image, PointI position, bool analyze = true)
    {
        var pin = new PinWindow(image, position, this);
        _pins.Add(pin);
        pin.Show();
        if (analyze) Analyze(pin);
        return pin;
    }

    /// <summary>Pins a screenshot exactly where it was taken.</summary>
    public void PinCapture(CaptureImage image) =>
        Pin(new PinImage(image.Bgra, image.Width, image.Height), new PointI(image.ScreenRect.X, image.ScreenRect.Y));

    /// <summary>F3: pins what is on the clipboard; with nothing usable there, brings back the last closed pin.</summary>
    public void PinClipboard()
    {
        PinImage? image = null;
        try
        {
            var snapshot = host.Reader.Read();
            if (snapshot is not null) image = ImageFor(snapshot.Png, snapshot.Text, snapshot.Files);
        }
        catch (Exception e)
        {
            Log.Error("Pin clipboard", e);
        }
        if (image is null)
        {
            RestoreLast();
            return;
        }
        Pin(image, NearCursor(image));
    }

    /// <summary>Pins a history card.</summary>
    public void PinItem(ClipItem item)
    {
        PinImage? image = item.Kind switch
        {
            ClipKind.Image => ImageFor(host.Blobs.Read(item.ContentHash, BlobFlags.Png), null, null),
            ClipKind.File => ImageFor(null, null, item.FilePaths),
            _ => ImageFor(null, item.Text, null),
        };
        if (image is not null) Pin(image, NearCursor(image));
    }

    private PinImage? ImageFor(byte[]? png, string? text, IReadOnlyList<string>? files)
    {
        var scale = Monitors.At(Monitors.All(), OverlayWindow.CursorPosition()).Scale;
        if (png is { Length: > 0 })
        {
            var (bgra, w, h) = host.Images.DecodeBgra(png);
            return new PinImage(bgra, w, h);
        }
        if (files is { Count: > 0 })
        {
            // A single image file pins the picture itself.
            if (files.Count == 1 && IsImageFile(files[0]))
            {
                try
                {
                    var (bgra, w, h) = host.Images.DecodeBgra(File.ReadAllBytes(files[0]));
                    return new PinImage(bgra, w, h);
                }
                catch (Exception e)
                {
                    Log.Warn($"Pin: could not read {files[0]}: {e.Message}");
                }
            }
            return CardRenderer.Text(string.Join('\n', files), scale, ThemeManager.IsDark);
        }
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (CardRenderer.ParseColor(text.Trim()) is { } color && ClipClassifier.TryParseColor(text.Trim(), out var hex))
            return CardRenderer.Color(color, hex, scale);
        return CardRenderer.Text(text, scale, ThemeManager.IsDark);
    }

    private static bool IsImageFile(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".webp" or ".tif" or ".tiff";

    private static PointI NearCursor(PinImage image)
    {
        var cursor = OverlayWindow.CursorPosition();
        var work = Monitors.At(Monitors.All(), cursor).WorkArea;
        var x = Math.Clamp(cursor.X - image.Width / 2, work.X, Math.Max(work.X, work.Right - image.Width));
        var y = Math.Clamp(cursor.Y - image.Height / 2, work.Y, Math.Max(work.Y, work.Bottom - image.Height));
        return new PointI(x, y);
    }

    public void RestoreLast()
    {
        if (_closed.Count == 0) return;
        var last = _closed[^1];
        _closed.RemoveAt(_closed.Count - 1);
        var pin = Pin(last.Image, new PointI(last.Rect.X, last.Rect.Y), analyze: last.Lines is null);
        if (last.Lines is not null) pin.SetText(last.Lines);
        pin.SetQr(last.Qr);
    }

    /// <summary>Click-through on for every pin, or off when any has it.</summary>
    public void ToggleClickThrough()
    {
        var on = !AnyClickThrough;
        foreach (var pin in _pins) pin.ClickThrough = on;
    }

    public void CloseAll()
    {
        _closingAll = true;
        try
        {
            foreach (var pin in _pins.ToArray()) pin.Close();
        }
        finally
        {
            _closingAll = false;
        }
    }

    private void Analyze(PinWindow pin)
    {
        var image = pin.Original;
        _ = Task.Run(async () =>
        {
            IReadOnlyList<OcrLine> lines = [];
            string? qr = null;
            try
            {
                if (host.Settings.OcrImages) lines = await _ocr.Value.RecognizeLinesAsync(image.Bgra, image.Width, image.Height);
            }
            catch (Exception e)
            {
                Log.Error("Pin OCR", e);
            }
            try
            {
                qr = QrDecoder.TryDecode(image.Bgra, image.Width, image.Height);
            }
            catch (Exception e)
            {
                Log.Error("Pin QR", e);
            }
            host.UI.TryEnqueue(() =>
            {
                if (pin.IsClosed) return;
                pin.SetText(lines);
                pin.SetQr(qr);
            });
        });
    }

    /// <summary>OCR for the capture overlay's auto-redact.</summary>
    public Task<IReadOnlyList<OcrLine>> RecognizeAsync(byte[] bgra, int width, int height) =>
        Task.Run(() => _ocr.Value.RecognizeLinesAsync(bgra, width, height));

    // ---------- IPinHost ----------

    public void CopyImage(PinWindow pin)
    {
        var image = pin.Current;
        _ = Task.Run(() =>
        {
            try
            {
                var png = host.Images.EncodePng(image.Bgra, image.Width, image.Height);
                host.UI.TryEnqueue(() =>
                {
                    host.Writer.Write(new ClipboardPayload { Png = png }, plainText: false);
                    host.Capture.AddToHistory(png, image.Width, image.Height);
                });
            }
            catch (Exception e)
            {
                Log.Error("Pin copy", e);
            }
        });
    }

    public void CopyText(string text) => host.Writer.Write(new ClipboardPayload { Text = text }, plainText: true);

    public void Save(PinWindow pin)
    {
        var image = pin.Current;
        host.Capture.SaveAs(new CaptureImage(image.Bgra, image.Width, image.Height, pin.ScreenRect), pin.Handle, null);
    }

    public void OpenLink(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
                return;
            }
            catch (System.ComponentModel.Win32Exception e)
            {
                Log.Warn($"Open link: {e.Message}");
            }
        }
        CopyText(url);
    }

    public void Closed(PinWindow pin)
    {
        _pins.Remove(pin);
        _closed.Add(new ClosedPin(pin.Current, pin.LastRect, pin.Lines, pin.QrText));
        if (_closed.Count > MaxClosed) _closed.RemoveAt(0);
        if (_pins.Count == 0 && !_closingAll) host.ScheduleTrim();
    }

    public IReadOnlyList<(int Id, string Text)> ExtraMenuItems(PinWindow pin)
    {
        var items = MenuExtensions.Where(e => e.Visible()).Select(e => (e.Id, Loc.Get(e.TextKey))).ToList();
        items.AddRange(PinMenuExtensions.Where(e => e.Visible(pin)).Select(e => (e.Id, Loc.Get(e.TextKey))));
        if (_pins.Count > 1) items.Add((CloseAllId, Loc.Get("Pin_CloseAll")));
        return items;
    }

    public void ExtraMenuCommand(PinWindow pin, int id)
    {
        if (id == CloseAllId)
        {
            CloseAll();
            return;
        }
        MenuExtensions.FirstOrDefault(e => e.Id == id).Run?.Invoke(pin);
        PinMenuExtensions.FirstOrDefault(e => e.Id == id).Run?.Invoke(pin);
    }

    public string Text(string key) => Loc.Get(key);
}
