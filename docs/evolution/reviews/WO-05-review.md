# WO-05 review: Home

*Judge, 2026-12-04. Commits `9630004` (macOS), `86159a8` (Windows), `4dbbf24` (DESIGN.md), report `5309aee`, merged at
`4e56c68`. Snapshots for `4e56c68` are pending.*

## Verdict: REVISE (one Windows defect, small) · snapshots still pending

The design work is right, and both Home files are strict with no exemption. One Windows defect breaks the feature's
purpose, which is speaking into the Try-it box. The fix doesn't change any picture, so the snapshot checks below can
go ahead while it is made.

Checked on Linux (`4e56c68`):
- `dotnet test`: 535 passed, 6 skipped.
- `i18n/check.py`: 673 strings, 0 problems. The three appended keys have all 8 languages.
- `scripts/ci` and `test_design_tokens.py` pass.
- `Prompts.*` are untouched.
- The only files touched are owned ones: the two `HomePage` files, the Home and Heatmap bullets of `DESIGN.md`,
  `strings.json` (appended) and the regenerated `TranslationsJSON.swift`.

## Findings

### F1 (blocking, Windows only): the Try-it box is rebuilt mid-dictation and loses the focus
- **The cause:**
  - `HomePage.cs` rebuilds the whole page on every `_usage.Changed`, `_prices.Changed` and `_history.Changed`
    (`OnChanged → Render`, line 64).
  - `Render` builds a **new** `TextBox` each time (`TryItCard()`, lines 222–247). `_tryText` carries the text over,
    but not the focus or the caret.
  - `_offeredFocus` is already true, so the new box never takes the focus.
- **The result:**
  - The history store changes as a dictation is recorded and processed, before the text is delivered.
  - By paste time the focused box has gone. `FocusProbe.FocusedTarget()` finds nothing editable, and the first
    dictation goes to the clipboard or the Scratchpad instead of the box.
  - At best, the second dictation does.
- macOS is not affected: the `if ledger.isEmpty || openedEmpty == true` branch keeps `TryItCard`'s identity, and so its
  `@FocusState`, across updates.
- **Fix** (in `HomePage.cs`, which is WO-05's file):
  - Keep one `TextBox` in a field for the page's life, created on first use.
  - In `TryItCard()`, detach it from its old parent (`(box.Parent as Panel)?.Children.Remove(box)`) before adding it to
    the new card. An element can move between panels once it has been detached.
  - If it had the focus before `Render` (`box.FocusState != FocusState.Unfocused`), focus it again with
    `FocusState.Programmatic` once it is back in the tree, and keep `SelectionStart`.
  - Alternatively, stop `Render` from rebuilding the Try-it card when only the figures changed. Either way, the box
    must keep its focus and caret through a dictation.

### Rulings on the Worker's three remarks
1. **Spend in the `en-dark` data: $0.01 / $0.02 / $3.29. Accepted.**
   - The order's "$0.18" assumed a month total of 0.175, which the WO-01 data doesn't hold.
   - The criterion becomes: every Home amount goes through `UsageFormat.spend`, which gives two decimals. That makes
     $0.0082 → $0.01, $0.019 → $0.02 and $3.29.
   - The shared `usage-cases.json` case 0.175 → $0.18 covers the rounding.
2. **The Try-it card stays until the page is left. Accepted, and better than the order.** Without this latch, a first
   dictation into the box would make the box vanish under the words. After F1 is fixed it must hold on Windows too.
3. **`LimitBar` is ink, so the panel's bar is ink too. Accepted.**
   - It is the same rule as the order: ink below the warning share, then orange and red.
   - The panel picks it up through the shared helper. WO-06 may not re-tint it locally.
   - WO-09's accent change doesn't touch it, because it uses `Brand.ink`, not the accent.

### Non-blocking notes
- The binding-note row is fixed: the heatmap is `voiceFill`, and no `accentColor` / `Tint.Accent` is left on Home. On
  Windows, "History ›" is secondary text.
- **The heatmap formula is right.** With `cell = min(14, ⌊…⌋)`, the slack after the last week is under 14 − 3·weeks
  for any `weeks ≥ 4`. It is at most a few points at Home's widths, because `Theme.dashboardWidth` caps the width.
- **Windows level 0** is primary text at 7 %, not `ControlFillColorSecondaryBrush`. Accepted: the Worker's reason
  (`#F9F9F9` at 50 % is invisible on a white card) is right, and the result matches macOS.
- **Windows `ActualThemeChanged += Render`** closes the WO-03 theme-switch follow-up for Home.

## Pending snapshots (CI for `4e56c68`): what I will check

The comparison is against `scratchpad/phaseA/` (same paths). x64 and arm64 must agree.

| # | PNG | Must show (blocking: H1, H2, H6) |
|---|---|---|
| H1 | `snapshots-{macos-arm64,macos-x64,windows-x64}/en-light/settings-en-home.png` | A headline with a solid key, and exactly **one** warning banner (neutral with a yellow triangle on macOS, the yellow InfoBar on Windows). "Try it here" with "Nothing here is saved" on the right. A box at least 100 pt / px tall with the placeholder "Click here, hold Fn and say something" (Windows: "Right Alt"). Three tip columns with ink outline icons and hairlines, then the caption note. **Empty background below the last content under 30 %** of the height. |
| H2 | `…/en-dark/settings-en-home.png` | No banner. "Time saved" with **?**, the 40 pt figure, and a **crimson** 24 × 3 rule (sampled: R > 180, G < 80). The three stats. Activity, Spend and Recent titled inside their cards. Heatmap levels in **amber** (sampled near `#FFB020` at full level) and **no system-blue pixel** anywhere (B > 200, R < 80, 90 < G < 150). The last heatmap column within 16 of the card's inner right edge. Spend reads **$0.01 / $0.02 / $3.29**. "History ›" grey. |
| H3 | `…/de-light/settings-de-home.png`, `…/zh-light/settings-zh-home.png` | The tip columns wrap without clipping. The Try-it header is on one line or scaled, not cut. |
| H4 | `…/de-dark/…`, `…/zh-dark/settings-*-home.png` | The weekday labels (Mo/Mi/Fr, 周一/周三/周五) inside their column. Spend label and amount on one line. Nothing overlaps. |
| H5 | `snapshots-macos-arm64/en-light-live/settings-en-home.png` | H1 with real glass. The focus ring is not required: the live window isn't key until WO-09. |
| H6 | `…/onboarding-en-4.png` (both platforms) | `DictationTips()` unchanged: three **rows**, as in phase A. |
| H7 | `…/popover-en.png` | Nothing regressed. The `LimitBar` shows only if the scenario sets a limit; if it does, it is ink. |

## Re-score on ACCEPT (after F1 and green snapshots)
- E2 4.5 → 7.0 if H1 and H2 pass as described. 6.5 if the first run still leaves more than 30 % empty.
- G1 4.5 → 5.0.
- F1 6.5 → 6.75, the Home half. The other half waits for WO-06.
- E1 +0.5 → 5.5: crimson and amber on the main page.

## Revision 1 (`1b0d6b4`): F1 fixed
- The Try-it `TextBox` and its card are now created once for the page's life.
- `Render` builds the list of elements and then reconciles `Body.Children` around the existing card. The card is
  never removed and re-added, so a focused box keeps its focus, caret and text while history and usage change
  mid-dictation.
- Only a theme change makes a new card. The box is detached from the old card first, and its focus and selection are
  restored.
- This is the fix F1 asked for, and slightly better.

## Final verdict: ACCEPT (CI `a868013`: macOS run 47271604027, Windows run 47271606614, both green)

| Check | Result |
|---|---|
| H1 | ✔ Both platforms show a solid key in the headline, one banner, and "Try it here" with "Nothing here is saved". The box has the placeholder ("…hold Fn…" / "…hold Right Alt…"), then three tip columns with hairlines, then the caption note. Empty space below the content: macOS **24 %** (y 504 / 660), Windows **12 %** (575 / 651). Both are under 30 %. |
| H2 | ✔ No banner. The 40 pt figure has a **crimson** rule (about 115 crimson pixels on every platform). The heatmap is **amber**, at 3,800–4,100 amber pixels. **No system-blue pixel**, on macOS arm64 and x64 and on Windows x64 and arm64. Titles are inside the cards. The last heatmap column sits at the card's inner padding. Spend reads **$0.01 / $0.03 / $3.21**, all with two decimals (the scenario's figures move with the date). "History ›" is grey. |
| H3 | ✔ In de-light on both platforms, the tip columns wrap cleanly and "Hier ausprobieren" / "Hier wird nichts gespeichert" are on one line. |
| H4 | ✔ In zh-dark and de-dark, the weekday labels (周一/周三/周五) fit their column, and the spend labels and amounts are on one line. |
| H5 | Not judged (inactive live window, before WO-09). It doesn't block. |
| H6 | ✔ `onboarding-en-4` still has three tip **rows**. |
| H7 | ✔ The popover isn't regressed. No limit is set, so no `LimitBar` is shown. |

Re-score: **E2 4.5 → 7.0, G1 4.5 → 5.0, F1 6.5 → 6.75, E1 5.0 → 5.5.** Nothing here blocks the release.
