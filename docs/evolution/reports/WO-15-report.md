# WO-15 report: README pictures from CI, both platforms, and a FAQ

*Worker, 2026-12-05. Branch `wo-15`, from `claude/evolution-round-2` at daf4a92.*

## Source

Every picture comes from the CI snapshot artifacts of daf4a92. Both runs finished **green**:

- macOS: run **47522190880**, artifact `snapshots-macos-arm64` (`en-dark-live`, `en-light-live`)
- Windows: run **47522193009**, artifact `snapshots-windows-x64` (`en-dark`)

Downloaded to the scratch folder only, never into the repository. A contact sheet of the ten outputs is at
`/private/tmp/claude-501/s/109396144951/scratchpad/wo15/contact-readme.png` (not committed).

## What changed

| File | Change |
|---|---|
| `scripts/readme_images.py` (new) | Takes the macOS snapshots folder, the Windows snapshots folder and an output folder. Uses a fixed list. Drops transparent margins, scales down to a maximum width (never up), strips alpha from opaque pictures, and saves an optimised PNG with no metadata. If any input is missing it writes nothing and exits 1. |
| `docs/images/*` | Six old pictures (2026-11-07) replaced. Four added: `home-windows.png`, `history-windows.png`, `tray-windows.png`, `onboarding.png`. No unreferenced files left. |
| `README.md` + 8 translations | FAQ link in the top link row. The macOS menu-bar panel and the Windows tray panel side by side. Gallery rows: Home macOS/Windows, History macOS/Windows, then Models and Vocabulary & Style. The welcome guide picture under Get started. New alt texts and captions, translated. One Privacy line about `app.log`. |
| `docs/FAQ.md` (new) | Ten short answers. |
| `docs/DEVELOPMENT.md` | One paragraph under Continuous integration: how to download the snapshots and run the script. |

## Pictures

| Output | Source (run) | Size px | Bytes |
|---|---|---|---|
| `home.png` | macOS `en-dark-live/settings-en-home.png` | 960 × 660 | 93,876 |
| `home-windows.png` | Windows `en-dark/settings-en-home.png` | 944 × 651 | 53,138 |
| `history.png` | macOS `en-dark-live/settings-en-history.png` ("What clean-up changed" open) | 960 × 660 | 117,812 |
| `history-windows.png` | Windows `en-dark/settings-en-history.png` (same, open) | 944 × 651 | 70,163 |
| `models.png` | macOS `en-dark-live/settings-en-models.png` | 960 × 660 | 77,695 |
| `vocabulary.png` | macOS `en-dark-live/settings-en-style.png` (WO-13 chips) | 960 × 660 | 70,751 |
| `menu-bar.png` | macOS `en-dark-live/popover-live.png` (trimmed) | 340 × 648 | 64,047 |
| `tray-windows.png` | Windows `en-dark/popover-en.png` | 340 × 582 | 35,498 |
| `recording.png` | macOS `en-dark-live/hud-preview.png` (trimmed) | 420 × 82 | 11,125 |
| `onboarding.png` | macOS `en-light-live/onboarding-en-2.png` | 640 × 612 | 70,093 |
| **Total** | | | **664,198 (≈ 0.65 MB)** |

I checked each one by eye. Nothing is cut through a control, and there is no setup warning on the "in use" pages. All
of them use the round-2 look, with the amber activity map; none shows the old blue heatmap. The bottom edge of Home cuts the Recent card
because the window is 660 px tall. That is how the page looks at its default size.

**Deviation: width.** The order asks for 1600 px (2×). CI runners capture at a scale of 1, so the window pictures
are 960 px (macOS) and 944 px (Windows) wide. The script never scales up, so they stay at that size. The 1600 limit is
still in the script's list: a future 2× capture would be scaled down to it with no code change.

## Acceptance

1. **From the stated run, both platforms, no pre-WO-03 look.** The table above lists each picture's source. The script
   only crops transparent margins, and it does that only on the live macOS captures (`menu-bar`, `recording`). Every other picture
   is the artifact's pixels as they are. Converting an opaque picture from RGBA to RGB doesn't change any pixel. The
   gallery has macOS/Windows pairs for Home and History, and the panels are a pair too.
2. **Nine READMEs, same set, links resolve, alt texts translated.** I checked this with a script over `README*.md`.
   Each README has 10 images, and all nine have the same set. Every `docs/…` image and link resolves, and no file in
   `docs/images` is unreferenced. Alt texts and captions are written in each language, using the app's own terms from
   `i18n/strings.json` (for example 整形で変わった箇所, Was die Bereinigung geändert hat, Vocabulary & Style).
   `python3 i18n/check.py`: 697 strings, 7 languages, 0 problems.
3. **FAQ claims match the code** (see the next section).
4. **Size and determinism.** The pictures total 0.65 MB, under the 3 MB limit. I deleted `docs/images/*.png`, ran the script again,
   and `git status` showed no change. Two runs in a row also gave the same SHA-1 for all 10 files. Pillow 13.0.0. A missing
   input exits 1 and creates no output folder.

## FAQ claims, checked against the code

| Answer | Backed by |
|---|---|
| "is damaged" → `xattr` | `README.md:84` (Install section). The app isn't notarized. |
| macOS 26 only | `macos/Package.swift:19` `.macOS("26.0")`. SpeechAnalyzer: `macos/Sources/OpenTypeless/OnDeviceSpeech.swift:117`. Liquid Glass: `HUD.swift:469` `.glassEffect`. |
| SmartScreen, no admin rights | `README.md:91` |
| Fn opens emoji picker | `Onboarding.swift:586-591`, `SettingsPages.swift:586-589` |
| Right Alt is AltGr on German/French layouts | `windows/src/OpenTypeless/UI/Pages/ShortcutPage.cs:233-234`, `OnboardingWindow.cs:774-775`, `Input/Hotkey.cs:96-107` |
| Not pasted → clipboard + Scratchpad. Paste last dictation | `SessionController.swift:1491-1499` (not editable, or moved away → `copyToClipboard` + `saveToScratchpad`), `:1545` (paste not taken). `TypelessCore/Scratchpad.swift:231-243` (outcomes). Windows `PopoverWindow.cs:589`, `SessionController.cs:916` |
| What leaves the computer | Updates once a day: `SettingsPages.swift:256`, `TypelessCore/UpdateCheck.swift:100`. Windows model download from Hugging Face: `windows/src/TypelessCore/ModelDownload.cs:34-35`, and the model is never bundled: `OpenTypeless.csproj:42-43`. macOS model from Apple: `OnDeviceSpeech.swift:83-91` (`AssetInventory`). |
| Cost, limit reminds at 80% / 100% and never stops dictation | `TypelessCore/SpendLimit.swift:3-10`, `Settings.swift:78-80` (off by default). The limit is on the Models page on Windows too: `windows/.../Pages/ModelsPage.cs`. |
| Data folder, keys, retention, 2 MB log | Folders: `Settings.swift:743-751`, `windows/.../Services/AppPaths.cs:14-16`. Keys: `Settings.swift:630-640` (`credentials.json`, folder 0700) and `Services/Credentials.cs:8-15` (Credential Manager). Retention default of a month: `Settings.swift:60`, `AppSettings.cs:339`. Log: `Diagnostics.swift:12` (1,000,000 bytes) plus one rotated file, `AppLog.swift:52`, so at most 2 MB. |
| Copy diagnostics in General → Updates, no text, no keys | `SettingsPages.swift:238, 259-267`, `GeneralPage.cs:18, 349-358`, `AppLog.swift:144-146` |

## Notes for the Judge

- **Privacy line.** This is WO-12's sentence with one change: "Nothing is sent anywhere" became "The log isn't sent
  anywhere". In a Privacy section that also says audio goes to your providers, the original reads as if it were about
  everything.
- **Captions changed.** The old menu-bar alt text named "this month's spend", which the panel no longer shows. The old
  Vocabulary caption named "words learned from your fixes", which the picture doesn't show. Both are rewritten to match
  what the pictures show.
- The two panels sit side by side at `height="520"`, so they line up even though the source pictures have different
  heights.
- Pictures were not checked on a phone-width GitHub page.
