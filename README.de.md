<p align="center">
  <a href="README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <a href="README.es.md">Español</a> · <a href="README.pt-BR.md">Português</a> · <a href="README.fr.md">Français</a> · <b>Deutsch</b> · <a href="README.ru.md">Русский</a>
</p>

<p align="center">
  <img src="macos/Resources/AppIcon.png" width="96" alt="OpenTypeless">
</p>

<h1 align="center">OpenTypeless</h1>

<p align="center">
  <b>Taste halten, sprechen, und sauberer Text steht am Cursor.</b><br>
  Native Spracheingabe für macOS und Windows, gebaut für lange Diktate.
</p>

<p align="center">
  <a href="https://github.com/Tyler913/OpenTypeless/releases/latest"><img src="https://img.shields.io/github/v/release/Tyler913/OpenTypeless?label=download" alt="Neueste Version"></a>
  <img src="https://img.shields.io/badge/macOS-26%2B-black" alt="macOS 26 oder neuer">
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4" alt="Windows 10 oder 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="MIT-Lizenz"></a>
</p>

<p align="center">
  <a href="#installation">Installation</a> · <a href="#erste-schritte">Erste Schritte</a> · <a href="docs/FEATURES.md">Funktionen</a> · <a href="#datenschutz">Datenschutz</a> · <a href="docs/FAQ.md">FAQ</a> · <a href="docs/DEVELOPMENT.md">Aus dem Quellcode bauen</a>
</p>

<p align="center">
  <img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/de/hero.webp" width="100%" alt="Die Startseite auf macOS und Windows, darüber die Aufnahmekapsel">
</p>

<table>
  <tr>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/de/long.webp" width="100%" alt="Rede drauflos. Es hält mit."><br>Transkribiert wird schon beim Sprechen, sodass selbst ein langes Diktat kurz nach dem Loslassen fertig ist. Jede Aufnahme wird gespeichert und lässt sich wiederholen.</td>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/de/clean.webp" width="100%" alt="Wirr gesagt. Klar geschrieben."><br>Füllwörter und Neuansätze verschwinden, „Donnerstag, nein, Freitag“ wird zu Freitag, und Listen werden Listen. Deine Worte, Zahlen und Sprachen bleiben.</td>
  </tr>
  <tr>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/de/voice.webp" width="100%" alt="Fragen, ändern, übersetzen. Per Stimme."><br>Text markieren und „mach das förmlicher“ sagen. Etwas fragen, und die Antwort erscheint auf einer Karte. In einer Sprache sprechen, in einer anderen schreiben.</td>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/de/keys.webp" width="100%" alt="Dein Schlüssel. Deine Modelle."><br>OpenRouter, OpenAI, Groq, Gemini, Anthropic und mehr, oder Modelle auf deinem eigenen Rechner, kostenlos und offline. Kein Konto, kein eigener Server.</td>
  </tr>
</table>

<p align="center">
  <img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/de/both.webp" width="100%" alt="Seiten beider Apps, hell und dunkel"><br>
  Zwei native Apps mit denselben Seiten und denselben Funktionen.
</p>

## Installation

| | macOS | Windows |
|---|---|---|
| **Benötigt** | macOS 26 oder neuer, Apple Silicon oder Intel | Windows 10 (2004 oder neuer) oder 11, x64 oder ARM64 |
| **So bekommst du es** | `brew install --cask tyler913/tap/opentypeless`, oder die `.dmg` von [Releases](https://github.com/Tyler913/OpenTypeless/releases/latest) | `OpenTypeless-<version>-windows-x64-setup.exe` von [Releases](https://github.com/Tyler913/OpenTypeless/releases/latest) |
| **Welche Datei** | `arm64` für Apple Silicon, `x64` für Intel | `x64`, oder `arm64` für Windows auf ARM; die `.zip` ist portabel |

Danach aktualisiert sich die App selbst.

<details>
<summary><b>macOS meldet, die App sei „beschädigt“ oder lasse sich nicht öffnen</b></summary>

Die App ist nicht von Apple notarisiert. Ziehe sie in „Programme“ und führe dann einmal Folgendes aus:

```bash
xattr -dr com.apple.quarantine /Applications/OpenTypeless.app
```

</details>

<details>
<summary><b>Windows zeigt SmartScreen</b></summary>

Klicke auf **Weitere Informationen → Trotzdem ausführen**. Die Installation braucht keine Administratorrechte.

</details>

## Erste Schritte

1. **Öffne OpenTypeless.** Es sitzt in der Menüleiste (macOS) bzw. im Infobereich (Windows).
2. **Schlüssel eingeben.** Der Willkommensassistent fragt nach einem API-Schlüssel. [OpenRouter](https://openrouter.ai/keys) ist am einfachsten: Ein Schlüssel deckt alles ab. Oder wähle **Erkennung auf dem Gerät verwenden**, um ganz ohne Schlüssel zu starten.
3. **Zugriff erlauben.** Erlaube auf macOS **Mikrofon** und **Bedienungshilfen**, wenn danach gefragt wird.
4. **Diktieren.** **Fn** (macOS) oder die **rechte Alt-Taste** (Windows) halten, sprechen, loslassen. Der Text erscheint am Cursor.

> [!TIP]
> Stelle auf macOS **Systemeinstellungen → Tastatur → „🌐-Taste drücken für“** auf **Keine Aktion**, damit ein Tippen auf Fn nicht die Emoji-Auswahl öffnet.

## Datenschutz

- **Nur an deine Anbieter.** Audio und Text gehen nur an die Anbieter, die du einrichtest. Sonst prüft die App nur einmal täglich bei GitHub auf Updates und lädt die öffentliche Preisliste von OpenRouter. Die Live-Vorschau unter Windows nutzt die Windows-Spracherkennung, die ihrer eigenen Online-Einstellung folgt.
- **Bleibt auf deinem Computer.** Schlüssel, Einstellungen und Verlauf bleiben lokal. Aufnahmen werden standardmäßig einen Monat aufbewahrt; wie lange, entscheidest du.
- **Finger weg von sensiblem Text.** Passwortfelder werden nie gelesen. Den Text um den Cursor zum Schreiben von Namen zu nutzen ist aus, bis du es einschaltest.

## Entwicklung

- [`macos/`](macos): Swift / SwiftUI
- [`windows/`](windows): C# / WinUI 3

Bauen und Testen: [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md); wie sie funktionieren: [docs/DESIGN.md](docs/DESIGN.md).

## Danksagung

Inspiriert von Typeless. Die Maustasten stammen aus [MasterKey](https://github.com/Tyler913/MasterKey), mit Ideen von [OpenWhispr](https://github.com/OpenWhispr/openwhispr) und [LinearMouse](https://github.com/linearmouse/linearmouse). Der Ansatz für die Systemintegration stammt aus den Open-Source-Projekten [VoiceInk](https://github.com/Beingpax/VoiceInk), [OpenLess](https://github.com/Open-Less/openless) und [OpenTypeless (tover0314-w)](https://github.com/tover0314-w/opentypeless). Dieses Projekt ist unabhängig und mit keinem davon verbunden. Die Erkennung auf dem Gerät unter Windows nutzt [SenseVoice Small](https://github.com/FunAudioLLM/SenseVoice) (FunASR Model License) mit [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache-2.0).

## Lizenz

[MIT](LICENSE)
