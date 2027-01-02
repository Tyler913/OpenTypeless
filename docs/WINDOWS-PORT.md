# OpenTypeless for Windows — port plan

This is a full re-implementation of the macOS app (`macos/`, SwiftUI) on **WinUI 3 / Windows App SDK (C#, .NET 10)**.
The goal is feature parity: the same pipeline, the same prompts, the same settings, the same history format and the same
failure handling. Only the system-integration layer and the look differ.

## Project layout

| macOS | Windows | Notes |
|---|---|---|
| `macos/Sources/TypelessCore` (Swift library) | `windows/src/TypelessCore` (`net10.0` class library) | Pure logic, no UI, no Windows APIs. Line-by-line port. |
| `macos/Sources/OpenTypeless` (AppKit + SwiftUI app) | `windows/src/OpenTypeless` (WinUI 3, unpackaged) | Tray app, HUD, settings window, hotkey, recorder, paste. |
| CLI modes of the app binary | `windows/src/OpenTypeless.Cli` (console exe) | A WinUI app has no console, so `--transcribe-file`, `--chunks-only`, `--eval-polish` live in a sibling exe that shares settings and keys with the app. `--snapshot-ui` stays in the app. |
| `macos/Tests/TypelessCoreTests` (swift-testing) | `windows/tests/TypelessCore.Tests` (xUnit) | Same cases, including the mock server that fails every chunk of a 130 s recording once. |
| `eval/` | `eval/` | Shared by both apps; the prompt is byte-identical so results are comparable. |

## Core (TypelessCore) — 1:1 port

| Swift | C# | Behaviour kept |
|---|---|---|
| `WAV.swift` | `Wav.cs` | 16 kHz mono PCM16, 44-byte header, chunk-walking decoder, streaming `WavFileWriter` that patches sizes on `Finalize`. |
| `Chunker.swift` | `Chunker.cs` | Cut at the first 0.3 s pause once 8 s are pending, else at the centre of the quietest 0.4 s window between 18 and 28 s, 20 ms hop; `AudioLevel.Rms` / `IsSilent` (30 ms frames, 0.004). |
| `TranscriptJoiner.swift` | `TranscriptJoiner.cs` | No space around CJK, none before punctuation. |
| `Retry.swift` | `ApiError.cs`, `RetryPolicy.cs` | Same error kinds and messages, retryable = network/timeout/badResponse/408/409/425/429/5xx; 1 s·2ⁿ ±20 % jitter; `WithTimeout`. |
| `Providers.swift` | `Providers.cs` | Same 18 providers in the same order, URLs, default models, key placeholders and pages, STT format, auth header, clean-up fields; both suites check them against `testdata/provider-cases.json`. New `ProviderId` members go at the end of the C# enum (settings store the raw value). |
| `APIClient.swift` | `ApiClient.cs` | One shared `HttpClient` (connection reuse, 6 per host), OpenRouter JSON vs multipart STT, per-attempt timeout `clamp(2×len+15, 30…90)` (15 s for the first attempt at a short chunk), 200-with-error handling, `/models`, `/key` check, attribution headers. |
| `PolishClient.swift` | `PolishClient.cs` | Streaming SSE, **idle** timeout 25 s + 240 s runaway guard, reasoning off/minimum, OpenRouter providers sorted by latency with a 50 tok/s throughput floor, retry without optional params on 400/422, `finish_reason=length` → truncated. |
| `HedgedPolish.swift` | `HedgedPolish.cs` | Backup model raced after a fixed 0.55 s without a first token (or at once if the primary fails); first stream to produce a token wins, the other is cancelled. A `Channel` of events instead of an `AsyncStream`. |
| `Prompts.swift` | `Prompts.cs` | Prompt text and post-transcript reminder copied verbatim (the minimal-edit, keep-every-word's-language prompt); misheard-term hints; `SanitizePolishOutput`, `LooksLikeAnAnswer`. |
| `CorrectionLearner.swift` | `CorrectionLearner.cs`, `Transliteration.cs` | Same diff (LCS over Latin words / CJK characters), the same widening to whole Chinese words (the app passes `Windows.Data.Text.WordsSegmenter`, `Native/ChineseWords.cs`, where macOS uses `NLTokenizer`), the same Metaphone sound key and the same filters. Foundation's `.toLatin` transform becomes ICU's `Any-Latin; Latin-ASCII` called from the OS's own ICU (`icu.dll`, Windows 10 1903+), so 逻辑 / 罗技 compare as the same pinyin. Chinese numerals count as digits, like Swift's `Character.isNumber`. |
| `StyleLearning.swift` | `StyleLearning.cs` | Learning the writing style: which History entries count, the sample (corrections then dictations, budgets in UTF-16 code units, never half a surrogate pair), the note's prompt (byte-identical, SHA-256 in `testdata/style-cases.json`) and guard, how the note joins the preferences, when a run is due; one non-streamed chat request built on the clean-up's body. The app side is `StyleLearner.swift` / `Services/StyleLearner.cs`. |
| `Snippets.swift` | `Snippets.cs` | `SnippetExpander`: the same folding (NFC, case, full-width forms, spaces next to CJK), one grapheme cluster at a time (Swift `Character`, `StringInfo.GetNextTextElementLength`), the same script classifier, Latin-only word boundaries, longest trigger first in one pass, and the same joining (trigger alone → the expansion, no doubled punctuation, spaces between Latin and CJK). `Snippet.list(from:)` / `Snippet.ReadList` read a saved list entry by entry and give missing or repeated IDs new ones. Both suites run `testdata/snippet-cases.json`. |
| `TranscriptionPipeline.swift` | `TranscriptionPipeline.cs` | Transcribe while talking, ≤ 3 concurrent, skip silent / < 0.3 s chunks, silence trimmed off each chunk, preset transcripts for retries, one extra round for transient failures, `PipelineFailure` with partial text. Speculative tail at every 0.3 s pause, adopted at release when only silence followed; `onSpeculation` reports the transcript the recording would give if it ended now. |
| `VoiceActivity.swift` | `VoiceActivity.cs` | 30 ms frames, speech threshold 2 × the quietest tenth clamped to 0.004–0.008, 0.3 s padding; `PauseTracker` for the live audio. Both suites run `testdata/voice-activity-cases.json`. |
| `Preconnector.swift` | `Preconnector.cs` | HEAD to each distinct host's base URL (no key) when the key goes down and every 25 s while recording, at most once per host every 20 s, unless that failed or `Forget` was called (the network changed, the PC woke). |
| `RateLimit.swift` | `RateLimit.cs` | `Retry-After` (`RetryAfterHeader` here, since `ApiException` has a `RetryAfter`) and the cool-down it starts per address, model and key. Both suites run `testdata/network-cases.json`. `ByteLines.swift` has no counterpart: `StreamReader` already ends lines only at LF and CR. |
| `PolishEvaluation.swift` | `PolishEvaluation.cs` | Evaluation-only accounting, durable budget ledger with an exclusive lock file, first-token time, `--provider-routing`, `PolishMetrics` (English kept, similarity). |
| `Localization.swift` | `Localization.cs` | Inline `L("中文", "English")`; other languages looked up in the shared `i18n/strings.json` (Swift: `ExpressibleByStringInterpolation`, C#: an interpolated string handler, both turning the English text into a `{0}` template). `system / zh / en / ja / ko / es / pt / fr / de / ru`, switchable at runtime. |
| `Usage.swift` | `Usage.cs` | `RequestUsage` from STT / SSE `usage`, token estimate, `ModelPrice`, `CostEstimator` (reported cost vs. price), OpenRouter `PriceCatalog`, `UsageFormat`. |
| `UsageLedger.swift` | `UsageLedger.cs` | `WordCount`, per-day `usage.json`, totals, time saved, streaks, heatmap quartiles. `CalendarDay` on macOS is `DateOnly` on Windows. Both suites run `testdata/usage-cases.json` and `testdata/usage-busy-cases.json`. |
| `SpendLimit.swift` | `SpendLimit.cs` | The monthly spending limit's reminders: 80 % and 100 % of the month's spend, once a month each, re-armed when the spend before a cost was below a threshold (a new month, a raised limit); the saved state `2026-11:warning`. Both suites run `testdata/spend-limit-cases.json`. |
| `DictationSession.swift` | `DictationSession.cs` | What each key, click and system event does to a dictation (`RecordingMode`, `SessionEffect`, `DictationSession`): the phase, hands-free, the mode, the generation, the lock, paste or clipboard, "Paste last dictation". A struct mirrored into `@Published state` on macOS; a class with a `PhaseChanged` event, raised after everything that changes with the phase, on Windows (`SessionPhase` is its `Phase`). Both suites run `testdata/session-cases.json`. |
| `CancelPolicy.swift` | `CancelPolicy.cs` | Esc keeps recordings of 10 s or more, as `cancelled`, for 24 hours. |
| `HistoryPruning.swift` | `HistoryPruning.cs` | What History deletes: retention by age (failed dictations after at least 30 days), text kept among the newest 200, recordings held under 1 GB oldest-first (never the newest 10, failed or unfinished ones). |
| `FileTranscription.swift`, `WAV.swift` (`WAVFileReader`) | `FileTranscription.cs`, `Wav.cs` (`WavFileReader`) | Transcribing files: request cap 2, 4 chunks out, none new while dictating, clean-up 2 parts at a time (held while dictating), 10 s blocks, transcripts saved every 20 s, own connections (3 per host), the feed that stops after a refusal or 3 failures in a row (`ChunkCounts`, `giveUp`), disk room, the interrupted message; cost estimate, progress labels, error kinds; `RecordSource` (unknown values read as a dictation). |
| `SafeFile.swift` | `SafeFile.cs` | A file that can't be read or parsed is moved aside as `<name>.corrupt-<yyyyMMdd-HHmmss>` instead of being saved over. Windows also writes through a flushed temp file and retries a read held by antivirus/OneDrive; exports and saved recordings go through a uniquely named temp file next to the destination that is removed if the write fails. |
| `RecordingPlayback.swift` | `RecordingPlayback.cs` | Which records History plays (a recording that is no longer being written) and where a recording's samples are, a recording never finalized included (`testdata/playback-cases.json`). |
| `HistoryExport.swift`, `CSV.swift` | `HistoryExport.cs`, `Csv.cs` | History as CSV (UTF-8 with a byte-order mark, RFC 4180, CRLF), JSON (stable keys) or Markdown (by day); dates in ISO 8601 local time with the offset, numbers rounded by hand so neither formatter nor locale changes a byte. Both suites run `testdata/export-cases.json`. |
| `VocabularyTransfer.swift` | `VocabularyTransfer.cs` | Vocabulary export (CSV with learned terms' misheard forms for reference, or a term per line) and import (UTF-8 / UTF-16 with BOM; first CSV column, comma / semicolon / tab sniffed, a tab in a text file's first line makes it a table; header skipped; terms over 64 UTF-16 units left out, at most 1,000 terms; merged ignoring case). |
| `AudioSink.swift` | `AudioSink.cs` | Pre-roll while the microphone is kept warm, handed over first when a dictation starts. |
| `TranscriptionLatency.swift` | `TranscriptionLatency.cs` | Fitted wait-vs-length line, shifted by the route's median residual, and the delay before the backup speech-to-text route is asked (only once the recording has ended). `TranscriptionPipeline` races the two routes with a task group on macOS, `Task.WhenAny` on Windows. |
| On-device speech-to-text (the `speechEngine` setting, see DESIGN.md) | `OnDevice.cs`, `ModelDownload.cs` | `speechEngine` is `"provider"` (also when missing) or `"onDevice"`, as on macOS; it isn't a `ProviderId`, so `testdata/provider-cases.json` is untouched. `TranscriptionPipeline` takes any `ISpeechTranscriber`: `ApiClient`, or `OnDeviceTranscriber`, which runs one recognition at a time on the thread pool, loads the model on first use (warmed when the key goes down), returns no usage (so $0), and fails a language its model doesn't know at once and permanently (`ApiErrorKind.UnsupportedLanguage`), keeping the dictation for a retry. `SpeechSetup`: on-device needs the model, not a key, and with no clean-up key a dictation goes in as spoken. `ModelStore`: the model's pinned files, SHA-256, resume, free space, cancel, remove. |
| `OfflineFallback.swift` | `OfflineFallback.cs` | On-device recognition standing in for the provider while the network is down (`onDeviceWhenOffline`). `NetworkFailure` comes from `URLError` codes on macOS and from `SocketError` / `HttpRequestError` on Windows (`ApiException.Offline`, under `ApiErrorKind.Network`). The system's word that the network is down: `NWPathMonitor` on macOS, `NetworkInterface.GetIsNetworkAvailable` refreshed on `NetworkChange` on Windows (`NetworkStatus`). Readiness is asked once per pipeline (async on macOS, `SpeechModel.IsReady` on Windows). Both suites run `testdata/offline-fallback-cases.json`. |
| `LivePreviewText.swift` | `LivePreviewText.cs` | The end of the live preview on one line (grapheme-safe: `Character` / `StringInfo`). |
| `AutoRetry.swift` | `AutoRetry.cs` | Failed dictations transcribed by themselves once the network or the provider is back. `session.json`'s `failure` is an immutable record here, shared by an entry's copies. `SessionController.Recovery.cs` runs it with a `CancellationTokenSource` of its own. Both suites run `testdata/auto-retry-cases.json`. |
| `AppProfiles.swift` | `AppProfiles.cs` | A profile's app compared case-insensitively, with or without `.exe`; its overrides laid over the global settings (`DictationSettings`), the app's clean-up preferences after the global ones; whether the app in front at delivery gets the same settings; whether saved transcripts fit a retry's language; lenient JSON with the same keys, IDs repaired once on load. Both suites run `testdata/app-profile-cases.json`. |
| `CursorContext.swift` | `CursorContext.cs` | The excerpt of the text around the cursor sent to the clean-up: 1,500 characters centred on the selection, whitespace squeezed, cut words dropped, grapheme-safe (`StringInfo.GetNextTextElementLength`). Both suites run `testdata/cursor-context-cases.json`. |
| `Scratchpad.swift` | `Scratchpad.cs` | The Scratchpad's notes: titles (first line with text, 80 characters, grapheme-safe: `Character` / `StringInfo`), order (last edited first), today's note for dictations with nowhere to go, `scratchpad.json` read entry by entry, and `ScratchpadCapture.saves`. Both suites run `testdata/scratchpad-cases.json`. |
| `HUDPlacement.swift` | `HudPlacement.cs` | Where the recording capsule goes: the screen (the one with the text cursor, else most of the focused window, else the mouse) and, for the bottom, the top or near the text cursor, its centre and the edge that stays put (`HUDAnchor` / `HudAnchor`), in y-down screen coordinates (points on macOS, physical pixels on Windows); the saved position (`bottom`, `top`, `caret`). Both suites run `testdata/hud-placement-cases.json`. |
| `SilentUpdate.swift` | `SilentUpdate.cs` | When an update installs by itself, and which (`testdata/silent-update-cases.json`). |
| `UpdateCheck.swift` | `UpdateCheck.cs` | GitHub release list → newest non-draft, non-prerelease zip named `OpenTypeless-<version>-<platform>.zip` for this platform, numeric version order, `sha256:` digest. |

## System integration — macOS API → Windows API

| Concern | macOS | Windows |
|---|---|---|
| App shell | `LSUIElement` menu-bar app | No main window; notification-area (tray) icon via `Shell_NotifyIcon`. Single instance (named mutex); launching again opens Home, like reopening from Finder. |
| Tray icon states | The icon's key in one colour / the bars and cursor cut out of a disc / the same in a ring (template images drawn by `Logo.menuBarImage`) | Same three glyphs rasterised at runtime for the current DPI and taskbar theme (light/dark). |
| Icons in the app | SF Symbols | [Fluent UI System Icons](https://github.com/microsoft/fluentui-system-icons) (MIT): the ones the app uses, bundled as `Assets/Fonts/FluentIcons.ttf` by `windows/scripts/make-icon-font.py`, so they look the same on Windows 10 and 11. Each is kept as its 16, 20 and 24 px drawings and the nearest one is used. Regular, filled for the selected sidebar page and for coloured status icons (banners, the HUD), as `.fill` symbols are on macOS. |
| Menu-bar popover | `NSPopover` sized before showing | Borderless WinUI window anchored above the tray, sized to its content before it is shown, closes when it loses focus. |
| Scratchpad window | `NSSplitViewController` with a sidebar `List` and a plain-text `NSTextView`; dictation goes in through `insertText(_:replacementRange:)` | The settings window's two greys, a `ListView` and a borderless `TextBox`; dictation goes in through `SelectedText` while the window is in front and the box has focus (`FocusManager.GetFocusedElement`). Line breaks are `\r` in the box, `\n` in the file. |
| Global hotkey | `CGEventTap` (flagsChanged/keyDown/keyUp) | `WH_KEYBOARD_LL` hook on a dedicated thread with its own message loop (never blocked by UI). Same rules: modifier-only keys, combos swallowed, tap < 0.35 s → hands-free, Esc cancels, another *physical* key within 1 s cancels (injected keys are ignored, like the Logi Options+ case). Alt/Win hotkeys get a masking key so Windows doesn't open the menu bar / Start. |
| Default hotkey | Fn | **Right Alt** (Windows keyboards don't expose Fn to software, and Copilot+ PCs have the Copilot key where Right Ctrl was). Installs from before 1.4.0 keep Right Ctrl. See the Hotkey section for presets. |
| Microphone choice | CoreAudio device list, by UID; `kAudioOutputUnitProperty_CurrentDevice` on the engine's input unit | WASAPI `EnumAudioEndpoints(eCapture)`, by endpoint ID (friendly name from the property store; root-enumerated drivers marked virtual); `GetDevice` when opening, default endpoint when the choice is missing. Default-device changes are only followed when no device is chosen. |
| Live preview | `SpeechAnalyzer` + `SpeechTranscriber` on the recorded samples | `Windows.Media.SpeechRecognition` continuous dictation (listens to the default microphone itself; needs the speech language pack and online speech recognition). |
| On-device speech-to-text | Apple's `SpeechTranscriber` (built into macOS, its assets managed by the system) | [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) 1.13.8 (NuGet `org.k2fsa.sherpa.onnx`, Apache-2.0; its native runtime and ONNX Runtime for win-x64 and win-arm64, ~22 MB next to the app) running SenseVoice Small int8, downloaded on first use (see below). `Services/SenseVoiceRecognizer.cs` (the model; language set per recognition, punctuation on), `Services/SpeechModel.cs` (the shared download and transcriber). |
| Recording | `AVAudioEngine` → 16 kHz, rebuilt on a real route change (not the one a chosen input reports as it starts); inputs with more than two channels averaged to mono first, and automatic gain for abnormally quiet input (the raw 3-channel mic macOS gives other apps during calls) → Int16 | WASAPI shared-mode capture with `AUTOCONVERTPCM` (system resampler → 16 kHz mono Int16), event-driven thread; rebuilt on default-device change or device loss so long dictations survive a headset connecting. |
| Keys | `credentials.json` (0600, excluded from backups) in Application Support, moved from the old Keychain item once a read of it succeeds | Windows Credential Manager, a generic credential `OpenTypeless/credentials` holding the keys (JSON), continued in `OpenTypeless/credentials/2`, `/3`… when they pass the 2,560 bytes one credential holds (`TypelessCore/CredentialBlobs.cs`; the original providers' keys stay in the first, which is written byte for byte as before), legacy import not needed; a refused write is shown on the Providers page. On both, `OPENROUTER_API_KEY` overrides the OpenRouter key without hiding the saved keys or ever being saved, and a change is merged into what's stored before it's written. |
| Preferences | `UserDefaults` | `%LOCALAPPDATA%\OpenTypeless\settings.json` with the same keys and defaults. |
| History | `~/Library/Application Support/OpenTypeless/Sessions/<id>/` | `%LOCALAPPDATA%\OpenTypeless\Sessions\<id>\` with the same `audio.wav` + `session.json` schema, including per-dictation `timing`. Recordings expire by the retention setting (none / 1 day / 7 days / 1 month / 1 year / forever); expired text stays among the newest 200; failed dictations expire only after both the setting and 30 days; all recordings are held under 1 GB, oldest finished ones first (`HistoryPruning`, shared with macOS); interrupted → failed & retryable. Expiry runs at launch, after each dictation, on a setting change and hourly (a `DispatcherQueueTimer`). |
| Focus probe | Accessibility API roles | UI Automation (`IUIAutomation`, run off the UI thread with a 0.5 s budget) + `GetGUIThreadInfo` caret: editable → paste & restore clipboard; clearly not editable (desktop, lists, buttons) → clipboard; unknown (browsers/Electron/CEF) → paste *and* keep text on clipboard. |
| Paste | `⌘V` via `CGEvent`; the text is a *promised* pasteboard item, so the app learns whether the target read it; snapshot/restore, `TransientType` | `Ctrl+V` via `SendInput`; the text is offered with **delayed rendering** (`SetClipboardData(CF_UNICODETEXT, NULL)`), and the tray window renders it on `WM_RENDERFORMAT`, which tells us the paste landed. Landed → the Win32 snapshot of every HGLOBAL format is restored; nothing read it within 1.2 s → the text stays on the clipboard as a plain copy and the HUD says "Copied". `ExcludeClipboardContentFromMonitorProcessing` + `CanIncludeInClipboardHistory=0` keep clipboard history and managers from reading (and recording) the temporary entry; restore only if the sequence number is unchanged. |
| Fitting the paste | `AXSelectedTextRange` + `AXStringForRange` on the focused element, 0.3 s for the whole read; element and selection checked again right before ⌘V; `InsertionJoiner` decides | The focused element's Text pattern: its one selection, cloned and moved back / forward by characters (`MoveEndpointByUnit`), each read rejected when it is longer than the endpoint moved (a provider without a character unit moves by words) or hits the read limit; on the thread pool within 0.3 s, one read at a time (a hung app gets one stuck read, and fitting is skipped until it returns); element and selection (`CompareElements`, `Compare`) checked again right before Ctrl+V, the delayed-rendered text switching to the cleaned one if they changed; fields that don't say they aren't password fields, and terminals, skipped; the same `InsertionJoiner` and shared cases (`testdata/insertion-cases.json`). |
| Text around the cursor | `CursorContextReader`: `AXStringForRange` around `AXSelectedTextRange` of the focused text field (else `AXValue`), off the main thread; skips `AXSecureTextField` and secure input | `CursorContextReader`: the Text pattern's selection, cloned and moved by characters to either side (`MoveEndpointByRange` / `MoveEndpointByUnit`), else the Value pattern with the cursor at the end; on the thread pool with a 0.5 s budget, one read out at a time, COM objects released; reads only an element whose `IsPassword` says false (`GetCurrentPropertyValueEx`, no default) and that says it's writable (Value pattern, else the text's `IsReadOnly` attribute), never a browser's page; kept only if the same window and element still have focus. |
| Playing a recording | `RecordingPlayer`: `AVAudioPlayer` on the file, or on the samples behind a right header for a recording never finalized | `RecordingPlayer`: `Windows.Media.Playback.MediaPlayer` on a `FileStream` opened to allow deleting (or the samples behind a right header, in memory), its media-key integration off; `MediaEnded` / `MediaFailed` brought back to the UI thread. |
| Transcribing files | `AudioFileDecoder` (`AVAssetReader`, first audio track mixed to mono); `fileImporter`, `dropDestination`, Finder's Open With (`CFBundleDocumentTypes`, rank Alternate) | `AudioLoader` (Media Foundation `MediaTranscoder` to a 16 kHz mono PCM WAV; a WAV already in that format is copied; `MediaClip` tells a video with no audio track apart), shared with the CLI's `--transcribe-file`; `FileOpenPicker` with `InitializeWithWindow`, drop of storage items on the History page. No Open With yet. |
| Learning from corrections | `EditWatcher` reads the focused field's `AXValue` twice a second; `NSSpellChecker` for "ordinary English word" | `EditWatcher` reads the focused element through UI Automation (Value pattern, or the Text pattern's document range for editors like Word) on the thread pool with a 0.4 s budget; password fields skipped; same end conditions (focus left, field sent/cleared, next dictation, 2 minutes). The Windows Spell Checking API (`ISpellCheckerFactory`, en-US) answers "ordinary English word". |
| HUD | Non-activating tinted Liquid Glass capsule (✕, waveform, ↑) | Topmost, non-activating tool window (`WS_EX_NOACTIVATE`/`TOOLWINDOW`) cut to a capsule with a window region (Windows would only round 8 px), Mica backdrop kept "active" so it never greys out (Desktop Acrylic where Mica isn't supported); bottom-centre (or top-centre) of the monitor holding most of the window in front (`EnumDisplayMonitors`, else the one under the mouse), or by the text cursor (below). Click-through (`HTTRANSPARENT`) except while it shows its buttons, which act on `Tapped` without activating it (`MA_NOACTIVATE`). Same phases: recording (✕, 9 waveform bars drawn by the compositor, ↑; the glow of halftone dots round the capsule as it starts, in a layered, click-through window of its own behind it, drawn once per size with per-pixel alpha and then only faded), working (three dots riding a wave and ■ with the processing ring round it; the compositor runs the wave, and the ring advances on `CompositionTarget.Rendering`), copied, learned ("Added to vocabulary: …"), error, an edit's answer to a question ("Answer copied: …"), and a spending reminder, which waits until the capsule is free (`ShowWhenFree`). A translation shows its target ("→ EN") as an accent pill while recording and working, an edit of a selection "✎ Edit". |
| Capsule by the text cursor | `CaretLocator`: the focused window's `AXPosition` / `AXSize`, and `AXBoundsForRange` of `AXSelectedTextRange` (an empty range: the character after it, else the one before it), else the text field's frame; off the main thread, 0.1 s a call; the capsule waits 60 ms for the window (150 ms with the cursor), then shows without it | `CaretLocator`: the system caret from `GetGUIThreadInfo` (client coordinates scaled by the monitor's DPI over the window's, for apps that aren't per-monitor aware; checked to lie in its window), at once; else UI Automation on the thread pool within 150 ms, one read out at a time, COM objects released: the selection's `GetBoundingRectangles` (an empty range expanded to a character, else the one before it), else the focused Edit / ComboBox / Document's `BoundingRectangle` (not a browser's page). The window in front is `GetForegroundWindow`, at once. |
| Sounds | `Tink` / `Pop` at 0.35 volume | Short soft chimes synthesised in-process (no bundled assets), played at the same low volume. |
| Permissions | Microphone (TCC), Accessibility | Microphone: read the privacy consent store (`ConsentStore\microphone` + `NonPackaged`), link to `ms-settings:privacy-microphone`. Accessibility: not required on Windows (row explains the one exception: apps running as administrator). |
| Updates | `Updater`: download to `~/Library/Caches/OpenTypeless/Updates`, check SHA-256, unpack with `ditto`, check bundle ID, version and signature (same certificate as the running copy unless it's ad hoc); a helper script swaps `/Applications/OpenTypeless.app` after the app quits and reopens it | `Updater`: download to `%LOCALAPPDATA%\OpenTypeless\Updates`, check SHA-256, unzip, check the version of `OpenTypeless.dll`; the *new* `OpenTypeless.exe --apply-update <pid> <folder>` waits for the old copy to exit, renames the install folder to `.old`, copies itself in (renaming `.old` back if that fails) and starts the app. Picks the x64 or ARM64 zip by process architecture. The paths don't change, so the login entry and Start menu shortcut keep working. A copy set up by the installer keeps its uninstaller (`unins000.*`) across the swap, and the app updates the Settings → Apps entry's version at launch (`InstallerRegistration`). |
| Launch at login | `SMAppService` | `HKCU\…\Run`; "needs approval" = disabled in Task Manager (`StartupApproved\Run`). Enabled once by default for installed (non-dev) builds. |
| Settings window | `NSSplitViewController` + Liquid Glass sidebar | The app's own sidebar (`PlacesSidebar`) and title strip (`TitleStrip`) on flat greys, no Mica. Same pages (Home first) and contents. |
| App profiles | The frontmost app's bundle ID (`NSWorkspace.frontmostApplication`) when recording starts. Added from the running apps (Dock apps, with their icons) or any app picked in /Applications. | The foreground window's executable (`QueryFullProcessImageName`), or for a Store app the process behind `ApplicationFrameHost`'s frame (`EnumChildWindows`). Added from the apps with a visible top-level window (`EnumWindows`, Store apps through their frame), named by their file description, or any program picked by its .exe (`FileOpenPicker`); no icons. |
| Settings for a website | `SiteReader`: the focused window's `AXDocument`, else the outermost `AXWebArea`'s `AXURL` around the focused element; Accessibility only, no Apple events; 0.3 s in all, off the main thread | `SiteReader`: the outermost Document's Value around the focused element, else the address field's (`OmniboxViewViews`, `urlbar-input`) while it hasn't the focus; UI Automation; the same 0.3 s |
| Home page | `HomePage.swift`, `UsageStore.swift` (in use: the stage band, the four stat tiles, the recent dictations with the activity heatmap beside them so the default window shows it, the modes) | `HomePage.cs`, `UsageStore.cs` (the same, built in code and redrawn when usage, history or the setup issues change; the heatmap re-renders when its width fits a different number of weeks). Login launch: `--autostart` in the Run entry instead of the Apple event. |
| Keyboard settings hint (Fn → emoji) | Banner on the Shortcut page | Windows equivalents: an AltGr notice when Right Alt is the hotkey, and a warning when a combination shadows a common `Ctrl+key` shortcut. |

## Hotkey on Windows

- Modifier-only: Right Alt (default), Right Ctrl, Right Shift, and any modifier the user records (Left/Right Ctrl, Alt, Shift, Win).
- Combination: any of Ctrl / Alt / Shift / Win + a key, or F1–F24 alone. A plain letter is refused with the same message.
- `ShadowsCommonShortcut` = only Ctrl + key (the Windows analogue of ⌘ + key).
- Action shortcuts (Paste last dictation, see DESIGN.md) are matched in the same hook with `ShortcutMap` against
  `CurrentModifiers()`; their key-down, auto-repeats and key-up are swallowed until the key is let go, whatever is held
  with it by then, and one with Alt or Win sends the masking key so letting go doesn't open the menu bar or Start, or
  switch the layout with Alt + Shift. A low-level hook gets no repeat flag, and `GetAsyncKeyState` never hears of the
  presses it swallows, so `HeldKeys` follows the keys down from the hook's own events (a key-down for a key already down
  is a repeat; one not seen for 1.5 s had its key-up missed). The paste waits until the modifiers and the action's key
  are let go, because `SendInput`'s Ctrl+V would combine with them, and leaves menu mode first. Its target is the window
  in front when the shortcut was pressed, or before the tray panel opened (unknown when that was the taskbar: then the
  window in front once the panel closes). `BlocksAltGr` (Ctrl + Alt with a character key) shows the AltGr notice for an
  action's shortcut.
- Mouse buttons (4.12, see DESIGN.md): `WM_MBUTTON*` and `WM_XBUTTON*` in the mouse hook, which the edit watcher and the Ask
  card already used for clicks, on the same thread; it's removed only once a swallowed button is up. Windows gives no
  button past the fifth. `LogitechMouse` reads the HID++ interfaces with shared handles and posts to the hook thread. That
  part has only been tried with the shared cases on Windows, not with a real mouse (MasterKey was, on a Mac).
- A missed release (a UAC prompt or an administrator's window had the keyboard, or Windows dropped the hook): every 1.5 s
  while a key is held to dictate, ask or run a mode, and only then, the hook thread checks it's still down, and lets go of
  it otherwise. A modifier is asked of `GetAsyncKeyState`, and its repeats count too (a virtual machine's hook keeps it from
  the system); any other key only by having repeated and stopped (`HeldKeys.StoppedRepeating`), since one sent by a
  mouse's software never repeats. A swallowed mouse button can't be asked about at all: its next click ends what it holds.
- An exception in a `DispatcherQueue` callback ends a WinUI process without `Application.UnhandledException`: the hotkey's
  and the session's go through `GuardedDispatch.TryRun`, which logs it as a crash and goes on. Use it for new ones.
- Translation mode's switch key (Shift by default, or Ctrl / Alt; either side, see DESIGN.md) is a mode chord: Right Alt
  + Shift with the default hotkey, as in Typeless. A chord is checked before modifiers are set aside as making no combo,
  needs a fresh key-down (not the repeat of a key held since before the hotkey) and never counts AltGr's made-up Left
  Ctrl. Its key-down and key-up are swallowed, so Shift doesn't switch a Chinese or Japanese IME and Alt + Shift doesn't
  switch the layout. The rest of a swallowed press (the key-combination hotkey's included) stays swallowed while a new
  hotkey is being recorded, too. A swallowed key never reaches the key state, so there are no flags to clear afterwards
  as on macOS, but for the same reason another key pressed while a swallowed chord modifier is held is swallowed too
  (`HotkeyPress.KeepsFromApp`): it would reach the app as another shortcut (Win + Ctrl + Q as Win + Q).
- Command mode's switch key (Ctrl by default, or Shift / Alt) is a mode chord the same way: Right Alt + Ctrl with the
  default hotkey (AltGr's made-up Left Ctrl never counts). The selection is read with UI Automation
  (`TextPattern.GetSelection`, on the thread pool with a 0.5 s budget per call, password fields refused), or else with
  Ctrl+C once the hotkey and the chord are let go of (`WaitForRelease` follows the swallowed chord key through the
  hook), the clipboard put back. There's no menu-bar Copy to press in between, as on macOS. Terminals, recognised as
  in the focus probe, are refused; so are line-copy editors (VS Code, Cursor, JetBrains, Sublime Text, Zed, by
  executable) unless UI Automation reports the selection. The edit goes back only into the same foreground window (by
  its title too) and focused element (`UIAutomation.SameElement`, UI Automation's `CompareElements`), and, where the
  selection can't be read again, only when no click or key went through since it was read: the keyboard hook counts the
  non-modifier key-downs it lets through, and the mouse hook, on from the chord until the edit is done, the button
  presses. The window, its title, the count and the lock are checked again right before Ctrl+V, as on macOS.
- The send key (Finish and send, see DESIGN.md: Enter, Shift + Enter or Ctrl + Enter) is matched in the same hook while
  recording, from the keyboard only (an injected Enter goes through), against `CurrentModifiers()` less the held
  hotkey's (`HeldModifiers`: Right Alt brings Ctrl along on AltGr layouts), and swallowed like an action's shortcut. Its `SendInput` puts the modifiers down around Enter, since an
  injected key carries none of its own, marked like the paste, and only after `WaitForRelease` saw every modifier and
  Enter let go (`HeldKeys`, as the swallowed Enter never reaches `GetAsyncKeyState`). The keypad's Enter has the same
  virtual key.

## On-device speech-to-text on Windows

Windows' own `Windows.Media.SpeechRecognition` (the live preview's) isn't accurate enough for the text itself, so the
on-device engine is a local model:

- **Engine: sherpa-onnx 1.13.8 + SenseVoice Small (int8).** SenseVoice is non-autoregressive: with two threads it
  transcribed the model's 7 s English sample in 0.17 s (sherpa-onnx 1.13.8 on an Apple-silicon Mac; CI times it on
  the x64 and ARM64 Windows runners), so a 28 s chunk takes well under a second; it covers Chinese, English, Japanese,
  Korean and Cantonese with punctuation (inverse text normalisation on). Whisper (MIT, whisper.cpp / Whisper.net) is
  autoregressive, several times slower on a CPU, and its multilingual models that do Chinese well are larger; Parakeet
  has no Chinese. sherpa-onnx ships native win-x64 and win-arm64 builds in its NuGet package, so both architectures
  run it without a separate download.
- **Licences.** sherpa-onnx: Apache-2.0. The model: FunASR Model License 1.1 (free use, copying and sharing, with the
  source and model name attributed: the Models page's **?** tip names it). The app never redistributes the model.
- **Model download** (`ModelStore`): never in the installer. On first use it's downloaded from the sherpa-onnx authors'
  Hugging Face repository at a pinned commit
  (`csukuangfj/sherpa-onnx-sense-voice-zh-en-ja-ko-yue-2024-07-17@2365baea…`: `model.int8.onnx`, 239,233,841 bytes,
  and `tokens.txt`), with hf-mirror.com as a second source for where huggingface.co can't be reached; each file must
  match its pinned SHA-256 before anything uses it, whichever source it came from. It goes to
  `%LOCALAPPDATA%\OpenTypeless\Models\sense-voice-small-int8-2024-07-17\`, each file as `<name>.partial` until it's
  checked, so a cancelled, dropped or quit download resumes with a Range request (a source that answers with the whole
  file starts it over); a damaged one is deleted and starts over. The free space is checked first (the download plus
  64 MB). A `verified` file lists the checked hashes, so later launches see the model is ready without hashing it again.
  Remove frees the model's memory and deletes the folder.
- **Integration.** On-device is a route the existing pipeline uses instead of the HTTP client (chunking at pauses, the
  speculative tail, the extra round for failed chunks, partial text, History, Retry, Re-transcribe and files all work
  as with a provider), with no backup route, hedging, latency model or preconnect. Chunks are recognised one at a time
  on the thread pool, never on the capture or UI thread. The spoken-language hint (global or an app profile's) is
  passed to the model; another language fails the dictation with "On-device recognition doesn't support this
  language." and keeps it for a retry. With `speechEngine = onDevice` a missing speech-to-text key isn't "Setup
  needed" (the model not being there is); clean-up needs its own provider, and without a key for it the text goes in
  as spoken, without an error. On-device dictations cost $0 and still count words and time on Home.
- **CLI.** `OpenTypeless.Cli --download-model` downloads and checks the model and loads it once; `--transcribe-file`
  uses it when `speechEngine` is `onDevice`.

## Deliberate platform differences

These follow from how Windows works rather than from missing features:

- **Default hotkey Right Alt** instead of Fn (Windows keyboards don't expose Fn). Alt / Win hotkeys send an unassigned
  masking key so that tapping them doesn't open the menu bar or Start.
- **Permissions**: only the microphone is a real permission on Windows. The mac "Accessibility" row becomes
  "Keyboard & paste: not required", and pasting into elevated (administrator) apps, which Windows forbids, falls back to
  the clipboard instead of silently doing nothing.
- **Terminals** (Windows Terminal, conhost, WezTerm, Alacritty, PuTTY…) are treated as text inputs: they expose their
  buffer to UI Automation as static text, but are the usual home of command-line AI tools.
- **Clipboard hygiene**: the temporary paste entry is marked so Windows clipboard history, cloud clipboard and
  clipboard managers skip it (the macOS app uses `org.nspasteboard.TransientType`).
- **Launching again** shows the settings (like reopening the app on macOS); a manual launch also shows them, because
  Windows hides new tray icons in the overflow and an app that shows nothing looks broken.
- **The CLI** is `OpenTypeless.Cli.exe` next to the app instead of flags on the app binary; `--key-from-keychain` is
  accepted as an alias of `--key-from-credential-store`.
- **Look**: the same design language as the Mac app ([DESIGN-LANGUAGE.md](DESIGN-LANGUAGE.md)), without Liquid Glass; the HUD is a Mica capsule sized to its content,
  in a borderless window cut to that shape. Mica covers the whole window, so the glow round the capsule as a recording
  starts has a window of its own behind it.

- **The quiet sheet (round 11)**: the settings pages (General, Shortcut, Vocabulary & Style, Apps, Providers, Models)
  are flat sheets on `Sheet.Page`, the same design and tokens as macOS (`UI/DesignSystem.cs` `Sheet`, App.xaml's
  `Sheet…Brush` brushes). `PageBase.IsSheet` turns it on: a plain 24 px title, 40 px margins, the system controls'
  brushes re-keyed to the sheet's (`Sheet.PageResources`, WinUI's lightweight styling: buttons, pop-ups and fields
  filled with no border, message bars flat). `CardSection` is a label and rows with a hairline on top of each, no card;
  `CardRow` on a sheet draws no icon (`SheetLook`), and `Sheet.Shape` gives the controls at its end the sheet's 26 px
  shape and the switch `SheetToggleSwitchStyle` (WinUI's ToggleSwitch re-templated to 28 × 16, the calm green on; in
  high contrast the system switch stays). `SheetColumns` lays a page out in two columns from 860 px of content (General
  uses it); `LandingRow` lets the search land on a setting drawn as a link inside another row (About's links). Home,
  History's list, the sidebar, the capsule and the onboarding keep their own look.

## Verification

- `windows/tests/TypelessCore.Tests`: xUnit tests, all Swift test cases ported (WAV, chunker, joiner, SSE, retry
  classification, timeout, prompt sanitising, reasoning config, mock-server pipeline with a 130 s recording whose every
  chunk fails once, permanent failures, silence skipping, multipart, custom endpoints, polish fallbacks, evaluation
  ledger, hedged clean-up against a per-model fake server, clean-up metrics, the correction learner), plus retry reuse
  of finished chunks, idle-timeout handling, a prompt-integrity check and a check that Windows' ICU provides pinyin.
- End to end against a local OpenAI-compatible mock server, with the app itself and a real WinForms text box as the
  target: hold-to-talk, tap for hands-free, Esc cancel, injected keys ignored while holding, a combination hotkey
  (Alt + Space, keystrokes swallowed), a 35 s dictation whose first chunk was transcribed during recording, a failure
  while the provider was down followed by Retry from the tray panel, paste with the clipboard restored afterwards, and
  recording a new shortcut on the Shortcut page.
- On-device speech-to-text: xUnit tests with a fake model and a fake downloader (engine and language resolution,
  setup rules with no key, the transcriber as a pipeline route costing $0, the download's checksum, resume, sources,
  free space, cancel and remove), and in CI on both x64 and ARM64 the packaged CLI downloads the real model (cached
  between runs) and transcribes the model's own English and Chinese samples (`scripts/ci/run_ondevice.py`).
- `OpenTypeless.Cli`: chunk analysis on an 86 s speech file (4 chunks, every cut at a true pause), the full pipeline
  with injected 503s, 44.1 kHz stereo input through the Media Foundation transcoder, and an evaluation dry run.
- UI: every page in Chinese and English (or one language with `--lang`), the tray panel and each HUD state via `--snapshot-ui`, and live on-screen captures.

## UI parity checklist

- **Popover**: header (tile, name, status pill), setup warnings with Fix, last failed dictation with Retry, 5 recent items (click to copy, check mark; with none yet, "Hold [keys] and speak" and the tip), footer (Settings, History, Scratchpad, Paste last dictation, Undo last insertion, Quit); a right-click on a recent item offers Redo clean-up.
- **General** (two columns on a wide window: permissions, inserting text, microphone, about | while recording, preferences, settings file, updates): permissions, language (System or one of the nine UI languages), open at login (+ error / approval footer), restore clipboard, fit spacing and capitalisation to the surrounding text, press Return / Enter after inserting, spoken line breaks, sounds, maximum recording (1–60 min).
- **Shortcut**: current keys (large key caps), record / cancel, presets, how it works (with "Hold + Shift: translate" while translation mode is on, "Hold + Ctrl: edit the selection" while command mode is), edit selected text by voice (switch; switch key picker, with the clash with translation's named), finish and send (send key picker), more shortcuts (record / change / clear per action, refusal reason), warnings.
- **Providers**: an expandable card for each provider set up (in use, with a key or address, or added): usage tags, configured pill, API key (password box + Paste), Base URL (+ Reset), get-a-key link, Test connection, what it does and Remove; **Add provider** under the cards, its flyout grouped by what the providers do.
- **Models**: STT provider (or On-device, with the speech model's Download / progress and Cancel / Remove) / model (free text + browse, grouped by vendor when > 40) / spoken language; clean-up toggle / provider / model; backup model toggle / provider / model; missing-key banners.
- **Vocabulary & Style**: vocabulary editor with Import… (CSV or text, previewing what it adds) and Export (CSV or text), "Learn from my corrections" with the learned terms (heard as…, date, remove = never learn again), preferences editor, snippets (an example when there are none; each row edits in place with a trigger box and a multi-line expansion box, or is deleted; a trigger already used can't be saved), translation (switch; target language picker with "Other…" and its name field; switch key picker).
- **Apps**: empty state with Add app; a card per profile (summary when closed; opened: Default / On / Off for clean-up and for Return or Enter, spoken language, the app's own clean-up preferences, what it matches, Remove); Add from the running apps, or a program picked from disk (an app from /Applications on macOS, an .exe on Windows).
- **History**: recording retention picker with the space used; Export (CSV / JSON / Markdown of what the list shows); **Transcribe File…** and dropping files (a dialog with each file's length, the estimate and the Clean up switch); list + detail (status, error, timing, "Translation → …" for a translation, "Edited a selection (N characters)" for an edit, which keeps only its instruction and has no Re-transcribe, inserted text, the text before snippets and the raw text behind expanders, a file's name and progress, a play / pause button with the time while playing, Copy, Cancel, Re-transcribe, a ⋯ menu with Show recording in File Explorer and Export › (Recording (WAV)…, the old Save recording…, and a transcribed file's subtitles and text or Markdown with timestamps, WO-162/163), Delete). Windows' `FileSavePicker` / `FileOpenPicker` are initialised with the window handle and refuse to open when the app runs as administrator, which is explained in a dialog.
- UI language switching instantly, Esc cancel, max-duration auto stop, < 0.4 s accidental tap discarded, "No speech detected", truncation / answer detection fallbacks.
