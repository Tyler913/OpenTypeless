# WO-01 review: make the UI snapshots tell the truth

*Judge, 2026-12-02. I reviewed commit `96e7216` against `work-orders/WO-01-truthful-snapshots.md` and
`reports/WO-01-report.md`, and read the whole diff (10 files, +772/−81). CI for this commit is green on macOS arm64 and
x64 and on Windows x64 and ARM64. I opened the PNGs from all four snapshot artifacts and diffed every en-light and en-dark
image pixel by pixel against the baseline (`scratchpad/baseline/{mac,win}`). `python3 -m unittest discover -s scripts/ci`
gives 53 tests, OK, on the current head, WO-03's tests included.*

## Verdict: ACCEPT

Every acceptance criterion is met, and I checked each one in the PNGs, not only in the code. I found no defect that needs
a revision. I record three follow-ups for round 2 (below); none of them blocks this order or phase B.

## Acceptance criteria, against the evidence

| # | Criterion | Result | Evidence |
|---|---|---|---|
| 1 | The unit tests pass on Linux | ✔ | 40 tests at the commit (33 before), 53 on the head with WO-03. |
| 2 | CI is green on all four jobs | ✔ | Per the coordinator. `summary.md` (arm64): all 132 off-screen images are valid, and all 46 live images are captured. |
| 3a | `mac/*/scratchpad-*.png`: three notes beside the newest note's editor, no gradient | ✔ | `en-dark`, `zh-light` (x64) and `en-dark-live` all show it: "Send the weekly update…" selected, then "Call Sam back…" and "Launch review on Thursday", with the editor showing the first. 99 % of pixels changed from the baseline gradient. |
| 3b | `win/*/hud-recording.png` and `hud-working.png` are 420 × 110, a capsule backdrop centred on the gradient, `hud-top` anchored to the top, `hud-error` rounded | ✔ | Every Windows HUD is now 420 × 110 (was 144 × 26 to 359 × 35). `en-dark/hud-recording`: a dark capsule with ✕, the waveform and ↑, its bottom 24 px above the canvas edge. `hud-top`: the capsule and its preview hang 24 px from the top. `en-light/hud-error`: the two-line notice in a light rounded rectangle. The temporary background made `RenderTargetBitmap` draw the whole capsule, so the risk the Worker named didn't happen. |
| 3c | `*/en-dark` Home and popover show no setup warning and no "Setup needed" pill; `*/en-light` still show them | ✔ | mac and win `en-dark` Home and popover: no warning, no pill (the baseline had "Setup needed" in the sidebar and popover). `en-light` popover still shows "Setup needed" and "No API key for OpenRouter · Fix". The Windows `en-light` pages are pixel-identical to the baseline. |
| 3d | `*/en-dark/settings-en-history.png`: the first record's raw transcript differs from its text | ✔ | The seed writes `rawText` = the Thursday/Friday raw text, and the test checks it. The PNGs show the record with its "Raw transcript" disclosure, which is closed in both the mac and win snapshots, so the raw text itself isn't drawn. WO-08's Changes view will show the difference, and its acceptance already asks for that. |
| 3e | arm64 has `en-light-live/` and `en-dark-live/` with 23 PNGs, or `summary.md` says why not | ✔ | Both are captured, 23 PNGs each, including `popover-live.png` hanging from the status item. |
| 3f | `contact-*.png` at the artifact root | ✔ | 6 in each x64 and Windows artifact, 8 in arm64. Inventory order, names under the tiles, on grey. They made this review much faster. |
| 4 | Only owned files are touched | ✔ with a ruling | Two one-line guards outside the owned files (below). |

**Spec 1b, the active-window look.** I tested it, as the spec asked.
- `.environment(\.controlActiveState, .key)` **does** change the off-screen renders:
  - sidebar labels are now drawn in the primary colour, not dimmed (the diff box covers exactly the sidebar on every
    settings page);
  - `.borderedProminent` buttons turn from grey to the accent colour (the onboarding "Continue": compared in a crop).
- `NSSwitch` still draws grey. It is AppKit and follows the window's real key state.
- The spec's condition for removing the modifier ("it changes nothing") isn't met, so it stays. I'll read grey switches
  in off-screen macOS PNGs as an artifact of off-screen rendering, not a design fault.

**The code.**
- `CaptureHud`'s compositing is correct:
  - an anti-aliased coverage from a signed distance;
  - premultiplied "over", masked like the window region;
  - the gradient stops and the 24 DIP anchor are as specified;
  - a root with its own background keeps it, so WO-04's opaque frame will win.
- `SavePng` is a pure extraction.
- `run_snapshots.py`:
  - `scenario_env` removes any `OPENROUTER_API_KEY` the caller had, so a developer's key can't leak into the light
    scenarios or be sent;
  - live failures go to a separate list and never change the exit code, and a normal hang still stops the whole run;
  - writing a contact sheet can never fail the run.
- `checkPopover` now throws when there is no window, and closes the popover on every path through `defer`. That is a
  correct tightening.
- The off-screen inventory and its failure rules are unchanged (22 per scenario).

## Ruling: the two guards outside the owned files

**Accepted.**
- My spec (3a) said the placeholder key must never be sent and asked for exactly this: a stub "behind
  `UISnapshots.active` / `UISnapshots.Active`".
- Such a stub can only live where the request is made: `ModelsPage.loadModels` / `LoadModels`.
- The Worker showed that this request carries the key as `Authorization: Bearer` and runs when the Models page appears,
  so without the guard every dark scenario would send `sk-or-v1-snapshot-placeholder` to openrouter.ai.
- Its list of the other network paths that send no key matches what I know of the code.
- Each guard is one line, does nothing outside snapshot mode, and changes no picture: the browse menu is never opened.
  The same pattern is already in `AppsPage` and `HUD.swift`.
- No other work order owns either file, and WO-03 merged on top without a conflict.

## Follow-ups for round 2 (none blocks anything)

1. **The live windows are not active, but the docs say they are.** In `en-*-live` the traffic lights are grey, the
   sidebar labels are dimmed and the switches are grey, because the runner's app is never frontmost.
   - Two places claim otherwise: `DEVELOPMENT.md` ("real Liquid Glass and active windows") and the summary heading text
     in `run_snapshots.py` ("Liquid Glass, active windows").
   - Either activate the app and make each window key before capturing (`NSApp.activate`, `makeKeyAndOrderFront`), or
     drop "active windows" from both texts.
   - In a work order titled "truthful snapshots" that wording matters. It is still too small for a revision.
2. **The live HUD is captured over nothing.** The window-server capture of the HUD is the capsule over white, so glass
   legibility against busy content can't be judged.
   - Put a borderless window with the same orange, pink and blue gradient behind the HUD before capturing it, or
     capture a screen region rather than the window alone.
3. **The off-screen macOS HUD still has no capsule.**
   - `mac/*/hud-*.png` is unchanged from the baseline: ✕ is a blank white disc and there is no backdrop, because glass
     isn't drawn off screen.
   - This was out of WO-01's scope (`HUD.swift` was excluded). WO-04's solid capsule makes it true by construction, and
     WO-04's acceptance checks it.

## Are the snapshots good enough to judge phase B?

**Yes, with known limits**, and I will review WO-04 to WO-08 against them:

- **Windows:** faithful for every surface. Mica is now drawn as the window colour, which is what it looks like on most
  wallpapers. The HUD is finally comparable to macOS, on the same 420 × 110 canvas.
- **macOS, off screen:** good for layout, type, spacing, colour, hierarchy, copy and set-up state, in 3 languages and
  2 themes. There are three things I can't judge from them:
  - glass surfaces;
  - `NSSwitch` tint;
  - the window's key state.

  The off-screen renders become true for the two things phase B changes most: WO-03's solid keycaps and WO-04's solid
  capsule.
- **macOS, live (arm64, en only):** the real Liquid Glass: the floating sidebar, the popover from the status item, and
  the glass HUD. Windows are inactive and the HUD has no backdrop (follow-ups 1 and 2). I'll use the live captures to
  check glass and placement, and the off-screen ones for everything else.

## Re-score

| Dimension | Before | After | Why |
|---|---:|---:|---|
| I2 Test coverage | 7.0 | 7.0 | It is an enabler. The scorecard plans 7.5 from WO-01, WO-02 and WO-08 together. I'll award the step when WO-08 lands with its shared diff fixture. WO-01's share is 7 new snapshot-pipeline tests and the live inventory. |
| E1–E7 | — | — | They are now judgeable, which was the purpose. The scores move only with the phase-B work. |

The overall stays at **5.8**. I've added a row to the scorecard's score history.
