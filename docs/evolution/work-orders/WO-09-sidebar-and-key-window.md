# WO-09: The macOS sidebar in an active window, and live captures that are really key

**Size:** S · **Platforms:** macOS + CI (no Windows code) · **Depends on:** WO-01, WO-03 (both merged) · **Runs in
parallel with:** WO-04–WO-08

## Why (the Judge checked each claim against the code and the CI artifacts of `3728125`)

1. **The live captures are of inactive windows.**
   - In `snapshots-macos-arm64/en-dark-live/settings-en-home.png` the traffic lights are grey, the sidebar labels are
     dim, and the selected row is a grey pill.
   - The owner's Mac shows white labels and a filled selected row.
   - `UISnapshots.showAndCapture` (`UISnapshots.swift:208-214`) already calls `NSApp.activate(ignoringOtherApps:)` and
     `makeKeyAndOrderFront`. On macOS 14 and later, activation is cooperative, and the runner launches the bare binary
     from a script while another app is frontmost, so the request is ignored and nothing checks the result.
   - This is WO-01 follow-up 1. The docs still say "active windows".
2. **A real defect hidden by 1.**
   - In a key window, the macOS sidebar fills the selected row with the app accent and draws its label and symbol in
     white. So does any system control that draws white on `controlAccentColor`:
     - the switch knob on an "on" track;
     - the checkbox tick;
     - the default-button label.
   - WO-03 set `AccentColor` (and so the app accent) to ink, which is `#E6E6EA` in dark mode. White on it is **1.24:1**,
     so it is unreadable. `.listItemTint(.monochrome)` (`SettingsWindow.swift:122`) tints the symbols only; it doesn't
     change the selection fill.
   - The app accent applies only while the system accent is **Multicolor**, which is the macOS default. That is why
     the owner, with a fixed system accent, sees blue.
   - The off-screen dark snapshots can't show this either: AppKit draws their switches grey
     (`en-dark/settings-en-general.png`).
   - Windows is not affected. WinUI lets the app set the text colour on the accent, and WO-03's `App.xaml` does. The
     sampled `en-dark` switch is `#E6E6EA` with a dark knob.
3. **A seam under the logo.**
   - The "OpenTypeless" header is a `.safeAreaInset(edge: .top)` on the sidebar `List` (`SettingsWindow.swift:131-140`).
   - On macOS 26 the sidebar is a floating panel, and the inset sits outside it, on the window background.
   - The live picture shows the panel's top edge as a seam under the logo, so the sidebar reads as two pieces.

## What to do

### 1. Make the live capture key and active, and fail when it isn't
- In `--live`, before the first window:
  - `NSApp.setActivationPolicy(.regular)`;
  - activate with `NSApp.activate()`, keeping the deprecated call as a fallback;
  - if that isn't enough on the runner, have `run_snapshots.py` start the built `.app` through LaunchServices
    (`open -W -n <app> --args --snapshot … --live`) rather than running the bare binary, and take the output from the
    same folder as now.
- In `showAndCapture`, for **titled** windows, wait up to 3 s for `NSApp.isActive && window.isKeyWindow`. If that
  doesn't happen, **fail the live run** and name the window. Borderless windows (the HUD) are exempt; the popover is
  exempt only if it can't become key.
- `check_snapshots.py` checks every `*-live/settings-*.png`: the close button at about (19, 19) px must be red
  (R > 200, G < 110, B < 110). Test it in `test_checks.py` with a grey sample and a red sample.
- Fix the wording in `docs/DEVELOPMENT.md` and in the `run_snapshots.py` summary so it says exactly what is captured.

### 2. A macOS accent that carries white
The Judge decided this:
- The system accent on macOS stays ink in **light** mode (`#2C2C30`, white on it 13.9:1).
- In **dark** mode it becomes a mid grey, **`#757579`**, the way Graphite does:
  - white on it: **4.59:1**, at least 4.5:1 for the sidebar label;
  - against the window, `#1E1E1E`: 3.63:1;
  - against a grouped-form row, `#2C2C2E`: 3.04:1, at least 3:1 for a switch track.
- **`Brand.ink` / `Brand.onInk` don't change.** The app's own ink fills (keycaps, the Shortcut preset, the
  dark-mode prominent buttons drawn with `onInk`) stay near-white with a dark label.

The steps:
- `Assets.xcassets/AccentColor.colorset`: set the dark entry to `#757579`.
- `DesignSystem.swift`: add **one** token line next to `ink`:
  `static let systemAccent = Color.dynamic(light: 0x2C2C30, dark: 0x757579) // token: accent.system`, with a comment
  saying it is the colour AppKit draws white on, and that app code uses `Brand.ink`.
- `test_design_tokens.py`:
  - add a `PLATFORM_ONLY = {"accent.system": "macOS"}` exemption, with the reason: WinUI takes the on-accent text
    colour from `App.xaml`, so Windows keeps ink + `onInk`;
  - change `test_macos_accent_colour_is_ink` to check `accent.system`;
  - add an assertion that white on the dark `accent.system` is ≥ 4.5:1 and the colour against `#2C2C2E` is ≥ 3:1.
- `docs/DESIGN.md` §UI: one sentence on this split. This line is WO-03's; no phase-B order edits it.
- `.github/workflows/macos.yml`: after packaging, check that the app's `Info.plist` has
  `NSAccentColorName = AccentColor` and that `Contents/Resources/Assets.car` exists. This is WO-03 follow-up 3.

**App code that means ink must say ink.**
- Before the accent changes, replace `Color.accentColor` with `Brand.ink` (keeping each opacity) wherever app code
  meant ink. In light mode the pixels are identical, and in dark mode they stay what they are now.
- Lines this order owns now, since WO-04 is merged:
  - `HUD.swift`: the glass tint (≈438), the ↑ circle and ring (≈593, 597), and the mode badge (≈776–777). The owner
    wants the capsule's look kept.
- After WO-06, WO-07 and WO-08 merge, do the same for any `Color.accentColor` left in:
  - `MenuPopover.swift`;
  - `Onboarding.swift`;
  - `HistoryPage.swift`;
  - `SettingsPages.swift:658`.

  Until then, those Workers should already write `Brand.ink` in their own files.
- At the end, `grep -n "accentColor" macos/Sources/OpenTypeless` should list only deliberate system-accent uses, each
  with a comment.

**Parity.** Token values stay identical for every shared token. `accent.system` is the one declared macOS-only token.
In dark mode, the "on" switches differ by platform: mid grey with a white knob on macOS, near-white with a dark knob
on Windows. That is accepted as each platform's idiom. Light mode is the same on both.

### 3. One sidebar surface
- Move the header into the `List`, as its first row: no tag, so it can't be selected, and `.selectionDisabled()`. It
  takes no hover or selection highlight.
- Keep the same padding and `AppTile(size: 28)`. Add `.accessibilityAddTraits(.isHeader)`.
- Remove the `.safeAreaInset`. No new strings: "OpenTypeless" is the name.

## Files owned
- `macos/Sources/OpenTypeless/SettingsWindow.swift`: the `SettingsSidebar` view only (WO-03's file; no phase-B order owns it).
- `macos/Resources/Assets.xcassets/AccentColor.colorset/Contents.json`.
- `macos/Sources/OpenTypeless/DesignSystem.swift`: the one `accent.system` line. It is distinct from WO-04's glow lines.
- `macos/Sources/OpenTypeless/UISnapshots.swift`: the `--live` activation and the key wait only. WO-04 must not touch
  this file.
- `scripts/ci/run_snapshots.py`, `scripts/ci/check_snapshots.py`, `scripts/ci/test_checks.py`,
  `scripts/ci/test_design_tokens.py`.
- `.github/workflows/macos.yml`, `docs/DEVELOPMENT.md` (the CI section), and one sentence in `docs/DESIGN.md` §UI.

Apart from the `accentColor` → `Brand.ink` lines above, don't touch `HUD.swift`, `HomePage.*`, `MenuPopover.swift`, `Onboarding.swift`, `HistoryPage.*` or any Windows file.
WO-04 to WO-08 own those.

## Acceptance (the Judge will check)
1. **No verdict on part 2 without a key-window PNG.** In `en-light-live` and `en-dark-live`, `settings-en-home.png` and
   `settings-en-general.png` must show:
   - coloured traffic lights;
   - full-strength sidebar labels;
   - the selected row filled with the accent: ink in light, about `#757579` in dark, sampled with PIL;
   - a white, readable label on that row;
   - the "on" switches in the accent, with a visible knob.
2. In the off-screen `en-dark/onboarding-en-4.png`, the "Start dictating" button is still near-white ink with a dark
   label. The keycaps and the Shortcut preset are unchanged.
3. In the live pictures, the logo sits inside the sidebar panel with no seam. The off-screen sidebar keeps its layout,
   with the rows no more than 4 px lower.
4. `check_snapshots.py` fails a live run whose settings windows are not key. `test_checks.py` covers this.
5. `test_design_tokens.py` passes with the exemption and the contrast assertion. `macos.yml` checks the plist key and
   `Assets.car`. CI is green.

## Expected score
- No dimension rises on its own. This order protects WO-03's E3 6.0 and F2 4.0: unreadable sidebar selections in the
  default dark setup would cost both about 0.5.
- I2 7.0 → 7.5, for the key-window gate that makes the live pictures trustworthy.
