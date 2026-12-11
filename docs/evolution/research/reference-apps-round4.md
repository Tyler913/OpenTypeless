# Reference apps, round 4: what well-made SwiftUI and WinUI utilities do that OpenTypeless could borrow

*Reference scout, 2026-12-11. Written for the round-4 Judge and Workers. Read with `audit-round4.md` and
`../../DESIGN.md` §UI. Paths are relative to `macos/Sources/OpenTypeless/`, `windows/src/OpenTypeless/` or the
repository root.*

## How this was researched, and how sure it is

- **OpenTypeless itself** was read from the code at `claude/evolution-round-4` (`MenuPopover.swift`,
  `SettingsWindow.swift`, `AppDelegate.swift`, `StatusPopover.swift`, `DesignSystem.swift`, `HistoryPage.swift`,
  `UI/PopoverWindow.cs`, `UI/SettingsWindow.xaml(.cs)`, `UI/DesignSystem.cs`, `UI/SettingsPage.cs`, `UI/TrayIcon.cs`)
  and from the README pictures in `docs/images/` (2026-12-05, orientation only).
- **Reference apps' source code could not be read.** This environment refuses `api.github.com` (`gh api`) and
  `raw.githubusercontent.com`, so no SwiftUI or XAML file of Ice, Stats, PowerToys, Files, Terminal or EarTrumpet was
  opened. No reference-app screenshot was viewed either.
- What **was** read this session (marked **[read]**): Apple's HIG pages *The menu bar*, *Settings*, *Popovers*; the
  WWDC25 session 323 summary (*Build a SwiftUI app with the new design*); Microsoft Learn's *Guidelines for app
  settings*, *Spacing*, *Timing and easing*, *Motion in Windows 11*, *Title bar*; the Community Toolkit's
  `SettingsCard` and `SettingsExpander` pages; Bjango's *Designing macOS menu bar extras*; Raycast's changelog (0.59
  Settings Search) and *A fresh look and feel*; Superwhisper's *Essential settings* doc; Ice's release notes; the
  PowerToys 0.93 dashboard post and Niels Laute's *Redesigning PowerToys for Windows 11*; Terminal Preview 1.25's
  settings-search post; reviews of EarTrumpet, CleanShot X and the Windows 11 Settings home page.
- Everything else about the reference apps is **[recalled]**: from prior familiarity with the apps, not re-verified
  here. Numbers marked [recalled] should be measured before they're treated as specs. Scores are a reasoned opinion
  from docs plus recall, not from side-by-side screenshots, so read them as ±1.

## Rubric

Each app is scored 1–10 on what matters to a quiet dictation utility. "—" means the app has no such surface.

| Key | Dimension |
|---|---|
| S | Settings-page clarity and density (finding a setting, rows that read at a glance) |
| P | Menu-bar / tray panel design |
| H | Visual hierarchy and typography |
| C | Use of colour and materials |
| M | Motion and feedback |
| O | First run / onboarding |
| N | Native feel on its platform |

## Scores

| # | App | Platform / stack | S | P | H | C | M | O | N | Mean |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | System Settings (macOS 26) | AppKit + SwiftUI | 8 | — | 8 | 7 | 7 | — | 10 | 8.0 |
| 2 | Raycast | AppKit + custom | 8 | — | 9 | 8 | 9 | 8 | 8 | 8.3 |
| 3 | CleanShot X | AppKit | 7 | 8 | 8 | 8 | 9 | 8 | 9 | 8.1 |
| 4 | Things 3 | AppKit | — | — | 10 | 9 | 10 | 7 | 9 | 9.0 |
| 5 | Ice (open source) | SwiftUI | 7 | 6 | 7 | 7 | 6 | 6 | 8 | 6.7 |
| 6 | Stats (open source) | AppKit | 5 | 7 | 5 | 6 | 5 | 4 | 6 | 5.4 |
| 7 | Superwhisper | SwiftUI | 6 | 6 | 7 | 7 | 7 | 7 | 7 | 6.7 |
| 8 | Windows 11 Settings | WinUI (system) | 9 | — | 8 | 8 | 8 | — | 10 | 8.6 |
| 9 | PowerToys (open source) | WinUI 3 | 8 | 8 | 7 | 7 | 7 | 8 | 9 | 7.7 |
| 10 | Windows Terminal settings (open source) | WinUI / XAML | 8 | — | 7 | 7 | 6 | — | 8 | 7.2 |
| 11 | Files (open source) | WinUI 3 | 6 | — | 8 | 8 | 8 | 6 | 8 | 7.3 |
| 12 | EarTrumpet (open source) | WPF, Fluent-styled flyout | 4 | 9 | 7 | 7 | 7 | 5 | 7 | 6.6 |
| 13 | WinUI 3 Gallery (open source) | WinUI 3 | 7 | — | 8 | 8 | 8 | — | 10 | 8.2 |
| — | *OpenTypeless 2.11.0, for scale (this scout's read, both apps)* | SwiftUI / WinUI 3 | 7 | 7 | 8 | 8 | 6 | 8 | 8 | 7.4 |

OpenTypeless already does most of what the best of these do: grouped `Form` pages, Windows 11 Settings-style cards
on Mica, a status module in the panel, an onboarding with a real try-it step, design tokens shared and tested across
both apps. Where it trails the leaders is **way-finding** (no settings search, no keyboard page switching, the window
doesn't say which page it's on), **the tray/menu-bar contract** (one click opens a tall panel; there's no quick menu
on right-click), and **motion at the edges** (the Windows tray flyout pops in with no slide; deep links land on a page,
not on the setting).

---

## App by app

Each entry: what was seen or recalled, the transferable techniques (with numbers), where they'd go in OpenTypeless on
both platforms, and what to leave alone.

### 1. macOS System Settings (macOS 26) — 8.0

- **[read]** HIG *Settings*: "Update the window's title to reflect the currently visible pane"; "Restore the most
  recently viewed pane"; "Minimize the number of settings"; "Respect people's systemwide settings" (no in-app copy of
  Reduce Motion etc.: OpenTypeless already follows `Motion.reduced`).
- **[read]** WWDC25 323: sidebars float as Liquid Glass; remove custom backgrounds behind bars so the scroll-edge
  effect works; toolbar search sits top-trailing on Mac; `controlSize` for dense panels; tint glass only to convey
  meaning.
- **[recalled]** Search field at the top of the sidebar; typing lists matching panes and settings, and choosing one
  opens the pane with the matched row briefly highlighted. Pane title in the toolbar. Grouped-form rows ≈ 28 pt for a
  single-line control row, ≈ 40–44 pt with a subtitle; sections 10 pt corner radius.
- **Transferable**
  - *Search that lands on the row* (Top-10 #1, #2). macOS: `NSSearchToolbarItem` in the settings window's existing
    `NSToolbar` (top-trailing, as WWDC25 places search), or a SwiftUI search field pinned to the top of
    `SettingsSidebar`; results as a list of "Page › Row"; choose → `SettingsNavigation.page = …` plus a row id the page
    scrolls to (`ScrollViewReader.scrollTo(id, anchor: .center)`) and highlights. Windows: `NavigationView.AutoSuggestBox`
    (where Windows 11 Settings puts it).
  - *Window title = page* (Top-10 #8): `window.title = page.title` on every page change; the title stays hidden
    (`titleVisibility = .hidden`), but the Window menu, Mission Control, ⌘` and VoiceOver's window name read it.
- **Leave alone:** the coloured rounded-square icon per sidebar row. DESIGN.md's "colour means state; no tinted
  tiles" is the right call for a two-colour brand, and monochrome symbols already match Mail and Finder.

### 2. Raycast — 8.3

- **[read]** 0.59: Settings Search on ⌘F "to quickly find extensions, commands and settings without having to
  remember where everything is". *A fresh look and feel*: a bottom action bar showing the current context's actions
  with their shortcuts, "to help users learn shortcuts"; one outline icon set with shared stroke and corner rules.
- **[recalled]** Keyboard-first everywhere: ⌘1… switches settings tabs, ⌘K action panel, Esc backs out. Rows ≈ 40 pt,
  12 pt horizontal padding; shortcut hints in caption-size key caps on a ≈ 20 % fill.
- **Transferable**
  - *⌘F finds settings* (Top-10 #1) and *⌘1…⌘8 switches pages* (Top-10 #5). macOS: a "Go" (or "View") menu in
    `AppDelegate.setUpMainMenu()` with one item per `SettingsPage` (`keyEquivalent: "1"`…), so the shortcuts are also
    discoverable in the menu bar; ⌘F focuses the settings search (or History's field on History). Windows:
    `KeyboardAccelerator { Key = Number1, Modifiers = Control }` on each `NavigationViewItem`, with
    `KeyboardAcceleratorPlacementMode` showing "Ctrl+1" in the item's tooltip; Ctrl+F focuses the search box.
  - *Shortcuts shown where the command is*: OpenTypeless's panel already shows each command's shortcut (macOS rows,
    Windows band tooltips). Nothing to add.
- **Leave alone:** Compact Mode, themes, the launcher window shape. OpenTypeless is not a launcher.

### 3. CleanShot X — 8.1

- **[read]** Review: everything is reached from the menu-bar menu; after a capture a "tiny quick access overlay"
  offers the next actions.
- **[recalled]** Left-click opens a **native menu** (capture commands with shortcuts, then Open History, Settings…,
  Quit) rather than a custom panel; settings in a classic toolbar-tab window that resizes per pane; the overlay
  animates in with a short spring and lists actions on hover; onboarding walks through permissions one at a time with
  a "Grant" button and a live check.
- **Transferable**
  - *A real menu for commands* (Top-10 #3): see §Top 10. OpenTypeless keeps its status panel on left-click (it shows
    state, which a menu can't), and gains the native menu on right-click.
- **Leave alone:** the floating thumbnail overlay: the closest OpenTypeless surface is the capsule, whose look is
  frozen by the owner.

### 4. Things 3 — 9.0 (no settings or panel worth scoring; included for craft)

- **[recalled]** Motion is short and physical (≈ 0.25–0.35 s springs, little overshoot); one accent colour used only
  for state and the primary action; type hierarchy by weight and colour more than size; generous 8-pt rhythm; Quick
  Entry is a small floating panel that appears where you are.
- **Transferable:** mostly already adopted by OpenTypeless's tokens (`Motion.standard` spring 0.3 / 0.86, ink + two
  state colours). The one lesson still open is the audit's finding 11, rhythm: most padding literals are off the 4-pt
  grid. Not ranked here (the audit already holds it for batch 2).
- **Leave alone:** confetti-style delight, the "magic plus" drag. Wrong register for a utility that should disappear.

### 5. Ice (open source, SwiftUI) — 6.7

- **[read]** Release notes: 0.11.0 "brand-new UI implementation" of the settings window; 0.11.8 "sidebar item sizes
  adjust to better match system settings"; 0.10.4 "improved wording of settings and descriptions"; 0.10.3 "simplified
  settings options"; a custom hotkey for menu-bar search.
- **[recalled]** Sidebar panes General / Menu Bar Items / Menu Bar Layout / Appearance / Hotkeys / Advanced / Updates /
  **About**; About shows the icon, version, and buttons for the repository, donating and reporting an issue. Right-click
  on the menu-bar icon gives a small menu.
- **Transferable**
  - *About with links to the project* (Top-10 #7). An open-source app's settings is where users look for "where do I
    report this?". OpenTypeless has version and updates (General → Updates) but no link to the repository, the issue
    tracker or the licence.
- **Leave alone:** the menu-bar layout editor, appearance customisation of the bar.

### 6. Stats (open source, AppKit) — 5.4

- **[recalled]** One status item per module, each opening a popup of charts; a settings window listing modules in a
  sidebar with an on/off switch each; dense, many numbers, uneven spacing.
- **Transferable:** little. The panel's charts are exactly what OpenTypeless's audit warned against ("one line of
  text, not a chart"). It confirms the Today line was the right choice.
- **Leave alone:** charts in the panel, per-module status items.

### 7. Superwhisper (SwiftUI, a direct competitor) — 6.7

- **[read]** Settings panes Appearance / Sound / Shortcuts / Application / Models / Advanced; each shortcut has an **X**
  to disable it; a preview speaker beside each sound; recording window Classic / Mini / None; settings also opened
  by `superwhisper://settings`.
- **Transferable:** OpenTypeless already has the clear-shortcut button (`SettingsPages.swift:633`) and app links
  (`opentypeless://…`). An `opentypeless://settings/<page>` link would pair well with deep links that land on the row
  (Top-10 #2) but is a feature, not a UI fix; noted, not ranked.
- **Leave alone:** recorder styles (the capsule is frozen); a sheet-over-main-window settings model.

### 8. Windows 11 Settings — 8.6

- **[read]** Microsoft's app-settings guidance: single scrollable column, max ≈ 1000–1100 px; sections under
  `BodyStrong` headers; `SettingsCard` per setting and `SettingsExpander` for less-used sub-options, one level deep;
  "apply changes immediately"; for a disabled setting say why in its description; web links as clickable cards with an
  external-link action icon; **About** at the bottom as an expander whose collapsed header shows the app name, icon
  and version, with repository, feedback and legal links inside. Toolkit sample metrics: 4 px between cards, section
  header margin `1,30,0,6`. Spacing page: 8 epx between buttons, 12 epx control-to-label, 16 epx surface-to-text,
  48 epx indent inside an expander. Motion page: "Top-level pages slide up from the bottom"; "All taskbar flyouts
  slide up when invoked, and slide down when dismissed".
- **[recalled]** Search box at the top of the navigation pane; results are settings, not pages; choosing one scrolls
  to the card and highlights it briefly. Sub-pages show a breadcrumb title.
- **Transferable**
  - Search in `NavigationView.AutoSuggestBox` (Top-10 #1), landing on the card (Top-10 #2).
  - About as the last section of General (Top-10 #7).
  - OpenTypeless's section rhythm is close: sections 24 px apart with the title 4 px above its cards
    (`UI/SettingsPage.cs:94`, `UI/DesignSystem.cs:673`) against the toolkit's 30 above / 6 below. Within a
    couple of pixels; not worth a work order alone.
- **Leave alone:** the Home page's account and subscription cards (largely promotion), coloured page icons.

### 9. PowerToys (open source, WinUI 3) — 7.7

- **[read]** 0.93 Dashboard: "quick launching, shortcuts, and utility toggles now sit in separate sections, so each is
  easier to scan"; status at a glance. Laute's redesign notes: the settings adopt the Windows Settings look "for
  familiarity"; the **tray flyout** gives quick launch for a few modules and "a bottom bar links to the Settings app
  and shows update notifications".
- **[recalled]** Left-click the tray icon → the flyout; **right-click → a small context menu** (Settings, Documentation,
  Report bug, Exit). Settings has a search box (in the title bar in recent versions). OOBE is its own window: a
  NavigationView of modules, each page a hero image, two paragraphs, "Open settings" and "Learn more".
- **Transferable**
  - Right-click context menu on the tray icon (Top-10 #3).
  - Update notice in the flyout's bottom bar: OpenTypeless already shows its update as a banner in the panel. Fine.
- **Leave alone:** per-module hero images in onboarding (OpenTypeless has one job, and its onboarding already shows it
  live).

### 10. Windows Terminal settings (open source) — 7.2

- **[read]** Preview 1.25: "search your settings", results listed under the box and covering settings, colour schemes,
  profiles, actions; settings that apply to several profiles may appear more than once. DeepWiki on the editor:
  `NavigationView` sidebar plus a `BreadcrumbBar` for drill-down pages; `SettingsCard` / `SettingsExpander`.
- **Transferable:** the **results list** model for settings search (rows that say where the setting lives, choose to
  jump). That's what Top-10 #1 specifies.
- **Leave alone:** breadcrumbs. OpenTypeless has no sub-pages; disclosure rows do the job (WO-19's Links).

### 11. Files (open source, WinUI 3) — 7.3

- **[recalled]** Mica window, tabs in the title bar, a `CommandBar`-style toolbar whose labels collapse to icons when
  space runs out and whose overflow goes behind "…"; settings in a `ContentDialog` with its own `NavigationView`.
- **Transferable:** the collapsing toolbar is the model WO-20 already uses for History's action row. Nothing new.
- **Leave alone:** settings as a dialog (OpenTypeless's settings window is also its dashboard).

### 12. EarTrumpet (open source; WPF with a Fluent-styled flyout) — 6.6

- **[read]** Review: one click opens the flyout, which lists devices and apps with live level bars; **right-click
  on the tray icon** gives a menu with Settings among other items; the settings window "looks like Windows 10".
- **[recalled]** The flyout slides up from the taskbar like the system volume flyout; middle-click mutes; the
  context menu also has Exit and links to the system sound settings.
- **Transferable:** the click contract (left = flyout, right = menu, Top-10 #3) and the slide (Top-10 #4).
- **Leave alone:** its dated settings window: a reminder that the flyout alone doesn't make an app feel current.

### 13. WinUI 3 Gallery (open source) — 8.2

- **[read]** Microsoft Learn *Title bar*: the **`TitleBar` control** arrived in Windows App SDK 1.7; a custom title bar
  is 32 px, 48 px for interactive content (a search box), `PreferredHeightOption = Tall` so the caption buttons match;
  "don't put any UI that you expect the user to be able to interact with" under the caption buttons.
- **[recalled]** The Gallery's own Settings page follows the app-settings guidance exactly (theme combo box, About
  expander, links), and the app uses `TitleBar` with an icon, title and a search box.
- **Transferable:** `TitleBar` for the Settings and Scratchpad windows (Top-10 #9). OpenTypeless targets WinAppSDK
  1.8 (`OpenTypeless.csproj:38-40`) but draws a hand-made 32 px `Grid` title bar (`UI/SettingsWindow.xaml:20`,
  `UI/ScratchpadWindow.cs:169`).

---

## Rejected, and why

| Idea | Seen in | Why not for OpenTypeless |
|---|---|---|
| Coloured icon tiles per sidebar row | System Settings, Windows Settings | DESIGN.md: colour means state (amber = voice, crimson = caret). Tiles would spend both colours on decoration. |
| Charts or live meters in the panel | Stats, iStat Menus | The panel is opened mid-task; the Today line answers "how much today" in one line. |
| Floating post-action overlay / recorder styles | CleanShot X, Superwhisper | The capsule's look is frozen by the owner. |
| Themes, compact/expanded modes | Raycast, Superwhisper | Settings for their own sake; the HIG's "minimize the number of settings". |
| Detachable popover | HIG option | Nothing in the panel needs to stay on screen while you work; the Scratchpad already does. |
| Home cards that promote | Windows Settings | No account, no upsell: nothing to promote. |
| Settings in a dialog or sheet | Files, Superwhisper | The window is also Home and History. |
| Dimmed minimize/zoom on the settings window | HIG *Settings* | Same reason: it's the app's main window, used for History at large sizes. |
| `glassEffect` on cards or banners | — | WWDC25: glass is the navigation/control layer; content on glass loses legibility, and glass can't sample glass. The sidebar and capsule already use it where the system intends. |
| Adding `CommunityToolkit.WinUI.Controls.SettingsControls` | Terminal, PowerToys, Gallery | It is WinUI, and Microsoft recommends it, but `SectionBody` / `CardRow` already reproduce its look and both apps' tests pin those metrics. Swapping costs a dependency and a re-layout for no visible change. Revisit only if `SettingsExpander` behaviour (keyboard, Narrator) becomes the bottleneck. |
| Confetti, bouncy delight | Things, Raycast | Wrong register for a tool that should vanish while you talk. |

---

## Top 10 to adopt in OpenTypeless

Ranked by user-visible gain per unit of effort, for both platforms, native frameworks only. None removes a feature;
none touches the capsule.

### 1. Settings search that finds rows, not pages (both) — effort **L**

- **What.** One search field for the settings window. Typing lists matching settings as "Row — Page › Section" (up
  to 8), matched in the current UI language and in English, ignoring case and accents; choosing one opens the page,
  scrolls the row to the middle and highlights it (#2). ⌘F / Ctrl+F focuses it; Esc clears it.
- **Where.** A shared index in TypelessCore (`SettingsIndex`: page, section key, row key, extra keywords such as
  "mic" → Microphone, "theme" → Appearance) built from the English keys the translation table already uses, so all
  nine languages match without new strings; shared cases in `testdata/settings-search-cases.json` read by both test
  suites. macOS: `NSSearchToolbarItem` added to the existing `NSToolbar(identifier: "settings")`
  (`SettingsWindow.swift:367`), results in a popover list under it, or a search field at the top of `SettingsSidebar`
  with results replacing the sidebar list while typing (System Settings' model). Windows: `Nav.AutoSuggestBox = new
  AutoSuggestBox { QueryIcon = Search }` on the `NavigationView` (`UI/SettingsWindow.xaml:22`), suggestions from the
  same index, `SuggestionChosen` / `QuerySubmitted` navigate.
- **Gain.** About 90 rows on 8 pages (`CardSection`/`CardRow`/`RowSwitch` in the macOS pages); "where is Capsule
  position / Sounds / Export settings?" becomes three keystrokes. Every reference app over 8.0 here has it (System
  Settings, Windows Settings, Raycast, Terminal, PowerToys).
- **Judge checks.** `SettingsIndex` and its fixture exist and both cores test it; every row title in the index is a
  key in `i18n/strings.json` (a test); macOS has a search toolbar item or sidebar field with ⌘F; Windows sets
  `NavigationView.AutoSuggestBox` and a Ctrl+F accelerator; a CI snapshot of the search with a query typed.

### 2. "Fix" and other deep links land on the exact row and flash it (both) — effort **M**

- **What.** Today **Fix** (Home, panel, sidebar dot) opens the page (`openSettings(item.page)`,
  `MenuPopover.swift` warnings). Open it scrolled to the row that fixes the issue (the permission, the key field),
  with a 1.2 s highlight: the row's fill goes to ink at 8 % (white 16 % in Dark, the sidebar's selection tokens) and
  fades out over `Motion.standard`; under Reduce Motion / animations off it shows for 1.2 s without the fade. The
  same mechanism serves #1.
- **Where.** `SettingsNavigation` gains `focusRow: String?`; pages give rows stable ids (`.id("general.microphone")`)
  inside a `ScrollViewReader`. Windows: `SettingsPage` finds the row by `Tag`/`AutomationId`, calls
  `StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = true })`, and
  animates the row's background brush opacity. `SetupIssue` carries the row id next to its page.
- **Gain.** The fix the user was sent for is the first thing they see, not something to hunt for on a long page
  (General is several screens: audit finding 6). Windows Settings and System Settings both do this.
- **Judge checks.** `SetupIssue` has a row id on both; a fixture or unit test maps each issue to an existing row id;
  the highlight uses `Motion` tokens and honours `Motion.reduced` / `UISettings.AnimationsEnabled`.

### 3. Right-click the menu-bar icon or tray icon for a native command menu (both) — effort **M**

- **What.** Left-click keeps opening the status panel (it shows state, which a menu can't). Right-click opens a
  native menu: Paste last dictation, Undo last insertion, Open Scratchpad, History…, Settings… (⌘,), separator, Quit
  OpenTypeless, each with its shortcut where one is set, disabled under the same conditions as in the panel.
- **Where.** macOS: `AppDelegate.setUpStatusItem()` sends both clicks to `togglePopover`
  (`AppDelegate.swift:223`); branch on `NSApp.currentEvent?.type == .rightMouseUp` and show an `NSMenu` (assign
  `statusItem.menu`, `button.performClick(nil)`, then clear it, so left-click still opens the popover). Windows:
  `UI/TrayIcon.cs:130` treats `WM_CONTEXTMENU` like a left click; route it to a `MenuFlyout` shown from the
  flyout's host window at the cursor (WinUI), keeping the same commands and `KeyboardAcceleratorTextOverride` for the
  shortcuts.
- **Gain.** HIG: "Display a menu — not a popover — when people click your menu bar extra" unless it's too complex.
  OpenTypeless's panel is justified for its status; the menu gives the one-click commands without opening a 600-pt
  panel. Matches PowerToys, EarTrumpet, Ice, CleanShot (menu) on both platforms.
- **Judge checks.** A right-click branch in `AppDelegate` building an `NSMenu`; `WM_CONTEXTMENU` no longer opens
  the flyout in `TrayIcon.cs`; the same command list (a shared enum or the existing `ShortcutAction` cases) on both.

### 4. The Windows tray flyout slides up from the taskbar and down when dismissed — effort **S**

- **What.** `PopoverWindow.Open` shows the window at its final place with no motion (`UI/PopoverWindow.cs`,
  `Open` → `AppWindow.Show()`). Windows 11's rule is that "all taskbar flyouts slide up when invoked, and slide down
  when dismissed". Open: the content's Composition visual translates from 16 px toward the taskbar edge to 0 over
  250 ms with cubic-bezier(0, 0, 0, 1), opacity 0 → 1 over 83 ms linear. Dismiss: 167 ms with cubic-bezier(1, 0, 1, 1)
  and a fade, then hide. Direction follows the edge `Place()` already computes (bottom, top, left, right). Off when
  `UISettings.AnimationsEnabled` is false. While open, refresh in place instead of rebuilding the whole tree on every
  `History.Changed` (`RefreshIfOpen` clears and rebuilds; the same fix WO-20 orders for Home).
- **Gain.** The flyout feels like Quick Settings and Volume rather than a window that appears; no flicker when a
  dictation finishes with the flyout open.
- **Judge checks.** `ElementCompositionPreview.GetElementVisual(_root)` animations with those durations, as `Motion`
  constants marked `// metric:`; guarded by the animations setting; a render counter (like WO-20's for Home) shows one
  build per open.

### 5. Keyboard way-finding: ⌘1…⌘8 / Ctrl+1…8 for pages, ⌘F / Ctrl+F for search (both) — effort **S**

- **What.** Each sidebar page gets a shortcut in sidebar order (Home ⌘1, History ⌘2, General ⌘3, …). On macOS they
  live in a new **Go** menu in the main menu (`AppDelegate.setUpMainMenu()` has only the app and Edit menus today), so
  they're also discoverable; ⌘F focuses search (History's field on History until #1 lands). Windows: a
  `KeyboardAccelerator` per `NavigationViewItem`, shown in its tooltip; Ctrl+F the same.
- **Gain.** Raycast-, Mail- and Things-style speed for the people who use a dictation app: keyboard people. No pixels
  added.
- **Judge checks.** `keyEquivalent` "1"…"8" in `AppDelegate.swift`; eight `KeyboardAccelerator`s in
  `UI/SettingsWindow.xaml(.cs)`; ⌘F/Ctrl+F bound.

### 6. A shorter panel: one-line Recent rows (both) — effort **S**

- **What.** In the README picture the panel is ≈ 650 pt tall, half of it five Recent rows of two lines of text plus a
  meta line. Make each row one line of text with the time trailing in `caption` secondary on the same line
  (Maccy/Clipboard-manager density), full text in the tooltip (`.help` / `ToolTipService`) and for VoiceOver/Narrator.
  The copy glyph keeps its hover behaviour.
- **Where.** `RecentRow` in `MenuPopover.swift` (`.lineLimit` and layout; row padding is `Space.s` / 7 pt),
  `Recent()` in `UI/PopoverWindow.cs` (row padding `Space.S, 7`).
- **Gain.** HIG *Popovers*: "Avoid making a popover too big". About 150 pt less panel, so on a 13" laptop it no
  longer covers half the screen, and the commands are reachable without moving the eye down a long list.
- **Judge checks.** One text line per recent row on both; panel height in the CI snapshot under ≈ 500 pt / DIP with
  five recents; tooltip and accessibility label carry the full text.

### 7. About and feedback at the end of General (both) — effort **S**

- **What.** Microsoft's app-settings guidance puts **About** at the bottom: collapsed header = app tile, name, version;
  inside, links to the repository, "Report an issue", "Release notes" and the licence. Ice and CleanShot have the same
  pane. OpenTypeless has General → Updates with the version, but no way from the app to the project.
- **Where.** macOS: a last section in General (`SettingsPages.swift`, after `UpdatesSection`) with link rows
  (`Link` or small bordered buttons), "Report an issue" suggesting **Copy diagnostics** first (it already exists).
  Windows: the same rows in `UI/Pages/GeneralPage.cs`, links as clickable rows with the `OpenInNew` glyph (Windows
  guidance: "an action icon that signals external navigation"), or a `SectionBody` expander header showing the version.
- **Gain.** An open-source app's users can find the project, its changelog and where to report bugs; it also states
  the licence. Small, but every reference app has it.
- **Judge checks.** The section exists on both with the same links (a shared constant for the URLs); links open in the
  browser; strings in `i18n/strings.json`.

### 8. The macOS settings window names its page, and reopens where you were (macOS; Windows parity for the second) — effort **S**

- **What.** HIG *Settings*: "Update the window's title to reflect the currently visible pane" and "Restore the most
  recently viewed pane." Set `window.title` to the page's title on every page change (it stays hidden: the Window
  menu, ⌘`, Mission Control and VoiceOver's window name use it). Restore the last page when the window is reopened
  within the same run of the app (Home stays the page at launch and when the app is reopened from Finder, as DESIGN.md
  wants). Windows keeps "OpenTypeless" as the title (Windows' convention) and gets the same restore rule.
- **Where.** `SettingsWindow.makeWindow` sets `window.title = "OpenTypeless"` once (`SettingsWindow.swift:366`);
  observe `SettingsNavigation.page`. `settingsWindow.show()` without a page uses the last one.
- **Gain.** Correct window names for VoiceOver and window switching; closing Settings to test a change and coming
  back doesn't throw you to Home.
- **Judge checks.** Title updated in a `page` observer; `show(page: nil)` restores within a run, `.home` on launch.

### 9. Windows: the native `TitleBar` control for Settings and Scratchpad — effort **S–M**

- **What.** Replace the hand-made 32 px `Grid` (`UI/SettingsWindow.xaml:20`, `SetTitleBar(TitleBarArea)`; the same in
  `UI/ScratchpadWindow.cs:169`) with WinAppSDK's `TitleBar` (in 1.7+; the project is on 1.8): app tile as
  `IconSource`, "OpenTypeless" as `Title`, caption buttons themed by the system in Light/Dark/high contrast, drag
  regions handled. If #1 puts search in the title bar (PowerToys' model) rather than the pane, it goes in
  `TitleBar.Content` at 48 px with `PreferredHeightOption = Tall`.
- **Gain.** The owner asked for the official WinUI architecture; this is the official control for exactly what the
  app draws by hand, and it fixes the kind of caption-button colour drift a custom bar picks up across themes.
- **Judge checks.** `<TitleBar>` in `SettingsWindow.xaml`; `SetTitleBar` points at it; same on the Scratchpad.

### 10. One mark for every menu-bar and tray state (both) — effort **S**

- **What.** The idle and recording menu-bar icons are drawn from the brand mark (`Logo.menuBarImage`), but processing
  switches to the system `ellipsis.circle` (`AppDelegate.swift`, `updateStatusIcon`); Windows does the same with "a
  circle with an ellipsis" (`UI/TrayIcon.cs:188-189`). Draw processing from the mark too: the bars at the template's
  35 % (Bjango: Apple's opacity for a secondary state) with the caret solid, as a template image. Keep 16 pt visual
  weight inside the 22 pt working area (Bjango).
- **Gain.** The icon stays recognisably OpenTypeless in all three states; the brand's own idea (caret = text landing)
  says "processing" better than an ellipsis.
- **Judge checks.** No `ellipsis.circle` in `updateStatusIcon`; a `processing` case in `Logo.menuBarImage` and in
  `TrayGlyphs.Render`; template image on macOS; the tray icon still follows the taskbar's light/dark.

### Not ranked, worth keeping in mind

- **`opentypeless://settings/<page>`** links (Superwhisper has `superwhisper://settings`): a feature, pairs with #2.
- **Section rhythm on Windows** 24/4 vs the toolkit's 30/6: near enough; fold into the audit's finding 11 (spacing
  lint) if that order is written.
- **Disabled rows say why** (Windows guidance): check rows that disable on a condition (e.g. clean-up off) carry the
  reason as their subtitle on both.

## Sources

- Apple HIG: [The menu bar](https://developer.apple.com/design/human-interface-guidelines/the-menu-bar.md),
  [Settings](https://developer.apple.com/design/human-interface-guidelines/settings.md),
  [Popovers](https://developer.apple.com/design/human-interface-guidelines/popovers.md)
- WWDC25 session 323 index: [nonstrict.eu/wwdcindex/wwdc2025/323](https://nonstrict.eu/wwdcindex/wwdc2025/323/)
- Bjango: [Designing macOS menu bar extras](https://bjango.com/articles/designingmenubarextras/)
- Microsoft Learn: [Guidelines for app settings](https://learn.microsoft.com/en-us/WINDOWS/APPS/design/app-settings/guidelines-for-app-settings),
  [Spacing](https://learn.microsoft.com/en-us/windows/apps/design/style/spacing),
  [Timing and easing](https://learn.microsoft.com/en-us/windows/apps/design/motion/timing-and-easing),
  [Motion in Windows 11](https://learn.microsoft.com/he-il/windows/apps/design/signature-experiences/motion),
  [Title bar](https://learn.microsoft.com/en-us/windows/apps/develop/title-bar),
  [SettingsCard](https://learn.microsoft.com/en-us/dotnet/communitytoolkit/windows/settingscontrols/settingscard),
  [SettingsExpander](https://learn.microsoft.com/de-de/dotnet/communitytoolkit/windows/settingscontrols/settingsexpander)
- Raycast: [0.59 Settings Search](https://www.raycast.com/changelog/macos/0-59.md),
  [A fresh look and feel](https://www.raycast.com/blog/a-fresh-look-and-feel.md)
- Superwhisper: [Essential settings](https://superwhisper.com/docs/get-started/essential-settings)
- Ice: [release notes](https://jordanbaird.github.io/ice-releases/ReleaseNotes.html)
- PowerToys: [0.93 dashboard](https://devblogs.microsoft.com/commandline/powertoys-0-93-is-here-faster-command-palette-new-dashboard-ux-and-more/),
  [Redesigning PowerToys for Windows 11](https://medium.com/@Niels9001/redesigning-powertoys-for-windows-11-6d718eb89f9c),
  [Windows Central on navigation](https://www.windowscentral.com/software-apps/i-hope-this-powertoys-redesign-becomes-a-reality-its-too-easy-to-get-lost-in-the-app)
- Windows Terminal: [Preview 1.25](https://devblogs.microsoft.com/commandline/windows-terminal-preview-1-25-release/),
  [settings editor (DeepWiki)](https://deepwiki.com/microsoft/terminal/5.2-settings-editor-ui)
- EarTrumpet: [TweakTown](https://www.tweaktown.com/guides/11658/this-free-open-source-app-does-what-the-windows-11-volume-mixer-still-makes-me-dig-for/index.html)
- CleanShot X: [TechRadar review](https://www.techradar.com/reviews/cleanshot-x-for-mac-review)
- Windows 11 Settings home: [Pureinfotech](https://pureinfotech.com/windows-11-settings-new-home-cards/)
- IINA 1.5: [AlternativeTo](https://alternativeto.net/news/2026/10/open-source-video-player-iina-1-5-launches-with-biggest-interface-redesign-in-decade/)
  (read; not scored)
