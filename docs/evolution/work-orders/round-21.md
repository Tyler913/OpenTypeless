# Round 21 work orders (WO-126 onward)

*Judge 17b, 2026-12-22, from `../reviews/round-17b-judge.md` (3.18.0). Every order lands on macOS and Windows together
unless it says otherwise. The usual rules apply:*
- *Each new string gets its translations, and `python3 i18n/check.py` must pass.*
- *Run `dotnet test windows/tests/TypelessCore.Tests` and the `scripts/ci` unittests.*
- ***`Prompts.swift` / `Prompts.cs` stay byte-identical, and `AudioRecorder.swift` / `Audio/AudioRecorder.cs` stay
  untouched.** Each batch's report shows `git diff --stat origin/main -- macos/Sources/TypelessCore/Prompts.swift
  windows/src/TypelessCore/Prompts.cs macos/Sources/OpenTypeless/AudioRecorder.swift
  windows/src/OpenTypeless/Audio/AudioRecorder.cs` empty.*
- *No feature or setting is removed. Every old anchor, deep link and search title still lands.*
- *API keys and instruction text are never logged.*
- *Nothing here needs a local Swift or WinUI build:*
  - *Swift compiles first on CI;*
  - *Windows' app is type-checked on Linux with the stub targets (`-t:Compile`), as in rounds 19–20;*
  - *the CI pictures and audit files are the evidence.*

Version effect (owner's rule): fix-only is a **patch**. UI changes or a feature are a **minor**. A whole-UI or logic
rethink is a **major**, and nothing here is one.

**Fewer, bigger CI runs.** Each batch is built on its own branch, and its orders are committed one by one. Push once,
after the Linux checks pass. The three batches don't share source files, so they can run in parallel and merge in any
order. They meet only in `i18n/strings.json`: add keys, never reorder, and merge by key. If they land together, they ship
as one **3.19.0**. If the owner wants the two MUST-FIXes sooner, WO-130 and WO-131 can go alone as **3.18.1**.

Still parked: **WO-102** (the Ask and follow-up eval; needs the owner's key), WO-77 and WO-87 (both behind an eval).

## Batches

| Batch | Release alone | Orders | Kind | One line |
|---|---|---|---|---|
| **A** | 3.18.1 | WO-126, WO-127, WO-128, WO-129 | CI / perf | macOS side check scoped by picture, a gate that holds every line and sees blank text, a fast perf build, timing tests off the coverage leg, `Flush` that doesn't wait on the pool |
| **B** | 3.19.0 (3.18.1 with only 130–131) | WO-130, WO-131, WO-132, WO-133, WO-134 | fix / UI structure | Windows' blank long answer and line-dropping text boxes, Home's mode grid to the edge, your modes as a balanced section of their own, word-whole badges |
| **C** | 3.19.0 | WO-135, WO-136 | feature | A mode per app, and redo a past dictation as a mode |
| **D** | none (eval) | WO-102 | eval | Unchanged; owner's machine |

**Files by batch (no overlap):**
- **A:**
  - `macos/Sources/OpenTypeless/FitProbe.swift`, `SettingsWindow.swift` (the page host's scope tag only), `Onboarding.swift`
    (the step host's scope tag only);
  - `scripts/ci/check_snapshots.py`, `scripts/ci/test_checks.py`, `scripts/ci/trim-allow.txt`;
  - `macos/Package.swift`, `macos/scripts/perf.sh`, the new `macos/PerfBench/` if WO-128 takes that route,
    `.github/workflows/macos.yml`, `.github/workflows/windows.yml`, `.github/workflows/ci.yml`,
    `windows/tests/coverage.runsettings`;
  - `windows/src/TypelessCore/WriteQueue.cs`, `macos/Sources/TypelessCore/WriteQueue.swift`,
    `windows/tests/TypelessCore.Tests/WriteQueueTests.cs`, `CleanupDiffTests.cs`, and the macOS `WriteQueueTests.swift`
    if it exists.
- **B:**
  - `windows/src/OpenTypeless/UI/AskCard.cs`;
  - `windows/src/OpenTypeless/UI/Pages/StylePage.cs`, `windows/src/OpenTypeless/UI/OnboardingWindow.cs`;
  - both `ShortcutPage`s, `DesignSystem.swift`, `DesignSystem.cs`;
  - both `HomePage`s, `testdata/row-fit-cases.json` and its readers in both test suites;
  - the new `windows/tests/TypelessCore.Tests/MultilineTextBoxTests.cs`;
  - `CustomModes.swift`, `CustomModes.cs`, `testdata/custom-mode-cases.json`.
- **C:**
  - `AppProfiles.swift`, `AppProfiles.cs`, `testdata/app-profile-cases.json`, `testdata/settings-transfer-cases.json`;
  - both `AppsPage`s;
  - `SessionController.swift`, `windows/src/OpenTypeless/Session/SessionController.cs`, `SessionController.Automation.cs`;
  - `Automation.swift`, `Automation.cs` (`RedoChoice`), `testdata/app-link-cases.json` if a link carries the choice;
  - both `HistoryPage`s, `windows/src/OpenTypeless/UI/RedoMenu.cs`;
  - `UISnapshots.swift`, `UISnapshots.cs` (sample data only, **no new picture names**, so `check_snapshots.py` stays A's).
- **All:** `i18n/strings.json`, by key.

Notes for the merge:
- A's WO-127 makes the gate hold every `squeezed.txt` / `clipped.txt` line to `trim-allow.txt`, whatever the baseline has.
  Windows' `onboarding-fr-4.png  Pour les longues dictées*` line exists today with no allowance. So A adds it with "WO-134
  removes it", and the merge deletes it once B is in.
- A's WO-127 ink check would fail on Windows' `hud-answer-long.png` until B's WO-130 is in. A lands it **report-only**
  (`--ink-gate` off in `windows.yml`). The merge turns it on.
- A's WO-126 turns macOS' side check back on. If it finds a real cut in a page B or C owns, A allows the line with "WO-1xx
  removes it" and doesn't change that page.
- C's `AppsPage.cs` carries WO-131's one-line fix for that file (B doesn't touch `AppsPage.cs`).

---

## Batch A: the gate, the build, the tests

### WO-126 — macOS' side check, scoped by picture (CI)

**Why**
- macOS can't see a line wider than its window (open since 3.17.0). WO-118's `onAppear` / `onDisappear` didn't tell drawn
  views from hidden ones, because SwiftUI keeps hidden pages and onboarding steps laid out. So `48b279db` set
  `frame = nil` again (`FitProbe.swift:183-187`).
- Windows checks the sides, and macOS has nothing.

**Done looks like**
- A probe knows **which page or step it's part of**, not whether it appeared:
  - an environment value `\.fitProbeScope` (a string, nil by default), set by the host of each page
    (`SettingsWindow.swift`: the selected page's id on its detail view) and each onboarding step (`Onboarding.swift`:
    `"onboarding-\(step)"`);
  - `.fitProbe` reads it into its entry;
  - when a picture is captured, the snapshot names its scope (the page or step it shows), and only entries whose scope is
    nil or equal take part in the side check. The one-line check is unchanged.
- The scope comes from the picture's own name: `FitProbe` already gets the picture name, so a table maps `*-<page>.png` →
  the page id, and `onboarding-<lang>-<n>.png` → `onboarding-<n>`. **`UISnapshots.swift` isn't touched** (C owns it).
  A picture the table doesn't know checks nil-scoped probes only, as today.
- `test_checks.py`: a case for "a frame in another page's scope isn't a clip; one in this page's scope that crosses the
  edge is".

**Acceptance**
- `clipped.txt` on macOS: no line from `onboarding-en-1` (the next step's texts) or `narrow-de-history-long` (Keys &
  modes' texts). Those are 3.17.0's and 3.18.0's false positives.
- A deliberate 900-wide line (debug flag, reverted before merging, as WO-118 did) is listed. The report gives its line.
- Every other macOS `clipped.txt` line is a real cut, allowed with the order that fixes it, or there are none.

**Kind / size** fix (CI) · S. **Files** `FitProbe.swift`, `SettingsWindow.swift`, `Onboarding.swift` (one modifier each),
`scripts/ci/test_checks.py`.

### WO-127 — The gate holds every line, and sees a blank text (CI)

**Why**
- The gate fails a `squeezed.txt` / `clipped.txt` line only if the baseline didn't have it. So when the merge deleted
  the `onboarding-fr-4.png` allowances, the line still there passed (`pr-121/windows/fr-*/squeezed.txt`). An allowance is
  invisible once its line is in a baseline.
- Windows' long answer was blank in every scenario (`pr-121/windows/*/hud-answer-long.png`) and passed every audit, because
  a clear brush fits perfectly.

**Done looks like**
- `squeezed.txt` and `clipped.txt`: **every** line must match `trim-allow.txt`, baseline or not. `trimmed.txt` and
  `wordbreaks.txt` keep WO-91's relative rule.
- A stale allowance (one that matched nothing in any scenario) is listed in the summary as "stale", so it gets deleted.
- **Ink check** (`check_snapshots.py --ink-gate`): for the pictures whose text must be visible, a band must have ink.
  - `hud-answer-long.png`: the band between the question row and the buttons;
  - `hud-answer.png`: the answer's band;
  - `keys-custom-mode-edit-en.png`: the instruction box.
  - The band is found from fixed fractions of the picture's height, as the existing contact-sheet code does, or from
    `layout.txt` if the app writes the frame.
  - "Ink": at least 0.5 % of the band's pixels differ from the band's median colour by ≥ 60 in luminance.
- The check reports in the summary always. With `--ink-gate`, it fails the run. Land it on in `macos.yml` and off in
  `windows.yml` (see the merge notes).
- `test_checks.py`: cases for a blank band and an inked one (small synthetic PNGs), and for the absolute rule.

**Acceptance**
- On this batch's run, the summary lists Windows `hud-answer-long.png` as blank (4 languages × 2 themes), and macOS'
  as inked.
- The only Windows squeezed lines are the two allowed in `trim-allow.txt` plus the temporary `onboarding-fr-4.png` one
  (merge note).
- The scripts' unittests pass (count in the report).

**Kind / size** fix (CI) · S. **Files** `scripts/ci/check_snapshots.py`, `scripts/ci/test_checks.py`,
`scripts/ci/trim-allow.txt`, `.github/workflows/macos.yml`, `.github/workflows/windows.yml` (the flag).

### WO-128 — The perf build in under 150 s, for real (CI, performance)

**Why**
- WO-117 split the budgets into `TypelessCorePerfTests`, but `perf.sh` runs `swift build -c release --build-tests`.
  That builds **every product in release**, including the `OpenTypeless` app target (all of SwiftUI, whole-module), plus
  both test targets. It took about 253 s against the 150 s target, and the step's timeout is still 10 minutes
  (`macos.yml:86`).

**Done looks like**
- Only `TypelessCore` and the perf tests are built in release. Either route is fine; the report says which, with the
  times:
  1. **A bench package:**
     - `macos/PerfBench/Package.swift`, with a path dependency on `..`. The main package gains
       `products: [.library(name: "TypelessCore", targets: ["TypelessCore"])]`, which changes nothing else.
     - The perf tests move there.
     - `perf.sh` runs `swift test -c release` in `PerfBench`. `@testable import` needs `-enable-testing` on
       TypelessCore in release, which a path dependency can't set, so the tests use `public` API or a small
       `TypelessCore.PerfHooks` (public, documented as for the bench).
  2. **Or one build** of `TypelessCorePerfTests` with `swift build -c release --target TypelessCorePerfTests`, then
     `swift test --skip-build`, if SwiftPM links the bundle without building the app (measure; SwiftPM 6 may).
- `scripts/test.sh` still runs every test in debug, the perf suite included (skipping its budgets).
- `macos.yml`: the timeout goes back to **6 minutes** once a run shows the new time, in the same PR.

**Acceptance**
- The log's `release build:` line is **≤ 150 s** on the arm64 runner. The whole step is under 4 minutes, and there's no
  "Slow performance build" warning.
- The budget table has the same check names as 3.18.0, none over budget.
- `scripts/test.sh` runs as many tests as before (both counts in the report).

**Kind / size** fix (CI) · S–M. **Files** `macos/Package.swift`, `macos/scripts/perf.sh`, `macos/PerfBench/**` (route 1),
`macos/Tests/TypelessCorePerfTests/**` (moved, route 1), `.github/workflows/macos.yml`.

### WO-129 — Timing tests off the coverage leg, and a `Flush` that doesn't wait on the pool (CI, performance)

**Why**
- The three limits raised in the 3.18.0 merge (`CleanupDiffTests` 10 → 30 s, `WriteQueueTests` 2 → 30 s, and
  `RaceBillingTests.swift` on macOS Intel) were blamed on a slow thread pool. But both .NET failures were on the
  **en-US** leg, and that's the only leg with `--collect "XPlat Code Coverage"` (`ci.yml`, `coverage: true`).
  - Coverlet instruments every line of TypelessCore. The diff test took 0.24 s locally and 10.6 s there.
- `WriteQueue.Flush` waits for the pool's `Task.Run(Drain)` to start, instead of writing what's left itself
  (`WriteQueue.cs:60, 87-99`). So at quit a busy pool can make the app's 2 s budget lose a write.

**Done looks like**
- **Timing tests in their own trait:** `[Trait("Category", "Timing")]` on every test with a wall-clock limit (the diff test,
  the WriteQueue tests, Latency, and any `Stopwatch` assertion; the report lists them).
  - The en-US leg runs coverage with `--filter "Category!=Timing"`, then runs `--filter "Category=Timing"` without
    coverage, in the same job.
  - The other three legs are unchanged.
- **The original limits come back** on the timing tests: 10 s for the diff, the app's 2 s `Flush` default. The
  30 s `Patience` constant goes.
- **`Flush` drains on its caller's thread** when the worker hasn't taken the next write. The worker and Flush take writes
  from the same list under the lock, so each write still happens once, in order, and `_inFlight` is honoured. Same on
  macOS (`WriteQueue.swift`) if its `flush` has the same wait.
  - New test: `FlushWritesEvenWhenThePoolIsBusy`. It fills the pool with blocked work items
    (`ThreadPool.SetMinThreads` low, N × `ManualResetEventSlim.Wait`), enqueues, and `Flush(2 s)` returns true.
- `RaceBillingTests.swift`: leave the 30 s wait. Log the actual wait in the test's output so a future run says how long
  it really took.

**Acceptance**
- `dotnet test` passes on all four legs with the original 10 s / 2 s limits, on the PR's run and on one re-run (both
  links in the report).
- Coverage still reported, within 1 point of 3.18.0's figure.
- `FlushWritesEvenWhenThePoolIsBusy` passes locally 20 times in a row (count in the report).

**Kind / size** fix (CI, robustness) · S. **Files** `.github/workflows/ci.yml`, `windows/tests/coverage.runsettings`,
`windows/src/TypelessCore/WriteQueue.cs`, `macos/Sources/TypelessCore/WriteQueue.swift`,
`windows/tests/TypelessCore.Tests/WriteQueueTests.cs`, `CleanupDiffTests.cs`, the other timing tests' trait lines.

Batch A alone: **3.18.1** (a patch).

---

## Batch B: the regressions, and the structure your modes need

### WO-130 — Windows: a long answer is drawn again, faded at its edges (MUST-FIX)

**Why**
- Every Windows `hud-answer-long.png` in 3.18.0 shows the question, the scroll bar and the buttons, but **no answer
  text**. 3.17.0 showed lines 18–30 (`pr-120/windows/en-light/hud-answer-long.png`).
- WO-122's `AskCard.cs` `Fade()` sets the answer's `Foreground` to a `LinearGradientBrush` in `Absolute` mapping from 0 to
  the text's height. WinUI maps a text brush per line box, so the visible lines get the clear stops.

**Done looks like**
- The answer's `Foreground` is always a plain brush: the theme's text, or secondary while dimmed. `Recolor()` / `Plain()`
  stay for the dimming.
- The fade is **two overlays** in the scroll view's grid cell, 12 high, `IsHitTestVisible = false`, at the top and the
  bottom. Each is a vertical gradient from the card's own fill (read from the card's background brush, refreshed on theme
  change) to the same colour at alpha 0. Each is shown under the same rule as today (top when scrolled from the start,
  bottom when there's more below).
  - Or a composition mask on the `ScrollViewer`'s visual (`CompositionMaskBrush` with a gradient), if the card's fill
    isn't solid. The report says which.
- Short answers (`hud-answer.png`) and the follow-up (`hud-answer-followup*.png`) are unchanged.

**Acceptance**
- `windows/*/hud-answer-long.png` (4 languages × 2 themes): lines 18–30 are visible, and the top line is visibly faded
  (sample two pixels in the report).
- WO-127's ink check passes for Windows `hud-answer-long.png`. Once both are in, the merge turns on `--ink-gate` in
  `windows.yml`.

**Kind / size** fix · XS. **Files** `windows/src/OpenTypeless/UI/AskCard.cs`.

### WO-131 — Windows: multi-line text boxes keep their line breaks (MUST-FIX, data)

**Why**
- `keys-custom-mode-edit-en.png` on Windows shows only "Turn what I said into a reply email: a greeting, short
  paragraphs and a sign-off.", where macOS shows all three paragraphs of the sample instruction (`UISnapshots.cs:727-730`).
- In `ShortcutPage.cs:308-315` the initializer sets `Text` **before** `AcceptsReturn = true`. A WinUI `TextBox` that's
  single-line when its `Text` is set keeps only the first line.
- `instructionBox.TextChanged += … Save()` then writes the box's text to the mode, so opening a fold can save the cut
  instruction.
- The same order is in:
  - `StylePage.cs:1063-1066` (a snippet's expansion, which is multi-line by design: the sample "daily heading" is
    `"## {date:yyyy-MM-dd}\n- "`);
  - `StylePage.cs:1242-1245` (the Style editors);
  - `OnboardingWindow.cs:798-801` (the try box);
  - `AppsPage.cs:446-449` (C fixes that one, see the merge notes).

**Done looks like**
- In each multi-line `TextBox` initializer, `AcceptsReturn` and `TextWrapping` come **before** `Text`. Or `Text` is set
  after construction, with a one-line comment saying why the order matters.
- `Save()` for the mode ignores the first `TextChanged` that comes from the box loading (text unchanged from the mode's
  own), so a fold that's only opened never writes.
- **A Linux guard** in `windows/tests/TypelessCore.Tests` (not `scripts/ci`, which is A's): a source-reading test,
  `MultilineTextBoxesSetAcceptsReturnFirst`:
  - it reads `windows/src/OpenTypeless/**/*.cs`;
  - it finds `new TextBox` initializers that contain `AcceptsReturn = true`;
  - it fails if `Text =` comes before it.
  - It runs in `dotnet test` on Linux. `AppsPage.cs` will fail it until C is in, so the test lists that file as a known
    exception ("WO-135 fixes it"). The merge removes the exception.

**Acceptance**
- `windows/en-light/keys-custom-mode-edit-en.png` shows the instruction's three paragraphs, as macOS' does.
- The new test passes, and fails if the order in `ShortcutPage.cs` is put back (the report says it was tried).

**Kind / size** fix · XS. **Files** `windows/src/OpenTypeless/UI/Pages/ShortcutPage.cs`, `StylePage.cs`,
`windows/src/OpenTypeless/UI/OnboardingWindow.cs`, `windows/tests/TypelessCore.Tests/MultilineTextBoxTests.cs` (new).

### WO-132 — Home's mode grid runs to the page's edge, in equal columns (UI)

**Why**
- At wide, WO-125's cap (tiles at most 320) plus `62678ce1` (the grid at the left) leave the grid ending at x≈1306 under
  cards that end at x≈1514 (`pr-121/*/en-light-used/wide-en-home.png`). The page's last block stops 200 px short.
- On Windows the columns aren't equal (237, 250 and 304). `TileGrid` sets `MaxWidth` and `HorizontalAlignment.Left`
  without a `Width`, so its star columns size to their content. It also measures its columns from its own shrunken
  `SizeChanged` width (`HomePage.cs:757-776`).
- There are two `<summary>` blocks on `TileMaxWidth` (`HomePage.cs:744-745`).

**Done looks like**
- The grid always spans the column's full width. The number of columns grows with the width instead of the tiles
  growing: `columns = clamp(floor((W + gap) / (minTile + gap)), …, 4)`, with at most **4** across at wide (6 or 12 tiles
  then make 2 or 3 full rows of 4 and 3; a short last row is allowed only at 4). Each tile is `(W − gap × (c−1)) / c`
  wide. That keeps the name and the chevron close (≤ 360) without leaving a hole.
- `TileColumns` / `TileGrid.columns` are one function per app, with shared cases (W, count, minTile → columns) in a new
  `tileColumns` section of `testdata/row-fit-cases.json`. B owns that file this round.
- Windows: the grid's `Width` is set from the **parent's** width (the column), not its own. Columns are star, equal.
- Remove the duplicate `<summary>`.

**Acceptance**
- `wide-en-home.png` (en-light-used, both): the grid's right edge is within 2 px of the Recent card's right edge, and the
  tiles are equal widths (±1). The report gives the x values.
- `default-*-home.png`, `narrow-*-home.png`: unchanged columns (3 and 2), equal widths on Windows.
- No new `squeezed.txt` line.

**Kind / size** UI · S. **Files** both `HomePage`s, `testdata/row-fit-cases.json`, both `RowFit` tests (B owns the cases'
readers).

### WO-133 — Keys & modes: your modes are a section of their own, and the page balances (UI structure)

**Why**
- Your modes sit at the end of the Modes card, under Learn my style, with no heading or count. With 3 modes the left
  column is 934 tall against 532 (macOS) and 955 against 581 (Windows, `pr-121/*/en-light-used/layout.txt`). With 6 the
  card has 12 rows, and the right column ends at y≈310 (`keys-custom-modes-full-en.png`).
- The page already has the tool for this: `ColumnBalance` (WO-54) puts a closing section under the column that ends
  higher.
- Windows' row highlight (the landing highlight, and an open fold's header) starts after the glyph (x≈314 in
  `windows/en-light/keys-custom-modes-en.png` and `keys-custom-mode-edit-en.png`).
- macOS' instruction editor cuts its last visible line flat at the bottom (`macos/en-light/keys-custom-mode-edit-en.png`),
  where the HUD's answer now fades.

**Done looks like**
- **A "Your modes" section**, after Modes, as a closing section placed by `ColumnBalance`:
  - header "Your modes · 3 of 6" with its ⓘ (the help WO-125 wrote moves here);
  - its card holds the custom rows and "+ New mode";
  - with no modes it's one row ("+ New mode"), and its header reads "Your modes".
  - The rows keep WO-123's family. Your modes are a family of their own, so their switches line up with each other.
- Old anchors keep landing: search's "Your modes" and "New mode", and each mode by name, now land in this section (the
  existing cases in `settings-search-cases.json` must pass unchanged).
- At one column (narrow), the section follows Modes, as today's rows do.
- **Highlight:** a row's highlight spans from the card's inner edge, glyph included, on both apps (`CardRow` /
  `RowLayout`'s highlight inset).
- **The macOS editor:** the same 12-pt fade at its scrolled edges as the HUD answer (a mask on `NoteEditor`'s scroll view,
  only where `NoteEditor` is used for an instruction; Style's editors may share it if it's one modifier).

**Acceptance**
- `default-en-keys.png` in en-light-used (both apps): `layout.txt`'s two column heights within **25 %** of each other
  (today 1.76× and 1.64×).
- `keys-custom-modes-full-en.png`: the section header reads "Your modes · 6 of 6", and the right column holds it or the
  columns end within 25 %.
- `keys-custom-modes-en.png` (Windows): the New mode row's highlight starts at the card's inner edge, the glyph inside it.
- `keys-custom-mode-edit-en.png` (macOS): the last visible instruction line fades.
- No new `squeezed.txt` / `clipped.txt` line. Search cases pass on both apps.

**Kind / size** UI · M. **Files** both `ShortcutPage`s, `DesignSystem.swift`, `DesignSystem.cs`, `i18n/strings.json`.

### WO-134 — Whole words in the HUD badge, and Windows onboarding's last squeezed line (fix)

**Why**
- The badge cuts a mode's name inside a word: "Förmliche E-M…" (`pr-121/*/en-light/hud-custom.png`). The rule
  (`CustomModes.badge`) cuts at 14 characters.
- Windows' "Pour les longues dictées — appuyez à nouveau pour terminer" wraps at 146 in a card about 196 wide
  (`pr-121/windows/fr-*/squeezed.txt`, `onboarding-fr-4.png`). WO-119 asked for the card's width less 12 a side (≈172).

**Done looks like**
- `CustomModes.badge(name)`: at most 14 characters. When it must cut, it cuts at the last word boundary (space or hyphen)
  at or after character 6, then "…", so "Förmliche E-Mail-Antwort" → "Förmliche…". A name with no boundary (CJK, one long
  word) keeps today's character cut. Cases in `custom-mode-cases.json` (German, French, a CJK name, a one-word name), read
  by both apps.
- `OnboardingWindow.cs` `GestureCard`: the text block's `Width` (not `MaxWidth`) is the card's width less `Space.M` a side,
  so it doesn't shrink to the longest line's wrap.

**Acceptance**
- `hud-custom.png` (both): "Förmliche…".
- `windows/fr-*/squeezed.txt` doesn't list `onboarding-fr-4.png`. The merge deletes A's temporary allowance.

**Kind / size** fix · XS. **Files** `CustomModes.swift`, `CustomModes.cs`, `testdata/custom-mode-cases.json`,
`windows/src/OpenTypeless/UI/OnboardingWindow.cs` (the `GestureCard` hunk; WO-131 has the try box's).

Batch B alone: **3.19.0** (UI changes), or **3.18.1** with only WO-130 and WO-131.

---

## Batch C: modes where you work

### WO-135 — A mode per app (feature)

**Why**
- Superwhisper switches modes by app, so dictating in Mail gives an email without a second key. Here your modes need
  their own key every time. The Apps page already holds per-app settings (clean-up strength, Return, language, layout),
  and its type says it's modelled on "VoiceInk's modes and Superwhisper's auto-switching" (`AppProfiles.swift:5`).
- 17a and 17b both named it as the next step once modes had shipped.

**Done looks like**
- **Model:** `AppProfile` gains `modeID: String?` (a custom mode's id). nil means "Dictate (the clean-up)", as today. It
  encodes and decodes as an optional key, so old files load unchanged.
  - A profile whose mode was deleted, or is off, falls back to the clean-up. Its summary says "Mode deleted".
  - Cases in `app-profile-cases.json`: set, nil, a dangling id, an off mode.
- **Session:** the **dictation key**, held or tapped, in an app whose profile has a mode, runs that mode (the WO-124 path:
  one request, fallback to the clean-up, the HUD badge). Your modes' own keys still run their own modes anywhere.
  - Tap-to-hands-free in such an app is also run through the mode at its end.
  - Ask, Edit selection and Translate are unaffected.
  - The session note says `mode “Email reply” (custom, from app profile)`.
- **Apps page:** a "Mode" pop-up in the app's fold, first row:
  - "Dictate (clean-up)", then each of your modes by name, then "New mode…", which opens Keys & modes › Your modes;
  - the summary line names it ("Email reply · Englisch · …"), in the UI's language rules (WO-120).
  - With no modes, the pop-up shows only "Dictate" and "New mode…".
- **Settings transfer:** the field rides in the profile. A case in `settings-transfer-cases.json` where an imported
  profile names a mode the file also brings, and one where it names a mode that isn't there.
- **WO-131's fix for `AppsPage.cs:446-449`:** `AcceptsReturn` before `Text`. Then remove the test's exception.
- **Pictures:** in the seeded scenarios, the sample Outlook (Windows) / Mail (macOS) profile gets `modeID =
  "snapshot-mode-email"`. `default-*-apps.png` then shows it in the summary. No new picture name.

**Acceptance**
- Unit cases pass on both apps. An automation test (`SessionController.Automation.cs` and the macOS twin): a profile
  for the fake front app with Email reply; the dictation key's request has `<instruction>` in its system message and the
  answer is inserted. With the mode deleted, the ordinary clean-up runs.
- `default-en-apps.png`, `default-de-apps.png` (dark and used, both apps): the profile's summary names "Email reply",
  uncut, with no new `squeezed.txt` line.
- `git diff origin/main -- '*Prompts.swift' '*Prompts.cs'` is empty.

**Kind / size** feature · M. **Files** `AppProfiles.swift`, `AppProfiles.cs`, `testdata/app-profile-cases.json`,
`testdata/settings-transfer-cases.json`, both `AppsPage`s, `SessionController.swift`, `SessionController.cs`,
`SessionController.Automation.cs`, `UISnapshots.swift`, `UISnapshots.cs` (sample data), `i18n/strings.json`.

### WO-136 — Redo a past dictation as one of your modes (feature)

**Why**
- Superwhisper re-processes a recording with another mode, and MacWhisper re-runs a transcript with a prompt. Here
  History's Redo has "at another strength" and "translated" (`RedoChoice` in `Automation.swift:128` /
  `Automation.cs:132`), but not your modes. That's the natural place to try a mode on something already said.
- A custom-mode record's comparison is titled "What clean-up changed" (`pr-121/*/en-light-used/history-custom-en.png`),
  but it was Email reply that changed it.

**Done looks like**
- `RedoChoice.mode(id)` (C#: `RedoChoice.Mode(string Id)`). The redo runs the record's **raw transcript** through the
  custom mode path (WO-124's `CustomModePrompt`, one request, billed as a clean-up). It falls back as a redo does today:
  the record is unchanged, and the error is shown.
  - If an app link encodes `RedoChoice`, it gets `mode:<id>`, with cases in `app-link-cases.json`.
- The Redo menu (macOS `RedoSubmenus` in `HistoryPage.swift`, Windows `RedoMenu.cs`) gets a submenu "As a mode ▸" with
  each mode that's on, by name. It's hidden with no modes, and disabled for a record with no raw transcript.
- The redone record keeps its earlier version in "Kept versions", as other redos do. It gets `mode = "custom"` and the
  mode's name, so its chip shows.
- History's comparison title for a custom-mode record: "What “Email reply” changed" (the name from the record).
  Otherwise it's unchanged.

**Acceptance**
- An automation test on both apps: redo a sample record as slot 1's mode with the fake provider. The request has the
  instruction, the record's text is the answer, and the kept versions hold the old text.
- `history-custom-en.png` (en-light-used, both): the comparison reads "What “Email reply” changed".
- Unit cases for `RedoChoice` encoding, if it's encoded.
- `Prompts.*` untouched.

**Kind / size** feature · M. **Files** `Automation.swift`, `Automation.cs`, `testdata/app-link-cases.json` (if encoded),
`SessionController.swift`, `SessionController.Automation.cs` (redo), both `HistoryPage`s, `RedoMenu.cs`,
`i18n/strings.json`.

Batch C: **3.19.0** (features).

---

## Next round (not ordered)

- **Onboarding's last step names your modes** ("More: Ask · Translate · Edit selection · Your modes"), once WO-126's
  scope tag in `Onboarding.swift` is in.
- **The panel's "Your modes" tile** could list your modes and their keys in a small fold, instead of only opening
  Keys & modes.
- **Home's activity grid** at the default size has about 40 px of empty band above its month row
  (`windows/de-dark/default-de-home.png`), and shows Jun–Dec only.
- **Subtitles from a file** (MacWhisper's SRT / VTT): it needs segment timings from the provider.
- **WO-102** is still parked. It needs the owner's key.
