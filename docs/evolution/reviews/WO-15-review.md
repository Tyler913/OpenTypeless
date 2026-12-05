# WO-15 review: README pictures from CI, FAQ

**Verdict: ACCEPT.** Reviewed at merge `7d9a996` (`git diff daf4a92 7d9a996`). The pictures come from the green CI runs
of `daf4a92`, which also confirm the WO-13 follow-up:

- macOS run 47522190880 (`snapshots-macos-arm64`)
- Windows run 47522193009 (`snapshots-windows-x64`)

## Acceptance

| # | Check | Result |
|---|---|---|
| 1 | From the stated runs, both platforms, no pre-WO-03 look | **Pass.** See "Pictures" below. |
| 2 | Nine READMEs, same set, links resolve, alt texts translated | **Pass.** A script over `README*.md` finds the same 10 images in each of the 9 READMEs. Every `docs/…` image and link resolves, and each README has the FAQ link and the `app.log` Privacy line. The alt texts I sampled (de, ja, zh-CN) use the app's own terms. |
| 3 | FAQ matches the code | **Pass.** See "FAQ, checked" below. |
| 4 | Size and determinism | **Pass.** 649 KB in all. I downloaded both artifacts and ran `scripts/readme_images.py` (venv, `-I`, Pillow 13.0.0) twice into empty folders. Both runs produced the same bytes as the committed files, for all 10 files. |

**Pictures.** I downloaded both artifacts myself and checked the 10 outputs on a contact sheet:

- Home and History are each shown as a macOS/Windows pair, the two panels sit side by side, and Models, Vocabulary
  (WO-13 chips), the capsule and onboarding step 2 are there.
- All of them use the round-2 look: the amber activity map and ink accents, with no blue heatmap and no setup warning
  on the "in use" pages.
- The script only trims transparent margins (the live panel and the capsule) and drops an alpha channel that is fully
  opaque. It never scales up.

## FAQ, checked

| FAQ claim | Where it holds |
|---|---|
| "is damaged" → `xattr` | The README's Install section; the app is not notarised. |
| macOS 26 only | `Package.swift` `.macOS("26.0")`, SpeechAnalyzer and `.glassEffect`. |
| SmartScreen, no admin rights | The README's Install section. |
| Fn opens the emoji picker | The Shortcut banner (`SettingsPages.swift:586`). |
| Right Alt is AltGr on German and French layouts | The AltGr notes in `ShortcutPage.cs`. |
| Not pasted → clipboard + Scratchpad, then Paste last dictation | `SessionController.swift:1491-1499`. |
| Updates once a day from GitHub | `UpdateCheck.swift:100`. |
| OpenRouter's price list | `PriceCatalog.fetch` (`Usage.swift:182`, the public `/models` lists). |
| Windows live preview uses Windows speech recognition | `Audio/LivePreview.cs`. |
| Model downloads | Hugging Face (`ModelDownload.cs`) on Windows, Apple's `AssetInventory` on macOS. |
| Spend reminders at 80 % and 100 % that never stop dictation | `SpendLimit.warningFraction = 0.8`. |
| Recordings kept for a month by default, changed on the History page | `HistoryPage.swift:123` "Keep recordings". |
| Keys: `credentials.json` on macOS, Credential Manager on Windows | `Settings.swift:630-640`, `Credentials.cs` `CredWrite`. |
| The log is at most 2 MB | 1 MB plus one rotated file. |
| Copy diagnostics in General → Updates | WO-12. |

## Notes (non-blocking)

1. FAQ, "Where are my keys…": it opens with "Everything is in one folder", then says that on Windows the keys are in
   Credential Manager. "Everything else is in one folder" would be exact.
2. The window pictures are 1× (960 / 944 px) because the CI runners capture at a scale of 1. A 2× capture would need a
   Retina or 200 % runner; the script would scale it down to 1600 with no change.
3. The privacy line's change from WO-12's draft, to "The log isn't sent anywhere", is the more accurate sentence.

## Score moves

| Dimension | Before | After | Weight | Weighted change | Why |
|---|---:|---:|---:|---:|---|
| J1 | 7.0 | 7.5 | 2 | +1.0 | True, regenerable pictures of both apps, and a FAQ that the code bears out. |
| K1 | 1.5 | 2.0 | 4 | +2.0 | The README now presents both apps truthfully. The rest of K1 is the owner's launch. |

The weighted sum goes from 654.125 to 657.125, so the overall goes from 6.541 to **6.571**.
