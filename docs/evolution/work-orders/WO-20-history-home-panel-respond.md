# WO-20: History's actions always fit, and History, Home and the panel answer what you do

*Judge, 2026-12-11. Round 4, batch 1 (in parallel with WO-19 and WO-21). Main dimensions: E7 History & Scratchpad (6.5
at the round-4 baseline), E5 Menu-bar panel / tray (6.75), E2 Home (7.75), E1 Visual identity & design system (6.5),
I3 Cross-platform parity (8.0). One Worker, both platforms. Audit: `../research/audit-round4.md`, findings 1, 4 and 9,
and the motion notes in "Page by page".*

## Why

1. **History's action row overflows once a dictation has a recording** (the normal case). 2.11.0 added **Redo clean-up**
   as a fourth labelled control to a row that never shrinks: macOS `HistoryPage.swift:508-580` (an `HStack` whose two
   menus are `.fixedSize()`), Windows `UI/Pages/HistoryPage.cs:1006-1090` (a horizontal `StackPanel` in an `Auto`
   column, Delete in the next). By my arithmetic, Windows needs ≈ 560 DIP where the detail pane has ≈ 410 at the
   default size, so **Delete is pushed out of the card**; macOS needs ≈ 422 pt (≈ 465 in German) against ≈ 452 at the
   default and ≈ 352 at the minimum, so labels truncate. Apple Mail's and File Explorer's toolbars drop labels before
   they ever clip a control.
2. **The Windows tray band draws Undo last insertion as ✕** (`UI/PopoverWindow.cs:660`, `Glyphs.Cancel`, "dismiss"),
   next to Quit. macOS draws `arrow.uturn.backward` (`Hotkey.swift:147`).
3. **The app doesn't move when you do.** The settings pages change with no transition on macOS (Windows has its
   `EntranceThemeTransition`, `UI/SettingsWindow.xaml:48-52`); History's detail swaps with no crossfade on either; Home's
   figures snap to new values; "Copied" holds 1.2 s on Home and in the panel, 1.5 s in History and the Links list
   (`HomePage.swift:640`, `HomePage.cs:634`, `MenuPopover.swift:255`, `HistoryPage.cs:313, 1024, 1197`). Calm,
   consistent motion is most of what makes Things or Linear feel refined; the tokens are there (`Motion.quick`,
   `.standard`, `Motion.reduced`) and barely used.
4. **Windows Home rebuilds itself on every History change** (`UI/Pages/HomePage.cs:64-66, 87, 104-118`): the figures,
   the trend, up to 371 heatmap squares with their handlers, Spend and Recent, several times per dictation, mostly to
   draw the same thing. macOS diffs.

## What "done" looks like

1. **History's action row, three tiers, both platforms.**
   - **Tier 1 (room for everything):** as now: Copy, Re-transcribe, Redo clean-up ⌄, the recording menu, then Delete
     at the far end.
   - **Tier 2:** Copy and Re-transcribe keep their labels; Redo clean-up and the recording menu become icon-only
     (`arrow.triangle.2.circlepath` style / the matching Fluent glyph already used, with their ⌄).
   - **Tier 3:** every control icon-only.
   - **Delete is visible in every tier**, at the row's end. Every icon-only control has a tooltip (`.help` /
     `ToolTipService`) and an accessible name equal to its label; a menu's name says it opens a menu as now.
   - macOS: `ViewThatFits(in: .horizontal)` over the three tiers (the menus keep `.fixedSize()` inside each tier).
     Windows: the row decides its tier on `SizeChanged` from measured desired widths of tier 1 and tier 2 (measure once
     per dictation and language, not per pixel), no flicker between tiers (2 DIP hysteresis).
   - Icon sizes on `IconSize` tokens; the Windows row's raw 13 / 14 px icons (`HistoryPage.cs:1016-1060`) go.
   - The report gives the arithmetic for en, de and fr at the minimum and default sizes on each platform: which tier
     each lands in and the slack left.
2. **`Glyphs.Undo`** (``, Segoe Fluent Icons "Undo") added next to `Cancel` in `UI/Glyphs.cs`; the tray band's
   Undo uses it.
3. **Motion, both platforms, all on tokens, all off under Reduce Motion / animation effects off.**
   - A new token **`Motion.feedback`, 1.5 s**, `// metric: motion.feedback` on both (equal values), required by
     `test_design_tokens.py`; every "Copied" / ✓ hold in the files you own uses it (Home Recent, History, the panel).
     WO-19 leaves a `// WO-20: Motion.feedback` constant in the Links section; the orchestrator points it at the token
     at merge.
   - macOS: the copy icon's change uses `.contentTransition(.symbolEffect(.replace))`.
   - **History detail crossfade**: macOS `.id(record.id)` on the detail with `.transition(.opacity)` under
     `Motion.standard`; Windows a `ContentThemeTransition` on `_detailHost`'s `ContentTransitions` (`HistoryPage.cs:69`).
   - **macOS settings page change**: an opacity-only crossfade with `Motion.quick` in the detail host of
     `SettingsWindow.swift` (no slide: Windows already has its entrance).
   - **Home's figures**: macOS `.contentTransition(.numericText())` on the four figures with `Motion.standard`;
     Windows updates the figures' text in place (no rebuild, item 4), no animation needed.
4. **Windows Home renders only when what it shows changed.**
   - The three `Changed` events coalesce into one render per burst (a `DispatcherQueueTimer`, 250 ms, restarted on
     each event).
   - Before rendering, a render key of what Home draws (today's and the period's figures, the last 30 days' words, the
     heatmap's levels, Spend's numbers, the Recent list's ids and texts, the language and theme) is compared with the
     last one; unchanged, nothing is rebuilt. Changed figures only: update the figures' `TextBlock`s in place.
   - No render while the settings window is hidden or minimised; one on the next show if the key changed.
   - The Try-it card keeps its state as now.
5. **DESIGN.md**: the Home, History and panel lines that describe the row, the motion and the band's glyph; the
   Motion table gains `feedback`.

## Files owned

- macOS: `HomePage.swift`, `HistoryPage.swift`, `MenuPopover.swift` (the copy feedback only), `SettingsWindow.swift`
  (the detail host's transition only), `DesignSystem.swift` (`Motion.feedback` only).
- Windows: `UI/Pages/HomePage.cs`, `UI/Pages/HistoryPage.cs`, `UI/PopoverWindow.cs`, `UI/Glyphs.cs`,
  `UI/DesignSystem.cs` (`Motion.Feedback` only), `UI/RedoMenu.cs` if the tiers need an icon-only form of its button.
- `scripts/ci/test_design_tokens.py` (the new metric in the required list).
- `docs/DESIGN.md`: §UI's Home, History and panel lines; the Motion line.
- `i18n/strings.json`: append only (no new strings are expected: the icon-only names reuse the labels).
- **Not**: `SettingsPages.swift`, `ProvidersPage.cs`, `ShortcutPage.cs`, `AppsPage.*`, `UISnapshots.*`, the snapshot
  scripts (WO-19); `FocusProbe.swift`, `TextInserter.swift`, `History.*`, `UsageStore.*`, either SessionController
  (WO-21, PR #85); `HUD.swift`, `HudWindow.cs` (the capsule is frozen).

## Plan

1. `git merge --ff-only` the round-4 branch the orchestrator names. Read this order and the audit's findings 1, 4, 9.
2. The action row first (both platforms), then the glyph, then Windows Home's renders, then the motion. Commit after
   each platform.
3. Checks: `python3 i18n/check.py`; `python3 scripts/ci/test_design_tokens.py` (with `motion.feedback`); the
   `scripts/ci` tests; `dotnet test` where .NET exists; prompts' SHA-256 unchanged. **Never run the app or
   `build-app.sh`.**
4. Report: `docs/evolution/reports/WO-20-report.md`, with the width arithmetic, how many renders a dictation causes on
   Windows Home before and after (count the `Changed` raises along one dictation's path in `SessionController.cs` and
   say how many become renders), and a **compile-risks** list per platform (`ViewThatFits` with menus,
   `.contentTransition` availability on the deployment target, `ContentThemeTransition` on a `ContentControl`).

## Acceptance (checkable from code, the token test and, if the Judge can get them, WO-19's pictures)

1. Both builds green; checks pass; `motion.feedback` present and equal on both; no `asyncAfter(… + 1.2)` / `1.5` /
   `Task.Delay(1500)` / `FromSeconds(1.2)` left for copy feedback in the owned files.
2. Three tiers on both, Delete outside the tiers on both; every icon-only control has a tooltip and an accessible name;
   no raw icon `FontSize` in `HistoryPage.cs`'s row. With WO-19's recording in CI: in `narrow-de-history.png` and
   `settings-en-history.png` (both platforms, the seeded dark scenarios) Delete is fully inside the card and no label
   ends in "…".
3. `Glyphs.Undo == ""` and the band uses it; `Glyphs.Cancel` no longer appears in `PopoverWindow.cs`'s band.
4. Each new transition is behind `Motion.reduced` / `Motion.Reduced`.
5. Windows Home: one render per burst, none when the key is unchanged, none while hidden; the report's count shows a
   dictation going from several full rebuilds to at most one.

## Expected score moves

E7 6.5 → **7.0** (the row fits at every size and language; the detail crossfades). E5 6.75 → **7.0** (the right Undo
glyph; one feedback timing). E2 7.75 → **8.0** (figures that roll, not snap). E1 6.5 → **6.75** (motion on tokens on
both, one feedback timing in the system). I3 8.0 → **8.25** (glyph and motion parity). Σ +0.5 + 0.375 + 0.625 + 0.75 +
0.75 = **+3.0**.
