# WO-04 report: the capsule's defects, VoiceOver/Narrator announcements and Reduce Motion (owner's scope)

*Worker, 2026-12-04. Branch `worktree-agent-ad3187ebfea64a694`, merged with `claude/sleepy-hawking-y2phfy` at
d448479 (which includes PR #79, `DWMWCP_DONOTROUND`, kept intact).*

## Scope change: please review against the owner's decision

Halfway through, the owner (through the coordinator) decided **the capsule keeps its current look on both
platforms**: shape, size, material (macOS Liquid Glass tinted with the accent; the Windows capsule as it was), button
layout, waveform, glow and colours. Only four things stay in scope:

- (a) real defects: the blank ✕ in the light macOS HUD, and the WO-03 binding-note rows in `HudWindow.cs`;
- (b) VoiceOver/Narrator announcements of the capsule's states and messages;
- (c) Reduce Motion (glow, ripple, dots);
- (d) anything that makes the snapshots show the capsule truthfully without changing its look.

I had already built the full "dark object" redesign (commits 86d8e83, 7c93fa5, d992b92). Commit 5773a82 backs it
out completely: the HUD files, the glow tokens in both `DesignSystem`s and `DESIGN.md` are byte-identical to the base
again. The work below is on top of that. The net diff against the base touches only `HUD.swift`, `HudWindow.cs`,
`HudGlow.cs` and two `DESIGN.md` bullets.

### Changes from the original work order dropped because of the scope change

| Original spec item | Status |
|---|---|
| macOS 1: remove the glass, solid `HUDColors.fill` capsule and preview pill with hairline and shadow, `.environment(\.colorScheme, .dark)` | Dropped: the Liquid Glass capsule stays. |
| macOS 2: ✕ as `HUDColors.control` circle + `HUDColors.text` glyph | Replaced by the defect fix below (same look as intended today: black disc / white ✕ in light, the reverse in dark). |
| macOS 3: crimson ↑ circle, crimson ring, white/`HUDColors.text` glyphs | Dropped: ↑/■ keep the accent tint and ring. |
| macOS 4: amber waveform, `HUDColors.text` dots | Dropped. |
| macOS 5: `ModeBadge` in HUD colours | Dropped. |
| macOS 6: white notice text, the glyph colour table, preview text colour | Dropped. |
| macOS 7: amber → ember → crimson glow, `hud.glow.*` tokens | Colours dropped (glow stays cyan/teal/yellow-green, no new tokens). The Reduce Motion part is kept. |
| macOS 8: `Motion.emphasized` for the capsule's appearance | Dropped: it keeps its `.spring(duration: 0.32, bounce: 0.18)`; only "no animation with Reduce Motion" is kept. |
| macOS 11 / Windows 9: mark the files `design-tokens: strict` | Dropped: the Windows HUD's 13/11 px text would have to become 14/12 px roles (a visible change), and the macOS file alone would be inconsistent. |
| Windows 1: `RequestedTheme = Dark`, opaque HUD fill, no Mica, `CornerRadius` | Dropped: Mica and the theme-following capsule stay. |
| Windows 2–5: ✕ / ↑ / ■ / bars / dots / badge / label / notice / preview in `HudColors` | Dropped (see the binding-note analysis below for why nothing needs recolouring). |
| Windows 6: glow stops from tokens | Colours dropped; the Reduce Motion part is kept. |
| `DESIGN.md`: rewrite of the HUD and Working bullets' look | Dropped; the bullets keep their look descriptions and gain the announcements and Reduce Motion. |
| Acceptance 1–5 (dark capsule, amber bars, crimson ↑, light = dark) and the grep for no `glassEffect` / `Color.accentColor` / `Tint.Accent` | Not applicable any more: the glass and the accent are kept on purpose. |

## What changed, file by file

### `macos/Sources/OpenTypeless/HUD.swift`
- **The blank ✕ (defect).** `CancelButton` drew `xmark` in `Color(nsColor: .textBackgroundColor)` on a
  `Circle().fill(Color.primary)`. The two resolve through different paths: `Color.primary` is the glass's adaptive
  primary, `textBackgroundColor` an AppKit appearance colour. In the light off-screen snapshot both came out white
  (a blank disc), and in the live light capture the disc was light grey under a white glyph. Now the circle is
  `Brand.ink` and the glyph `Brand.onInk`, the WO-03 token pair made for exactly this. Both are dynamic colours that
  resolve in the same appearance, so the glyph always contrasts with its disc. It looks as the design meant: a near-black
  disc (`#2C2C30`) with a white ✕ in light, a near-white disc (`#E6E6EA`) with a near-black ✕ (`#141416`) in dark. The
  glyph size is `Font.icon(IconSize.small, weight: .bold)`, the same 11 pt.
- **Announcements.**
  - `HUDModel.Phase.announcement`: recording → "Recording", working → "Processing", copied → "Copied to clipboard",
    savedToScratchpad → "Copied, and saved to Scratchpad", others → their `message`, hidden → nil. All existing strings.
  - `HUDController.announce(_:)`, called in `show` right after the phase is set. It posts
    `NSAccessibility.post(element: NSApplication.shared, notification: .announcementRequested,
    userInfo: [.announcement: text, .priority: NSAccessibilityPriorityLevel.high.rawValue])` once per newly shown
    phase. `finishWorking` re-showing `.working` says nothing, and the last-announced phase is cleared when the capsule
    hides, so the same notice later is announced again. (`NSApplication.shared` is the spec's `NSApp`, without boxing
    an Optional into `Any`.)
  - The capsule is `.accessibilityElement(children: .contain)` with the label "OpenTypeless"; the buttons keep theirs.
- **Reduce Motion** (`Motion.reduced`, from WO-03):
  - glow: `RecordingGlow.start()` returns at once;
  - the capsule's phase change: `withAnimation(nil)` instead of the spring;
  - the preview's fade: no animation;
  - ripple: the waveform's 0.1 s ease is off, so the bars change without easing;
  - dots: `WaveDots` keep still on the line, and the same wave runs through their opacity (0.3 → 1) instead, so
    "working" still reads as alive.

### `windows/src/OpenTypeless/UI/HudWindow.cs`
- **Announcements.**
  - `HudController.Announcement(HudPhase)`, next to `Message`, with the macOS texts.
  - `HudController.Announce()`, called at the end of `Show` and in `Reveal`. It follows the macOS rule, with
    `_announced` cleared when the capsule hides (including the "next waiting notice" path). It announces only once the
    window is shown, so a recording that waits up to 150 ms for UI Automation to find the caret is announced as it
    appears. `FinishWorking` doesn't go through `Show`, so it never re-announces.
  - `HudWindow.Announce(string)`: `FrameworkElementAutomationPeer.FromElement(_frame) ?? CreatePeerForElement(_frame)
    ?? CreatePeerForElement(_preview)`, then `RaiseNotificationEvent(AutomationNotificationKind.Other,
    AutomationNotificationProcessing.ImportantMostRecent, text, "OpenTypeless.HUD")`, inside a `try` that logs and moves
    on.
  - `AutomationProperties.SetName(_frame, "OpenTypeless")`, which also makes sure the frame gets an automation peer.
- **Animation effects off** (`Motion.Reduced`, read once per render into `_reduced`, not per level: `UISettings` is a
  WinRT object):
  - the level bars take new levels unanimated;
  - the working dots keep still and their opacity carries the wave (a compositor `Opacity` keyframe animation in place of
    `Translation.Y`, the same 1.15 s period and phase lag), as on macOS.
- PR #79's `DWMWCP_DONOTROUND` lines are untouched.

### `windows/src/OpenTypeless/UI/HudGlow.cs`
- `Bloom` returns at once with `Motion.Reduced`, so there is no glow. Colours and timing are unchanged.

### `docs/DESIGN.md`
- **HUD** bullet: a sentence on the announcements and their rule, and on Reduce Motion / animation effects.
- **Working** bullet: the dots under Reduce Motion.

## The WO-03 binding-note rows in `HudWindow.cs` (defect a)

The note's concern is **white on a near-white accent fill** in dark mode. I checked each of the rows (now at the
same code, a few lines lower) in code and in the phase-A CI snapshots (`snapshots-windows-x64/en-dark/`):

| Row | What it draws in dark mode | Measured / derived | Verdict |
|---|---|---|---|
| ↑ circle: `Palette.Brush(Tint.Accent, 0.3)` + `Ui.Primary` arrow | ink at **30 %** over the dark capsule, a white arrow | circle `(91,91,92)`, arrow `(249,249,249)`: about 6.8 : 1 | No near-white fill; readable. Unchanged. |
| ■ circle: the same fill, `Ui.Primary` square, ring `Palette.Of(Tint.Accent)` | the same 30 % tint, a white square, an ink (near-white) ring | `hud-working.png`: ring and square both read on the circle | Readable. Unchanged. |
| learned / answer glyphs: `AccentTextFillColorPrimaryBrush` | `#F4F4F6` glyph on the dark capsule (no accent fill) | `hud-learned.png` dark: legible | Readable. Unchanged. |
| `ModeBadge`: `Tint.Accent` at **18 %** + `AccentTextFillColorPrimaryBrush` text | a dark grey pill (≈ `#43`) with near-white text | about 9 : 1 | Readable. Unchanged. |
| ✕: `Ui.Primary` circle + `TextOnAccentFillColorPrimaryBrush` glyph | white circle, `#141416` glyph (App.xaml's on-ink) | `(255,255,255)` circle, dark glyph | Already the on-ink pairing. Unchanged. |

No HUD element puts white on a full-strength accent fill: the accent only appears as 30 % and 18 % tints, a ring
stroke and glyph colours, which stay dark grey or near-white on the dark capsule. The WO-03 final review's W8 records
the same ("the ring and the stop and cancel circles read on the 420×110 gradient in both themes"). Under the owner's
"keep the old fill" rule, nothing here needed recolouring. The theme-switch note doesn't bite either: these brushes are
fetched on every render, and `OnThemeChanged` re-renders.

## Snapshots (d)

- **macOS off-screen** can't draw Liquid Glass, so the off-screen HUD PNGs still show no capsule surface. I tried a
  snapshot-only stand-in for the glass and dropped it: the glass's adaptive text colour (black text in the dark
  off-screen preview) would have been drawn over a dark stand-in and become *less* truthful. The ✕ fix does make the
  off-screen ✕ true.
- **The live capture** (arm64 `en-*-live`) is the truthful macOS view. WO-01's follow-up 2 (the live HUD captured over
  nothing) belongs to `UISnapshots.swift`, which this order may not touch.
- **Windows** snapshots were already truthful (WO-01). They are unchanged.

## Test results (Linux, on the final commit)

- `dotnet test windows/tests/TypelessCore.Tests --nologo`: **535 passed, 6 skipped, 0 failed.**
- `python3 i18n/check.py`: **670 strings, 0 problems** (no new strings).
- `cd scripts/ci && python3 -m unittest discover -p 'test_*.py'`: **53 tests OK.**
- `python3 scripts/ci/test_design_tokens.py`: **13 tests OK** (no token added or changed).
- Prompts and TypelessCore: unchanged.
- **Windows type-check.** Every `.cs` file in `windows/src/OpenTypeless` compiled against the real Windows App SDK 1.8
  reference assemblies in a scratch project (`EnableWindowsTargeting`, XAML-generated members stubbed, as WO-03 did):
  **0 C# errors.** The only warning is the pre-existing CS8602 in `SessionController.cs`. This confirms
  `FrameworkElementAutomationPeer`, `AutomationNotificationKind` and `AutomationNotificationProcessing`.
- **Swift** isn't compiled here. I checked by hand:
  - `NSAccessibility.post(element:notification:userInfo:)`, `.announcementRequested`, the `.announcement` / `.priority`
    user-info keys, `NSAccessibilityPriorityLevel.high.rawValue`;
  - `withAnimation(Animation?)` (written `Animation.spring(…)`, so the ternary with `nil` has a concrete type);
  - `let` in a `@ViewBuilder` body, and `Self.amplitude` from the instance context;
  - `Brand.ink` / `Brand.onInk` / `Font.icon` / `IconSize` from WO-03.

  `HUDController` is `@MainActor`, and the package builds in Swift 5 language mode.

## What the Judge should look at

| PNG (CI) | Must show |
|---|---|
| `mac/en-light/hud-recording.png`, `hud-preview.png` (x64 and arm64) | The ✕ is a **dark disc with a white ✕**, not a blank white disc. Everything else is as in phase A. |
| `mac/en-dark/hud-recording.png` | A light disc with a dark ✕, as before. |
| `mac/en-*-live/hud-recording.png` (arm64) | The ✕ is a solid ink disc with a contrasting glyph. It was a light-grey disc under a white glyph in light, and dark-grey under darker in dark. |
| `mac/*/hud-*.png`, `win/*/hud-*.png` otherwise | **Unchanged** from phase A (`scratchpad/phaseA/`). Any other difference would be a regression against the owner's decision. |

Announcements and Reduce Motion can't be seen in PNGs. They need a manual check: VoiceOver on, then dictate; Narrator
on, then dictate; Reduce Motion / Animation effects off.

## Risks

1. **Swift compile** is the main one, as for every phase-B order. The calls are ordinary.
2. **Narrator peer.** A `Grid` gets an automation peer because it has `AutomationProperties.Name`; the code falls back
   to the preview `TextBlock`'s peer. If neither exists, nothing is announced and nothing breaks. Worth one manual
   Narrator check.
3. **The ✕'s colour source changed** (`Color.primary` / `textBackgroundColor` → `Brand.ink` / `onInk`). Inside the
   glass the system no longer adapts it. That was the bug. The intended look is unchanged.
4. **"Recording" and "Processing"** are also used by the menu-bar panel (WO-06). The HUD now uses them too, so they
   must stay in `strings.json`.

## Expected score effect

- **F2 Accessibility: +1.0.** Every capsule state is announced on both platforms, and Reduce Motion / animation
  effects are honoured in the most-seen motion: glow, spring, ripple and dots.
- **E4 HUD: about +0.5.** The blank ✕ is fixed. The look is otherwise unchanged by the owner's choice, so the
  redesign's 4.0 → 7.0 doesn't apply.
- **E1:** no change.
