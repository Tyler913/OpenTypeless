# WO-06 review: the menu-bar panel and the tray flyout

*Judge, 2026-12-04. Commits `3d39103` (macOS) and `caa56b6` (Windows, `strings.json`, `DESIGN.md`), merged at
`38fa62f`. Snapshots are pending: CI has not yet run on a head that contains WO-06.*

## Verdict: ACCEPT-PENDING-SNAPSHOTS (code: no blocking defects)

Checked on Linux (`38fa62f`):
- `dotnet test`: 535 passed, 6 skipped.
- `i18n/check.py`: 672 strings (673 − 1), 0 problems.
- `scripts/ci` and `test_design_tokens.py` pass, with both panel files now `design-tokens: strict`.
- Only owned files were touched. `TranslationsJSON.swift` was regenerated, not hand-edited.
- **Binding-note rows: closed.** `grep accentColor|Tint.Accent|Colors.White|.white` finds nothing in
  `MenuPopover.swift` or `PopoverWindow.cs`. The idle status circle is now a neutral disc with the ink bars mark, so
  nothing white sits on the accent. Nothing in either file is affected by WO-09's accent change.

## Rulings

**(a) The Windows header pill is removed, not turned into a dot. Accepted.**
- My WO-03 note asked the panel to follow the sidebar's treatment: no pill, and the warning said in one place.
- In the sidebar, that one place is the dot on the page that fixes the issue. In the panel, it is the banner with
  **Fix**. A header dot would be a second warning element and break WO-06 criterion 1.
- Both platforms now show a pill only while recording (`voice`) or processing (`caret`). That is what the order asked
  for.

**(b) "Setup needed" deleted from `strings.json`. Accepted.**
- It was the one deletion INDEX.md rule 1 allows. `check.py` flagged it as unused once the pill went, and the count
  fell by exactly one.
- Nit for a later order: three code comments still mention it, none of them in a file WO-06 owns:
  - `Permissions.swift:54` ("the popover's 'Setup needed' pill") is now stale and should be reworded when that file is
    next touched.
  - `OnDeviceSpeech.swift:18` and `OnDevice.cs:23` name the concept, which is fine.

**(c) Build risks: low on both. Nothing to change before CI.**
- **Swift ring.** The chain is `Circle().inset(by:)` → `.trim(from:to:)` → `.stroke(_:style:)`. `inset` returns an
  `InsettableShape`, and `trim` on it is a `Shape`, so the chain type-checks.
  - The rotation is a `rotationEffect` inside the fixed 34 × 34 frame, so it can't change the panel's measured size
    (DESIGN.md: the popover is sized before it is shown).
  - `repeatForever` is started in `onAppear` of a `Mark` that is a separate view per state, so each state starts its
    own motion and a state change drops the old one. `DictationSession.Phase` has exactly three cases, so the
    `switch` is exhaustive.
  - With Reduce Motion nothing moves, and the arc stands still at 30 % from 12 o'clock.
  - **What CI must show:** the build is green. The live check below is the only place the motion can be seen.
- **Windows disabled overrides.**
  - Setting `ButtonBackgroundDisabled`, `ButtonBorderBrushDisabled` and `ButtonForegroundDisabled` in the button's
    own `Resources` before it loads is WinUI's documented lightweight styling. The default Button template reads these
    keys with `{ThemeResource}`, and `Subtle` only sets properties, not the template.
  - If a template ignored them, the disabled Paste would fall back to the default disabled fill at 40 %. That is a
    cosmetic risk, not a functional one.
  - The spin sets `CenterPoint` to the centre before animating `RotationAngleInDegrees`, so the arc turns in place
    rather than round the top-left corner.
  - `ActualThemeChanged += RefreshIfOpen` closes the WO-03 theme-switch follow-up for the panel.

**(d) Recording and processing are only visible live. Accepted for this order, with the last part of E5 held back.**
- The snapshot run opens the panel idle, and adding states to it belongs to `UISnapshots.*`, which WO-06 may not touch.
- **Follow-up for round 2** (the snapshot owner):
  - render `popover-{lang}-recording.png` and `-processing.png` with `Motion.reduced` forced, so they are still frames;
  - meanwhile, one manual look on each platform: amber bars breathing, and a crimson arc turning once in 1.2 s.

## Pending snapshots (the first CI run on a head containing WO-06)

Compare with `scratchpad/phaseA/`. x64 and arm64 must agree.

| # | PNG | Must show (blocking: N1–N4) |
|---|---|---|
| N1 | `snapshots-{macos-arm64,macos-x64,windows-x64}/en-light/popover-en.png` | **No pill** next to "OpenTypeless". **Exactly one** warning: the setup banner with **Fix** (neutral with a yellow triangle on macOS, the yellow Warning InfoBar on Windows). The status disc is light grey with the near-black ink bars mark. |
| N2 | `…/en-dark/popover-en.png` | No warning. A faint disc with **near-white ink bars and caret**: no white mic, and no system-blue pixel in the module (B > 200, R < 80, 90 < G < 150). Recent rows **without** copy glyphs. Spend in two decimals. |
| N3 | `snapshots-macos-*/…/popover-*.png` | Five **outline** row symbols (gear, clock, square-and-pencil, clipboard, power), none filled. Header in `headline`. |
| N4 | `snapshots-windows-*/…/popover-*.png` | The band: **five evenly spaced icons**, no labels, none drawn as a box. A disabled Paste, if shown, is a faint glyph with no fill. |
| N5 | `…/zh-*/popover-zh.png`, `…/de-*/popover-de.png` | The idle line on one line. The subline ends in its own ellipsis, if any. Nothing clipped at 340. |
| N6 | `snapshots-macos-arm64/en-{light,dark}-live/popover-live.png` | The same as N1 and N2 on real popover glass. |

## Re-score on ACCEPT
- **E5 4.5 → 6.0.** The last 0.5 of the order's 6.5 waits until the recording and processing states have been seen,
  either through the round-2 snapshots or the manual look in (d).
- **F1 6.75 → 7.0.** This is the panel half; WO-05 gave the Home half.
- **F2:** no change beyond what WO-04 and WO-05 give. The mark is decorative and hidden from VoiceOver and Narrator,
  and the module's text is combined into one element.

## Final verdict: ACCEPT (CI `a868013`: macOS run 47271604027, Windows run 47271606614, both green)

| Check | Result |
|---|---|
| N1 | ✔ In en-light on both platforms there is no header pill and exactly one warning: the banner or yellow InfoBar with **Fix**. The status disc holds the ink bars mark. |
| N2 | ✔ In en-dark on both platforms, the faint disc holds near-white ink bars and caret. There is no white mic. The panel has **0** system-blue pixels (macOS arm64 and x64, Windows x64 and arm64). The recent rows have no copy glyphs: phase A had one on every row. |
| N3 | ✔ On macOS the five row symbols are outlines (gear, clock, square-and-pencil, clipboard, power). |
| N4 | ✔ The Windows band has five evenly spaced icons with no labels and no box. The disabled Paste in en-light is a faint glyph with no fill. |

Re-score: **E5 4.5 → 6.0, F1 6.75 → 7.0.** The last 0.5 of E5 waits for the recording and processing states to be
seen (round 2). Nothing here blocks the release.
