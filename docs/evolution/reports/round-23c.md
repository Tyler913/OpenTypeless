# Round 23, batch C report: WO-151, WO-154 (branch `claude/round-23c`)

*Worker, 2026-12-22. From `../work-orders/round-23.md`. Core changes and the CI scripts are tested on Linux. Swift and
WinUI don't build here, so CI is the first compile of the Swift and the first run of the pictures. `Prompts.swift`,
`Prompts.cs` and `AudioRecorder*` aren't touched (`git diff --stat 59b90780 -- …` is empty), and the version isn't
bumped. Only batch C's files and `i18n/strings.json` (one key added at the end) changed.*

## WO-151: each kept platform keeps its own time in the baseline

- `ci.yml` › screenshots › "Push the pictures" (`ci.yml:225-247`): each platform line is now
  `<platform> <sha> <run> <time>`. A replaced platform gets this run's time (`now`, also the folder's `time`). A kept
  platform keeps its own time, or the folder's old `time` when its line had none (WO-140's 3-word line, or a folder
  from before WO-140). The "Kept …" log line still names only the commit and run.
- `trim_baseline.py`: new `platform_time(text, platform)` (`:73`). `newest(candidates, sources, platform)` (`:112`)
  sorts the `pr-*` fallbacks by the platform's own time, else by the folder's time. `source_line` is unchanged, so the
  summary still says "commit …, run …".
- `test_trim_baseline.py` has these cases:
  - a kept platform keeps its time (`test_a_kept_platform_keeps_its_own_time`), and a 3-word line takes the folder's
    old time;
  - the fallback prefers a folder whose *platform* is newer (`test_the_fallback_goes_by_the_platforms_own_time`,
    `test_newest_prefers_the_platforms_own_time`);
  - every old format still reads (`test_platform_time_reads_every_format`).
- The existing push tests expect the new 4-word lines.
- actionlint 1.x with shellcheck (pip `actionlint-py`, `shellcheck-py`) is clean on `ci.yml`.

## WO-154: the panel's Your modes tile lists your modes and what the app in front runs

- **Core** (both apps, with cases in `testdata/app-profile-cases.json`):
  - `AppProfile.frontMode(profiles:modes:app:)` (`AppProfiles.swift:166`, `AppProfiles.cs:114`) returns the profile's
    name (trimmed, or the app when the name is blank) and the mode, but only when `modeChoice` runs it.
    → `frontMode`: 8 cases. They cover a running mode, another spelling of the app, a mode that's off, a deleted mode,
    a profile without a mode, no profile, no app, and a blank name.
  - `PanelModeList.rows(modes:slots:)` (`AppProfiles.swift:364`, `AppProfiles.cs:377`) lists the modes that are on, in
    slot order. Modes without a slot come next, in the order they were made. It returns at most `CustomModes.limit`.
    → `panelModes`: 5 cases.
  - Tests: `AppProfileTests.frontModeFollowsSharedCases` / `panelModesFollowSharedCases` (Swift), and
    `FrontModeFollowsSharedCases` / `PanelModesFollowSharedCases` (C#).
- **macOS** (`MenuPopover.swift`):
  - `yourModesTile` (`:146`) shows today's tile ("Your modes · n", which lands on Keys & modes) when no mode is on.
    Otherwise it shows `YourModesList` (`:583`), on the module fill, with these rows:
    - "Your modes · n", which lands where the old tile did;
    - the front line (`frontLine`, `:184`), "In Mail: Email reply", on up to 2 lines and probed. It appears only when
      `frontMode` returns a line;
    - one row per mode: `CustomModes.badge(name)` and its `KeyCaps` (or "Not set"). A click lands on
      `SettingsAnchor(.keys, HomeMode.sectionTitle, mode.name)`, the anchor Home's mode tiles use.
  - The app in front comes from `PanelFrontApp` (`:546`): the last activated app that isn't OpenTypeless. Under
    `UISnapshots.active` it's `com.apple.mail` (the sample Mail profile, which runs Email reply when seeded).
    `UISnapshots.swift` is unchanged.
- **Windows** (`PopoverWindow.cs`):
  - The same structure: `Modes()` → `YourModesList` (`:659`).
  - `FrontLine()` (`:290`) reads the executable of `_windowBefore`, taken once in `Open` (`:174`). Under
    `UISnapshots.Active` it uses `olk.exe` (the sample Outlook profile).
  - `RenderKey` now includes the modes, their keys and the front line (`:268`).
- One new string, `In {0}: {1}` (zh 在「{0}」里：{1}), in all 7 languages.
- The tiles above keep their order. The panel only grows by the rows shown, at most 6.

## Checks run (Linux)

- `python3 i18n/check.py` twice. The first run regenerated `TranslationsJSON.swift` (committed). The second:
  1121 strings, 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: 32 tests OK.
- `scripts/ci` unittests: 161 tests OK (309 s).
- `dotnet test windows/tests/TypelessCore.Tests`: 790 passed, 9 skipped, 0 failed.
- Windows `-t:Compile` type-check: 0 errors, 4 warnings, all in files this batch doesn't touch.
- Workflow YAML: every file parses, and actionlint is clean.

## Not done / risks

- The Swift isn't compiled here. Points to check on CI's first build:
  - `PanelFrontApp`'s notification closure follows `SessionController`'s pattern (`MainActor.assumeIsolated`);
  - `@ViewBuilder` on `yourModesTile`, which has `let`s and an `if`/`else`.
- No picture was taken here. `popover-*.png` in the seeded scenarios (macOS dark and en-light-used, Windows with a
  key) now show 3 rows and the "In Mail / In Outlook: Email reply" line. The first-run scenarios show today's tile.
  Watch `squeezed.txt`, `clipped.txt` and `trimmed.txt` for `popover-*`. The front line wraps to 2 lines at most, and
  the badge names are already cut with "…" by `CustomModes.badge`, not by layout.
- macOS takes the app in front from the last activation. With the settings window in front, the line names the app
  used before it, which is where Paste last dictation goes too.
