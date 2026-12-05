# WO-11: Every page at every window size (responsive layout pass)

*Judge, 2026-12-05. Round 2. Main dimensions: E2 Home (6.5), E7 History & Scratchpad (5.75), E6 Onboarding (6.75),
I2 Tests (7.75); also E3, F2, J2. Two Workers in parallel, one per platform (**Part M** and **Part W**), merged together:
the new snapshot names are shared by both platforms (`check_snapshots.py` `inventory()`), so neither half can land alone.*

## Why

The owner found that narrowing the window left Home's activity grid at the old number of weeks: it overflowed into the
Spend card and the newest weeks were cut off. The cause was a view that measured its own width and never shrank
(fixed in `306b88c`: `HomePage.swift:679-681` `minWidth: 0`, `HomePage.cs:714-718` capped `MeasureOverride`). Round 1
never saw it because **every snapshot is taken at one size** (960 × 660 macOS, 960 × 660 DIP Windows), never after a
resize, never at the minimum and never wide. The owner's complaint is broader: "the app was never adapted to different
window sizes or ratios". This order makes every page correct at the minimum, at the default and wide, on both
platforms, and makes CI see all three so the class of bug can't come back unnoticed.

## The sizes

| | Minimum | Default | Wide |
|---|---|---|---|
| macOS Settings | 860 × 540 content (`SettingsWindow.swift:290`); sidebar fixed 220 (`:263-264`), so the page gets **640** (`detail.minimumThickness`, `:267`) | 960 × 660 | 1600 × 1000 (a maximised 16" MacBook is about 1728 × 1080) |
| Windows Settings | 860 × 540 DIP outer (`SettingsWindow.xaml.cs:38-39`); `NavigationView` pane 232 (`SettingsWindow.xaml:29`), page padding 36 + 36 (`SettingsPage.cs:94`), so the content gets about **556** | 960 × 660 DIP | 1600 × 1000 DIP, or the largest the CI runner allows (see "Snapshots") |
| macOS Scratchpad | 600 × 360 (`ScratchpadWindow.swift:225`) | 780 × 520 | 1600 × 1000 |
| Windows Scratchpad | 600 × 380 (`ScratchpadWindow.cs:74-75`) | 820 × 560 | as above |
| Onboarding | fixed 640 × 580 (macOS, `Onboarding.swift:116`), fixed 640 × 620 not resizable (Windows, `OnboardingWindow.cs:127-133`) | — | — |

The pages' content is already capped where reading needs it (forms: `Theme.formWidth` 720 / `FormWidth` 784; Home:
`Theme.dashboardWidth` 900 / `maxWidth: 1012`). Those caps are right and stay.

## The sites I found (read from the code; the snapshots this order adds will confirm or clear the "verify" rows)

| # | Where | What happens | Expected at minimum | Expected wide | Part |
|---|---|---|---|---|---|
| R1 | Home activity grid, both (`HomePage.swift:672-690`, `HomePage.cs:690-735`) | Fixed in `306b88c`, not yet seen by CI | Fewer weeks, newest at the right, last column within 16 pt/px of the card's inner edge, nothing over the Spend card | The page cap (900 / 1012) holds; up to 53 weeks only if the card allows | M, W (snapshot only) |
| R2 | Home headline, **Windows** (`HomePage.cs:196-205`: a horizontal `StackPanel` of Title text, key caps, Title text, in a star column next to "Open Scratchpad") | Can't shrink or wrap: at about 556 px with a long shortcut name or a long language (fr "Maintenez [Alt droite] et parlez", ru "Удерживайте … и говорите") it's clipped under the button. macOS scales it (`HomePage.swift:158-161`, `minimumScaleFactor(0.7)`) | Scales down to 0.7 like macOS (a `Viewbox` with `StretchDirection = DownOnly`, or measure and step the role down); never overlaps the button | unchanged | W |
| R3 | Home spend card at the minimum, both (`HomePage.swift:91`, `HomePage.cs:165-167`: 2 : 1 split) | At the minimum the Spend card is about 187 pt / 180 px wide. Amounts scale to 0.6 (`HomePage.swift:510-511`) | Amounts never scaled below 0.8; labels ("Diesen Monat", "В этом месяце") on one line or wrapped whole; the split caption wraps only at " · " (done in `306b88c`). **If** that can't be met at 640 pt, stack Spend under Activity below a content width you measure, and say which in the report | unchanged | M, W |
| R4 | History list, both (`HistoryPage.swift:52` `.frame(width: 270)`, `HistoryPage.cs:107` `GridLength(270)`) | Fixed at every size: at the minimum the detail pane is about 305 pt / 285 px; wide, the list stays 270 while the detail gets 1,000+ | List = clamp(32 % of the card, 240, 340), the same rule on both platforms (macOS: a `Layout` or `ProportionalRow`-style container, not `GeometryReader`; Windows: a `SizeChanged` on the card that sets the column, or a custom panel) | List 340; the detail is the rest | M, W |
| R5 | History detail text, both (`HistoryPage.swift:425-428` `.frame(maxWidth: .infinity)` on `.reading` text; the Windows detail `ScrollViewer` content) | No line-length limit: on a wide window a dictation reads as 1,000–1,500 pt lines | — | The detail's content (text, Changes view, Raw, banners, buttons) capped at a reading width of **680** pt/px, leading-aligned in the pane | M, W |
| R6 | Scratchpad editor, both (`ScratchpadWindow.swift` text view; `ScratchpadWindow.cs:150` list 260 + editor) | Body text at full window width (already noted in round 0 for Windows) | List as now (220 / 260) | Text column capped at 720, centred in the editor pane, the scroll bar still at the pane's edge (macOS: `textContainer` width and `textContainerInset` from the pane width; Windows: `MaxWidth` on the `TextBox` with the `ScrollViewer` outside it) | M, W |
| R7 | Windows row titles (`DesignSystem.cs:622-634`, `TitleLine`: the label sits in an **Auto** column, so its `TextTrimming` never fires and it can't wrap) | A title longer than the room left by a wide trailing control is hard-clipped mid-glyph. Wide controls: the model field 260 + browse (`ModelsPage.cs:601`), the microphone list 220–260 (`GeneralPage.cs:24`), app combo boxes `MinWidth 150` growing to their text (`AppsPage.cs:385-434`) | Titles wrap to a second line, as Windows 11 Settings does (`*` column for the label, `TextWrapping.Wrap`, the "?" right after the last line). Subtitles already wrap | unchanged | W |
| R8 | Fixed-width fields, both: model ID (`SettingsPages.swift:1489` 270, `ModelsPage.cs:601` 260); provider labels (`SettingsPages.swift:909` 92 with `lineLimit(1)`, `ProvidersPage.cs:345` 96 with ellipsis); "other language" (`SettingsPages.swift:1800` 180, `StylePage.cs:135` 180) | At the minimum the row's title is squeezed by a field that can't give; a label longer than 92 / 96 (ru "Базовый URL" at 12 pt medium is near it) is truncated | Fields flexible between a minimum (model ID 180, other language 140) and today's width; the provider label column as wide as its longest label in the current language (macOS: a shared width through `alignmentGuide` / preference, or `Grid` with `GridRow`; Windows: `GridLength.Auto`), never less than today | Today's widths (no field grows past them) | M, W |
| R9 | Window size versus the screen, **Windows** (`SettingsWindow.xaml.cs:41-42`, `OnboardingWindow.cs:133-134`, `ScratchpadWindow.cs:77-78`; `Center()` at `SettingsWindow.xaml.cs:240-245` and `OnboardingWindow.cs:848`) | The first size is never clamped to the monitor's work area, and `Center()` gives a negative Y when the window is taller than it. On 1366 × 768 at 125 % the work area is about 614 DIP high: Settings (660) and Onboarding (620) open with the title bar above the screen and the onboarding footer (Continue) under the taskbar | First size = min(default, work area − 32 DIP each way), never below the minimum; `Center()` clamps X/Y to the work area. Onboarding: if clamped, the step scrolls and the footer stays visible (R10) | — | W |
| R10 | Onboarding steps that can't scroll, **Windows** (`OnboardingWindow.cs:229`: only the Provider step is in `Scrolling(…)`) | With Windows **Text size** above 100 % (Settings › Accessibility › Text size; WinUI scales text by default) or a clamped window (R9), Welcome, Try it and Done clip inside a fixed, non-resizable window | Every step in `Scrolling(…)`, the footer outside it (as the Provider step since WO-10) | — | W |
| R11 | German onboarding step 2, **Windows** (WO-07 review, round-2 note; WO-10 review) | The "Du kannst sie jederzeit…" caption is reachable only by scrolling at 100 % | Fits unscrolled at 100 % in de and fr: a shorter subtitle in those languages, or the tile row 8 px tighter. Not by shrinking type below the Caption role | — | W |
| R12 | Onboarding at the window's edge, **macOS** (`Onboarding.swift:136-152`: steps in a fixed 640 × 580 frame, no `ScrollView`) | No text scaling on macOS, and de fits today. Verify fr and ru by snapshot (below); fix only if something clips | Nothing clipped in fr/ru | — | M (verify) |
| R13 | Every settings page at the minimum, both (headers `SettingsWindow.swift:166-176` / `SettingsPage.cs:79-92`; toolbars with `.fixedSize()` such as History's `HistoryPage.swift:112-167` and Apps' `AppsPage.swift:224-260`; Shortcut presets; Providers rows) | Not seen at the minimum yet. Code reading says they fit in en/de; fr is as long as de and the longest string for as many keys (my count over `strings.json`: fr longest for 193 keys, de 193, es 124, ru 106) | Nothing clipped or overlapping in en, zh, de, **fr**; the title truncates before an accessory does | unchanged | M, W (verify) |
| R14 | Popovers and the capsule | **No change.** Both popovers clamp their height to the screen (`StatusPopover.swift:79-80`, `PopoverWindow.cs:152-153`). The capsule's look is frozen by the owner | — | — | — |

Out of scope: the HUD capsule (owner decision), the sidebar width (fixed by design on both), any change of the minimum
window sizes, and macOS "larger text" (macOS has no system-wide text scaling for AppKit/SwiftUI apps).

## Snapshots: make CI see every size

The new images are produced by **both** platforms in the off-screen (normal) scenarios; the macOS `--live` run keeps
its current set (state in `inventory()` which one you chose, and test it).

1. **Every capture follows a resize.** For each settings page: open it **wide** (1600 × 1000), capture
   `wide-{lang}-{page}.png` only for `home` and `history`, shrink to the **default** and capture the usual
   `settings-{lang}-{page}.png`, then shrink to the **minimum** and capture `narrow-{lang}-{page}.png`. That extends
   `306b88c`'s "lay out wide, then shrink" to every page and to Windows.
   - macOS (`UISnapshots.swift`): generalise `save(…shrinkingFrom:)` (`:270-303`) to a list of sizes captured in order
     from one hosting view and window, so the view really goes through the resizes (a new view per size would not
     reproduce the bug).
   - Windows (`UISnapshots.cs:52-60`): one `SettingsWindow` per language, as now; per page `AppWindow.ResizeClient` to
     wide, `Show(page)`, wait, capture; `ResizeClient` to default, wait, capture; to the minimum, wait, capture. Log
     the primary display's work area and every size actually obtained into the diagnostics. **If the runner's screen
     clamps the wide size**, capture at the largest size obtained and say so; `check_snapshots.py` then checks a
     per-platform minimum width for `wide-*` (macOS ≥ 1600 × scale, Windows ≥ the runner's work-area width).
   - Scratchpad: `scratchpad-{lang}-wide.png`? **No**: keep the inventory small. The Scratchpad wide behaviour (R6) is
     checked by a code reading and a unit-sized test, see acceptance 6.
2. **French scenarios.** Add `fr` to `LANGUAGES` in `run_snapshots.py` (`fr-light`, `fr-dark`). Both apps already
   support `--lang fr` (`AppLanguage.fr`; `Localization.ParseLanguage`). Check the step's time budget: about +20 s per
   platform for two scenarios, plus the extra captures.
3. **Inventory and checks** (`check_snapshots.py`, `test_checks.py`): add `narrow-{lang}-{page}` for the 8 pages and
   `wide-{lang}-{home,history}` to `inventory()`; check that each `narrow-*` image's width is the platform's minimum
   × scale (±2 px, so a presenter that ignored the resize fails), and `wide-*` as in 1. Contact sheets keep the
   inventory order: put the narrow and wide images right after their page.
4. **Design-token lint** keeps passing on every file you touch (`scripts/ci/test_design_tokens.py`).

## Part M: macOS (one Worker)

**Owns:** `macos/Sources/OpenTypeless/HomePage.swift`, `HistoryPage.swift` (layout only: R4, R5), `ScratchpadWindow.swift`
(R6), `SettingsPages.swift` (only the lines for R8: `:900-912`, `:1484-1490`, `:1795-1801`), `Onboarding.swift` (only if
R12 finds a clip), `UISnapshots.swift`; `scripts/ci/run_snapshots.py`, `check_snapshots.py`, `test_checks.py`;
`docs/DEVELOPMENT.md` (CI section: the new images); `docs/DESIGN.md` (one "Window sizes" paragraph in §UI: the three
sizes and the rules R4/R5/R6/R8); `i18n/strings.json` (append only, if any). **Must not touch** `UpdatesSection`
(`SettingsPages.swift:231-299`), which WO-12 extends.

1. `git merge --ff-only claude/evolution-round-2`. Read this order, `306b88c`, and WO-05/WO-08's reviews.
2. Snapshots first (items 1–3 above) so you can see the rest; push nothing yourself, but write down what the narrow
   and wide images should show for the Judge.
3. R4, R5, R6, R8 on macOS; R3 at 640.
4. `cd macos && swift build && swift test`; `python3 -m unittest discover -s scripts/ci -p 'test_*.py'`;
   `python3 scripts/ci/test_design_tokens.py`; `python3 i18n/check.py`. **Never run the app or `build-app.sh`.**
5. Report: `docs/evolution/reports/WO-11-report.md` (Part M section), listing each R row as fixed / verified fine /
   not applicable, with file:line.

## Part W: Windows (one Worker)

**Owns:** `windows/src/OpenTypeless/UI/Pages/HomePage.cs` (R2, R3), `Pages/HistoryPage.cs` (R4, R5),
`ScratchpadWindow.cs` (R6, R9), `DesignSystem.cs` (only `TitleLine`, R7), `Pages/ModelsPage.cs` (only `ModelField`
width), `Pages/ProvidersPage.cs` (only the label column), `Pages/StylePage.cs` (only `:135`), `SettingsWindow.xaml.cs`
(R9), `OnboardingWindow.cs` (R9, R10, R11), `UISnapshots.cs`; `i18n/strings.json` (append only: a shorter de/fr
subtitle for R11 is a **translation change** of an existing key, which is allowed for that one key). **Must not touch**
`Pages/GeneralPage.cs`'s `_updates` section, which WO-12 extends.

1. `git merge --ff-only claude/evolution-round-2`. There is no .NET on the Judge's Mac; you may have it in your
   container. Run `dotnet test windows/tests/TypelessCore.Tests` if you can; WinUI builds only in CI, so say plainly in
   the report that the UI was not compiled locally (WO-08's lesson).
2. `UISnapshots.cs` first, matching Part M's names and order exactly (agree the inventory with Part M through the
   orchestrator before either writes it; Part M owns `check_snapshots.py`).
3. R2, R3, R4, R5, R6, R7, R8, R9, R10, R11.
4. Report: the Part W section of the same report.

## Acceptance (the Judge checks code, then the CI pictures of the merged head)

1. **CI green** on macOS (arm64, x64) and Windows (x64, arm64); `check_snapshots.py` passes with the new inventory; the
   design-token lint, `i18n/check.py`, `scripts/ci` tests and the Swift tests pass. Prompts unchanged (SHA-256).
2. **R1, every language and theme, both platforms**: in `narrow-*-home`, `settings-*-home` and `wide-*-home` the
   heatmap's last column is within 16 px (×scale) of the Activity card's inner right edge and no amber pixel lies right
   of it; today's week is the last column; fewer weeks at narrow than at default.
3. **R2**: in `narrow-fr-*-home` (Windows) the headline is whole, scaled, not under the button.
4. **R3**: in `narrow-*-home` no amount smaller than 0.8 of its role; no label cut.
5. **R4/R5**: in `narrow-*-history` the list is 240 and the detail readable with nothing clipped in the Changes view;
   in `wide-*-history` the list is 340 and the dictation's lines end within 680 (×scale) of the detail's leading edge.
6. **R6**: code: the Scratchpad text column is capped at 720 and centred, on both; one live look by the owner later
   (not blocking).
7. **R7/R8/R13**: in every `narrow-{en,zh,de,fr}-*` page on both platforms, no title, label, button or field is clipped
   mid-glyph or overlapping another; a long Windows row title wraps to two lines.
8. **R9/R10/R11**: code: the first size is clamped to the work area and `Center()` never places the window above the
   work area's top; every onboarding step is in a `ScrollViewer` with the footer outside; `onboarding-de-2` and
   `onboarding-fr-2` (Windows) show the "…jederzeit…" / French caption without scrolling.
9. **Parity**: the same rule on both platforms for R3–R6 and R8 (the numbers in this order), checked side by side.

## Expected score moves

E2 6.5 → 7.25 (R1–R3 seen at three sizes); E7 5.75 → 6.25 (R4–R6); E6 6.75 → 7.0 (R9–R11); I2 7.75 → 8.25
(every page captured after a resize, at the minimum and wide, and French); E3 6.25 → 6.5 (R7, R8, R13); F2 4.75 → 5.0
(Windows text size no longer clips the onboarding); J2 7.5 → 7.75 (fr seen by CI). About **+0.06** overall.
