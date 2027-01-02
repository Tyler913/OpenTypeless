<p align="center">
  <a href="README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <a href="README.es.md">Español</a> · <a href="README.pt-BR.md">Português</a> · <a href="README.fr.md">Français</a> · <b>Deutsch</b> · <a href="README.ru.md">Русский</a>
</p>

<p align="center">
  <img src="macos/Resources/AppIcon.png" width="112" alt="OpenTypeless">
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
  <a href="#installation">Installation</a> · <a href="#erste-schritte">Erste Schritte</a> · <a href="#funktionen">Funktionen</a> · <a href="#datenschutz">Datenschutz</a> · <a href="docs/FAQ.md">FAQ</a> · <a href="docs/DEVELOPMENT.md">Aus dem Quellcode bauen</a>
</p>

<p align="center">
  <img src="docs/images/recording.png" width="420" alt="Die Aufnahmekapsel, darüber die Vorschau deiner Worte">
</p>

<table>
  <tr>
    <td width="50%" align="center"><img src="docs/images/home.png" alt="Startseite unter macOS: gesparte Zeit, Wörter, Ausgaben und Aktivität"><br><sub>Startseite unter macOS</sub></td>
    <td width="50%" align="center"><img src="docs/images/home-windows.png" alt="Startseite unter Windows: dieselbe Seite im Windows-Look"><br><sub>Startseite unter Windows</sub></td>
  </tr>
</table>

## Warum OpenTypeless

Die meisten Diktier-Apps schaffen einen Satz und scheitern an zwei Minuten am Stück: Zeitüberschreitungen, leere Ergebnisse, verlorener Text. OpenTypeless ist genau dafür gebaut.

| | |
|---|---|
| 🎙️ **Sprich, so lange du willst** | Das Audio wird an deinen Pausen geteilt und schon beim Sprechen transkribiert, sodass selbst ein langes Diktat kurz nach dem Loslassen fertig ist. |
| 🛟 **Kein Wort geht verloren** | Jeder Abschnitt wird einzeln wiederholt, ein langsames Modell bekommt eine Ausweichlösung, und jede Aufnahme wird gespeichert, damit eine fehlgeschlagene wiederholt werden kann. |
| ✍️ **Als hättest du getippt** | Füllwörter und Neuansätze verschwinden, „Mittwoch, nein, Donnerstag“ wird zu Donnerstag, und Listen werden Listen. Deine Worte, Zahlen und Sprachen bleiben. |
| 🔑 **Dein eigener Schlüssel** | OpenRouter, OpenAI, Groq, Gemini, Anthropic, DeepSeek und mehr, oder lokale Modelle mit Ollama und LM Studio. Kein Konto, kein eigener Server. |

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
4. **Diktieren.** Kürzel halten, sprechen, loslassen. Der Text erscheint am Cursor.

<p align="center">
  <img src="docs/images/onboarding.png" width="560" alt="Der Willkommensassistent: Anbieter wählen und Schlüssel einfügen, oder Erkennung auf dem Gerät nutzen">
</p>

> [!TIP]
> Stelle auf macOS **Systemeinstellungen → Tastatur → „🌐-Taste drücken für“** auf **Keine Aktion**, damit ein Tippen auf Fn nicht die Emoji-Auswahl öffnet.

### Tastenkürzel

| Wofür | macOS | Windows |
|---|---|---|
| Diktieren | **Fn** halten | **Rechte Alt-Taste** halten |
| Freihändig weitersprechen | **Fn** antippen | **Rechte Alt-Taste** antippen |
| Beim Sprechen übersetzen | **Umschalt** dazunehmen | **Umschalt** dazunehmen |
| Markierten Text per Stimme bearbeiten | **Control (⌃)** dazunehmen | **Strg** dazunehmen |
| Eine Frage stellen | Die von dir gewählte Taste halten | Die von dir gewählte Taste halten |
| Einen eigenen Modus nutzen | Die von dir gewählte Taste halten | Die von dir gewählte Taste halten |
| Mit der Maus diktieren | Die gewählte Maustaste halten oder klicken | Die gewählte Maustaste halten oder klicken |
| Abbrechen | **Esc** | **Esc** |

Jede Taste oder Kombination geht; ändere sie auf der Seite „Tasten & Modi“. Daneben funktioniert eine Maustaste: die Seiten-, mittlere oder Daumentaste jeder Maus, auch einer MX Master, per Empfänger oder Bluetooth.

## Funktionen

<p align="center">
  <img src="docs/images/menu-bar.png" height="460" alt="Das Menüleisten-Panel unter macOS: wie man diktiert, Schnellschalter und die letzten Diktate">
  <img src="docs/images/tray-windows.png" height="460" alt="Das Infobereich-Panel unter Windows: wie man diktiert, Schnellschalter und die letzten Diktate">
</p>

**Sprechen**
- **Beim Sprechen übersetzen.** Deine Worte kommen in der gewählten Sprache heraus.
- **Per Stimme bearbeiten.** Text markieren und „formeller“ oder „mach eine Liste daraus“ sagen.
- **Fragen.** Halte die Taste dafür und frag etwas, auch zum markierten Text; die Antwort erscheint auf einer Karte.
- **Eigene Modi.** Schreib eine Anweisung wie „antworte als E-Mail“ und gib ihr eine Taste, die Apps, in denen sie läuft, die Auswahl oder die Zwischenablage als Kontext und ein eigenes Modell.
- **Live-Vorschau (Beta).** Sieh deine Worte über der Kapsel, während du sprichst.
- **Auf dem Gerät, ohne Schlüssel.** Die Spracherkennung kann auch auf deinem Computer laufen: kostenlos, offline und privat, etwas ungenauer als Cloud-Modelle. Ohne Internet springt sie auch selbst ein.

**Bereinigen**
- **Bereinigung nach Wunsch.** Aus, Leicht, Normal oder Ausgefeilt, für Chat-, Mail- und Code-Apps schon voreingestellt. Pro App kann auch nach dem Einfügen die Eingabetaste gedrückt werden, etwa in Slack.
- **Ein Wortschatz, der lernt.** Füge Namen und Fachbegriffe hinzu; Wörter, die du nach dem Einfügen korrigierst, lernt die App selbst.
- **Lernt, wie du schreibst (optional).** Zeichensetzung und Ton, aus deinen Diktaten und Korrekturen gelernt, in einer kurzen Notiz, die du bearbeiten kannst.
- **Textbausteine.** Sag „meine E-Mail“, und dein gespeicherter Text wird Wort für Wort eingefügt. `{date}`, `{time}`, `{clipboard}` und `{cursor}` füllen sich von selbst.
- **Neu machen.** Bereinige ein früheres Diktat erneut oder wende einen Modus darauf an. Frühere Versionen bleiben erhalten.

**Im Blick behalten**
- **Verlauf und Dateien.** Jedes Diktat ist durchsuchbar, exportierbar und lässt sich anhören, und Audio- oder Videodateien lassen sich auch transkribieren.
- **Untertitel und Zeitstempel.** Speichere eine transkribierte Datei als SRT oder VTT oder als Text mit Zeitstempeln.
- **Notizblock.** Ein Notizblock zum Hineindiktieren, der auch ein Diktat aufhebt, das nirgends hinkonnte.
- **Kosten im Blick.** Wörter, gesparte Zeit und Kosten auf der Startseite, mit optionalem Monatslimit.
- **Sync-Ordner.** Wörter, Textbausteine, Modi und Einstellungen sind auf allen Computern gleich, die sich einen Ordner teilen, etwa in iCloud Drive oder OneDrive. API-Schlüssel kommen nie hinein.
- **Links.** `opentypeless://`-Links starten ein Diktat, machen das letzte neu oder öffnen eine Seite, aus Kurzbefehlen, einem Launcher oder einem Skript.
- **Neun Sprachen, automatische Updates.** English, 简体中文, 日本語, 한국어, Español, Português, Français, Deutsch, Русский.

<table>
  <tr>
    <td width="50%" align="center"><img src="docs/images/history.png" alt="Verlauf unter macOS: was die Bereinigung an einem Diktat geändert hat"><br><sub>Verlauf: was die Bereinigung an einem Diktat geändert hat</sub></td>
    <td width="50%" align="center"><img src="docs/images/history-windows.png" alt="Verlauf unter Windows: jedes Diktat, durchsuchbar"><br><sub>Verlauf unter Windows: jedes Diktat, durchsuchbar</sub></td>
  </tr>
  <tr>
    <td width="50%" align="center"><img src="docs/images/models.png" alt="KI-Anbieter: ein Anbieter und ein Modell für jeden Schritt"><br><sub>KI-Anbieter: ein Anbieter und ein Modell für jeden Schritt</sub></td>
    <td width="50%" align="center"><img src="docs/images/vocabulary.png" alt="Stil: wie die Bereinigung deinen Text schreibt"><br><sub>Stil: wie die Bereinigung deinen Text schreibt</sub></td>
  </tr>
</table>

<sub>Bilder ohne Plattformangabe stammen von macOS. Windows hat dieselben Seiten.</sub>

## Datenschutz

- **Nur an deine Anbieter.** Audio und Text gehen nur an die Anbieter, die du einrichtest. Sonst prüft die App nur einmal täglich bei GitHub auf Updates und lädt die öffentliche Preisliste von OpenRouter. Die Live-Vorschau unter Windows nutzt die Windows-Spracherkennung, die ihrer eigenen Online-Einstellung folgt.
- **Bleibt auf deinem Computer.** Schlüssel, Einstellungen und Verlauf bleiben lokal. Aufnahmen werden standardmäßig einen Monat aufbewahrt; wie lange, entscheidest du.
- **Finger weg von sensiblem Text.** Passwortfelder werden nie gelesen. Den Text um den Cursor zum Schreiben von Namen zu nutzen ist aus, bis du es einschaltest.

<details>
<summary><b>Was das Protokoll festhält</b></summary>

OpenTypeless führt ein Protokoll auf deinem Computer (eine Datei pro Tag im Ordner `logs`, 7 Tage lang aufbewahrt, höchstens 5 MB pro Tag) darüber, was passiert ist: Zeiten, Fehlercodes und Einstellungen beim Namen, nie was du gesagt hast, deine Zwischenablage oder deine Schlüssel. Das Protokoll wird nirgendwohin gesendet; **Diagnose kopieren** unter Allgemein → Info & Diagnose legt einen Bericht in die Zwischenablage, den du in einen Fehlerbericht einfügen kannst, wenn du willst.

</details>

## Entwicklung

Zwei native Apps in einem Repository, mit derselben Verarbeitung, demselben Bereinigungs-Prompt und denselben Einstellungen:

- [`macos/`](macos): Swift / SwiftUI
- [`windows/`](windows): C# / WinUI 3

Bauen und Testen: [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md); wie sie funktionieren: [docs/DESIGN.md](docs/DESIGN.md).

## Danksagung

Inspiriert von Typeless. Der Ansatz für die Systemintegration stammt aus den Open-Source-Projekten [VoiceInk](https://github.com/Beingpax/VoiceInk), [OpenLess](https://github.com/Open-Less/openless) und [OpenTypeless (tover0314-w)](https://github.com/tover0314-w/opentypeless). Dieses Projekt ist unabhängig und mit keinem davon verbunden. Die Erkennung auf dem Gerät unter Windows nutzt [SenseVoice Small](https://github.com/FunAudioLLM/SenseVoice) (FunASR Model License) mit [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache-2.0).

## Lizenz

[MIT](LICENSE)
