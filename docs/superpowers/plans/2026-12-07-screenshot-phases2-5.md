# Screenshots phases 2–5 — what was built

Date: 2026-12-07. Follows `docs/superpowers/specs/2026-12-07-screenshot-design.md` and the phase 1 plan
(`2026-12-07-screenshot-phase1.md`). Built in one go while the user was away; decisions below were taken by looking at
how PixPin, Snipaste and ShareX handle the same thing (see the research doc).

## Phase 2 — pins + OCR
- `Platform/Capture/PinWindow.cs`: native layered topmost window (drop shadow). Drag moves it (title-bar drag), the wheel
  zooms around the pointer (Alt: 1%), Ctrl+wheel sets opacity, middle click resets, 1–4 rotate/flip, Esc or
  double-click closes, right-click menu (copy image/text, save, open QR, AI entries, zoom 100%, rotate, flip,
  thumbnail, click-through, close, close all).
- `App/Capture/PinManager.cs`: pins from captures (exact position), F3 (clipboard image / text / color / image file /
  file list; nothing usable → restore the last closed pin), history cards ("Pin to screen" in the card menu). Keeps the
  last 10 closed pins. Each new pin gets OCR (word boxes) and QR detection in the background.
- Text on pins: drag across words to select, Ctrl+C / Ctrl+A. Disabled after rotate/flip/thumbnail.
- `Core/Capture/OcrText.cs`: word model, CJK-aware joining, word ranges, sensitive-text finder (email, phone, Chinese
  ID, bank card, credential via `SecretDetector`). Auto-redact in the capture toolbar uses it (one undo step).
- QR: ZXing.Net (Apache-2.0).
- Hotkeys: pin F3, click-through (unassigned by default); tray "Pins" submenu.

## Phase 3 — AI
- `Core/Ai/AiProtocol.cs`: OpenAI-compatible request/stream/error parsing with `Utf8JsonWriter`/`JsonDocument` (AOT).
- `Core/Ai/Translation.cs`: paragraph grouping, target language ("auto": Chinese ⇄ English), prompt (numbered items →
  JSON array), tolerant reply parsing (fences, prose, numbered fallback), background colour (median of a ring).
- `Platform/Ai`: `AiClient` (HttpClient, SSE streaming, error classes), `SecretStore` (DPAPI via crypt32),
  `TranslationRenderer` (cover lines with their background, draw the translation fitted to the paragraph box).
- `App/Ai/AiService.cs`: consent once per service address (native Yes/No), translate onto a pin (status chip while
  working; the pin menu switches original/translation), "Ask AI" from the capture toolbar and pin menu.
- `App/Views/AiChatWindow.cs`: image + streamed chat, quick prompts, code blocks with copy, stop/retry. Text-only
  models get the OCR text instead of the image.
- Settings → AI: provider presets (DeepSeek, Qwen, Kimi, Zhipu, OpenAI, Ollama), URL, key, model, vision, translation
  language, connection test (also checks image input when "vision" is on).

## Phase 4 — scrolling screenshots
- `Core/Capture/ScrollStitcher.cs`: row hashes; fixed header/footer = rows equal at the same place in consecutive
  frames; shift = best match of the scrolling band ignoring flat rows (≥ 90% agreement); max 30 000 px.
- `App/Capture/ScrollCaptureService.cs`: frame around the region (click-through edge windows), status bar with
  Done/Cancel, Enter/Esc registered only while running; wheel steps every 450 ms over the region; stops after 3
  unchanged frames or at the maximum height; the user may also scroll by hand.
- **Deviation:** the result is copied (and so added to the history) and shown as a pin scaled to fit the screen,
  instead of opening the annotation overlay (a long image doesn't fit an overlay the size of the screen).

## Phase 5 — recording
- `Platform/Capture/GifWriter.cs`: animated looping GIF with the Windows imaging encoder; repeated frames are merged
  into a longer delay. `App/Capture/GifRecorder.cs`: 10 fps, ≤ 60 s, regions scaled to ≤ 960 px, red frame + timer
  bar, Enter/Esc. The GIF is saved to the screenshot folder and copied as a file.
- **Not done:** MP4. It needs Media Foundation (COM) or Windows.Graphics.Capture + MediaTranscoder, which was too risky
  to write without a local compiler. Left for a later round.

## Still open / to check by hand
- UI Automation element detection (only Win32 child windows today).
- Multi-monitor with mixed scaling, IME text input, Save As dialogs, pins on a real desktop, AI against real services.
- GIF palette quality (the system encoder dithers; a better quantizer could follow).
