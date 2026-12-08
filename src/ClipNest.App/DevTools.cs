using System.Runtime.InteropServices.WindowsRuntime;
using ClipNest.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace ClipNest.App;

/// <summary>
/// Developer / CI helpers (inactive unless the environment variable is set). <c>CLIPNEST_SNAPSHOT=&lt;dir&gt;</c> seeds sample data, renders the panel (light and dark)
/// and the settings window to PNG files, then exits. Combine with <c>CLIPNEST_DATA</c> to use a scratch data folder.
/// </summary>
internal static class DevTools
{
    public static async void RunSnapshot(AppHost host, string outDir)
    {
        try
        {
            Directory.CreateDirectory(outDir);
            // Baseline: started, panel never shown (the common state after login).
            await Task.Delay(3000);
            Platform.MemoryTrimmer.Trim();
            await Task.Delay(1000);
            var idleStart = MemoryLine();

            Seed(host);
            await host.Panel.ViewModel.ReloadAsync();
            host.Panel.SuppressAutoHide = true;
            var layoutProblems = new List<string>();
            void CheckLayout(string what)
            {
                if (host.Panel.CardsFollowEdge() is not true) layoutProblems.Add($"{what} ({host.Settings.PanelEdge})");
            }

            foreach (var mode in new[] { ThemeManager.Light, ThemeManager.Dark })
            {
                ThemeManager.SetMode(mode);
                host.Panel.ShowPanel();
                await Task.Delay(2500);
                host.Panel.ViewModel.SetBadgesVisible(mode == ThemeManager.Dark);
                await Task.Delay(400);
                CheckLayout("panel-" + mode);
                await SaveAsync((UIElement)host.Panel.Content, Path.Combine(outDir, $"panel-{mode}.png"));
                host.Panel.HideNow();
            }

            // Switching edges on a panel that has already been shown (the list keeps its first layout otherwise).
            foreach (var edge in new[] { Core.Settings.PanelEdge.Left, Core.Settings.PanelEdge.Top, Core.Settings.PanelEdge.Right, Core.Settings.PanelEdge.Bottom })
            {
                host.Settings.PanelEdge = edge;
                host.Panel.ShowPanel();
                await Task.Delay(1500);
                CheckLayout("edge switch");
                await SaveAsync((UIElement)host.Panel.Content, Path.Combine(outDir, $"panel-edge-{edge.ToString().ToLowerInvariant()}.png"));
                host.Panel.HideNow();
            }

            // Launcher: open, type, capture, close (light and dark). Focus moves to the screenshot tool, so it must not auto-hide.
            host.LauncherWindow.SuppressAutoHide = true;
            foreach (var mode in new[] { ThemeManager.Light, ThemeManager.Dark })
            {
                ThemeManager.SetMode(mode);
                host.LauncherWindow.ShowLauncher();
                host.LauncherWindow.SetQueryForTests("=6*7");
                await Task.Delay(1500);
                await SaveAsync((UIElement)host.LauncherWindow.Content, Path.Combine(outDir, $"launcher-{mode}.png"));
                host.LauncherWindow.HideNow();
            }
            host.LauncherWindow.SuppressAutoHide = false;

            host.Panel.SuppressAutoHide = false;
            host.OpenSettings();
            await Task.Delay(2500);
            if (host.SettingsWindowForTests is { } settings)
            {
                await SaveAsync((UIElement)settings.Content, Path.Combine(outDir, "settings-dark.png"));
                ThemeManager.SetMode(ThemeManager.Light);
                await Task.Delay(800);
                await SaveAsync((UIElement)settings.Content, Path.Combine(outDir, "settings-light.png"));
                foreach (var page in new[] { "Ai", "About" })
                {
                    settings.ShowPage(page);
                    await Task.Delay(800);
                    await SaveAsync((UIElement)settings.Content, Path.Combine(outDir, $"settings-{page.ToLowerInvariant()}.png"));
                    if (settings.PageScroller is { } scroller)
                    {
                        scroller.ChangeView(null, scroller.ScrollableHeight, null, disableAnimation: true);
                        await Task.Delay(500);
                        await SaveAsync((UIElement)settings.Content, Path.Combine(outDir, $"settings-{page.ToLowerInvariant()}-end.png"));
                        scroller.ChangeView(null, 0, null, disableAnimation: true);
                    }
                }
            }

            var captureProblem = await SnapshotCaptureAsync(host, outDir);

            var withWindows = MemoryLine();
            host.SettingsWindowForTests?.Close();
            host.Panel.HideNow();
            host.Panel.ViewModel.Unload();
            await Task.Delay(500);
            Platform.MemoryTrimmer.Trim();
            await Task.Delay(1500);
            File.WriteAllText(Path.Combine(outDir, "done.txt"),
                (layoutProblems.Count > 0 ? "error: cards not laid out along the panel edge: " + string.Join(", ", layoutProblems)
                    : captureProblem is not null ? "error: " + captureProblem : "ok") +
                $" {DateTime.Now:O}\nidle after start: {idleStart}\nwith windows: {withWindows}\nhidden + trimmed: {MemoryLine()}\n" +
                $"native aot: {!System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported}\n");
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(outDir, "done.txt"), "error\n" + e);
        }
        host.Quit();
    }

    /// <summary>
    /// Opens the real capture overlay (AOT build, real window) and renders it, then drives a session on a synthetic
    /// frame: select, draw, mosaic, export. Returns a problem description, or null when all is well.
    /// </summary>
    private static async Task<string?> SnapshotCaptureAsync(AppHost host, string outDir)
    {
        host.Capture.Start();
        await Task.Delay(1200);
        if (host.Capture.SessionForTests is not { } real) return "capture overlay did not open";
        Save(host, real.Render(), ScreenSize(), Path.Combine(outDir, "capture-overlay.png"));
        real.Close();
        await Task.Delay(300);

        // Second open, as after the startup warm-up: this is the time users see.
        var watch = System.Diagnostics.Stopwatch.StartNew();
        host.Capture.Start();
        var warmMs = watch.ElapsedMilliseconds;
        Platform.Log.Info($"Capture warm open: {warmMs} ms");
        host.Capture.SessionForTests?.Close();
        await Task.Delay(300);

        const int fw = 1280, fh = 720;
        var px = new byte[fw * fh * 4];
        for (var y = 0; y < fh; y++)
        for (var x = 0; x < fw; x++)
        {
            var i = (y * fw + x) * 4;
            px[i] = (byte)(40 + x * 180 / fw);
            px[i + 1] = (byte)(60 + y * 150 / fh);
            px[i + 2] = (byte)((x / 40 + y / 40) % 2 == 0 ? 230 : 120);
            px[i + 3] = 255;
        }
        var session = host.Capture.OpenForTests(new Platform.Capture.Frame(px, new Core.Capture.RectI(0, 0, fw, fh)));
        session.Select(new Core.Capture.RectI(200, 120, 640, 400));
        void Drag(Core.Capture.ShapeKind tool, int x1, int y1, int x2, int y2)
        {
            session.Tool = tool;
            session.OnMouseDown(new Core.Capture.PointI(x1, y1), Platform.Capture.MouseButton.Left, false);
            session.OnMouseMove(new Core.Capture.PointI((x1 + x2) / 2, (y1 + y2) / 2));
            session.OnMouseMove(new Core.Capture.PointI(x2, y2));
            session.OnMouseUp(new Core.Capture.PointI(x2, y2), Platform.Capture.MouseButton.Left);
        }
        Drag(Core.Capture.ShapeKind.Rectangle, 240, 160, 480, 300);
        Drag(Core.Capture.ShapeKind.Arrow, 760, 480, 520, 330);
        Drag(Core.Capture.ShapeKind.Mosaic, 560, 150, 800, 250);
        Drag(Core.Capture.ShapeKind.Step, 300, 400, 300, 400);
        session.Tool = Core.Capture.ShapeKind.Text;
        session.OnMouseDown(new Core.Capture.PointI(600, 420), Platform.Capture.MouseButton.Left, false);
        foreach (var c in "ClipNest 截图") session.OnChar(c);
        session.Tool = null;
        Save(host, session.Render(), (fw, fh), Path.Combine(outDir, "capture-session.png"));
        var image = session.Export();
        Save(host, image.Bgra, (image.Width, image.Height), Path.Combine(outDir, "capture-export.png"));
        var shapes = session.Document.Shapes.Count;
        session.Close();

        host.Pins.PinCapture(image);
        await Task.Delay(1500); // OCR and QR run in the background
        var pinned = host.Pins.Count;
        host.Pins.CloseAll();
        if (pinned != 1) return $"pin count is {pinned}, expected 1";

        // The "Ask AI" window builds and renders (no request is sent).
        var chat = new Views.AiChatWindow(host, host.Ai, new Platform.Capture.PinImage(image.Bgra, image.Width, image.Height), null);
        chat.Activate();
        await Task.Delay(1500);
        await SaveAsync((UIElement)chat.Content, Path.Combine(outDir, "ai-chat.png"));
        chat.Close();

        // Scrolling screenshot of a small region: frame windows, status bar, stitching, pin.
        var region = Platform.Capture.ScreenGrabber.VirtualBounds();
        host.Scroll.Start(new Core.Capture.RectI(region.X + 40, region.Y + 40, 360, 260));
        await Task.Delay(1600);
        host.Scroll.Finish();
        await Task.Delay(800);
        var scrollPins = host.Pins.Count;
        host.Pins.CloseAll();
        if (scrollPins != 1) return $"scrolling screenshot made {scrollPins} pins, expected 1";

        // GIF recording: one second of a small region, then check the file decodes as an animation.
        host.Recorder.Start(new Core.Capture.RectI(region.X + 40, region.Y + 40, 320, 200));
        await Task.Delay(1500);
        var gif = await host.Recorder.StopAsync();
        if (gif is null || !File.Exists(gif)) return "GIF recording produced no file";
        using (var gifStream = await Windows.Storage.Streams.FileRandomAccessStream.OpenAsync(gif, Windows.Storage.FileAccessMode.Read))
        {
            var decoder = await BitmapDecoder.CreateAsync(gifStream);
            Platform.Log.Info($"GIF smoke: {decoder.FrameCount} frames, {new FileInfo(gif).Length / 1024} KB");
            if (decoder.FrameCount < 1) return "GIF has no frames";
        }
        File.Copy(gif, Path.Combine(outDir, "recording.gif"), overwrite: true);
        if (image.Width != 640 || image.Height != 400) return $"capture export is {image.Width}×{image.Height}, expected 640×400";
        if (shapes != 5) return $"capture session has {shapes} shapes, expected 5";
        return null;
    }

    private static (int, int) ScreenSize()
    {
        var b = Platform.Capture.ScreenGrabber.VirtualBounds();
        return (b.Width, b.Height);
    }

    private static void Save(AppHost host, byte[] bgra, (int W, int H) size, string path) =>
        File.WriteAllBytes(path, host.Images.EncodePng(bgra, size.W, size.H));

    private static string MemoryLine()
    {
        using var p = System.Diagnostics.Process.GetCurrentProcess();
        return $"workingSet={p.WorkingSet64 / 1048576} MB private={p.PrivateMemorySize64 / 1048576} MB";
    }

    private static void Seed(AppHost host)
    {
        if (host.Repository.Count() > 0) return;
        var now = DateTimeOffset.Now;
        var edge = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";
        var notepad = @"C:\Windows\System32\notepad.exe";
        var explorer = @"C:\Windows\explorer.exe";
        var terminal = @"C:\Windows\System32\cmd.exe";
        var paint = @"C:\Windows\System32\mspaint.exe";
        foreach (var app in new[] { edge, notepad, explorer, terminal, paint }) host.Apps.Resolve(app);

        void Add(ClipboardSnapshot s, TimeSpan ago) => host.Ingestor.Ingest(s, now - ago);

        var logo = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Assets", "Logo.png"));
        Add(new ClipboardSnapshot { Files = [@"C:\Windows\explorer.exe", @"C:\Windows\notepad.exe"], SourceAppPath = explorer }, TimeSpan.FromDays(2));
        Add(new ClipboardSnapshot { Text = "public static int Add(int a, int b)\n{\n    return a + b;\n}", SourceAppPath = terminal }, TimeSpan.FromHours(26));
        Add(new ClipboardSnapshot { Text = "#8B5CF6", SourceAppPath = paint }, TimeSpan.FromHours(5));
        Add(new ClipboardSnapshot { Png = logo, ImageWidth = 256, ImageHeight = 256, SourceAppPath = paint }, TimeSpan.FromHours(2));
        Add(new ClipboardSnapshot { Text = "https://github.com/microsoft/microsoft-ui-xaml", SourceAppPath = edge }, TimeSpan.FromMinutes(42));
        Add(new ClipboardSnapshot { Text = "会议纪要：周五前完成 ClipNest 的面板动画与 Pinboard 交互，下周一评审设计稿。", Html = "<b>会议纪要</b>", SourceAppPath = edge }, TimeSpan.FromMinutes(12));
        Add(new ClipboardSnapshot { Text = "#10B981", SourceAppPath = paint }, TimeSpan.FromMinutes(3));
        Add(new ClipboardSnapshot { Text = "The quick brown fox jumps over the lazy dog. ClipNest keeps everything you copy, so you can find it again in a second.", SourceAppPath = notepad }, TimeSpan.FromSeconds(20));

        var work = host.Repository.AddPinboard("Work", 5);
        host.Repository.AddPinboard("Snippets", 3);
        if (host.Repository.Query(new Core.Abstractions.ClipQuery(SearchQuery.Parse("type:link", now))).FirstOrDefault() is { } link)
        {
            host.Repository.SetPinboard(link.Id, work);
            host.Repository.SetLinkTitle(link.Id, "GitHub - microsoft/microsoft-ui-xaml: WinUI is a user interface layer");
        }
        host.Panel.ViewModel.ReloadTabs();
    }

    // ---------- demo (README screenshots) ----------

    private static Window? _backdrop;

    /// <summary>
    /// <c>CLIPNEST_DEMO=1</c>: fills an empty data folder with sample content (generated pictures, common apps,
    /// no real files) and puts a generated wallpaper behind the panel, for screenshots free of anyone's data.
    /// </summary>
    public static async void RunDemo(AppHost host)
    {
        host.IgnoreClipboard = true;
        try
        {
            var wallpaper = await Task.Run(() => SeedDemo(host));
            await host.Panel.ViewModel.ReloadAsync();
            host.Panel.ViewModel.ReloadTabs();
            ShowBackdrop(wallpaper);
            FillPasteStackWhenOpened(host);
            host.Panel.SuppressAutoHide = true; // focus moves to the screenshot tool between steps
            if (Environment.GetEnvironmentVariable("CLIPNEST_DEMO_SHOTS") is { Length: > 0 } shots)
            {
                await RenderReadmeShotsAsync(host, shots);
                host.Quit();
            }
        }
        catch (Exception e)
        {
            Platform.Log.Error("Demo", e);
        }
    }

    // ---------- README shots of the capture overlay and the launcher (CLIPNEST_DEMO=1 + CLIPNEST_DEMO_SHOTS=<dir>) ----------

    /// <summary>
    /// Renders <c>capture.png</c> (an annotated selection on a generated "spreadsheet window", light toolbar, 1.5× scale)
    /// and <c>launcher.png</c> (a query with apps, commands, files and clipboard results; transparent where the acrylic is),
    /// then writes <c>done.txt</c>. Files come from the demo folders only (Everything off), never the user's disk.
    /// </summary>
    private static async Task RenderReadmeShotsAsync(AppHost host, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var log = new System.Text.StringBuilder();
        try
        {
            ThemeManager.SetMode(ThemeManager.Light);
            await Task.Delay(500);
            RenderCaptureShot(host, Path.Combine(outDir, "capture.png"));
            log.AppendLine("capture ok");

            // Launcher: demo files only (own index over the demo folders), a few matching clips.
            var root = host.DataDirectory;
            var documents = Path.Combine(root, "Documents");
            var pictures = Path.Combine(root, "Pictures");
            var shots = Path.Combine(pictures, L("截图", "Screenshots"));
            Directory.CreateDirectory(shots);
            foreach (var (dir, name) in new[] { (documents, L("截图规范.md", "Screenshot guidelines.md")), (shots, L("截图 2026-12-01 101524.png", "Screenshot 2026-12-01 101524.png")), (shots, L("截图 2026-11-28 163012.png", "Screenshot 2026-11-28 163012.png")) })
            {
                var file = Path.Combine(dir, name);
                if (!File.Exists(file)) File.WriteAllBytes(file, name.EndsWith(".png") ? host.Images.EncodePng(Paint(320, 200, Mint), 320, 200) : []);
            }
            var notepad = @"C:\Windows\notepad.exe";
            var now = DateTimeOffset.Now;
            host.Ingestor.Ingest(new ClipboardSnapshot { Text = L("截图后按 Ctrl+T 钉在屏幕上，对照着填表很方便。", "After a screenshot, press Ctrl+T to pin it on screen while you fill in the form."), SourceAppPath = notepad }, now - TimeSpan.FromMinutes(26));
            host.Ingestor.Ingest(new ClipboardSnapshot { Text = L("截图标注规范：箭头用红色，步骤编号从 1 开始，敏感信息一律打码。", "Screenshot guidelines: red arrows, number steps from 1, always pixelate personal data."), SourceAppPath = notepad }, now - TimeSpan.FromHours(3));
            host.Settings.UseEverything = false;
            host.Settings.FileIndexFolders = [documents, pictures];
            host.FileIndex.Restart();
            for (var i = 0; i < 50 && host.FileIndex.IsScanning; i++) await Task.Delay(200);
            await Task.Delay(1500); // app scan

            host.LauncherWindow.SuppressAutoHide = true;
            host.LauncherWindow.ShowLauncher();
            await Task.Delay(800);
            host.LauncherWindow.SetQueryForTests(L("截图", "screenshot"));
            await Task.Delay(2500); // sources and icons
            await SaveAsync((UIElement)host.LauncherWindow.Content, Path.Combine(outDir, "launcher.png"));
            host.LauncherWindow.HideNow();
            log.AppendLine("launcher ok");

            // Microsoft Store listing shots (CLIPNEST_STORE_SHOTS=1): panel light/dark, a pinboard, settings pages.
            // Transparent where the acrylic is; composited onto a background afterwards.
            if (Environment.GetEnvironmentVariable("CLIPNEST_STORE_SHOTS") is { Length: > 0 })
            {
                foreach (var mode in new[] { ThemeManager.Light, ThemeManager.Dark })
                {
                    ThemeManager.SetMode(mode);
                    host.Panel.ShowPanel();
                    await Task.Delay(2500);
                    await SaveAsync((UIElement)host.Panel.Content, Path.Combine(outDir, $"panel-{mode}.png"));
                    host.Panel.HideNow();
                    await Task.Delay(300);
                }
                ThemeManager.SetMode(ThemeManager.Light);
                if (host.Panel.ViewModel.Tabs.Count > 2)
                {
                    host.Panel.ViewModel.SelectTab(host.Panel.ViewModel.Tabs[2]);
                    host.Panel.ShowPanel();
                    await Task.Delay(2500);
                    await SaveAsync((UIElement)host.Panel.Content, Path.Combine(outDir, "panel-pinboard.png"));
                    host.Panel.HideNow();
                    host.Panel.ViewModel.SelectTab(host.Panel.ViewModel.Tabs[0]);
                }
                host.OpenSettings();
                await Task.Delay(2500);
                if (host.SettingsWindowForTests is { } settings)
                {
                    foreach (var page in new[] { "General", "Privacy", "Ai", "Launcher" })
                    {
                        settings.ShowPage(page);
                        await Task.Delay(1000);
                        await SaveAsync((UIElement)settings.Content, Path.Combine(outDir, $"settings-{page.ToLowerInvariant()}.png"));
                    }
                    settings.Close();
                }
                log.AppendLine("store ok");
            }
        }
        catch (Exception e)
        {
            log.AppendLine("error\n" + e);
        }
        File.WriteAllText(Path.Combine(outDir, "done.txt"), log.ToString());
    }

    private static void RenderCaptureShot(AppHost host, string path)
    {
        const double s = 1.5; // 2400×1500 at 150 %, scaled to 1600 wide afterwards
        int P(double dip) => (int)Math.Round(dip * s);
        int fw = P(1600), fh = P(1000);
        using var surface = new Platform.Capture.DibSurface(fw, fh);
        surface.CopyFrom(Paint(fw, fh, Aurora), fw, new Core.Capture.RectI(0, 0, fw, fh), default);
        using (var p = new Platform.Capture.Painter(surface.Hdc))
        {
            // A spreadsheet-style window: title bar, heading, chart, three KPI cards, a contact row (to be pixelated).
            float wx = P(200), wy = P(70), ww = P(1200), wh = P(800);
            p.RoundRect(wx, wy, ww, wh, P(10), 0xFFFFFFFF, 0xFFD9DCE3);
            p.FillRect(wx + 1, wy + P(40), ww - 2, 1, 0xFFE5E7EB);
            p.FillEllipse(wx + P(16), wy + P(14), P(12), P(12), 0xFF22C55E);
            p.Text(L("Q4 销售看板.xlsx", "Q4 Sales Dashboard.xlsx"), wx + P(38), wy + P(11), P(13), 0xFF374151);
            p.Text(L("2026 第四季度 · 各渠道销售额", "Q4 2026 · Sales by channel"), wx + P(40), wy + P(66), P(22), 0xFF111827, bold: true);
            p.Text(L("单位：万元　数据更新于 12 月 1 日", "In thousands of USD · Updated Dec 1"), wx + P(40), wy + P(102), P(13), 0xFF6B7280);
            string[] months = Loc.Language == "zh-CN" ? ["7 月", "8 月", "9 月", "10 月", "11 月", "12 月"] : ["Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
            for (var i = 0; i < months.Length; i++)
                p.TextCentered(months[i], new Platform.Capture.RectF(wx + P(40 + 760 * 0.08 + 760 * 0.87 / 6 * i), wy + P(140 + 475 * 0.885), P(760 * 0.87 / 6), P(20)), P(12), 0xFF6B7280);
            (string Label, string Value, uint Color)[] kpis = [(L("总销售额", "Total sales"), L("¥ 1,284 万", "$ 1.84 M"), 0xFF111827), (L("环比增长", "QoQ growth"), "+18.6%", 0xFF16A34A), (L("新增客户", "New customers"), "3,420", 0xFF111827)];
            for (var i = 0; i < kpis.Length; i++)
            {
                float kx = wx + P(840), ky = wy + P(140 + i * 130);
                p.RoundRect(kx, ky, P(320), P(110), P(8), 0xFFF9FAFB, 0xFFE5E7EB);
                p.Text(kpis[i].Label, kx + P(20), ky + P(18), P(14), 0xFF6B7280);
                p.Text(kpis[i].Value, kx + P(20), ky + P(46), P(30), kpis[i].Color, bold: true);
            }
            p.Text(L("大客户联系人：王小明　138 0000 0000　demo@example.com", "Key account: Alex Morgan   +1 555 0100 0199   demo@example.com"), wx + P(70), wy + P(660), P(15), 0xFF374151);
            p.Text(L("备注：12 月数据含双十二活动，已剔除退款订单。", "Note: December includes the holiday sale; refunds excluded."), wx + P(70), wy + P(700), P(15), 0xFF374151);
        }
        surface.Flush();
        var chartW = P(760);
        var chartH = P(475);
        surface.CopyFrom(Paint(chartW, chartH, Chart), chartW, new Core.Capture.RectI(0, 0, chartW, chartH), new Core.Capture.PointI(P(240), P(210)));
        var px = surface.ToArray();
        for (var i = 3; i < px.Length; i += 4) px[i] = 255;

        var session = host.Capture.OpenForTests(new Platform.Capture.Frame(px, new Core.Capture.RectI(0, 0, fw, fh)), 144);
        try
        {
            session.Select(new Core.Capture.RectI(P(220), P(122), P(1160), P(700)));
            void Drag(Core.Capture.ShapeKind tool, double x1, double y1, double x2, double y2)
            {
                session.Tool = tool;
                session.OnMouseDown(new Core.Capture.PointI(P(x1), P(y1)), Platform.Capture.MouseButton.Left, false);
                session.OnMouseMove(new Core.Capture.PointI(P((x1 + x2) / 2), P((y1 + y2) / 2)));
                session.OnMouseMove(new Core.Capture.PointI(P(x2), P(y2)));
                session.OnMouseUp(new Core.Capture.PointI(P(x2), P(y2)), Platform.Capture.MouseButton.Left);
            }
            // Chart area: x 240..1000, y 210..685 (dip); the December bar is about x 874..940, y 324..628.
            Drag(Core.Capture.ShapeKind.Rectangle, 860, 306, 954, 640);
            Drag(Core.Capture.ShapeKind.Arrow, 1034, 432, 962, 384);
            Drag(Core.Capture.ShapeKind.Mosaic, 430, 726, 770, 758);
            foreach (var (x, y) in new[] { (1334.0, 238.0), (1334.0, 368.0), (250.0, 742.0) }) Drag(Core.Capture.ShapeKind.Step, x, y, x, y);
            session.Tool = Core.Capture.ShapeKind.Text;
            session.OnMouseDown(new Core.Capture.PointI(P(842), P(266)), Platform.Capture.MouseButton.Left, false);
            foreach (var c in L("12 月创新高", "Record month")) session.OnChar(c);
            session.Tool = Core.Capture.ShapeKind.Arrow; // commits the text; the toolbar shows the arrow's size and colours
            Save(host, session.Render(), (fw, fh), path);
        }
        finally
        {
            session.Close();
        }
    }

    /// <summary>Demo text in the UI language, so English shots don't show Chinese sample data.</summary>
    private static string L(string zh, string en) => Loc.Language == "zh-CN" ? zh : en;

    private static Microsoft.UI.Dispatching.DispatcherQueueTimer? _stackTimer;

    /// <summary>Demo mode records nothing, so an opened Paste Stack gets sample entries (display only).</summary>
    private static void FillPasteStackWhenOpened(AppHost host)
    {
        _stackTimer = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _stackTimer.Interval = TimeSpan.FromMilliseconds(300);
        _stackTimer.Tick += (_, _) =>
        {
            if (!host.Stack.IsOpen || host.Stack.Items.Count > 0) return;
            var now = DateTimeOffset.Now;
            string[] lines = Loc.Language == "zh-CN" ? ["收件人：王小明", "地址：上海市徐汇区示例路 100 号", "电话：021-5555 0123"] : ["Alex Morgan", "100 Example Street, Seattle, WA", "+1 555 0100 0123"];
            foreach (var text in lines)
                host.Stack.Items.Add(new ClipItem { Kind = ClipKind.Text, Text = text, CharCount = text.Length, CreatedAt = now });
        };
        _stackTimer.Start();
    }

    /// <summary>Seeds the demo items (once) and returns the wallpaper path.</summary>
    private static string SeedDemo(AppHost host)
    {
        var root = host.DataDirectory;
        var pictures = Path.Combine(root, "Pictures");
        var documents = Path.Combine(root, "Documents");
        var wallpaper = Path.Combine(root, "wallpaper.png");
        if (host.Repository.Count() > 0 && File.Exists(wallpaper)) return wallpaper;
        Directory.CreateDirectory(pictures);
        Directory.CreateDirectory(documents);

        var images = host.Images;
        byte[] Png(Func<double, double, (double R, double G, double B)> shade, int w, int h, string? saveAs = null)
        {
            var png = images.EncodePng(Paint(w, h, shade), w, h);
            if (saveAs is not null) File.WriteAllBytes(saveAs, png);
            return png;
        }

        Png(Aurora, 2560, 1600, wallpaper);
        var aurora = Png(Aurora, 1600, 1000);
        var sunsetFile = Path.Combine(pictures, "sunset.png");
        Png(Sunset, 1600, 1000, sunsetFile);
        Png(Mint, 1200, 800, Path.Combine(pictures, "mint.png"));
        Png(Aurora, 1200, 800, Path.Combine(pictures, "aurora.png"));
        var chart = Png(Chart, 960, 600);
        var roadmap = Path.Combine(documents, L("产品路线图.docx", "Product roadmap.docx"));
        File.WriteAllBytes(roadmap, []);

        var programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var office = Path.Combine(programs, @"Microsoft Office\root\Office16");
        var edge = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";
        var chrome = Path.Combine(programs, @"Google\Chrome\Application\chrome.exe");
        var word = Path.Combine(office, "WINWORD.EXE");
        var excel = Path.Combine(office, "EXCEL.EXE");
        var powerpoint = Path.Combine(office, "POWERPNT.EXE");
        var code = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Microsoft VS Code\Code.exe");
        var notepad = @"C:\Windows\notepad.exe";
        var explorer = @"C:\Windows\explorer.exe";
        string App(string path) => File.Exists(path) ? path : edge;

        var now = DateTimeOffset.Now;
        long Add(ClipboardSnapshot s, TimeSpan ago)
        {
            if (s.SourceAppPath is { } app) host.Apps.Resolve(app);
            return host.Ingestor.Ingest(s, now - ago)?.Item.Id ?? 0;
        }

        Add(new ClipboardSnapshot { Files = Directory.GetFiles(pictures), SourceAppPath = explorer }, TimeSpan.FromDays(3));
        var snippet = Add(new ClipboardSnapshot
        {
            Text = "export function debounce<T extends (...args: any[]) => void>(fn: T, wait = 200) {\n  let timer: ReturnType<typeof setTimeout> | undefined;\n  return (...args: Parameters<T>) => {\n    clearTimeout(timer);\n    timer = setTimeout(() => fn(...args), wait);\n  };\n}",
            SourceAppPath = App(code),
        }, TimeSpan.FromHours(26));
        var sql = Add(new ClipboardSnapshot
        {
            Text = "SELECT app_name, COUNT(*) AS copies\nFROM items\nWHERE created_at > date('now', '-7 day')\nGROUP BY app_name\nORDER BY copies DESC\nLIMIT 10;",
            SourceAppPath = App(code),
        }, TimeSpan.FromHours(23));
        var shell = Add(new ClipboardSnapshot
        {
            Text = "git log --oneline --graph --decorate -20\ngit switch -c feature/pinboard-reorder\ngit push -u origin HEAD",
            SourceAppPath = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
        }, TimeSpan.FromHours(22));
        var template = Add(new ClipboardSnapshot { Text = L("{date} 日报\n- 今日完成：\n- 明日计划：\n- 需要协助：", "Daily update {date}\n- Done today:\n- Plan for tomorrow:\n- Blockers:"), SourceAppPath = notepad }, TimeSpan.FromHours(20));
        Add(new ClipboardSnapshot { Text = "#8B5CF6", SourceAppPath = App(chrome) }, TimeSpan.FromHours(6));
        Add(new ClipboardSnapshot { Png = chart, ImageWidth = 960, ImageHeight = 600, SourceAppPath = App(excel) }, TimeSpan.FromHours(3));
        Add(new ClipboardSnapshot { Files = [roadmap], SourceAppPath = explorer }, TimeSpan.FromHours(2));
        var link = Add(new ClipboardSnapshot { Text = "https://learn.microsoft.com/windows/apps/winui/winui3/", SourceAppPath = edge }, TimeSpan.FromMinutes(75));
        Add(new ClipboardSnapshot
        {
            Text = L("产品周会纪要\n1. 面板动画改为 220ms 缓动曲线\n2. Pinboard 支持拖动卡片固定\n3. 周五发布 Beta 版本", "Weekly product sync\n1. Panel animation: 220 ms ease-out\n2. Pinboards: drag cards to pin\n3. Beta ships on Friday"),
            Html = L("<b>产品周会纪要</b><ol><li>面板动画改为 220ms 缓动曲线</li><li>Pinboard 支持拖动卡片固定</li><li>周五发布 Beta 版本</li></ol>", "<b>Weekly product sync</b><ol><li>Panel animation: 220 ms ease-out</li><li>Pinboards: drag cards to pin</li><li>Beta ships on Friday</li></ol>"),
            SourceAppPath = App(word),
        }, TimeSpan.FromMinutes(30));
        var art = Add(new ClipboardSnapshot { Png = aurora, ImageWidth = 1600, ImageHeight = 1000, SourceAppPath = App(chrome) }, TimeSpan.FromMinutes(18));
        Add(new ClipboardSnapshot { Files = [sunsetFile], SourceAppPath = explorer }, TimeSpan.FromMinutes(9));
        Add(new ClipboardSnapshot { Text = "#FF6B6B", SourceAppPath = App(powerpoint) }, TimeSpan.FromMinutes(4));
        Add(new ClipboardSnapshot { Text = L("明天 10:00 和设计组过一遍新版卡片样式，记得带上深色模式的截图。", "Tomorrow 10:00: review the new card style with design. Bring the dark mode screenshots."), SourceAppPath = notepad }, TimeSpan.FromMinutes(1));
        Add(new ClipboardSnapshot { Text = "Simplicity is prerequisite for reliability.", SourceAppPath = edge }, TimeSpan.FromSeconds(20));

        host.Repository.SetLinkTitle(link, "WinUI 3 - Windows apps | Microsoft Learn");
        var work = host.Repository.AddPinboard(L("工作", "Work"), 5);
        var snippets = host.Repository.AddPinboard(L("代码片段", "Snippets"), 3);
        var ideas = host.Repository.AddPinboard(L("灵感", "Ideas"), 1);
        host.Repository.SetPinboard(link, work);
        host.Repository.SetPinboard(snippet, snippets);
        host.Repository.SetPinboard(template, snippets);
        host.Repository.SetPinboard(sql, snippets);
        host.Repository.SetPinboard(shell, snippets);
        host.Repository.SetPinboard(art, ideas);
        return wallpaper;
    }

    /// <summary>Full-screen wallpaper window (behind the panel) so screenshots don't show the real desktop.</summary>
    private static void ShowBackdrop(string wallpaper)
    {
        _backdrop = new Window
        {
            Content = new Microsoft.UI.Xaml.Controls.Image { Source = new BitmapImage(new Uri(wallpaper)), Stretch = Microsoft.UI.Xaml.Media.Stretch.UniformToFill },
        };
        var appWindow = _backdrop.AppWindow;
        if (appWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsAlwaysOnTop = true; // ClipNest's own windows are topmost too and open above it
        }
        var (work, _) = Platform.DisplayHelper.GetCursorMonitor();
        appWindow.MoveAndResize(new Windows.Graphics.RectInt32(work.X, work.Y, work.Width, work.Height));
        Platform.WindowStyler.MakeToolWindow(WinRT.Interop.WindowNative.GetWindowHandle(_backdrop));
        appWindow.Show(false);
    }

    private static byte[] Paint(int w, int h, Func<double, double, (double R, double G, double B)> shade)
    {
        var bgra = new byte[w * h * 4];
        Parallel.For(0, h, y =>
        {
            for (var x = 0; x < w; x++)
            {
                var (r, g, b) = shade((double)x / w, (double)y / h);
                var i = (y * w + x) * 4;
                bgra[i] = ToByte(b);
                bgra[i + 1] = ToByte(g);
                bgra[i + 2] = ToByte(r);
                bgra[i + 3] = 255;
            }
        });
        return bgra;

        static byte ToByte(double v) => (byte)Math.Clamp(v * 255, 0, 255);
    }

    private static (double, double, double) Mix((double R, double G, double B) a, (double R, double G, double B) b, double t) =>
        (a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);

    private static (double, double, double) Hex(uint rgb) => (((rgb >> 16) & 0xFF) / 255.0, ((rgb >> 8) & 0xFF) / 255.0, (rgb & 0xFF) / 255.0);

    /// <summary>Soft glowing blobs on deep indigo.</summary>
    private static (double, double, double) Aurora(double x, double y)
    {
        var c = Mix(Hex(0x0F1135), Hex(0x2A1458), y);
        (double X, double Y, double R, uint Color)[] blobs =
        [
            (0.22, 0.30, 0.38, 0x2DD4BF), (0.78, 0.25, 0.40, 0xF472B6), (0.55, 0.70, 0.42, 0x8B5CF6), (0.05, 0.85, 0.35, 0x3B82F6), (0.95, 0.90, 0.30, 0xF59E0B),
        ];
        foreach (var (bx, by, br, color) in blobs)
        {
            var dx = (x - bx) * 1.6;
            var dy = y - by;
            var t = Math.Exp(-(dx * dx + dy * dy) / (br * br)) * 0.85;
            c = Mix(c, Hex(color), t);
        }
        return c;
    }

    /// <summary>Warm sky, soft sun and layered hills.</summary>
    private static (double, double, double) Sunset(double x, double y)
    {
        var sky = y < 0.5 ? Mix(Hex(0xFF7E5F), Hex(0xFEB47B), y * 2) : Mix(Hex(0xFEB47B), Hex(0xFFD8A8), (y - 0.5) * 2);
        var sd = Math.Sqrt(Math.Pow((x - 0.62) * 1.6, 2) + Math.Pow(y - 0.52, 2));
        sky = Mix(sky, Hex(0xFFF4D6), Math.Clamp((0.12 - sd) / 0.02, 0, 1));
        (double Base, double Amp, double Freq, double Phase, uint Color)[] hills =
        [
            (0.62, 0.05, 5.0, 0.3, 0xC2577A), (0.72, 0.06, 3.2, 1.7, 0x8E3B6B), (0.84, 0.05, 2.1, 4.1, 0x4B2457),
        ];
        foreach (var (baseline, amp, freq, phase, color) in hills)
        {
            var ridge = baseline + amp * Math.Sin(x * freq * Math.PI + phase) + amp * 0.4 * Math.Sin(x * freq * 2.7 * Math.PI + phase * 2);
            if (y > ridge) sky = Hex(color);
        }
        return sky;
    }

    /// <summary>Pale mint with diagonal light bands.</summary>
    private static (double, double, double) Mint(double x, double y)
    {
        var c = Mix(Hex(0xA1FFCE), Hex(0xFAFFD1), (x + y) / 2);
        var band = 0.5 + 0.5 * Math.Sin((x * 1.2 + y) * Math.PI * 3);
        return Mix(c, Hex(0x6EE7B7), band * 0.25);
    }

    /// <summary>A small bar chart, the kind of thing copied out of a spreadsheet.</summary>
    private static (double, double, double) Chart(double x, double y)
    {
        double[] values = [0.35, 0.52, 0.47, 0.68, 0.61, 0.82];
        var bg = Hex(0xFFFFFF);
        if (x < 0.08 || x > 0.95 || y < 0.08 || y > 0.88) return bg;
        if (Math.Abs(y - 0.88) < 0.004 || ((y - 0.08) % 0.2 < 0.003)) return Hex(0xE5E7EB);
        var slot = (x - 0.08) / 0.87 * values.Length;
        var i = (int)slot;
        var within = slot - i;
        if (i < values.Length && within is > 0.2 and < 0.8 && y > 0.88 - values[i] * 0.78)
            return Mix(Hex(0x22C55E), Hex(0x15803D), (y - 0.1) / 0.8);
        return bg;
    }

    private static async Task SaveAsync(UIElement element, string path)
    {
        var rtb = new RenderTargetBitmap();
        await rtb.RenderAsync(element);
        var pixels = (await rtb.GetPixelsAsync()).ToArray();

        using var stream = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)rtb.PixelWidth, (uint)rtb.PixelHeight, 96, 96, pixels);
        await encoder.FlushAsync();
        var bytes = new byte[stream.Size];
        stream.Seek(0);
        await stream.ReadAsync(bytes.AsBuffer(), (uint)bytes.Length, InputStreamOptions.None);
        await File.WriteAllBytesAsync(path, bytes);
    }
}
