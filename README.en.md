<p align="center"><img src="src/ClipNest.App/Assets/Logo.png" width="96" alt="ClipNest" /></p>

<h1 align="center">ClipNest</h1>

<p align="center">
  <b>Everything you copy, kept in one beautiful drawer.</b><br/>
  Clipboard history, screenshots, pins and a launcher for Windows, in one small app.
</p>

<p align="center">
  <a href="https://tsix2019.github.io/ClipNest/">Website</a> ·
  <a href="../../releases/latest">Download</a> ·
  <a href="https://tsix2019.github.io/ClipNest/privacy.html">Privacy policy</a> ·
  <a href="README.md">中文</a>
</p>

<p align="center">
  <a href="https://get.microsoft.com/installer/download/9p7lz8nsx45f?referrer=appbadge" target="_self"><img src="https://get.microsoft.com/images/en-us%20dark.svg" width="200" alt="Get it from Microsoft Store" /></a>
</p>

<p align="center"><img src="docs/images/hero-light.webp" alt="The ClipNest panel" /></p>

Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>V</kbd> and a card panel slides up from the bottom of the screen with everything you copied recently: text, images, files, links and colors. Pick one with the arrow keys, press <kbd>Enter</kbd>, and it is pasted into the app you were using.

- **Free, open source, no ads**, no account.
- **Light**: about 28 MB to download, about 20 MB of memory in the background, no CPU while idle.
- **Your data stays on your PC.** Nothing is sent to the developer.

## What it does

<p align="center"><img src="docs/images/capture.webp" alt="Screenshot and annotation" /></p>
<p align="center"><img src="docs/images/launcher.webp" alt="Launcher" /></p>

- **Find anything you copied.** Every kind of content gets its own card: code in a monospace font, colors as swatches, images as thumbnails, files with their real icons, links with the page title. Just start typing to search, including text inside images. <kbd>Space</kbd> opens a large preview.
- **Paste as…** Right-click a card to paste a changed version, with a preview: change case, clean up whitespace, sort lines, format JSON, encode URLs or Base64, convert colors, paste the text found in an image, or paste just a file's path.
- **Pinboards.** Colored collections that never expire. Drag cards in, or write your own snippets (addresses, signatures, reply templates). `{date}` and `{time}` are filled in when you paste.
- **Paste Stack.** <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>C</kbd>, copy several things, then press <kbd>Ctrl</kbd>+<kbd>V</kbd> repeatedly to paste them in order. Great for filling in forms.
- **Screenshots.** <kbd>F1</kbd>, click a highlighted window or drag a region, then annotate with shapes, arrows, text, step numbers, mosaic and blur. One click hides phone numbers, emails and card numbers. Scrolling screenshots and GIF recording are built in.
- **Pins.** Keep a screenshot or the clipboard (<kbd>F3</kbd>) floating on top of everything, and select the text on it to copy.
- **Launcher.** Double-tap <kbd>Ctrl</kbd> and type to open apps, find files (faster with [Everything](https://www.voidtools.com/)), search your clipboard history, calculate (`=`) or run commands (`>`).
- **Dialog jump.** In any Open / Save dialog, a bar lists the folders you have open in Explorer. Click one to jump there.
- **AI, optional.** If you have an API key for an OpenAI-compatible service (OpenAI, DeepSeek, Qwen, Kimi, local Ollama…), ask questions about a screenshot or translate it in place. In-place translation can also skip AI: pick Microsoft Translator (Azure), DeepL, Google Cloud Translation, Baidu Translate or Tencent Cloud Machine Translation in Settings → AI → Screenshot translation and enter your own key (each has a free tier); only the recognized text is sent. Without a key, nothing is used, and ClipNest asks before the first time anything is sent.
- **Light and dark themes**, number shortcuts (<kbd>Ctrl</kbd>+<kbd>1</kbd>…<kbd>9</kbd>), and an option to open ClipNest with <kbd>Win</kbd>+<kbd>V</kbd>.
- English and Simplified Chinese.

## Install

Requires Windows 10 1809 or later. Nothing else to install.

- **[Microsoft Store](https://apps.microsoft.com/detail/9p7lz8nsx45f)** (recommended: automatic updates, no SmartScreen warning).
- **[Releases](../../releases/latest)**: pick `x64` for Intel / AMD PCs or `arm64` for ARM PCs.
  - `ClipNest-Setup-win-x64.exe`: **recommended** installer, no admin rights needed.
  - `ClipNest-win-x64.zip`: portable, unzip and run `ClipNest.exe`.
  - `ClipNest-win-x64.msi`: for IT deployment.

[Code signing policy](https://tsix2019.github.io/ClipNest/code-signing.html): Free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org).

## Shortcuts

| Action | Keys |
|---|---|
| Open the clipboard panel | <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>V</kbd> |
| Screenshot | <kbd>F1</kbd> |
| Pin the clipboard to the screen | <kbd>F3</kbd> |
| Launcher | Double-tap <kbd>Ctrl</kbd> |
| Paste Stack | <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>C</kbd> |
| Paste / paste as plain text | <kbd>Enter</kbd> / <kbd>Shift</kbd>+<kbd>Enter</kbd> |
| Paste item N | <kbd>Ctrl</kbd>+<kbd>1</kbd>…<kbd>9</kbd> |

Every shortcut can be changed in Settings.

## Privacy

- History, screenshots and settings are stored only on your PC (`%LocalAppData%\ClipNest`). No account, no analytics, no ads, nothing sent to the developer.
- Content marked sensitive by password managers, and text that looks like a key or token, is not recorded. You can exclude apps or pause recording at any time.
- ClipNest goes online only to:
  - **fetch link titles** when you copy a web address (can be turned off in Settings → General);
  - **use AI or a translation service**, only after you set it up and use it, and only with the service you chose (translation services receive just the recognized text);
  - **check for updates**, only when you click the button.

Read the full [privacy policy](https://tsix2019.github.io/ClipNest/privacy.html).

## FAQ

<details>
<summary><b>Windows SmartScreen or my antivirus warns about the download</b></summary>

SmartScreen may warn about a new release until enough people have downloaded it. Click **More info → Run anyway**. The source code is fully open, and installing from the Microsoft Store avoids the warning.

</details>

<details>
<summary><b>Pasting doesn't work in windows running as administrator</b></summary>

Windows doesn't let normal apps send keys to elevated windows. Turn on "Run as administrator" in Settings → Shortcuts.

</details>

<details>
<summary><b>How do I uninstall completely?</b></summary>

Uninstall ClipNest from Windows Settings → Apps. To remove your history too, delete `%LocalAppData%\ClipNest`.

</details>

## Feedback and support

- Found a bug or have an idea? Open an [issue](../../issues).
- Enjoying ClipNest? Star the project or [support the developer](https://tsix2019.github.io/ClipNest/#sponsor) (WeChat Pay / Alipay). Sponsoring is voluntary and unlocks nothing.

## Credits and license

Inspired by [Ditto](https://github.com/sabrogden/Ditto), [CopyQ](https://github.com/hluk/CopyQ), [Maccy](https://github.com/p0deje/Maccy), [EcoPaste](https://github.com/EcoPasteHub/EcoPaste), [PasteBar](https://github.com/PasteBar/PasteBarApp) and [PowerToys](https://github.com/microsoft/PowerToys).

ClipNest is released under the [MIT license](LICENSE). To build it yourself or contribute, see [CONTRIBUTING.md](CONTRIBUTING.md).
