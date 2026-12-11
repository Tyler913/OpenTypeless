# WO-20 review: History's actions always fit; History, Home and the panel answer what you do

**Verdict: ACCEPT PENDING CI.** Reviewed at `e83d050` (`git diff fdefac7..e83d050`), from the diff and the code around
it. No picture was available to me and there is no toolchain here. Nothing is blocking. Two items should be fixed in the
same CI round (findings 1 and 2); neither stops acceptance. The E7 score depends on what CI shows with WO-19's seeded
recording: `narrow-de-history.png` and `settings-en-history.png` (dark, both platforms) must show Delete wholly inside
the card and no label ending in "…". If CI shows otherwise, E7 is held and the row comes back as a revision.

Local checks at `e83d050`: `i18n/check.py` (0 problems; no new strings, as the order expected),
`test_design_tokens.py` (19 OK, with `motion.feedback` required), `scripts/ci` tests (69 OK). This order didn't touch
`HUD.swift`, `HudWindow.cs`, either SessionController or `AudioRecorder`.

## Acceptance, item by item

| # | Item | Result | Evidence |
|---|---|---|---|
| 1 | `motion.feedback` on both and equal; no 1.2 / 1.5 copy holds left | **Done** | `DesignSystem.swift` `Motion.feedback: TimeInterval = 1.5 // metric: motion.feedback`; `DesignSystem.cs` `Motion.Feedback = 1500 ms`; `test_design_tokens.py` requires it. Every hold in the owned files uses it: Home's Recent, History's copy, saved recording and export, the panel. The `1.2` hits left (`MenuPopover.swift:310`, `PopoverWindow.cs:387`) are the processing arc's turn, not feedback. The orchestrator's `e83d050` points the Links list at the token on both. |
| 2 | Three tiers on both; Delete outside them; tooltips and names on icon-only controls; no raw icon sizes in the Windows row | **Done (code); the pictures decide E7** | macOS `HistoryPage.swift:516-525`: `ViewThatFits(in: .horizontal)` over `.full / .primary / .icons`, then `deleteButton` (`:627`, `.fixedSize()`) outside it; `ActionLabel` (`:1086`) sets `.labelStyle(.iconOnly)`, `.help(name)` and `.accessibilityLabel(name)` when unlabelled; `RedoMenu(labelled:)`. Windows `HistoryPage.cs:1023-1152`: `* | Auto` grid, Delete in the `Auto` column; tier widths measured once at infinite width (`:1119-1129`), a 2 DIP hysteresis on widening (`:1133`); `RowAction` keeps the name equal to the label and the tooltip equal to the help (or the label when icon-only). Row icons are `IconSize.Medium`. |
| 3 | `Glyphs.Undo` U+E7A7; the band uses it; no `Glyphs.Cancel` in the band | **Done** | `Glyphs.cs` `Undo = ""`, written by `make-icon-font.py`'s new `SYSTEM_ICONS`; `PopoverWindow.cs:662` uses it; `Command` draws a glyph past `Glyphs.Last` as a plain `FontIcon` (the system symbol font, `:691`). |
| 4 | Each transition behind `Motion.reduced` / `Motion.Reduced` | **Done** | History detail: macOS `:52-58` (`.transition(.opacity)`, `.animation(Motion.reduced ? nil : Motion.standard, value: selected)`); Windows `:79` (`ContentThemeTransition`, offsets 0) with transitions taken off for a rebuild of the same dictation and under `Motion.Reduced` (`:495-500`). Settings page crossfade: `SettingsWindow.swift:72-80` (`Motion.quick`, opacity only). Figures: `HomePage.swift:468, 586` `.numericText()` under `Motion.standard`. Symbol swaps: `.symbolEffect(.replace)` with the animation nil under Reduce Motion. |
| 5 | Windows Home: one render per burst, none when unchanged, none while hidden | **Done** | `HomePage.cs:77-81` (a 250 ms `DispatcherQueueTimer`, restarted on every `Changed`), `:138-162` (`RenderIfChanged`: compares `RenderKey()`; figures in place, Recent alone, or a full `Render`), `:119-130` (`WindowShowing`; while minimised it only marks `_stale`, and `AppWindow.Changed` renders it on return; a hidden window has already dropped the page). Along one dictation: create, recording and processing change nothing the key holds; the end gives one burst and one full render, plus possibly one Recent-only replace. That is "at most one full rebuild". |

**Parity.** The same tiers, order and rules on both. Same 1.5 s hold. A detail crossfade on both. The panel's Undo is now
an undo arrow on both. There are two intended differences. Only macOS animates the figures (the order asked Windows for
in-place updates, no animation). macOS gains a page crossfade because Windows already has its entrance transition.

## Findings

1. **Should fix: on Windows, "Copied" can clip the last action for 1.5 s.**
   - What happens: the tier widths are measured once, with the label "Copy" (`HistoryPage.cs:1119-1129`). The copy
     handler then renames it to "Copied" (`:1040-1046`), about 15 DIP wider in English. `actionsHost`'s size doesn't
     change, so no `SizeChanged` re-picks the tier.
   - Effect: at a width within about 15 DIP of the tier-0 boundary, the row grows past its star column for 1.5 s and the
     recording split button is clipped at the right. Delete is safe in its own column.
   - Fix: measure tier 0 and tier 1 with the wider of the two labels. For example, set `copyAction.Rename("Copied")`
     before measuring and back after, or call `Measure` once with each label and keep the maximum.
   - macOS re-picks its tier on the next layout instead (`ViewThatFits`), so there the row may step down a tier while
     "Copied" shows. That is acceptable, and it is better than clipping.
2. **Should fix: Windows Home's in-place update almost never runs.**
   - What happens: `RenderKey().Rest` holds the hash of every day's words and dictations, and `ledger.Today()`,
     `Month()` and `Totals()` (`HomePage.cs:192-203`). Every change that moves the four figures moves those too, so
     `RenderIfChanged`'s figures-only branch (`:148-153`) is effectively unreachable. A dictation always takes the full
     render.
   - Why it's acceptable: that render is right, since the heatmap's today cell and the trend's last bar change too. The
     acceptance count ("at most one full rebuild") is met.
   - What a revision should do: take out the dead branch and `FigureViews`, or say in its comment that it only serves a
     change of the figures with the same ledger. Today that's nothing, because the typing speed isn't one of the three
     events. The code then claims no more than it does.
3. **Note: the Undo glyph's font.** The band's other five glyphs are from the bundled Fluent UI System Icons. Undo is
   Segoe Fluent Icons' U+E7A7, as the order said. Both are Fluent and the same size, but their stroke and metrics
   differ slightly. Adding `arrow_undo` to `FluentIcons.ttf` at the next font regeneration would make the band uniform. On
   Windows 10 the default symbol font is Segoe MDL2 Assets, whose U+E7A7 is also Undo, so nothing breaks there.
4. **Note: raw 5 / 6 padding.** The icon-only padding `Thickness(Space.S, 5, Space.S, 6)` (`HistoryPage.cs:1234`) uses
   raw vertical values to keep the button's height equal to a labelled one's. That's fine, and it goes with batch 2's
   spacing lint.
5. **Note: icon size.** The labelled buttons' icons went from 13–14 to `IconSize.Medium` (16) on Windows. That is the
   order's token rule and Fluent's command-icon size. In the pictures, check that a 16 px icon beside 14 px body text
   doesn't look heavy. If it does, `IconSize.Regular` is the alternative.
6. **Note: the macOS figure roll.** `.contentTransition(.numericText())` animates only a change made while Home is
   open (a dictation finishing with the window up). It doesn't show in pictures and it doesn't run on first open.

**Compile risks in the report, checked:**
- macOS:
  - `ViewThatFits` with menus.
  - `ActionLabel` is `private` at file scope but used inside the internal `RedoMenu`'s body. Its opaque return type
    hides it, so that's fine.
  - `RedoMenu`'s memberwise init with `var labelled = true`. The other caller, `RedoMenu(record:controller:)`, still
    compiles.
  - `.symbolEffect(.replace)` and `.numericText()` are available on the macOS 26 target.
  - `Task.sleep(for: .seconds(Double))` and `DispatchTime + TimeInterval` are fine.
- Windows:
  - `ContentControl.ContentTransitions` exists, and `ContentThemeTransition` has both offset properties.
  - `AppWindow.Changed` is `TypedEventHandler<AppWindow, AppWindowChangedEventArgs>`, matching the handler.
  - The `OverlappedPresenter { State: … }` property pattern is fine.
  - `RedoMenu.Button(…, out TextBlock)` has one caller.
  - `ToolTipService.GetToolTip(…) as string` is fine.
  - `Glyphs.Last` is `internal` in the same assembly.
  - `FiguresCard` is now an instance method (it sets `_figureViews`).
  - Nothing here is under warnings-as-errors (`Directory.Build.props`).

I see nothing that should fail to compile.

## What a revision must do

Nothing blocks. In the same CI round, please:
1. Measure the Windows tiers with the wider Copy label (finding 1).
2. Remove or honestly comment Windows Home's figures-only branch (finding 2).

## Scores on acceptance

| Dimension | Weight | Now | On acceptance | Why |
|---|---:|---:|---:|---|
| E7 History & Scratchpad | 1 | 6.5 | **7.0**, if CI's seeded History pictures show Delete inside and no "…" | The defect that took E7 down is closed by design on both: labels go before controls, and Delete never leaves. The detail crossfades. If the pictures show otherwise, hold at 6.5. |
| E5 Menu-bar panel / tray | 1.5 | 6.75 | **7.0** | The ✕ that held E5 below 7 is an undo arrow, and the copy check holds as long as everywhere else. |
| E2 Home | 2.5 | 7.75 | **7.75 (held)** | The roll is macOS-only and seen only when a dictation lands with Home open. Windows' render work is performance, which a user doesn't see on Home. Nothing a picture or a first look would score differently. |
| E1 Visual identity & design system | 3 | 6.5 | **6.75** | Motion is now a system: one feedback token tested on both, transitions on `Motion.*` tokens, all off under Reduce Motion / animations off. |
| I3 Cross-platform parity | 3 | 8.0 | **8.25** | Same glyph meaning, same feedback timing, same tiers, crossfades on both. |

Σ +0.5 (E7) + 0.375 (E5) + 0 (E2) + 0.75 (E1) + 0.75 (I3) = **+2.375** (the order expected +3.0; the difference is E2).

---

## Final, by the pictures (CI 48875746168)

*Judge, 2026-12-11. PR #87 at `ab2bac0`, all four builds green; the should-fix items were applied in `5952c64` (tiers
measured with "Copied"; Home's figures-only branch commented).*

**Verdict: ACCEPT.** The condition this order's E7 score was tied to holds in every History picture with WO-19's seeded
recording: Delete is wholly inside the card and no action label ends in "…", on both platforms, at default, narrow and
wide, in en/zh/de/fr, light and dark.

| Picture | macOS | Windows |
|---|---|---|
| `settings-en-history.png` (en-dark, default) | Tier 2: Copy and Re-transcribe labelled; Redo and the recording menu icon-only; Delete at the end, inside | Tier 3: all icons; Delete (red) inside |
| `narrow-de-history.png` (de-dark, minimum) | Tier 3; Delete inside | Tier 3; Delete inside |
| `settings-fr-history.png` / `narrow-fr-history.png` | Tier 3 at the minimum, fits | Tier 3 at the default, fits |
| `wide-en-history.png` (en-light-used) | Tier 1, every label | Tier 2 (the "wide" window is 1028 × 780: the runner's work area caps it) |

The tray band's Undo is an undo arrow (`windows/*/popover-en.png`), not ✕. Motion and Windows Home's renders don't show
in still pictures. Their code was accepted in the review.

**Findings for the next round (not blocking)**
1. **Windows drops every label at the default size** in all four languages, leaving about 115 DIP of empty row before
   Delete (`windows/en-dark/settings-en-history.png`). macOS shows labels at the same size. Tier 2 needs about 130 DIP
   more than tier 3, so the measurement is honest, but the result is four unlabelled icons in the window most people
   will use. Options:
   - Tighten the labelled buttons' horizontal padding (`Space.M` → `Space.S`).
   - Or label Redo "Redo" instead of "Redo clean-up" in tier 2, so the default lands in tier 2.
2. **Delete's colour differs**: red on Windows, grey on macOS (same pictures). Pick one; macOS's quiet grey with a red
   hover or confirm is the calmer choice.
3. **The band's Undo glyph** comes from Segoe Fluent and is visibly larger and thinner than its five Fluent UI
   neighbours (`windows/en-dark/popover-en.png`, bottom band). As reviewed: add `arrow_undo` to the bundled font.
4. On a wide macOS window, the detail's reading column ends about 300 pt before the card does, so Delete and play
   float mid-card (`macos/en-light-used/wide-en-history.png`). This is the reading width working as designed, but the
   action bar's divider runs the full width while its buttons stop short.

**Scores**
- E7 6.5 → **7.0**: the row fits at every size and language, and the detail crossfades.
- E5 6.75 → **7.0**.
- E1 6.5 → **6.75**: motion is now a tested system.
- E2 holds at **7.75**: Home looks as it did in round 3, consistent on both platforms.
- I3: see the scorecard. The visible parity drift in findings 1–3, together with WO-19's R1, keeps the round's I3 at
  8.25 rather than 8.5.
