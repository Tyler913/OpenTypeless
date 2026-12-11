# WO-19 review: 2.11.0's Settings additions finished, and below the fold seen

**Verdict: ACCEPT PENDING CI.** Reviewed at `e83d050` on `claude/evolution-round-4` (`git diff fdefac7..e83d050`),
from the diff and the code around it. No round-4 picture was available to me, and no Swift or .NET toolchain is
here, so the UI is read from the layout code and the build from careful reading. I found nothing blocking. The
order is accepted once PR #87's macOS and Windows builds are green **and** the new `bottom-*` difference check passes
for all 6 pages × en/de × light/dark on both platforms. If the macOS bottom capture fails that check (finding 5), it's a
revision, not a rejection of the rest.

Local checks at `e83d050`: `python3 i18n/check.py` (754 strings, 0 problems), `python3 scripts/ci/test_design_tokens.py`
(19 tests, OK), `scripts/ci` unit tests (69, OK). The prompt files and the capsule (`HUD.swift`, `HudWindow.cs`) are
not in the diff. In `SessionController.swift` and `SessionController.Automation.cs` this order changed only the one
capsule line each.

## Acceptance, item by item

| # | Item | Result | Evidence |
|---|---|---|---|
| 1 | `bottom-*` for 6 pages × 2 languages × 2 themes; difference check; its tests | **Done (code); CI must confirm** | `check_snapshots.py:56-66` (`BOTTOM_PAGES`, `BOTTOM_LANGUAGES`, `BOTTOM_DIFFERENCE = 2.0`), `:207-228` (`bottom_errors`: same size, mean grey difference ≥ 2.0), `MAC_HEIGHTS["bottom"] = 660`; `run_snapshots.py` passes `--bottom` where `has_bottom`. Tests: `test_checks.py:241` covers a differing pair (passes), an identical pair, a near-identical pair (4 rows, fails), a different size and a missing picture. macOS `UISnapshots.swift:71-78, 336-405`; Windows `UISnapshots.cs:48, 101-104, 195-230`. |
| 2 | No capability line on the rows; four group titles from `ProviderGroup`; a mark on every card and row | **Done, both** | macOS `SettingsPages.swift` `ForEach(ProviderGroup.allCases…)` with `group.title`, `ProviderAddRow` (no capability line; the "no key" line only for `isLocal`), `ProviderMark` in the card header and the rows; `capabilityLine` is gone. Windows `ProvidersPage.cs:79-86` (`Enum.GetValues<ProviderGroup>()`, `GroupTitle`), `AddRow` with `AppProfileCard.Monogram` (`:105`), the header's mark (`:230`); `CapabilityLine` is gone. Both monograms are hidden from screen readers (`AppsPage.swift:214`; `AppsPage.cs`'s monogram is skipped by Narrator, as before). |
| 3 | Ten distinct copy-button names; rows inside one `DisclosureGroup` / `Expander`; no `OpenInNew`; macOS ✓ clears | **Done, both** | macOS `SettingsPages.swift:681` (`DisclosureGroup(isExpanded:)`, closed unless `UISnapshots.active`), `:729` ("Copy link: <summary>"), `:720` (✓ cleared after `Motion.feedback`). Windows `ShortcutPage.cs:309-320` (`Expander`, its state kept across the page's rebuilds), `:343` (the name), `:348` (`Task.Delay(Motion.Feedback)`); no glyph on a link row. `"Copy link: {0}"` has its 7 translations. |
| 4 | No raw 14 / 11 / 10 in `ProviderCard`; help rewritten; DESIGN.md `cleanup=` and the 2.11.0 page | **Done** | macOS card header `Space.l` / `Space.m`, `HStack(spacing: Space.m)`; Windows `ProvidersPage.cs:241` `Thickness(Space.L, Space.M, Space.L, Space.M)`, `ColumnSpacing = Space.M`. The help on both says what the cards and the list are and where keys are kept (each platform's own sentence: a file only your account can read / Windows Credential Manager). DESIGN.md's links bullet documents `cleanup=off|light|standard|polished` and `translate=`, and "The page." describes the grouped list. |
| 5 | Seeded History holds one `audio.wav` | **Done** | `run_snapshots.py:79-85, 110-122`: a 2 s silent 16 kHz mono 16-bit WAV beside the newest record's `session.json`. Both apps decide "has a recording" from the file alone (`History.swift:137`, `History.cs:129` with `HasAudio`), so nothing else was needed. Tested at `test_checks.py:769-775`. |
| 6 | Capsule says "Shortcut" in all 8 languages | **Done** | `SessionController.swift:2081`, `SessionController.Automation.cs:295`; the new key's translations use the sidebar's own page names (ja ショートカット, ko 단축키, de Tastenkürzel, fr Raccourci, es Atajo, pt Atalho, ru Сочетание клавиш); zh was already 快捷键. |

**Parity.** The two platforms match in structure: a switch row, one closed disclosure with the count, rows with summary,
link under it and a named copy button; groups in the Add menu's order with marks; the same help. The differences are
platform conventions (Windows keeps a card per provider row and gives the expander header a 20 px icon, as its
settings cards have) plus finding 1.

## Findings

1. **Note: the Windows disclosure has another title.** macOS says "Links for Shortcuts and scripts"; Windows
   "Links for launchers and scripts" (`ShortcutPage.cs:287`), with its own 8 translations. Windows has no Shortcuts app,
   so I accept it as a platform adaptation rather than drift. A revision needn't change it.
2. **Note: the first `Expander` in the app.** `Padding = 0` (`ShortcutPage.cs:309-318`) relies on WinUI's default
   template sending `Padding` to the content area (I believe it does: the header uses `ExpanderHeaderPadding`), and on the
   header honouring `HorizontalContentAlignment = Stretch`, so the count sits at the end. If either is wrong the
   picture shows it at once (rows indented 32 px; the count after the title). Only CI's open-in-snapshots picture
   settles this. The expander's default brushes (`CardBackgroundFillColorDefaultBrush`, `CardStrokeColorDefaultBrush`) are
   the ones `Card.Make` uses, so it should sit with the switch's card.
3. **Note: the Windows add row's raw 10 / 62.** `AddRow` uses `Thickness(Space.L, 10, Space.L, 10)` and `MinHeight = 62`
   (`ProvidersPage.cs:109-110`) to match `CardRow`. That is consistent, but off the 4-point grid. It goes with the
   spacing lint planned for batch 2, not now.
4. **Note: the snapshot summary over-counts.** `run_snapshots.py:245` takes `per_scenario` from English, which now has 6
   `bottom-*` pictures more than zh and fr. "All N images decoded…" in the job summary is overstated by 6 per zh/fr
   scenario. Cosmetic; fix with the next touch of that file (sum `len(expected_files(lang))` per scenario).
5. **Note (CI only): whether the macOS scroll takes.** `pageScrollView` picks the largest `NSScrollView` right of the
   sidebar whose document is taller than its clip view, then sets the clip view's bounds and `reflectScrolledClipView`
   (`UISnapshots.swift:380-405`). That's sound AppKit. But whether SwiftUI's grouped `Form` keeps that offset through
   `settle`'s second `layoutSubtreeIfNeeded` can't be told by reading. The design is right either way: a capture that
   didn't scroll fails the difference check loudly, and doesn't pass silently. If it fails: scroll once more after
   `settle`, or scroll through `ScrollViewReader` on a bottom anchor in snapshot mode.
6. **Note (CI only): Windows scroll timing.** `CaptureScrolledToEnd` scrolls with animation off, `UpdateLayout()`, then waits
   300 ms (`UISnapshots.cs:195-215`), and logs the offset reached in `window-sizes.txt`. Fine.

**Compile risks in the report, checked:**
- `AppMonogram` and `AppProfileCard.Monogram` made internal: same module and assembly. Fine.
- `DisclosureGroup` with `ForEach(Array(…enumerated()), id: \.element)` over `[String]`: fine.
- `@State private var linksOpen = UISnapshots.active`: `active` is `nonisolated(unsafe)`, and `HistoryPage.swift:424`
  already does the same.
- `DispatchQueue.main.asyncAfter` writing `@State`: same pattern as elsewhere; a warning at most in Swift 5 mode
  (`Package.swift`: tools 6.0, `.swiftLanguageMode(.v5)`).
- The AppKit scroll APIs exist on the deployment target.
- `Expander` and its members exist in WinAppSDK's WinUI 3.
- `ChangeView(null, ScrollableHeight, null, true)` resolves.
- `LinksSection()` now returns `FrameworkElement`; its one caller adds it to `Body.Children`.

I see nothing that should fail to compile.

## What a revision must do

Nothing is required. If CI's `bottom-*` check fails on macOS, do finding 5's fix. Optionally fix finding 4.

## Scores on acceptance (read from code; re-read from the pictures when they can be had)

| Dimension | Weight | Now | On acceptance | Why |
|---|---:|---:|---:|---|
| E3 Settings pages | 2 | 7.5 | **7.75** | Providers is cards-you-have, then four short marked groups with small Adds and no repeated caption. The Shortcut page is the shortcuts again, with the links behind one row. Both were the reasons the baseline held E3, and both are fixed in structure, not only in style. |
| F1 IA & copy | 4 | 7.0 | **7.25** | The help, the capsule's page name and the link list's place are right on both platforms. |
| F2 Accessibility | 4 | 5.75 | **5.75 (held)** | Ten distinct names and selectable links undo a regression that the baseline judged too small to score down. By the same rule, undoing it doesn't score up. |
| I2 Test coverage | 3 | 8.5 | **8.75** | Six long pages seen below the fold in two languages and both themes, with a check that the scroll happened and unit tests for it. A recorded dictation in the seeded data, so History's full row is drawn. |
| J1 Docs accuracy | 2 | 7.25 | **7.5** | `cleanup=` and the 2.11.0 Providers page documented. (WO-21 fixes the third baseline error, the undo sentence.) |

Σ +0.5 (E3) + 1.0 (F1) + 0 (F2) + 0.75 (I2) + 0.5 (J1) = **+2.75** (the order expected +3.75; the difference is F2).

---

## Final, by the pictures (CI 48875746168)

*Judge, 2026-12-11. PR #87 at `ab2bac0`, all four builds green. Pictures: `macos/` (Apple silicon, plus the live
captures) and `windows/` (x64), all nine scenarios, side by side. I looked at the default, `narrow-*`, `wide-*` and
`bottom-*` pictures in en/zh/de/fr, light and dark, and sampled pixels where the eye wasn't enough.*

**Verdict: REVISE (small, visual).** The structure is right and CI now sees below the fold: the `bottom-*` difference
check passes for 6 pages × en/de × light/dark on both platforms, and History shows Re-transcribe and the recording menu
(`*/en-dark/settings-en-history.png`). Two of the order's own surfaces still look unfinished in the pictures, and one
risk the code review raised can't be checked because nothing captures it.

**What the pictures confirm**
- **Providers grouped, both.** Four group titles in the Add menu's order. No capability line on the rows (the local
  ones keep "Runs on this computer; no API key needed"). Small Adds on macOS. A mark on the card header and on every
  row, CJK names included (硅, 智 in `macos/zh-dark/settings-zh-providers.png`). The help and DESIGN.md are as reviewed.
- **Links behind one disclosure.** On macOS, "Links for Shortcuts and scripts" has its count (10) at the end. On
  Windows the rows sit inside one Expander, with dividers and no per-row glyph (`bottom-en-shortcut.png`,
  `bottom-de-shortcut.png`, both). Nothing truncates at the default size in German.
- **The capsule's page name** is the sidebar's on both.

**Findings (a revision must fix R1–R3)**

- **R1. Windows, light: the monogram tile is invisible.**
  - What the pictures show: the tile is `ControlFillColorSecondaryBrush` on a card of almost the same colour. It
    measures (250,250,250) on (251,251,251), so every provider and every app is a bare letter. Seen in
    `windows/en-light/settings-en-providers.png`, `bottom-de-providers.png`, `fr-light/narrow-fr-providers.png` and
    `en-light/settings-en-apps.png`.
  - Dark is fine. macOS is fine too: its tile is `primary` at 8 %, measuring 231 on 247.
  - Why it matters: the order asked for "same tile, same colour on both platforms", and in Windows' default theme
    there is no tile.
  - Fix in `AppsPage.cs` `Monogram` (shared, so Apps gets it too): use `SubtleFillColorSecondaryBrush` or a
    text-primary brush at 8 % opacity, matching macOS.
- **R2. macOS: the link rows are a raw stack.**
  - What the pictures show: ten rows of title plus link with no dividers and no vertical padding (about 32 pt each,
    where every other grouped row is 44 or more). The rows start at the disclosure chevron's x, not under its label,
    and each copy button is a bare glyph. See `macos/en-light/bottom-en-shortcut.png` and
    `macos/de-dark/bottom-de-shortcut.png`.
  - Windows has the dividers. Next to the rest of the macOS form, this block reads unfinished.
  - Fix:
    - Put a `CardDivider()` between the rows.
    - Give each row `CardRow`'s vertical padding.
    - Inset the rows' content to the disclosure label.
    - Make the copy button `.buttonStyle(.bordered)` `.controlSize(.small)`, as on History.
- **R3. No picture shows the Windows Expander's header, or any link row at the minimum width.**
  - Windows `bottom-*-shortcut` starts at "Finish and insert". The header, with its count, sits about 130 DIP above,
    and no default capture reaches it. The review's finding 2 (header padding and the count at the end) is therefore
    still unverified.
  - The order's "nothing truncates at the minimum in de or fr" can't be seen either: `bottom-*` is taken at the
    default size only, and in en/de only.
  - Fix:
    - Scroll so the disclosure's header is at the top before capturing: `links-{lang}.png`, at the minimum size, in
      de and fr.
    - Or add `narrow` to the bottom set for the shortcut page.

**Notes (not required)**
- The switch still reads "Let links start dictation". Since `5952c64` it also governs paste-, undo- and redo-last.
  The help says so, but the label is now narrower than what it controls. The baseline's suggestion, "Let links control
  OpenTypeless", would fix that. Owner's call.
- In German the translate row reads "Letztes Diktat übersetzen in: English". The language name is inserted untranslated.
- The Windows Providers page draws one 64-DIP card per provider: 17 cards and about 1,050 DIP of scroll
  (`windows/en-light/window-sizes.txt`, "scrolled to 1053"). That is accepted as Windows' convention, and is next
  round's material.

**Scores**
- These moves stand now, because they don't depend on R1–R3:
  - F1 7.0 → 7.25: the help and the capsule copy are right, and the links are where you'd look.
  - I2 8.5 → 8.75: below the fold and a recording are in CI, and the scroll is checked.
  - J1 7.25 → 7.5.
- F2 stays 5.75, as reviewed.
- **E3 stays 7.5 until R1 and R2 land, then 7.75.** The grouped, marked list is the improvement the order promised.
  But in Windows light the marks don't show, and the macOS link list is the least finished block on the page.

## Revision confirmed by the pictures (CI 48887140239, commit 6cf0cc9, version 2.12.0)

- R1: the Windows light provider monograms are visible (grey tile, dark letter) in `windows/en-light/settings-en-providers.png`.
- R2: the macOS link rows are laid out as rows (title, monospaced link, copy button), as on Windows, in `macos/de-light/links-de.png`.
- R3: `links-de` and `links-fr` are captured at the minimum size on both platforms, with the disclosure's header at the top on Windows and the Links section on macOS; the check passed.
- Verdict: accept. Round 4 final is 676.25 (6.76). All builds green on both architectures of both apps.
