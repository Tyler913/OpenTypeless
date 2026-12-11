# WO-24 review: native title bars, About, and the spacing grid

**Verdict: ACCEPT.** Reviewed at `cf95c69` against `origin/main` `d182b7b` (2.12.0), from the code and CI
48892889535's pictures. Nothing is must-fix. There is one should-fix item: a loophole in the spacing lint.

## Acceptance, item by item

| # | Item | Result | Evidence |
|---|---|---|---|
| 1 | Windows Settings and Scratchpad use the WinUI `TitleBar` | **Done** | `SettingsWindow.xaml`: a `TitleBar` (WinAppSDK 1.8) with the icon as `ImageIconSource` `ms-appx:///Assets/AppIcon.png`. The PaneHeader is gone. In the Scratchpad, a `TitleBar` titled "Scratchpad" replaces the sidebar heading. |
| 2 | About section on both platforms | **Done** | Rows: Project page, All releases, Report an issue. The addresses come from `ProjectLinks` on each platform, and both are checked against `testdata/project-links.json`. The four index entries are in `SettingsIndex` on both platforms. |
| 3 | Spacing on the grid, with a lint | **Done, with a loophole** | `lint_spacing` in `test_design_tokens.py` checks files marked `design-spacing: strict`. A value must be 0, 1, 2 or a multiple of 4, unless the line says `spacing-exempt:`. The scale is `Space` xs 4, s 8, m 12, l 16, xl 24, xxl 32, xxxl 48. About 160 values moved, and the 5 exemptions all give a reason. See should-fix 1. |
| 4 | No feature removed; no layout breaks at the minimum | **Done** | `narrow-*`, `onboarding-*` and `settings-*` show nothing clipped. |

## Must-fix

None.

## Should-fix

1. **Token-plus-literal expressions get past the lint.** The lint reads literal numbers only, so these off-grid values
   pass unmarked:
   - `Space.s + 5` at `SettingsPages.swift:2398` (new this round)
   - `Space.s + 5` at `Onboarding.swift:556` (new this round)
   - `ScratchpadEditor.margin + 5` at `ScratchpadWindow.swift:401` (new this round)
   - `SettingsPages.swift:2119` and `HomePage.swift:247` (older)

   Either flag a `Space.*` or margin token plus or minus a literal unless the line has `spacing-exempt:`, or mark these
   lines with a reason (optical alignment to a text baseline, for example).

## Nice

- **The two platforms rounded the same padding in opposite directions.** The snippet editor's vertical padding went
  from 10 to 8 on macOS (`SettingsPages.swift:2425`) but from 10 to 12 on Windows (`StylePage.cs:706`). Pick one.
- **The Windows Scratchpad sidebar header is now a lone "+".** It sits on a band about 40 DIP high
  (`ScratchpadWindow.cs:195`). Either fold the button into the list's header row, or give it a label such as "New note".
- **Check the Scratchpad title after a language change.** The `TitleBar` title is set once, in `Build`
  (`ScratchpadWindow.cs:148`). Check that it follows a language change made while the window is open.
- **A review lost its last section.** On this branch, `docs/evolution/reviews/WO-19-review.md` lost its last section
  ("Revision confirmed by the pictures"). It is a docs file, not app code. The Judge restored it in the round-5 review
  commit.

## By the pictures (CI 48892889535)

- **`windows/*/settings-*.png`.** The native title bar shows the app icon and "OpenTypeless" at the system's 12 px,
  and the search box is the first thing in the pane. The offscreen render draws no caption buttons; the live run is
  needed to see them.
- **`windows/en-light/scratchpad-en.png`.** The title bar reads "Scratchpad". The sidebar starts with the lone "+" band.
- **`macos/en-light/scratchpad-en.png`.** Unchanged.
- **`macos/de-dark/bottom-de-general.png`, `windows/de-dark/bottom-de-general.png`.** About shows as "Info", with three
  aligned rows. Windows rows carry code, list and message icons; macOS rows have none (platform convention).
- **`*/de-light/narrow-de-style.png`, `macos/fr-light/narrow-fr-shortcut.png`, `*/de-light/onboarding-de-2.png`.**
  These show no regression at the tightest sizes from the moved values. The rhythm change itself is barely visible:
  most moves are 1–2 px.
