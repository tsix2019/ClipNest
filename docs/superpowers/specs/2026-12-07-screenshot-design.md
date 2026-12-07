# ClipNest screenshots — design

Date: 2026-12-07. Decisions confirmed with the user in chat. Feature research:
`docs/research/2026-12-07-screenshot-tools-teardown.md` (PixPin, Snipaste, ShareX, Greenshot, Flameshot,
Snipping Tool).

## 0. Decisions
- Screenshots become part of ClipNest: capture, annotate, pin to screen, OCR, translate, ask AI.
- AI and translation use **one OpenAI-compatible endpoint the user configures** (base URL + key + model):
  DeepSeek, Qwen, Kimi, Zhipu, OpenAI, Claude, local Ollama. No built-in keys, no ClipNest server.
- AI features in scope: **ask AI about a screenshot** and **in-place translation**. Not in scope for now:
  table/formula extraction, AI rewrite of OCR text, AI erase.
- Screen recording (GIF/MP4) is the **last phase**, designed separately.
- Licensing: ClipNest is MIT. ShareX, Greenshot and Flameshot are GPL-3.0 → ideas only, no code or assets.
  PixPin and Snipaste are closed source → no names, icons or wording. Allowed with attribution: Vortice (MIT),
  ZXing.Net (Apache-2.0).

## 1. Phases (one branch + PR + release each)
| Phase | Version | Content |
|---|---|---|
| 1 | 1.2 | Capture core: overlay, window/element detection, magnifier, color picker, annotation, copy/save, history |
| 2 | 1.3 | Pins + OCR: pin windows, pin any history card, selectable text on pins, QR codes, auto-redact |
| 3 | 1.4 | AI: settings, ask AI about a screenshot, in-place translation |
| 4 | 1.5 | Scrolling (long) screenshots |
| 5 | — | Screen recording (separate design) |

## 2. Architecture
Same four layers as today.

**Core** (pure logic, unit tested)
- `Capture/Selection`: selection rectangle math (in physical pixels on the virtual desktop): nudge, grow,
  shrink, resize by handle, clamp to the desktop, snap to a detected rectangle.
- `Annotation`: shape model (kind, points, style, z-order), step-number counter with renumbering, undo/redo
  stack of commands. No rendering.
- `CaptureHistory`: last N captures (region + image reference) for `,` `.` and R.

**Platform** (Windows APIs)
- `ScreenGrabber`: on the hotkey, one GDI `BitBlt` of the whole virtual desktop (all monitors) into a BGRA
  buffer; the overlay shows that frozen frame. HDR tone mapping is out of scope for now.
- `WindowDetector`: at grab time, `EnumWindows` + `EnumChildWindows` → visible rectangles with z-order
  (fast, ShareX-style). UI elements (buttons, paragraphs) via UI Automation `ElementFromPoint` on a background
  thread, cached per point region, with a short timeout; the overlay never waits on it.
- `D2DCanvas`: Direct2D + DirectWrite + WIC through **Vortice** (MIT). **First task of phase 1 is a spike**:
  Vortice under Native AOT + trimming (render offscreen, encode PNG, check binary size). If it fails, fall back
  to GDI+ (flat API) for drawing.

**App**
- `CaptureOverlay`: one native (Win32) topmost popup window covering the whole virtual desktop, created when a
  capture starts and destroyed when it ends. All coordinates in physical pixels. Toolbar, size label and
  magnifier are drawn by us, sized for the DPI of the monitor they are on, so selections can span monitors
  with different scaling.
- `PinWindow` (phase 2): native layered window.
- Screenshot settings page (phase 1; AI section in phase 3), `AiChatWindow` and translation preview
  (phase 3): WinUI, matching the current UI.

**Data flow**: hotkey → grab desktop + enumerate windows → show overlay → select + annotate → output:
- Copy (Enter): write PNG to the clipboard; the existing clipboard monitor records it in history.
- Save / pin: also added to history directly via `ClipIngestor` (setting, default on).
- Screenshot items get OCR'd and become searchable like any image item.

**Hotkeys** (configurable; conflicts shown with the existing red warning): capture `F1`, pin `F3`,
click-through toggle (phase 2, unassigned by default).

**Performance**: hotkey to overlay visible < 150 ms. After the overlay closes, the frame buffers are released;
idle memory should stay close to today's.

## 3. Phase 1 — capture overlay
### Before selecting (hover)
- The window or UI element under the mouse is highlighted. Scroll wheel moves to the parent/child element;
  Tab switches between window and element detection.
- Magnifier follows the mouse: zoomed pixels, coordinates, color under the cursor. `C` copies the color,
  `Shift` cycles HEX / RGB / HSL.
- Click takes the highlighted rectangle; drag draws a new selection. `Ctrl+A` selects the current monitor,
  again for all monitors. `R` reuses the last region; `,` `.` step through earlier captures.
- `Esc` or right-click cancels.

### Selected (toolbar shown)
- Eight handles resize, dragging inside moves. Arrow keys move 1 px, `Ctrl`+arrow grows, `Shift`+arrow shrinks.
- Size label above the selection (`1280 × 720`).
- Toolbar docks below the selection; above it if there is no room; inside it as a last resort.
  - Tools: rectangle, ellipse, arrow, line, pen, highlighter, text, step number, mosaic, blur.
  - Actions: undo, redo, copy, save, pin (disabled until phase 2), cancel.
- Style bar per tool: color (6 presets + custom), stroke width, font size, mosaic block size.
- Keys: `Ctrl+Z` / `Ctrl+Y`; `Enter` or double-click copies and closes; `Ctrl+S` save as (dialog);
  `Ctrl+Shift+S` quick save to the default folder (`Pictures\ClipNest`); `Ctrl+T` pin (phase 2).
- Right-click inside the selection drops the current tool (back to move/resize).

### Annotation details
- Drawn shapes can be selected, moved, restyled and deleted (`Delete`).
- `Shift` locks arrows/lines to 45° and makes squares/circles.
- Step numbers start at 1 and renumber when one is deleted.
- Text tool: click and type, IME supported, `Ctrl+Enter` finishes.
- Mosaic and blur are applied to the original pixels on export — not reversible in the output file.

### Multi-monitor
Selections may span monitors. The exported image keeps each monitor's native pixels; monitors with different
scaling are joined in physical pixels without resampling.

## 4. Phase 2 — pins + OCR
- **Pin window**: borderless, topmost, shadow; thin border on hover. Scroll zooms (10% steps, `Alt` 1%),
  `Ctrl`+scroll changes opacity, middle click resets size. `1`–`4` rotate/flip, `Esc` or double-click closes,
  `Ctrl+C` copies. Context menu: save, copy, click-through, thumbnail mode, copy text (OCR); "ask AI" and
  "translate" join it in phase 3.
- **Click-through**: global hotkey; the pin turns semi-transparent and clicks go to the window below.
- **Restore**: `F3` with nothing pinnable on the clipboard restores the last closed pin (last 10 kept in memory).
- **Pin anything**: `F3` pins the current clipboard. Text, colors and links are rendered as card-style images.
  Any history card can be pinned from the panel ("Pin to screen") — ClipNest's own twist.
- **Selectable text**: after a pin opens, OCR runs in the background (Windows OCR, keeping line boxes);
  drag to select text on the pin, `Ctrl+C` copies it. `OcrService` gains a variant that returns lines with
  bounding boxes.
- **QR codes**: decoded during OCR with ZXing.Net; a found link shows as a chip on the pin.
- **Auto-redact**: overlay toolbar button; OCR finds emails, phone numbers, ID numbers and secrets (reusing
  `SecretDetector`) and mosaics them in one step.

## 5. Phase 3 — AI
- **Settings**: base URL, key, model, "model accepts images" (a Test button detects it). Key stored with DPAPI
  (current user only). AI entry points are hidden until configured.
- **Client**: `HttpClient` + `System.Text.Json` source generation (AOT), `/chat/completions` with SSE
  streaming, 60 s timeout, cancellable.
- **Ask AI about a screenshot**: from the overlay toolbar and the pin menu. WinUI chat window: thumbnail on the
  left, conversation on the right, streamed answers, follow-up questions, Markdown and code blocks with copy.
  Vision model → send the image; otherwise OCR first and send the text.
- **In-place translation**:
  1. OCR → lines with boxes.
  2. Group lines into paragraphs; send them numbered, ask for a JSON array with the same numbers back.
  3. On the image, cover each source line with its estimated background color and draw the translation in a
     font size fitted to the box.
  4. Preview window: toggle original/translation; copy, save, pin. Target language defaults to Chinese, or
     English when the source is Chinese.
- **Privacy**: first use shows a notice that the image or text goes to the configured service.

## 6. Phase 4 — scrolling screenshots
After selecting, "Scroll capture" sends wheel events (or the user scrolls by hand), compares consecutive frames
to find the overlap and stitches them; the result opens in the normal annotation flow.

## 7. Settings (new "Screenshot" page)
Hotkeys (capture, pin, click-through); default folder and file name pattern (`ClipNest_yyyyMMdd_HHmmss`);
PNG or JPG; add screenshots to history; capture the mouse cursor; magnifier size; AI endpoint/key/model/test
and default translation language.

## 8. Error handling
- Grab fails (secure desktop: UAC prompt, lock screen): show nothing, log it.
- UI Automation slow or failing: fall back to window detection silently.
- OCR unavailable (no language pack): OCR features greyed out with a tip naming the pack to install.
- AI errors (bad key, network, rate limit, model rejects images): plain message in the chat window with Retry.
- Save fails (permission, disk full): error message; the overlay stays open so nothing is lost.

## 9. Testing
- **Core**: selection math (nudge, resize, clamp, cross-monitor coordinates), annotation undo/redo and
  renumbering, translation line matching, background color estimation.
- **Platform**: `BitBlt` grab size, D2D offscreen render + pixel checks, OCR line boxes, DPAPI round trip,
  streamed AI response parsing against a fake HTTP server.
- **CI smoke test** (AOT build): open the overlay on a fixed screenshot, select, draw two shapes, export, compare
  to a reference image; record hotkey-to-overlay time.
- **By hand** before each phase merges: a real multi-monitor desktop with mixed scaling.
