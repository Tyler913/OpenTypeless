# WO-06 report: the menu-bar panel (macOS) and the tray flyout (Windows)

*Worker, 2026-12-04. Branch `worktree-agent-a365df3b7b9f61907`, based on `claude/sleepy-hawking-y2phfy` at 2e563ae
(WO-02, WO-03 and WO-05 accepted or merged, plus PR #79).*

## Summary

Both panels now say each thing once, show the app's own mark as their status, and use the WO-03 tokens:
- **Header:** the tile, "OpenTypeless" in `headline`, and a pill **only** while recording (`Brand.voice`) or processing
  (`Brand.caret`). There is no "Setup needed" pill on either platform any more; the banner below is the one place that
  says it. This also answers the Judge's WO-03 follow-up about the Windows header pill. The sidebar replaced its pill
  with a dot on the page to fix; in the panel, that one mark is the banner with **Fix**, so a dot in the header would
  be a second warning element (criterion 1).
- **Status module:** the blue gradient circle with a white mic is gone. Instead there is a 34 pt / px neutral circle
  (`Color.primary.opacity(0.07)` / `ControlFillColorSecondaryBrush`) holding `VoiceBars(size: 22)`:
  - **idle:** ink bars and caret;
  - **recording:** `voiceFill` bars, breathing between 100 % and 55 %;
  - **processing:** ink bars with a crimson (`caret`) caret, plus a 2 pt / px crimson arc over 30 % of the circle, turning
    once every 1.2 s.

  With Reduce Motion (macOS) or animations off (Windows), nothing moves and the arc stands still at 30 %. This fixes
  the binding-note rows `MenuPopover.swift` (idle circle) and `PopoverWindow.cs` (idle circle): there's no white on the
  accent any more, and no accent at all in either file.
- **Warnings:** unchanged in content (Fix, Retry, Restart / Download). On macOS the setup banner passes
  `Brand.warning`, and `Banner` draws the triangle multicolour. On Windows it's a `NoticeBar` with Warning severity.
- **Recent:** the copy glyph shows only under the pointer (and with keyboard focus on Windows) or as the check after a
  copy. Text uses `body` / `caption`.
- **Commands:**
  - macOS: outline symbols only (`gearshape`, `clock`, `square.and.pencil`, `doc.on.clipboard`, `power`) at
    `IconSize.regular`.
  - Windows: five icon-only subtle buttons in a five-column `*` grid. A disabled one is at 40 % with a transparent
    fill and border.
- **Spend module:** the amount uses `UsageFormat.spend`. WO-05's ink `LimitBar` is used as is.
- **"Setup needed"** was unused afterwards (`i18n/check.py` reported it), so I deleted it from `strings.json` and
  regenerated `TranslationsJSON.swift`.
- Both files are marked `// design-tokens: strict`.

## Changes, file by file

- **`macos/Sources/OpenTypeless/MenuPopover.swift`** (strict)
  - `header`: `.textStyle(.headline)`. The `.idle` case is `EmptyView()`. The pills use `Brand.voice` / `Brand.caret`.
  - `statusModule`: `StatusMark(state:)` replaces the gradient circle. The idle line, "Hold [KeyCaps] and speak", is
    `headline`; Recording / Processing are `headline`; the subline is `caption`, secondary. The text is combined for
    VoiceOver. The module fill is `primary` at 5 %, radius `Radius.card`.
  - New private `StatusMark`: one `Mark` view per state, so each state starts its own motion `onAppear`.
    - Recording: `Motion.standard.repeatForever(autoreverses: true)` on the bars' opacity.
    - Processing: a `Circle().inset(by: 1).trim(from: 0, to: 0.3).stroke(Brand.caret, lineWidth 2, round caps)`,
      rotated from −90° to 270° with `.linear(duration: 1.2).repeatForever(autoreverses: false)`.
    - Neither animation starts when `Motion.reduced` is true. The ring is an overlay inside the fixed 34 × 34 frame, so
      the panel's measured size doesn't depend on it (DESIGN.md: the popover is sized before it's shown).
    - The mark is `accessibilityHidden`.
  - `spendModule`: title `body`, amount `UsageFormat.spend` in `.textStyle(.headline, numeric: true)`, fill `primary` at
    5 %, radius `Radius.card`.
  - `warnings`: the setup banner colour is `Brand.warning` (was `.orange`).
  - `recent`: the header is caption semibold, secondary, using `TextStyle.caption.font().weight(.semibold)` like
    `StatusPill`. The hint is `caption`, tertiary.
  - `RecentRow`: `body` / `caption`. Its own `@State hovering` with `.onHover`. The glyph is `.icon(IconSize.small)`,
    with opacity 0 unless hovered or copied, so the layout doesn't jump.
  - `MenuRow`: `.icon(IconSize.regular)`, title `body`, shortcut `caption` tertiary.
  - The footer symbols drop `.fill`.
  - Spacing uses `Space.*` where a token exists.
- **`windows/src/OpenTypeless/UI/PopoverWindow.cs`** (strict)
  - `_root.ActualThemeChanged += RefreshIfOpen`: the content is rebuilt on a live theme switch, because Brand brushes
    and `VoiceBars` resolve once (the WO-03 review's follow-up). The content is already rebuilt on each `Open`.
  - `Header`: `TextRole.Headline`.
    - The pill only shows for Recording / Processing.
    - It's a private `Pill(text, brush)` that matches `StatusPill`'s geometry, with `Brand.VoiceBrush` /
      `Brand.CaretBrush` and the background the same colour at 13 %. I didn't edit `StatusPill`, which takes a `Tint`
      and belongs to WO-03's `DesignSystem.cs`.
    - `NeedsSetup()` is removed (it had no other use).
  - `StatusModule`: `StatusMark(state)` is a 34 px `Grid` with a round `ControlFillColorSecondaryBrush` `Border` and a
    `VoiceBars { TileSize = 22 }` (Ink / VoiceFill / Caret brushes per state).
    - Processing adds `Arc()`: a `Path` with an `ArcSegment` over 30 %, 2 px, round caps, `Brand.CaretBrush`.
    - `Spin()` uses a compositor `RotationAngleInDegrees` 0 → 360 animation, linear, 1.2 s, `Forever`.
    - `Pulse()` uses an `Opacity` 1 → 0.55 → 1 animation, `Motion.Standard × 4`, `Forever`.
    - Neither runs with `Motion.Reduced`. The mark is `AccessibilityView.Raw`.
    - The text uses Headline / Caption. The module is now `Module()`: a `ControlFillColorSecondaryBrush` fill with a
      `CardStrokeColorDefaultBrush` hairline, radius `Radius.Overlay` (was `Card.Make`).
  - `SpendModule`: `UsageFormat.Spend`, title Body, amount Headline, in `Module()`.
  - `Warnings`: unchanged (`NoticeBar` Warning / Error / Informational).
  - `Recent` / `RecentRow`:
    - Caption semibold secondary header, Caption tertiary hint. Body text (2 lines) and Caption tertiary meta.
    - The copy glyph (`IconSize.Small`) is at opacity 0. It's shown on `PointerEntered` and on keyboard `GotFocus`, and
      hidden on exit, cancel and lost focus. The copied check is always shown.
  - `Footer`:
    - A `Grid` of five `*` columns: Settings, History, Scratchpad, Paste last dictation, Quit.
    - Each comes from `Command(glyph, title, shortcut?, enabled)`: a `Subtle` button centred in its column, with
      `Ui.Icon(glyph, IconSize.Medium)` regular. `Ui.Label` sets the tooltip and automation name; the tooltip carries
      the shortcut when there is one.
    - Disabled: `Opacity = 0.4`, and the button's own `Resources` override `ButtonBackgroundDisabled` /
      `ButtonBorderBrushDisabled` → Transparent and `ButtonForegroundDisabled` → `TextFillColorPrimaryBrush` (the fade
      alone shows it's off).
    - `LabeledButton` is removed (it had no other use).
  - Raw sizes are gone (`FontSize = 18`, every `Ui.Text(…, n)`).
- **`i18n/strings.json`**: the "Setup needed" entry is deleted (the one deletion INDEX.md allows).
  **`macos/Sources/TypelessCore/TranslationsJSON.swift`** was regenerated by `i18n/check.py`, not edited by hand.
- **`docs/DESIGN.md`**: the menu-bar panel bullet is rewritten (brand status mark, the one-warning rule, outline symbols,
  the all-icon Windows band, hover-only copy glyph, type scale). In "Less on the page", "or when setup is needed" is
  dropped. No other line was touched.

I didn't touch any file outside WO-06's list. Code comments that still mention the old pill are in
`Permissions.swift:54` (owned by nobody in this round) and `OnDeviceSpeech.swift` / `OnDevice.cs` ("what the status
calls Setup needed", about the concept, not the string). I left them alone.

## Acceptance criteria

1. **`*/en-light/popover-en.png` has exactly one warning element and no header pill: met in code, CI to confirm.**
   The `.idle` header has no pill on either platform, and the setup issue is only its banner / `NoticeBar`.
2. **`*/en-dark/popover-en.png`: met in code, CI to confirm.**
   - No warning (configured).
   - The ink mark in a neutral circle, with no blue anywhere in either file (`grep accentColor|Tint.Accent|Tint.Blue`:
     only the update banner's `.blue` / `Tint.Blue`, which isn't in this scenario).
   - No permanent copy glyphs.
3. **macOS outline symbols: met.** `grep -n 'MenuRow(symbol:' MenuPopover.swift | grep '.fill"'` prints nothing.
4. **Windows band of five equal, unlabelled icon buttons, none drawn as a box: met in code, CI to confirm.** The
   disabled Paste case shows in `*/en-light` if history is empty; otherwise every button is enabled and transparent at
   rest.
5. **Checks: met here; CI to confirm.** See Tests below. Swift can't compile here (see Risks). The Windows C# compiled
   against the real Windows App SDK 1.8 references with 0 errors.
6. **zh / de fit 340 with nothing clipped: expected, CI to confirm.** The idle line is the same size as before (13 pt
   semibold on macOS, 14 px SemiBold on Windows). The band has no labels left to overflow, which removes the de risk
   ("Einstellungen", "Verlauf").

## Tests (exact results)

- `dotnet test windows/tests/TypelessCore.Tests --nologo`: **Passed 535, Failed 0, Skipped 6** (541 total).
- `python3 i18n/check.py`: **672 strings, 7 languages, 0 problems.** Before the deletion it reported `unused: 'Setup
  needed'`.
- `cd scripts/ci && python3 -m unittest discover -p 'test_*.py'`: **Ran 53 tests, OK.**
- `python3 scripts/ci/test_design_tokens.py`: **Ran 13 tests, OK.** Both panel files are now strict and lint-clean.
- WinUI type-check: every `.cs` file in `windows/src/OpenTypeless` with the WinAppSDK 1.8 NuGet references
  (`EnableWindowsTargeting`, the stubs file the WO-05 Worker used for the XAML-generated members). **0 C# errors.** The
  one warning (CS8602) is in `SessionController.cs:1477`, which isn't mine. Only `MakePri.exe` failed, which is
  Windows-only and expected.

## What the Judge should compare

Compare with `scratchpad/wo01/snapshots-*` (the pre-WO-03 run) and the phase-A run.

| PNG | Must show |
|---|---|
| `mac/en-light/popover-en.png`, `win/en-light/popover-en.png` | **No pill** next to "OpenTypeless". **One** warning: the setup banner (macOS: neutral fill with a yellow triangle and **Fix**; Windows: a yellow Warning InfoBar with **Fix**). The status circle is light grey with the **ink bars mark** (near-black). |
| `mac/en-dark/popover-en.png`, `win/en-dark/popover-en.png` | No warning. The status circle is a faint light-grey disc with **near-white ink bars and caret**: no blue, no white mic on a white circle. PIL: no pixel with B > 200, R < 80, 90 < G < 150 in the module. Recent rows **without** copy glyphs. |
| `mac/*/popover-*.png` | Five outline row symbols (gear, clock, pencil-in-square, clipboard, power), none filled. Row text 13 pt, timestamps 11 pt. The header name is 13 pt semibold (was 14 bold). |
| `win/*/popover-*.png` | The band: **five icons evenly spaced** (gear, clock, document, clipboard, power), no labels, no bordered box (a disabled Paste is a faint glyph on the band's fill). |
| `*/zh-*/popover-zh.png`, `*/de-*/popover-de.png` | "按住 [key] 说话" / "Halte [key] und sprich" on one line, the subline trimmed only by its ellipsis, nothing clipped at 340. |
| `mac/en-*-live/popover-live.png` | The same as the off-screen render, on real popover glass. |

Recording and processing aren't rendered by the snapshot run (it opens the panel idle), so the amber bars and the
crimson ring can only be seen live. Their code is described above.

## Risks

- **Swift compile (the main risk).**
  - New APIs: `Circle().inset(by:)` → `.trim(from:to:)` → `.stroke(_:style:)`, `Animation.repeatForever(autoreverses:)`,
    `.rotationEffect(.degrees())`, and `.font(TextStyle.caption.font().weight(.semibold))` (the same expression
    `StatusPill` uses).
  - `VoiceBars(size:barColor:caretColor:)` relies on the memberwise init with `@State private` defaults, the same
    pattern `HelpTip(text:topic:revealed:)` uses from other files.
  - `switch` inside `Group` / `HStack` view builders follows the original code's pattern.
  - `SessionController.State` is the existing typealias.
- **Hover inside a `HoverButtonStyle` label (macOS).** Both `onHover`s fire in SwiftUI. If one didn't, the glyph would
  just stay hidden until a copy, which still meets the criterion.
- **Windows lightweight styling:** `ButtonBackgroundDisabled` / `ButtonBorderBrushDisabled` set in the button's own
  `Resources`. This is the documented mechanism, and the default Button template looks these keys up with
  `{ThemeResource}`. If a template didn't pick them up, a disabled Paste would show the default disabled fill, faded to
  40 %.
- **Compositor animations** on a XAML element's hand-out visual (`Opacity`, `RotationAngleInDegrees`). These are the
  same calls `VoiceBars.Play` uses. They only run while recording or processing, which the snapshots don't render.
- **Windows dark status circle:** `ControlFillColorSecondaryBrush` inside a module with the same fill stacks two
  translucent fills, so the circle is a shade lighter than the module. On macOS, 7 % on 5 % gives the same effect.

## Expected score effect

As the work order estimates:
- **E5 4.5 → 6.5.** One warning; the brand mark as the status; one family of commands; the type scale; no gradient; the
  binding-note rows fixed.
- **F1 +0.5** (together with WO-05): the duplicate setup pill is gone from the last surface that had one, and its
  string is deleted.
