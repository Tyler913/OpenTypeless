# WO-07 report: onboarding brand pass, the same four steps on both platforms

*Worker, 2026-12-04. Branch `worktree-agent-a47ab7dc241150000`, based on `claude/sleepy-hawking-y2phfy` at `4e56c68`
(WO-01 to WO-05 merged). Commits: `a80e254` (macOS), `c4774c0` (Windows), then the docs commit with this report.*

## Summary

The welcome guide now uses the Ink & Ember tokens on both platforms:
- a faint amber wash (`voiceFill`, 7 % light / 9 % dark) replaces the system-blue wash on macOS and the retired violet
  on Windows;
- the step dots and feature icons are ink;
- the provider step has **five tiles on both platforms**, with On-device as a tile on macOS too. Tiles keep the card
  fill; the chosen one gets a 2 pt / px ink ring and an ink caption, never a filled slab;
- step 3 leads with a 140 pt / px text box, and the notices come after it;
- the finale is the mark playing on the app tile (amber bars rising, then the crimson caret blinking), not a green
  check.

Both files are marked `// design-tokens: strict`. `Palette.BrandStart`, `BrandEnd` and `Brand()` are deleted, and
`grep -rn "BrandStart\|BrandEnd\|Palette.Brand()" windows/` is empty.

I touched only the files WO-07 owns: `Onboarding.swift`, `OnboardingWindow.cs`, the `Palette.Brand*` lines of
`DesignSystem.cs`, the onboarding bullet of `DESIGN.md`, and two keys appended to `strings.json`. The appended keys
regenerate `TranslationsJSON.swift`, as INDEX rule 1 requires. `HomePage.*` is unchanged: I use `DictationTips()` /
`DictationTips.Make()` (the rows layout) and `HomePage.IconTile` as they are.

## Changes, file by file

### `macos/Sources/OpenTypeless/Onboarding.swift` (now strict; no `.system(size:` left)

**Wash and dots**
- **Wash:** `LinearGradient(Brand.voiceFill.opacity(colorScheme == .dark ? 0.09 : 0.07) → Brand.voiceFill.opacity(0))`
  over the top 220 pt. This replaces `Color.accentColor.opacity(0.10)`.
- **`StepDots`:** the current step is an 18 × 6 `Brand.ink` capsule; the others are 6 × 6 at `Color.primary.opacity(0.15)`.
  They animate with `.animation(Motion.reduced ? nil : Motion.standard, value:)`.
- **Step change:** `withAnimation(Motion.reduced ? nil : Motion.emphasized)` (was `.smooth(0.35)`). The token table
  names `emphasized` for "an onboarding step changing".

**Type**
- Welcome title `.display`; step titles `.title` with the header trait.
- Subtitles and the tagline `.body`, secondary.
- Feature titles `.headline`; feature details, notes, the "No key yet?" line, model ids and the Fn hint `.caption`.
- Skip buttons `.body`.
- The status line is caption, in medium weight. This uses the same "weight variant, never another size" pattern as
  `StatusPill`.

**Welcome**
- Outline symbols `mic`, `text.badge.checkmark` and `chevron.left.forwardslash.chevron.right`, in `Brand.ink` at
  `.icon(IconSize.large)`. The copy is unchanged.

**Provider**
- `ProviderTile`, five of them: OpenRouter ("Recommended"), OpenAI, Groq, SiliconFlow, and On-device ("No key").
  - The tile is a plain `Button` on a `RoundedRectangle(10)` filled with `Theme.cardFill`.
  - Not chosen: a `Theme.hairline` 1 pt border. Chosen: a `Brand.ink` 2 pt `strokeBorder`, with the caption in
    `Brand.ink`.
  - The name is `.headline` (up to 2 lines), the caption `.caption` (a no-break space when there's none).
  - All tiles are equally tall: `maxHeight: .infinity` inside an `HStack` with `fixedSize(vertical:)`.
  - Accessibility: the label is "name, caption", and `.accessibilityAddTraits(.isSelected)` is set when chosen.
- **The binding-note row is fixed:** `.white.opacity(0.85)` on the accent slab (old line 394) is gone. Nothing on the
  page is white on the accent any more.
- **On-device as a tile.** A new `@State onDevice`. Choosing it swaps the key card and `ModelSummary` for an
  `OnDeviceCard`, mirroring Windows, which shows no models then either:
  - row 1: `lock.shield`, "On-device", the caption "Free and offline; less accurate than cloud models." (the line that
    sat beside the old button), and a "?" with "Speech is recognised on this Mac; …" (new string);
  - row 2: `arrow.down.circle`, "Speech model", the caption "Built into macOS; downloaded the first time you use it."
    (new string), and the spoken language as the trailing text. That is the model it fetches; "Auto-detect" when no
    language is set.
- **The separate "Use on-device recognition" button is removed.** The footer's prominent button is enabled for
  On-device and runs `Onboarding.useOnDevice(settings)` then `go(.tryIt)`, unchanged.
  - **Label:** with On-device chosen it reads "Use on-device recognition", **as on Windows**; otherwise "Continue". I
    chose platform parity over the spec's literal "Continue" (see Deviations).
- **Link:** "Create one at …" keeps its `arrow.up.right.square` (↗). It is drawn in `Brand.ink` (`foregroundStyle` on
  the label, `.tint(Brand.ink)` on the `Link`), so it no longer depends on the system accent (WO-09).

**Try it**
- Order: header, then the solid large `KeyCaps`, then **the text box**: 140 pt, `.body`, `Radius.banner`, and the focus
  ring `Brand.ink.opacity(0.6)` at 2 pt.
- Then the permission card or the API-key `Banner` (glyph colour `Brand.warning` instead of `.orange`, the neutral
  banner from WO-03), then the status line, then the 🌐 hint in caption.
- Success and failure stay system green and red. `checkLatest` and the timers are unchanged.

**Done**
- `MarkTile(size: 128)`: AppTile's styling (`Logo.tile` fill, 26 % continuous corners, the `black 0.07` hairline, the
  same shadow) with `VoiceBars(size: 128, barColor: Brand.voiceFill, caretColor: Brand.caret, animated: !UISnapshots.active)`
  on it.
- Then the title in `.title`, the subline, and `DictationTips()` (rows, unchanged).

### `windows/src/OpenTypeless/UI/OnboardingWindow.cs` (now strict; no raw `FontSize` / `Ui.Text(…, n)` left)

**Wash and dots**
- **Wash:** `_wash` (220 px) gets a vertical `LinearGradientBrush` from `Brand.Rgb(VoiceFill.Light|Dark, 0.07|0.09)` to
  the same colour at 0. It is chosen by `Brand.ThemeOf(root)` in `RenderWash()`, called on every `Render`. High
  contrast gets no wash.
- **Live theme switch** (the WO-03 review's follow-up): `root.ActualThemeChanged += Render(animated: false)`. The wash,
  the dots, the tiles' ink and the `VoiceBars` brushes are then resolved again.
- **Dots:** four persistent `Border`s. The current one is `Brand.InkBrush`, 18 × 6, radius 3; the others are
  `Tint.Gray` 0.35, 6 × 6.
  - The width animates with a `DoubleAnimation` (`Motion.Standard`, `CubicEase` ease-out, `EnableDependentAnimation`).
  - On `Completed` it hands the width back to the local value. With `Motion.Reduced` the width is set at once.

**Type**
- Titles `TextRole.Title`; the welcome name `Display`.
- Subtitles and the tagline `Body`, secondary. Skip buttons `Body`.
- Feature titles `Headline`; details, notes, the link, the hint, model ids and the AltGr note `Caption`.
- The status line is `Caption` in medium weight.
- The text box drops `FontSize = 14`: the TextBox's own size is 14 px, which is Body.
- The link glyph is `IconSize.Small`.

**Welcome**
- `HomePage.IconTile(glyph, IconSize.Hero, Brand.InkBrush)` (24 px, as the order's Windows line says), replacing
  `Palette.Brush(Tint.Accent)`.

**Provider**
- A new `ProviderTile(name, caption, selected, choose)`, used for all five tiles. It is a `ToggleButton` with
  `IsChecked = selected`, so Narrator reports which tile is chosen.
  - Fill: `CardBackgroundFillColorDefaultBrush`, radius `Radius.Overlay` (8).
  - Border: `CardStrokeColorDefaultBrush` 1 px, or `Brand.InkBrush` 2 px when chosen. The padding gives a pixel back,
    so the text doesn't move.
  - Lightweight styling on the tile re-keys `ToggleButtonBackground/Foreground/BorderBrush{Checked,CheckedPointerOver,CheckedPressed}`
    to the card fill, the primary text and the ink ring, so the checked state is **not** the accent slab.
  - Clicking a chosen tile keeps it checked.
  - The name is `Headline` with `MaxLines = 2` and wraps, rather than clipping. In the WO-01 baseline the de tile
    "Auf dem Gerä" was clipped. The tiles stretch to equal height.
  - The caption is `Caption`, one line, in `Brand.InkBrush` when chosen.
- The behaviour is unchanged: the same `_provider` / `_onDevice` logic, `OnDeviceCard`, `SaveKey`, Paste, and the
  footer label "Use on-device recognition" when On-device is chosen.
- **Link:** the `HyperlinkButton` keeps its `OpenInNew` glyph. `HyperlinkButtonForeground{,PointerOver,Pressed}` are
  re-keyed to `Brand.InkBrush` on the link itself.

**Try it**
- The box comes first: `Height = 140`.
- Then the microphone card, the on-device model `NoticeBar`, or the API-key `NoticeBar` (unchanged). Then the status
  line and the AltGr note.
- `CheckLatest`, `OnModelChanged` and the model notice's updates are unchanged.

**Done**
- `MarkTile(128)`: a `Border` with AppTile's gradient (`Logo.TileTop/TileBottom`), 26 % radius and
  `Brand.Rgb(0x000000, 0.07)` hairline. Its child is
  `VoiceBars { TileSize = 128, BarBrush = Brand.VoiceFillBrush, CaretBrush = Brand.CaretBrush, Animated = !UISnapshots.Active }`.
- Windows' `AppTile` has no shadow, so this has none either.
- Then the header, and `DictationTips.Make()` (rows).

### `windows/src/OpenTypeless/UI/DesignSystem.cs`

Deleted `Palette.BrandStart`, `Palette.BrandEnd`, `Palette.Brand()` and their "Retired" comment (11 lines). Nothing
else is touched.

### `docs/DESIGN.md`

I rewrote the **onboarding** bullet, and only that one:
- the amber wash with its values;
- the ink dots;
- the welcome's type and icons;
- the five tiles with ring selection on both platforms (toggle buttons on Windows);
- the On-device card;
- the box-first try step;
- the mark as the finale.

**Not edited, though now stale:** "Less on the page" (line 279) still says "the onboarding's [icons] in the accent
colour". That line isn't mine (WO-06 owns a clause of it), so I left it. Whoever next edits it should make it "in ink".

### `i18n/strings.json` (appended) and `macos/Sources/TypelessCore/TranslationsJSON.swift` (regenerated)

Two new keys, each with all 7 languages (zh is inline):
- `"Speech is recognised on this Mac; your recordings never leave it. Clean-up still needs a provider; without one, your words go in as spoken."`
  This is the Windows "…on this PC…" string with PC → Mac in every language.
- `"Built into macOS; downloaded the first time you use it."`

## Deviations from the work order

1. **The macOS footer label with On-device chosen** is "Use on-device recognition", not "Continue". This matches
   Windows, which the order says to keep. The string already exists, so nothing goes unused. It is a one-line change
   (`Onboarding.swift`, `footer`) if the Judge prefers "Continue" on both. Windows would then also change, and the key
   would become unused, which needs a deletion in `strings.json`.
2. **The mark's size.** `VoiceBars` lays the mark out in tile units, like `AppTile`. I drew it at the tile's own size
   (128) so the finale is exactly the app icon. `VoiceBars(size: 96)` on a 128 tile would draw a mark 25 % smaller than
   the icon's.
3. **The feature icon size.** macOS uses `IconSize.large` (20 pt SF Symbol); Windows uses `IconSize.Hero` (24 px
   Fluent glyph). Each follows the order's own line for its platform, and the glyphs read about the same size.
4. **The Windows tiles are `ToggleButton`s, not `Button`s.** This exposes the selected state to UI Automation, which
   the spec asks for. Their checked look is re-keyed so it isn't the accent fill.

## Acceptance criteria

| # | Criterion | Status |
|---|---|---|
| 1 | No system blue or violet in `onboarding-*-{1..4}.png`; the wash is a faint warm tint | **Met in code; the PNGs will tell.** The wash and dots are amber and ink, the violet is deleted, and the link and icons are ink. The remaining system-accent surfaces are the prominent buttons, the macOS `SecureField` focus ring and the Windows `TextBox` / `PasswordBox` underline. They are ink on Windows (App.xaml); on macOS they are whatever the asset catalog accent renders off screen (ink, or `#757579` dark after WO-09). |
| 2 | Five tiles on both; OpenRouter selected with a ring; no saturated fill; no separate macOS on-device button | **Met in code.** |
| 3 | A visible solid keycap; the box before the API-key notice | **Met in code.** The keycap is WO-03's solid key, unchanged here. |
| 4 | The mark (amber and crimson) and no green check | **Met in code.** It is drawn finished in snapshots: `!UISnapshots.active` / `!UISnapshots.Active`. |
| 5 | `grep BrandStart\|BrandEnd` in `windows/` empty; both files strict; `test_design_tokens.py` passes | **Met.** |
| 6 | CI green; `dotnet test` and `i18n/check.py` pass | **The Linux part is met** (below). CI not yet run. |
| 7 | zh and de fit: no clipped captions; step 2 fits 580 | **Met by layout arithmetic.** Windows tile names now wrap to two lines instead of clipping. macOS step 2 is shorter than before (the on-device button row is gone). |

## Test results (Linux, this branch)

- `dotnet test windows/tests/TypelessCore.Tests --nologo`: **Passed 535, Skipped 6, Failed 0**.
- `python3 i18n/check.py`: **675 strings, 7 languages, 0 problems**. It regenerated `TranslationsJSON.swift`, which is
  committed.
- `cd scripts/ci && python3 -m unittest discover -p 'test_*.py'`: **53 tests OK**.
- `python3 scripts/ci/test_design_tokens.py`: **13 tests OK**. Both onboarding files are now linted as strict.
- **WinUI C# type check:** every `.cs` in `windows/src/OpenTypeless` was compiled against the Windows App SDK 1.8
  reference assemblies (the scratch project `scratchpad/wincheck07`, the same setup as WO-03 / WO-05 / WO-06).
  CoreCompile produced `Check.dll` with **0 `error CS`**. Only the Windows-only MakePri step fails, as expected.
- **Swift:** it can't be compiled here. `Onboarding.swift` parses with **0 errors** in tree-sitter-swift (a syntax check
  only). I checked every API used against the code already in the module, or against SDK APIs the module already
  uses:
  - `textStyle`, `TextStyle.caption.font().weight(_:)`, `.icon(_:)`, `Space`, `Radius.banner`, `Brand.*`,
    `Theme.cardFill/hairline`, `Logo.tile`;
  - `VoiceBars(size:barColor:caretColor:animated:)`, a memberwise init with `@State private` defaults, like `CardRow`,
    which is already called from other files;
  - `UISnapshots.active`, `HierarchicalShapeStyle.secondary`, `.accessibilityAddTraits(.isSelected)`;
  - `withAnimation(Animation?)`, `onChange(of:initial:)`.

  No new concurrency surface: everything stays in `View` bodies and `@MainActor` code as before.

## Snapshots for the Judge

All of these are from the CI run of this branch. Compare each with the WO-01 run
(`scratchpad/wo01/snapshots-{macos-arm64,macos-x64,windows-x64}/<scenario>/`).

| PNG | Must show |
|---|---|
| `*/{en,zh,de}-{light,dark}/onboarding-*-1.png` | A warm, barely visible tint at the top, not blue and not violet. Sample the top-centre rows: R ≥ G > B. An ink capsule for the first dot, grey dots after it. "OpenTypeless" at 40 (display). Three **ink** feature icons (outline on macOS). |
| `*/*/onboarding-*-2.png` | **Five equal tiles**: OpenRouter, OpenAI, Groq, SiliconFlow (硅基流动 in zh), On-device (设备端 on macOS zh, 本机 on Windows zh). OpenRouter has a **2 pt ink ring**, the card fill, and "Recommended" in ink. No filled slab. macOS: **no "Use on-device recognition" button row**; the key card and model summary are as before. de: "Auf dem Gerät" on one line (macOS) or wrapped onto two (Windows), not clipped; "Ohne Schlüssel" not clipped. |
| `*/*/onboarding-*-3.png` | A solid keycap, then the **140-high text box directly under it**, then the key notice under the box, then the Fn / AltGr hint. Nothing below the footer. |
| `*/*/onboarding-*-4.png` | A 128 white tile with the **amber bars and crimson caret, drawn complete** (sample for amber ≈ `#FFA000` / `#FFB020` and crimson ≈ `#D41239` / `#FF4D6A`). **No green.** Then "You're all set" and the three tip rows. |
| `*-dark/*` | The ring and the caption are near-white ink, readable on the dark card fill. The wash is a faint warm tint, not a muddy band. |

## Risks

- **Swift compile** is the main risk. The likeliest spots are type inference in `ProviderTile`
  (`AnyShapeStyle(HierarchicalShapeStyle.secondary)`, the `accessibilityLabel` `String` overload) and `Text` + `Text`
  concatenation with `.font(TextStyle.caption.font())`. The old code concatenated the same way, but with
  `.system(size:)`.
- **The WinUI lightweight styling** (`ToggleButton…Checked*` and `HyperlinkButtonForeground*` in the controls' own
  `Resources`). If a template resolved one of these differently, the chosen tile could show the accent fill on hover or
  press. At rest it doesn't, because the checked background is overridden. Sample `onboarding-*-2.png` on Windows.
- **The dot width animation** uses a dependent `Width` animation on a 6 px dot, run only on step changes. It is cheap,
  and it is skipped with animation effects off.
- **The macOS accent off screen.** The prominent Continue and the focus rings use the system accent (allowed). If the
  off-screen snapshot ignores the asset catalog, they could still be system blue there. That would be a WO-03 / WO-09
  matter, not this order's colours.
- **macOS try step with both permissions missing** (not the CI state) is about as tall as before: the box is 36 pt
  taller, and the spacing is 2 pt smaller per gap with a smaller Fn hint. It could press on the footer, as the old
  layout already nearly did.

## Expected score effect

As the order estimates, if the snapshots confirm:
- **E6 Onboarding 5.0 → 7.0:** brand wash and dots, ring tiles, a box-first try step, the mark as the finale.
- **G1 +0.5:** On-device is an equal first-class choice on both platforms.
- **I3 +0.5:** the same five tiles and On-device card on both platforms; strict tokens in both files.
- **E1 +0.5:** the retired violet is gone from the code.
