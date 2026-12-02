# WO-07: Onboarding brand pass, the same four steps on both platforms

**Size:** M · **Platforms:** macOS + Windows · **Depends on:** WO-03 (tokens, the ink accent, `VoiceBars`, solid
keycaps) · **Parallel with:** WO-04, WO-05, WO-06, WO-08

## Goal

The welcome guide looks like OpenTypeless, not a template, and the two platforms match:
- an amber wash;
- ink step dots and icons;
- provider tiles with ring selection, including **On-device as a tile on both**;
- a step 3 whose hero is the try-it box;
- a finale that plays the brand mark instead of a generic green check.

## Why

- **E6 Onboarding: 5.0.**
  - The macOS wash and dots are the system accent (`Onboarding.swift:150-155, 203-215`).
  - The Windows wash and dots are the **retired violet** gradient (`OnboardingWindow.cs:150-160, 230`;
    `Palette.BrandStart/BrandEnd`).
  - Feature icons are accent blue (`Onboarding.swift:302-303`, `OnboardingWindow.cs:374`).
  - Provider tiles are grey slabs, and the selected one a saturated prominent slab (`Onboarding.swift:381-404`;
    `win/en-dark/onboarding-en-2.png`).
  - **On-device** is a separate button on macOS (`Onboarding.swift:357-364`) but a fifth tile on Windows: parity
    drift.
  - Step 3's API-key warning sits *above* the box (`mac/en-dark/onboarding-en-3.png`).
  - Step 4 is a green gradient check (`Onboarding.swift:577-590`, `OnboardingWindow.cs:729-750`).
- **G1 First-run friction: 4.5.**
- **E1: 3.0.**

## Spec (both platforms)

1. **Wash.** Behind the top of every step: a vertical gradient from `Brand.voiceFill` at 7 % opacity (light) / 9 %
   (dark) to clear, over the top 220 pt / px.
   - macOS replaces `Color.accentColor.opacity(0.10)`.
   - Windows replaces the `BrandStart → BrandEnd` brush.
2. **Step dots.** Active: a `Brand.ink` capsule 18 × 6. Inactive: 6 × 6 circles at `Color.primary.opacity(0.15)` /
   `Tint.Gray` 0.35 as now. Animated with `Motion.standard`, none when reduced.
3. **Typography.**
   - Welcome title: `display`. Step titles: `title`.
   - Subtitles: `body`, secondary.
   - Feature titles: `headline`. Feature details: `caption`, secondary.
   - Footers and notes: `caption`.
   - Mark both files `// design-tokens: strict`.
4. **Welcome (step 1).** Feature icons in `Brand.ink` at `IconSize.large`:
   - macOS: outline symbols (`mic`, `text.badge.checkmark`, `chevron.left.forwardslash.chevron.right`);
   - Windows: `HomePage.IconTile(glyph, 24, Brand ink brush)`.

   The tile and the copy are unchanged.
5. **Provider (step 2).**
   - **Five tiles on both platforms:** OpenRouter ("Recommended"), OpenAI, Groq, SiliconFlow, **On-device** ("No
     key").
   - **Tile:**
     - a `Theme.cardFill` / `CardBackgroundFillColorDefaultBrush` fill, radius 10 / 8;
     - the name in `headline`, the caption in `caption` secondary (or a non-breaking space to keep the height);
     - **Selected:** a 2 pt `Brand.ink` ring (`strokeBorder` / `BorderBrush` + `BorderThickness` 2), the fill
       unchanged, the caption in `Brand.ink`. **No prominent or accent-filled slab.**
     - Keyboard: each tile is a button with `.accessibilityAddTraits(.isSelected)` / `AutomationProperties` and the
       selected state exposed.
   - **macOS: On-device becomes the fifth tile.**
     - Selecting it replaces the key card with an on-device card: the speech model's name and that it downloads on
       first use. Reuse the strings the Windows `OnDeviceCard` and `ModelSummary` already use where they fit; any new
       one gets all eight languages.
     - It hides `ModelSummary`'s clean-up row if on-device has no clean-up; mirror what Windows shows.
     - **Continue** is enabled for On-device and runs today's `Onboarding.useOnDevice(settings)` then `go(.tryIt)`.
     - Remove the separate "Use on-device recognition" button. Its explanation "Free and offline; less accurate than
       cloud models" moves into the on-device card as `caption`.
   - **Windows:** keep its On-device tile and card. Restyle the tiles as above.
6. **Try it (step 3).**
   - The keycap uses WO-03's solid key (large).
   - **The text box first:** 140 pt / px tall, `body` text, focus ring `Brand.ink` at 60 % (macOS; Windows uses the
     system focus visual, now ink).
   - **Then**, under the box, the API-key or model notice (the existing `Banner` / `NoticeBar` and texts), then the
     status line and the 🌐-key hint (macOS) in `caption`.
   - Success and failure keep their system green and red.
7. **Done (step 4).**
   - Replace the green check circle with `VoiceBars(size: 96, barColor: Brand.voiceFill, caretColor: Brand.caret,
     animated: true)` on a 128 pt / px rounded tile (`AppTile` styling: the white tile, radius 26 %, the hairline and
     the shadow).
     - Or simply `AppTile(size: 128)` with an animated `VoiceBars` overlay. It must play once (bars rise, the caret
       blinks), and not play when reduced.
   - Then the title ("You're all set") in `title`, the subline, and `DictationTips()` (the **rows** layout, unchanged).
8. **Primary buttons** stay `.borderedProminent` / `AccentButtonStyle`. They are now ink through WO-03's accent; no
   change needed.
9. **Retire the violet.**
   - Delete `Palette.BrandStart`, `Palette.BrandEnd` and `Palette.Brand()` from `windows/src/OpenTypeless/UI/DesignSystem.cs`,
     once nothing references them (`grep -rn "BrandStart\|BrandEnd\|Palette.Brand()" windows/` must be empty).
   - This edit to a WO-03 file is allowed: WO-03 has merged by then.

### `docs/DESIGN.md` §UI

Rewrite the **onboarding** bullet (split out by WO-03): the amber wash, the five tiles with ring selection on both
platforms, and the mark as the finale.

## Constraints

- The onboarding's behaviour is unchanged:
  - the same steps;
  - Skip and Set up later;
  - saving the key, `apply`;
  - on-device setup;
  - the try-it detection (`checkLatest` / `CheckLatest`);
  - the model download notice on Windows;
  - Paste and the "Create one at …" link (keep its `↗` glyph so the ink link stays recognisable).
- New strings only if unavoidable, with all eight translations; `i18n/check.py` passes.

## Acceptance criteria

1. `*/onboarding-*-{1..4}.png`, both platforms and all scenarios:
   - **no system-blue and no violet pixels** (no pixel with B > 200, R < 110 and G < 150; check the wash region and
     the dots);
   - the wash is a faint warm tint.
2. `*/onboarding-*-2.png`:
   - **five tiles on both platforms**;
   - OpenRouter selected with a ring;
   - the selected tile isn't filled with a saturated colour;
   - on macOS no separate "Use on-device recognition" button.
3. `*/onboarding-*-3.png`: a visible solid keycap; the text box comes before the API-key notice.
4. `*/onboarding-*-4.png`: the brand mark (amber and crimson pixels present) and **no green check**.
5. `grep` for `BrandStart|BrandEnd` across `windows/` is empty. Both files are strict, and `test_design_tokens.py`
   passes.
6. CI is green; `dotnet test` and `i18n/check.py` pass.
7. zh and de fit: tile captions not clipped, step 2 not overflowing 580 pt / px.

## Expected score change

- E6 5.0 → 7.0
- G1 +0.5
- I3 +0.5 (the On-device tile parity)
- E1 +0.5

## Files owned

- `macos/Sources/OpenTypeless/Onboarding.swift`
- `windows/src/OpenTypeless/UI/OnboardingWindow.cs`
- the deletion of `Palette.Brand*` in `windows/src/OpenTypeless/UI/DesignSystem.cs`
- `docs/DESIGN.md` (the onboarding bullet)
- `i18n/strings.json` (append only, if needed)
