# WO-01 report: make the UI snapshots tell the truth

*Worker, 2026-12-02. Branch `worktree-agent-ad91658d2c99e4652`, based on `claude/sleepy-hawking-y2phfy` @ `739b57f`.*

## Summary

The order's four snapshot problems, and what this branch does about each:

- **The macOS Scratchpad gradient is gone.** The Scratchpad is now built from its two SwiftUI panes, the same way the
  settings pages are.
- **The Windows HUD is drawn as a capsule on the 420 × 110 gradient macOS uses.** It is the whole capsule, not the
  glyphs cropped tight.
- **The dark scenarios run with a placeholder OpenRouter key.** Every in-use page is set up. Clean-up changed two of
  the sample dictations, so their raw text differs from the inserted text.
- **The arm64 macOS run tries a live (window-server) capture of en-light and en-dark.** These runs are best effort:
  reported, never fatal.
- **Every scenario gets a contact sheet.**

Two one-line edits fall outside the files I own. Without them the placeholder key would be sent to openrouter.ai. They
are explained under "Outside the owned files".

## Changes, file by file

### `macos/Sources/OpenTypeless/UISnapshots.swift`
- **Scratchpad, off-screen (spec 1a).**
  - The code no longer moves `scratchpad.contentView!` into a borderless window.
  - It builds `HStack(spacing: 0) { ScratchpadSidebar(store:model:).frame(width: 220); Divider(); ScratchpadDetail(store:model:) }`
    on `windowBackgroundColor`, saved at 780 × 520 through `save(NSHostingView(rootView:), …)`.
  - `ScratchpadWindow.swift` is untouched. Both views are internal and take only `store` and `model`, so nothing was
    missing.
  - The `--live` branch still uses `ScratchpadWindowController.makeWindow`. The window is now created only in that
    branch.
- **Active-window look (spec 1b).**
  - `.environment(\.controlActiveState, .key)` is on the root of every off-screen render: settings, onboarding,
    Scratchpad and HUD. The popover goes through a small `activeLook(_:)` helper, which leaves `--live` alone.
  - `controlActiveState` is deprecated since macOS 15 (in favour of `appearsActive`), but it still has a setter. The
    package doesn't treat warnings as errors.
  - If CI shows the switches still grey, the next round should remove it (one CI round, as the order says).
- **`--live` (spec 1c).** With `--lang en`, a live run writes the 22 off-screen names plus `popover-live.png`.
  `checkPopover` now throws when the popover has no window. Before, it silently wrote no `popover-live.png`, and the
  run still exited 0. The position diagnostics still print when a screen is known. The `defer` closes the popover and
  removes the status item on every path.

### `windows/src/OpenTypeless/UI/UISnapshots.cs` (spec 2)
- **The eight `hud-*` captures use the new `CaptureHud(content, path, growsDown)`.** `growsDown` is
  `position == HudPosition.Top`.
- **I found why the old picture was 144 × 26.** `RenderTargetBitmap` draws only what has pixels, so a root `Grid` with
  no `Background` comes out cropped to its glyphs. The 162 × 44 capsule loses its 9-DIP insets and its 44-DIP
  height. The spec's literal step 3 ("a rounded rectangle the size of the content") would therefore have drawn a
  capsule that pinches ✕ and ↑ against its edges. The fix:
  - While it is drawn, `CaptureHud` gives an empty root `Panel`, `Border` or `Control` a background of the theme's
    window colour (32 dark, 243 light), then restores `null`.
  - The capsule rectangle is the content's `ActualWidth/ActualHeight × RasterizationScale`, which is the window's
    client area and so the real capsule. The render is centred in it.
  - A root that already has a background keeps it, so WO-04's opaque `_frame.Background` wins.
- **Composition, in physical pixels (s = `RasterizationScale`):**
  - The canvas is `420s × 110s`, a horizontal gradient #FF9500 → #FF2D55 (0.5) → #007AFF.
  - On it goes a rounded rectangle of the window colour, radius `min(h/2, 22s)` (as `HudWindow.Shape` cuts the
    region). It is anti-aliased from the signed distance to its edge, clamped 0–1.
  - The premultiplied content is composited over it, masked by the same coverage, the way the window region clips it.
  - The capsule is centred horizontally. Its bottom edge sits `24s` above the canvas bottom, or its top edge `24s`
    below the canvas top for `hud-top`.
  - The canvas grows only if a capsule were ever larger than it can hold. It can't be: at most 420 × 80 DIPs, plus 24.
- `Capture` itself is unchanged. Its PNG encoding moved into a shared `SavePng`, byte for byte the same.

### `scripts/ci/run_snapshots.py` (spec 3)
- **(a) The placeholder key.**
  - Dark scenarios get `OPENROUTER_API_KEY=sk-or-v1-snapshot-placeholder` (`PLACEHOLDER_KEY`).
  - Every scenario first drops an `OPENROUTER_API_KEY` inherited from the caller. A developer's own key can't make the
    light, first-run pictures look set up, and can't reach the app at all.
- **(b) Raw and polished text.**
  - `SAMPLE_DICTATIONS` entries gained a fourth field: the raw text, or `None` when clean-up left the text alone.
  - The two raw texts are exactly as specified. `session.json` gets `rawText` = raw (or the text) and
    `polishedText` = the text.
  - The newest record, which History selects, is one of the changed two.
- **(c) `--live`.**
  - Adds `en-light-live` and `en-dark-live` after the six normal scenarios. They use the same seeding and env, plus
    `--live` on the app's command line, and are checked against the 23-image live inventory.
  - Their failures (exit code, timeout, missing, blank or corrupt images) go to a separate list. It is printed under
    `#### Live (best effort)` in `summary.md` and the step summary, and never changes the exit code.
  - A live hang skips the other live scenario. A normal hang still skips everything after it, live scenarios included.
- **(d) Contact sheets.** After every scenario, `output/contact-<scenario>.png` is written beside the scenario folders,
  never inside them:
  - every PNG at 50 % in inventory order (anything unexpected comes after), at most four to a row, on #808080;
  - the file name under each tile, in PIL's default font at 12 px.

  A sheet that can't be written is logged and never fails the run.

### `scripts/ci/check_snapshots.py` (spec 4)
- New `inventory(language, live=False)`: the ordered list the contact sheets use.
- `expected_files(language, live=False)` is now `set(inventory(...))`. `live=True` adds `popover-live.png`.
- `check(directory, language, live=False)` and the CLI (`--live`) take the flag too.
- The off-screen inventory (22 per scenario) and every failure rule are unchanged.

### `scripts/ci/test_checks.py` (spec 5)
Seven new tests and one extended test:
- `test_live_inventory_is_the_off_screen_one_plus_the_real_panel`: 22 versus 23 images. A live run without
  `popover-live.png` fails, and the panel in an off-screen run is "unexpected".
- `test_live_scenarios_run_only_when_asked_with_the_apps_live_flag`:
  - without `--live`, six runs;
  - with it, eight;
  - the live runs are `en`, carry the app's `--live`, and write 23 images;
  - the summary has the live section only when asked.
- `test_live_failures_are_reported_but_not_fatal`: a live exit 1 and a live timeout both still exit 0. They are listed
  under "Live (best effort)", nowhere above it. A live hang skips the other live scenario.
- `test_off_screen_failures_stay_fatal_with_live`: an off-screen check failure or crash still exits 1, with `--live`
  on.
- `test_contact_sheets_are_written_beside_the_scenario_folders`: all eight sheets sit at the root, no scenario folder
  contains one, and every folder still passes the real `check`.
- `test_contact_sheet_follows_the_inventory_and_skips_what_is_missing`: tile order, size and background are checked
  with pixel samples. A corrupt image is skipped.
- `test_only_the_dark_scenarios_get_the_placeholder_key`: the caller's own key reaches no scenario.
- `test_sample_data_is_what_both_apps_read` (extended): `polishedText` is present, exactly two records differ, the
  newest is one of them, and every record has raw = the given raw or the text.

The new end-to-end tests stand in for the app with a fake `subprocess.run` that writes the inventory into the folder
named on the command line.

### `.github/workflows/macos.yml` (spec 6)
`run_snapshots.py … ${{ matrix.arch == 'arm64' && '--live' || '' }}` and a one-line comment. Nothing else changed.
actionlint 1.7.12 (the version CI pins) passes on the whole workflows folder.

### `docs/DEVELOPMENT.md` (spec 7, CI section only)
The snapshot paragraph now says:
- the dark scenarios run with a placeholder key, never sent;
- two of the sample dictations were changed by clean-up;
- the Windows HUD sits on the macOS canvas;
- there are contact sheets;
- the arm64 live capture is reported under "Live (best effort)" and never fails CI.

It also corrects "English/Chinese" to "English, Chinese and German", and adds the Scratchpad. The scenarios already
included both.

### Outside the owned files (two one-line guards)
- `macos/Sources/OpenTypeless/SettingsPages.swift`, `loadModels`: `guard !UISnapshots.active, let endpoint = … else { return [] }`.
- `windows/src/OpenTypeless/UI/Pages/ModelsPage.cs`, `LoadModels`: `if (UISnapshots.Active || … is not { } endpoint) return [];`.

**Why these were needed.** Spec 3a says the placeholder must never be sent, and asked me to report any path that
would send it:
- On both platforms, the Models page fetches `GET {base}/models` when it appears: the macOS `.task(id:)` modifiers,
  and Windows `LoadModelsIfNeeded`.
- That request carries the OpenRouter key as `Authorization: Bearer` whenever a key is set (`listHeaders` /
  `ListHeaders`).
- With the placeholder in the env, every dark scenario would have sent `sk-or-v1-snapshot-placeholder` to
  openrouter.ai.

The list only fills the model field's browse menu, which no snapshot opens, so skipping it changes no picture. It also
stops the light scenarios fetching the public list for nothing. The spec's own remedy is a stub "behind
`UISnapshots.active` / `UISnapshots.Active`", which can only live where the call is. No other work order owns either
file.

**The other paths I checked send no key:**
- the price catalogue (`PriceCatalog.fetch` uses only the base URL);
- OpenRouter hosts (`listHosts` has no auth header);
- `refreshModelInfo`, which runs only from `AppDelegate`/`App.OnLaunched` (not reached in snapshot mode) and on user
  edits;
- the preconnector, which runs on dictation only;
- the key Test button, which runs on click only.

## Acceptance criteria

1. **`python -m unittest discover -s scripts/ci -p 'test_*.py'` passes.** Met: 40 tests, OK (33 before).
2. **CI green on both workflows.** Only CI can tell. The Swift and C# were written against the surrounding code. The
   C# HUD code compiled and ran in a stand-in harness (below). The YAML passes actionlint.
3. **The artifacts.** Only CI can tell. What the code does for each item:
   - **`mac/*/scratchpad-*.png`:** three notes (the sample has three) beside the editor on the newest. There is no
     gradient path left.
   - **`win/*/hud-recording.png` and `hud-working.png`:** 420 × 110 at 100 % scale, the capsule centred, 24 px off the
     bottom. `hud-top` is anchored to the top. `hud-error` is a rounded rectangle with radius 22.
   - **`*/en-dark/settings-en-home.png` and `popover-en.png`:** no "No API key" issue, because the key is set and
     `--demo` grants the permissions, so no "Setup needed" pill. `*/en-light/…` keep it.
   - **`*/en-dark/settings-en-history.png`:** the first record has raw "Um, let's move … Thursday, no, Friday …".
   - **`en-light-live/` and `en-dark-live/`:** 23 PNGs each, or the reason under "Live (best effort)".
   - **`contact-*.png`:** at the artifact root: six per Windows and macOS x64 artifact, eight in the arm64 one.
4. **The diff touches only owned files.** Met, apart from the two justified one-line guards above, and this report.

## Tests run here (exact results)
- `python3 -m unittest discover -s scripts/ci -p 'test_*.py'`: `Ran 40 tests … OK`.
- `dotnet test windows/tests/TypelessCore.Tests --nologo`: `Passed! - Failed: 0, Passed: 523, Skipped: 6, Total: 529`.
- `python3 i18n/check.py`: `669 strings, 7 languages, 0 problems`. No strings were added.
- **Prompts unchanged:**
  - `Prompts.swift` d8c7ea6c…88e8;
  - `Prompts.cs` 0d136714…bcb;
  - no diff under either `TypelessCore`.
- **actionlint 1.7.12** (`-shellcheck= -pyflakes=`, as the Shared checks run it): clean.
- **The C# HUD code compiles.** I compiled the text of `CaptureHud` and its helpers, copied from the file, against
  stand-in WinUI types, with `TreatWarningsAsErrors` and nullable on. At scale 1.5 it produced a 630 × 165 canvas.
- **The composition math looks right.** I ported it to Python and ran it on the baseline Windows renders (the cropped
  ones, the fallback path): the capsule, the preview capsule and the wrapped error each sit correctly on the gradient.
- **The contact sheets work.** I rendered them from the baseline `mac/en-dark` and `win/en-dark` folders.

## Only CI can verify, and what to look for in the PNGs
- **macOS compiles** `.environment(\.controlActiveState, .key)`. I am fairly sure the key path is writable. If the
  build is red there, replace it with `\.appearsActive, true` or drop it.
- **Does `controlActiveState` change anything off-screen?** Compare `mac/en-dark/settings-en-general.png` switches
  and the onboarding's prominent buttons with the baseline. AppKit-backed controls (`NSSwitch`) may follow only the
  window's key state, in which case it does nothing and should go in round 2.
- **The Windows HUD backdrop takes effect** after the 100 ms wait. In the image, the area round ✕ and ↑ should be the
  flat window colour (32,32,32 dark) with rounded ends. A 144 × 26 glyph block inside a bigger capsule means
  `RenderTargetBitmap` ignored the temporary background. The capsule is still drawn, but the content is merely
  centred.
- **The Providers page.** `mac|win/*-dark/settings-*-providers.png` now shows the "Using the key in the
  OPENROUTER_API_KEY environment variable" note. That is true for this setup, and it is what a user with the env var
  sees.
- **The live run.** It needs a window server and `CGWindowListCreateImage` (found through `dlsym`) on macOS 26. If
  either is missing, the run says so under "Live (best effort)", and CI stays green.

## Risks
- **The Swift API.** Above, and the only compile risk I see. Everything else in the Swift diff reuses existing types
  and initialisers.
- **The live scenarios add time to the arm64 step:** about 20–30 s each, worst case 120 s for one hang. That is well
  within the step's 15 minutes.
- **Strictness is unchanged in effect.** A live run that used to write no `popover-live.png` silently now exits 1. That
  is more strict, but best effort in CI.

## Expected score effect
- **I2 7.0 → 7.5.** The snapshots are truthful for the Scratchpad, the Windows HUD and the set-up state, and there are
  live macOS captures when the runner allows. The new behaviour has regression tests.
- **E1–E7 become judgeable,** which is the prerequisite for WO-03 to WO-08.
