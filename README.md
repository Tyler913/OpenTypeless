<p align="center">
  <b>English</b> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <a href="README.es.md">Español</a> · <a href="README.pt-BR.md">Português</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.ru.md">Русский</a>
</p>

<p align="center">
  <img src="macos/Resources/AppIcon.png" width="96" alt="OpenTypeless">
</p>

<h1 align="center">OpenTypeless</h1>

<p align="center">
  <b>Hold a key, talk, and get clean text at your cursor.</b><br>
  Native voice typing for macOS and Windows, built for long dictation.
</p>

<p align="center">
  <a href="https://github.com/Tyler913/OpenTypeless/releases/latest"><img src="https://img.shields.io/github/v/release/Tyler913/OpenTypeless?label=download" alt="Latest release"></a>
  <img src="https://img.shields.io/badge/macOS-26%2B-black" alt="macOS 26 or later">
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4" alt="Windows 10 or 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="MIT license"></a>
</p>

<p align="center">
  <a href="#install">Install</a> · <a href="#get-started">Get started</a> · <a href="docs/FEATURES.md">Features</a> · <a href="#privacy">Privacy</a> · <a href="docs/FAQ.md">FAQ</a> · <a href="docs/DEVELOPMENT.md">Build from source</a>
</p>

<p align="center">
  <img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/en/hero.webp" width="100%" alt="Home on macOS and Windows, with the recording capsule above">
</p>

<table>
  <tr>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/en/long.webp" width="100%" alt="Ramble on. It keeps up."><br>Transcribed while you talk, so even a long dictation is ready moments after you let go. Every recording is saved, so a failed one can be retried.</td>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/en/clean.webp" width="100%" alt="Say it messy. Read it clean."><br>Fillers and false starts disappear, “Thursday, no, Friday” becomes Friday, and lists become lists. Your wording, numbers and languages stay.</td>
  </tr>
  <tr>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/en/voice.webp" width="100%" alt="Ask, edit, translate. Just say so."><br>Select text and say “make it more formal”. Ask, and the answer opens on a card. Speak one language, write another.</td>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/en/keys.webp" width="100%" alt="Your key. Your models."><br>OpenRouter, OpenAI, Groq, Gemini, Anthropic and more, or models on your own computer, free and offline. No account, no server of its own.</td>
  </tr>
</table>

<p align="center">
  <img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/en/both.webp" width="100%" alt="Pages of both apps, light and dark"><br>
  Two native apps with the same pages and the same features.
</p>

## Install

| | macOS | Windows |
|---|---|---|
| **Needs** | macOS 26 or later, Apple silicon or Intel | Windows 10 (2004 or later) or 11, x64 or ARM64 |
| **Get it** | `brew install --cask tyler913/tap/opentypeless`, or the `.dmg` from [Releases](https://github.com/Tyler913/OpenTypeless/releases/latest) | `OpenTypeless-<version>-windows-x64-setup.exe` from [Releases](https://github.com/Tyler913/OpenTypeless/releases/latest) |
| **Which file** | `arm64` for Apple silicon, `x64` for Intel | `x64`, or `arm64` for Windows on ARM; the `.zip` is portable |

After that, the app updates itself.

<details>
<summary><b>macOS says the app “is damaged” or can't be opened</b></summary>

The app isn't notarized by Apple. Drag it into Applications, then run this once:

```bash
xattr -dr com.apple.quarantine /Applications/OpenTypeless.app
```

</details>

<details>
<summary><b>Windows shows SmartScreen</b></summary>

Click **More info → Run anyway**. The installer needs no administrator rights.

</details>

## Get started

1. **Open OpenTypeless.** It lives in the menu bar (macOS) or the notification area (Windows).
2. **Add a key.** The welcome guide asks for one. [OpenRouter](https://openrouter.ai/keys) is the easiest: one key covers everything. Or choose **Use on-device recognition** to start with no key at all.
3. **Allow access.** On macOS, allow **Microphone** and **Accessibility** when asked.
4. **Dictate.** Hold **Fn** (macOS) or **Right Alt** (Windows), talk, and let go. The text appears at your cursor.

> [!TIP]
> On macOS, set **System Settings → Keyboard → “Press 🌐 key to”** to **Do Nothing**, so tapping Fn doesn't open the emoji picker.

## Privacy

- **Only to your providers.** Audio and text go only to the providers you set up. Besides that, the app only checks GitHub for updates once a day and downloads OpenRouter's public price list. Live preview on Windows uses Windows speech recognition, which follows its own online setting.
- **Stays on your computer.** Keys, settings and history stay local. Recordings are kept for a month by default; you choose how long.
- **Hands off sensitive text.** Password fields are never read. Using the text around your cursor to spell names is off unless you turn it on.

## Development

- [`macos/`](macos): Swift / SwiftUI
- [`windows/`](windows): C# / WinUI 3

See [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) to build and test them, and [docs/DESIGN.md](docs/DESIGN.md) for how they work.

## Acknowledgements

Inspired by Typeless. Mouse buttons come from [MasterKey](https://github.com/Tyler913/MasterKey), with ideas from [OpenWhispr](https://github.com/OpenWhispr/openwhispr) and [LinearMouse](https://github.com/linearmouse/linearmouse). The system-integration approach learned from the open-source [VoiceInk](https://github.com/Beingpax/VoiceInk), [OpenLess](https://github.com/Open-Less/openless) and [OpenTypeless (tover0314-w)](https://github.com/tover0314-w/opentypeless). This project is independent and not affiliated with any of them. On-device recognition on Windows runs [SenseVoice Small](https://github.com/FunAudioLLM/SenseVoice) (FunASR Model License) with [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache-2.0).

## License

[MIT](LICENSE)
