# WO-37 report: the round 9 foundation ("Ember Stage", WO-A)

*Worker, 2026-12-14. Branch `claude/wo-37`, from `claude/evolution-round-9` (`224136d`, which holds WO-36). Both
platforms. No Swift or .NET toolchain here, so nothing was built: CI is the first build. `python3 i18n/check.py` (821
strings, 0 problems), `python3 scripts/ci/test_design_tokens.py` (30 tests) and `(cd scripts/ci && python3 -m unittest
discover -p 'test_*.py')` (102 tests) pass on every commit. Window activation, `SidebarHighlightGuard` and the probe are
untouched.*

Commits: `2766bc0` (split), `c78fc48` (tokens, rows, switches), `9053bf5` (components, masthead slot, canvas, strings),
`04eb7fd` (DESIGN.md), then this report.

## 1. What changed

**The split (macOS, no behaviour change).** `SettingsPages.swift` is gone: `GeneralPage.swift`, `ShortcutPage.swift`,
`StylePage.swift`, `ProvidersPage.swift`, `ModelsPage.swift` hold the pages, `SettingsComponents.swift` the shared
helpers (`FoldRow`, `FoldIndent`, `ProviderPicker`, `OpenRouterHosts`, `HostRow`, `ModelField`, `ModelMenu`,
`AnyPrimitiveButtonStyle`, `DictationRecord.Status` label/colour, `Double.durationLabel`), which lost `private` so the
page files can share them. Checked by comparing the old and new lines as multisets: only the headers and the dropped
`private`s differ. Each new file is `design-tokens: strict` and `design-spacing: strict` and is listed in
`SPACING_STRICT_FILES`.

**Tokens (§5.1), both platforms with markers.** `hue.history` … `hue.models`, `monogram.1` … `monogram.8` (`Hue` on
both), `stage.tint` (both), and macOS-only `surface.canvas`, `surface.card`, `shadow.card`, `switch.on` (now ink in both
modes), `switch.off`, `switch.offKnob`. Type: `hero` 56, `stat` 28, `title3` 15 / 16, macOS `title` 26 → 28. Radii:
`radius.keycapLarge` 10 (both), `radius.hueTileSmall` 5 (macOS). `motion.entranceStagger` 0.04. Rows: `row.inset`
14 / 16, `row.glyph` 20, `row.glyphGap` 10 / 12, `row.minHeight` 44 / 48, `row.minHeightWithSubtitle` 56.
`test_design_tokens.py`: the new required tokens and metrics, `REQUIRED_PLATFORM_TOKENS` (macOS-only list),
`PLATFORM_METRICS` without `text.title`, the hue rules (no hue or monogram within 25° of amber #FFA000 or crimson
#D41239 unless grey; white on each ≥ 4.5:1: they measure 4.67–6.15), the raised-card rule and a stricter switch test.

**Rows lose their tiles.** macOS `RowIcon` draws the 16 pt glyph in a 20 pt frame, no fill; Windows `CardRow`'s glyph
`Border` has no background or corners. `CardRow.TileSide` / `TileGap` stay as aliases of `GlyphSide` / `GlyphGap`
(AppsPage.cs lays out by them).

**macOS cards are raised `surface.card` on `surface.canvas`.** `Theme.cardFill = Surface.card`, `Theme.canvas`,
`Theme.cardBorder` (black 6 % / white 8 %), `Card` adds `shadow.card`; `SettingsDetailView` puts the canvas behind every
page (so the CI pictures show it).

**Must-fix 1: the macOS switch.** `InkSwitchStyle` (DesignSystem.swift) draws the switch itself: ink track with the
`onInk` knob when on, the same in an inactive window, sized by `controlSize` (regular 38 × 22, small 32 × 18, mini
26 × 15), 0.4 opacity when disabled, `accessibilityRepresentation` a plain `Toggle`. `RowSwitch` uses it, and `RowSwitch`
(via `CardRow(isOn:)`) is the only `Toggle` path in the app (checked by grep), so it applies everywhere.

**Must-fix 2: the Windows trailing edge.** `CardRow.Trailing` runs `CardRow.AlignSwitchEdge` on a `ToggleSwitch`
trailing, or on every `ToggleSwitch` in a trailing panel: on `Loaded` / `SizeChanged` it finds the template's track
(`"OuterBorder"`), measures the room after it and sets that as a negative right margin, so a switch's track ends where
buttons and pickers end. It's public: a page that places a switch outside a row can call it (`ModeTile` does).

**Components (§5.2):** in the new `macos/Sources/OpenTypeless/Components.swift` and
`windows/src/OpenTypeless/UI/Components.cs` (both strict), except Windows' `Card.Feature`, which is in `DesignSystem.cs`
beside `Card.Make`. Signatures in §2. The providers' mark now is the shared `Monogram` (neutral: same tile, letter in the
secondary colour, its size now scales with the tile: 12.4 instead of 13 / 14 at 20).

**Masthead slot.** macOS `PageScaffold(masthead: String?)` (both inits): set, a page of cards opens on `Masthead` in the
scroll view (28 below the toolbar, 24 to the first card) instead of the fixed title row, with the page's `accessory` at
its end. Windows `PageBase.MastheadSubtitle` (protected setter): on a page that scrolls, it swaps the title row for
`Masthead.Make(PageId, value, accessory, help)`, 28 from the top and 24 to the first section. No page sets either yet.

**Strings (§5.5).** All 40 in `i18n/strings.json` with ja ko es pt ru fr de, each used by an `L(…)` in the components
(both platforms, same keys): the six masthead lines (`PageHue.subtitle`), History's head (`PageHue.historySubtitle`),
the first-run line and the rest in `UiLines`, the checklist (`SetupChecklist`, `SetupStep`), the modes (`HomeMode`), the
status chip (`MetaChip.readyText` / `needsSetupText`), the capsule picker (`CapsulePicture`), and "Needed for dictation"
(§4.4, the checklist's blocking dot). "Allow Accessibility" is macOS', "Allow keyboard & paste" Windows'. Existing keys
reused: Fix (zh 设置, as Home has it), Grant…, Done, Connected, Recommended, Add app, Default ({0}), Hold to talk,
Clean-up. `TranslationsJSON.swift` regenerated.

**DESIGN.md §UI** rewritten per §5.2: page hues sentence, no row tiles, raised cards on the canvas, the ink switch and the
Windows trailing edge, a new "Masthead and hero card" bullet (with the other components), the nine-style type ramp, the
new tokens, radii and `entranceStagger`; "Less on the page" kept. The Providers heading points at `ProvidersPage.swift`.

## 2. Component APIs, as later orders call them

macOS (SwiftUI; `Components.swift` unless noted):

```swift
enum PageHue {
    static func hex(_ page: SettingsPage) -> UInt32?          // nil for .home
    static func color(_ page: SettingsPage) -> Color          // ink for .home
    static func symbol(_ page: SettingsPage) -> String        // "clock.arrow.circlepath", "gearshape.fill", "keyboard.fill",
                                                              // "character.book.closed.fill", "square.grid.2x2.fill", "key.fill", "cpu.fill"
    static func subtitle(_ page: SettingsPage) -> String      // "" for .home and .history
    static func historySubtitle(count: String, size: String) -> String
}
enum HueTileSize { case sidebar, masthead }                    // 20 / r5 / glyph 12;  52 / Radius.card / glyph 26
HueTile(page: SettingsPage, size: HueTileSize = .masthead)     // cached NSImage (HueTileImages), AppTile for .home
Masthead(page:, subtitle:, help: String? = nil) { trailing }   // + init(page:subtitle:help:) with no trailing
MastheadMetrics.height (96), .tileSide (52)
PageScaffold(page:, …, cards:, masthead: String? = nil, accessory:, content:)   // SettingsWindow.swift
FeatureCard(title: String? = nil) { content }                 // FeatureCardMetrics.padding = 20
FigureRuns.split(_ text: String) -> [(text: String, isNumber: Bool)]
FigureText(value: String, style: TextStyle = .stat)            // .hero / .stat; TextStyle.unitFont for the units
StatTile(label:, value:, trend: String? = nil, help: String? = nil) { accessory }   // + init without accessory; 104 tall
ModeTile(title:, caption:, page:, symbol: String? = nil, isOn: Binding<Bool>, style: ModeTileStyle = .regular, open: () -> Void)
enum ModeTileStyle { case regular /*72*/, compact /*56*/ }
enum HomeMode: CaseIterable { translate, editSelection, livePreview, learnStyle }   // .title .fixedCaption .page .symbol; HomeMode.sectionTitle
KeyCapLarge(text: String, detail: String? = nil, state: KeyCapState = .idle)        // 72 × 64; KeyCapState: idle, selected, pressed
Chord(keys: [String], result: String? = nil)
Monogram(letters: String, hue: UInt32? = nil, size: CGFloat = RowMetrics.iconSide)
Monogram.hue(for id: String) -> UInt32                         // FNV-1a over UTF-8, same index as Windows
Monogram.letters(_ name: String, count: Int = 1) -> String
MetaChip(text: String, symbol: String? = nil, symbolColor: Color? = nil)            // MetaChip.readyText(key:), .needsSetupText
FloatingActionBar { buttons }                                  // GlassEffectContainer + .buttonStyle(.glass)
enum SetupStep: CaseIterable { apiKey, microphone, accessibility, firstDictation }  // .title, .actionTitle
SetupChecklist(items: [SetupChecklist.Item])
SetupChecklist.Item(id: String, title: String, state: SetupChecklist.StepState, actionTitle: String? = nil, action: (() -> Void)? = nil)
SetupChecklist.StepState { done, blocking, todo }; SetupChecklist.progressText(done:total:)
ProgressRing(fraction: Double)                                 // 20 pt
enum CapsulePicture: CaseIterable { bottom, top, nearText }    // .title
PicturePicker<Value: Hashable>(selection: Binding<Value>, options: [PicturePicker<Value>.Option])
PicturePicker.Option(value: Value, picture: CapsulePicture, title: String? = nil)
UiLines.pipelineVoice / pipelineCursor / addProvider / failing / connectedCount(_:) / openSourceLicence /
       firstRunLine / vocabularyEmpty / aiCleanUp / openSourceShort / strengthSampleRaw / strengthSampleLight / strengthSamplePolished
InkSwitchStyle()                                               // DesignSystem.swift; .controlSize(.mini) on a mode tile
```

Windows (WinUI; `UI/Components.cs` unless noted):

```csharp
PageHue.Rgb(SettingsPage) -> uint?; PageHue.Of(SettingsPage) -> Color; PageHue.Brush(SettingsPage) -> Brush (ButtonText in high contrast)
PageHue.Glyph(SettingsPage) -> string     // Glyphs.History, Settings, Keyboard, Dictionary, AllApps, Key, Component; Home for Home
PageHue.Subtitle(SettingsPage) -> string; PageHue.HistorySubtitle(string count, string size)
new HueTile(SettingsPage page, double side = HueTile.MastheadSide /*52*/)   // UserControl; masthead only
Masthead.Make(SettingsPage page, string subtitle, UIElement? trailing = null, string? help = null) -> FrameworkElement; Masthead.Height = 96
PageBase.MastheadSubtitle { protected set; }                   // SettingsPage.cs; the page's Accessory moves into it
Card.Feature(UIElement child, string? title = null) -> Border   // DesignSystem.cs; Card.FeaturePadding = 20
FigureRuns.Split(string) -> IReadOnlyList<(string Text, bool IsNumber)>
FigureRuns.Text(string value, TextRole role = TextRole.Stat) -> TextBlock; FigureRuns.Fill(TextBlock, string, TextRole); FigureRuns.UnitSize(TextRole)
new StatTile(string label, string value, string? trend = null, UIElement? accessory = null, string? help = null)  // .Value, .Trend setters
new ModeTile(string title, string caption, SettingsPage page, Action open, string? glyph = null, bool compact = false)
    // .Switch (ToggleSwitch: set IsOn, handle Toggled), .Caption setter
enum HomeMode { Translate, EditSelection, LivePreview, LearnStyle }; HomeModes.All, .SectionTitle; extensions Title(), FixedCaption(), Page(), Glyph()
new KeyCapLarge(string text, string? detail = null, KeyCapState state = KeyCapState.Idle)   // .State .Text .Detail
new Chord(IReadOnlyList<string> keys, string? result = null)
Monogram.Make(string letters, uint? hue = null, double size = CardRow.GlyphSide) -> Border
Monogram.Hue(string id) -> uint; Monogram.Letters(string name, int count = 1) -> string
new MetaChip(string text, string? glyph = null, Brush? glyphBrush = null)   // .Text, .SetGlyph(glyph, brush); MetaChip.ReadyText(key), .NeedsSetupText
FloatingActionBar.Make(IEnumerable<ICommandBarElement> commands) -> Border
enum SetupStep { ApiKey, Microphone, Accessibility, FirstDictation }; SetupSteps: Title(), ActionTitle()
new SetupChecklist(IReadOnlyList<SetupChecklist.Item> items)
SetupChecklist.Item(string Id, string Title, SetupChecklist.StepState State, string? ActionTitle = null, Action? Action = null)  // record
enum CapsulePicture { Bottom, Top, NearText }; CapsulePictures.Title()
new PicturePicker(IReadOnlyList<CapsulePicture> pictures, int selected, string name, IReadOnlyList<string>? titles = null)
    // .SelectedIndex, event EventHandler<int> Picked
UiLines.PipelineVoice … StrengthSamplePolished (same names, PascalCase)
CardRow.AlignSwitchEdge(ToggleSwitch)                          // DesignSystem.cs
```

Notes for the phase-B orders:

- **The sidebar (WO-38)** wants `HueTile(page:, size: .sidebar)` on macOS and a `FontIcon` with `PageHue.Glyph` /
  `PageHue.Brush` on Windows; `SettingsPage.symbol` / `SettingsPageInfo.Glyph` are unchanged.
- **Inside `AppsPage`** (Windows), `Monogram(…)` is the page's own method `AppsPage.Monogram(string)`; call the shared
  one as `OpenTypeless.UI.Monogram.Make(…)` there, or replace the page's method. macOS `AppMonogram` is still the
  Apps page's own (it draws the letter in primary ink); WO-41 can replace it with `Monogram`.
- **`ModeTile`'s switch is the setting**: bind it to the same `@Published` / settings property its row uses, and pass
  `open: { navigation.land(on: SettingsAnchor(page:section:row:)) }` (macOS) or an `Action` calling the window's
  landing (Windows).
- A row's text inset is now 44 pt / 48 px: views that lined up with the old 50 / 56 inset by hand (Models' fold rows,
  provider cards) follow `RowMetrics.textInset` / `CardRow.TextInsetWithIcon` already, but anything with a literal should
  be checked in the pictures.

## 3. Build risks (CI is the first compiler)

macOS:

- `.buttonStyle(.glass)` in `FloatingActionBar` (macOS 26 `GlassButtonStyle`; the target is macOS 26, and `HUD.swift`
  already uses `GlassEffectContainer` / `.glassEffect`). Fallback if it fails: `.glassEffect(.regular, in: .capsule)` on
  the `HStack`.
- `InkSwitch`: `configuration.isOn.toggle()` (nonmutating set) and `configuration.$isOn` in `accessibilityRepresentation`.
- `HueTileImages.draw` is `nonisolated` and builds an `NSImage(size:flipped:drawingHandler:)` capturing an `NSColor`;
  in Swift 5 mode a Sendable warning at most. `NSImage.SymbolConfiguration(paletteColors:)`, `NSGradient.draw(in:angle:)`.
- `AnyShapeStyle(.secondary)`, `HierarchicalShapeStyle.secondary/.primary` in ternaries, `Circle().strokeBorder(.tertiary,
  lineWidth:)`, `.accessibilityAddTraits(cond ? .isSelected : [])`.
- `PicturePicker` nests `Option` and a private `Thumbnail` view inside a generic struct.
- `Monogram` has an instance `letters` and a static `letters(_:count:)` (allowed; different namespaces).

Windows:

- `ProgressRing { IsIndeterminate = false, Minimum, Maximum, Value }` (determinate ring, WinUI 3), `UIElement.Shadow =
  new ThemeShadow()` with `Translation = new Vector3(0, 0, 16)`, `CommandBarOverflowButtonVisibility.Collapsed`,
  `AutomationProperties.SetHeadingLevel` / `SetHelpText` / `SetPositionInSet`.
- `Run.FontSize` / `FontWeight` / `Foreground` in `FigureRuns.Fill`; `List<T>[^1]`.
- `PicturePicker` loads a `ControlTemplate` with `XamlReader.Load`, as the onboarding's tiles do.
- `AlignSwitchEdge` relies on the template part `"OuterBorder"`; if a future WinUI renames it, the switch is simply left
  as it was (no exception).
- The method `Monogram.Hue(string)` shares its name with the `Hue` class; inside `Monogram` the class is written
  `OpenTypeless.UI.Hue`.

## 4. Edits outside the order's files (tiny, all on purpose)

- `SettingsWindow.swift`: `SettingsDetailView` gets `.background(Theme.canvas)` (the order's "detail background becomes
  `surface.canvas`"), and `PageScaffold` gains `masthead:` (the order's masthead slot). Nothing near activation, the
  sidebar or the probe.
- `AppsPage.swift`: one comment now names `Monogram`, Components.swift, instead of the removed `ProviderMark`.
- `windows/.../UI/SettingsPage.cs`: `PageBase` keeps its header, stack and help in fields and gains `MastheadSubtitle`.
- `windows/.../UI/Pages/ProvidersPage.cs`: `Mark(id)` is now `Monogram.Make(Monogram.Letters(…))` with its old margin
  (`MarkLetter` removed); macOS `ProviderMark` removed for `Monogram` the same way (the "Monogram moved to shared" item).

## 5. Left out, or for later orders

- No page opts into the masthead, `FeatureCard`, the tiles or the checklist yet (as ordered); the pages look as before
  except rows without tiles, the switches, the macOS canvas and cards, and the providers' marks (same tile, letter now
  12.4 rather than 13 / 14).
- No debug-only gallery of the components (the order said "if cheap"; without a toolchain it would be unchecked code).
- The sidebar's 20 pt hue tile exists (`HueTileSize.sidebar`) but the sidebar doesn't use it (WO-38's).
- Strings: every §5.5 line is in. Later orders that need words beyond §5.5 (e.g. the stat tiles' labels, chord captions
  such as "→ English", History's selection bar's buttons) must add them with their translations themselves.
