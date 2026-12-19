# WO-55 report: pictures of what the owner actually sees

Branch `claude/wo-55`. Work order: `work-orders/round-13.md` § WO-55 (test gaps T1–T4 in `reviews/round-13a-judge.md`).
CI-only in effect: the app code touched is the snapshot run (`UISnapshots.swift`, `UISnapshots.cs`) and nothing a user
runs.

## What changed

### T1 — Windows "wide" is really wide

- **`scripts/ci/raise_display.ps1`** (new), run by a new `windows.yml` step, *Raise the display for the UI snapshots*,
  before the snapshots on both runners. It sets the display through `ChangeDisplaySettings` (P/Invoke via `Add-Type`;
  `Set-DisplayResolution` is a Windows Server cmdlet and wouldn't exist on the ARM64 runner's client Windows), trying
  1920 × 1200, 1920 × 1080, 1680 × 1050, 1600 × 1200, 1440 × 900, 1280 × 1024 in turn, and logs the size before and
  after, in the job log and on the run's summary page ("Windows display for the UI snapshots"). It never fails the
  step: the picture checks decide.
- **`UISnapshots.cs`**: the snapshot run also subclasses the settings window (`LetGrowPastScreen`, snapshot run only)
  and raises `ptMaxTrackSize` in `WM_GETMINMAXINFO` to the wide size + 64 px. That tracking size, the screen's size plus
  the frame, is what held the window at 1028 × 779. The `PreferredMaximumWidth/Height` set before wasn't enough. So
  even if the display can't be raised, the window can still grow past the screen.
- **`check_snapshots.py`**: `WINDOWS_WIDE_WIDTH` is 1400 (it was 1000), as the acceptance asks. A Windows wide picture
  that is still clamped now fails the run, and the error points to `window-sizes.txt`.
- The summary's trimmed-text section (below) also shows each Windows scenario's first `wide-*` line from
  `window-sizes.txt`, i.e. the size the window really got.

### T2 — the default window, 1180 × 760, on both apps

- New picture `default-<lang>-<page>.png` for every Settings page in every off-screen scenario (not live). It comes in
  the resize sequence: wide → **default (1180 × 760)** → settings (960 × 660, the one-column size) → narrow. It's listed
  right before the page's `settings-*` picture.
- macOS: `UISnapshots.settingsOpening = SettingsWindowSize.opening` (the app's own constant), passed to `save` as
  `"default-" + name`.
- Windows: `SettingsSizes` is now `[("wide", 1600, 1000), ("default", 1180, 760), ("settings", 960, 660), ("narrow",
  860, 540)]`. The search, landing and Models-warning pictures used `SettingsSizes[1]`. They now use `OneColumnSize`,
  looked up by prefix, so they stay at 960 × 660.
- `check_snapshots.py`: width checked like `narrow-*` (macOS 1180 × scale ± 2; Windows (1180 − 24) × scale …
  1180 × scale + 2); macOS height 760 × scale ± 2 (`MAC_HEIGHTS["default"]`). 59 pictures per English scenario (was 51).
- `test_checks.py` checks that both apps' sources carry the sizes (`SettingsWindowSize.opening` = 1180 × 760,
  `SizeToWorkArea(this, Hwnd, 1180, 760, …)`), the order, and the width/height tolerances.

### T3 — macOS Scratchpad with its window chrome

- The off-screen run's `scratchpad-<lang>.png` is now the real window (`ScratchpadWindowController.makeWindow`): centred
  on screen, made key, the app asked to be active (up to 1.5 s, picture taken either way), then captured with
  `CGWindowListCreateImage` without its shadow. That's the same capture the live run uses. The title bar and the
  toolbar (New note, Copy, Delete) are now in the picture. If the window server returns nothing, it falls back to the
  old off-screen two-pane drawing and prints why. The live run is unchanged.
- Not done: the HUD's glass backing (also listed in T3 by the judge). The work order's "Done looks like" names only the
  Scratchpad.

### T4 — Windows truncation audit

- `UISnapshots.cs`: every `Capture` walks the captured element's visual tree, skipping collapsed and fully transparent
  subtrees. It records each `TextBlock` with `IsTextTrimmed == true` as `<picture>\t<text>` (the text from `Text`, or
  its runs; newlines folded; one entry per text per picture). At the end the run writes `trimmed.txt`, which is empty
  when nothing is cut off, and prints the count.
- `run_snapshots.py`: for the Windows app (an `.exe`) it reads each scenario's `trimmed.txt` and adds a "Trimmed text
  (Windows, report only)" section to `summary.md` and the step summary. Each scenario gets a count and its wide-window
  size, plus up to 40 entries; the rest are in the artifact. A Windows scenario that exits cleanly without
  `trimmed.txt` fails the run. A trimmed text itself doesn't fail the run yet. Making new trims fail needs a baseline,
  which the first run will provide.

## Kept

WO-51's `crowded-*` pictures and checks are unchanged (still the size of `wide-*`, so on Windows now ≥ 1400 wide too).
`scripts/readme_images.py` and any README-image CI step are untouched (PR 99). No page code changed.

## Tests

- `python3 i18n/check.py`: 874 strings, 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 109 tests OK. New:
  `test_a_picture_not_at_the_size_the_app_opens_at_fails` and
  `test_windows_trimmed_text_is_in_the_summary_and_required`; inventory, wide-width and source-string tests were
  updated.
- `dotnet test windows/tests/TypelessCore.Tests`: 615 passed, 7 skipped.
- Swift and WinUI weren't built here (CI builds them).

## Build and run risks (for the reviewer of the CI run)

- **Windows display**: whether `ChangeDisplaySettings` works on the hosted runners (Hyper-V/Azure basic display
  adapter, and especially `windows-11-arm`) is unverified. The step's summary says what was obtained. If it fails, the
  subclass lets the window grow past the screen. Whether `RenderTargetBitmap` draws the part of a window that's off
  screen is also unverified. If both fail, `wide-*` and `crowded-*` fail the 1400 px check and the Windows job goes
  red, on purpose: that's the acceptance. The fallback would then be rendering pages in a host element sized
  explicitly.
- **`TextBlock.IsTextTrimmed`** is a WinUI 3 property (read-only). `Win32.POINT` is the existing struct in `Win32.cs`.
  The new `using System.Runtime.InteropServices;` could, in theory, cause a name clash. I didn't spot one.
- **macOS Scratchpad**: the off-screen run now shows one real titled window on the runner's screen for about 2 s per
  language. If `CGWindowListCreateImage` (resolved by `dlsym`, as before) returns nil, the old picture is used. The
  picture's size is now the window's frame, 780 × 520 at the screen's scale, as before (full-size content view). It
  isn't size-checked.
- **Run time**: +8 pictures per scenario (~1 s each on macOS, 0.6 s on Windows) ≈ +1 min per platform; within the
  120 s per-scenario timeout and the 15-minute step.

## Expected effect

No score of its own. It makes WO-52..54 measurable at the size the owner sees, puts Windows' two-column pages in the
pictures for the first time, and turns truncation into a list instead of something only found by eye.
