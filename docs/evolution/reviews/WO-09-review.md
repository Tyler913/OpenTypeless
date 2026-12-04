# WO-09 review: the macOS sidebar in an active window, a dark accent that carries white, and key-window live captures

*Judge, 2026-12-04. Commits `5fa55fb..9114e44` on top of `e820afa`, report `docs/evolution/reports/WO-09-report.md`.
CI for `9114e44` is running.*

## Verdict: ACCEPT-PENDING-SNAPSHOTS (code: no blocking defects)

Checked on Linux (`9114e44`):
- `dotnet test`: 535 passed, 6 skipped.
- `i18n/check.py`: 0 problems, no strings added.
- `scripts/ci`: 60 tests OK (53 before).
- `test_design_tokens.py`: 16 tests OK.
- The prompts are unchanged.
- Only owned files were touched: the five `HUD.swift` lines are the amendment's. The one merge conflict (DESIGN.md,
  "Less on the page") was resolved in WO-06's favour.

## Findings

1. **The root cause was found and fixed, and it is better than the order guessed.**
   - The snapshot path runs instead of `app.run()`. So the accessory app never ran `finishLaunching()`, and
     `RunLoop.main.run(until:)` never dispatched the window server's activation and key events.
   - `--live` now does the following:
     - becomes `.regular`;
     - finishes launching;
     - asks for activation cooperatively, then with the forced call;
     - pumps events with `nextEvent` / `sendEvent`.
   - Each titled window must be key in the active app within 3 s, or the run fails with `[not-key]`. The off-screen
     path is untouched: all the new code is behind `live`.
2. **The gate is two-sided and tested.** The app refuses to capture a titled window that isn't key, and
   `check_snapshots.py` rejects a non-red close button in any live Settings picture. Both are covered by tests:
   - grey samples, light and dark, are rejected;
   - a 2× capture is handled;
   - the off-screen run is never asked;
   - the run exits 1;
   - the off-screen summary is unaffected.

   Run on the phase-A artifacts, it fails all eight `en-dark-live` Settings pictures (`#414141`). That is exactly the
   defect the owner saw.
3. **The LaunchServices retry is acceptable, as a fallback only.**
   - It applies only to a packaged `.app`, once.
   - The first attempt's PNGs are deleted, and only the retry counts.
   - A hung retry is killed by its unique scenario folder, and the first verdict stands.
   - It was tested only with fakes, so the CI summary must say which path produced the pictures (see K1).
   - If the retry turns out to be needed on every run, the first path isn't really working. That is a finding for the
     next round, not a defect here.
4. **Accent split: correct.**
   - `AccentColor` dark is `#757579` (white 4.59:1; 3.04:1 against form rows; 3.63:1 against the window).
   - `accent.system` is the one declared macOS-only token. `compare_tokens` skips it, and flags it if Windows ever
     defines it.
   - The contrast assertions use WCAG luminance.
   - `macos.yml` now fails the package step without `NSAccentColorName = AccentColor` or `Assets.car`. That closes
     WO-03 follow-up 3.
5. **Sidebar header: correct.**
   - It is an untagged first row of the first section, so there is no extra section gap. It has
     `.selectionDisabled()`, header trait, combined accessibility, and `listRowInsets(EdgeInsets())` with the old
     padding.
   - Risk: a sidebar list could ignore `listRowInsets` and shift the logo by its own margin. K3 measures this.
6. **HUD lines: correct.** The five `Color.accentColor` uses are now `Brand.ink` with each opacity kept. The pixels
   are identical while the accent was ink, so the capsule keeps the look the owner chose after the accent change.

## Rulings on the Worker's three flags

**(1) Acceptance 2: dark-mode prominent buttons. I accept mid grey with a white label, and amend the criterion.**
- My criterion assumed the onboarding buttons were drawn with `onInk`. They are plain `.borderedProminent`, coloured by
  the system accent. In phase A, AppKit chose a dark label on the near-white accent by itself.
- With the accent at `#757579` they become mid grey with a white label at 4.59:1. That matches the selected sidebar
  row, the switches and the checkboxes, which is the macOS idiom (Graphite does the same).
- A custom ink / onInk `ButtonStyle` would be a second button look on one platform and would give up native
  pressed, focus and default-button behaviour.
- **Amended acceptance 2:** in `en-dark/onboarding-en-4.png`, "Start dictating" is a filled mid-grey button
  (about `#757579`) with a white, readable label. The keycaps and the Shortcut preset stay ink.
- Windows keeps its ink AccentButton with the dark label. That difference is the platform split this order already
  recorded.
- **For WO-07 (forward it):**
  - Don't add an ink button style.
  - At `Onboarding.swift:394`, the selected provider tile's caption is `.white.opacity(0.85)` on the accent. On
    `#757579` that blends to about `#EAEAEB`, which is about 3.8:1, below 4.5 for caption text. Use full white
    (`.white`, 4.59:1), or the prominent style's own label colour.
  - That is WO-07's binding-note row, now with a concrete value.

**(2) The LaunchServices fallback.** It is checked at the snapshot stage: K1 and K2 below.

**(3) Leftovers.** Both are tracked, and neither blocks this order.
- `Color.accentColor` remains in `Onboarding.swift`, `HistoryPage.swift` and `SettingsPages.swift:658`. These lines
  move to `Brand.ink` after WO-07 and WO-08 merge, as the amendment says. Whoever merges last runs the grep in
  WO-09 §2.
- `ink`'s doc comment, and the `Brand` enum's, still call ink "the app accent". The wording is now wrong in dark mode.
  It is a one-line comment fix in `DesignSystem.swift`, to go with the `accentColor` lines above.

## Pending snapshots (CI for `9114e44`, `snapshots-macos-arm64` unless noted)

| # | What | Must show (blocking: K1–K3) |
|---|---|---|
| K1 | `summary.md` | No "Not key (fails the run)" section. Record whether the pictures came from the first path or "tried again through LaunchServices". The macOS package step passes the `NSAccentColorName` / `Assets.car` check (job log). |
| K2 | `en-light-live/` and `en-dark-live/` `settings-en-home.png`, `settings-en-general.png` | Red, yellow and green traffic lights. Full-strength sidebar labels. The **selected row filled**, sampled: about `#2C2C30` in light and about `#757579` in dark. A **white** label and symbol on it. The "on" switches in the accent with a visible white knob (dark track about `#757579`). The logo **inside** the sidebar panel with **no seam** under it. |
| K3 | off-screen `en-light/` and `en-dark/settings-en-general.png`, x64 and arm64 | Compared with `scratchpad/phaseA/`: the logo and name in the same place, and the "Home" row's y at most 4 px lower. |
| K4 | `en-dark/onboarding-en-4.png`, `onboarding-en-1.png` (amended criterion 2) | "Continue" / "Start dictating" are mid grey with a white, readable label. If the off-screen render still draws them grey or near-white, the live picture decides. |
| K5 | `en-{light,dark}/hud-*.png` and `en-*-live/hud-recording.png` | Unchanged from the WO-04 run: the `Brand.ink` swap must be invisible. |

## Re-score on ACCEPT
- **I2 7.0 → 7.5.** The live pictures become trustworthy and gated. This is the order's own gain.
- **E3 6.0 and F2 are protected, not raised.** Without this order, the default dark setup's sidebar selection would
  have been white on near-white.
- If K2 shows a readable, filled selection and no seam, **E3 6.0 → 6.25**: one sidebar surface in the live window.
