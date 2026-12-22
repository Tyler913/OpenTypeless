# Batch A report: WO-116, WO-117, WO-118

*Branch `claude/r20-a`, from `e45f0a07` (judge 17a). Four commits, one per order and one for WO-118's self-test.
**Revert the last commit before merging** (see WO-118). No version bump, no PR.*

| Commit | Order |
|---|---|
| `711c3200` | WO-116: `sharedReuseCases` counts parts, not requests |
| `a4569a73` | WO-117: the macOS performance budgets get their own test target |
| `13c7bb18` | WO-118: macOS checks a probed text against the picture's sides again |
| `980419cb` | WO-118 self-test: a 900-wide line in the onboarding window. **Revert this commit before merging** |

Untouched, as the rules require. This prints nothing:

```
$ git diff --stat origin/main -- macos/Sources/TypelessCore/Prompts.swift windows/src/TypelessCore/Prompts.cs \
    macos/Sources/OpenTypeless/AudioRecorder.swift windows/src/OpenTypeless/Audio/AudioRecorder.cs
```

No string was added, so `i18n/strings.json` is untouched.

## Checks run here (Linux)

| Check | Result |
|---|---|
| `python3 i18n/check.py` | ok |
| `python3 scripts/ci/test_design_tokens.py` | OK |
| `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')` | 137 tests, OK (one new) |
| `dotnet test windows/tests/TypelessCore.Tests --nologo` | 761 tests: 752 passed, 9 skipped (the perf budgets), 0 failed |
| `dotnet build windows/src/OpenTypeless/OpenTypeless.csproj -t:Compile …` | 0 errors, 4 warnings |

Swift can't be built here. I checked `Package.swift` and every Swift change by reading them. The macOS numbers below
(the build time, the 50 runs on macOS, `clipped.txt`) have to come from the CI run on this push.

## WO-116: `sharedReuseCases` is deterministic

**The cause.** The test counted every request the fake server received and took that as the number of parts sent
early. Two kinds of request carry a part that was already sent:
- a hedge to the backup route;
- a retry from `PartRequest.send`.

On macOS there was one more source. Each case creates new sessions, but `EarlyPolishServer`'s record is static. A
request that the previous case's hedge had cancelled could still be started by URLSession after `reset()`. The next case
then counted it. `MockOpenRouter` already guards against this, and `EarlyPolishServer` didn't.

**The fix.** Only the two test files changed, and none of the app's code (`EarlyPolish`, `HedgedPolish` and
`SegmentedPolish` are untouched):
- **Requests are recorded with their route.** `EarlyPolishServer` (Swift) and `FakeProvider` (C#) record each request
  as (transcript, host).
- **The test counts parts.** "Sent early" is the **set** of transcripts received on the primary host. The test checks
  that this set equals `early.started` (new), and that it equals `result.earlyParts` plus the answers thrown away.
- **The test waits until the server is quiet.** Before the snapshot, it waits until every part started early has an
  answer. Then it waits until the server is quiet: nothing in flight (`received == answered + cancelled`) and nothing
  new, for two polls running. It waits for quiet again at the end of each case, before the next case resets the
  server. This is the WO's second option. I didn't add a hedge-delay seam, so no app code was needed.
- **Late requests are ignored (macOS).** `EarlyPolishServer.startLoading` ignores a request whose task isn't
  `.running`, as `MockOpenRouter` does.
- **`waitFor` fails on a timeout.** It throws, naming what it was waiting for, instead of returning and letting a
  misleading count fail. On Windows, `WaitFor` uses `Assert.Fail`.
- **A slower provider can be forced.** `OPENTYPELESS_EARLY_POLISH_LATENCY=0.7` sets that latency for
  `sharedReuseCases` only. Every request is then slower than the 0.55 s hedge delay, so the "backup" case hedges at
  release.
- **The golden checks are unchanged:** `fresh.text == result.text`, and every early answer is either used or billed.

**Runs**

| Platform | Default latency | 0.7 s forced |
|---|---|---|
| Windows: `dotnet test --filter EarlyPolish`, 50 runs each (10 tests a run) | 50 of 50 passed | 50 of 50 passed |
| macOS: `swift test --filter EarlyPolishTests`, 50 runs each | not run here (no Swift) | not run here (no Swift) |

To run the macOS acceptance on a Mac:

```
cd macos
for i in {1..50}; do swift test --filter EarlyPolishTests || break; done
for i in {1..50}; do OPENTYPELESS_EARLY_POLISH_LATENCY=0.7 swift test --filter EarlyPolishTests || break; done
```

## WO-117: the macOS performance build

**What changed**
- **A test target of its own.** `PerformanceTests.swift` moved (with `git mv`) to `Tests/TypelessCorePerfTests/`, a new
  test target that depends on `TypelessCore` only. It needed two helpers from other test files, and both are copied
  into it:
  - the fake speech server (`MockOpenRouter`), minimal: `handler` and `session()`;
  - the three `XCTAssert…` shims it uses.
  
  `SeededHistory` and `Performance` moved with the file.
- **`Package.swift`.** `TypelessCoreTests` gets `swiftSettings + [.unsafeFlags(["-Onone"], .when(configuration:
  .release))]`. `TypelessCore` and `TypelessCorePerfTests` keep the default release settings (`-O`, whole-module).
- **`perf.sh`** builds first, then runs:
  - **The build:** `swift build -c release --build-tests -Xswiftc -enable-testing`, timed, and logged on its own line
    (`release build: N s`). The time is also printed above the summary table. A `::warning` appears if it's over
    150 s.
  - **Why `-enable-testing`:** `swift build` doesn't make TypelessCore testable in release the way `swift test` does,
    and the perf file needs `@testable import`.
  - **Why the whole build, not `--target`:** I didn't use `swift build --target TypelessCorePerfTests`. SwiftPM links
    every test target into one test bundle, and `--skip-build` needs that bundle. So all test targets are built, and
    `-Onone` keeps the big one cheap. This is the WO's fallback.
  - **The run:** `swift test -c release --skip-build --filter PerformanceTests`. I kept the filter that has always
    found the suite. `PerformanceTests` now exists only in the perf target.
  - **No silent pass:** the step now **fails if no budget was measured** (an empty report). Before, a filter that
  matched nothing would pass with an empty table.
- **`test.sh`** is still `swift test`. That runs both targets, and the perf suite skips without `OPENTYPELESS_PERF`, as
  before. Only its comment changed.
- **`macos.yml`.** The Performance step's timeout is back to **6 minutes**, and its comment gives the old times and the
  new target.
- **No `actions/cache`.** I didn't add one. It's optional, and the build time should be measured first.

**Test counts (static, counting `@Test` declarations)**

| | Before | After |
|---|---|---|
| `TypelessCoreTests` | 690 | 682 |
| `TypelessCorePerfTests` | n/a | 8 |
| **Total** | **690** | **690** |

None is lost. Every budget keeps its check name, so the summary table has the same rows as in 3.17.0.

**Not run before, and still not run.** `CleanupDiffTests.comparingLongDictations` has four "What clean-up changed: …"
budgets and is gated on `Performance.isEnabled`. CI has never run it: `perf.sh`'s filter `PerformanceTests` doesn't
match `CleanupDiffTests`, and `test.sh` doesn't set `OPENTYPELESS_PERF`. Windows has the same gap: `perf.ps1` filters
`FullyQualifiedName~PerformanceTests`, and the test is in `CleanupDiffTests.cs`. I kept it where it was. To do that,
`CleanupDiffTests.swift` (not on the WO's list) now holds a small copy of `Performance` (`isEnabled`, `measure`,
`check`, `time`), so it still compiles and is skipped exactly as before. Moving it into the perf target would add four
rows to the summary, and its budgets have never been measured in CI. That's a separate decision for the judge.

**Acceptance still open (CI):**
- the build under 150 s and the step under 4 minutes on arm64;
- no budget over.

**If the build isn't under 150 s.** One possible cause: SwiftPM might put the target's `-Onone` before its own `-O`, so
the big target is still optimised. The log line will show it. A further step is
`-no-whole-module-optimization` beside `-Onone`, which lets the unoptimised target type-check in parallel.

**Also stale.** `windows/tests/TypelessCore.Tests/PerformanceTests.cs:14` still names the old macOS path in a comment.
That file isn't batch A's, so I left it.

## WO-118: macOS sees a line wider than its window again

**`FitProbe.swift`**
- **Each probe records whether it's shown**, in `FitProbe.shown`:
  - `onAppear` sets it, and `onDisappear` clears it.
  - So does a new environment marker: `.fitProbeHidden(true)` on an ancestor (a page or step kept laid out at
    opacity 0) marks it not shown. The marker is a no-op outside a snapshot run.
  - It's kept across `reset()`, because a hosting view moved to another window doesn't appear again. It's forgotten
    with the view.
- **The side check uses a probe's frame only when the probe is shown.**
- **The frame must be in the picture** (`FitProbe.crossesSide`):
  - wholly outside is not a clip;
  - reaching past an edge by more than `clipSlack` is.
  - The check is horizontal only, as before.
- **The one-line check is unchanged.**

**`check_snapshots.py`** has the same rule, in `crosses_side`, `side_frame` and `wholly_outside`. `unexpected_cuts`
drops a `clipped.txt` "out of 0…W: a…b" line whose frame is wholly outside the picture. This applies to either app's
lines, and accepts Windows' U+2212 minus. `test_checks.py` has a new case,
`test_a_frame_wholly_outside_the_picture_is_not_a_clip_one_crossing_the_edge_is`, covering the rule, the parsing and
the gate.

**`UISnapshots.swift` isn't changed** (batch C owns it). Two follow-ups would need it, after C merges:
- `audit` gets only the picture's width, so the "intersects the content rect" test is horizontal. A `height:` passed
  from `writeBitmap` would add the vertical half.
- Pages that crossfade out (`SettingsWindow`'s `.transition(.opacity)`) could be marked `.fitProbeHidden`. No page uses
  the marker yet, because those files belong to B and C. Until then, a removed page counts as hidden only through its
  `onDisappear`.

**The deliberate test** (commit `980419cb`; **revert it before merging**):
- **What it adds:** with `OPENTYPELESS_FITPROBE_SELFTEST=1`, the last onboarding step's English "More:" gets an overlay
  in the 640-wide onboarding window. The overlay is a `Text` 900 wide with `.fixedSize()`, carrying its own probe.
- **CI:** the commit sets the variable on the macOS snapshot step. A `trim-allow.txt` line lets the result through, so
  the run stays green.
- **The line `clipped.txt` should list** in every English scenario, where X is the left edge of "More:":
  ```
  onboarding-en-4.png	WO-118 self-test: a 900-wide line in a 640-wide window	out of 0…640: X…X+900
  ```
- **If it's missing,** the probe isn't seen as on screen (for example, `onAppear` doesn't fire off screen), and the
  side check sees nothing.
- **To remove it:** `git revert 980419cb`. That takes out the overlay, the env line in `macos.yml` and the
  `trim-allow.txt` line together.

**Acceptance still open (CI on this push):**
- the self-test line is listed;
- `search-de` and `onboarding-en-1` have no side lines;
- every other macOS `clipped.txt` is empty.

If the run finds a real cut in a page that B or C owns, it gets a `trim-allow.txt` line with the picture, the text and
"WO-1xx removes it", and that page isn't changed. Nothing is allowed yet, because the run hasn't happened.

## Risks
- **WO-117:** `-Onone` might not win over SwiftPM's `-O` (see above). Also, `swift test --skip-build` after
  `swift build -Xswiftc -enable-testing` is a new path. If it fails to find the bundle, the step fails loudly; it
  doesn't skip.
- **WO-118:** the false-positive fix depends on SwiftUI calling `onDisappear` for a page removed mid-transition in an
  off-screen window. If `search-de` comes back, mark the crossfading page with `.fitProbeHidden` (C's
  `SettingsWindow`/`UISnapshots` change), or pass the picture's height.
- **WO-118:** turning the side check on can surface real cuts in B's or C's pages. Each would need a `trim-allow.txt`
  line before the gate passes.
- **WO-116:** the macOS 50-run counts aren't measured here.
