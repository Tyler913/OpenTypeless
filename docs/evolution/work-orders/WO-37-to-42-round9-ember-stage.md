# Round 9 work orders: "Ember Stage" (WO-37 … WO-42)

*Judge, 2026-12-14. The owner's ask (Dec 14): the UI still doesn't look good; learn from better-designed apps, be bold,
redo what doesn't work, loop. Every core feature and every setting stays; both platforms change together; the HUD
capsule's look is frozen. The design is `../research/design-direction-round9.md` ("Ember Stage", §4 spec, §5 tokens,
components, risks, strings). The scores it starts from are in `../reviews/round-9-judge-*.md` (2.14.1: pages 4.5–7).*

The base branch is `claude/evolution-round-9`, which already holds WO-36 (the sidebar flicker fix in
`SettingsWindow.swift`, `FlickerBurst.swift`, the CI burst). Nobody in round 9 changes window activation or
`SidebarHighlightGuard`/the probe.

| WO | Design doc's name | Scope | Files owned |
|---|---|---|---|
| WO-37 | WO-A foundation, alone first | §5.1 tokens, §5.2 components, rows without tiles, macOS raised cards on canvas, the split of `SettingsPages.swift`, all §5.5 strings, DESIGN.md §UI | as §5.4 WO-A |
| WO-38 | WO-B | chrome, sidebar rows + status chip, menu-bar panel, Scratchpad (§4.1, §4.10, §4.12) | as §5.4 WO-B (SettingsWindow.swift: sidebar rows and footer only) |
| WO-39 | WO-C | Home and History (§4.2, §4.3) | as §5.4 WO-C |
| WO-40 | WO-D | General, Shortcut, Vocabulary & Style (§4.4–4.6) | as §5.4 WO-D |
| WO-41 | WO-E | Apps, Providers, Models (§4.7–4.9) | as §5.4 WO-E |
| WO-42 | WO-F | onboarding (§4.11) and the CI pictures | as §5.4 WO-F |

## Judge must-fixes folded in (from the round 9 reviews)

- **WO-37:** macOS Dark "on" switches barely differ from "off" (about 1.5:1, grey when the window is inactive): a
  shared toggle style with an ink track (≥ 3:1), as Windows; Windows switches end 12 px short of buttons and pickers on
  every page: one trailing edge for every control.
- **WO-38:** the panel's subtitle keeps saying "Tap once for hands-free · Esc to cancel" while recording and
  processing: show the elapsed time and "Release to finish" while recording, the real stage while processing;
  processing's red pill reads as an error: neutral pill, crimson caret mark only; Windows tray footer's six unlabelled
  icons: labels or a clearer grouping; the dead title band above the macOS sidebar.
- **WO-39:** macOS History at wide sizes leaves a ~310 px dead strip in the detail pane (wide-en-history.png); Home and
  History use different page frames (centred vs leading): one rule; Home's first screen shows 0–2 Recent rows; numbers,
  sizes and money not formatted for the app's language (fr shows "2,159", "1.5×", "$0.0006", "90 KB").
- **WO-40:** Windows "Undo last insertion" icon is empty (the glyph isn't in the bundled icon font, DesignSystem.cs
  ~315): use a glyph that is.
- **WO-41:** Models' right column has no clean edge; Clean-up's inline backup vs Speech's Fallbacks drill-in don't
  match; Providers is 18 identical letter tiles and two screens of Add rows with no "Connected" state (§4.8, §4.9).

Every order: the settings index (`TypelessCore/SettingsIndex.swift`, `scripts/ci/test_settings_index.py`) stays green;
search landing still opens folds and lands on rows; no setting removed; reports in `../reports/WO-<n>-report.md`.
