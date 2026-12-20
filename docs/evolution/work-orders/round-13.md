# Round 13 work orders (WO-52 onward)

*Judge 13a, 2026-12-19, from `../reviews/round-13a-judge.md`. WO-50 (History compares long dictations) and WO-51 (bounded
lists) are already running and are not repeated here. Every order lands on macOS and Windows together. Usual rules:
eight translations per new string and `python3 i18n/check.py`; `dotnet test windows/tests/TypelessCore.Tests`;
`Prompts.swift`/`Prompts.cs` stay byte-identical; no feature removed; CI pictures are the evidence.*

Version effect (owner's rule): a fix-only order is a **patch** (3.0.x); UI polish or a feature is a **minor** (3.x.0).

Priority order: **WO-52, WO-53, WO-54, WO-55, WO-56, WO-57, WO-58**, then the features **WO-59, WO-60, WO-61, WO-62**.
WO-52, WO-53 and WO-58 touch different files and can run in parallel with WO-50/51. WO-54 waits for WO-51 (both change
column layouts). WO-55 should land early because it makes the other orders' pictures trustworthy.

---

## WO-52 — Small bugs on Home, History and the panel (patch)

**Problems and evidence**

1. macOS History's Delete is invisible in light mode: trash glyph darkest pixel (244,244,242) on the floating bar's
   white (`ci-screenshots main/macos/en-light-used/wide-en-history.png`, x≈1200 y≈932). Dark mode is legible; Windows
   red. `HistoryPage.swift:824-830`.
2. Home's spend caption is cut at the default size ("Speech $0.19 · Clean-u…", both apps,
   `*/en-light-used/settings-en-home.png`); Windows' 2 × 2 tiles also cut "1.5× your typing…" and
   "Speech $0.19 · Cl…" (`windows/en-light-used/wide-en-home.png`). `HomePage.swift:1329-1332`, `HomePage.cs` twin.
3. "7-day streak" appears twice on Home (Dictations tile caption `HomePage.swift:647` and the Activity caption
   `HomePage.swift:106`).
4. The panel's Recent rows keep "- " bullets ("A few things for the release: - Update t…") while Home and History join
   items with " · ". `MenuPopover.swift:631` (`onOneLine`), `PopoverWindow.cs:912` (`Formatting.OneLine`).
5. History's retention menu reads only "1 month ⌄" at 960 (`settings-en-history.png`, both apps): the subject is lost.

**Done looks like**

1. Delete is drawn in the destructive red at rest (or the secondary glyph colour, ≥ 4.5 : 1 against the bar) in light
   and dark; when disabled, at the same dimming as the other disabled actions.
2. The spend caption never truncates: shorten it to the split bar's legend ("Speech $0.19 · Clean-up $0.10" → two
   lines allowed, or "$0.19 + $0.10" with the legend dots), and the speaking-speed caption may wrap to two lines in the
   2 × 2 grid. No tile caption ends in "…" at 960, 1180 or 1600, in en/de/fr/zh.
3. The Dictations tile's caption says something else (e.g. "433 today" moves here and Words shows "this month", or
   "{n} this week"); the streak lives only on the Activity card.
4. The panel uses the same one-line function as Home (`recentLine` / `HomePage.RecentLine`); move it to a shared helper.
5. In the narrow form keep the subject: an icon (waveform) before "1 month", with "Recordings: 1 month" as its
   tooltip/accessible name, or "Audio 1 mo" — whatever fits at 960 in de ("Aufnahmen: 1 Monat").

**Files** `HistoryPage.swift`, `HomePage.swift`, `MenuPopover.swift`; `Pages/HistoryPage.cs`, `Pages/HomePage.cs`,
`PopoverWindow.cs`, `Formatting.cs`; `i18n/strings.json` if captions change.

**Acceptance**: pixel check of the trash glyph (darkest pixel ≤ 120 luminance in light) in the new pictures; no "…"
in Home's tile captions in `settings-*`, `wide-*`, `narrow-*` for every language; panel picture
(`en-dark/popover-en.png`) shows " · ". Core test for the shared one-line helper with a bulleted input.

**Expected effect**: Home +0.5 (mac 8.5 / win 8.0), History +0.5 on macOS, panel +0.5.

---

## WO-53 — Settings consistency pass (patch)

**Problems and evidence**

1. Shortcut: the footnote "A single modifier (Fn, right ⌘…) or a combination (⌥ Space, F5…)" is the footer of *How it
   works* (`ShortcutPage.swift:362-365`), not of *Dictation shortcut* (`wide-en-shortcut.png`: it hangs in the right
   column). Same on Windows.
2. Windows Shortcut shows "Right Alt is AltGr on German or French layouts" as a full primary-text row on an English
   layout (`windows/en-light/settings-en-shortcut.png`). It's a caution: caption style, and only while Right Alt is the
   key.
3. Strike-through runs through the trailing space into the next word in every before/after sample and History's diff
   ("~~um so ~~I", "and~~, uh,~~ invite"; Style, Models, onboarding 1, History; both apps). Strike the words only;
   leave the separating space unstruck.
4. Providers' Base URL is clipped mid-glyph in German narrow on both (`*/de-light/narrow-de-providers.png`). Truncate
   the unfocused value with a middle or tail ellipsis, or give the field the room Paste leaves.
5. Strings: "Speech-to-text and clean-up" vs "Speech to text" (`ProvidersPage.swift:153-155`; Onboarding
   "Speech-to-text" `Onboarding.swift:600` vs Models "Speech to text"); Title Case "Add Snippet" (`StylePage.swift:724`),
   "Transcribe File…" (`HistoryPage.swift:163`), "New Note" among sentence-case buttons; Style's "Import…" vs "Export"
   (macOS) vs "Export ▾" (Windows). Pick sentence case and one hyphenation ("Speech to text") everywhere, and the same
   Export control on both.
6. Providers: On-device's "Models" has no "›" (both); Deepgram is the only "Dg" monogram among real marks (add its
   logo via `scripts/make_logos.py`, or the neutral glyph tile used for Custom).
7. Models: the *Clean-up* section has no ⓘ while *Speech to text* has one; add one that says what clean-up does and
   where the strength lives.
8. Apps: the raw bundle ID ("com.tinyspeck.slackmacgap") is a row of its own above Remove; make it the caption of the
   row with Remove, in tertiary text, or a tooltip on the app's name.

**Files** `ShortcutPage.swift`, `ProvidersPage.swift`, `ModelsPage.swift`, `StylePage.swift`, `HistoryPage.swift`,
`AppsPage.swift`, `Components.swift` (strike runs); the Windows twins in `UI/Pages/*.cs`, `Components.cs`;
`i18n/strings.json` (rename keys, keep the eight translations); `SettingsIndex` entries if titles change.

**Acceptance**: in the new pictures the footnote sits under Dictation shortcut on both; a pixel row through each
strike sample shows the line stopping ≥ 2 px before the next word's first glyph; no clipped glyph in
`*/de-*/narrow-de-providers.png`; `grep -n '"Speech-to-text' macos windows` returns only intentional uses; search
still finds every renamed row (`SettingsIndex` tests pass).

**Expected effect**: Shortcut +0.5, Vocabulary & Style +0.5, Providers +0.5, Apps +0.25, Models +0.25.

---

## WO-54 — Even columns and cards with no holes (minor, after WO-51)

**Problem**: columns and sibling cards end at different heights, leaving holes: General wide (left 671 vs right 771,
`macos/en-light/wide-en-general.png`); onboarding step 4 (Hold-to-talk card taller, `onboarding-en-4.png`, both);
Windows onboarding step 1 sample card ~55 pt empty (`windows/en-light/onboarding-en-1.png`); Home wide Activity card
~50 pt under its grid (`macos/en-light-used/wide-en-home.png`); Home "How it works" columns where one wraps to two lines.

**Done looks like**: `SheetColumns` balances by measured height (assign sections greedily to the shorter column while
keeping each page's reading order rules in `DESIGN.md`), or the page's sections are re-split so both columns end within
24 pt at 1180 and 1600 wide; sibling cards in a row share the tallest card's height (equal-height HStack/Grid); the
Activity card centres its grid or the stat tiles take the row's height; onboarding step 1's card hugs its content.

**Files** `DesignSystem.swift` (`SheetColumns`), `DESIGN.md`, `Onboarding.swift`, `HomePage.swift`; `DesignSystem.cs`,
`OnboardingWindow.cs`, `Pages/HomePage.cs`.

**Acceptance**: a script over the `wide-*` and new `default-*` pictures (WO-55) measures each column's last panel
bottom edge: |left − right| ≤ 24 pt on General, Shortcut, Style, Apps, Providers, Models; sibling cards' bottoms equal
± 1 px on onboarding 4 and Home.

**Expected effect**: General +0.25, Onboarding +0.5, Home +0.25 (looks, both apps).

---

## WO-55 — Pictures of what the owner actually sees (patch, CI only)

**Problem**: (T1) Windows "wide" is clamped to 1028 × 779 by the runner's screen, so Windows' two-column settings
(which the app opens into at 1180 × 760) have never been pictured; (T2) neither app pictures the default 1180 × 760;
(T3) macOS Scratchpad's toolbar and the HUD's glass are missing from the off-screen pictures; (T4) truncation is only
found by eye.

**Done looks like**: the Windows CI job raises the virtual display (e.g. `Set-DisplayResolution 1920 1080` or the
runner's display settings) or renders the page with `RenderTargetBitmap` at 1600 × 1000, and logs the size obtained; a
`default-<lang>-<page>.png` at 1180 × 760 on both; the macOS Scratchpad picture includes its window chrome
(`CGWindowListCreateImage` with the frame); the Windows snapshot run walks the visual tree and writes
`trimmed.txt` with every `TextBlock` whose `IsTextTrimmed` is true (page, text), and CI prints it in the summary.

**Files** `scripts/ci/*`, `.github/workflows/*`, `UISnapshots.swift`, `UISnapshots.cs`.

**Acceptance**: the next run's `main/windows/*/wide-*.png` are ≥ 1400 wide and show two columns on General;
`default-*` exist for both apps; `trimmed.txt` exists and is listed in the run summary.

**Expected effect**: no score by itself; it makes WO-52..54 measurable and stops Windows two-column bugs from hiding.

---

## WO-56 — History that stays fast at 10 000 dictations (minor)

**Problem**: History reads every `session.json` synchronously on the main/UI thread at launch
(`History.swift:268-293`, `History.cs:336` "on the UI thread at launch"), so launch time grows with every dictation the
owner keeps (text is kept forever; only recordings expire). Search filters every record with three
`localizedCaseInsensitiveContains` on each body update (`HistoryPage.swift:359-366`) with no debounce.

**Done looks like**: load off the main thread into a published array (the window shows the first page as soon as the
newest 200 are decoded), or keep a single `history-index.json` (id, date, the three texts, flags) written through
`AppDataWrites` and rebuilt from the folders when missing or stale; search runs on a background task over a
precomputed folded (case- and diacritic-insensitive) copy of the texts, debounced ~120 ms, cancelling the previous one.

**Files** `History.swift`, `HistoryPage.swift`, `Services/History.cs`, `Pages/HistoryPage.cs`,
`PerformanceTests.swift` / the C# perf tests, `macos/scripts/perf.sh`, `windows/scripts/perf.ps1`.

**Acceptance**: new perf budgets with 10 000 seeded records (2 KB of text each): launch-to-main-thread-free under 150 ms
(no `history.load` step over 50 ms in `app.log`), a search keystroke's filter under 30 ms off the main thread; the CI
app log's `history loaded` line still appears; both perf tables in the run summary.

**Expected effect**: Performance +0.5 both (8.0).

---

## WO-57 — Measure clean-up on long dictations and settle the default model (minor)

**Problem**: no eval case is longer than 426 characters (holdout mean 61), but the owner's long dictations (thousands of
characters) go through `SegmentedPolish`; the reference table is from Sep 2026, before the Nov prompt change, and doesn't
include the default `google/gemini-3.8-flash`; onboarding sets `google/gemini-3.1-flash-lite`
(`Onboarding.swift:43`, `OnboardingWindow.cs:51`) while every other path defaults to 3.8-flash
(`Providers.swift:139` and twin), with no data behind either.

**Done looks like**: `eval/polish-long.json`, 12–20 synthetic long dictations (1 000–6 000 characters; zh, en and mixed
zh/en; lists, self-corrections spread across segment boundaries, names repeated far apart) with `mustContain`,
`mustNotContain`, `length` and list checks, run through the same segmentation as the app (add `--segmented` to the eval
CLI if it doesn't already go through `SegmentedPolish`). A new reference table (holdout + long, 2 rounds, ≥ 3 models
including both candidates) in `eval/README.md`. One default for OpenRouter used by onboarding and Settings, chosen from
the table (checks passed first, then p90 total time, then cost), with the reason in the README.

**Files** `eval/*`, `PolishEval.swift`, `OpenTypeless.Cli`, `Onboarding.swift`, `OnboardingWindow.cs`,
`Providers.swift`, `Providers.cs`, `testdata/polish-guard-cases.json` (heaviest legit clean-up of each new case).
Needs an OpenRouter key: the Worker writes the set and the CLI support; the orchestrator (or the owner) runs it with
`--budget-usd 1`.

**Acceptance**: guard tests accept every new case's heaviest legitimate clean-up on both platforms; the README table
is dated Dec 2026; onboarding and `defaultChatModel` agree (a core test pins it).

**Expected effect**: Accuracy / LLM quality +0.5 to +1.0 (by what the run finds and fixes).

---

## WO-58 — One form of address per language (patch)

**Problem**: German mixes du (69 strings) and Sie (22); Home shows both on one card ("Halte Fn und sprich" / "…an Ihrem
Cursor", `macos/de-light/narrow-de-home.png`). Spanish mixes tú (≈52) and usted (≈16). French is almost all vous
(5 tu).

**Done looks like**: German and Spanish use the informal form throughout (as their onboarding and Home headlines
already do); French stays formal; `i18n/check.py` gains a lint that fails when a language uses both sets of pronouns
(word lists per language, with an allow-list for quoted examples).

**Files** `i18n/strings.json`, `i18n/check.py`, regenerated `TranslationsJSON.swift`.

**Acceptance**: `python3 i18n/check.py` passes with the new lint and fails on a test string that mixes forms.

**Expected effect**: de/es polish across every module (+0.25 to the localised looks).

---

## Feature proposals

### WO-59 — "No sound" and wrong-microphone warning in the capsule (minor)

**Why**: Wispr Flow warns while recording when the input is silent (Oct 9, 2026, `research/round11-competitors.md` §3);
round 11's synthesis rated it the best value ÷ effort. Today a muted or wrong mic (a virtual device, AirPods asleep)
records 20 minutes of nothing and fails after release.

**Done looks like**: when the input level stays below the voice-activity floor for 3 s after start (`VoiceActivity`
exists in both cores), the capsule shows a one-line notice in its existing notice style: "No sound from
{device} · Change" (opens General › Microphone); it clears as soon as level appears; Live preview unaffected. Logged.

**Files** `VoiceActivity.{swift,cs}` (pure detector + tests, shared fixture), `HUD.swift`, `HudWindow.cs`,
`SessionController`s, strings. Capsule look stays frozen apart from the notice line.

**Acceptance**: core tests on a silent and a voiced WAV fixture; HUD picture `hud-nosound.png` on both apps.

**Expected effect**: HUD +0.5, Feature completeness +0.25.

### WO-60 — Corrections in the dictionary: "heard → written" (minor)

**Why**: Wispr Flow's dictionary takes "misspelling → correct spelling" pairs; Aqua has Replacements; VoiceInk has Word
Replacements (`research/round11-competitors.md` §3, §5, §7). The owner's daily names that the speech model keeps getting
wrong are fixed deterministically, not by hoping the LLM follows a hint.

**Done looks like**: a vocabulary entry may be `TypeList → Typeless`; the left side is matched whole-word,
case-insensitively (CJK: substring) on the clean-up's output and on the raw transcript when clean-up is off; the right
side is also sent as a vocabulary hint. Add-a-term accepts "a → b" or a second field; CSV import/export carries the pair
(two columns); Learn-from-my-corrections can propose a pair instead of a bare term. Shown in WO-51's bounded list.

**Files** `VocabularyHints`, `VocabularyTransfer`, `CorrectionLearner` (both cores, shared `testdata/` cases), the
Vocabulary section on both apps, the session pipeline step after clean-up. Prompts untouched.

**Acceptance**: core cases (latin and CJK, word boundaries, overlapping pairs, case kept from the right side); CSV
round-trip test; pictures with one pair in the list.

**Expected effect**: Accuracy +0.5, Vocabulary & Style +0.25, Feature completeness +0.25.

### WO-61 — Pause or lower media while recording (minor)

**Why**: Superwhisper offers Keep playing / Pause / Mute / Lower / Muffle (§4); OpenTypeless only mutes the output
(`OutputMute.swift`). Pausing a video or podcast while you speak, then resuming, is what people actually want.

**Done looks like**: General › While recording › "Other audio": Keep playing / Lower / Mute / Pause. Pause pauses only what is
playing and resumes only what it paused (Windows: `GlobalSystemMediaTransportControlsSessionManager`; macOS: the
Worker must find a public way to know something is playing before sending the play/pause media key, and name the
risk; if there is none, ship Lower and Mute on macOS and Pause on Windows only, and say so in the report). Lower ducks to 30 %.

**Files** `OutputMute.swift`, the Windows audio service, both General pages, settings migration from the old switch,
strings.

**Acceptance**: settings migration test (old "mute" on → Mute); manual check noted for the owner; picture of the row.

**Expected effect**: General +0.25, Feature completeness +0.25.

### WO-62 — Import from Typeless, Wispr Flow and others (minor, after WO-60)

**Why**: Superwhisper 3.4.0 (Nov 19, 2026, superwhisper.com/changelog) imports vocabulary and dictation history from
Wispr Flow, Aqua Voice, Typeless and Willow Voice. Switching costs are the main reason people stay.

**Done looks like**: Vocabulary › Import… accepts the dictionary/snippet exports of Typeless (CSV) and Wispr Flow
(CSV, with correction pairs into WO-60's format), showing a preview with counts and skipped rows before saving (as
Wispr's own import does). History import is out of scope unless the formats are documented.

**Files** `VocabularyTransfer`, `Snippets` (both cores, fixtures for each format), the import sheets.

**Acceptance**: fixture files for each format parse to the expected entries on both platforms; preview picture.

**Expected effect**: Feature completeness +0.25.
