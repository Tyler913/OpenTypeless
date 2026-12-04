# WO-01: Make the UI snapshots tell the truth

**Size:** M · **Platforms:** macOS + Windows + CI · **Depends on:** nothing · **Blocks the review of:** WO-03 to WO-08

## Goal

Every PNG that CI renders shows what a user would see, closely enough that the Judge can accept or reject UI work by
looking at it.

## Why

- **I2 Test coverage (7.0)** and indirectly every visual dimension, **E1–E7 (3.0–5.5)**. The Judge can't score what CI
  can't show. Four problems today (see `scorecard.md` §Snapshot fidelity):
  1. The macOS Scratchpad snapshot is a black-to-white gradient (`mac/*/scratchpad-en.png`). `UISnapshots.swift:88`
     re-parents the split view controller's `contentView` into a borderless window.
  2. The Windows HUD snapshots are only the capsule's *content*: 144×26 px of glyphs on flat grey
     (`win/en-dark/hud-recording.png`). The capsule's Mica backdrop isn't in the XAML tree that `RenderTargetBitmap`
     draws (`UISnapshots.cs:110,128-153`). The macOS HUD snapshots are 420×110 on a gradient, so the two can't be
     compared either.
  3. The dark "in use" scenario has no API key, so **no snapshot ever shows the app fully set up**: every in-use page
     also carries the setup warnings.
  4. On macOS, off-screen rendering draws no Liquid Glass and an inactive window. There is no truthful macOS picture at
     all.

## Spec

### 1. `macos/Sources/OpenTypeless/UISnapshots.swift`

**a. Scratchpad, off-screen.** Stop re-parenting `scratchpad.contentView!`. Build the view directly the way the
settings pages already are (lines 58-64):
- an `HStack(spacing: 0)` of `ScratchpadSidebar(store:model:)` at the sidebar's width (220, as `makeWindow` sets
  `minimumThickness`), a `Divider()`, and `ScratchpadDetail(store:model:)`;
- `.background(Color(nsColor: .windowBackgroundColor))`;
- saved at 780×520 with `save(NSHostingView(rootView:), …)`.

Read `ScratchpadWindow.swift:197-300` for the two views' initialisers. Don't change `ScratchpadWindow.swift`. If a view
needs something it can't get from outside, say so in your report. The `--live` branch stays as it is.

**b. Active-window look, off-screen.**
- Put `.environment(\.controlActiveState, .key)` on the root view of every off-screen snapshot: settings, onboarding,
  Scratchpad, popover and HUD.
- If CI shows that it changes nothing (switches still grey), remove it again and say so in the report. Don't spend
  more than one CI round on it.

**c. `--live` keeps working with `--lang en`.** It already does (line 44). Make sure:
- a `--live` run writes exactly the off-screen inventory plus `popover-live.png`;
- it exits non-zero on a capture failure, as today.

### 2. `windows/src/OpenTypeless/UI/UISnapshots.cs`: the HUD on the same canvas as macOS

Add `CaptureHud(FrameworkElement content, string path, bool growsDown)` and use it for the eight `hud-*` captures
instead of `Capture`. It works in physical pixels, with `s = XamlRoot.RasterizationScale`:

1. Render `content` with `RenderTargetBitmap` as now, and keep its premultiplied BGRA pixels (w × h).
2. Make a canvas of `420·s × 110·s`, filled with a horizontal gradient through
   - `#FF9500` at 0,
   - `#FF2D55` at 0.5,
   - `#007AFF` at 1.

   These are SwiftUI's `.orange`, `.pink` and `.blue` in light mode, the backdrop macOS uses (`UISnapshots.swift:121-122`).
3. **Capsule backdrop.** Draw a rounded rectangle the size of the content with corner radius `min(h/2, 22·s)`. Fill
   it with the colour the capsule's backdrop has on screen: until WO-04 lands, the theme's window colour (32,32,32
   dark / 243,243,243 light), as `Capture` already assumes. After WO-04 the content is opaque, so this backdrop is
   covered and does no harm. Anti-alias the edge: coverage from the distance to the rounded rect, clamped 0–1.
4. Alpha-composite the content over it.
5. **Position.** Centred horizontally. Vertically, the content's bottom edge sits `24·s` above the canvas's bottom; for
   `hud-top` (growsDown) its top edge sits `24·s` below the canvas's top. This matches the macOS panel
   (`HUDController.edge = 24`).
6. Encode as PNG at the canvas size.

`Capture` stays as it is for every other surface.

### 3. `scripts/ci/run_snapshots.py`

**a. Configured dark scenarios.** The dark (in-use) scenarios also get
`OPENROUTER_API_KEY=sk-or-v1-snapshot-placeholder` in `env`. Both apps read that variable in place of the stored key
(macOS `Settings.swift:241`, Windows per `DEVELOPMENT.md`'s table). The dark pages then show the app set up, and the
light pages still show the first run with its warning.

The snapshots must not make network calls with it. If you find any code path in snapshot mode that would (a key test,
a credit balance, `/models` with auth), report it. If it slows a scenario by more than 10 s, stub it behind
`UISnapshots.active` / `UISnapshots.Active`. Never send the placeholder anywhere.

**b. Sample dictations that clean-up changed.** `SAMPLE_DICTATIONS` grows an optional raw text, so History shows a
real raw/clean difference (WO-08 needs it, and the current "Raw transcript" disclosure benefits). Use exactly these two
raw texts; the others stay raw == polished:

| Polished (as today) | Raw (new) |
|---|---|
| `Let's move the launch review to Friday at 3, and invite the design team.` | `Um, let's move the launch review to Thursday, no, Friday at 3, and, uh, invite the design team.` |
| `我想在设置页加一个 toggle，用户可以在 light mode 和 dark mode 之间切换，默认跟随 system。` | `那个，我想在设置页加一个 toggle，嗯，用户可以在 light mode 和 dark mode 之间切换，默认就是跟随 system。` |

Write `rawText` = raw and `polishedText` = polished in `session.json`. Keep the test
`test_sample_data_is_what_both_apps_read` passing: update it to check that `rawText` and `polishedText` can differ.

**c. A best-effort live macOS scenario.**
- A new flag, `--live`, makes the script also render `en-light-live` and `en-dark-live`. They use the same data
  seeding and env as `en-light` / `en-dark`, plus `--live` on the app's command line.
- Their inventory is the normal one plus `popover-live.png`.
- Their failures (exit code, timeout, missing or blank images) are **reported but not fatal**: list them under a
  heading `Live (best effort)` in `summary.md`, and still exit 0 if only live scenarios failed. A runner that can't
  capture windows must not turn CI red.

**d. A contact sheet per scenario.** After each scenario, write `output/contact-<scenario>.png`. It tiles every PNG of
the scenario at 50 % scale on a neutral grey (#808080) background, in inventory order, each with its file name under
it in 12 px text (PIL's default font is fine), at most 4 per row. It sits at the output root, *not* in the scenario
folder, so the inventory check is unaffected. It only exists to speed up review.

### 4. `scripts/ci/check_snapshots.py`

`expected_files(language, live=False)`: `live=True` adds `popover-live.png`. `check()` takes the same flag.

### 5. `scripts/ci/test_checks.py`

Add tests for:
- the live inventory;
- live failures being non-fatal while normal ones stay fatal;
- the contact sheet being written outside the scenario folder;
- the seeded raw/polished pairs.

### 6. `.github/workflows/macos.yml`

The `Check the packages and all UI snapshots` step passes `--live` to `run_snapshots.py` only when
`matrix.arch == 'arm64'`. Nothing else changes.

### 7. `docs/DEVELOPMENT.md` §Continuous integration

One or two sentences:
- the dark scenarios run with a placeholder key;
- the arm64 macOS run also tries a live (window-server) capture of en-light and en-dark, which is reported but not
  required;
- the contact sheets.

## Constraints

- The Windows workflow needs no change: the HUD fix is in the app.
- The off-screen inventory (22 images per scenario) and its failure rules stay exactly as strict as now.
- No new user-facing strings.
- Don't touch `HUD.swift`, `HudWindow.cs` or `ScratchpadWindow.swift`. They belong to other work orders, or need no
  change.

## Acceptance criteria (the Judge checks)

1. `python -m unittest discover -s scripts/ci -p 'test_*.py'` passes on Linux.
2. CI is green on both workflows (arm64, x64, Windows x64, ARM64).
3. In the artifacts:
   - `mac/*/scratchpad-*.png` shows a list of three notes beside an editor showing the newest note. No gradient.
   - `win/*/hud-recording.png` and `hud-working.png` are **420×110**, with a capsule-shaped backdrop holding ✕, the
     waveform (or dots) and ↑ (or ■), centred over the orange-pink-blue gradient. `hud-top.png` is anchored to the
     top. `hud-error.png` shows the wrapped notice inside a rounded backdrop.
   - `*/en-dark/settings-en-home.png` and `popover-en.png` show **no** setup warning and no "Setup needed" pill.
     `*/en-light/...` still show them.
   - `*/en-dark/settings-en-history.png`: the selected (first) record's raw transcript differs from its text.
   - The arm64 macOS artifact has `en-light-live/` and `en-dark-live/` with 23 PNGs each, **or** `summary.md`
     explains under "Live (best effort)" why not (the Judge then decides on a follow-up).
   - `contact-*.png` files at the artifact root.
4. `git diff` touches only the files owned below.

## Expected score change

- I2 7.0 → 7.5. It also makes E1–E7 judgeable, which is a prerequisite.

## Files owned

- `macos/Sources/OpenTypeless/UISnapshots.swift`
- `windows/src/OpenTypeless/UI/UISnapshots.cs`
- `scripts/ci/run_snapshots.py`
- `scripts/ci/check_snapshots.py`
- `scripts/ci/test_checks.py`
- `.github/workflows/macos.yml`
- `docs/DEVELOPMENT.md` (the CI section only)
