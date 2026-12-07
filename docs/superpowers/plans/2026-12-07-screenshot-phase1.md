# Screenshots phase 1 (capture core) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Press F1 → freeze the screen, pick a window/region, annotate it, then copy, save or add it to history — fast,
on every monitor.

**Architecture:** Pure logic (selection math, annotation model with undo/redo, mosaic/blur on raw pixels, toolbar
placement, color text) lives in `ClipNest.Core/Capture` and is unit tested. `ClipNest.Platform/Capture` grabs the
virtual desktop with GDI `BitBlt`, lists monitors and windows, and draws with GDI+ (flat C API). `ClipNest.App`
hosts a native Win32 overlay window (`CaptureOverlay`) on the UI thread and wires hotkeys, settings and output.

**Tech Stack:** .NET 10, Native AOT, WinUI 3 (settings only), Win32 + GDI + GDI+ via `LibraryImport`, xUnit v3.

## Global Constraints
- MIT project: no code or assets from ShareX / Greenshot / Flameshot (GPL) or PixPin / Snipaste (closed).
- Native AOT + trimming: only `LibraryImport` / function-pointer interop, no `DllImport` with marshalling stubs that
  need runtime codegen, no reflection-based JSON.
- All overlay coordinates are **physical pixels on the virtual desktop** (process is PerMonitorV2-aware).
- Hotkey to visible overlay < 150 ms; frame buffers released when the overlay closes.
- Default hotkey: capture `F1`. Default folder `Pictures\ClipNest`, name `ClipNest_yyyyMMdd_HHmmss`.
- Every user-visible string in `Strings/en-US.json` and `Strings/zh-CN.json`.
- No local .NET SDK on the dev machine: build and tests run in CI on a draft PR (`dotnet run --project tests/...`).

## Deviations from the spec (decided while planning)
- **Drawing uses GDI + GDI+ instead of Direct2D/Vortice.** No compiler on the dev machine makes a third-party COM
  wrapper too risky; GDI+ is a plain C API, needs no package, is AOT-safe, and ShareX/Greenshot draw with it too.
  The frozen frame is blitted with GDI (fast); GDI+ only draws shapes and UI.
- **Element detection = Win32 child windows** (ShareX-style). UI Automation elements need COM interop; deferred.
- **`,` / `.` step through earlier selection regions** (not earlier frames): keeps memory flat. `R` = last region.
- **Custom colors deferred**: 8 preset colors in phase 1.

## File map
| File | Responsibility |
|---|---|
| `src/ClipNest.Core/HotkeyGesture.cs` (modify) | Bare F1–F24 / PrintScreen are valid, safe hotkeys |
| `src/ClipNest.Core/Capture/Geometry.cs` | `PointI`, `RectI` |
| `src/ClipNest.Core/Capture/SelectionMath.cs` | handles, hit test, resize, nudge/grow/shrink, clamp |
| `src/ClipNest.Core/Capture/ToolbarPlacement.cs` | where the toolbar goes (below / above / inside) |
| `src/ClipNest.Core/Capture/Annotation.cs` | `ShapeKind`, `ShapeStyle`, `Shape`, `AnnotationDocument` (undo/redo, renumber, hit test) |
| `src/ClipNest.Core/Capture/PixelEffects.cs` | crop, mosaic, blur on BGRA buffers |
| `src/ClipNest.Core/Capture/ColorText.cs` | HEX / RGB / HSL strings |
| `src/ClipNest.Core/Capture/RegionHistory.cs` | last regions for `R` and `,` `.` |
| `src/ClipNest.Platform/Native/Gdi.cs` | gdi32, gdiplus, imm32, comdlg32, dwmapi, shcore imports |
| `src/ClipNest.Platform/Capture/ScreenGrabber.cs` | virtual-desktop BitBlt (+ optional cursor) → `Frame` |
| `src/ClipNest.Platform/Capture/Monitors.cs` | monitor bounds, work areas, DPI |
| `src/ClipNest.Platform/Capture/WindowDetector.cs` | z-ordered window + child rectangles, hit test by level |
| `src/ClipNest.Platform/Capture/Painter.cs` | GDI+ drawing wrapper on an HDC |
| `src/ClipNest.Platform/Capture/AnnotationRenderer.cs` | draws `Shape`s with a `Painter` |
| `src/ClipNest.Platform/Capture/DibSurface.cs` | 32-bit top-down DIB section (HDC + pixel buffer) |
| `src/ClipNest.App/Capture/CaptureOverlay.cs` | the overlay window: states, input, paint |
| `src/ClipNest.App/Capture/OverlayToolbar.cs` | toolbar + style bar layout, hit test, drawing |
| `src/ClipNest.App/Capture/CaptureService.cs` | hotkey entry, output (copy/save/history), region history |
| `src/ClipNest.Core/Settings/AppSettings.cs` (modify) | `CaptureHotkey`, `ScreenshotFolder`, `ScreenshotFormat`, `ScreenshotsToHistory`, `CaptureCursor`, `ShowMagnifier` |
| `src/ClipNest.App/Views/SettingsWindow.xaml(.cs)` (modify) | "Screenshot" page |
| `src/ClipNest.App/AppHost.cs` (modify) | hotkey id 3 → `CaptureService.Start()` |
| `src/ClipNest.App/DevTools.cs` (modify) | smoke test renders the overlay offscreen |

## Tasks

### Task 1: Bare function-key hotkeys
**Files:** modify `HotkeyGesture.cs`, `HotkeyBox.cs`; test `tests/ClipNest.Core.Tests/PolicyAndQueryTests.cs`.
- Valid without modifiers when the key is F1–F24 (0x70–0x87) or PrintScreen (0x2C, name `PrintScreen`).
- `IsSafeGlobal` true for those bare keys; `Alt+F4` rule unchanged.
- [ ] Tests: `TryParse("F1")` → valid + safe; `"PrintScreen"` → valid; `"A"` → invalid; existing cases unchanged.
- [ ] Implement; `HotkeyBox` accepts a bare F-key (it already asks `IsSafeGlobal`).
- [ ] Commit.

### Task 2: Geometry, selection math, toolbar placement, region history
**Interfaces (produced):**
```csharp
public readonly record struct PointI(int X, int Y);
public readonly record struct RectI(int X, int Y, int Width, int Height) {
    int Right; int Bottom; bool IsEmpty; bool Contains(PointI p); RectI Intersect(RectI o); RectI Union(RectI o);
    RectI Inflate(int d); static RectI FromPoints(PointI a, PointI b); RectI Offset(int dx, int dy); }
public enum Handle { None, Move, TopLeft, Top, TopRight, Right, BottomRight, Bottom, BottomLeft, Left }
public enum NudgeMode { Move, Grow, Shrink }
public static class SelectionMath {
    Handle HitTest(RectI sel, PointI p, int grip);
    RectI Resize(RectI start, Handle h, PointI from, PointI to, RectI bounds);   // Move keeps size, clamps
    RectI Nudge(RectI sel, int dx, int dy, NudgeMode mode, RectI bounds);       // Grow/Shrink move the edge in dx/dy direction
    RectI Clamp(RectI r, RectI bounds); }
public static class ToolbarPlacement { PointI Place(RectI sel, int w, int h, RectI screen, int gap); }
public sealed class RegionHistory(int capacity) { void Add(RectI r); RectI? Last; RectI? Step(int delta); void ResetCursor(); }
```
- [ ] Tests: hit test corners/edges/inside/outside; resize each handle incl. crossing over (normalizes); move clamps to
  bounds; nudge move/grow/shrink and min size 1; placement below → above → inside; history dedupes and steps.
- [ ] Implement; commit.

### Task 3: Annotation model
**Interfaces (produced):**
```csharp
public enum ShapeKind { Rectangle, Ellipse, Arrow, Line, Pen, Highlighter, Text, Step, Mosaic, Blur }
public readonly record struct ShapeStyle(uint Color, int Width, int FontSize);  // Color = 0xAARRGGBB
public sealed class Shape { ShapeKind Kind; List<PointI> Points; ShapeStyle Style; string Text; int Number;
    RectI Bounds { get; } bool IsArea; Shape Clone(); }
public sealed class AnnotationDocument {
    IReadOnlyList<Shape> Shapes; bool CanUndo; bool CanRedo; event Action? Changed;
    void Add(Shape s); void Remove(Shape s); void Replace(Shape oldShape, Shape newShape); // each one undo step
    void Undo(); void Redo(); Shape? HitTest(PointI p, int tolerance); int NextNumber { get; } void Clear(); }
```
- Step numbers: `Add` of a Step gets `NextNumber`; `Remove` renumbers later steps (part of the same undo step).
- [ ] Tests: add/undo/redo; redo cleared by new edit; replace undo restores old; renumber on remove and undo of it;
  hit test lines by distance, rectangles by border, filled kinds by area; `Bounds` for arrow/pen/text.
- [ ] Implement; commit.

### Task 4: Pixel effects and color text
**Interfaces (produced):**
```csharp
public static class PixelEffects {
    byte[] Crop(byte[] bgra, int width, RectI area);                     // returns area.Width*area.Height*4
    void Mosaic(byte[] bgra, int width, int height, RectI area, int block);
    void Blur(byte[] bgra, int width, int height, RectI area, int radius); }   // 3-pass box blur, clipped
public enum ColorFormat { Hex, Rgb, Hsl }
public static class ColorText { string Format(byte r, byte g, byte b, ColorFormat f); ColorFormat Next(ColorFormat f); }
```
- [ ] Tests: crop copies the right rows; mosaic makes every block one color (average) and leaves outside untouched;
  blur of a flat image is unchanged and of a step edge is smooth, outside untouched; HEX `#1A2B3C`, RGB
  `rgb(26, 43, 60)`, HSL `hsl(210, 40%, 17%)`.
- [ ] Implement; commit; **push a draft PR so CI compiles Core early.**

### Task 5: Native imports, grabber, monitors, window detector
**Interfaces (produced):**
```csharp
public sealed class Frame(byte[] bgra, RectI bounds) { byte[] Bgra; RectI Bounds; int Width; int Height; }
public static class ScreenGrabber { RectI VirtualBounds(); Frame? Grab(bool withCursor); }
public sealed record MonitorInfo(RectI Bounds, RectI WorkArea, int Dpi);
public static class Monitors { IReadOnlyList<MonitorInfo> All(); MonitorInfo At(PointI p); }
public sealed record DetectedWindow(nint Hwnd, RectI Rect, int Depth, DetectedWindow? Parent);
public sealed class WindowDetector { static WindowDetector Snapshot(nint exclude); DetectedWindow? At(PointI p, int level); int MaxLevel(PointI p); }
```
- Windows: `EnumWindows` (top → bottom z-order), skip invisible, minimized, cloaked (`DWMWA_CLOAKED`), zero area,
  the excluded hwnd, and full-desktop shell windows (`Progman`, `WorkerW`); rectangle from
  `DWMWA_EXTENDED_FRAME_BOUNDS` (falls back to `GetWindowRect`); children via `EnumChildWindows`, visible, ≥ 8×8,
  depth up to 4.
- [ ] Tests (Platform): `Grab` size equals `VirtualBounds`; `Monitors.All()` non-empty, contains `At(center)`;
  `WindowDetector.Snapshot(0).At(p, 0)` returns a window containing p when one exists.
- [ ] Implement; commit.

### Task 6: DIB surface, painter, annotation renderer
**Interfaces (produced):**
```csharp
public sealed unsafe class DibSurface : IDisposable { DibSurface(int w, int h); nint Hdc; int Width; int Height;
    Span<byte> Pixels; void CopyFrom(byte[] bgra, int srcWidth, RectI srcArea, PointI dest); byte[] ToArray(); }
public sealed class Painter : IDisposable { Painter(nint hdc); // antialiased
    void Line(...); void Rect(...); void FillRect(...); void Ellipse(...); void FillEllipse(...);
    void Polyline(...); void Arrow(...); void Text(string, RectF/PointI, font, size, color);
    SizeI MeasureText(...); void Glyph(string glyph, ...) }
public static class AnnotationRenderer { void Draw(Painter p, Shape s, PointI offset, double scale); }
```
- GDI+ started once (`GdiplusStartup`) on first use; fonts: `Segoe UI` for text, `Segoe Fluent Icons` /
  `Segoe MDL2 Assets` for toolbar glyphs.
- [ ] Tests: render a red filled rectangle into a `DibSurface` and read the pixel; arrow/text draw without error and
  change pixels.
- [ ] Implement; commit.

### Task 7: Capture overlay window
- Native popup (`WS_POPUP`, `WS_EX_TOPMOST | WS_EX_TOOLWINDOW`) at the virtual bounds; own window class; WndProc via
  `UnmanagedCallersOnly`; back buffer `DibSurface` of the window size; `WM_PAINT` blits it.
- Buffers: `original` (frozen frame), `effected` (original + mosaic/blur shapes), `dimmed` (effected × 0.6 —
  recomputed only when effects change). Paint = dimmed everywhere → effected inside the selection → shapes → UI.
- States: `Hover` (window highlight, magnifier), `Dragging`, `Selected` (handles, size label, toolbar),
  `Drawing` (tool active), `EditingText`.
- Keys: see spec §3 (Esc, Enter, arrows with Ctrl/Shift, Ctrl+A, R, `,` `.`, C, Shift (color format), Tab
  (window/child mode), Ctrl+Z/Y, Ctrl+S, Ctrl+Shift+S, Delete, Ctrl+C = copy).
- Text: `WM_CHAR` builds the text; `WM_IME_STARTCOMPOSITION` places the IME window at the caret
  (`ImmSetCompositionWindow`); Ctrl+Enter or click outside finishes.
- Toolbar (`OverlayToolbar`): tool buttons + undo/redo/save/copy/close + style bar (8 colors, 3 widths, font sizes,
  mosaic sizes), sized by the DPI of the selection's monitor, placed with `ToolbarPlacement`.
- Export: crop `effected` to the selection → `DibSurface` → draw non-area shapes at offset → BGRA → PNG/JPG.
- [ ] Implement; covered by the smoke test (Task 8) and manual checks.
- [ ] Commit.

### Task 8: Wiring, settings, smoke test, release bits
- `AppSettings`: `CaptureHotkey = "F1"`, `ScreenshotFolder = ""` (empty = Pictures\ClipNest), `ScreenshotFormat = "png"`,
  `ScreenshotsToHistory = true`, `CaptureCursor = false`, `ShowMagnifier = true`.
- `AppHost`: `CaptureHotkeyId = 3`, registered in `RegisterHotkeys`, tray menu item "Screenshot".
- `CaptureService`: `Start()` (grab → overlay), outputs: copy (`Writer.Write(new ClipboardPayload { Png })`), save
  (dialog via `GetSaveFileNameW`, quick save to folder), add to history (`Ingestor.Ingest` + `Enricher.Enqueue` +
  `Ingested`), JPG via `ImageProcessor.EncodeJpeg`.
- Settings "Screenshot" page: capture hotkey, folder (+ change/open), format, add to history, capture cursor, magnifier.
- `DevTools.RunSnapshot`: open the overlay on a generated frame, select, draw a rectangle + arrow + step + mosaic,
  write `overlay.png` (back buffer) and `capture.png` (export), check export size, log open time; real `Grab` timing.
- Version 1.2.0; README feature list; strings in both languages.
- [ ] Implement; push; CI green (tests + AOT publish + smoke); fix until green.
- [ ] Commit; PR ready for review.
