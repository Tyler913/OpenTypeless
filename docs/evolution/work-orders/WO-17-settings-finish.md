# WO-17: The settings window's finish (a sidebar selection that doesn't shout, status where rows are blank, monograms for missing icons, no scroll tracks in empty boxes)

*Judge, 2026-12-06. Round 3, batch 1 (in parallel with WO-16 and WO-18). Main dimensions: E3 Settings pages (6.75 at
the round-3 baseline), E1 Identity (6.0 → 6.25 after WO-16). One Worker, both platforms (macOS carries most of it).
Audit: `../research/ui-audit-round3.md`, findings 1, 5 and 6.*

## Why

The settings pages are native and on the tokens, but four things make them look heavy or unfinished in the pictures:
1. **The light-mode sidebar selection is a near-black slab** (#1A1A1E sampled at x 190 on the selected row of
   `mac/en-light-live/settings-en-{general,shortcut,providers,models,style,apps,history}.png`), the darkest object in
   the window, and **#DCDCDC on Home**, where the Try-it box holds the focus. It flips as the user clicks through.
   Cause: the accent is ink, and AppKit draws a focused sidebar's selection in the accent. Things 3, Bear, Craft and
   Linear draw a soft tint that is the same in every focus state; System Settings' own pill is a mid-tone, never
   near-black.
2. **Permission rows are bare labels** on both platforms (`mac/en-light-live/settings-en-general.png` y 145–228;
   `win/en-light/settings-en-general.png` y 125–255): a granted permission shows nothing, so the first section of the
   first settings page looks like its controls failed to load. Apple's Privacy panes and Windows 11's privacy pages
   always show a state.
3. **Grey squares where app icons should be** (`mac/en-light-live/settings-en-apps.png`: Slack, Mail, Terminal, each a
   #BDBDBD `app.fill` square) and a generic glyph on Windows (`win/en-dark/settings-en-apps.png`). 1Password, Craft and
   Notion Calendar show a monogram tile when there's no icon.
4. **Scroll-bar tracks inside empty text boxes** on macOS (`settings-en-apps.png` x 910–920, y 400–456;
   `settings-en-style.png`, the clean-up preferences box): AppKit's legacy scrollers, which every mouse user sees.

## What "done" looks like

1. **macOS sidebar selection** (`SettingsSidebar`, `SettingsWindow.swift:91-152`): the app draws the selection, the
   same in every focus state.
   - Selected row: a rounded rectangle, radius 8, inset as the system's own selection is (match the current pill's
     frame within 1 pt in `en-light-live`), filled with **`Brand.ink` at 8 % in light, white at 10 % in dark**; the
     symbol and label in `.primary`, the label in `headline` weight. Unselected rows unchanged (`body`, symbol in the
     sidebar's monochrome tint). The attention dot stays at the row's end.
   - **Keep everything the List gives today:** arrow keys move the selection, the selected row is announced as
     "selected" by VoiceOver, Full Keyboard Access reaches it, and `navigation.page` stays the single source of truth.
     Two acceptable routes — say which in the report:
     a. keep `List(selection:)` and suppress the system highlight (e.g. `.listRowBackground` with our shape plus
        clearing the row's selection style through the hosting `NSTableView`'s `selectionHighlightStyle = .none`);
     b. rows as buttons in a `.sidebar` `List` without a selection binding, with `.accessibilityAddTraits(.isSelected)`
        on the current one, and `onMoveCommand` (↑/↓) on the list to move between pages.
   - Windows doesn't change (its `NavigationView` already draws a subtle fill and the 3 px ink indicator).
2. **Permission status, both platforms.** A granted permission shows at the row's end: a `checkmark.circle` symbol at
   `IconSize.regular` (13) and **"Allowed"** in `body`, both `.secondary` (Windows: Fluent `CheckmarkCircle` glyph at
   16 px and the text in `TextFillColorSecondary`, as one `StackPanel`, spacing 6). No green: "fine" is the resting
   state. A missing one keeps **Grant…** exactly as now. On Windows "Keyboard & paste" (which needs no grant) shows
   the same "Allowed". VoiceOver/Narrator read "Microphone, Allowed". macOS `PermissionControl`
   (`SettingsPages.swift:342-355`); Windows `RefreshPermissions` and the Keyboard row (`GeneralPage.cs:39-53, 519-535`).
3. **Monogram tiles for missing app icons, both platforms** (`AppsPage.swift:192-196`, `AppsPage.cs:258-262`): when no
   icon is found (and always in snapshots, for apps that aren't installed), a 28 × 28 tile, radius 7 (`Radius.keyCap`),
   filled `Color.primary` at 8 % (Windows `ControlFillColorSecondaryBrush`), with the profile name's first grapheme
   (upper-cased where the script has case; CJK as is) in `headline`, `.primary`, centred. In the Add menu the
   placeholder (`AppIcons.placeholder`) becomes the same monogram at menu size. macOS snapshots may now look icons up
   for apps that exist on the runner (Mail, Terminal), so CI shows one of each; if you keep snapshots lookup-free, say
   why. Real icons, when found, replace the tile as now.
4. **No scroll track in a text box that fits its text (macOS).** `NoteEditor` (`SettingsPages.swift:1860-1882`) and
   the Apps page's clean-up preferences editor (`AppsPage.swift:274`): `.scrollIndicators(.hidden)` (overlay-style,
   shown while scrolling) or the enclosing `NSScrollView`'s `scrollerStyle = .overlay`. Same field look as WO-16:
   a 1 pt `Color.primary` at 10 % hairline at rest; focused, a 1.5 pt `Brand.ink` at 35 % ring plus a 3 pt outer halo
   of `Brand.ink` at 8 % (inline values; don't add a `DesignSystem` modifier — WO-16 and WO-18 apply the same numbers
   in their own files).
5. **DESIGN.md**: the "granted permission shows no badge" sentence in "Less on the page" becomes "a granted permission
   shows a quiet **Allowed** with a check in the secondary colour; a missing one its **Grant…** button"; the Settings
   window bullet says the macOS sidebar draws its own selection (ink 8 % / white 10 %, the same in every focus state).

New strings, with 8 translations (append): "Allowed". (Check `i18n/strings.json` first: it may already exist.)

## Files owned

- `macos/Sources/OpenTypeless/SettingsWindow.swift` (`SettingsSidebar` only), `SettingsPages.swift`
  (`PermissionControl` and `NoteEditor` only), `AppsPage.swift`.
- `windows/src/OpenTypeless/UI/Pages/GeneralPage.cs` (the Permissions section and `RefreshPermissions` only),
  `windows/src/OpenTypeless/UI/Pages/AppsPage.cs`.
- `docs/DESIGN.md` §UI: the Settings-window bullet and the one sentence in "Less on the page"; `i18n/strings.json`
  (append).
- **Not** `DesignSystem.*`, `App.xaml`, `AccentColor.colorset`, `HomePage.*`, `HistoryPage.*`, `ScratchpadWindow.*`,
  `Onboarding*`, `UISnapshots.*` (other orders). If the monogram needs to be shared with the Add menu, keep it in
  `AppsPage.*`. The accent token does not change in this order (audit finding 11 waits for this one to land).

## Plan

1. `git merge --ff-only` the round-3 branch the orchestrator names. Read this order and the audit's findings 1, 5, 6
   and 11, and WO-09's review (why the dark accent is #757579: white on the accent).
2. macOS sidebar first (it is the riskiest: keyboard and VoiceOver must not regress), then permissions on both, then
   monograms on both, then the editors. Commit after each platform.
3. Checks: `python3 i18n/check.py`; `python3 scripts/ci/test_design_tokens.py` (all touched files stay strict);
   `scripts/ci` unit tests; prompts' SHA-256 unchanged. **Never run the app or `build-app.sh`.**
4. Report: `docs/evolution/reports/WO-17-report.md` with the route taken for the sidebar, what a VoiceOver user hears
   on the sidebar and on the permission rows, and a **compile-risks** list per platform.

## Acceptance (the Judge checks the CI pictures)

1. Both builds green; checks pass.
2. **Sidebar, `mac/en-light-live`:** at x 190 on the selected row, the eight Settings pictures give the **same colour
   (±3 per channel)**, with luminance between 215 and 240 (no slab, and Home no different from the rest). The label
   is ink (darkest label pixels below 80). **`mac/en-dark-live`:** the same colour on all eight, luminance 50–75; the
   label white. `mac/en-light/` and `mac/en-dark/` (off-screen) the same. The selected row's frame within 1 pt of
   2.9.0's (x 18–218).
3. **Permissions:** `settings-*-general.png`, every language, both themes, both platforms (and `narrow-*`): each
   permission row ends in the check and "Allowed" (or its translation), right-aligned with the toggles below it,
   nothing clipped in de/fr.
4. **Apps:** `settings-*-apps.png` and `narrow-*-apps.png`, both platforms: no grey square and no generic Apps glyph
   in a row's icon place; a letter tile (or a real icon) at 28 × 28 for each of the three sample apps. zh: the
   tile shows the name's first character.
5. **Editors:** `mac/*/settings-*-apps.png` and `settings-*-style.png`: no scroller track in the empty clean-up
   preferences boxes (the box's right 20 pt are the box's own fill).
6. Code: keyboard navigation of the sidebar kept (the report says how), `navigation.page` the only state, no new
   `.system(size:)` or raw Windows `FontSize`.

## Expected score moves

E3 6.75 → **7.5** (no slab, no blank rows, no grey squares, no tracks: the pages look finished). E1 6.25 → **6.5**
(ink used as a tint where it was a slab). F2 holds at 5.75 if the sidebar keeps keyboard and VoiceOver behaviour; it
drops if it doesn't. About **+0.075** overall.
