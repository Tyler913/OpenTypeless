# Round 20 work orders (WO-116 onward)

*Judge 17a, 2026-12-22, from `../reviews/round-17a-judge.md` (3.17.0). Every order lands on macOS and Windows together
unless it says otherwise. The usual rules apply:*
- *Each new string gets its translations, and `python3 i18n/check.py` must pass.*
- *Run `dotnet test windows/tests/TypelessCore.Tests`.*
- ***`Prompts.swift` / `Prompts.cs` stay byte-identical, and `AudioRecorder.swift` / `Audio/AudioRecorder.cs` stay
  untouched.** Each batch's report shows `git diff --stat origin/main -- macos/Sources/TypelessCore/Prompts.swift
  windows/src/TypelessCore/Prompts.cs macos/Sources/OpenTypeless/AudioRecorder.swift
  windows/src/OpenTypeless/Audio/AudioRecorder.cs` empty.*
- *No feature or setting is removed.*
- *Every old anchor, deep link and search title still lands (`testdata/settings-page-cases.json`,
  `settings-search-cases.json`).*
- *The CI pictures are the evidence. That includes `trimmed.txt`, `wordbreaks.txt`, `squeezed.txt`, `clipped.txt`,
  `layout.txt` and `sidebar.txt`.*

Version effect (owner's rule): fix-only is a **patch**. UI changes or a feature are a **minor**. A whole-UI or logic
rethink is a **major**, and nothing here is one.

**Fewer, bigger CI runs.** Each batch is built on its own branch, and its orders are committed one by one. Don't push
between orders. Run the Linux checks locally (`dotnet test`, `i18n/check.py`, the `scripts/ci` unittests,
`test_design_tokens.py`), then push once. The three batches don't share source files, so they can run in parallel and
merge in any order. They meet only in `i18n/strings.json`: add keys, never reorder, and merge by key. If they land
together, they ship as one **3.18.0**.

Still parked: **WO-102** (the Ask and follow-up eval; needs the owner's key), WO-77 and WO-87 (both behind an eval).

## Batches

| Batch | Release alone | Orders | Kind | One line |
|---|---|---|---|---|
| **A** | 3.17.1 | WO-116, WO-117, WO-118 | fix / CI | A deterministic early clean-up test, a faster perf build, and macOS' side check back |
| **B** | 3.18.0 | WO-119, WO-120, WO-121, WO-122 | fix / UI | Windows onboarding, Apps' language name, Windows details, Scratchpad and HUD details |
| **C** | 3.18.0 | WO-123, WO-124, WO-125 | UI / feature | The modes family has one layout, then your own modes |
| **D** | none (eval) | WO-102 | eval | Unchanged; owner's machine |

**Files by batch (no overlap):**
- **A:**
  - `macos/Tests/TypelessCoreTests/EarlyPolishTests.swift`, `windows/tests/TypelessCore.Tests/EarlyPolishTests.cs`;
  - `macos/Package.swift`, `macos/Tests/TypelessCoreTests/PerformanceTests.swift` (moved to a new
    `macos/Tests/TypelessCorePerfTests/`), `macos/scripts/perf.sh`, `macos/scripts/test.sh`,
    `.github/workflows/macos.yml`;
  - `FitProbe.swift`;
  - `scripts/ci/check_snapshots.py`, `scripts/ci/test_checks.py`, `scripts/ci/trim-allow.txt`.
- **B:**
  - `OnboardingWindow.cs` (Windows only; `Onboarding.swift` untouched);
  - both `AppsPage`s;
  - `AIProvidersPage.cs`, Windows `GeneralPage.cs` (Recording & text: the number box only);
  - both `ScratchpadWindow`s;
  - `HUD.swift`, `HudWindow.cs` (not `HudModel.cs`).
- **C:**
  - both `ShortcutPage`s, `DesignSystem.swift` (`RowLayout`), `DesignSystem.cs` (`CardRow`), `RowFit.swift`,
    `RowFit.cs`, `testdata/row-fit-cases.json`;
  - new `CustomModes.swift` / `CustomModes.cs` and `CustomModePrompt.swift` / `CustomModePrompt.cs` in TypelessCore,
    new `testdata/custom-mode-cases.json`, `testdata/custom-mode-prompt-cases.json`;
  - `PolishClient.swift`, `PolishClient.cs`;
  - `Shortcuts.swift`, `Shortcuts.cs`, `DictationSession.swift`, `DictationSession.cs`, `testdata/session-cases.json`;
  - `Hotkey.swift`, `Input/HotkeyMonitor.cs`;
  - both `SessionController`s (and `SessionController.Automation.cs`);
  - `Settings.swift`, `Services/AppSettings.cs`, `SettingsTransfer.swift`, `SettingsTransfer.cs`,
    `testdata/settings-transfer-cases.json`;
  - both `HomePage`s, `Components.swift` / `Components.cs` (`HomeMode` and the tile), `MenuPopover.swift`,
    `PopoverWindow.cs`;
  - `History.swift`, `Services/History.cs`, both `HistoryPage`s;
  - both `SettingsIndex`es, with `settings-search-cases.json`;
  - `UISnapshots.swift`, `UISnapshots.cs`, `TrimAudit.cs`.
- **All:** `i18n/strings.json`, by key.

Notes for the merge:
- B's WO-119 makes the three `onboarding-fr-4.png` lines in `trim-allow.txt` stale. A stale line allows nothing, so B
  doesn't edit the file, which belongs to A. When the batches are merged, delete those three lines.
- A's WO-118 turns a check back on. If its run finds a cut in a page that B or C owns, A allows it in `trim-allow.txt`,
  with the picture, the text and "WO-1xx removes it". A doesn't change that page.
- C's pictures are new files, so A's gate sees no baseline for them. It treats a picture with no baseline as having
  nothing new, which is how it works today.

---

## Batch A: the tests and the gate

### WO-116 — `sharedReuseCases` is deterministic (fix, CI)

**Why**
- `sharedReuseCases` (`macos/Tests/TypelessCoreTests/EarlyPolishTests.swift:219`) failed once on the arm64 runner:
  `sentEarly.count` was 7 where `result.earlyParts + discarded` was 6.
- The test counts **every request the fake server has received** (`EarlyPolishServer.allReceived`), and takes that as the
  number of parts sent early. Two things can send a request that isn't a part:
  - in the "backup" case, a primary slower than `HedgedPolish.defaultHedgeDelay` (0.55 s) on a loaded runner makes the
    hedge send the same part to the backup route, which is served by the same `EarlyPolishServer`;
  - `PartRequest.send` retries once after a transient failure (`maxAttempts: 2`).
- Either way the server sees 7 requests for 6 parts. Also, the wait before the snapshot (`answeredCount ==
  early.started`) can pass while a hedge or retry is still on its way.
- The Windows twin makes the same count (`EarlyPolishTests.cs:167,196`).

**Done looks like**
- The test counts **parts**, not requests. A request is identified by its part (the transcript inside it), and a part
  counts once whichever route or attempt carried it. `EarlyPolishServer` records each request's route (its host),
  and the test compares the **set** of parts sent early with `result.earlyParts` + the discarded answers.
- The test doesn't depend on timing. Either it turns the hedge off (a `hedgeDelay` passed down to `PartRequest.send` for
  tests only, defaulting to today's value, in the **test** helper, not the app's code path), or it waits until the server
  is quiet: no request in flight, `received == answered + cancelled`, for two polls running.
- `waitFor` fails the test on a timeout, instead of returning and letting the next `#expect` fail with a misleading count.
- The same on Windows (`EarlyPolishTests.cs`).
- **Don't** change `EarlyPolish`, `HedgedPolish` or `SegmentedPolish` behaviour. If the fix needs a seam in app code, it's
  a parameter with today's default, and the report says why.

**Acceptance**
- On macOS: `swift test --filter EarlyPolishTests` passes **50 times in a row** with
  `EarlyPolishServer.latency = 0.7` forced for the run (slower than the hedge delay), and 50 times at the default. The
  report gives both counts.
- The same on Windows with `dotnet test --filter EarlyPolish` (50 runs).
- The golden assertions are unchanged (`fresh.text == result.text`, billing per thrown-away answer).

**Kind / size** fix · S. **Files** `macos/Tests/TypelessCoreTests/EarlyPolishTests.swift`,
`windows/tests/TypelessCore.Tests/EarlyPolishTests.cs`.

### WO-117 — The macOS performance build takes under 2½ minutes (CI, performance)

**Why**
- `scripts/perf.sh` runs `swift test -c release --filter PerformanceTests`. That builds **the whole test target** (76
  files, with the swift-testing macros) with whole-module optimisation, to run one file. It took 265 s in 3.16.0 and
  304 s in 3.17.0. The step's timeout was raised to 10 minutes (`macos.yml:79-84`) instead of making it faster.
- The measured code is `TypelessCore`. Only it, and the perf tests' own loops, need to be optimised.

**Done looks like**
- `PerformanceTests.swift` moves to its own test target, **`TypelessCorePerfTests`** (`Tests/TypelessCorePerfTests/`),
  depending on `TypelessCore` only. Whatever helpers it uses from other test files move with it, or are copied.
- In a release build, the big `TypelessCoreTests` target is built **without optimisation**:
  `swiftSettings: … + [.unsafeFlags(["-Onone"], .when(configuration: .release))]` on that target only. `TypelessCore`
  and `TypelessCorePerfTests` stay optimised (`-O`, whole-module), so the budgets measure what they measured before.
- `perf.sh` builds and runs only the perf target where SwiftPM allows it (`swift build -c release --target
  TypelessCorePerfTests`, then `swift test -c release --skip-build --filter TypelessCorePerfTests`). If SwiftPM still
  builds every test target, the `-Onone` above keeps the rest cheap.
- `scripts/test.sh` still runs every test, the perf target included, which skips its budgets without
  `OPENTYPELESS_PERF`, as today.
- The step logs the build's time on its own line ("release build: 118 s") and adds it to the summary table.
- `macos.yml`: the Performance step's timeout goes back to **6 minutes**, and its comment gives the new times.
- If an `actions/cache` of `.build` (keyed on `Package.resolved` and the hash of `Sources/` and `Tests/`) saves a further
  minute, it may be added. It must not be used for a release tag.

**Acceptance**
- On the arm64 runner, the step's build is **under 150 s** (the log line), and the whole step is under 4 minutes.
- Every budget in the summary table has the same check names as 3.17.0, and none is over budget.
- `scripts/test.sh` runs the same number of tests as before plus none lost (the report gives both counts).

**Kind / size** fix (CI) · S. **Files** `macos/Package.swift`, `macos/Tests/TypelessCorePerfTests/PerformanceTests.swift`
(moved from `macos/Tests/TypelessCoreTests/`), `macos/scripts/perf.sh`, `macos/scripts/test.sh`,
`.github/workflows/macos.yml`.

### WO-118 — macOS sees a line wider than its window again (CI)

**Why**
- `2f0a1046` turned off the macOS side check (`FitProbe.swift:158-161`, `clip(entry, frame: nil, …)`), because SwiftUI
  keeps hidden pages and onboarding steps laid out at their last size, and their frames reached past pictures they
  aren't in (Words' rows in `search-de`, the next onboarding step in `onboarding-en-1`).
- That was the only macOS check that sees a non-wrapping line wider than its window: 16b's MF-2 class, which Windows
  still checks. Nothing is cut on macOS today, but custom modes (batch C) bring new names, chips and an editor.

**Done looks like**
- A probe takes part in the side check only while its view is **on screen in the captured window**:
  - each `.fitProbe` records whether it's in the visible hierarchy (`onAppear` / `onDisappear`), and whether its
    ancestors are hidden. A page or step that isn't shown, or is drawn at opacity 0, doesn't count;
  - **and** its frame, in window coordinates, must intersect the window's content rect. A frame wholly outside it
    belongs to something not drawn. A frame that **crosses** an edge is a clip.
- The one-line check stays as it is.
- The fix lives in `FitProbe.swift`. If the capture order needs `UISnapshots.swift`, say so in the report: C owns that
  file this round, so A's change there waits until after C's merge.
- `check_snapshots.py` / `test_checks.py`: a unit case for "a frame wholly outside the picture isn't a clip; one crossing
  the edge is".

**Acceptance**
- The 3.17.0 false positives (`search-de`, `onboarding-en-1`) don't come back.
- A deliberate test, a 900-wide `Text` with `.fixedSize()` in a 640 window (behind a debug flag, not shipped), is listed
  in `clipped.txt`. Remove the test before merging, and give its line in the report.
- macOS `clipped.txt` is empty in every scenario on main's pages, or each line is a real cut, allowed with a pointer to
  the order that fixes it.

**Kind / size** fix (CI) · S–M. **Files** `macos/Sources/OpenTypeless/FitProbe.swift`, `scripts/ci/check_snapshots.py`,
`scripts/ci/test_checks.py`, `scripts/ci/trim-allow.txt`.

Batch A alone: **3.17.1**.

---

## Batch B: details

### WO-119 — Windows onboarding: a link that looks like one, and gesture lines as wide as their card (fix)

**Why**
- The last step's "À régler dans Touches et modes ›" is a `HyperlinkButton` in Windows' accent. Windows' accent is ink,
  so it's drawn RGB 35,35,38, the same as "Demander" next to it, and doesn't read as a link
  (`pr-120/windows/fr-light/onboarding-fr-4.png`; `OnboardingWindow.cs:1000-1013`). macOS draws it in the link blue.
- The gesture cards are about 190 wide, but their lines wrap at 140–155. So French runs to 4 lines
  (`windows/fr-light/squeezed.txt`, allowed in `trim-allow.txt`), where macOS takes 3 at about 175.

**Done looks like**
- The link's label uses the system's link colour, `AccentTextFillColorPrimaryBrush` (and its PointerOver / Pressed
  ramp), not `Brand` ink. It's underlined under the pointer as today. Check both themes: in dark it must not be the body's
  white.
- `GestureCard`: the text column is the card's width less `Space.m` (12) a side. The title and the line stay centred.
- The step's height doesn't change. If the cards get taller, the space under them takes it.

**Acceptance**
- `onboarding-fr-4.png` (Windows, light and dark): the link is visibly coloured (sample it in the report), and every
  gesture line is at most 3 lines.
- `windows/fr-*/squeezed.txt` no longer lists the three `onboarding-fr-4.png` lines. At the merge, delete their
  `trim-allow.txt` lines (see the merge notes).
- `onboarding-{en,de,zh}-4.png` are unchanged apart from the link's colour and the line widths.

**Kind / size** fix · S. **Files** `windows/src/OpenTypeless/UI/OnboardingWindow.cs`, `i18n/strings.json` (if any).

### WO-120 — Apps names a spoken language in the app's language (fix)

**Why**
- An app's summary reads "整理：标准 · English · 自定义整理偏好" in Chinese (`pr-120/*/zh-*/default-zh-apps.png`), because
  `AppsPage.swift:584` / `AppsPage.cs:663` use `nativeName`. WO-111's rule: a name in a sentence or summary is in the UI
  language, and a picker's list keeps native names.

**Done looks like**
- The summary, and a closed pop-up's value, use the UI language's name for the spoken language ("英语", "Englisch",
  "anglais"). Reuse WO-111's table if the speech languages are in it. If not, add a `localizedName(in:)` for
  `AppLanguage` beside `nativeName` in the AppsPage files' own helper, with the 9 names, and cases in the page's tests.
- The pop-up's **list** keeps native names.

**Acceptance**
- `default-zh-apps.png` (both apps) reads "整理：标准 · 英语 · 自定义整理偏好".
- `default-de-apps.png` reads "Englisch".

**Kind / size** fix · XS. **Files** both `AppsPage`s, `i18n/strings.json` (if any).

### WO-121 — Windows details: the AI providers gap, the number box (fix)

**Why**
- AI providers' title-to-banner gap is about 64 px on Windows, against about 40 pt on macOS (`windows/en-light/default-en-ai.png`:
  title baseline y≈63, banner top y≈127). This was 16b's item 8, not ordered.
- "Maximale Aufnahmedauer" has a 140-wide number box for "20 Min.", right-aligned, against macOS' compact field
  (`windows/de-light/default-de-recording.png`, `macos/fr-light/default-fr-recording.png`).

**Done looks like**
- AI providers: with no spend line, the banner sits `Sheet.titleBottom` under the title, as on the other pages. With the
  spend line ("This month $0.41 · No limit ›"), that line takes the title's bottom gap, and the banner or first section
  follows at the section gap.
- The number box is as wide as "999 Min." in the widest language, plus its spin buttons, the same width as General's
  typing-speed box.

**Acceptance**
- `default-en-ai.png` (Windows, en-light): banner top within 44 px of the title's baseline. `en-light-used`: the spend
  line is under the title, as now.
- `default-*-recording.png` (Windows): the box is no wider than General's typing-speed box (`default-*-general.png`).

**Kind / size** fix · XS. **Files** `windows/src/OpenTypeless/UI/Pages/AIProvidersPage.cs`,
`windows/src/OpenTypeless/UI/Pages/GeneralPage.cs` (the number box only).

### WO-122 — Scratchpad and HUD details (UI)

**Why**
- The Scratchpad list wraps "Call Sam back about / the contract." at about 150 in a column of about 210
  (`pr-120/macos/zh-dark/scratchpad-zh.png`).
- The HUD's long answer, scrolled, cuts its top line flat ("17. Switch off the desk lamp." half shown,
  `windows/zh-light/hud-answer-long.png`).
- Windows' finishing state (WO-115) puts "Wird beendet…" **inside** the capsule. The capsule grows from about 50 to 85 tall
  in the last second, so the stop button moves under the pointer. The ring is a thin dark line on the grey stop button
  (`windows/de-light/hud-finishing.png`). macOS shows the word as a notice above the capsule, which doesn't move it.

**Done looks like**
- Scratchpad: a note's title wraps at the row's full width less its padding, on both apps (two lines at most, then "…",
  as today).
- HUD long answer: a 12-pt fade at the top edge while the text is scrolled away from its start, and at the bottom while
  there's more below, on both apps. No fade at either end when it isn't scrolled.
- Windows finishing: "Wird beendet…" is a notice above the capsule, as macOS' is, using the notice placement the HUD
  already has (above, or below when the capsule hangs from the top). The capsule keeps its height.
- The ring is drawn in the accent of the recording state (the same colour as the level bars) at 2 px, on both themes.

**Acceptance**
- `scratchpad-*.png`: "Call Sam back about the contract." on one line (both apps).
- `hud-answer-long.png`: the top edge fades (both apps). `hud-answer.png` (short) has no fade.
- `hud-finishing.png` (Windows, en / de / fr, light and dark): the capsule is the same height as in `hud-recording.png`
  (the report gives both heights from the picture). The notice is above it, uncut, and the ring is visible.

**Kind / size** UI · S. **Files** both `ScratchpadWindow`s, `HUD.swift`, `HudWindow.cs`.

Batch B alone: **3.18.0** (UI changes).

---

## Batch C: your own modes

Order: WO-123 first (the rows custom modes are made of), then WO-124 (the engine), then WO-125 (the surfaces). One branch,
committed one by one, pushed once.

### WO-123 — The modes family has one layout (UI)

**Why**
- Each mode row decides on its own whether its keys stack under its line (WO-110). So one card holds two designs:
  - Edit selection inline, Translate stacked under it (`pr-120/macos/en-light/keys-modes-open-en.png`);
  - Ask inline, then Edit selection and Translate stacked (`windows/zh-light/default-zh-keys.png`).
- A stacked row puts its switch and chevron right after the keys, mid-row: x≈700 in `windows/de-light/wide-de-keys.png`,
  while Live preview's switch is at the card's edge, x≈862. So the switches stand in two columns.
- Custom modes (WO-125) add up to six rows to this card.
- More shortcuts' "Letzte Einfügung widerrufen" wraps to two lines with about 150 px free beside it (both apps,
  `default-de-keys.png`).
- "Tap once: hands-free — For long dictation — press again when done" doesn't mention the pause stop (WO-115) when it's
  on.

**Done looks like**
- **One decision for the family.** The chord rows (Ask's recorder, Edit selection, Translate, and later custom modes)
  stack **together**. The card measures each row's need (`RowFit.stacks(…lineNeed:)`, unchanged), and if any row would
  stack, every chord row stacks. Rows with only a switch or a link (Live preview, Learn my style) keep theirs beside the
  text. A new `RowFit.familyStacks(rows:)` on both apps takes the rows' widths and needs, and returns one answer, with
  cases in `row-fit-cases.json`.
- **A stacked row's controls:** the keys (and "→ English") at the text's leading edge. **The switch and the chevron at the
  card's trailing edge**, on the keys' line, in the same column as every other switch in the card. That's
  `RowLayout` / `CardRow`'s stacked arrangement: leading group, then a spacer, then the trailing group.
- More shortcuts: the title takes the room the chip leaves (no fixed cap). It wraps only when it doesn't fit beside the
  chip.
- How it works › Tap once: with the pause stop on, its line reads "For long dictation — press again, or pause 3 s, when
  done" (the setting's value). With it off, today's line.

**Acceptance**
- `default-{en,de,fr,zh}-keys.png`, `wide-*-keys.png`, `narrow-*-keys.png`, `keys-modes-open-en.png` (both apps): within
  the Modes card, the chord rows are either all inline or all stacked, and every switch's right edge is the same x (±2).
  The report lists the x values from one German picture per app.
- `default-de-keys.png`: "Letzte Einfügung widerrufen" on one line.
- No new `squeezed.txt` line.

**Kind / size** UI · S. **Files** both `ShortcutPage`s, `DesignSystem.swift` (`RowLayout`), `DesignSystem.cs`
(`CardRow`), `RowFit.swift`, `RowFit.cs`, `testdata/row-fit-cases.json`, `i18n/strings.json`.

### WO-124 — Your own modes: the engine (feature)

**Why**
- Superwhisper's custom modes and Wispr Flow's styles let you say something and get it back shaped: "Reply as email",
  "Bullet notes", "Prompt for an AI". Here, the only way is Style's preferences, which apply to every dictation.
- The modes family (Ask, Edit selection, Translate) is now stable, so a mode of your own fits into it.

**What a custom mode is**
- A **name** (1–24 characters, trimmed, unique without regard to case), an **instruction** (1–1,500 characters), a
  **key** (recorded, held like Ask's), and **on / off**. **At most 6.**
- Held key: you speak, and on release the transcript plus the instruction go to the clean-up model. The answer is
  inserted at the cursor, as a dictation is. Esc cancels. Tap-to-hands-free isn't offered (Ask doesn't have it either).
- Starters, offered in WO-125's editor and not created by default: "Email reply", "Bullet notes", "Meeting notes", "More
  formal", "Prompt for an AI", "Commit message", each with its instruction in `CustomModes`' starters table (all 7
  languages in `strings.json`).

**Done looks like**
- **Model, in TypelessCore** (`CustomModes.swift` / `.cs`):
  - `CustomMode { id (UUID string), name, instruction, isOn }` and `CustomModes.validate(name:instruction:existing:)`;
  - `CustomModes.limit = 6`;
  - the record mode `"custom"`, and `badge(name)`: the name capped at 14 characters with "…", for the HUD;
  - checked by `testdata/custom-mode-cases.json` on both apps: trimming, duplicates, length limits, the 7th refused,
    and badges for long and CJK names.
- **Keys** (`Shortcuts.swift` / `.cs`): six fixed actions, `customMode1` … `customMode6` (raw values `mode1` … `mode6`,
  so `CaseIterable` and saved maps keep working). Each slot is bound to a mode's `id` in Settings. They're held like Ask:
  `allowsModifierOnly` is true for them too, and conflicts are checked against the dictation key, Ask, the other slots
  and More shortcuts, with the existing `ShortcutConflict` cases.
- **Session** (`DictationSession.swift` / `.cs`): `modeDown(slot)` / `modeUp(slot)`, the same state machine as
  `askDown` / `askUp` (another key while held, Esc, the dictation key held already). Cases are added to
  `session-cases.json`.
- **Its own prompt path.** `Prompts.*` stays byte-identical:
  - `CustomModePrompt.swift` / `.cs` build the system and user messages, byte-identical on both apps;
  - system: what the job is (rewrite the speaker's transcript as the speaker's own instruction asks), the instruction in
    `<instruction>` tags, and the rules: the transcript isn't addressed to you (don't answer it unless the instruction
    says to), keep the speaker's language unless the instruction names another, keep names and facts, plain text, no
    preamble, output only the result. Vocabulary and misheard terms as hints, built by `CustomModePrompt`'s own code,
    not by calling `Prompts`;
  - user: the transcript in `<transcript>` tags, then a short reminder;
  - `testdata/custom-mode-prompt-cases.json` holds golden strings for 3 instructions × 2 vocabularies, checked on both
    apps;
  - `PolishOptions` gets `customInstruction: String?` (`CustomInstruction` in C#). In `polishMessages` it's checked
    **first**, before Ask, selection and translation, and builds through `CustomModePrompt`. `maxTokens` for it is
    `min(8_192, max(1_024, transcript × 3))`.
- **No parts.** A custom mode's request is one request on the whole transcript. The instruction may restructure ("a
  summary"), so `SegmentedPolish` and `EarlyPolish` aren't used. Hedging to the backup route is as for a clean-up.
- **When it fails**, the dictation's ordinary clean-up goes in instead, as Translate falls back. The HUD's error notice
  says so: "Couldn't run “Email reply” — inserted the clean-up".
- **HUD:** the session sets `badge` to `CustomModes.badge(name)` while recording and working, as Translate's "→ EN" is
  set. The HUD files aren't touched.
- **History** (`History.swift`, `Services/History.cs`): a record gets `mode = "custom"` and `customModeName`. It counts
  as a dictation in `HistoryKinds` (no new chip kind), and its usage is billed as a clean-up.
- **Settings and transfer:** the modes are saved in Settings, and included in the settings file's export and import
  (`SettingsTransfer`, with cases in `settings-transfer-cases.json`). An imported 7th is dropped, with a line in the
  import's note. They're **not** in the sync folder this round.
- **Logs:** "mode “Email reply” (custom)" in the session note.

**Acceptance**
- The new unit cases pass on both apps: modes, session and prompt golden. `dotnet test` and `swift test` are green.
- `git diff origin/main -- macos/Sources/TypelessCore/Prompts.swift windows/src/TypelessCore/Prompts.cs` is empty.
- An automation test (`SessionController.Automation.cs` and the macOS equivalent) holds slot 1 with the fake provider.
  Its request has the instruction in the system message, and the answer is inserted. With the provider failing, the
  clean-up is inserted and the error notice shows.
- With no custom modes, the existing session notes and timings are unchanged.

**Kind / size** feature · L. **Files** new `macos/Sources/TypelessCore/CustomModes.swift`, `CustomModePrompt.swift`,
`windows/src/TypelessCore/CustomModes.cs`, `CustomModePrompt.cs`, `testdata/custom-mode-cases.json`,
`testdata/custom-mode-prompt-cases.json`; `PolishClient.swift`, `PolishClient.cs`; `Shortcuts.swift`, `Shortcuts.cs`;
`DictationSession.swift`, `DictationSession.cs`, `testdata/session-cases.json`; `Hotkey.swift`,
`Input/HotkeyMonitor.cs`; both `SessionController`s and `SessionController.Automation.cs`; `Settings.swift`,
`Services/AppSettings.cs`; `SettingsTransfer.swift`, `SettingsTransfer.cs`, `testdata/settings-transfer-cases.json`;
`History.swift`, `Services/History.cs`; `i18n/strings.json`; the tests beside them.

### WO-125 — Your own modes: Keys & modes, Home, the panel, History, search (feature + UI)

**Done looks like**
- **Keys & modes › Modes:**
  - after the built-in rows, one row per custom mode. Each has the glyph `sparkles` (macOS) / its Fluent equivalent, in
    the page's hue; the name; the instruction's first line, **one line, cut with "…"**, and tagged `expected` for the
    probes; the key chip; the switch; and the chevron, all in WO-123's layout;
  - the chevron opens the mode's fold:
    - Name, a field with a counter at 20 / 24;
    - Instruction, a 4–8-line editor with its own scroller and a counter from 1,200 / 1,500;
    - Key, a recorder as Ask's, with conflicts said in the row ("Already Ask's key");
    - Delete, with Undo in the page's foot, as Words' rows are undone;
  - a last row, "+ New mode", which opens a fold with the six starters as chips ("Email reply", "Bullet notes", …) and a
    "Blank" chip. With 6 modes it reads "6 of 6 modes" and is disabled, with the line "Delete one to add another";
  - the section's help (ⓘ) says what a mode does in one sentence, and that the instruction is sent with what you say.
- **Home:**
  - each mode that's on is a tile after the built-ins, in the same grid (name; "Hold ⌃⌥1"). That's at most 12 tiles,
    4 rows of 3;
  - **the tiles' width is capped at 320** at wide sizes, with the grid centred in the column (16b's item 7). The name and
    chevron stay together.
- **The panel:** one tile, "Your modes · 3", after the built-ins, opening Keys & modes › Modes. Not one tile per mode:
  the panel stays the same height.
- **History:** a custom-mode record shows a chip with the mode's name (`sparkles`), as an app profile's chip shows.
  Search finds the name.
- **Search:** "Your modes", "New mode", and each mode by its name land on its row (`SettingsIndex`,
  `settings-search-cases.json`).
- **Pictures** (`UISnapshots.swift` / `.cs`, with sample modes in the used and dark scenarios: "Email reply", "Notes de
  réunion", and a German one with a long name, "Antwort als förmliche E-Mail"):
  - `keys-custom-modes-{en,de,fr,zh}.png`: the Modes card with the 3 modes, at the default size and `narrow-*`;
  - `keys-custom-mode-edit-en.png`: a fold open with a long instruction;
  - `keys-custom-modes-full-en.png`: 6 modes, "6 of 6";
  - `home` / `wide-en-home` in en-light-used with the modes;
  - `popover-en.png` with the tile;
  - `hud-custom.png`: the badge with the long German name capped;
  - `history-custom-en.png`: the chip;
  - **and `narrow-en-history-list.png`: History's list at the minimum size** (17a issue 7). The snapshot opens the list,
    not the detail. `HistoryPage`'s `detailAlone = UISnapshots.active` becomes a per-picture choice.

**Acceptance**
- Every new picture in all four languages × light / dark where listed. No new unexpected `trimmed.txt`, and no
  `squeezed.txt`, `clipped.txt` or `wordbreaks.txt` line. The instruction's one-line cut is tagged `expected`.
- `wide-en-home.png`: tiles at most 320 wide, the grid centred.
- `popover-*.png`: the panel's height is unchanged with 0 or 6 modes (the report gives both).
- `narrow-en-history-list.png` shows the compact list, uncut.
- Search cases pass on both apps. Old anchors still land.
- Making, editing, deleting (and undoing) a mode works on both apps by hand. The report has one picture of each step
  from a local run.

**Kind / size** feature · L. **Files** both `ShortcutPage`s; both `HomePage`s, `Components.swift`, `Components.cs`;
`MenuPopover.swift`, `PopoverWindow.cs`; both `HistoryPage`s; both `SettingsIndex`es, `settings-search-cases.json`;
`UISnapshots.swift`, `UISnapshots.cs`, `TrimAudit.cs`; `i18n/strings.json`.

**Not now:** a mode per app (chosen by app profile), modes in the sync folder, a mode that acts on the selection, and a
deep link per mode. Each is a later order once modes have been used.

Batch C: **3.18.0** (a feature).

---

## Next round (not ordered)

- **A mode per app:** Apps › an app › "Default mode", so a custom mode is chosen in Mail without its key.
- **Subtitles from a file** (MacWhisper's SRT / VTT): it needs segment timings from the provider.
- **WO-102** still parked. It needs the owner's key.
