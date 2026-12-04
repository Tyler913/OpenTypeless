# WO-09 report: the macOS sidebar in an active window, and live captures that are really key

*Worker, 2026-12-04. Branch `worktree-agent-aac174594434fc840`. It started from `claude/sleepy-hawking-y2phfy` @ `a951917`
and has since merged the branch twice: at `3d33ab9` (the amended order, with WO-04 in it) and at `e820afa` (WO-06).*

## Summary

- **Why the live captures were inactive.** The snapshot path runs before `app.run()` (see `main.swift`). The app was
  an accessory app that never called `finishLaunching`. Nothing dispatched events either: `RunLoop.main.run(until:)`
  leaves the window server's activation and key-window events in the queue. So
  `activate(ignoringOtherApps:)` + `makeKeyAndOrderFront` couldn't produce an active app with a key window.
- **What `--live` now does before the first window:**
  - `setActivationPolicy(.regular)`;
  - `finishLaunching()`;
  - `NSApp.activate()`, then the deprecated `activate(ignoringOtherApps:)` if the app isn't active within 1 s.
- **The waits now run the event loop.** Every live wait uses `nextEvent` + `sendEvent`, the same work as `app.run()`.
- **Each titled window must become key.** The app waits up to 3 s for `NSApp.isActive && window.isKeyWindow`. If that
  doesn't happen, the live run stops with `[not-key] <file>: the <title> window didn't become the key window…`.
- **Two checks fail CI when a window isn't key:**
  - the app's `[not-key]` error;
  - `check_snapshots.py` finding a non-red close button in a live Settings picture.

  Every other live failure stays best effort.
- **A second attempt through LaunchServices.** When the app is inside an `.app` (as in CI), a live scenario that isn't
  key is tried once more with `open -W -n --env … <app> --args …`, the order's fallback. Only that attempt's pictures
  count.
- **The dark accent is now `#757579`.** `AccentColor` and the new macOS-only token `accent.system` are ink in Light
  mode and `#757579` in Dark mode. `Brand.ink` / `onInk` are unchanged.
- **The HUD keeps its colours.** Its five `Color.accentColor` uses are now `Brand.ink` (the amendment), so the capsule
  doesn't turn grey.
- **The sidebar header is inside the list.** It is the first row of the first group, so it sits in the floating panel.

## Changes, file by file

### `macos/Sources/OpenTypeless/SettingsWindow.swift` (`SettingsSidebar` only)
- `.safeAreaInset(edge: .top)` is removed.
- `header` is a new private view, inserted as the first row of the first `Section`. It isn't a separate row before
  the sections, because that would add a section gap and push the pages down.
- It has no tag, `.selectionDisabled()`, `.accessibilityElement(children: .combine)` and
  `.accessibilityAddTraits(.isHeader)`.
- The padding is the same as before (horizontal `Space.l`, top `Space.s`, bottom `Space.m`), as is `AppTile(size: 28)`
  in a headline `Text`. `.listRowInsets(EdgeInsets())` replaces the row's insets, so the header is 48 pt tall as
  before.
- No new strings.

### `macos/Resources/Assets.xcassets/AccentColor.colorset/Contents.json`
- The dark entry is now `0x75 / 0x75 / 0x79`. Light is unchanged (`#2C2C30`).

### `macos/Sources/OpenTypeless/DesignSystem.swift`
- One token line next to `ink`, with a three-line doc comment:
  `static let systemAccent = Color.dynamic(light: 0x2C2C30, dark: 0x757579) // token: accent.system`.
- The comment says it is what AppKit draws white on, that it is macOS only, and that app code uses `Brand.ink` with
  `onInk`.
- **Not changed (outside the one line):** the `Brand` enum's doc comment and `ink`'s line comment still call ink "the
  app accent", which is now true only in Light mode. Left for WO-03's owner, or a one-line follow-up.

### `macos/Sources/OpenTypeless/HUD.swift` (the amendment)
- `Color.accentColor` → `Brand.ink` on five lines, each opacity kept:
  - the glass tint (438);
  - the ↑ circle and ring (593, 597);
  - the mode badge fill and text (776, 777).
- The pixels are identical in Light mode, and in Dark mode they stay what they were before the accent changed.

### `macos/Sources/OpenTypeless/UISnapshots.swift` (`--live` only)
- `run`: `if live { prepareLiveApp() }` right after the appearance is set.
- `prepareLiveApp()`: `.regular`, `finishLaunching()`, then `requestActivation()`.
- `requestActivation()`: `NSApp.activate()` (macOS 14+). If the app isn't active within 1 s, it calls
  `activate(ignoringOtherApps: true)` as well.
- `pumpEvents(for:until:)`: `nextEvent(matching: .any, until:, inMode: .default, dequeue: true)` + `sendEvent`, in
  slices of 50 ms at most. It returns whether the condition held.
- `showAndCapture`:
  - For a titled window: it re-requests activation if needed, calls `makeKeyAndOrderFront`, then waits up to 3 s for
    `NSApp.isActive && window.isKeyWindow`.
  - If that doesn't happen, it throws an error that starts with `notKeyMarker` (`[not-key]`) and names the file, the
    window's title and both flags.
  - Borderless windows (the HUD) skip the wait.
  - The popover still goes through `capture` directly, so it is exempt.
  - The 0.9 s settle now pumps events instead of `RunLoop.main.run`.
- **The off-screen path is untouched.** None of the new code runs without `--live`.
- **APIs checked against the macOS 26 SDK surface:**
  - `NSApplication.activate()` (macOS 14);
  - `finishLaunching()`;
  - `nextEvent(matching:until:inMode:dequeue:)`;
  - `sendEvent(_:)`;
  - `NSWindow.isKeyWindow`;
  - `styleMask.contains(.titled)`;
  - `View.selectionDisabled()` (macOS 14);
  - `listRowInsets`.

  Everything is on the `@MainActor` `UISnapshots` enum. The closures are non-escaping. The one deprecation warning is
  `activate(ignoringOtherApps:)`, already used in four other files.

### `scripts/ci/check_snapshots.py`
- New `CLOSE_BUTTON = (19, 19)`, `NOT_KEY = "not key"`, `is_red(rgb)` (R > 200, G < 110, B < 110), `close_button(image)`
  and `not_key(name, image)`.
- `close_button` averages the 5 × 5 pixels round (19, 19), scaled for a 2× capture (`round(width / 960)`).
- In a live run, every `settings-*.png` whose close button isn't red gets the error
  `"<name>: not key: the close button near (19, 19) is #414141, not red, …"`.
- On the phase-A artifacts:
  - `en-dark-live` now fails on all eight Settings pictures (`#414141`);
  - the off-screen `en-dark` still passes (22 images).

### `scripts/ci/run_snapshots.py`
- `run_app()` factors out one attempt: the log, the timeout and the images written so far.
- `app_not_key()` reads `[not-key]` lines from the app's output. `split_not_key()` separates the check's key errors.
- `app_bundle()` and `launch_services_command()` build the retry: `open -W -n --stdout/--stderr <folder>/launch.*.log`,
  `--env` for each scenario variable (`open` passes none of its own), `<.app> --args <the same app arguments>`.
- **A live scenario with key errors, not hung, in an `.app`, is tried again:**
  - the old PNGs and `error.txt` are deleted;
  - if `open` times out, `pkill -f <scenario folder>` ends the app it left running, and the first attempt's verdict
    stands.
- **What fails the run.** Key errors go to a new `not_key` list, printed under "**Not key (fails the run):**" in the
  live section. `main` exits 1 on `errors or not_key`. Everything else live stays under "Live (best effort)",
  non-fatal.
- **The off-screen scenarios can't be affected.** They run first, in their own processes. Their errors and their hang
  flag are separate. A live failure or hang only skips the other live scenario.
- **The wording is fixed.** The docstring and summary now say exactly what is captured:
  - Liquid Glass;
  - every titled window key in the active app, checked by the app before each capture and by the red close button;
  - the HUD borderless and never key;
  - `popover-live.png` is the real panel;
  - a window that isn't key fails the run, the rest is reported.

### `scripts/ci/test_checks.py`
- **Two test stand-ins changed. These are fixtures, not weaker assertions.** A key window has a red close button, and
  the check now requires it:
  - the fake app (`render`, via a new `write_inventory`) draws one in live Settings pictures;
  - `test_live_inventory…` paints it before its assertions.
- New `key_window(image, colour, scale)` helper.
- `test_live_settings_windows_must_be_key`:
  - grey samples, `(65,65,65)` dark and `(220,220,220)` light, fail with `not key`;
  - red passes at 1× and in a 2× capture;
  - red at the 1× spot in a 2× capture fails;
  - a picture too small fails;
  - an off-screen run never asks;
  - `is_red` gets a red sample and five colours it must not take for red.
- `test_a_live_window_that_isnt_key_fails_the_run`, via both routes (the app's `[not-key]` line, and grey pictures):
  - the exit code is 1, and both live scenarios are listed under "Not key";
  - the off-screen part of the summary is unchanged ("All 132 images decoded"), and every off-screen folder passes
    `check`;
  - a bare binary gets no `open` retry;
  - exit code and missing images stay best effort.
- `test_a_packaged_app_whose_windows_arent_key_is_tried_again_through_launch_services`:
  - the exact `open` command: `-W -n`, the `.app`, the `--args`, `--stderr` path, `OPENTYPELESS_DATA_DIR`, and the
    placeholder key only for dark (the caller's real key never);
  - the first attempt's stray PNG is gone;
  - the run exits 0, with the retry noted.
- `test_launch_services_that_is_not_key_either_or_hangs_still_fails`:
  - a retry that isn't key exits 1, with the retry's `[not-key]` lines, not the first attempt's;
  - a retry that hangs runs `pkill -f <folder>`, keeps the first verdict, and skips the other live run.
- `run_main` gained an `executable=` parameter.

### `scripts/ci/test_design_tokens.py`
- New `PLATFORM_ONLY = {"accent.system": "macOS"}`, with the reason in a comment. `compare_tokens` skips it and flags it
  if Windows ever defines it. The docstring is updated.
- `luminance()` and `contrast()` follow WCAG.
- `test_macos_accent_colour_is_ink` → `test_macos_accent_colour_is_accent_system`. The colourset must equal
  `accent.system`, and `accent.system` in Light mode must equal ink.
- `test_macos_accent_carries_white` checks:
  - white on either value ≥ 4.5;
  - dark against `#2C2C2E` ≥ 3;
  - dark against `#1E1E1E` ≥ 3.
- Parser tests:
  - `test_a_platform_only_token_is_on_its_platform_alone`;
  - `test_contrast_ratios`: 21:1 and 1:1 sanity, the order's 4.59 and 3.04, and white on `#E6E6EA` < 1.3.
- The measured ratios:
  - white on `#757579`: 4.59;
  - `#757579` on `#2C2C2E`: 3.04;
  - on `#1E1E1E`: 3.63;
  - white on `#2C2C30`: 13.9.

### `.github/workflows/macos.yml`
- In "Check the packages", after the architecture check:
  - `plutil -extract NSAccentColorName raw` must be `AccentColor`;
  - `Contents/Resources/Assets.car` must exist;
  - otherwise the step fails with `::error::`.
- The comment above `run_snapshots.py` now says a window that isn't key fails the step.

### `docs/DEVELOPMENT.md` (CI section) and `docs/DESIGN.md` (§UI, one sentence)
- **DEVELOPMENT.md:** the live paragraph now says exactly what the live run does: regular app, activation, the 3 s key
  wait, the red close button, the fatal key gate with the LaunchServices retry, the HUD captured as it is, and the
  rest best effort.
- **DESIGN.md:** one sentence in the Design tokens bullet, on `accent.system`: `#757579` dark and why, app ink fills
  keep `Brand.ink`/`onInk`, Windows keeps ink.
- **Merge conflict.** Merging WO-06 conflicted on the neighbouring "Less on the page" line. I took WO-06's text for
  that line and kept my sentence.

## Acceptance criteria

1. **Key-window PNGs, sampled.** Only CI can tell. The root cause is fixed in code, the app refuses to capture a titled
   window that isn't key, and the check rejects a grey close button. If CI is green with live scenarios present, the
   Settings pictures had red close buttons. The selected-row fill (ink / `#757579`), the white label and the switches
   must be sampled by the Judge.
2. **Off-screen `en-dark/onboarding-en-4.png`. Probably not met as written, and not fixable inside my files.**
   - The order assumes the dark-mode prominent buttons are "drawn with `onInk`". They aren't.
     `Onboarding.swift:166, 173, 180, 183` ("Continue", "Start dictating") and `:399` (the selected provider tile) are
     plain `.buttonStyle(.borderedProminent)`, coloured by the system accent. No code on the branch draws a button
     with `onInk`; its only use is the HUD's ✕ glyph.
   - So in dark mode, wherever AppKit draws them in the accent, these buttons become `#757579` with a white label
     (4.59:1, readable), not near-white ink with a dark label.
   - The keycaps (`KeyCapColors`) and the Shortcut preset (`Brand.ink`) are unchanged.
   - **To keep them ink:** WO-07, which owns `Onboarding.swift`, needs a small custom `ButtonStyle` that fills with
     `Brand.ink` and labels with `Brand.onInk`. `.tint(Brand.ink)` alone would likely keep AppKit's white label on
     near-white.
   - I didn't touch `Onboarding.swift`: the amendment gives me only its `accentColor` lines after WO-07 merges, and a
     button style isn't one of them.
   - **Judge's decision:** accept mid-grey prominent buttons in dark mode (consistent with the sidebar and the
     switches: the system accent), or forward the ink button style to WO-07.
3. **No seam in the live pictures; off-screen rows at most 4 px lower.** Expected met, but needs the PNGs.
   - **Live:** the header is a list row, so it is inside the panel.
   - **Off screen:** the header is 48 pt either way. Before, it sat above the list's top margin; now it sits below it.
     So the rows should land at the same y.
   - **Risk:** if `listRowInsets` were ignored in a sidebar list, the default row insets would add a few points, and
     the logo would move right by the list's own horizontal margin.
4. **`check_snapshots.py` fails a live run that isn't key.** Met, and covered by `test_checks.py` (four new tests,
   above).
5. **Token tests, `macos.yml`, CI green.** `test_design_tokens.py` passes with the exemption and the contrast
   assertions. `macos.yml` checks the plist key and `Assets.car`. CI is pending.

## Tests run here (exact results)

| Command | Result |
|---|---|
| `cd scripts/ci && python3 -m unittest discover -p 'test_*.py'` | `Ran 60 tests … OK` (53 before) |
| `python3 scripts/ci/test_design_tokens.py` | `Ran 16 tests … OK` |
| `python3 i18n/check.py` | `672 strings, 7 languages, 0 problems` (no strings added) |
| `dotnet test windows/tests/TypelessCore.Tests --nologo` | `Passed! - Failed: 0, Passed: 535, Skipped: 6, Total: 541` |

- **Prompts are unchanged:**
  - `Prompts.swift` `d8c7ea6c…88e8`;
  - `Prompts.cs` `0d136714…dbcb`.
- **`macos.yml` parses (PyYAML).** I couldn't run actionlint here: running a downloaded binary was refused. The new
  lines are plain bash in an existing `run:` block.
- **The check on the real phase-A live PNGs:** all eight `en-dark-live` Settings pictures fail with `#414141`. The
  off-screen `en-dark` passes.

## Which PNGs the Judge should check (from `snapshots-macos-arm64`)

- **`en-light-live/` and `en-dark-live/`, `settings-en-home.png` and `settings-en-general.png`:**
  - traffic lights red, yellow and green (the check enforces red at (19, 19));
  - full-strength sidebar labels;
  - the selected row filled: ink `#2C2C30` in light, about `#757579` in dark;
  - a white label and symbol on it;
  - "on" switches in the accent, with a white knob.
  - The logo inside the floating sidebar panel, with no seam under it.
- **`en-*-live/onboarding-en-*.png`, `scratchpad-en.png`:** active windows too (enforced by the app's key wait).
- **`en-dark/onboarding-en-*.png`:** criterion 2. "Continue" and "Start dictating" are `.borderedProminent` on the
  system accent, so expect `#757579` with a white label wherever they were drawn in the accent before. See above.
- **`*/settings-*-*.png` off screen:** the sidebar header and the first rows at the same height as in the phase-A
  PNGs, within 4 px.
- **`en-dark-live/hud-*.png`:** the capsule's tint, the ↑ ring and the badge unchanged (`Brand.ink`, not grey).
- **`summary.md`:** there should be no "Not key" list. If "tried again through LaunchServices" appears, the bare binary
  wasn't enough, and `open` was.

## Risks

- **The gate can turn CI red.** If the runner refuses activation both ways (bare and `open`), the arm64 job fails on
  "Not key". That is what the order asks for. Losing the window server altogether would also show as "not key".
  The summary says which window it was, and whether the app was active.
- **The `open` fallback is untested on a Mac.** `open --env` / `--stdout` / `--stderr` exist on current macOS, but
  this path was only tested with fakes. It runs only when the first attempt wasn't key, so it can't make a passing run
  fail.
- **Compile risk is low.** Every API above is in the SDK. `requestActivation` and `pumpEvents` are small. There is one
  deprecation warning, which is allowed.
- **Remaining `Color.accentColor` uses**, for after the other orders merge (the amendment's list):
  - `Onboarding.swift` (4, WO-07);
  - `HistoryPage.swift` (4, WO-08);
  - `SettingsPages.swift:658` (the dashed drop zone).

  In Dark mode they turn mid grey now, which is still visible. `MenuPopover.swift` has none left after WO-06.
- **Run time.** A live run with key windows is about as long as before. The key wait ends as soon as the window is
  key. In the worst case a retry adds up to 120 s per live scenario, which is within the step's 15 minutes.

## Expected effect

- E3 6.0 and F2 4.0 are protected: no unreadable white-on-ink selections in the default dark setup.
- I2 7.0 → 7.5, for a live capture whose key state is enforced by the app and by the check, with regression tests.
