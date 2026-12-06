# WO-17 review: The settings window's finish

**Verdict: ACCEPT.** Reviewed at `0071bf9..563b1b9` plus the orchestrator's fix `95e3513`, CI green at `95e3513`
(macOS run 47615884286, Windows run 47615886346, all four architectures). I measured the downloaded pictures.

## Acceptance

| # | Check | Result |
|---|---|---|
| 1 | The selected sidebar row looks the same on all 8 pages: x 190 luminance 215–240 light, 50–75 dark | **Pass.** Identical on every page: 226 in `en-light-live`, 221 off-screen light, 58 dark. The black slab (#1A1A1E on 7 of 8 pages in 2.9.0) is gone, and it no longer flips when focus moves. |
| 2 | Radius 8, inset to the sidebar's padding; selected label ink | **Pass.** `SidebarSelection` (radius 8, 10 pt horizontal inset) and `SelectedRowInk`. |
| 3 | Keyboard and VoiceOver behaviour kept (F2 must not fall) | **Pass.** Route (a): `List(selection:)` stays, so arrow keys, type-select and the VoiceOver "selected" trait are the system's. `SystemSelectionHidden` only sets the enclosing `NSTableView`'s `selectionHighlightStyle = .none` and draws the row background itself. |
| 4 | Permission rows: `checkmark.circle` + "Allowed" in secondary, right-aligned, both platforms | **Pass.** `settings-*-general.png` on both platforms; not clipped in `narrow-de` / `narrow-fr`. Windows also shows it for "Keyboard & paste". Translated in all 8 languages. |
| 5 | Monogram tiles 28 × 28, radius 7, in place of grey squares | **Pass.** S/M/T on macOS, S/O on Windows, in `settings-*-apps.png`. |
| 6 | No scroll tracks in `NoteEditor` or the Apps editor | **Pass.** `OverlayScrollers` gives the editors overlay scrollers; no track in any picture. |
| 7 | Strict tokens, no `DesignSystem` / `App.xaml` edits | **Pass.** Shared looks are inline, per the INDEX merge rules. |

## Deviations

- **(a) Dark selection at white 16 %, not 10 %.** The dark sidebar is #141414; 10 % measured about 44, under the
  50–75 target the spec itself set. 16 % gives 58, mid-range, and matches WO-18's Scratchpad. The spec's number was
  wrong and the target right. **Accepted.**
- **Orchestrator fix `95e3513`.** It restores `guard !UISnapshots.active else { return nil }` in `AppIcons.icon`: a
  synchronous main-thread icon lookup hung the x64 snapshot run. The pictures therefore show monograms for every app
  (real icons in the running app). This is the right trade: CI pictures must not depend on the runner's installed
  apps. **Accepted.**

## Minor

- The monogram is what CI shows for every app, so the real-icon path isn't pictured. It was already the case before
  WO-17 and needs no change.

## Scores

E3 6.75 → 7.5 (the first things a designer saw on these pages, the slab, the blank permission rows, the grey squares
and the tracks, are all gone), E1 6.25 → 6.5 (ink's loudest use is no longer a black slab). Σ +1.5 + 0.75 = +2.25.
