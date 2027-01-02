# FAQ

Short answers to what people run into. For installing, see the [README](../README.md#install).

### macOS says the app "is damaged" or can't be opened

The app isn't notarized by Apple, so macOS blocks a downloaded copy the first time. Run this once:

```bash
xattr -dr com.apple.quarantine /Applications/OpenTypeless.app
```

### Why does it need macOS 26?

The app is built for macOS 26 only. On-device recognition uses Apple's SpeechAnalyzer and the recording capsule uses Liquid Glass, both new in macOS 26.

### Windows shows a SmartScreen warning

The installer isn't code-signed. Click **More info → Run anyway**. No administrator rights are needed.

### Tapping Fn opens the emoji picker (macOS)

Set **System Settings → Keyboard → "Press 🌐 key to"** to **Do Nothing**. Or pick another shortcut under **Modes → Keys**.

### Right Alt types characters on my German or French keyboard (Windows)

On those layouts Right Alt is AltGr, which types characters such as @ and €. If you need it for typing, pick another shortcut under **Modes → Keys**.

### Dictating with a mouse button

Open **Modes → Keys** (at the foot of the list), click **Record** beside **Mouse button** and press the button. Hold it to talk, or click it to start and again to stop. The keyboard shortcut keeps working. If nothing happens while recording:

- **Logitech with Logi Options+:** set the button to **Do nothing** there. The thumb and wheel mode buttons of an MX Master work too, through the receiver or Bluetooth. On macOS, Bluetooth asks for permission once.
- **Razer, ROG, Lenovo and others:** side buttons that act as Back, Forward or the middle button work as they are. If the button types a number or runs a macro, set it to a key such as **F13** in the mouse's software, then record it.
- Quit other tools that take the same button, such as MasterKey: this app now does its job.

### Nothing was pasted in this app

If the cursor isn't in a text field, or another app came to the front, the text goes on the clipboard and into the **Scratchpad** instead, so it is kept. From the menu-bar or tray panel you can also use **Paste last dictation**. Every dictation is in **History** too.

### Can it update by itself?

Yes, if you turn on **Settings → General → Updates → Install automatically**. It's off at first. A new version then installs once it has been out for a day: soon after you log in, or when nobody has used the computer for 30 minutes. No window opens, and it never installs while you dictate, while a file is being transcribed, or while one of the app's windows is open.

### What leaves my computer?

- Your audio and text go only to the providers you set up. With on-device recognition, speech-to-text stays on your computer.
- The app checks GitHub for updates once a day (and again just before installing one by itself, if you turned that on) and downloads OpenRouter's public price list.
- Live preview on Windows uses Windows speech recognition, which follows its own online setting.
- On-device recognition needs a speech model, downloaded once: by macOS from Apple, or on Windows from Hugging Face.
- There is no OpenTypeless account or server.

### How much does it cost?

The app is free (MIT). You pay your provider for what you use, with your own key. Home shows an estimate of this month's spend. You can set a monthly limit on the **AI providers** page: it reminds you at 80% and at 100%, but never stops dictation. On-device recognition costs nothing.

### Where are my keys, recordings and logs?

Recordings, history, settings and logs are in one folder (on Windows, keys are not: see below):

- macOS: `~/Library/Application Support/OpenTypeless`
- Windows: `%LOCALAPPDATA%\OpenTypeless`

Recordings are kept for a month by default; change it on the History page. Keys are in `credentials.json` (readable only by you) on macOS, and in Windows Credential Manager on Windows. The log is a file a day in the `logs` folder, kept for 7 days and at most 5 MB a day: timings, error codes and settings by name, never what you said.

The `backups` folder there has the last seven copies of your settings, words, snippets and modes, made by the app on days when something changed and before an update, without your keys. To go back to one, choose it with **Import** under **Settings file** on the General page.

### How do I report a problem?

Open Settings → General → About & diagnostics and click **Copy diagnostics**. It copies your settings, recent timings and the end of the log, with no dictated text and no keys. Paste it into a [new issue](https://github.com/Tyler913/OpenTypeless/issues/new).
