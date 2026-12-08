# Notes for certification（认证备注）

> 用法（中文）：把下面 “---” 之间的英文正文粘贴到 Partner Center → Submission options → **Notes for certification**。提交前把日期改成当天，并确认 `risks.md` 中 R1（AI 举报入口）、R2（隐藏管理员模式）、R3（StartupTask）、R4（隐藏检查更新）已经完成，否则正文里的描述会与实际不符。
>
> 依据：Microsoft Learn “Manage submission options” 建议写清楚 **隐藏功能的进入方式、需要的账号、外部服务、提交日期**，并保持简洁 —— “A real person will read these notes”。

---

```
Date of these notes: 2026-MM-DD

Thank you for reviewing ClipNest.

WHAT IT IS
ClipNest is a clipboard manager for Windows (WinUI 3 desktop app, full trust). It keeps a history of what the user copies and adds screenshots, pins and a launcher. It runs in the background with an icon in the notification area (system tray). No account, sign-in or server is needed, and the app does not contain any in-app purchases or ads.

FIRST RUN
On first launch a welcome window explains the main shortcut and lets the user choose the history retention and whether to launch ClipNest at sign-in (startup task, off unless the user turns it on). After closing it, ClipNest keeps running in the tray. Right-click the tray icon for the menu and Settings. Launching ClipNest again from Start opens the panel.

HOW TO TEST THE MAIN FEATURES
1. Copy some text, an image (e.g. from a web page) and a file in File Explorer.
2. Press Ctrl+Shift+V. A card panel slides in from the bottom of the screen with the copied items. Type to search. Use the arrow keys and press Enter to paste the selected item into the previously active app (e.g. Notepad). Right-click a card for "Paste as" (text transforms) and "Add to Pinboard".
3. Press F1 to take a screenshot: click a highlighted window or drag a region, then use the toolbar to annotate, copy or save. Press F3 to pin the current clipboard content on top of all windows (Esc closes a pin).
4. Double-tap the Ctrl key to open the launcher. Type an app name (e.g. "notepad"), "=2+3" for the calculator, or ">" to list commands.
5. Press Ctrl+Shift+C to open Paste Stack: copy several texts, then press Ctrl+V repeatedly in another app to paste them in order.
6. In any app's Open or Save dialog (e.g. Notepad > File > Open), a small bar lists folders currently open in File Explorer; clicking one navigates the dialog there. It can be turned off in Settings > Launcher.
All shortcuts can be changed in Settings > Shortcuts.

IMPORTANT: WINDOWS ARE HIDDEN FROM SCREEN CAPTURE BY DEFAULT
To protect clipboard contents, ClipNest windows are excluded from screenshots, recordings and screen sharing by default (SetWindowDisplayAffinity with WDA_EXCLUDEFROMCAPTURE). If you capture the screen to document a test, ClipNest's own windows will appear empty or missing even though they are visible on the monitor. To capture them, turn off Settings > Privacy > "Hide from screen capture".

AI FEATURES ARE OPTIONAL AND NEED THE USER'S OWN API KEY
ClipNest contains optional live generative AI features ("Ask AI" about a screenshot, "Translate" a screenshot in place, and AI answers in the launcher). They are off by default. ClipNest does not provide an AI service or any key. They only work after the user enters the base URL and their own API key of an OpenAI-compatible service in Settings > AI. Before anything is sent for the first time, ClipNest shows a consent dialog naming the service address. All other features are fully usable without AI, so AI is not needed to test the app. Every AI answer has a "Report content" link that opens our public issue tracker so users can report inappropriate AI output; the same contact is in the privacy policy. If you want to test AI, any OpenAI-compatible endpoint works, including a local Ollama server (http://localhost:11434/v1, no key needed).

WHY THE APP USES A LOW-LEVEL KEYBOARD HOOK
ClipNest uses SetWindowsHookEx(WH_KEYBOARD_LL) only to detect its own shortcuts that RegisterHotKey cannot express:
- double-tapping Ctrl to open the launcher (on by default; can be turned off in Settings > Launcher; the hook never blocks keys);
- detecting Ctrl+V while Paste Stack is open, to advance to the next item (installed only while Paste Stack is open);
- optional: opening ClipNest with Win+V instead of the Windows clipboard history. This is OFF by default and only turned on by the user in Settings > Shortcuts > "Open with Win+V"; turning it off removes the hook and gives Win+V back to Windows immediately.
Key events are evaluated in memory to recognize these shortcuts and are never logged, stored or transmitted. This is described in the privacy policy (section "Keyboard input").

OTHER BEHAVIOR TESTERS MAY NOTICE
- Pasting is done by putting the item on the clipboard and sending Ctrl+V to the previously active window with SendInput.
- When a web link is copied, ClipNest fetches that page's title to show it on the card. This can be turned off in Settings > General > "Fetch link titles" and is disclosed in the privacy policy.
- Launcher commands such as Lock, Sleep, Sign out, Restart and Shut down act only when the user picks them; Sign out, Restart and Shut down ask for confirmation first.
- Optional local integrations: if the third-party file search tool "Everything" or the file manager "Directory Opus" is installed, ClipNest talks to it locally (documented WM_COPYDATA / dopusrt command). Neither is required.
- Updates come from the Microsoft Store; the Store build has no self-update or download feature.
- The app does not require administrator rights, does not install drivers or services, and does not change system settings.

DATA AND UNINSTALL
All data (history database, images, settings, logs) is stored in the app's local data folder and is removed when the app is uninstalled. Privacy policy: https://tsix2019.github.io/ClipNest/privacy.html
Source code (MIT): https://github.com/tsix2019/ClipNest

Contact for questions about this submission: https://github.com/tsix2019/ClipNest/issues
```

---

## 写作依据与待确认项（中文，不要粘贴）

- “Report content” 链接、隐藏管理员模式、StartupTask、去掉更新检查：对应 `risks.md` 的 R1–R4，**完成后**正文才准确。
- “windows ... removed when the app is uninstalled”：只有数据真的写在包的私有位置时才成立，见 `risks.md` R6。如果你决定继续使用真实的 `%LocalAppData%\ClipNest`，把这句改为 “stored in %LocalAppData%\ClipNest”，并在隐私政策里同步说明。
- 设置项位置已核对：“Fetch link titles” 在 General 页（`SettingsWindow.xaml:96`），“Open with Win+V” 在 Shortcuts 页（:138），文件对话框跳转和双击 Ctrl 在 Launcher 页（:212、:223），“Hide from screen capture” 在 Privacy 页（:336）。
- 测试员通常在干净的 Windows 虚拟机上测试，可能没有 Everything / Directory Opus / Ollama，这些都写成了 “可选”，不会影响结论。
- `http://localhost:11434/v1` 是 Ollama 的默认 OpenAI 兼容地址，测试员机器上一般不会有；写上只是提供一个不需要密钥的测试途径。如不想让测试员碰 AI，可删掉最后一句。
