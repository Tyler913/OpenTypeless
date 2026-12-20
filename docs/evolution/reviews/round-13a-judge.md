# Round 13a judge: 3.0.1, every module, both apps

*Judge, 2026-12-19. Pictures: `ci-screenshots` branch `main/{macos,windows}/…` ("Pictures of pr-97 at 5de33d1", run
50546904836, the 3.0.1 clean-up pass, so the sidebar foot still reads "3.0.0": the version bump landed after the run, not
a bug). Code read at `claude/judge-13a` (main `d0017b6` + loop log). Every page seen at settings (960 × 660), narrow
(860 × 540), wide (1600 × 1000 macOS; Windows is clamped to 1028 × 779, see T1), bottom-*, en/de/fr/zh, light/dark,
new-user and `-used` states, plus onboarding, HUD, menu-bar panel, Scratchpad and search.*

Scale as before: 10 is better than anything on the market, 5 is the average competitor. Conservative: a score drops for
anything the owner would see in a week of daily use. WO-50 (History "too long to compare") and WO-51 (lists that grow
without bound: Providers' add list, Shortcut's 10 Links, the Vocabulary list) are in progress and are **not** repeated
below, but they still count against today's scores.

## Scores (3.0.1)

| Module | macOS | Windows | Main evidence |
|---|---|---|---|
| Home | 8.0 | 7.5 | Spend caption cut ("Speech $0.19 · Clean-u…") at 960 on both and in Windows' 2 × 2 tiles ("1.5× your typing…", "Speech $0.19 · Cl…", `windows/en-light-used/wide-en-home.png`); "7-day streak" said twice (Dictations tile and Activity caption); wide Activity card ~50 pt empty under the grid (`macos/en-light-used/wide-en-home.png`) |
| General | 8.5 | 8.0 | Clean and calm. Wide columns end 100 pt apart (left 671, right 771, `macos/en-light/wide-en-general.png`); "Check now" text link sits jammed against the switch; Windows' two columns have never been pictured (T1) |
| Shortcut | 8.0 | 7.5 | The footnote on what the dictation key may be ("A single modifier (Fn, right ⌘…) or a combination…") hangs under *How it works* in the right column, not under *Dictation shortcut* (`ShortcutPage.swift:362-365`, `wide-en-shortcut.png`). Windows shows the AltGr caution as a full primary-text row on an English layout (`windows/en-light/settings-en-shortcut.png`) |
| Vocabulary & Style | 7.5 | 7.0 | Strike line runs through the space into the next word ("~~um so ~~I", "and~~, uh,~~ invite") on every sample, both apps; Export vs Import… (macOS) and Export ▾ (Windows) disagree; delete × at (184–188) grey, faint on Windows. List growth is WO-51 |
| Apps | 8.0 | 7.5 | Tidy. Raw bundle ID "com.tinyspeck.slackmacgap" shown as a row; Recommended rows' values ("Light", "Polished") look like controls but are plain text; Windows Slack summary "Eingabe an" (de) is cryptic |
| Providers | 7.5 | 7.0 | Two ways to add (title "+ Add provider" and the "Add a provider" list) on one page; "Speech-to-text and clean-up" vs "Speech to text" (`ProvidersPage.swift:153-155`); Deepgram is the only "Dg" monogram among real marks; Base URL still clipped mid-glyph in de narrow on **both** ("…/api/\\", "…/api/v:", `*/de-light/narrow-de-providers.png`); On-device "Models" still has no "›". Add-list length is WO-51 |
| Models | 8.5 | 8.0 | Still the clearest page. Speech model row shows no price while clean-up does; *Speech to text* has a ⓘ, *Clean-up* has none; onboarding sets `google/gemini-3.1-flash-lite` (`Onboarding.swift:43`, `OnboardingWindow.cs:51`) but every other path defaults to `google/gemini-3.8-flash` (`Providers.swift:139`), so two users with the same key get different speed, cost and output |
| History | 7.0 | 7.0 | "Too long to compare" (WO-50). macOS Delete in the floating bar is invisible in light mode: its darkest pixel is (244,244,242) on the bar's white (`macos/en-light-used/wide-en-history.png` x≈1200 y≈932); in dark it's legible, and Windows draws it red. At 960 the retention menu reads only "1 month ⌄" (of what?). Title-case "Transcribe File…" beside sentence-case buttons |
| Scratchpad / panel / search | 7.5 | 7.5 | Panel's Recent rows keep the list dashes ("A few things for the release: - Update t…") while Home and History join with " · " (`MenuPopover.swift:631` uses `onOneLine`, `PopoverWindow.cs:912` uses `Formatting.OneLine`, Home uses `recentLine`); the "on" tile (Clean-up) is a 2 pt black ring that reads as keyboard focus; macOS Scratchpad's toolbar isn't in the picture (`scratchpad-en.png`, it exists in code: `ScratchpadWindow.swift:229`) |
| Onboarding | 8.0 | 7.5 | Step 4's three cards are unequal heights (Hold-to-talk wraps to 3 lines, others 2, `onboarding-en-4.png`); Windows step 1's sample card has ~55 pt empty under its two lines; Windows "Add a key" sits right after the text instead of at the row's end (step 3) |
| HUD | 8.0 | 8.0 | Frozen and consistent. No warning when the mic gives silence (Wispr has one). macOS glass capsule shows no backing in CI pictures (`*/hud-*.png`): legibility on a busy wallpaper can't be judged from CI |
| Performance | 7.5 | 7.5 | Pipeline is strong (preconnect, hedged clean-up at 0.55 s, segmented long dictations, recorder on its own queue). But History reads every `session.json` on the main/UI thread at launch (`History.swift:268-293`, `History.cs:336`) and re-filters every record with three `localizedCaseInsensitiveContains` per keystroke (`HistoryPage.swift:359-366`): a daily user with thousands of dictations pays both |
| Accuracy / LLM quality | 7.0 | 7.0 | Good guards and a held-out set, but the reference numbers are from Sep 2026, before the Nov prompt change (`eval/README.md` "Reference numbers"), the default clean-up model (gemini-3.8-flash) is not in that table, and no eval case is longer than 426 characters (holdout mean 61): the long dictations the owner makes daily, which go through `SegmentedPolish`, are never measured |
| Feature completeness | 7.5 | 7.5 | Broad (modes, edit-by-voice, translate, snippets, learning, file transcription, links, spend limit). Missing vs the field: no-sound warning, correction pairs in the dictionary, media pause while recording, extra/mouse shortcuts, import from other apps |

Averages: macOS 7.7, Windows 7.4.

## Top 10 concrete bugs (new; WO-50/51 excluded)

1. **macOS History: Delete is invisible in light mode.** Darkest pixel of the trash glyph (244,244,242) on the white
   floating bar, `macos/en-light-used/wide-en-history.png` and `settings-en-history.png`; dark mode is fine; Windows red.
   `HistoryPage.swift:824-830` (`Button(role: .destructive)` inside `FloatingActionBar`; check whether it is the
   `.disabled(files.isActive…)` state or the destructive tint resolving to white).
2. **Onboarding and Settings choose different clean-up models for OpenRouter.** `Onboarding.swift:43` /
   `OnboardingWindow.cs:51` set `google/gemini-3.1-flash-lite`; `Providers.swift:139` (and the C# twin) default to
   `google/gemini-3.8-flash`. The CI Models page shows 3.8-flash, onboarding step 2 shows 3.1-flash-lite.
3. **Home spend caption truncated** at the default size on both apps ("Speech $0.19 · Clean-u…",
   `*/en-light-used/settings-en-home.png`) and in Windows' 2 × 2 tiles also "1.5× your typing…"
   (`windows/en-light-used/wide-en-home.png`). `HomePage.swift:1329-1332`, `lineLimit(1)`.
4. **Panel's Recent keeps list dashes** while Home/History join items with " · " (`macos/en-light/popover-en.png` dark
   variant, `MenuPopover.swift:631`, `PopoverWindow.cs:912`).
5. **Strike-through bleeds into the next word** in every before/after sample and in History's diff ("~~um so ~~I",
   "and~~, uh,~~ invite"): the struck run includes its trailing space. Style, Models, onboarding step 1, History, both
   apps.
6. **Base URL clipped mid-glyph in German narrow, both apps** (`macos/de-light/narrow-de-providers.png` "…/api/\\",
   `windows/de-light/narrow-de-providers.png` "…/api/v:"). Reported as a nice-to-have in 11b, still there.
7. **Shortcut footnote under the wrong section**: "A single modifier … or a combination" is the footer of
   `usageSection` (How it works), `ShortcutPage.swift:362-365`, but it describes the Dictation shortcut row in the
   other column.
8. **German and Spanish mix formal and informal address.** `i18n/strings.json`: de has 22 strings with Sie/Ihr and 69
   with du/dein; Home shows both on one card ("Halte Fn und sprich" / "…erscheint an Ihrem Cursor",
   `macos/de-light/narrow-de-home.png`). es: 16 usted/su vs 52 tú/tu.
9. **Unequal heights leave holes**: General wide columns end 100 pt apart; onboarding step 4 cards (912 vs 898 bottom);
   Windows onboarding step 1 sample card; Home wide Activity card (grid ends ~375, card ~427).
10. **String inconsistencies a daily user sees**: "Speech-to-text and clean-up" vs "Speech to text"
    (`ProvidersPage.swift:153-155`, also Onboarding "Speech-to-text" vs Models "Speech to text"); Title Case
    "Add Snippet" (`StylePage.swift:724`) and "Transcribe File…" (`HistoryPage.swift:163`) among sentence-case
    buttons; "Import…" with an ellipsis beside "Export" without one (macOS Style) and "Export ▾" (Windows Style).

Also seen, smaller: "7-day streak" twice on Home; History's "1 month ⌄" without its subject at 960; the Clean-up
section of Models has no ⓘ; Deepgram's "Dg" monogram; On-device "Models" without "›"; the raw bundle ID row on Apps;
Windows AltGr note shown as a primary row on an English layout; the panel's "on" tile ring reads as focus; Windows
sidebar's Providers dot is ~3 px against macOS' 8 pt.

## Test gaps

- **T1. Windows' two-column settings are never pictured.** The runner's screen clamps "wide" to 1028 × 779
  (content < `TwoColumnsFrom` 820), yet the app opens at 1180 × 760 since 3.0.0. Every Windows two-column layout the
  owner sees is unjudged.
- **T2. The default window (1180 × 760) is pictured on neither app**: "settings" pictures are 960 × 660.
- **T3. macOS Scratchpad's toolbar and the HUD's glass backing** don't appear in the off-screen pictures.
- **T4. No truncation audit.** Truncation is found by eye. WinUI has `TextBlock.IsTextTrimmed`; the Windows snapshot
  run could log every trimmed text per page and fail on new ones.

## What works (keep)

One left edge on every page, single hairlines, a calm palette that holds in dark mode, real provider and model marks,
the Models page's step structure, the menu-bar panel's tiles, a capsule that hasn't regressed, and pages that survive
de/fr/zh at 860 apart from the URL field. The engineering under the pipeline (hedging, segmentation, preconnect,
recorder queue, hang log) is better than most competitors'.
