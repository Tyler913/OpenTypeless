# WO-16 review: Home that feels alive; the in-use pages in light

**Verdict: ACCEPT.** Reviewed at merge `cf55c8e` (`git diff 0071bf9 cf55c8e`), with the branch head `95e3513` green:

- macOS run 47615884286 (`snapshots-macos-arm64`, `snapshots-macos-x64`)
- Windows run 47615886346 (`snapshots-windows-x64`, `snapshots-windows-arm64`)

I downloaded the artifacts and measured the pictures myself. Linux checks pass: dotnet 551 passed / 7 skipped,
i18n 0 problems (700 strings), `scripts/ci` OK, design tokens OK.

## Acceptance

| # | Check | Result |
|---|---|---|
| 0 | `en-light-used` scenario: the in-use pages in light on both platforms | **Pass.** `run_snapshots.py` adds `LIGHT_USED`; `scenarios()` now carries `seeded` and `live` explicitly, and the seed always includes today (`age > 0` guard). `mac/en-light-used/*` and `win/en-light-used/*` exist for every page. `test_checks.py` and `DEVELOPMENT.md` are updated. |
| 1 | 30-day trend: 56 pt, 3 pt gap, bars capped at 10, radius 1.5, 2 pt stubs, today `voiceFill` 100 %, other days 50 %, dashed average, "Last 30 days" caption | **Pass.** `TrendChart` uses exactly those constants on both platforms (`HomePage.swift`, `Pages/HomePage.cs`). In `mac/en-dark-live`, `mac/en-light-used` and `win/en-light-used` today's bar is full amber, the other days are half-strength, empty days are stubs and the 1 pt dash runs across. Light amber is `voiceFill` (#FFA000), not the brown `voice`, as the spec required. |
| 2 | Hidden under 160 pt, no overlap at the minimum size | **Pass.** `ViewThatFits` on macOS and `NarrowestColumn = 160` on Windows. `narrow-*-home.png` in de, fr and zh show the figures without the chart and nothing collides. |
| 3 | Today ring: 1.5 pt crimson on today's square | **Pass.** The newest square (2026-12-06, a Sunday, top of the last column) carries the crimson ring in every seeded picture. |
| 4 | First run: field ring no darker than #B4B4B6, 8 % halo, no scroll track, 7 % / 6 % wash over 120 pt | **Pass.** `mac/en-light-live/settings-en-home.png`: ring #B5B5B7, halo 231, no track; wash (247,241,231) at the top against (247,247,247) lower down. Windows matches. |
| 5 | Live 24 pt VoiceBars mark following the session (ink idle, amber recording, crimson caret processing) | **Pass.** `LiveTryItMark` reads the `SessionController`; Windows subscribes to `StateChanged` through `DispatcherQueue.TryEnqueue`. The idle state is what CI shows; the code paths for the other two use `Brand.voiceFill` and `Brand.caret`. |
| 6 | Empty Activity card with "Each day you dictate fills a square." | **Pass**, with a minor note (M1). The caption is translated in all 8 languages. |
| 7 | Recent hairlines inset 16 | **Pass.** They now start at x ≈ 477 in `mac/en-dark-live/settings-en-home.png`, the text's edge. |
| 8 | VoiceOver / Narrator summary for the chart | **Pass.** "Last 30 days: {n} words, {m} today", one element. |
| 9 | Strict tokens, 8 translations, prompts untouched | **Pass.** |

## Deviation: one line outside the owned files

`SettingsWindow.swift` (`SettingsDetailView`) and `SettingsWindow.xaml.cs` each change one line to hand the session
controller to HomePage, which the live mark needs. There was no other way to reach it without a global, and the line
touches nothing WO-17 owned in those files (the merge was clean). **Accepted.**

## Minor (no revision needed)

- **M1.** At the default size the first-run Activity card sits below the fold (the 660 pt capture cuts it), so the
  new caption is only seen after scrolling or in `wide-*`. Fine for now; a later Home pass could put the Try-it hero
  and the card side by side when wide.
- **M2.** In `wide-en-home.png` the chart stops at its 30 bars with bars capped at 10 pt, leaving a gap in the middle
  of the figures card. It reads as deliberate rather than broken; leave it.

## Scores

E2 7.0 → 7.75 (Home has time and today now, and the first run reads as an invitation, not a disabled box),
E1 6.0 → 6.25 (amber and crimson do work on the main page), I2 8.25 → 8.5 (the in-use pages are now seen in light on
both platforms). Σ +1.875 + 0.75 + 0.75 = +3.375.
