# WO-26: The settings frame, finished: a title that doesn't slice, one left edge, results on one line, landings proven live

*Judge, 2026-12-11. Round 6 (in parallel with WO-25 and WO-27). Main dimensions: E3 Settings pages (8.0 at the round-5
final), F1 Information architecture & copy (7.75, with +0.25 held for a mid-page landing picture), I2 Test coverage
(9.0), I3 Cross-platform parity (8.5). One Worker, both platforms. Research: `../research/visual-notes-round5.md` items 2,
4, 5 and 8 and "Also seen"; `../reviews/WO-22-review.md` (should-fix 4 and Nice). Starting point:
`claude/evolution-round-6` at `a6f8364` (2.13.0). The round-5 should-fix commits (`2b4e80c`, `22d93cb`, `cf9fe29`) are
in it but in no CI picture yet.*

## Why

1. **The macOS page title slices the content under it.**
   - Seen in `macos/en-light/landed-en.png`, `macos/en-dark/landed-en.png` and `macos/de-dark/bottom-de-general.png`.
   - `PageScaffold` (`SettingsWindow.swift:527-571`) stacks the title over a grouped `Form` in a `VStack`. Once the form
     scrolls, its rows are clipped by a hard, unmarked line right under the title's descenders: "General" sits on half
     of "Open at login".
   - Since WO-22, every search landing and every Fix shows this, so it is no longer a rare state.
   - System Settings and every macOS 26 app draws the system's scroll-edge effect, or a hairline, under a pinned
     header once content passes beneath it.
2. **The top of the macOS sidebar has three left edges.**
   - The search field (`searchField` and `SidebarSearchField`, `:326-331`, `:463`) starts at x≈15, the page icons
     at x≈22, and the app tile in between (`macos/en-light/settings-en-general.png`). The live picture is the same, shifted.
   - System Settings lines the field up with the selection capsule's edge (`SidebarSelection`, 10 pt in, `:403-411`).
3. **The Windows search results wrap.**
   - The `AutoSuggestBox`'s popup is the pane's width less its margins, about 200 DIP.
   - So "Keep microphone ready" and "Allgemein › Berechtigungen" take two lines each (`windows/en-light/search-en.png`,
     `windows/de-dark/search-de.png`). macOS shows the same results on one line each.
4. **No picture shows a typed query live.** The macOS query "Mic" measures luminance 189 in `search-en.png`, fainter
   than the placeholder (128).
   - The round-5 follow-up (`reports/WO-22-report.md`, should-fix 4) traced this to the off-screen capture, not the
     code.
   - It left the live picture that would prove it for this round. A ship-visible flaw if real, so it gets checked.
5. **Smaller things on the same surfaces:**
   - **The Windows landing notch.** `CardRow`'s highlight bleed (`UI/DesignSystem.cs:777`, `-16,-10,-16,-10`) leaves a
     one-pixel notch at the card's bottom-right corner (`windows/en-light/landed-en.png`, near 905,371, enlarged).
   - **The Windows landed picture.** It shows the search box focused, because `CaptureSearch` runs first
     (`UISnapshots.cs:116-117`). A real landing after a Fix doesn't do that.
   - **Narrator hears the row twice.** Windows `LandNow` (`UI/SettingsPage.cs:181`) focuses the row's control and then
     announces "Section, Row", so Narrator says it twice. macOS moves no focus at all: the parity drift named in the
     round-5 final.
   - **Announcements cut off the echo.** `announceResults` (`SettingsWindow.swift:179`) announces at high priority on
     every keystroke, which cuts off VoiceOver's echo of the typed letter. Windows (`SettingsWindow.xaml.cs:231`)
     does the same, more mildly.
   - **A landing or Ctrl+1–8 rebuilds the page.** On Windows, both go through `Navigate` even on the page already
     shown (`SettingsWindow.xaml.cs:153`, `:316`), which builds it anew and loses its scroll position.
   - **A raw size.** `QueryIcon = Ui.Icon(Glyphs.Search, 12)` (`SettingsWindow.xaml.cs:31`) is a raw size.
   - **No on-device anchor on macOS.** macOS `SetupIssue` (`HomePage.swift:136-165`) anchors every speech issue to the
     provider's card. Windows anchors a not-ready on-device engine to Models › Speech model (`HomePage.cs:934`).

## What "done" looks like

### 1. The macOS title over scrolled content

- While the page is at its top, nothing changes: the title, its spacing to the first section, no line.
- Once the form has scrolled, the content passing under the title is marked as passing under. Either is fine:
  - **The system's scroll-edge effect.** Put the header in the form's top bar (`.safeAreaBar(edge: .top)` on macOS 26,
    or `.safeAreaInset(edge: .top)` with `.scrollEdgeEffectStyle(.soft, for: .top)`), so the system softens what
    passes under it.
  - **A hairline.** A divider at `Brand`'s separator colour under the header, shown only while the scroll offset is
    above 0 (`onScrollGeometryChange`), faded on `Motion.quick`, or simply shown under reduced motion.
- Say in the report which one you chose and why. If the system effect doesn't draw off-screen, the live capture below
  must show it.
- The landing's scroll (`scroll(_:)`, `LandingProbe`) still centres the row under the new header. A row centred
  "in the window" must not end up under the title.
- The pages that don't use a grouped form (History, Apps, Home) are unchanged.

### 2. One left edge at the top of the macOS sidebar

- The search field's leading edge lines up with the selection capsule's leading edge (10 pt in). Its trailing edge
  lines up with the capsule's trailing edge.
- The tile stays aligned with the page icons, as WO-09 set it.
- In the pictures, the field's left edge and the capsule's left edge are within 1 px of each other, offscreen and live.

### 3. Windows results on one line

- No search result takes more than one line for its title and one for its path, in any language the CI pictures.
- Preferred: the popup at least 320 DIP wide, starting at the box's left edge and drawn over the content.
  - Set it on the suggestion list's container when the popup opens: `VisualTreeHelper.GetOpenPopupsForXamlRoot`, as
    the snapshot code already finds it.
  - Or use a template resource, if WinAppSDK 1.8 has one for the list's width.
- If the popup can't widen: title and path each on one line with `CharacterEllipsis` and a tooltip with the full
  text. Accept that only if no English, German or French title in `SettingsIndex` is cut at the pane's width; list
  the widths you measured.
- `QueryIcon` uses `IconSize.Small`.

### 4. Landings: one behaviour, one announcement, no rebuild

- **Windows.** `LandNow` keeps moving focus to the row's control. When focus moved, it doesn't announce: the focus
  change is the announcement. When there is no control to focus, it announces as now.
- **macOS.** The landed row takes VoiceOver's focus (`AccessibilityFocusState` on `LandingTarget`, or posting
  `.layoutChanged` with the row), so a VoiceOver user lands where a sighted user does. Keyboard focus isn't moved,
  since a grouped `Form` gives no reliable way to do it. Say so in the report.
- **Announcements.** On both platforms, the result-count announcement is debounced by about 300 ms after the last
  keystroke, at normal priority. ↓ / ↑ keeps announcing at once.
- **No rebuild.** On Windows, `Land` and Ctrl+1…8 on the page already shown reuse it: no `Navigate`, and the landing
  scrolls from where the page is.
- **macOS on-device anchor.** If macOS `SetupIssues` can report a not-ready on-device engine, anchor it to
  Models › Speech model, as Windows does. If it can't, say so in the report, and nothing changes.

### 5. The Windows landing notch

- The landed row's soft fill stays inside the card's rounded corners. The fill is clipped to the card, or its bleed is
  inset by the card's border, so there is no notch at any corner.

### 6. Pictures that prove it

- **macOS `--live`** (en-light-live, en-dark-live) adds `search-en.png` (the query "Mic", typed into the real field of
  the key window) and `landed-en.png` (the round-5 follow-up's mid-page anchor, Preferences › Language).
  - The live run's promised-file list and `summary.md` name both.
  - If the live typed query is fainter than the live placeholder, give the field's text `labelColor` (or SwiftUI's
    `.primary`) while it has focus, and say so.
- **Windows `landed-*`**: the search box is at rest. Move focus off the box before the landing capture, or capture the
  landing first.
- **`check_snapshots.py`**: the live run expects the two new files. The existing `landed_errors` checks (not equal to
  `bottom-*-general`) also run on the live pair where both exist.
- **`DEVELOPMENT.md`**: the CI paragraph names the new live pictures.

### 7. Spacing in the files this order owns

`SettingsWindow.swift` has 4 values off the grid (`:381`, `:388`, `:410`, `:542`), and `UI/SettingsPage.cs` has 4
(`:92`, `:105`, `:115`). Put them on the grid or exempt them with a reason. Mark both files, and
`UI/SettingsWindow.xaml.cs`, `design-spacing: strict`. WO-27 adds them to `SPACING_STRICT_FILES`.

### 8. DESIGN.md

The **Settings window** bullet (`:308`) and the **Native controls** bullet (`:309`): the title over scrolled content, the
sidebar's one edge, the results' width, landings and focus. Nothing else.

## Files owned

- macOS:
  - `SettingsWindow.swift`.
  - `DesignSystem.swift`, **only** the block `// MARK: Landing on a section or a row (WO-22)` (`LandingTarget`,
    `LandingProbe`, `:651-769`).
  - `HomePage.swift`, **only** `SetupIssue` (`:136-165`).
  - `UISnapshots.swift`.
- Windows:
  - `UI/SettingsWindow.xaml.cs` (all of it), `UI/SettingsPage.cs`.
  - `UI/DesignSystem.cs`, **only** `CardRow` and `LandingHighlight` (`:766-963`).
  - `UI/UISnapshots.cs`.
  - `UI/SettingsWindow.xaml`, only if the popup's width needs a resource there.
- CI and docs:
  - `scripts/ci/run_snapshots.py`, `scripts/ci/check_snapshots.py`, `scripts/ci/test_checks.py`.
  - `docs/DEVELOPMENT.md` (the CI paragraph); `docs/DESIGN.md` (the two bullets).
  - `i18n/strings.json` (append, if any).
- **Not:**
  - `Pages/HomePage.cs` (its `SetupIssues` already anchors on-device).
  - `HistoryPage.*`, `MenuPopover.swift`, `PopoverWindow.cs`, `ScratchpadWindow.*` (WO-27).
  - The `Brand`, `KeyCapColors` and `Ui.Style` blocks (WO-25).
  - `test_design_tokens.py` (WO-25 and WO-27).
  - `HUD.swift`, `HudWindow.cs` (frozen); `SessionController.swift` lines 150–900, `AudioRecorder`.

## Plan

1. Branch from `claude/evolution-round-6`. Read this order, `reports/WO-22-report.md` (should-fix follow-up) and
   `reviews/WO-22-review.md`.
2. Do the pictures first (§6), so the rest can be seen. Then macOS §1, §2, §4 and §7, then Windows §3, §4, §5 and §7.
   Commit after each platform.
3. Checks:
   - `python3 i18n/check.py`;
   - `python3 -m unittest discover -s scripts/ci -p 'test_*.py'`;
   - `dotnet test windows/tests/TypelessCore.Tests` where .NET exists;
   - the prompts' SHA-256 unchanged.

   **Never run the app or `build-app.sh`.**
4. Report: `docs/evolution/reports/WO-26-report.md`. It gives:
   - the title treatment chosen;
   - the sidebar's measured edges;
   - the popup's width, or the truncation widths;
   - the focus and announcement behaviour per platform;
   - the spacing changes;
   - a **compile-risks** list per platform. At least: `.safeAreaBar` / `scrollEdgeEffectStyle` availability and
     behaviour on a grouped `Form`; `onScrollGeometryChange` on a `Form`; `AccessibilityFocusState` inside a `Form` row;
     resizing an `AutoSuggestBox` popup's child; reusing a `Page` in `NavigationView` without `Navigate`.

## Acceptance

From code and checks:

1. Both builds are green, and all checks pass. The live run's file list includes `search-en.png` and `landed-en.png`.
2. Windows `LandNow` doesn't announce after a successful focus. macOS `LandingTarget` sets VoiceOver's focus. Both debounce
   the count announcement.
3. `Land` and Ctrl+1…8 on the shown page don't call `Navigate` (Windows).
4. `SettingsWindow.swift`, `SettingsPage.cs` and `SettingsWindow.xaml.cs` are marked strict and pass `lint_spacing`.
   No file outside the list above changed.

From CI's pictures (`ci-screenshots` branch, `pr-<n>/{macos,windows}/<scenario>/<file>`), side by side with `pr-88/`:

5. `macos/{en-light,en-dark,de-light}/landed-*.png`, `macos/de-dark/bottom-de-general.png` and the new
   `macos/en-light-live/landed-en.png`: under the title, scrolled content passes under a soft edge or a hairline. No
   row's text is cut by a bare edge.
6. `macos/*/settings-*.png` (pages at their top): the title and the first section are where they were in `pr-88` (±2 pt),
   with no hairline.
7. `macos/en-light/settings-en-general.png` and `macos/en-light-live/settings-en-general.png`: the field's left edge and
   the selection's left edge are within 1 px.
8. `windows/en-light/search-en.png`, `windows/de-dark/search-de.png`, `windows/zh-dark/search-zh.png`: every result's title
   and path is on one line, nothing cut that macOS shows whole.
9. `windows/en-light/landed-en.png`: the search box is at rest. Enlarged, the landed fill has no notch at the card's
   corners.
10. **The held F1 quarter point.** `*/en-light/landed-en.png` and `*/de-light/landed-de.png` show Preferences › Language
    in the middle third on both platforms, and differ from `bottom-*-general` (the round-5 follow-up's check passes in
    CI).
11. `macos/en-light-live/search-en.png`: the typed "Mic" is at least as dark as the live placeholder in
    `settings-en-general.png`. If it was fainter, the fix is in and this picture shows it.
12. Every `hud-*.png` is pixel-identical to `pr-88`'s.

## Expected score moves

- **E3 8.0 → 8.5.** The macOS title stops slicing the page at every landing, the sidebar has one left edge, the Windows
  results read on one line, and the landed row has clean corners.
- **F1 7.75 → 8.0.** Round 5's held quarter point, released when item 10 shows a mid-page landing on both platforms. The
  work is the round-5 follow-up; this order's pictures are the proof.
- **I2 9.0 → 9.25.** The live typed query and landing, and the Windows landing captured as a user sees it.
- **I3 8.5 → 8.75.** Landing and focus behave alike for screen readers on both, the on-device anchor is settled, and no
  page is rebuilt on Windows where macOS keeps it.

F2 stays 6.0: the debounce and the focus are right, but F2 is capped until a person does the VoiceOver and Narrator
pass.

Σ 2 × 0.5 + 4 × 0.25 + 3 × 0.25 + 3 × 0.25 = **+3.5**.
