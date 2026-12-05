# WO-11 Part W: Windows responsive layout (report)

*Worker, 2026-12-05. Branch `wo-11w`, from `claude/evolution-round-2` @ `da9adb2`. **The Windows UI was not compiled
locally**: there is no .NET SDK on this Mac, so `dotnet test` and the WinUI build run only in CI (WO-08's lesson).
Every edited C# file was re-read for syntax, `using`s, nullability and WinUI API names.*

## Snapshots (`UI/UISnapshots.cs`)

- `:35-41` `SettingsSizes`: `("wide", 1600, 1000)`, `("settings", 960, 660)`, `("narrow", 860, 540)`, DIPs of the
  **whole window** (what `SettingsWindow` itself sets: `Resize` and `PreferredMinimumWidth/Height` are outer sizes).
- `:63-95` one `SettingsWindow` per language, as before. Per page: move to the work area's corner; for each size in
  order `AppWindow.Resize`, `Show(page)` at the wide size only (so the page is **built wide and then shrunk** in the
  same window), wait (900 ms wide, 600 ms after a shrink), log the window and client size, capture. Wide pictures are
  kept for `home` and `history` only.
- `:66-71` raises `OverlappedPresenter.PreferredMaximumWidth/Height` to the wide size in snapshot mode, so a runner
  screen smaller than 1600 × 1000 doesn't stop the window at the screen's size (if Windows still clamps, the largest
  obtained is captured and logged).
- `:150-152` writes the work area, scale and every size obtained to `window-sizes.txt` in the scenario folder (in the
  snapshots artifact) and to stdout (`process.log`). Only `*.png` is inventoried, so the text file is not "unexpected".

**Names written per language (`--lang` from `run_snapshots.py`, so `fr` comes from Part M's `LANGUAGES`)**, in this
order per page: `wide-{lang}-{page}.png` (home, history only), `settings-{lang}-{page}.png`, `narrow-{lang}-{page}.png`
for the 8 pages; onboarding, popover, scratchpad and HUD unchanged.

**Pixel sizes** (the client area; the frame is 16 × 9 px at 100 %, measured in WO-05 as 944 × 651 at 960 × 660):

| Image | Window asked | Picture at 100 % |
|---|---|---|
| `settings-*` | 960 × 660 | ≈ 944 × 651 (unchanged) |
| `narrow-*` | 860 × 540 (the real minimum) | ≈ 844 × 531 |
| `wide-*` | 1600 × 1000 | ≈ 1584 × 991, or the runner's limit (see `window-sizes.txt`) |

**Shared-script change Part M must make** (`check_snapshots.py`, not edited here): the Windows `narrow-*` width is
the minimum **outer** width minus the frame, not 860 × scale. Check Windows narrow as
`(860 − 24)·s ≤ width ≤ 860·s + 2` (or `844 ± 2` at s = 1), and Windows `wide-*` as `width ≥ 1000·s` (clearly wider
than the default's 944; a presenter that ignored the resize fails both). I chose the real minimum over
`ResizeClient(860)` on purpose: a client of 860 is a window 16 DIP wider than any user can make it, and R13 is about
the minimum.

## The R rows

| R | Status | Where |
|---|---|---|
| R1 | Snapshot only (fix in `306b88c`); now captured wide → default → narrow | `UISnapshots.cs:63-95` |
| R2 | Fixed: the headline line is in a `Viewbox` (`Stretch.Uniform`, `StretchDirection.DownOnly`, left-aligned): scaled down whole, never under "Open Scratchpad", never larger | `HomePage.cs:208-216, 233` |
| R3 | Fixed by the "wrap whole" branch, no stacking: amounts keep the Title2 role at full size (≥ 0.8 trivially; Windows never scaled them); labels `WrapWholeWords` instead of an ellipsis; the limit caption wraps too. At the minimum the Spend card is ≈ 175 px wide | `HomePage.cs:526-529, 567` |
| R4 | Fixed: list = clamp(round(32 % of the card), 240, 340), set from the card's `SizeChanged` (only the column changes, no loop) | `HistoryPage.cs:28-35, 115, 124-129` |
| R5 | Fixed: header, body (text, banners, Changes, Raw) and buttons each in a one-column grid whose star column has `MaxWidth = 680`, so they fill a narrower pane and stop at 680 from the leading edge on a wide one; the scroll bar stays at the pane's edge | `HistoryPage.cs:1016-1044` |
| R6 | Fixed: the editor's left/right padding = max(20, ⌊(pane − 720) / 2⌋) on `SizeChanged`, so the text column is ≤ 720 and centred while the box (and its scroll bar) spans the pane | `ScratchpadWindow.cs:272-278, 484-488` |
| R7 | Fixed: `TitleLine` label in a star column with `TextWrapping.Wrap`, the control left-aligned (a short title keeps its "?" right after it; a long one wraps, the "?" bottom-aligned beside the last line) | `DesignSystem.cs:627-641` |
| R8 | Fixed: model ID 260 → clamp(row − 330, 180, 260) following its `CardRow` (found on `Loaded`); other language 180 → clamp(row − 284, 140, 180); Providers label column = max(96, the wider of the two labels measured in the current language), the notes under the key aligned to it | `ModelsPage.cs:599-660`, `StylePage.cs:138-147`, `ProvidersPage.cs:258-286, 338-376` |
| R9 | Fixed: `WindowHelpers.SizeToWorkArea` = min(default, work area − 32 DIP each way), never below the minimum; `CenterInWorkArea` clamps X/Y ≥ the work area's origin. Used by Settings (960 × 660, min 860 × 540), Scratchpad (820 × 560, min 600 × 380), Onboarding (640 × 620, min 640 × 420) | `WindowHelpers.cs:92-122`, `SettingsWindow.xaml.cs:41-42`, `ScratchpadWindow.cs:77-78`, `OnboardingWindow.cs:80-82, 136-137` |
| R10 | Fixed: every step is in `Scrolling(…)`; the footer stays outside it | `OnboardingWindow.cs:229-237` |
| R11 | Fixed by translation: the provider subtitle in de (171 → 150 chars) and fr (178 → 146 chars), as long as the English that fits on two lines. Tiles untouched (`ProviderTile` is WO-14's) | `i18n/strings.json` (one key), `TranslationsJSON.swift` regenerated |
| R12 | macOS, Part M | — |
| R13 | Verified only by the narrow pictures. Not touched: the page header (`SettingsPage.cs:79-92`, a horizontal `StackPanel` title) isn't mine; if `narrow-fr-*` shows an accessory squeezing a title, that's a follow-up there | — |
| R14 | No change | — |

## Acceptance, Part W

1. CI: only CI can say. Local: `python3 i18n/check.py` 0 problems (after it regenerated `TranslationsJSON.swift`),
   `python3 scripts/ci/test_design_tokens.py` 16/16 OK. `scripts/ci` unit tests: 16 pass; `test_checks.py` can't be
   imported here (no Pillow on this Mac), unrelated to this change. Prompts not touched.
2. R1: the pictures now go through wide → default → narrow in one window (`UISnapshots.cs:76-95`).
3. R2: `narrow-fr-*-home` should show the headline whole and smaller, left of the button.
4. R3: amounts at full size; labels whole on one or two lines.
5. R4/R5: list 240 at narrow and default. **Wide shows 340 only if the window really gets ≥ ≈ 1,370 px of client**
   (card ≥ 1,063): on a 1024 × 768 runner the list stays 240 unless `PreferredMaximumWidth` lifts the screen clamp.
   Lines end within 680 of the detail's leading edge whatever the width.
6. R6: code as above.
7. R7/R8/R13: from the narrow pictures.
8. R9/R10/R11: code as above; `onboarding-{de,fr}-2` from CI.
9. Parity: same numbers as WO-11 (32 %/240/340, 680, 720, 180/140 minimums, label column ≥ 96).

## Deviations

- **R6**: padding instead of `MaxWidth` + an outer `ScrollViewer`. A `TextBox` inside a `ScrollViewer` doesn't
  reliably keep the caret in view when dictated text lands at the end, and a click beside a capped box would miss
  it. The padding gives the stated result (column ≤ 720, centred, scroll bar at the pane's edge), like macOS's
  `textContainerInset`.
- **R2**: no 0.7 floor. A `Viewbox` has none; a floor would mean clipping below it, which is worse than smaller text.
  At 540 px of content the fr/ru lines need about 0.85–0.9.
- **R5**: the header is capped too (the order lists text, banners and buttons), so the play button and status pill
  stay above the text, not 1,000 px away. Part M should do the same for parity.
- **Narrow = the real minimum** (outer 860 × 540), not `ResizeClient` to 860 × 540; see "Shared-script change".

## Files outside the owned list

- `UI/WindowHelpers.cs:92-122` (new `SizeToWorkArea`, `CenterInWorkArea`): one rule for the three windows of R9
  instead of three copies; the three private `Center()` methods were removed. No other Worker in batch 1 touches it.
- `ProvidersPage.cs:258, 264, 267, 286`: the label column's inputs (the two labels, as properties) and the two
  notes' left margin, which was 96 + 8 hard-coded.
- `StylePage.cs:138-147`: the row of `:135`'s field had to be named to follow its width.
- `macos/Sources/TypelessCore/TranslationsJSON.swift`: regenerated by `i18n/check.py`, not edited.

## Only CI can verify / compile risks

- **API names**: `OverlappedPresenter.PreferredMaximumWidth/Height` (`int?`, Windows App SDK 1.7+; the project is on
  1.8) is the one API not already used in this codebase. `Viewbox`/`StretchDirection`, `ColumnDefinition.MaxWidth`,
  `TextWrapping.WrapWholeWords`, `VisualTreeHelper.GetParent`, `AppWindow.ClientSize` are standard WinUI 3.
- Whether the runner clamps the wide window, and its work area: read `window-sizes.txt`.
- Measuring a detached `TextBlock` (`ProvidersPage.LabelColumn`) is a common WinUI pattern but untested here.
- Runtime: the Windows snapshot step gets ~12 s longer per scenario (3 sizes per page) plus Part M's two fr scenarios;
  well within the 120 s per scenario and 15 min per step.
