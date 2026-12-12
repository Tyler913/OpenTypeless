# WO-27: Lists that read at a glance: the panel's short stamps and keycap, the Scratchpad's New note, History on the grid

*Judge, 2026-12-11. Round 6 (in parallel with WO-25 and WO-26; **merges last**). Main dimensions: E5 Menu-bar panel /
tray flyout (7.5 at the round-5 final), E7 History & Scratchpad (7.25), I1 Architecture & maintainability (7.0), I3
Cross-platform parity (8.5; 8.75 after WO-26), J3 Observability & diagnostics (7.0). One Worker, both platforms.
Research: `../research/visual-notes-round5.md` items 3, 7 and 10; `../reviews/WO-23-review.md` (Nice);
`../reviews/WO-24-review.md` (Nice). Starting point: `claude/evolution-round-6` at `a6f8364` (2.13.0).*

## Why

1. **The panel's time stamps crowd the dictation out.**
   - "Yesterday 9:04 PM" takes about 30 % of a one-line Recent row (`macos/en-light-used/popover-en.png`,
     `windows/en-light-used/popover-en.png`).
   - So the row it is meant to identify shows only "Weekly sync notes. The onb…".
   - The panel uses `shortStamp` (`MenuPopover.swift:349`, `PopoverWindow.cs:676`), the stamp made for History's
     detail and Settings' captions, where there is room.
   - Mail, Messages and Outlook list a row's day alone once it isn't today: the time is one hover away.
2. **The keycap is cramped, and the rows sit off the labels.**
   - After WO-24's grid pass the gap around "[Right Alt]" in "Hold [Right Alt] and speak" is 4 (`MenuPopover.swift:69`,
     `PopoverWindow.cs:398`). It was 5–6, and it now reads tight.
   - The Today and Recent labels are inset 4 (`Space.xs`), while the row text is inset 8 (`Space.s`). So in both
     panels the labels stick out 4 px to the left of everything under them.
3. **The Windows Scratchpad starts with a lone "+".**
   - It sits on a band about 40 DIP high (`ScratchpadWindow.cs:195-203`), now that the heading moved into the title bar.
     It reads as an unfinished toolbar (`windows/en-light/scratchpad-en.png`).
   - macOS keeps its "Scratchpad" heading with the compose button, which reads as finished
     (`macos/en-light/scratchpad-en.png`).
   - WO-24's review also asked whether the title bar's title follows a language change (`:148`, set once in `Build`).
4. **History is off the grid.**
   - WO-24 left History and Home out of its rhythm pass, because WO-22 held those files.
   - The lint finds 18 values off the grid in `HistoryPage.swift`: 3, 5, 6, 9, 10 and 14 at `:185-202`, `:320-469`,
     `:910` and `:1022-1036`.
   - It finds 19 in `Pages/HistoryPage.cs`: `:56`, `:209`, `:235`, `:607`, `:876-981` and `:1430-1449`.
   - WO-24's lesson stands: most moves are 1–2 px and barely visible. What it buys is one rhythm and a lint that keeps it.
5. **Small parity items left from round 5:**
   - **Same-length edits aren't redrawn.** The Windows panel's `RenderKey` (`PopoverWindow.cs:216-219`) keys records
     on their text's length, so an edit that keeps the length (redo, a style rewrite) isn't redrawn.
   - **No sleep pause on macOS.** macOS `StallWatch` has no sleep pause; Windows pauses on `PBT_APMSUSPEND`. macOS
     relies on the 60 s cap alone, so a sleep shorter than that can still log a false stall.
   - **The snippet editor's padding went opposite ways.** WO-24 rounded its vertical padding down on macOS (10 → 8,
     `SettingsPages.swift:2425`) and up on Windows (10 → 12, `StylePage.cs:706`).

## What "done" looks like

### 1. Short stamps in the panel

- A shared rule in TypelessCore decides what a Recent row shows:
  - **today**: the time;
  - **yesterday**: "Yesterday";
  - **2–6 days ago**: the weekday, abbreviated;
  - **older**: the day and month, without a year unless it's another year.
- The rule lives in `macos/Sources/TypelessCore/RecentStamp.swift` and `windows/src/TypelessCore/RecentStamp.cs` (new).
  - It returns the kind of stamp and the date it formats.
  - The apps format it in the app's language: `Locale.app` on macOS, the culture `Formatting` uses on Windows.
  - Both core suites read `testdata/recent-stamp-cases.json` (new). It holds "now", the dictation's date, the calendar's
    time zone, and the expected kind. Include midnight, the year's turn, a DST day, and exactly 6 and 7 days.
- "Yesterday" is the existing `L("昨天", "Yesterday")`. The weekday and date come from the formatter, so no new strings.
- The row's tooltip and accessible name keep the full date and time (`RecentRow.detail`; the Windows tooltip), so
  nothing is lost.
- Only the panel changes. History, Home's Recent, the Scratchpad and the Settings captions keep `shortStamp`.

### 2. The keycap and the labels

- The gap on each side of the keycap in the status module is `Space.s` (8) on both platforms.
- The Today and Recent labels (and "Click to copy" on the right) take the row's inset, `Space.s`. In the pictures, the
  labels' left edge equals the row text's left edge, ±1 px.
- The rows' hover fill stays where it is.

### 3. The Windows Scratchpad's New note

- The sidebar's first row is **New note**: the + glyph and the label, as a full-width button styled like the list's
  rows. The tooltip says "New note (Ctrl+N)". The accessible name is "New note".
- The 40-DIP band with the lone "+" is gone. Ctrl+N still works.
- The label is the existing `L("新建笔记", "New Note")`. If it reads better in sentence case ("New note"), change the
  English and its seven translations in `strings.json`, and use it on both platforms (the macOS compose button's help
  text too).
- The title bar's title follows a language change while the window is open. If it doesn't, set it where the window
  already reacts to `_language`.
- macOS keeps its sidebar heading and compose button. Its look is the reference here.

### 4. History on the grid

- Every off-grid value in `HistoryPage.swift` and `Pages/HistoryPage.cs` moves to the nearest step that keeps the look:
  - 3, 5, 6 → 4 or 8;
  - 9, 10 → 8 or 12;
  - 14 → 12 or 16.
- Use a `Space` token where one fits. A value stays, with `spacing-exempt: <reason>`, only where it is optical or
  structural.
- Where both platforms set the same thing, they land on the same value. Name any that can't, with why.
- Mark both files `design-spacing: strict`. **Report every change**, old → new, per file and line.

### 5. The strict list

`SPACING_STRICT_FILES` in `test_design_tokens.py` gains these entries, so every one of them stays on the grid:

- `HistoryPage.swift`, `Pages/HistoryPage.cs` (this order);
- `HomePage.swift`, `Pages/HomePage.cs` (marked by WO-25);
- `SettingsWindow.swift`, `UI/SettingsPage.cs`, `UI/SettingsWindow.xaml.cs` (marked by WO-26).

Before WO-25 and WO-26 merge, the test fails on their files: that is why this order merges last. Run it once more
after the merge.

### 6. Parity tail

- **`RenderKey`** keys each record on a hash of its text (or a revision counter), not its length.
- **macOS `StallWatch`** pauses on `NSWorkspace.willSleepNotification` and resumes on `didWakeNotification`, as Windows
  does:
  - pinging stops until the wake;
  - the first reading after the wake is dropped;
  - a generation counter keeps a stale timer from firing.

  Observe the notifications inside `StallWatch.swift`. Don't touch `AppDelegate`'s launch code or `SessionController`.
- **The snippet editor's vertical padding** is the same on both platforms. Use 12 (`Space.m`, Windows' value) unless the
  macOS picture shows it too tall in the grouped form; then use 8 on both. One line in each file.

### 7. DESIGN.md

- The **menu-bar panel** bullet (`:319`): the stamp rule and the keycap gap.
- The **History** bullet (`:318`): one sentence on the rhythm.
- The **Rhythm** bullet (`:314`): the files now strict.
- The §Scratchpad **The window** bullet (`:209`): New note first on Windows.

Nothing else in DESIGN.md.

## Files owned

- macOS:
  - `MenuPopover.swift`, `HistoryPage.swift`, `StallWatch.swift`.
  - `SettingsPages.swift`, **one line** (`:2425`).
  - `ScratchpadWindow.swift`, only the compose button's help text, if the label changes.
- Windows:
  - `UI/PopoverWindow.cs`, `UI/Pages/HistoryPage.cs`, `UI/ScratchpadWindow.cs`.
  - `UI/Pages/StylePage.cs`, **one line** (`:706`).
- TypelessCore:
  - `RecentStamp.swift`, `RecentStamp.cs` (new);
  - one test in each core suite (new files);
  - `testdata/recent-stamp-cases.json` (new).
- `scripts/ci/test_design_tokens.py`: **only** `SPACING_STRICT_FILES`.
- `docs/DESIGN.md`, the bullets above.
- `i18n/strings.json`, append, or the one label change.
- **Not:**
  - `DesignSystem.*`: `shortStamp`, `Formatting.ShortStamp` and `KeyCaps` stay as they are. The keycap's dark edge is
    WO-25's.
  - `HomePage.*` (WO-25 and WO-26), `SettingsWindow.*`, `UISnapshots.*`, `scripts/ci/*` other than the one list
    (WO-26).
  - `HUD.swift`, `HudWindow.cs` (frozen); `SessionController.swift` lines 150–900, `AudioRecorder`.

## Plan

1. Branch from `claude/evolution-round-6`. Read this order, the WO-23 and WO-24 reviews' Nice sections, and
   `reports/WO-24-report.md` (how the grid pass was done and reported).
2. Do the `RecentStamp` rule, its fixture and both tests first. Then macOS: the panel, History, `StallWatch`, the
   snippet line. Then Windows: the panel, `RenderKey`, History, the Scratchpad, the snippet line. Commit after each
   platform. Then the strict list.
3. Checks:
   - `python3 i18n/check.py`;
   - `python3 -m unittest discover -s scripts/ci -p 'test_*.py'`;
   - `dotnet test windows/tests/TypelessCore.Tests` where .NET exists;
   - the prompts' SHA-256 unchanged.

   **Never run the app or `build-app.sh`.**
4. Report: `docs/evolution/reports/WO-27-report.md`. It gives:
   - the stamp rule with examples in en, zh and de;
   - the spacing table;
   - the snippet padding chosen;
   - a **compile-risks** list per platform. At least: weekday formatting with `Locale.app` and with the Windows culture;
     `NSWorkspace`'s notification centre (not the default one); a full-width `Button` as the `ListView`'s header; a
     `TitleBar` title change after `Build`.

## Acceptance

From code and checks:

1. Both builds are green, and all checks pass, including both core suites over `recent-stamp-cases.json`. After the
   batch is merged, `test_spacing_strict_files_are_marked` passes with the seven new entries.
2. The panel's rows on both platforms take their stamp from `RecentStamp`. Their tooltip and accessible name still give
   the full date and time.
3. `RenderKey` changes when a shown record's text changes at the same length. macOS `StallWatch` has the sleep and wake
   observers and a generation check.
4. Both `HistoryPage` files are marked strict and pass `lint_spacing`. The report lists every change. No file outside
   the list above changed.

From CI's pictures (`ci-screenshots` branch, `pr-<n>/{macos,windows}/<scenario>/<file>`), side by side with `pr-88/`:

5. `*/en-light-used/popover-en.png`, `*/de-dark/popover-de.png`, `*/zh-dark/popover-zh.png` (the seeded scenarios):
   - today's rows show a time, and the seeded yesterday rows show "Yesterday" / "Gestern" / "昨天" alone;
   - each row's text runs visibly further than in `pr-88`;
   - the stamps stay right-aligned and quiet.
6. The same pictures and `*/en-dark/popover-en.png`:
   - the keycap has 8 px clear on each side;
   - the Today and Recent labels' left edge is within 1 px of the rows' text.
7. `windows/en-light/scratchpad-en.png`, `windows/en-dark/scratchpad-en.png`:
   - the sidebar starts with a "New note" row with its glyph, aligned with the notes under it;
   - there is no band with a lone "+";
   - the title bar reads "Scratchpad".

   `windows/zh-light/scratchpad-zh.png` reads 草稿本 in the title bar and 新建笔记 on the first row.
8. `*/en-dark/settings-en-history.png`, `*/en-dark/narrow-en-history.png`, `*/en-dark/wide-en-history.png`:
   - nothing clipped;
   - rows still on one leading edge;
   - the action row and the list's group labels within 4 px of where they were in `pr-88`.
9. Every `hud-*.png` is pixel-identical to `pr-88`'s.

## Expected score moves

- **E5 7.5 → 8.0.** Recent rows show the dictation rather than the date, the keycap breathes, the labels and rows share
  one edge, and a same-length edit is redrawn.
- **E7 7.25 → 7.5.** The Windows Scratchpad's sidebar starts like a finished list. History's rhythm is barely visible,
  so it adds nothing here.
- **I1 7.0 → 7.25.** History, Home and the settings window's two files are held to the grid by the lint: seven more
  strict files and about 45 values moved.
- **I3 8.75 → 9.0.** One stamp rule from a shared fixture, the same snippet padding, and the sleep pause on both.
- **J3 7.0 → 7.25.** No false stall after a short sleep on macOS either.

Σ 1.5 × 0.5 + 1 × 0.25 + 4 × 0.25 + 3 × 0.25 + 3 × 0.25 = **+3.5**.
