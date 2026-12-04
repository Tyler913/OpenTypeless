# WO-03 review: design tokens and identity ("Ink & Ember")

*Judge, 2026-12-02. This is a code review of commit `53b99ac` (merged at `00d939e`), against
`work-orders/WO-03-design-tokens.md` and `reports/WO-03-report.md`. I read the whole diff (20 files, +1558/−102). On
Linux on the merged branch: `test_design_tokens.py` 13 tests OK (I re-ran it), `i18n/check.py` 0 problems, `scripts/ci`
53 tests OK. The macOS and Windows build and snapshots for head `3728125`, which includes this commit, are still
running.*

## Verdict: ACCEPT-PENDING-SNAPSHOTS (code: no blocking defects)

The token layer is what I specified, and the parity test really does enforce it. The sidebar dot, the solid keycaps,
the accent override, the asset catalog step and `spend` are all correct in code. The decision now rests on the PNGs
(below). One check there is **blocking**: whether prominent buttons in dark mode stay readable with a near-white
accent. Ink in dark mode is `#E6E6EA` by my own spec, so this risk is mine as much as the Worker's.

## Code review, by area

### Token parity ✔
- 18 `// token:` lines on each platform, the same names and values. I listed them side by side:
  - `ink`, `onInk`, `voice`, `voiceFill`, `caret`, `warning`;
  - 9 `hud.*`;
  - 3 `keycap.*`.
- The light/dark opacity order is the same in Swift (`lightOpacity:, darkOpacity:`) and C# (`(0x000000, 0.12, 0xFFFFFF, 0.10)`).
  `hud.fill` is the only allowed difference in opacity (0.94 against 1.0).
- The parser rejects duplicate tokens, a token with no colour, and a mismatched count of colours and opacities. The
  required set means a token can't silently disappear.
- **App.xaml as a second literal source:** accepted. My spec allowed it as long as the test reads both. It does: all six
  `Brand…Brush` keys in both theme dictionaries, `SystemAccentColorDark1` (Light) / `Light2` (Dark), and
  `AccentFillColorDefaultBrush`. The colourset is checked against ink too.
- **Gap (non-blocking, round 2):** only colours are checked for parity. `Space`, `IconSize`, `Motion` durations and the
  text-style sizes are equal today (I compared them by eye: Space 4…48, IconSize 11/13/16/20/24, Motion 120/167/333 ms
  against the springs). Nothing stops them drifting. Extend the `// token:` scheme to numeric tokens.

### The lint ✔
- Strict files: `DesignSystem.swift`, `SettingsWindow.swift`, `DesignSystem.cs`, `SettingsPage.cs`.
- The patterns are my spec's: Swift `.system(size:`; C# `FontSize = n` and `Ui.Text(…, n…)`.
- `token-exempt` is honoured, and there is a floor of 11 / 12 with the `icon` exception.
- It has 8 self-tests on inline samples, and it reports file:line.
- The only exempt lines in strict files are the `TextStyle.font` definition and the keycap glyphs (17/12), as specified.

### The asset catalog in `build-app.sh` ✔
- `actool` runs with the flags I specified, plus `--notices --warnings`, and the script checks that `Assets.car`
  exists.
- `NSAccentColorName` is added only when the catalog compiled, so a missing `actool` leaves a correct Info.plist
  without a dangling name.
- A failure is a `::warning::`, not an error, as specified.
- The `.xcassets` sits outside every SwiftPM target, so `swift build` ignores it.
- **For the coordinator, from the CI run:** check in the macOS build log that:
  - `▸ Compiled the asset catalog` appears;
  - there is no `::warning::actool`;
  - the artifact's `Contents/Resources/Assets.car` exists;
  - `Contents/Info.plist` contains `NSAccentColorName`.
- **Follow-up:** add those two package checks to `macos.yml` "Check the packages" now that WO-01 has merged (round 2,
  or the next work order that touches `macos.yml`).

### App.xaml theme dictionaries ✔ (with a dark-mode note)
- `Light` and `Dark` only, with no `HighContrast` dictionary. In high contrast, lookups fall through to the system
  colours, and `Brand.Theme` falls back to `TextFillColorPrimaryBrush` / `SystemFillColorCautionBrush`. That is right.
- The ramp values are exactly my table.
- Overriding the `AccentFill*`, `AccentTextFill*` and `TextOnAccentFillColorPrimaryBrush` brushes as well as the ramp
  is accepted as a safety net. `TextOnAccent` dark is `#141416` (onInk), so Windows toggles, AccentButtons and the HUD's
  ✕ glyph stay readable on the near-white dark accent.
- `AccentTextFillColorPrimaryBrush` in dark is `#F4F4F6`, so accent-coloured link text is near the body text colour. The
  Worker confirmed that all three `HyperlinkButton`s have a glyph. Other accent-text links, such as Home's "History ›",
  keep their chevron.

### The sidebar dot ✔
- **macOS:**
  - `SetupIssue.current(settings:permissions:)` is read, not moved. That is the list Home and the panel show, so the
    three can't disagree.
  - A 7 pt `Brand.warning` circle sits after `Spacer(minLength: 0)`, with the accessibility label "Needs attention".
  - `.listItemTint(.monochrome)` is applied, and the pill and its `safeAreaInset` are gone.
- **Windows:**
  - Each affected nav item gets an `InfoBadge` with its `Background` set locally, so it wins over the style's setter.
  - `AttentionDotInfoBadgeStyle` is applied only when the resource exists.
  - The name goes on the badge and in the item's `ItemStatus`, which Narrator reads. A badge is removed when its issue
    is fixed.
  - It refreshes in the same four places as the old pill, including the 1.5 s timer.
- The new string is added with its translations (i18n 0 problems).

### Components and keycaps ✔
- **macOS key:** a solid `RoundedRectangle(Radius.keycap)`: lip offset 1.5 behind, face, then a 1 pt border, as
  specified. There is no glass left in `KeyCap`/`KeyCaps`.
- **Windows key:** the lip is an outer `Border` with 1.5 px bottom padding round the face `Border`, instead of my
  `BorderThickness (1,1,1,2)`.
  - This is accepted. It gives a full 1 px hairline plus a lip below, which matches macOS better than a thick bottom
    border.
  - It redraws on `ActualThemeChanged`, and in high contrast it uses system brushes.
- `Banner`, `HelpTip`, `StatusPill`, `CardRow` and `CardSection` are migrated as specified. `LevelMeter` and `AppTile`
  are untouched.
- **`VoiceBars`:**
  - The geometry comes from `Logo`.
  - The animation follows the spec on both platforms: bars from 0.3, staggered 60 ms, emphasized; then the caret
    1 → 0.15 → 1 over 0.5 s.
  - It respects `Motion.reduced`, and assistive technology skips it (`accessibilityHidden` on macOS, `AccessibilityView.Raw` on Windows).

### Page titles ✔
- **macOS:** `.textStyle(.title)` with `.isHeader`, top padding `Space.xl` in both branches, and horizontal padding
  `Space.xxl` with `maxWidth + 2·xxl`, so content keeps its width.
- **Windows:** `TextRole.Title`, set in Segoe UI Variable Display.

### `UsageFormat.spend` ✔
- The two platforms run the same algorithm and match the 8 shared cases: ≤0 or NaN → `$0`, under 0.005 → `<$0.01`, and
  otherwise the cents nudged by `1e-7` and rounded half away from zero, grouped invariantly.
- No call sites changed, as specified.

### The `Palette.Resource` fallback side effect: accepted, with consequences
- `Palette.Resource` now falls back to the indexer, which searches theme and merged dictionaries. `Tint.Accent`
  (`SystemAccentColor`) therefore resolves to **ink** instead of a hard-coded `#0067C0`. Anything theme-only resolves
  too: for example `AcrylicInAppFillColorDefaultBrush` for Home's bubble (`HomePage.cs:594`).
- That is what "system blue is no longer used decoratively" asks for, and the `catch` keeps a missing key safe.
- But it changes surfaces owned by other orders **before** those orders land. That is fine as a transition, with one
  exception that every phase-B order must handle. See the next section.

## Binding note for phase B: nothing white on the accent

In dark mode ink is near-white (`#E6E6EA`), so a white glyph on an accent fill disappears. These sites draw white on the
accent today, and the order that owns each file must switch it to `Brand.onInk` / `Brand.OnInkBrush`, or replace the
element:

| Site | Owner | What happens in dark mode now |
|---|---|---|
| `MenuPopover.swift:54,61`: the idle status circle, `.accentColor` with a `.white` mic | WO-06 | A white mic on a near-white circle |
| `PopoverWindow.cs:247–260`: the idle status circle, `Tint.Accent` with a `Colors.White` mic | WO-06 | The same |
| `Onboarding.swift:394`: the selected provider tile, `.white.opacity(0.85)` on the accent | WO-07 | The "Recommended" caption disappears |
| `HudWindow.cs:415–427, 479–484, 590–594`: the ring, ↑/■ circles and notices in `Tint.Accent` / `AccentTextFill…` | WO-04 | Replaced wholesale by the HUD tokens |
| `HomePage.swift:582–585` / `HomePage.cs:622–625`: the heatmap in the accent | WO-05 | The heatmap turns ink, near-white in dark; WO-05 makes it `voiceFill` |

**Amended by WO-09.** On macOS the system accent is to become `accent.system`: ink in light mode and `#757579` in
dark, which carries white at 4.59:1, because AppKit draws white on it in the sidebar, switches and checkboxes.
`Brand.ink` / `onInk` don't change. The rule for app code is therefore: **custom ink fills use `Brand.ink` with
`Brand.onInk`, never `Color.accentColor` / `Tint.Accent` with white**. The rows above still stand, because the same
code has to be right on Windows, where the accent stays ink.

I will reject any phase-B order that leaves one of its own rows here unfixed. The coordinator should forward this table
to the WO-04, WO-05, WO-06 and WO-07 Workers.

Two smaller follow-ups:
- **Theme switch while running.** `Brand.InkBrush` and the other Brand brushes, and `VoiceBars`' brushes, are resolved
  once. They don't follow a live theme switch on Windows; `KeyCaps` does, through `ActualThemeChanged`. Phase-B code
  that uses them in long-lived controls should rebuild on `ActualThemeChanged` too.
- **Numeric parity.** Extend it (see "Token parity" above).

## Pending snapshots: what I will check, and what each must show

The CI run is for head `3728125`, against `scratchpad/baseline/{mac,win}` and the WO-01 run. A **B** marks a blocking
check: if it fails, the verdict is REVISE.

**macOS (x64 and arm64 off-screen; arm64 live for glass and accent):**

| # | PNG | Must show |
|---|---|---|
| M1 **B** | `mac/{en,zh,de}-{light,dark}/settings-*-home.png` | "Hold [Fn] and speak": the Fn key is a **visible solid key**. Light: a white face, a hairline and a darker lip. Dark: a `#3A3A3E` face with a light glyph. Today the dark render shows a black glyph on nothing. |
| M2 **B** | `mac/*/onboarding-*-3.png`, `mac/*/popover-*.png` | The same solid keycaps. |
| M3 **B** | Every `mac/*/settings-*-*.png` | No "Setup needed" pill at the bottom of the sidebar. In `en-light`, a small olive dot (≈ `#A87E00`) at the trailing end of the **Providers** row only. In `en-dark` (set up, from WO-01), no dot at all. |
| M4 **B** | `mac/*-dark/onboarding-*-1.png`, `-2`, `-4` | The prominent buttons ("Continue", "Start dictating") are an ink fill (`#E6E6EA`) with a **readable dark label**. A white label on near-white fails, and then the dark accent needs a different treatment before phase B. |
| M5 | `mac/*-light/onboarding-*-1.png` | The prominent button is `#2C2C30` with a white label, not blue. |
| M6 | `mac/*/settings-*-general.png` against the baseline | The title is visibly larger (26 pt bold, was 20) and starts lower (24 pt, was 10). |
| M7 | `mac/de-*/settings-de-*.png`, `mac/zh-*/…` | No 26 pt title is clipped or truncated. |
| M8 | `mac/en-light/settings-en-home.png` | The setup banner is a neutral grey fill with the yellow multicolour triangle, not an orange tint. |
| M9 | `mac/*/settings-*-*.png` sidebar | Monochrome sidebar icons, and the brand row at headline size. The selection is neutral, not blue, wherever the accent shows off screen. |
| M10 | `mac/en-*-live/settings-en-*.png` | The same, with real glass: the dot sits on the floating sidebar. Any accent visible in the inactive live window is ink, not blue. |
| M11 | `mac/*-dark/popover-*.png`, `mac/*/settings-*-home.png` heatmap | **Expected transitional regressions**, not blocking: a white mic on a near-white circle, and an ink heatmap. WO-06 and WO-05 fix them. I note them only to confirm the binding note above. |

**Windows (x64 and ARM64):**

| # | PNG | Must show |
|---|---|---|
| W1 **B** | `win/*/settings-*-general.png` | Every ToggleSwitch that is on is **ink**, sampled with PIL on the track: light ≈ `#2C2C30`, dark ≈ `#E6E6EA`, R ≈ G ≈ B. The baseline was blue `#0067C0`-ish. The knob contrasts: white in light, `#141416` in dark. |
| W2 **B** | `win/*/settings-*-shortcut.png` | The selected preset (AccentButton) is an ink fill with a readable label in both themes. |
| W3 **B** | `win/*/settings-*-home.png`, `win/*/popover-*.png`, `win/*/onboarding-*-3.png` | Solid keycaps: a face, a 1 px border and a 1.5 px darker lip under each key. |
| W4 **B** | Every `win/*/settings-*-*.png` | No "Setup needed" pill in the pane footer. In `en-light`, an attention-dot InfoBadge on the **Providers** nav item only. In `en-dark`, none. |
| W5 | `win/*/settings-*-*.png` | Page titles in Segoe UI Variable Display, 28 px semibold, about the same size as before. The pane header "OpenTypeless" is in BodyStrong. |
| W6 | `win/*/onboarding-*.png` | Accent chips and AccentButtons are ink and readable in both themes. The violet `Palette.Brand()` gradient is still there (WO-07 removes it). |
| W7 | `win/*/settings-*-providers.png` | The "Get an API key" link is still recognisable: it has its OpenInNew glyph. |
| W8 | `win/*/hud-*.png` | The ring, the ↑ circle and the learned/answer notices are now ink-tinted, and still **visible** (the light capsule in light mode, the dark one in dark mode). This is transitional: WO-04 replaces it. |
| W9 | `win/*-dark/popover-*.png` | An expected transitional regression: a white mic on a near-white circle. Not blocking; WO-06 fixes it. |

**CI log** (macOS build step), checked by the coordinator or by me from the artifact:
- `▸ Compiled the asset catalog`;
- `Assets.car` present;
- `NSAccentColorName` in Info.plist;
- no `::warning::actool`.

If M1–M4 and W1–W4 pass, the verdict becomes **ACCEPT**. Expected re-score at that point:

| Dimension | Change |
|---|---|
| E1 | 3.0 → 5.0 |
| E3 | 5.5 → 6.0 |
| I3 | 7.0 → 7.5 |
| F2 | 3.5 → 4.0 (the 11 / 12 floor in shared components, `Motion.reduced`, and the announced dot) |
| F1 | 6.5, unchanged |

## Final verdict: ACCEPT (snapshots from CI for head `3728125`)

All the blocking checks pass on both platforms. The non-blocking checks show only the transitional cases listed
above, and the binding note assigns each of them to a phase-B order.

| Check | Result |
|---|---|
| M1 keycaps | ✔ Solid in both themes: a dark face with a readable "Fn" in dark, and a white face with a lip in light. |
| M2 | ✔ The keycaps in onboarding-3 and the popover are solid. |
| M3 | ✔ The sidebar has no "Setup needed" pill. The dot shows on Providers / Anbieter in en-light and de-light only, and not in dark (the dark runs carry the placeholder key). |
| M4 | ✔ The dark-mode "Continue" / "Start dictating" buttons are near-white ink with a dark, readable label. |
| M5, M7, M8 | ✔ The light buttons are black ink. The German titles are not clipped. The neutral banner keeps its yellow triangle. |
| W1 switches | ✔ The pixel samples are exactly ink: `#2C2C30` in light and `#E6E6EA` in dark (settings-en-general). |
| W2 Shortcut preset | ✔ The selected "Right Alt" preset is exactly ink in both themes, with a readable label. |
| W3 keycaps | ✔ The "Right Alt" keycap is solid, with a lip in light and a filled face in dark. |
| W4 | ✔ The Providers InfoBadge shows in en-light only, and the page has no footer pill. |
| W8 HUD | ✔ The ring and the stop and cancel circles read on the 420×110 gradient in both themes. |

Transitional regressions that belong to phase B (already in the binding note):
- The dark popover's idle mic circle is white on near-white (WO-06).
- The dark onboarding-2 selected tile is white (WO-07).
- The ink heatmap in dark mode (WO-05).

Separately, the Windows popover still shows a "Setup needed" pill in its header. This review did not forbid that
pill, but WO-06 should make it match the sidebar's dot treatment.

**`NSAccentColorName`:** the CI log has no line with this name. The log does show "Compiled the asset catalog:
Contents/Resources/Assets.car, accent colour AccentColor", and `build-app.sh` sets the key on that same branch, so
the key is implied. The snapshots back this up: native controls in the M-checks render in ink. The follow-up
stands: `macos.yml` should check the packaged `Info.plist` and `Assets.car` directly.

Re-score: **E1 3.0 → 5.0, E3 5.5 → 6.0, I3 7.0 → 7.5, F2 3.5 → 4.0**. F1 stays at 6.5. Together with WO-02, the
weighted overall goes from 5.825 to 5.98, which rounds to 6.0.
