<p align="center">
  <b>English</b> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <a href="README.es.md">Español</a> · <a href="README.pt-BR.md">Português</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.ru.md">Русский</a>
</p>

<p align="center">
  <img src="macos/Resources/AppIcon.png" width="112" alt="OpenTypeless">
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
  <a href="#install">Install</a> · <a href="#get-started">Get started</a> · <a href="#features">Features</a> · <a href="#privacy">Privacy</a> · <a href="docs/FAQ.md">FAQ</a> · <a href="docs/DEVELOPMENT.md">Build from source</a>
</p>

<p align="center">
  <img src="docs/images/recording.png" width="420" alt="The recording capsule, with your words previewed above it">
</p>

<table>
  <tr>
    <td width="50%" align="center"><img src="docs/images/home.png" alt="Home on macOS: time saved, words, spend and activity"><br><sub>Home on macOS</sub></td>
    <td width="50%" align="center"><img src="docs/images/home-windows.png" alt="Home on Windows: the same page in the Windows look"><br><sub>Home on Windows</sub></td>
  </tr>
</table>

## Why OpenTypeless

Most voice-typing apps handle a sentence fine and fall apart on a two-minute ramble: timeouts, empty results, lost text. OpenTypeless is built for exactly that.

| | |
|---|---|
| 🎙️ **Talk as long as you like** | Audio is cut at your pauses and transcribed while you speak, so even a long dictation is ready moments after you let go. |
| 🛟 **Never lose a word** | Each segment retries on its own, a slow model gets a backup, and every recording is saved so a failed one can be retried. |
| ✍️ **Reads like you typed it** | Fillers and false starts disappear, “Wednesday, no, Thursday” becomes Thursday, and lists become lists. Your wording, numbers and languages stay. |
| 🔑 **Bring your own key** | OpenRouter, OpenAI, Groq, Gemini, Anthropic, DeepSeek and more, or local models with Ollama and LM Studio. No account, no server of its own. |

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
4. **Dictate.** Hold the shortcut, talk, and let go. The text appears at your cursor.

<p align="center">
  <img src="docs/images/onboarding.png" width="560" alt="The welcome guide: choose a provider and paste a key, or use on-device recognition">
</p>

> [!TIP]
> On macOS, set **System Settings → Keyboard → “Press 🌐 key to”** to **Do Nothing**, so tapping Fn doesn't open the emoji picker.

### Shortcuts

| To | macOS | Windows |
|---|---|---|
| Dictate | Hold **Fn** | Hold **Right Alt** |
| Keep going hands-free | Tap **Fn** | Tap **Right Alt** |
| Translate as you speak | Add **Shift** | Add **Shift** |
| Edit the selected text by voice | Add **Control (⌃)** | Add **Ctrl** |
| Ask a question | Hold the key you set | Hold the key you set |
| Use a mode of your own | Hold the key you set | Hold the key you set |
| Dictate with the mouse | Hold or click the button you set | Hold or click the button you set |
| Cancel | **Esc** | **Esc** |

Any key or combination works; change it on the Keys & modes page. A mouse button works beside it: a side, middle or thumb button of any mouse, an MX Master's too, through its receiver or Bluetooth.

## Features

<p align="center">
  <img src="docs/images/menu-bar.png" height="460" alt="The menu-bar panel on macOS: how to dictate, quick toggles and recent dictations">
  <img src="docs/images/tray-windows.png" height="460" alt="The tray panel on Windows: how to dictate, quick toggles and recent dictations">
</p>

**Speak**
- **Translate as you speak.** Your words come out in the language you picked.
- **Edit by voice.** Select text and say “make it more formal” or “turn this into a list”.
- **Ask.** Hold its key and ask, about the selected text if you like; the answer opens on a card.
- **Modes of your own.** Write an instruction, such as “reply as an email”, and give it a key, the apps it runs in, the selection or clipboard as context, and its own model.
- **Live preview (beta).** See your words above the capsule while you talk.
- **On-device, no key needed.** Speech-to-text can run on your computer instead: free, offline and private, a little less accurate than cloud models. It also takes over when you're offline.

**Clean up**
- **Clean-up your way.** Off, Light, Standard or Polished, preset for chat, mail and code apps. Per app you can also press Return after inserting, as in Slack.
- **Vocabulary that learns.** Add names and jargon; words you correct after pasting are learned automatically.
- **Learns how you write (optional).** Your punctuation and tone, learned from your dictations and edits into a short note you can edit.
- **Snippets.** Say “my email” and your saved text goes in, word for word. `{date}`, `{time}`, `{clipboard}` and `{cursor}` fill themselves in.
- **Redo.** Clean up a past dictation again, or run a mode on it. Earlier versions are kept.

**Keep track**
- **History and files.** Every dictation is searchable, exportable and can be played back, and audio or video files can be transcribed too.
- **Subtitles and timestamps.** Save a transcribed file as SRT or VTT, or as text with timestamps.
- **Scratchpad.** A notepad to dictate into, where a dictation with nowhere to go is kept too.
- **Know your spend.** Words, time saved and cost on the Home page, with an optional monthly limit.
- **Sync folder.** Your words, snippets, modes and settings stay the same on every computer that shares a folder such as iCloud Drive or OneDrive. API keys never go in.
- **Links.** `opentypeless://` links start a dictation, redo the last one or open a page, from Shortcuts, a launcher or a script.
- **Nine languages, automatic updates.** English, 简体中文, 日本語, 한국어, Español, Português, Français, Deutsch, Русский.

<table>
  <tr>
    <td width="50%" align="center"><img src="docs/images/history.png" alt="History on macOS: what clean-up changed in a dictation"><br><sub>History: what clean-up changed in a dictation</sub></td>
    <td width="50%" align="center"><img src="docs/images/history-windows.png" alt="History on Windows: every dictation, searchable"><br><sub>History on Windows: every dictation, searchable</sub></td>
  </tr>
  <tr>
    <td width="50%" align="center"><img src="docs/images/models.png" alt="AI providers: a provider and model for each step"><br><sub>AI providers: a provider and model for each step</sub></td>
    <td width="50%" align="center"><img src="docs/images/vocabulary.png" alt="Style: how clean-up writes your text"><br><sub>Style: how clean-up writes your text</sub></td>
  </tr>
</table>

<sub>Pictures without a platform are from macOS. Windows has the same pages.</sub>

## Privacy

- **Only to your providers.** Audio and text go only to the providers you set up. Besides that, the app only checks GitHub for updates once a day and downloads OpenRouter's public price list. Live preview on Windows uses Windows speech recognition, which follows its own online setting.
- **Stays on your computer.** Keys, settings and history stay local. Recordings are kept for a month by default; you choose how long.
- **Hands off sensitive text.** Password fields are never read. Using the text around your cursor to spell names is off unless you turn it on.

<details>
<summary><b>What the log keeps</b></summary>

OpenTypeless keeps a log on your computer (a file a day in the `logs` folder, kept for 7 days, at most 5 MB a day) of what happened: timings, error codes and settings by name, never what you said, your clipboard or your keys. The log isn't sent anywhere; **Copy diagnostics** in General → About & diagnostics puts a report on your clipboard for you to paste into a bug report if you choose.

</details>

## Development

Two native apps in one repository, with the same pipeline, clean-up prompt and settings:

- [`macos/`](macos): Swift / SwiftUI
- [`windows/`](windows): C# / WinUI 3

See [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) to build and test them, and [docs/DESIGN.md](docs/DESIGN.md) for how they work.

## Acknowledgements

Inspired by Typeless. Mouse buttons come from [MasterKey](https://github.com/Tyler913/MasterKey), with ideas from [OpenWhispr](https://github.com/OpenWhispr/openwhispr) and [LinearMouse](https://github.com/linearmouse/linearmouse). The system-integration approach learned from the open-source [VoiceInk](https://github.com/Beingpax/VoiceInk), [OpenLess](https://github.com/Open-Less/openless) and [OpenTypeless (tover0314-w)](https://github.com/tover0314-w/opentypeless). This project is independent and not affiliated with any of them. On-device recognition on Windows runs [SenseVoice Small](https://github.com/FunAudioLLM/SenseVoice) (FunASR Model License) with [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache-2.0).

## License

[MIT](LICENSE)
