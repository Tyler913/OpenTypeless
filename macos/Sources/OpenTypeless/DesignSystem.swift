import AppKit
import SwiftUI
import TypelessCore

// design-tokens: strict
//
// The design tokens ("Ink & Ember", docs/DESIGN.md §UI) and the building blocks made from them. Every surface takes its
// colours, text styles, spacing, radii and motion from here; Windows has the same tokens with the same values in
// windows/src/OpenTypeless/UI/DesignSystem.cs, and scripts/ci/test_design_tokens.py keeps the two equal:
//   • a line defining a colour token ends in `// token: <name>` and writes its colours as 0xRRGGBB literals;
//   • in a file marked `design-tokens: strict` (this one), a raw `.system(size:` needs `token-exempt` on its line.

// MARK: - Colour

extension Color {
    /// An sRGB colour from 0xRRGGBB.
    init(hex: UInt32, opacity: Double = 1) {
        self.init(.sRGB, red: Double(hex >> 16 & 0xFF) / 255, green: Double(hex >> 8 & 0xFF) / 255,
                  blue: Double(hex & 0xFF) / 255, opacity: opacity)
    }

    /// A colour that follows the appearance: `light` in Light mode, `dark` in Dark mode (each 0xRRGGBB).
    static func dynamic(light: UInt32, dark: UInt32, lightOpacity: Double = 1, darkOpacity: Double = 1) -> Color {
        Color(nsColor: NSColor(name: nil) { appearance in
            let isDark = appearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
            return NSColor.fromHex(isDark ? dark : light, alpha: isDark ? darkOpacity : lightOpacity)
        })
    }
}

extension NSColor {
    /// An sRGB colour from 0xRRGGBB.
    static func fromHex(_ hex: UInt32, alpha: Double = 1) -> NSColor {
        NSColor(srgbRed: CGFloat(hex >> 16 & 0xFF) / 255, green: CGFloat(hex >> 8 & 0xFF) / 255,
                blue: CGFloat(hex & 0xFF) / 255, alpha: CGFloat(alpha))
    }
}

/// The brand's colour roles. Colour means state, and the brand owns two states: amber is the voice (recording), crimson
/// is the caret (text landing). Ink is everything at rest. Switches, default buttons and focus take the user's system
/// accent (4.3: the app sets none). Errors stay the system red, success the system green.
enum Brand {
    /// Everything at rest: the app's own selection, fills, focus, step dots and brand-neutral icons. On Windows it is also
    /// the system accent.
    static let ink = Color.dynamic(light: 0x2C2C30, dark: 0xE6E6EA) // token: ink
    /// Text and glyphs on an `ink` fill.
    static let onInk = Color.dynamic(light: 0xFFFFFF, dark: 0x141416) // token: onInk
    /// Amber text and icons on the page background (4.7:1 on white).
    static let voice = Color.dynamic(light: 0xA86400, dark: 0xFFB020) // token: voice
    /// Amber fills: the heatmap, level bars, the recording state, the onboarding wash.
    static let voiceFill = Color.dynamic(light: 0xFFA000, dark: 0xFFB020) // token: voiceFill
    /// The heatmap's in-between levels (1–3; level 4 is `voiceFill`) and the 30-day chart's past days (`heat2`). Opaque,
    /// so that in Dark mode they stay amber: `voiceFill` faded over the grey card lost its saturation and read as brown.
    /// Light: what `voiceFill` at 30, 50 and 75 % made on the light card. Dark: a ramp from ember (redder and darker) up
    /// toward `voiceFill`, every level at hue 30–42° and HSV saturation at least 0.85, level 1 at least 1.8:1 on the
    /// card and each level at least 1.3:1 above the one before (scripts/ci/test_design_tokens.py checks it).
    static let heat1 = Color.dynamic(light: 0xFADEAE, dark: 0xA75C0D) // token: heat.1
    static let heat2 = Color.dynamic(light: 0xFBCC7C, dark: 0xC07613) // token: heat.2
    static let heat3 = Color.dynamic(light: 0xFEB63E, dark: 0xDB931A) // token: heat.3
    /// Crimson: "text lands here", the processing ring, the Home hero rule.
    static let caret = Color.dynamic(light: 0xD41239, dark: 0xFF4D6A) // token: caret
    /// The setup-warning dot, and the triangle's tint where the system symbol isn't multicolor.
    static let warning = Color.dynamic(light: 0x8A6700, dark: 0xFFD60A) // token: warning
    /// The soft selection: the selected sidebar row and search result, and the row a search or a Fix lands on. Ink at 8 %
    /// in Light mode; white at 16 % in Dark mode (on the dark sidebar, #141414, white at 10 % came to only #2C2C2C, a step
    /// the eye barely finds; 16 % gives about #3A3A3A).
    static let selection = Color.dynamic(light: 0x2C2C30, dark: 0xFFFFFF, lightOpacity: 0.08, darkOpacity: 0.16) // token: selection.soft
    /// The neutral tile under a settings row's icon (`RowIcon`, WO-32): ink at 7 % in Light mode, white at 10 % in Dark,
    /// a step off the card so the icon has a place of its own without colour (colour still means state).
    static let tile = Color.dynamic(light: 0x2C2C30, dark: 0xFFFFFF, lightOpacity: 0.07, darkOpacity: 0.10) // token: tile
    /// The stage's wash (round 9, "Ember Stage"): `voiceFill` faint, the top-left of Home's stage band and the onboarding.
    static let stageTint = Color.dynamic(light: 0xFFA000, dark: 0xFFB020, lightOpacity: 0.10, darkOpacity: 0.14) // token: stage.tint
}

/// The page hues (round 9, `PageHue`): one colour per settings page, the same in Light and Dark mode, as System Settings
/// keeps its tiles. They appear only in the sidebar, a page's masthead tile and Home's mode tiles (as a glyph tint):
/// amber, crimson and the warning yellow stay the only state colours. None lies within 25° of amber or crimson (greys
/// aside), and white on each is at least 4.5:1 (scripts/ci/test_design_tokens.py). Raw 0xRRGGBB, for the cached tile
/// images; `PageHue.color` gives the `Color`.
enum Hue {
    static let history: UInt32 = 0x5A6B8F // token: hue.history
    static let general: UInt32 = 0x6B6B70 // token: hue.general
    static let shortcut: UInt32 = 0x5B57D1 // token: hue.shortcut
    static let style: UInt32 = 0x0B7F80 // token: hue.style
    static let apps: UInt32 = 0x8A55D6 // token: hue.apps
    static let providers: UInt32 = 0x2A8055 // token: hue.providers
    static let models: UInt32 = 0x2D6CD8 // token: hue.models
    /// Recording & text (WO-100): a magenta well clear of amber and crimson.
    static let recording: UInt32 = 0xA2479B // token: hue.recording

    /// The muted hues of a provider's or an app's `Monogram`, by `Monogram.hue(for:)`. The same rules as the page hues.
    static let monogram1: UInt32 = 0x3A76BC // token: monogram.1
    static let monogram2: UInt32 = 0x7A5CC9 // token: monogram.2
    static let monogram3: UInt32 = 0x2A8264 // token: monogram.3
    static let monogram4: UInt32 = 0x46728E // token: monogram.4
    static let monogram5: UInt32 = 0x4F6D7A // token: monogram.5
    static let monogram6: UInt32 = 0x9C4F96 // token: monogram.6
    static let monogram7: UInt32 = 0x5E7D2E // token: monogram.7
    static let monogram8: UInt32 = 0x3F5FA8 // token: monogram.8
    static let monograms: [UInt32] = [monogram1, monogram2, monogram3, monogram4, monogram5, monogram6, monogram7, monogram8]
}

/// The page hues lifted for a glyph on a dark surface (round 9b judge, "a Dark hue ramp"): a page hue is a tile's fill,
/// dark enough to carry white, so as a glyph on a dark card it sank to 2–3:1. Each keeps its hue's angle (within 5°) and
/// stands at least 4.5:1 on the dark card and 3:1 on an "on" mode tile (scripts/ci/test_design_tokens.py). Glyphs only,
/// in Dark mode only: a tile's fill and a glyph in Light keep the hue itself (`Hue`). Windows has the same values.
enum HueGlyph {
    static let history: UInt32 = 0x96A3BD // token: hue.history.dark
    static let general: UInt32 = 0xA2A2A6 // token: hue.general.dark
    static let shortcut: UInt32 = 0x9D9BE3 // token: hue.shortcut.dark
    static let style: UInt32 = 0x2AB4B5 // token: hue.style.dark
    static let apps: UInt32 = 0xB493E5 // token: hue.apps.dark
    static let providers: UInt32 = 0x3CB779 // token: hue.providers.dark
    static let models: UInt32 = 0x7FA3E1 // token: hue.models.dark
    static let recording: UInt32 = 0xD58ACF // token: hue.recording.dark

    /// A page hue's lifted twin; a colour that isn't a page hue is its own.
    static func dark(_ hue: UInt32) -> UInt32 {
        switch hue {
        case Hue.history: return history
        case Hue.general: return general
        case Hue.shortcut: return shortcut
        case Hue.style: return style
        case Hue.apps: return apps
        case Hue.providers: return providers
        case Hue.models: return models
        case Hue.recording: return recording
        default: return hue
        }
    }

    /// A page's glyph colour: its hue in Light mode, the lifted hue in Dark mode; ink for Home.
    /// 4.1: ink for every page. The menu-bar panel tinted each mode's glyph in its own colour, and a rainbow of icons was
    /// one of the first things that made the app look generated.
    static func color(_ page: SettingsPage) -> Color { Brand.ink }
}

/// The surfaces of the settings window (round 9, macOS only): the detail area is `canvas`, every card `card` with a
/// hairline (`Theme.cardBorder`) and, in Light mode only, `shadow`, so a card is raised off the page as on Windows,
/// where the system's card brushes on Mica already do this.
enum Surface {
    static let canvas = Color.dynamic(light: 0xF6F6F7, dark: 0x1C1C1E) // token: surface.canvas
    // 4.3: the canvas itself; a card is only its hairline.
    static let card = Color.dynamic(light: 0xF6F6F7, dark: 0x1C1C1E) // token: surface.card
    /// The settings sidebar (WO-43): opaque and a step dimmer than the canvas, as Linear's sidebar, in place of the
    /// system's Liquid Glass panel, whose material changed with the window's key state and what lay under it, so the
    /// sidebar flashed dark and grey as the window opened from the menu-bar panel. In Light a single step under the
    /// canvas (round 9b judge: #E9E9EC made a third grey beside the canvas and the white cards).
    /// 4.5 (judge: "everything is grey"): a clear step under the page, as the system's sidebar stands off its window's
    /// content; as far as the quiet text on its chip and its soft selection still reads 4.5:1.
    static let sidebar = Color.dynamic(light: 0xEDEDEF, dark: 0x0F0F11) // token: surface.sidebar
    /// A card's shadow: black at 5 %, 1 pt down, 3 pt blur; none in Dark mode.
    static let shadow = Color.dynamic(light: 0x000000, dark: 0x000000, lightOpacity: 0.0, darkOpacity: 0.0) // token: shadow.card
}

/// The quiet sheet (round 11, docs/evolution/research/design-direction-round11.md §3): the colours of every settings page
/// (General, Shortcut, Vocabulary & Style, Apps, Providers, Models). A flat page with no cards: a plain title, quiet
/// section labels, rows between hairlines, a control at each row's end. Home, the sidebar, the capsule and the onboarding
/// keep their own colours. The shared building blocks (`CardSection`, `CardRow`, `CardDivider`, `Card`, `Banner`, the
/// switch and `SheetButtonStyle`) take these whenever they are on a sheet (`\.settingsCards`, set by `PageScaffold`).
enum Sheet {
    /// The page behind the sections.
    static let page = Color.dynamic(light: 0xF6F6F5, dark: 0x19191A) // token: sheet.page
    /// A section's panel (3.0): the rounded group its rows stand in, a step off the page. It stands by light (4.0,
    /// `CardSurface`), with no outline; `panelBorder` is for what floats over a page and a mark's tile. Windows keeps it round
    /// its panels too, where the system draws so soft a shadow too faint on some screens.
    /// 4.3: the page itself, held by `panelBorder` alone.
    static let panel = Color.dynamic(light: 0xF6F6F5, dark: 0x19191A) // token: sheet.panel
    static let panelBorder = Color.dynamic(light: 0xE2E2DF, dark: 0x303030) // token: sheet.panelBorder
    /// The light round a card (4.0): half a point of it outside the card in Light mode, over `shadow.card`; one in Dark, which
    /// has no shadow. macOS only.
    static let lift = Color.dynamic(light: 0x000000, dark: 0xFFFFFF, lightOpacity: 0.0, darkOpacity: 0.0) // token: card.lift
    /// The 1 px line on top of every row (and under a section's label, the first row's line).
    static let hairline = Color.dynamic(light: 0xE5E5E2, dark: 0x2B2B2B) // token: sheet.hairline
    /// A row's title, a control's value.
    static let primary = Color.dynamic(light: 0x1C1C1C, dark: 0xEDEDED) // token: sheet.primary
    /// A section's label, a row's description, a status value ("✓ Allowed"), a link-like action: the quiet text of the
    /// whole app (WO-192; the system's own is about 3.9:1 on white), at least 4.5:1 on every ground it stands on
    /// (test_design_tokens.py). `.secondary` is this one too on a sheet page and in History, which set it as theirs.
    /// `.tertiary` is for glyphs, separators and placeholders only.
    static let secondary = Color.dynamic(light: 0x626262, dark: 0xA9A9A9) // token: sheet.secondary
    /// The fill of a pop-up, a button and a field (4.3): a step off the panel, inside a `panelBorder` line (`ControlSurface`).
    static let controlFill = Color.dynamic(light: 0xF8F8F7, dark: 0x2A2A2A) // token: sheet.controlFill
    static let controlFillHover = Color.dynamic(light: 0xEEEEEC, dark: 0x2E2E2E) // token: sheet.controlFillHover
    /// A prominent button, a focus ring, a meter: the user's system accent (4.3; was ink, then a calm green before that).
    static let accent = Color.accentColor
    /// Text on an `accent` fill: white, as AppKit draws it on the accent.
    static let onAccent = Color.white
    /// A text link (`SheetLinkButtonStyle`, 4.5): AppKit's link colour, which reads 4.5:1 where the accent itself may not.
    static let link = Color(nsColor: .linkColor)
    /// An "off" switch: a neutral track and knob.
    static let switchOff = Color.dynamic(light: 0xDCDCD9, dark: 0x3A3A3A) // token: sheet.switchOff
    static let switchOffKnob = Color.dynamic(light: 0xFFFFFF, dark: 0x9A9A9A) // token: sheet.switchOffKnob
    /// A segmented control (4.6): a neutral track, the chosen segment a raised neutral fill, as AppKit's (was the accent).
    static let segmentTrack = Color.dynamic(light: 0xE9E9E7, dark: 0x2A2A2A) // token: sheet.segmentTrack
    static let segmentThumb = Color.dynamic(light: 0xFFFFFF, dark: 0x4A4A4A) // token: sheet.segmentThumb

    /// The page's column: centred, at most this wide, `padding` in from the detail area's sides.
    static let columnMax: CGFloat = 960 // metric: sheet.columnMax
    static let padding: CGFloat = 24 // metric: sheet.padding
    /// Two columns from this content width up (`SheetColumns`), `gutter` apart; one column of at most `singleColumnMax`
    /// below it, which is also how wide a page of one column gets.
    static let twoColumnsFrom: CGFloat = 820 // metric: sheet.twoColumnsFrom
    static let gutter: CGFloat = 24 // metric: sheet.gutter
    static let singleColumnMax: CGFloat = 680 // metric: sheet.singleColumnMax
    /// A page laid out in one column (WO-101, `PageLayout.single`): at most this wide, centred in the frame, its bounded
    /// lists at full width. A two-column page below `twoColumnsFrom` keeps `singleColumnMax`.
    /// The most a two-column page's taller column may be of its shorter at the size the window opens at (WO-101,
    /// check_snapshots.py's layout check). As Windows.
    static let columnRatioMax: CGFloat = 2.5
    /// The title: 12 under the toolbar, 12 above the first section (4.6: was 24). Sections are 24 apart in a column (`Space.xl`).
    static let titleTop: CGFloat = 12 // metric: sheet.titleTop
    static let titleBottom: CGFloat = 12 // metric: sheet.titleBottom
    /// Between a section's label and its first row's hairline.
    static let labelGap: CGFloat = 8 // metric: sheet.labelGap
    /// How far a folded group's rows are set in (`FoldRow`).
    static let foldIndent: CGFloat = 16 // metric: sheet.foldIndent
    /// A pop-up's, a button's and a field's height and corners.
    static let controlHeight: CGFloat = 28 // metric: sheet.controlHeight
    static let controlRadius: CGFloat = 5 // metric: sheet.controlRadius
    /// Between two controls at a row's end.
    static let controlGap: CGFloat = 10 // metric: sheet.controlGap
    /// The switch: 28 × 16, a 12 pt knob 2 in from the track's edge.
    static let switchWidth: CGFloat = 36 // metric: sheet.switchWidth
    static let switchHeight: CGFloat = 20 // metric: sheet.switchHeight
    static let switchKnob: CGFloat = 16 // metric: sheet.switchKnob
    /// A section's panel (3.0): its corners, and how far its rows are set in from its edges (their hairlines too).
    static let panelRadius: CGFloat = 6 // metric: sheet.panelRadius
    static let panelInset: CGFloat = 14 // metric: sheet.panelInset
}

/// The capsule's colours: fixed, the same in Light and Dark mode, since the capsule is always a dark object.
enum HUDColors {
    static let fill = Color(hex: 0x18181B, opacity: 0.94) // token: hud.fill
    static let stroke = Color(hex: 0xFFFFFF, opacity: 0.10) // token: hud.stroke
    static let text = Color(hex: 0xFFFFFF, opacity: 0.92) // token: hud.text
    static let textSecondary = Color(hex: 0xFFFFFF, opacity: 0.60) // token: hud.textSecondary
    static let control = Color(hex: 0xFFFFFF, opacity: 0.14) // token: hud.control
    static let voice = Color(hex: 0xFFB020) // token: hud.voice
    static let caret = Color(hex: 0xFF3B5C) // token: hud.caret
    static let warning = Color(hex: 0xFFD60A) // token: hud.warning
    static let danger = Color(hex: 0xFF453A) // token: hud.danger
}

/// A solid keyboard key: a face, a hairline round it and a lip under it.
enum KeyCapColors {
    static let face = Color.dynamic(light: 0xFFFFFF, dark: 0x3A3A3E) // token: keycap.face
    // 4.4b: the outline alone is the key's edge now (no lip), so a step stronger.
    static let border = Color.dynamic(light: 0x000000, dark: 0xFFFFFF, lightOpacity: 0.22, darkOpacity: 0.18) // token: keycap.border
    static let lip = Color.dynamic(light: 0x000000, dark: 0x000000, lightOpacity: 0.18, darkOpacity: 0.45) // token: keycap.lip
}

// MARK: - Type

/// The text styles, plus one size for reading; nothing else. Colour is separate: add `.foregroundStyle(Sheet.secondary)`.
/// Old sizes map as 9–11.5 → caption; 12–12.5 → caption if secondary, else body; 13–14 → body (headline if bold);
/// 15–16 → body (reading for editors); 17–22 → title2; 24–32 → title; 36–40 → display.
enum TextStyle {
    /// 24 pt regular, tabular: the one hero figure of Home's stage band (4.4: was 32 semibold, a dashboard's number).
    case hero
    /// 40 pt semibold Rounded: one hero figure per screen, the onboarding title.
    case display
    /// 22 pt semibold: page titles (the masthead), the Home headline, onboarding step titles (4.3: was 28 bold).
    case title
    /// 17 pt regular, tabular: a figure under its label (Home's 2 × 2 figures; 4.5: was 20 beside its row).
    case stat
    /// 20 pt semibold: secondary figures, the History detail heading.
    case title2
    /// 15 pt semibold: a card's title (`FeatureCard`), a provider's or an app's name, the sidebar's app name.
    case title3
    /// 13 pt semibold: section titles, row titles that need weight, buttons in cards.
    case headline
    /// 13 pt: rows, list text, popover text.
    case body
    /// 11 pt: sublines, timestamps, legends, footers.
    case caption
    /// 15 pt with 6 pt between lines: long text people read (the History detail, the Scratchpad editor).
    case reading
    /// 17 pt with 8 pt between lines: what you get, on the stage (4.0, `Stage`), the largest running text in the app.
    case stage
    /// 17 pt semibold, tight: a page's plain title on its sheet (4.6: was 22, 28 before 4.3; Windows 17 px).
    case pageTitle
    /// 14 pt: a row's title on a settings page (3.0; Windows' `RowTitle`, 14 px), a step over `body` so a page of
    /// settings reads without leaning in.
    case rowTitle
    /// 13 pt semibold: a section's label over its panel, in the secondary colour (3.0).
    case sectionLabel
    /// 12 pt: a row's short description under its title on a sheet (round 11), a link-like action.
    case detail

    var size: CGFloat {
        switch self {
        case .hero: return 24 // metric: text.hero
        case .display: return 40 // metric: text.display
        case .title: return 22 // metric: text.title
        case .stat: return 17 // metric: text.stat
        case .title2: return 20 // metric: text.title2
        case .title3: return 15 // metric: text.title3
        case .headline, .body: return 13 // metric: text.headline, text.body
        case .caption: return 11 // metric: text.caption
        case .reading: return 15 // metric: text.reading
        case .stage: return 17 // metric: text.stage
        case .pageTitle: return 17 // metric: text.pageTitle
        case .rowTitle: return 14 // metric: text.rowTitle
        case .sectionLabel: return 13 // metric: text.sectionLabel
        case .detail: return 12 // metric: text.detail
        }
    }

    var weight: Font.Weight {
        switch self {
        // 4.3: no bold anywhere; a Mac window's title weight.
        case .display, .title, .title2, .title3, .headline, .pageTitle, .sectionLabel: return .semibold
        // 4.4: the figures regular, so Home reads as a page, not a dashboard.
        case .hero, .stat, .body, .caption, .reading, .stage, .detail, .rowTitle: return .regular
        }
    }

    /// The font. `numeric` gives tabular digits, and for `title2` the Rounded design (`display` is always Rounded, `hero`
    /// and `stat` always Rounded and tabular).
    func font(numeric: Bool = false) -> Font {
        // 4.1: figures in the plain system face, not Rounded (a giant rounded number read like a fitness app's mock-up).
        let figure = self == .hero || self == .stat
        let rounded = self == .display || (numeric && self == .title2)
        let font = Font.system(size: size, weight: weight, design: rounded ? .rounded : .default) // token-exempt: definition
        return numeric || figure ? font.monospacedDigit() : font
    }

    /// The font of the unit words beside a figure in this style ("h", "min", "小时", "wpm"): half its size, regular, so
    /// "9 h 24 min" reads as Apple Fitness sets it (`FigureText`). `hero` takes `title3`'s size, `stat` `body`'s.
    var unitFont: Font {
        let unit: CGFloat = self == .hero ? TextStyle.title3.size : self == .stat ? TextStyle.body.size : TextStyle.body.size
        return Font.system(size: unit, weight: .regular) // token-exempt: definition
    }
}

extension View {
    /// Sets the text style: its font, and for `reading` and `stage` its line spacing, for `display` its tracking.
    func textStyle(_ style: TextStyle, numeric: Bool = false) -> some View {
        modifier(TextStyleModifier(style: style, numeric: numeric))
    }
}

private struct TextStyleModifier: ViewModifier {
    let style: TextStyle
    let numeric: Bool

    @ViewBuilder func body(content: Content) -> some View {
        switch style {
        case .reading: content.font(style.font(numeric: numeric)).lineSpacing(6)
        case .stage: content.font(style.font(numeric: numeric)).lineSpacing(Space.s)
        case .display: content.font(style.font(numeric: numeric)).tracking(-0.5)
        // −0.015 em.
        case .pageTitle: content.font(style.font(numeric: numeric)).tracking(-0.33)
        default: content.font(style.font(numeric: numeric))
        }
    }
}

/// SF Symbol sizes. A symbol isn't text: size it with these and `Font.icon`, not a text style.
enum IconSize {
    static let small: CGFloat = 11 // metric: icon.small
    static let regular: CGFloat = 13 // metric: icon.regular
    static let medium: CGFloat = 16 // metric: icon.medium
    static let large: CGFloat = 20 // metric: icon.large
    static let hero: CGFloat = 24 // metric: icon.hero
}

extension Font {
    /// The font for an SF Symbol of `size` (an `IconSize`).
    static func icon(_ size: CGFloat, weight: Font.Weight = .regular) -> Font {
        .system(size: size, weight: weight) // token-exempt: definition
    }
}

// MARK: - Space, radii, motion

/// Spacing on a 4 pt grid.
enum Space {
    static let xs: CGFloat = 4 // metric: space.xs
    static let s: CGFloat = 8 // metric: space.s
    static let m: CGFloat = 12 // metric: space.m
    static let l: CGFloat = 16 // metric: space.l
    static let xl: CGFloat = 24 // metric: space.xl
    static let xxl: CGFloat = 32 // metric: space.xxl
    static let xxxl: CGFloat = 48 // metric: space.xxxl
}

/// Corner radii. Nested shapes are concentric: inner radius = outer radius − padding.
enum Radius {
    static let control: CGFloat = 6 // metric: radius.control
    static let keycap: CGFloat = 7 // metric: radius.keycap
    static let banner: CGFloat = 6 // metric: radius.banner
    /// A card's corners (WO-32): every settings card, Home's and History's, the same on Windows (`Radius.Group`).
    static let card: CGFloat = 6 // metric: radius.card
    /// A small neutral tile's corners (a chip's, the vocabulary's add field); since round 9 a row's icon has no tile.
    static let tile: CGFloat = 4 // metric: radius.tile
    /// The sidebar's 20 pt `HueTile` (macOS only: Windows' navigation colours its glyph, with no tile).
    static let hueTileSmall: CGFloat = 5 // metric: radius.hueTileSmall
    /// A `KeyCapLarge`, the 72 × 64 keys of the Shortcut page's picker and the onboarding.
    static let keycapLarge: CGFloat = 10 // metric: radius.keycapLarge
}

/// Animation curves. With `reduced`, use no spring (an instant change or a `quick` fade) and skip decorative motion.
enum Motion {
    /// Hover, press, a "?" appearing.
    static let quick = Animation.easeOut(duration: 0.12) // metric: motion.quick
    /// Page content, a card expanding, a list selection.
    static let standard = Animation.spring(response: 0.3, dampingFraction: 0.86) // metric: motion.standard
    /// The capsule appearing and going, an onboarding step changing.
    static let emphasized = Animation.spring(response: 0.42, dampingFraction: 0.72) // metric: motion.emphasized
    /// How long a "Copied" / ✓ stays before the control goes back: History, Home's Recent, the panel, Links.
    static let feedback: TimeInterval = 1.5 // metric: motion.feedback
    /// Between one tile and the next as a row of them comes in (Home's stat and mode tiles); none with Reduce Motion.
    static let entranceStagger: TimeInterval = 0.04 // metric: motion.entranceStagger
    /// How long it takes for what was chosen to show: a mode, a tab, an entry in a list (4.0). The one motion of a choice.
    static let choiceDuration: TimeInterval = 0.18 // metric: motion.choice

    /// The motion of a choice, for `.animation(Motion.choice, value: …)`: none with Reduce Motion, nor in the pictures.
    /// Windows: `Motion.ShowChoice`.
    @MainActor static var choice: Animation? {
        reduced || UISnapshots.active ? nil : .easeOut(duration: choiceDuration)
    }

    /// System Settings → Accessibility → Display → Reduce motion.
    static var reduced: Bool { NSWorkspace.shared.accessibilityDisplayShouldReduceMotion }
}

// MARK: - Building blocks

/// Shared visual building blocks for the settings window and the menu-bar popover.
enum Theme {
    /// A card's corners (`Radius.card`).
    static let cardRadius: CGFloat = Radius.card
    /// How wide a page of settings gets: past this, rows only put more space between a title and its control.
    static let formWidth: CGFloat = 720
    /// The fill of a card (round 9): `surface.card`, white in Light mode, raised off the settings window's `canvas`.
    /// Opaque, so that what stays put in a card while its rows scroll (History's day headings) can be filled with it too.
    static let cardFill = Surface.card
    /// The settings window's detail area behind the cards (`surface.canvas`).
    static let canvas = Surface.canvas
    /// A hairline inside a card: between rows, columns and panes.
    static let hairline = Color.primary.opacity(0.08)
    /// A card's edge (WO-32): the text colour at a low opacity, a hairline round the card's fill so it stands off the
    /// canvas in Light and Dark mode alike (black 6 % / white 8 % on the round-9 surfaces).
    static let cardBorder = Color.dynamic(light: 0x000000, dark: 0xFFFFFF, lightOpacity: 0.06, darkOpacity: 0.08)
}

/// A settings row's measures (WO-32; round 9 took the tile away), shared by `CardRow`, `CardDivider` and the rows pages
/// draw themselves. Windows' `CardRow` has the same glyph frame, a 16 inset and a 12 gap (its grid), and 48 for one line.
enum RowMetrics {
    /// How far a card's row is set in from the card's edges.
    static let inset: CGFloat = 14 // metric: row.inset
    /// The frame of a row's leading glyph (`RowIcon`): a 16 pt symbol in 20, with no tile (round 9).
    static let iconSide: CGFloat = 20 // metric: row.glyph
    /// Between a row's glyph and its title.
    static let iconGap: CGFloat = 10 // metric: row.glyphGap
    /// Where a card row's text starts, and a hairline under it: `inset`, since rows draw no glyph (4.3).
    static let textInset: CGFloat = inset
    /// A row's height at least: with only a title, and with a line under it.
    static let minHeight: CGFloat = 36 // metric: row.minHeight
    static let minHeightWithSubtitle: CGFloat = 44 // metric: row.minHeightWithSubtitle
    /// A row's padding above and below its content.
    static let verticalPadding: CGFloat = 6
    /// A row on a sheet: no inset and no icon, at least 36 tall, 6 above and below its content (4.3: denser, as System Settings).
    static let sheetMinHeight: CGFloat = 36 // metric: row.sheetMinHeight
    static let sheetVerticalPadding: CGFloat = 6 // metric: row.sheetVerticalPadding
}

/// The app's mark: three voice bars running into a text caret, so what you say becomes text at your cursor. The same
/// geometry and colours as the app icon (`scripts/make_icon.py` draws that), in tile units (0…1, y down).
enum Logo {
    /// Centre x and height of each voice bar; the bars and the caret are all `stroke` wide and centred on y = 0.5.
    static let bars: [(x: CGFloat, height: CGFloat)] = [(0.245, 0.26), (0.395, 0.50), (0.545, 0.34)]
    static let caret: (x: CGFloat, height: CGFloat) = (0.725, 0.62)
    static let stroke: CGFloat = 0.104

    /// Two colours, one per part: amber for the voice, crimson for the caret.
    static let voiceColor = rgb(0xFFA000)
    static let caretColor = rgb(0xE8173F)
    static let tile = LinearGradient(colors: [rgb(0x2E2D31), rgb(0x161618)], startPoint: .top, endPoint: .bottom)
    /// The white hairline inside the tile's edge, lit from above.
    static let edge = LinearGradient(colors: [Color.white.opacity(0.16), Color.white.opacity(0.04)], startPoint: .top, endPoint: .bottom)

    private static func rgb(_ hex: Int) -> Color {
        Color(red: Double(hex >> 16 & 0xFF) / 255, green: Double(hex >> 8 & 0xFF) / 255, blue: Double(hex & 0xFF) / 255)
    }

    /// The bars (or the caret) laid out in `rect`, the tile's frame.
    static func capsules(_ items: [(x: CGFloat, height: CGFloat)], in rect: CGRect) -> [CGRect] {
        items.map { item in
            CGRect(x: rect.minX + (item.x - stroke / 2) * rect.width, y: rect.minY + (0.5 - item.height / 2) * rect.height,
                   width: stroke * rect.width, height: item.height * rect.height)
        }
    }

    /// The menu-bar icon, a template image: the voice bars at half strength and the caret solid; while recording, the
    /// whole mark is cut out of a filled disc. `UISnapshots` calls this one; the status item goes by `menuBarImage(state:)`.
    static func menuBarImage(recording: Bool) -> NSImage {
        menuBarImage(state: recording ? .recording : .idle)
    }

    /// The status item's three looks, all drawn from the mark (the Windows tray draws the same three, `TrayGlyphs`):
    /// at rest the mark; recording, the mark cut out of a filled disc; processing, the mark a little smaller inside a
    /// thin ring.
    static func menuBarImage(state: SessionController.State) -> NSImage {
        let image = NSImage(size: NSSize(width: menuBarSide, height: menuBarSide), flipped: true) { rect in
            switch state {
            case .recording:
                let path = NSBezierPath(ovalIn: rect.insetBy(dx: 0.5, dy: 0.5))
                for r in Logo.capsules(Logo.bars + [Logo.caret], in: Logo.frame(centredIn: rect, caretHeight: 9.5)) {
                    path.appendRoundedRect(r, xRadius: r.width / 2, yRadius: r.width / 2)
                }
                path.windingRule = .evenOdd // the capsules don't overlap, so each one is a hole
                NSColor.black.setFill()
                path.fill()
            case .processing:
                // The Windows tray's geometry, in fractions of the icon: a ring of radius 0.41 and 0.11 wide, round the
                // mark with its caret 0.56 of the icon tall.
                let radius = processingRing.radius * rect.width
                let ring = NSBezierPath(ovalIn: CGRect(x: rect.midX - radius, y: rect.midY - radius, width: radius * 2, height: radius * 2))
                ring.lineWidth = processingRing.width * rect.width
                NSColor.black.setStroke()
                ring.stroke()
                drawMark(in: Logo.frame(centredIn: rect, caretHeight: processingRing.caretHeight * rect.height))
            case .idle:
                drawMark(in: Logo.frame(centredIn: rect, caretHeight: 13.5))
            }
            return true
        }
        image.isTemplate = true
        image.accessibilityDescription = "OpenTypeless"
        return image
    }

    /// The status item's side, in points.
    private static let menuBarSide: CGFloat = 18
    /// The processing icon's ring and mark, as fractions of the icon's side (Windows: `TrayGlyphs.Ink`).
    private static let processingRing: (radius: CGFloat, width: CGFloat, caretHeight: CGFloat) = (0.41, 0.11, 0.56)

    /// The mark as the menu bar draws it, in a template's black: the voice bars at half strength, the caret solid.
    private static func drawMark(in tile: CGRect) {
        let layers: [(items: [(x: CGFloat, height: CGFloat)], alpha: CGFloat)] = [(Logo.bars, 0.5), ([Logo.caret], 1)]
        for layer in layers {
            NSColor.black.withAlphaComponent(layer.alpha).setFill()
            for r in Logo.capsules(layer.items, in: tile) {
                NSBezierPath(roundedRect: r, xRadius: r.width / 2, yRadius: r.width / 2).fill()
            }
        }
    }

    /// The tile frame that centres the mark in `rect` with the caret `caretHeight` points tall.
    private static func frame(centredIn rect: CGRect, caretHeight: CGFloat) -> CGRect {
        let side = caretHeight / caret.height
        let markCentre = (bars[0].x - stroke / 2 + caret.x + stroke / 2) / 2
        return CGRect(x: rect.midX - markCentre * side, y: rect.midY - side / 2, width: side, height: side)
    }
}

/// One stroke of the mark (a voice bar or the caret) drawn across the tile's frame.
struct LogoStroke: Shape {
    let item: (x: CGFloat, height: CGFloat)

    func path(in rect: CGRect) -> Path {
        var path = Path()
        for r in Logo.capsules([item], in: rect) {
            path.addRoundedRect(in: r, cornerSize: CGSize(width: r.width / 2, height: r.width / 2), style: .circular)
        }
        return path
    }
}

/// The app's tile: the mark on a charcoal tile, the same artwork as the macOS app icon.
struct AppTile: View {
    var size: CGFloat = 32

    var body: some View {
        let tile = RoundedRectangle(cornerRadius: size * 0.26, style: .continuous)
        ZStack {
            tile.fill(Logo.tile)
            tile.strokeBorder(Logo.edge, lineWidth: max(0.5, size * 0.006))
            ForEach(Logo.bars.indices, id: \.self) { i in
                LogoStroke(item: Logo.bars[i]).fill(Logo.voiceColor)
            }
            LogoStroke(item: Logo.caret).fill(Logo.caretColor)
        }
        .frame(width: size, height: size)
        .shadow(color: .black.opacity(0.18), radius: size * 0.1, y: size * 0.04)
    }
}

/// The brand mark on its own, without the tile: the three voice bars and the caret, in `size × size`. For empty states,
/// the menu-bar panel's status and the onboarding's finale. `animated` plays it once as it appears: the bars rise one
/// after another, then the caret blinks once. With Reduce Motion it is drawn finished at once.
struct VoiceBars: View {
    var size: CGFloat
    var barColor: Color = Brand.ink
    var caretColor: Color = Brand.ink
    var animated = false
    /// Which bars have risen to full height; all of them unless the mark is still to play.
    @State private var risen: [Bool] = Array(repeating: false, count: Logo.bars.count)
    @State private var played = false
    @State private var caretDimmed = false

    var body: some View {
        ZStack {
            ForEach(Logo.bars.indices, id: \.self) { i in
                LogoStroke(item: Logo.bars[i])
                    .fill(barColor)
                    .scaleEffect(x: 1, y: !animated || played || risen[i] ? 1 : 0.3, anchor: .center)
            }
            LogoStroke(item: Logo.caret)
                .fill(caretColor)
                .opacity(caretDimmed ? 0.15 : 1)
        }
        .frame(width: size, height: size)
        .accessibilityHidden(true)
        .onAppear(perform: play)
    }

    private func play() {
        guard animated, !played else { return }
        if Motion.reduced {
            played = true
            return
        }
        for i in Logo.bars.indices {
            withAnimation(Motion.emphasized.delay(0.06 * Double(i))) { risen[i] = true }
        }
        Task {
            try? await Task.sleep(nanoseconds: 450_000_000)
            withAnimation(.easeInOut(duration: 0.25)) { caretDimmed = true }
            try? await Task.sleep(nanoseconds: 250_000_000)
            withAnimation(.easeInOut(duration: 0.25)) { caretDimmed = false }
            played = true
        }
    }
}

/// An SF Symbol in the secondary colour, centred in a square of `size`: one colour for every icon, so colour is left
/// to mean state (a warning, a recording, a selection).
struct IconBadge: View {
    let symbol: String
    var size: CGFloat = 26

    var body: some View {
        Image(systemName: symbol)
            .font(.icon(size >= 24 ? IconSize.medium : IconSize.regular))
            .foregroundStyle(Sheet.secondary)
            .frame(width: size, height: size)
    }
}

/// A settings row's leading icon: a monochrome 16 pt SF Symbol in the secondary colour, centred in a 20 pt frame
/// (`RowMetrics.iconSide`), with no tile (round 9: a column of grey tiles carried no information and pulled the eye down
/// the tiles instead of across the titles). Windows draws the same glyph without its border (`CardRow.Glyph`).
/// `CardRow(icon:)` draws one; a row a page lays out itself can use it directly.
struct RowIcon: View {
    let symbol: String

    var body: some View {
        Image(systemName: symbol)
            .symbolRenderingMode(.monochrome)
            .font(.icon(IconSize.medium))
            .foregroundStyle(Sheet.secondary)
            .frame(width: RowMetrics.iconSide, height: RowMetrics.iconSide)
            .accessibilityHidden(true)
    }
}

extension EnvironmentValues {
    /// True on a settings page's quiet sheet (round 11; `PageScaffold` sets it on General, Shortcut, Vocabulary & Style,
    /// Apps, Providers and Models): the building blocks then draw the sheet's look (`Sheet`): a section is a label over
    /// its rows with no card, a row has no icon and a hairline on its top, a `Card` is flat, a `Banner` is a tinted
    /// outline, the switch is the sheet's. Elsewhere (Home, History, the panel, the onboarding) they keep their cards.
    var settingsCards: Bool {
        get { self[SettingsCardsKey.self] }
        set { self[SettingsCardsKey.self] = newValue }
    }
}

extension EnvironmentValues {
    /// True on a page of one column (WO-101, `SettingsPage.Layout.single`; `PageScaffold` sets it): its `SheetColumns`
    /// lay their sections one under the other at the page's full width, never in two columns.
    var sheetSingleColumn: Bool {
        get { self[SheetSingleColumnKey.self] }
        set { self[SheetSingleColumnKey.self] = newValue }
    }
}

private struct SheetSingleColumnKey: EnvironmentKey {
    static let defaultValue = false
}

extension EnvironmentValues {
    /// True on a page whose sections have no panel (4.6.1: Words): a `CardSection` on a sheet is its label over its rows,
    /// the rows on the label's edge, with no fill or hairline round them. Off everywhere else.
    var bareSections: Bool {
        get { self[BareSectionsKey.self] }
        set { self[BareSectionsKey.self] = newValue }
    }
}

private struct BareSectionsKey: EnvironmentKey {
    static let defaultValue = false
}

private struct SettingsCardsKey: EnvironmentKey {
    static let defaultValue = false
}

extension View {
    /// The one size every button at a row's end shares (WO-32): the regular control size, as the row's pickers, so
    /// "Record shortcut", "Test", "Check now" and "Export…" line up with them. The style stays the standard bordered one.
    func rowButton() -> some View {
        controlSize(.regular)
    }
}

extension View {
    /// Padding for a card's own rows.
    func rowPadding(_ edges: Edge.Set = .all, _ length: CGFloat) -> some View {
        padding(edges, length)
    }
}

/// What a card is drawn on (4.3): its fill inside a 1 px `sheet.panelBorder` hairline, flat, with no shadow or lift.
/// Under Increase Contrast the line is `sheet.secondary`.
///
///     content.background { CardSurface() }                                  // a panel of a settings page
///     content.background { CardSurface(fill: Surface.card) }                // a card on Home
struct CardSurface: View {
    var fill: Color = Sheet.panel
    var radius: CGFloat = Sheet.panelRadius
    @Environment(\.colorSchemeContrast) private var contrast

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: radius, style: .continuous)
        shape.fill(fill)
            .overlay(shape.strokeBorder(contrast == .increased ? Sheet.secondary : Sheet.panelBorder, lineWidth: 1))
            .allowsHitTesting(false)
            .accessibilityHidden(true)
    }
}

/// What a control on a sheet is drawn on (4.3): `sheet.controlFill` inside a 1 px `sheet.panelBorder`, the control's corners.
///
///     field.background(ControlSurface())
struct ControlSurface: View {
    var fill: Color = Sheet.controlFill
    var radius: CGFloat = Sheet.controlRadius

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: radius, style: .continuous)
        shape.fill(fill)
            .overlay(shape.strokeBorder(Sheet.panelBorder, lineWidth: 1))
            .allowsHitTesting(false)
    }
}

/// A grouped container (round 9): a raised `surface.card` on the settings window's `surface.canvas`, standing by light
/// (`CardSurface`).
struct Card<Content: View>: View {
    @ViewBuilder var content: Content
    @Environment(\.settingsCards) private var onSheet

    var body: some View {
        if onSheet {
            // On a sheet (round 11) a card is flat: its rows stand on the page between their hairlines.
            VStack(alignment: .leading, spacing: 0) { content }
        } else {
            VStack(alignment: .leading, spacing: 0) { content }
                .background { CardSurface(fill: Theme.cardFill, radius: Theme.cardRadius) }
        }
    }
}

/// A "?" beside a title, holding what the page doesn't spell out. Pointing at it shows the text; clicking keeps it open
/// until the next click, for reading at leisure (and for the keyboard and VoiceOver, which can't hover).
struct HelpTip: View {
    let text: String
    /// What it explains, which VoiceOver says.
    var topic: String? = nil
    /// False keeps the "?" out of sight (still there for the keyboard and VoiceOver) until this turns true: a row's
    /// tip shows while the pointer is over the row, so a page of rows isn't a column of question marks.
    var revealed = true
    @State private var hovering = false
    @State private var pinned = false
    /// The change of `hovering` under way: passing over a "?" on the way elsewhere doesn't open it, and the pointer
    /// crossing the gap between the "?" and the text doesn't close it.
    @State private var settling: Task<Void, Never>?
    /// When the popover last went away by itself, and whether it was pinned. A click outside a popover closes it as the
    /// button goes down and then still reaches what's under it, and that may be this "?".
    @State private var dismissed: (at: Date, wasPinned: Bool)?

    var body: some View {
        Button(action: click) {
            Image(systemName: "questionmark.circle")
                .font(.icon(IconSize.small))
                // The token itself: the system's tertiary is a share of the colour it stands in, and in a line that is
                // secondary already it came out at 1.4:1 (WO-223).
                .foregroundStyle(hovering || pinned ? Sheet.primary : Sheet.secondary)
                .textRect(revealed ? "? " + (topic ?? "") : "", measured: .help)
                .contentShape(Rectangle().inset(by: -3))
        }
        .buttonStyle(.plain)
        .opacity(revealed || hovering || pinned ? 1 : 0)
        .animation(Motion.quick, value: revealed)
        .accessibilityLabel(topic.map { L("关于「\($0)」", "About \($0)") } ?? L("说明", "More information"))
        .accessibilityHint(text)
        .onHover(perform: setHovering)
        .popover(isPresented: Binding(get: { hovering || pinned }, set: { if !$0 { dismiss() } }), arrowEdge: .top) {
            Text(text)
                .textStyle(.body)
                .lineSpacing(2)
                .fixedSize(horizontal: false, vertical: true)
                .frame(width: 280, alignment: .leading)
                .padding(12)
                .onHover(perform: setHovering)
        }
    }

    private func setHovering(_ inside: Bool) {
        settling?.cancel()
        settling = Task {
            try? await Task.sleep(nanoseconds: inside ? 120_000_000 : 150_000_000)
            if !Task.isCancelled { hovering = inside }
        }
    }

    private func dismiss() {
        dismissed = (Date(), pinned)
        hovering = false
        pinned = false
    }

    private func click() {
        if let dismissed, Date().timeIntervalSince(dismissed.at) < 0.5 {
            pinned = !dismissed.wasPinned
        } else {
            pinned.toggle()
        }
        dismissed = nil
    }
}

/// A section's title, with its explanation as the title's tooltip, or behind a "?" where `helpIcon` (4.5: a "?" on every
/// section read as generated; it stays only where a term needs explaining).
struct SectionTitle: View {
    let title: String
    var help: String? = nil
    var helpIcon = false
    @Environment(\.settingsCards) private var onSheet

    var body: some View {
        HStack(spacing: 5) {
            if onSheet {
                // A quiet label (round 11): 13 pt medium in the secondary colour, no uppercase, no icon.
                Text(title)
                    .textStyle(.sectionLabel)
                    .foregroundStyle(Sheet.secondary)
                    .accessibilityAddTraits(.isHeader)
            } else {
                // Primary ink in the headline weight, as System Settings heads its groups (WO-32), set in to the rows'
                // own inset so the title stands over the rows' icons.
                Text(title)
                    .textStyle(.headline)
                    .foregroundStyle(.primary)
            }
            if let help, helpIcon { HelpTip(text: help, topic: title) }
        }
        .help(helpIcon ? "" : help ?? "")
        .accessibilityHint(helpIcon ? "" : help ?? "")
        .padding(.leading, onSheet ? 0 : RowMetrics.inset)
    }
}

/// `help` explains the section; `footer` is for what needs noticing now, such as a warning. Its rows know its title (for
/// landing on one), and a landing on the section itself highlights its title and scrolls to it.
struct CardSection<Content: View>: View {
    let title: String
    var help: String? = nil
    /// The help behind a "?" rather than as the title's tooltip (`SectionTitle`).
    var helpIcon = false
    var footer: String? = nil
    /// The section name its rows are landed on under, when it isn't the title (WO-133: "Your modes · 3 of 6", whose
    /// rows the settings index still finds under "Modes"). A landing on the section alone still needs the title.
    var landingSection: String? = nil
    /// What stands between the title and the panel as a card of its own (a mode's `Stage`), with its own room under it.
    var lead: AnyView? = nil
    /// What stands at the end of the title's line: quiet links that act on the whole section (`SheetLinkButtonStyle`).
    var accessory: AnyView? = nil
    /// The panel takes the height the section is given (Words' two halves end on one line, 4.0).
    var fills = false
    @ViewBuilder var content: Content
    @Environment(\.settingsCards) private var onSheet
    @Environment(\.settingsLanding) private var landing
    @Environment(\.bareSections) private var bare

    /// A landing on this section with no row in it (or none found in it).
    private var landsHere: Bool { landing?.anchor.section == title && landing?.anchor.row == nil }

    private var heading: some View {
        SectionTitle(title: title, help: help, helpIcon: helpIcon)
            .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: SettingsLanding.sectionScrollID))
    }

    var body: some View {
        if onSheet {
            // The label on the panel's edge (4.0), 8 over a rounded panel (`CardSurface`) whose rows
            // stand `Sheet.panelInset` in from its sides, a hairline between two of them (`CardDivider`), none above the
            // first or under the last. A footer under the panel, on the label's edge.
            VStack(alignment: .leading, spacing: 0) {
                HStack(spacing: Space.l) {
                    heading
                    if let accessory {
                        Spacer(minLength: 0)
                        // As tall as the label, so titles beside each other stand on one line.
                        accessory.frame(height: Space.l)
                    }
                }
                .padding(.bottom, Sheet.labelGap)
                lead
                VStack(alignment: .leading, spacing: 0) { content }
                    .padding(.horizontal, bare ? 0 : Sheet.panelInset)
                    .padding(.vertical, bare ? 0 : Space.xs)
                    .frame(maxWidth: .infinity, maxHeight: fills ? CGFloat.infinity : nil, alignment: .topLeading)
                    .background { if !bare { CardSurface() } }
                if let footer {
                    Text(footer)
                        .textStyle(.detail)
                        .foregroundStyle(Sheet.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                        .padding(.top, Space.s)
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .environment(\.landingSection, landingSection ?? title)
        } else {
            VStack(alignment: .leading, spacing: Space.s) {
                heading
                lead
                Card { content }
                if let footer {
                    Text(footer)
                        .textStyle(.caption)
                        .foregroundStyle(Sheet.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                        .padding(.horizontal, RowMetrics.inset)
                }
            }
            .environment(\.landingSection, landingSection ?? title)
        }
    }
}

/// A settings row (WO-32): an optional icon on its tile (`RowIcon`), the title in `body`, an optional line under it in
/// `caption` (only for what the title can't say; the rest goes behind the row's "?"), and the control at the end,
/// centred. At least 44 pt tall, 52 with a line under the title.
///
/// With `detailBelow` (WO-89: the sync row's folder, status and kept versions), the title and the control share the first
/// line, and the line runs under both, across the whole row, wrapping freely up to `detailBelowLines` lines.
struct CardRow<Trailing: View>: View {
    /// An SF Symbol for the row; not drawn (4.3).
    var icon: String? = nil
    let title: String
    var subtitle: String? = nil
    var help: String? = nil
    /// The "?" is there without the pointer over the row too: what the row does can't be told without it (WO-223).
    var showsHelp = false
    /// Whether the control takes the room the title leaves, up to its own maximum width (the Base URL field, WO-63),
    /// rather than its ideal width.
    var growsTrailing = false
    /// The line under the title goes under the title and the control both, across the row (WO-89).
    var detailBelow = false
    /// The line's tooltip, when it isn't the line itself (the sync row's full folder path, WO-89).
    var detailHelp: String? = nil
    /// The line under the title wraps to as many lines as it takes, never cut (a mode's line on Keys & modes, 3.16.0),
    /// rather than two with the rest in its tooltip.
    var wrapsDetail = false
    /// The line under the title is one line, cut with "…" (the apps a custom mode runs in, WO-169): a cut the probes
    /// expect. It never asks for more room than the control leaves.
    var cutsDetail = false
    @ViewBuilder var trailing: Trailing
    @Environment(\.settingsCards) private var onSheet
    @Environment(\.settingsLanding) private var landing
    @Environment(\.landingSection) private var section
    /// The family this row decides with whether its controls stack (WO-123: the chord rows of Keys & modes' Modes).
    @Environment(\.rowFamily) private var family
    @State private var hovering = false

    /// A landing on this row: its section's title and its own, as the page shows them.
    private var landsHere: Bool { landing?.anchor.row == title && landing?.anchor.section == section }

    /// How many lines a line under the title and the control may take (WO-89).
    static var detailBelowLines: Int { 3 }

    var body: some View {
        if onSheet { sheetRow } else { cardRow }
    }

    /// On a sheet (round 11): no icon (`icon` stays in the API, for search and accessibility, but isn't drawn), the title
    /// in `body`, an optional short description of up to two lines in `detail` (whole in a tooltip), the "?" with the full
    /// help beside the title, and the control at the end. No inset and no fill; the hairline above is the section's or a
    /// `CardDivider`'s. At least 36 tall.
    private var sheetTitle: some View {
        HStack(spacing: 5) {
            Text(title)
                .textStyle(.rowTitle)
                .foregroundStyle(Sheet.primary)
                .fixedSize(horizontal: false, vertical: true)
                .fitProbe(title, .rowTitle)
            if let help { HelpTip(text: help, topic: title, revealed: hovering || showsHelp) }
        }
    }

    private func sheetDetail(_ subtitle: String) -> some View {
        Text(subtitle)
            .textStyle(.detail)
            .foregroundStyle(Sheet.secondary)
            .lineLimit(cutsDetail ? 1 : wrapsDetail ? nil : (detailBelow ? Self.detailBelowLines : 2))
            .truncationMode(.tail)
            .fixedSize(horizontal: false, vertical: true)
            .fitProbe(subtitle, .detail, expected: cutsDetail)
            .help(detailHelp ?? subtitle)
    }

    /// The line under the title when it stands beside the control (not `detailBelow`): what `RowLayout` also measures
    /// (WO-110). Nil for a row without one.
    private var lineBeside: String? { detailBelow ? nil : subtitle }

    /// The title (with its line, unless it goes below) and the control.
    private var sheetLine: some View {
        RowLayout(gap: Space.l, helpRoom: help == nil ? 0 : RowLayout.helpTipRoom, growsTrailing: growsTrailing,
                  hasLine: lineBeside != nil && !cutsDetail, family: family) {
            RowLayout.titleProbe(title, style: .rowTitle)
            RowLayout.wordProbe(title, style: .rowTitle)
            RowLayout.lineProbe(lineBeside, style: .detail)
            VStack(alignment: .leading, spacing: 0) {
                sheetTitle
                if let lineBeside { sheetDetail(lineBeside) }
            }
            .alignmentGuide(.rowText) { $0[VerticalAlignment.center] }
            HStack(spacing: 0) { trailing }
        }
    }

    private var sheetRow: some View {
        Group {
            if detailBelow, let subtitle {
                // Under the title and the control both, across the row (WO-89).
                VStack(alignment: .leading, spacing: Space.xs) {
                    sheetLine
                    sheetDetail(subtitle).frame(maxWidth: .infinity, alignment: .leading)
                }
            } else {
                sheetLine
            }
        }
        .padding(.vertical, RowMetrics.sheetVerticalPadding)
        .frame(minHeight: RowMetrics.sheetMinHeight)
        .contentShape(Rectangle())
        .onHover { hovering = $0 }
        .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: SettingsLanding.rowScrollID))
    }

    /// The title (with its line, unless it goes below) and the control.
    private var cardLine: some View {
        RowLayout(gap: Space.m, helpRoom: help == nil ? 0 : RowLayout.helpTipRoom, growsTrailing: growsTrailing,
                  hasLine: lineBeside != nil, family: family) {
            RowLayout.titleProbe(title, style: .body)
            RowLayout.wordProbe(title, style: .body)
            RowLayout.lineProbe(lineBeside, style: .caption)
            VStack(alignment: .leading, spacing: 2) {
                HStack(spacing: 5) {
                    Text(title).textStyle(.body).fitProbe(title, .body)
                    if let help { HelpTip(text: help, topic: title, revealed: hovering || showsHelp) }
                }
                if let lineBeside {
                    Text(lineBeside)
                        .textStyle(.caption)
                        .foregroundStyle(Sheet.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                        .fitProbe(lineBeside, .caption)
                }
            }
            .alignmentGuide(.rowText) { $0[VerticalAlignment.center] }
            HStack(spacing: 0) { trailing }
        }
    }

    /// The line under the title and the control (`detailBelow`).
    private func cardDetail(_ subtitle: String) -> some View {
        Text(subtitle)
            .textStyle(.caption)
            .foregroundStyle(Sheet.secondary)
            .lineLimit(Self.detailBelowLines)
            .truncationMode(.tail)
            .fixedSize(horizontal: false, vertical: true)
            .fitProbe(subtitle, .caption)
            .help(detailHelp ?? subtitle)
    }

    private var cardRow: some View {
        // `icon` isn't drawn since 4.3 (a glyph before every row read as a template); it stays for search and accessibility.
        HStack(spacing: 0) {
            if detailBelow, let subtitle {
                // Under the title and the control both, across the row (WO-89).
                VStack(alignment: .leading, spacing: Space.xs) {
                    cardLine
                    cardDetail(subtitle).frame(maxWidth: .infinity, alignment: .leading)
                }
            } else {
                cardLine
            }
        }
        .padding(.horizontal, RowMetrics.inset)
        .padding(.vertical, RowMetrics.verticalPadding)
        .frame(minHeight: subtitle == nil ? RowMetrics.minHeight : RowMetrics.minHeightWithSubtitle)
        .contentShape(Rectangle())
        .onHover { hovering = $0 }
        .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: SettingsLanding.rowScrollID))
    }
}

/// A settings row's title and the control at its end (WO-63): side by side, the title's text leading and the control
/// trailing, both centred; or, when beside the control the title would get less than it asks for
/// (`RowFit.titleNeed`: all of a short title, the widest word and 120 of a long one), the control on a line of its own
/// under the title, at its leading edge, so a title never breaks inside a word ("Nettoy / er avec / l'IA" beside four
/// segments). A row with a line under its title beside the control stacks too when that line would get less than
/// `min(its width on one line, RowFit.lineMin)` (WO-110: Translate's line squeezed to a word a line beside its chord).
/// Its subviews are the three hidden probes (`titleProbe`, `wordProbe`, `lineProbe`: the title on one line, its widest
/// word, and the line on one line, each in its style), the text, and the control (one view: `CardRow` wraps its
/// trailing in an `HStack`). The text carries `VerticalAlignment.rowText`, so a glyph beside the row (a mode's) can
/// centre on the title and line rather than on the whole stacked row. The same on Windows (`CardRow.MeasureOverride`).
///
/// A row of a family (WO-123, `family`: the chord rows of Keys & modes' Modes card) stacks when any row of the family
/// would (`RowFit.familyStacks`), so the card holds one layout; each row reports what it's measured by as it's placed.
/// Stacked, a family row's control is offered the whole width, so a `ControlsSpread` puts its keys at the text's edge and
/// its switch and chevron at the row's trailing edge, in the column of every other switch.
struct RowLayout: Layout {
    /// Between the title and the control beside it.
    var gap: CGFloat
    /// The room the title's "?" takes beside it (0 with none).
    var helpRoom: CGFloat
    /// Whether the control is offered what the title leaves (up to its own maximum) rather than its ideal width.
    var growsTrailing = false
    /// Whether the text holds a line under the title (measured by `lineProbe`); a row without one stacks only for its title.
    var hasLine = false
    /// The family the row decides with (WO-123); nil for a row on its own.
    var family: RowFamilyMember? = nil
    /// Between the title and the control under it.
    var stackedGap: CGFloat = Space.s

    /// The "?" (a 13 pt symbol) and its gap of 5.
    static let helpTipRoom: CGFloat = 22

    /// The first hidden view the layout measures the title by: the whole title on one line, in its style.
    static func titleProbe(_ title: String, style: TextStyle) -> some View {
        Text(title).textStyle(style).lineLimit(1).fixedSize().hidden().accessibilityHidden(true)
    }

    /// The second: the title's widest word (`RowFit.widestWord`), in its style.
    static func wordProbe(_ title: String, style: TextStyle) -> some View {
        Text(RowFit.widestWord(title)).textStyle(style).lineLimit(1).fixedSize().hidden().accessibilityHidden(true)
    }

    /// The third: the line under the title on one line, in its style ("" for none, which `hasLine` false ignores).
    static func lineProbe(_ line: String?, style: TextStyle) -> some View {
        Text(line ?? "").textStyle(style).lineLimit(1).fixedSize().hidden().accessibilityHidden(true)
    }

    /// A finite width, or nil.
    private func finite(_ width: CGFloat?) -> CGFloat? {
        guard let width, width.isFinite else { return nil }
        return width
    }

    /// The control's own width with the gap before it; 0 for none.
    private func trailingRoom(_ subviews: Subviews) -> CGFloat {
        let width = subviews[4].sizeThatFits(.unspecified).width
        return width > 0 ? width + gap : 0
    }

    /// The line's width on one line; 0 for a row without a line.
    private func lineNeed(_ subviews: Subviews) -> CGFloat {
        hasLine ? subviews[2].sizeThatFits(.unspecified).width : 0
    }

    /// What the title asks for beside the control.
    private func need(_ subviews: Subviews) -> CGFloat {
        let title = subviews[0].sizeThatFits(.unspecified).width
        guard title > 0 else { return 0 }
        return CGFloat(RowFit.titleNeed(title: Double(title), word: Double(subviews[1].sizeThatFits(.unspecified).width))) + helpRoom
    }

    /// What the row is measured by at `width`, as `RowFit` takes it.
    private func measured(_ width: CGFloat, _ subviews: Subviews) -> RowFit.FamilyRow {
        RowFit.FamilyRow(width: Double(width), lead: 0, trailing: Double(trailingRoom(subviews)), need: Double(need(subviews)),
                         lineNeed: Double(lineNeed(subviews)))
    }

    /// Whether the control goes under the text: as the row needs on its own, or as its family has decided (WO-123).
    private func stacked(_ width: CGFloat?, _ subviews: Subviews) -> Bool {
        guard let width else { return false }
        if family?.stacks == true, trailingRoom(subviews) > 0 { return true }
        return RowFit.familyStacks(rows: [measured(width, subviews)])
    }

    /// The width the control is offered under the text: its own, or a family row's whole width (its `ControlsSpread`).
    private func stackedControlWidth(_ width: CGFloat, _ subviews: Subviews) -> CGFloat {
        family != nil ? width : min(subviews[4].sizeThatFits(.unspecified).width, width)
    }

    /// Side by side: the control's width (its ideal, or with `growsTrailing` as much as it takes of what the title
    /// leaves) and the text's.
    private func sideBySide(_ width: CGFloat, _ subviews: Subviews) -> (text: CGFloat, trailing: CGFloat) {
        let ideal = subviews[4].sizeThatFits(.unspecified).width
        guard ideal > 0 else { return (width, 0) }
        let offered = growsTrailing ? max(ideal, width - gap - need(subviews)) : ideal
        let trailing = min(subviews[4].sizeThatFits(ProposedViewSize(width: offered, height: nil)).width, max(0, width - gap))
        return (max(0, width - gap - trailing), trailing)
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        guard subviews.count == 5 else { return .zero }
        let text = subviews[3], trailing = subviews[4]
        guard let width = finite(proposal.width) else {
            let title = text.sizeThatFits(.unspecified)
            let control = trailing.sizeThatFits(.unspecified)
            return CGSize(width: title.width + (control.width > 0 ? gap + control.width : 0), height: max(title.height, control.height))
        }
        if stacked(width, subviews) {
            let title = text.sizeThatFits(ProposedViewSize(width: width, height: nil))
            let control = trailing.sizeThatFits(ProposedViewSize(width: stackedControlWidth(width, subviews), height: nil))
            return CGSize(width: width, height: title.height + stackedGap + control.height)
        }
        let widths = sideBySide(width, subviews)
        let title = text.sizeThatFits(ProposedViewSize(width: widths.text, height: nil))
        let control = trailing.sizeThatFits(ProposedViewSize(width: widths.trailing, height: nil))
        return CGSize(width: width, height: max(title.height, control.height))
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        guard subviews.count == 5 else { return }
        for probe in subviews.prefix(3) {
            probe.place(at: bounds.origin, anchor: .topLeading, proposal: .zero)
        }
        let text = subviews[3], trailing = subviews[4]
        // The family hears what this row needs at the width it's given (WO-123); it answers on the next pass.
        if let family, bounds.width.isFinite, bounds.width > 0 {
            family.family.report(family.id, measured(bounds.width, subviews))
        }
        if stacked(bounds.width, subviews) {
            let titleProposal = ProposedViewSize(width: bounds.width, height: nil)
            let title = text.sizeThatFits(titleProposal)
            text.place(at: bounds.origin, anchor: .topLeading, proposal: titleProposal)
            trailing.place(at: CGPoint(x: bounds.minX, y: bounds.minY + title.height + stackedGap), anchor: .topLeading,
                           proposal: ProposedViewSize(width: stackedControlWidth(bounds.width, subviews), height: nil))
            return
        }
        let widths = sideBySide(bounds.width, subviews)
        text.place(at: CGPoint(x: bounds.minX, y: bounds.midY), anchor: .leading,
                   proposal: ProposedViewSize(width: widths.text, height: nil))
        trailing.place(at: CGPoint(x: bounds.maxX, y: bounds.midY), anchor: .trailing,
                       proposal: ProposedViewSize(width: widths.trailing, height: nil))
    }
}

/// Rows that decide together whether their controls stack under their text (WO-123: the chord rows of Keys & modes'
/// Modes card, Ask's, Edit selection's, Translate's and the custom modes'), so one card never holds two designs. Each
/// row reports what it's measured by as it's placed (`RowLayout`); the answer is `RowFit.familyStacks` of them all,
/// published on the next turn of the main loop (never during a layout), and every row of the family follows it. A row
/// that leaves (a deleted mode) is taken out.
final class RowFamily: ObservableObject {
    @Published private(set) var stacks = false
    private var rows: [String: RowFit.FamilyRow] = [:]
    private var settling = false

    /// What the row `id` is measured by now.
    func report(_ id: String, _ row: RowFit.FamilyRow) {
        guard rows[id] != row else { return }
        rows[id] = row
        settle()
    }

    /// The row `id` is gone.
    func remove(_ id: String) {
        guard rows.removeValue(forKey: id) != nil else { return }
        settle()
    }

    /// A member of the family for the row `id`, carrying the answer now, so the row is drawn again when it changes.
    func member(_ id: String) -> RowFamilyMember {
        RowFamilyMember(family: self, id: id, stacks: stacks)
    }

    private func settle() {
        guard !settling else { return }
        settling = true
        DispatchQueue.main.async { [weak self] in
            guard let self else { return }
            self.settling = false
            let stacks = RowFit.familyStacks(rows: Array(self.rows.values))
            if self.stacks != stacks { self.stacks = stacks }
        }
    }
}

/// A row's place in a `RowFamily` (WO-123): the family, the row's id in it, and the family's answer as it was when the
/// row was drawn.
struct RowFamilyMember: Equatable {
    let family: RowFamily
    let id: String
    let stacks: Bool

    static func == (lhs: RowFamilyMember, rhs: RowFamilyMember) -> Bool {
        lhs.family === rhs.family && lhs.id == rhs.id && lhs.stacks == rhs.stacks
    }
}

private struct RowFamilyKey: EnvironmentKey {
    static let defaultValue: RowFamilyMember? = nil
}

extension EnvironmentValues {
    /// The family the `CardRow`s here decide with whether their controls stack (WO-123); nil: each row on its own.
    var rowFamily: RowFamilyMember? {
        get { self[RowFamilyKey.self] }
        set { self[RowFamilyKey.self] = newValue }
    }
}

/// Marks the group of a `ControlsSpread` that stands at its trailing edge.
struct SpreadEnd: LayoutValueKey {
    static let defaultValue = false
}

/// A family row's controls (WO-123): side by side, `gap` apart, at their own width; given more (stacked under the text,
/// `RowLayout`), the groups marked `SpreadEnd` (the switch and the chevron) go to the trailing edge and the rest (the keys)
/// stay at the leading edge, on one line.
struct ControlsSpread: Layout {
    var gap: CGFloat

    private func ideal(_ subviews: Subviews) -> CGSize {
        let sizes = subviews.map { $0.sizeThatFits(.unspecified) }
        let shown = sizes.filter { $0.width > 0 }
        let width = shown.reduce(CGFloat(0)) { $0 + $1.width } + gap * CGFloat(max(0, shown.count - 1))
        return CGSize(width: width, height: sizes.map(\.height).max() ?? 0)
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let size = ideal(subviews)
        guard let width = proposal.width, width.isFinite, width > size.width else { return size }
        return CGSize(width: width, height: size.height)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        var leading = bounds.minX
        for subview in subviews where !subview[SpreadEnd.self] {
            let width = subview.sizeThatFits(.unspecified).width
            subview.place(at: CGPoint(x: leading, y: bounds.midY), anchor: .leading, proposal: .unspecified)
            if width > 0 { leading += width + gap }
        }
        var trailing = bounds.maxX
        for subview in subviews.reversed() where subview[SpreadEnd.self] {
            let width = subview.sizeThatFits(.unspecified).width
            subview.place(at: CGPoint(x: trailing, y: bounds.midY), anchor: .trailing, proposal: .unspecified)
            if width > 0 { trailing -= width + gap }
        }
    }
}

extension VerticalAlignment {
    /// The middle of a settings row's title and line (WO-110), carried up from `RowLayout`'s text: a mode's glyph centres
    /// on it, so when the row's controls stack under the line the glyph stays beside the text. Elsewhere, a view's centre.
    private enum RowTextID: AlignmentID {
        static func defaultValue(in context: ViewDimensions) -> CGFloat { context[VerticalAlignment.center] }
    }

    static let rowText = VerticalAlignment(RowTextID.self)
}

extension CardRow where Trailing == RowSwitch {
    /// A row ending in an on/off switch.
    init(icon: String? = nil, title: String, subtitle: String? = nil, help: String? = nil, isOn: Binding<Bool>) {
        self.init(icon: icon, title: title, subtitle: subtitle, help: help) { RowSwitch(title: title, isOn: isOn) }
    }
}

// MARK: Landing on a section or a row (WO-22)

private struct SettingsLandingKey: EnvironmentKey {
    static let defaultValue: SettingsLanding? = nil
}

private struct LandingSectionKey: EnvironmentKey {
    static let defaultValue: String? = nil
}

extension EnvironmentValues {
    /// The landing under way on the page shown (`SettingsDetailView` sets it): the section and row to scroll to and
    /// highlight. Nil on every other page and in every other window.
    var settingsLanding: SettingsLanding? {
        get { self[SettingsLandingKey.self] }
        set { self[SettingsLandingKey.self] = newValue }
    }

    /// The title of the `CardSection` a row is in, so a row can tell a landing on it from one on a row of the same name
    /// in another section ("Provider" under Speech to text and under Clean-up).
    var landingSection: String? {
        get { self[LandingSectionKey.self] }
        set { self[LandingSectionKey.self] = newValue }
    }

    /// How far before a row its landing's soft selection starts (WO-133): a mode row's glyph stands before its
    /// `CardRow`, and the selection takes it in, from the card's inner edge as every other row's does. 0 elsewhere.
    var landingLead: CGFloat {
        get { self[LandingLeadKey.self] }
        set { self[LandingLeadKey.self] = newValue }
    }
}

private struct LandingLeadKey: EnvironmentKey {
    static let defaultValue: CGFloat = 0
}

/// What a section's title or a row draws for a landing: the soft selection behind it while a landing on it is lit (edge
/// to edge on a card's row, 8 past a sheet row's ends), and, while a landing is on it, the identity the page scrolls to and a probe that centres it in its scroll view
/// should the page's own scrolling not reach it. The content itself is the same view with or without a landing, so a
/// landing starting or ending never rebuilds the row under the pointer (its hover, an open field's editing, a shortcut
/// being recorded): the fill is always there, only its opacity changes, and the identity and the probe go on a view of
/// their own behind it. A landing also gives the row or title VoiceOver's focus, once (WO-26), so a VoiceOver user lands
/// where a sighted one does and hears it read there; the keyboard focus isn't moved (a grouped form gives no reliable
/// way to move it to a row).
struct LandingTarget: ViewModifier {
    let landing: SettingsLanding?
    let scrollID: String
    @Environment(\.settingsCards) private var onSheet
    @Environment(\.landingLead) private var lead
    @AccessibilityFocusState private var voiceOverFocus: Bool

    /// The last landing whose row or section took VoiceOver's focus: `SettingsNavigation.land(on:)` announces a
    /// landing only when none did. Only read and written on the main thread (view updates, the main queue).
    nonisolated(unsafe) static var focused = 0

    func body(content: Content) -> some View {
        content
            .accessibilityFocused($voiceOverFocus)
            .onAppear { takeFocus() }
            .onChange(of: landing?.serial) { takeFocus() }
            .background {
                RoundedRectangle(cornerRadius: Radius.control, style: .continuous)
                    .fill(Brand.selection)
                    // On a sheet the rows have no inset: the soft selection reaches 8 past their ends. A mode row's
                    // reaches back over its glyph too (`landingLead`, WO-133).
                    .padding(.leading, (onSheet ? -Space.s : 0) - lead)
                    .padding(.trailing, onSheet ? -Space.s : 0)
                    .opacity(landing?.lit == true ? 1 : 0)
                    .allowsHitTesting(false)
                    .accessibilityHidden(true)
            }
            .background {
                if let landing, landing.scrolls {
                    LandingProbe(serial: landing.serial)
                        .id(scrollID)
                        .allowsHitTesting(false)
                        .accessibilityHidden(true)
                }
            }
    }

    /// Moves VoiceOver's focus here for a landing on this row or title, once per landing: when it appears (a grouped
    /// form lays a row out as it comes into view) or when a new landing arrives. Not in the snapshots.
    private func takeFocus() {
        guard let landing, !UISnapshots.active, Self.focused != landing.serial else { return }
        Self.focused = landing.serial
        voiceOverFocus = true
    }
}

/// Centres the view it's behind in the page's scroll view, once per landing, when the view is in a window: for a row
/// that `ScrollViewReader.scrollTo` didn't bring to the middle (a grouped form's rows are table rows, which SwiftUI may
/// not scroll to by identity). The scroll view is the nearest one around it, the page's.
struct LandingProbe: NSViewRepresentable {
    let serial: Int

    /// The last landing a probe centred, for the snapshots (which scroll to the end and look again when it isn't theirs).
    @MainActor static var centred = 0

    func makeNSView(context: Context) -> Probe {
        let probe = Probe()
        probe.serial = serial
        return probe
    }

    func updateNSView(_ probe: Probe, context: Context) {
        probe.serial = serial
        probe.centreSoon()
    }

    final class Probe: NSView {
        var serial = 0
        private var centredSerial = 0

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            centreSoon()
        }

        /// After the page's own scroll (`PageScaffold`) has had its turn.
        func centreSoon() {
            guard window != nil, centredSerial != serial else { return }
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.3) { [weak self] in self?.centre() }
        }

        private func centre() {
            guard window != nil, centredSerial != serial, let scrollView = enclosingScrollView,
                  let document = scrollView.documentView else { return }
            centredSerial = serial
            LandingProbe.centred = serial
            let clip = scrollView.contentView
            let frame = convert(bounds, to: document)
            let visible = clip.bounds
            // Already in the middle third: leave it.
            let third = visible.height / 3
            if frame.midY >= visible.minY + third && frame.midY <= visible.maxY - third { return }
            var target = visible
            target.origin.y = frame.midY - visible.height / 2
            clip.setBoundsOrigin(clip.constrainBoundsRect(target).origin)
            scrollView.reflectScrolledClipView(clip)
        }
    }
}

/// Whether a selection is drawn in the accent: asked for, and the window key (or active), as AppKit draws its own (4.5).
enum SelectionAccent {
    static func shows(_ accent: Bool, _ state: ControlActiveState) -> Bool {
        accent && (state == .key || state == .active)
    }
}

/// The face of a segment of the app's own segmented controls (`SheetSegmented`, the place's tabs, the panel's strengths), on
/// their `segmentTrack`: 4.6, the chosen one the neutral raised fill in ink, as AppKit's segmented control (4.5's accent fill
/// was one blue block too many). The others in the secondary colour.
struct ChosenSegment: ViewModifier {
    let chosen: Bool

    func body(content: Content) -> some View {
        content
            .foregroundStyle(chosen ? Sheet.primary : Sheet.secondary)
            .background { if chosen { Rectangle().fill(Sheet.segmentThumb) } }
    }
}

/// The switch at the end of a row: every switch in the app goes through it (`CardRow(isOn:)` and the rows that end in
/// one), the system switch in the user's accent (4.3; was the app's own ink switch). It carries the row's title as its hidden label, so VoiceOver says what it turns on
/// (the title the row shows is a separate text).
struct RowSwitch: View {
    let title: String
    @Binding var isOn: Bool
    @Environment(\.settingsCards) private var onSheet
    @Environment(\.controlSize) private var controlSize

    var body: some View {
        // A sheet's rows take the small switch, as System Settings' do; a mode tile keeps its own (.mini) size.
        let size: ControlSize = onSheet && (controlSize == .regular || controlSize == .large) ? .small : controlSize
        if UISnapshots.active && !UISnapshots.live {
            // 4.5: the off-screen pictures' AppKit switch drew as in a background window (on in pale grey) even with the
            // window key; they draw the key window's switch instead. The app and the live run keep the system's.
            Toggle(title, isOn: $isOn).toggleStyle(KeyWindowSwitchStyle(size: size)).labelsHidden()
        } else {
            Toggle(title, isOn: $isOn).toggleStyle(.switch).labelsHidden().controlSize(size).tint(Sheet.accent)
        }
    }
}

/// The system switch as a key window draws it: on in the accent, the round knob inside the track (1pt inset), AppKit's
/// proportions (38 × 22 track, 20 knob at the small size). Off-screen pictures only (`RowSwitch`).
struct KeyWindowSwitchStyle: ToggleStyle {
    let size: ControlSize

    private var scale: CGFloat {
        switch size {
        case .mini: return 0.75
        case .small: return 1
        default: return 1.2
        }
    }

    func makeBody(configuration: Configuration) -> some View {
        // 4.6: the knob had been taller than the track and stuck out past it in light mode.
        let track = CGSize(width: 38 * scale, height: 22 * scale)
        let inset: CGFloat = 1
        let knob = track.height - 2 * inset
        let on = configuration.isOn
        return ZStack(alignment: on ? .trailing : .leading) {
            Capsule().fill(on ? Sheet.accent : Sheet.switchOff)
            Circle()
                .fill(Color.white)
                .shadow(color: Color.black.opacity(0.18), radius: 0.5, y: 0.5)
                .frame(width: knob, height: knob)
                .padding(inset)
        }
        .frame(width: track.width, height: track.height)
        .contentShape(Rectangle())
        .onTapGesture { configuration.isOn.toggle() }
        .accessibilityElement()
        .accessibilityAddTraits(.isButton)
        .accessibilityValue(on ? L("开", "On") : L("关", "Off"))
    }
}

/// A hairline between a card's rows. On a sheet (`settingsCards`) it runs across the rows' whole width; elsewhere it
/// starts at `inset`, by default the rows' inset (14).
struct CardDivider: View {
    var inset: CGFloat? = nil
    @Environment(\.settingsCards) private var onSheet

    var body: some View {
        if onSheet {
            // On a sheet (round 11) the hairline on top of the next row: across the rows' whole width (a fold's rows are
            // set in by their container, so theirs starts at the fold's indent). `inset` is for the cards elsewhere.
            SheetHairline()
        } else {
            Rectangle()
                .fill(Theme.hairline)
                .frame(height: 1)
                .padding(.leading, inset ?? RowMetrics.inset)
        }
    }
}

/// Views laid out left to right in rows, starting a new row where the next one doesn't fit (chips such as the
/// vocabulary's terms). Each row's views are centred on the row; a view wider than the whole width is offered that
/// width. The same layout as Windows' `ChipPanel`.
struct ChipFlow: Layout {
    var spacing: CGFloat = Space.s
    var lineSpacing: CGFloat = Space.s

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let (_, size) = arrange(width: proposal.width ?? .infinity, subviews: subviews)
        return size
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        let (frames, _) = arrange(width: bounds.width, subviews: subviews)
        for (subview, frame) in zip(subviews, frames) {
            subview.place(at: CGPoint(x: bounds.minX + frame.minX, y: bounds.minY + frame.minY),
                          proposal: ProposedViewSize(frame.size))
        }
    }

    /// Each view's frame, and the size of them all.
    private func arrange(width: CGFloat, subviews: Subviews) -> ([CGRect], CGSize) {
        var sizes: [CGSize] = []
        for subview in subviews {
            var size = subview.sizeThatFits(.unspecified)
            if width.isFinite, size.width > width {
                size = subview.sizeThatFits(ProposedViewSize(width: width, height: nil))
                size.width = min(size.width, width)
            }
            sizes.append(size)
        }
        // Rows first (the indices each holds), then each view centred on its row's height.
        var rows: [[Int]] = []
        var x: CGFloat = 0
        for (index, size) in sizes.enumerated() {
            if rows.isEmpty || (x > 0 && x + size.width > width) {
                rows.append([])
                x = 0
            }
            rows[rows.count - 1].append(index)
            x += size.width + spacing
        }
        var frames = [CGRect](repeating: .zero, count: sizes.count)
        var y: CGFloat = 0
        var widest: CGFloat = 0
        for row in rows {
            let height = row.map { sizes[$0].height }.max() ?? 0
            var left: CGFloat = 0
            for index in row {
                let size = sizes[index]
                frames[index] = CGRect(x: left, y: y + (height - size.height) / 2, width: size.width, height: size.height)
                left += size.width + spacing
            }
            widest = max(widest, left - spacing)
            y += height + lineSpacing
        }
        let height = rows.isEmpty ? 0 : y - lineSpacing
        return (frames, CGSize(width: width.isFinite ? width : widest, height: height))
    }
}

/// A keyboard key cap: a flat face with a 1 px outline (4.4b: no lip under it, the raised look read as a rendered
/// key). Large ones are 44 wide, wider only for a longer name.
struct KeyCap: View {
    let text: String
    var large = false

    var body: some View {
        let key = RoundedRectangle(cornerRadius: Radius.keycap, style: .continuous)
        Text(text)
            .font(.system(size: large ? 17 : 12, weight: .semibold, design: .rounded)) // token-exempt: keycap glyph
            .foregroundStyle(.primary)
            // A key's name on one line at its own width, whatever the row offers ("F / n" in a squeezed chord).
            .lineLimit(1)
            .fixedSize()
            .padding(.horizontal, large ? 6 : 7)
            .frame(minWidth: large ? 44 : 22, minHeight: large ? 38 : 22)
            .background {
                ZStack {
                    key.fill(KeyCapColors.face)
                    key.strokeBorder(KeyCapColors.border, lineWidth: 1)
                }
            }
    }
}

struct KeyCaps: View {
    let caps: [String]
    var large = false

    var body: some View {
        HStack(spacing: large ? Space.s : Space.xs) {
            ForEach(Array(caps.enumerated()), id: \.offset) { _, cap in KeyCap(text: cap, large: large) }
        }
    }
}

/// An inline banner for warnings and hints: a neutral fill, with the symbol carrying the state's colour (the warning
/// triangle in the system's own yellow).
struct Banner<Trailing: View>: View {
    let symbol: String
    let color: Color
    let text: String
    @ViewBuilder var trailing: Trailing
    @Environment(\.settingsCards) private var onSheet

    var body: some View {
        if onSheet {
            // On a sheet (round 11): flat, a 1 px outline in the state's colour round the text, no fill.
            let shape = RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
            HStack(alignment: .center, spacing: Sheet.controlGap) {
                Image(systemName: symbol)
                    .symbolRenderingMode(symbol == "exclamationmark.triangle.fill" ? SymbolRenderingMode.multicolor : SymbolRenderingMode.monochrome)
                    .foregroundStyle(color)
                    .font(.icon(IconSize.regular, weight: .semibold))
                Text(text)
                    .textStyle(.body)
                    .foregroundStyle(Sheet.primary)
                    .fixedSize(horizontal: false, vertical: true)
                Spacer(minLength: Space.s)
                trailing
            }
            .padding(.horizontal, Space.m)
            .padding(.vertical, Space.s)
            .overlay(shape.strokeBorder(color.opacity(0.45), lineWidth: 1).allowsHitTesting(false))
        } else {
            let shape = RoundedRectangle(cornerRadius: Radius.banner, style: .continuous)
            HStack(alignment: .center, spacing: 10) {
                Image(systemName: symbol)
                    .symbolRenderingMode(symbol == "exclamationmark.triangle.fill" ? SymbolRenderingMode.multicolor : SymbolRenderingMode.monochrome)
                    .foregroundStyle(color)
                    .font(.icon(IconSize.regular, weight: .semibold))
                Text(text).textStyle(.body).fixedSize(horizontal: false, vertical: true)
                Spacer(minLength: Space.s)
                trailing
            }
            .padding(.horizontal, Space.m)
            .padding(.vertical, 9)
            .background(shape.fill(Color.primary.opacity(0.05)))
            .overlay(shape.strokeBorder(Color.primary.opacity(0.08)))
        }
    }
}

/// Plain button with a hover highlight, for list rows and footer actions.
struct HoverButtonStyle: ButtonStyle {
    var cornerRadius: CGFloat = 8

    func makeBody(configuration: Configuration) -> some View {
        HoverBody(configuration: configuration, cornerRadius: cornerRadius)
    }

    private struct HoverBody: View {
        let configuration: Configuration
        let cornerRadius: CGFloat
        @State private var hovering = false

        var body: some View {
            configuration.label
                .contentShape(Rectangle())
                .background(
                    RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                        .fill(Color.primary.opacity(configuration.isPressed ? 0.1 : hovering ? 0.055 : 0))
                )
                .onHover { hovering = $0 }
        }
    }
}

/// A button outside the sheets (the onboarding, the Ask card, the menu-bar panel), drawn as the system's: `prominent`
/// is the default button, the user's accent with white text (4.3: was an ink fill); else a plain bordered one. Drawn by
/// the app, not `.borderedProminent`, because the Ask card's panel is never key and AppKit greyed the accent there.
/// `large` is the onboarding's footer size (at least 120 wide, as on Windows), else a small control's. Disabled, a
/// default button loses its fill, as AppKit's does.
struct InkButtonStyle: ButtonStyle {
    var prominent = true
    var large = true

    func makeBody(configuration: Configuration) -> some View {
        InkBody(configuration: configuration, prominent: prominent, large: large)
    }

    private struct InkBody: View {
        let configuration: Configuration
        let prominent: Bool
        let large: Bool
        @Environment(\.isEnabled) private var isEnabled
        @State private var hovering = false

        var body: some View {
            let shape = RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
            let pressed = configuration.isPressed
            let filled = prominent && isEnabled
            configuration.label
                .font((large ? TextStyle.body : TextStyle.caption).font())
                .foregroundStyle(filled ? Sheet.onAccent : Sheet.primary)
                .lineLimit(1)
                .padding(.horizontal, large ? Space.l + Space.xs : Space.s)
                .padding(.vertical, large ? Space.s : Space.xs)
                .frame(minWidth: large ? 120 : nil)
                .background {
                    if filled {
                        shape.fill(Sheet.accent)
                            .overlay(shape.fill(Color.black.opacity(pressed ? 0.15 : 0)))
                    } else {
                        ControlSurface(fill: hovering || pressed ? Sheet.controlFillHover : Sheet.controlFill)
                    }
                }
                .contentShape(shape)
                .opacity(isEnabled ? 1 : 0.5)
                .onHover { hovering = $0 }
        }
    }
}

// MARK: - The quiet sheet (round 11)

/// The sheet's 1 px line (`sheet.hairline`): under a section's label and on top of every row after the first.
struct SheetHairline: View {
    var body: some View {
        Rectangle()
            .fill(Sheet.hairline)
            .frame(height: 1)
            .frame(maxWidth: .infinity)
            .accessibilityHidden(true)
    }
}

/// A button on a sheet (4.3): the control's height and corners, on a `ControlSurface` (fill and 1 px border; a step darker
/// under the pointer), 13 pt text. `popUp` is a menu's look: the value in a softer colour and the system's up-down chevron.
/// `prominent` is the default button: the user's accent with white text (4.3: was ink), unfilled while disabled. `PageScaffold` sets
/// it on every sheet, so a button there that names no style of its own takes it. Disabled, it fades to 40 %.
struct SheetButtonStyle: ButtonStyle {
    var popUp = false
    var prominent = false

    func makeBody(configuration: Configuration) -> some View {
        SheetButtonBody(configuration: configuration, popUp: popUp, prominent: prominent)
    }

    private struct SheetButtonBody: View {
        let configuration: Configuration
        let popUp: Bool
        let prominent: Bool
        @Environment(\.isEnabled) private var isEnabled
        @State private var hovering = false

        var body: some View {
            let shape = RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
            let pressed = configuration.isPressed
            let filled = prominent && isEnabled
            HStack(spacing: Space.s) {
                configuration.label
                    .lineLimit(1)
                if popUp {
                    Image(systemName: "chevron.up.chevron.down")
                        .font(.icon(IconSize.small, weight: .semibold))
                        .imageScale(.small)
                        .foregroundStyle(Sheet.secondary)
                        .accessibilityHidden(true)
                }
            }
            .textStyle(.body)
            .foregroundStyle(filled ? Sheet.onAccent : popUp ? Sheet.primary.opacity(0.8) : Sheet.primary)
            .padding(.leading, popUp ? 10 : Space.m)
            .padding(.trailing, popUp ? Space.s : Space.m)
            .frame(height: Sheet.controlHeight)
            .background {
                if filled {
                    shape.fill(Sheet.accent)
                        .overlay(shape.fill(Color.black.opacity(pressed ? 0.15 : 0)))
                } else {
                    ControlSurface(fill: hovering || pressed ? Sheet.controlFillHover : Sheet.controlFill)
                        .overlay(shape.fill(Color.primary.opacity(pressed ? 0.06 : 0)))
                }
            }
            .contentShape(shape)
            .opacity(isEnabled ? 1 : 0.4)
            .onHover { hovering = $0 }
        }
    }
}

/// A link-like action on a sheet ("Show log", "Project page"): plain text in the link colour. Its text sits on its own
/// edges (round 11a: it ended 4 pt inside the column's edge), the hit area 4 pt past them. 4.8: no "›" after a link (it
/// read as a web link); a real action is a small bordered button instead.
struct SheetLinkButtonStyle: ButtonStyle {
    var style: TextStyle = .detail
    /// A small symbol after the words: `chevron.down` for a menu. `chevron.right` is dropped (4.8).
    var glyph: String? = nil
    /// One before them, such as `plus`.
    var leading: String? = nil

    func makeBody(configuration: Configuration) -> some View {
        LinkBody(configuration: configuration, style: style, glyph: glyph, leading: leading)
    }

    private struct Glyph: View {
        let name: String

        var body: some View {
            Image(systemName: name)
                .font(.icon(IconSize.small, weight: .semibold))
                .imageScale(.small)
                .accessibilityHidden(true)
        }
    }

    private struct LinkBody: View {
        let configuration: Configuration
        let style: TextStyle
        let glyph: String?
        let leading: String?
        @Environment(\.isEnabled) private var isEnabled
        @State private var hovering = false

        var body: some View {
            HStack(spacing: Space.xs) {
                if let leading { Glyph(name: leading) }
                configuration.label
                    .textStyle(style)
                    .lineLimit(1)
                if let glyph, glyph != "chevron.right" { Glyph(name: glyph) }
            }
            // 4.5: the system's link colour (was the quiet secondary), a step darker under the pointer.
            .foregroundStyle(Sheet.link)
            .opacity(hovering || configuration.isPressed ? 0.75 : 1)
            .padding(.horizontal, Space.xs)
            .frame(minHeight: Sheet.controlHeight)
            .contentShape(Rectangle())
            .opacity(isEnabled ? 1 : 0.4)
            .onHover { hovering = $0 }
            .padding(.horizontal, -Space.xs)
        }
    }
}

/// A pop-up on a sheet (round 11 §2): the chosen value in a filled 26 pt button with a chevron, and the choices in a menu
/// with a check at the chosen one. `options` is a picker's content, the same `Text(…).tag(…)` items (and `Divider()`s) as
/// for a `Picker`. `value` is what the button shows: the chosen option's name. VoiceOver reads it as `title`, `value`.
struct SheetPopUp<Value: Hashable, Options: View>: View {
    let title: String
    @Binding var selection: Value
    let value: String
    @ViewBuilder var options: Options

    /// The longest a value runs in the button before it is cut in the middle ("MacBook Pro Mic…phone"), so a long device
    /// name doesn't push the row's title aside. The whole name is in the menu and the tooltip.
    static var longest: Int { 34 }

    private var shown: String {
        guard value.count > Self.longest else { return value }
        let half = (Self.longest - 1) / 2
        return String(value.prefix(half)) + "…" + String(value.suffix(Self.longest - 1 - half))
    }

    var body: some View {
        Menu {
            Picker(title, selection: $selection) { options }
                .pickerStyle(.inline)
                .labelsHidden()
        } label: {
            Text(shown)
        }
        .menuStyle(.button)
        .buttonStyle(SheetButtonStyle(popUp: true))
        .menuIndicator(.hidden)
        .fixedSize()
        // The value alone, without the chevron after it (`SheetButtonStyle`'s padding and gap), for the ink check (WO-176).
        .textRect(shown, insets: EdgeInsets(top: 0, leading: 10, bottom: 0, trailing: 2 * Space.s + IconSize.small))
        .help(value)
        .accessibilityLabel(title)
        .accessibilityValue(value)
    }
}

/// A number on a sheet (round 11 §2): the figure in a filled 26 pt field with its unit inside it in the secondary colour
/// ("97 wpm"), and small arrows that step it. Typing a number out of `range` keeps it inside.
struct SheetNumberField: View {
    let title: String
    @Binding var value: Int
    let range: ClosedRange<Int>
    var step = 1
    let unit: String

    private var clamped: Binding<Int> {
        Binding(get: { value }, set: { value = min(max($0, range.lowerBound), range.upperBound) })
    }

    var body: some View {
        HStack(spacing: Space.xs) {
            TextField("", value: clamped, format: .number)
                .accessibilityLabel(title)
                .textFieldStyle(.plain)
                .multilineTextAlignment(.trailing)
                .textStyle(.body, numeric: true)
                .foregroundStyle(Sheet.primary)
                .frame(width: CGFloat(max(2, String(range.upperBound).count)) * 8 + Space.xs)
            Text(unit)
                .textStyle(.body)
                .foregroundStyle(Sheet.secondary)
                .lineLimit(1)
                .accessibilityHidden(true)
            Stepper(title, value: clamped, in: range, step: step)
                .labelsHidden()
                .controlSize(.mini)
        }
        .padding(.leading, 10)
        .padding(.trailing, Space.xs)
        .frame(height: Sheet.controlHeight)
        .background(ControlSurface())
        .fixedSize()
        .accessibilityElement(children: .contain)
    }
}

/// A status value at a row's end on a sheet ("✓ Allowed"): secondary text with a small check, no pill.
struct SheetStatus: View {
    let text: String
    var symbol: String? = "checkmark"

    var body: some View {
        HStack(spacing: 6) {
            if let symbol {
                Image(systemName: symbol)
                    .font(.icon(IconSize.small, weight: .medium))
                    .accessibilityHidden(true)
            }
            Text(text).textStyle(.body).lineLimit(1)
        }
        .foregroundStyle(Sheet.secondary)
        .fixedSize()
        .accessibilityElement(children: .combine)
    }
}

/// Two sections side by side where two columns fit, both as tall as the taller, so what stands under them starts on one line
/// and panels that fill (`CardSection.fills`) end on one; one under the other where they don't (4.0: AI providers' pairs,
/// Words beside You). Always two views.
struct SheetPairs: Layout {
    /// The second section's own width; nil: both as wide as each other.
    var second: CGFloat? = nil

    /// The two widths side by side, or nil where one goes under the other.
    private func widths(_ width: CGFloat) -> (CGFloat, CGFloat)? {
        guard width >= Sheet.twoColumnsFrom else { return nil }
        let right = second ?? (width - Sheet.gutter) / 2
        return (width - Sheet.gutter - right, right)
    }

    private func height(_ subview: LayoutSubview, _ width: CGFloat) -> CGFloat {
        subview.sizeThatFits(ProposedViewSize(width: width, height: nil)).height
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = proposal.width.flatMap { $0.isFinite ? $0 : nil } ?? Sheet.columnMax
        // One section alone has the whole width (Words with no room for You beside it).
        if subviews.count == 1 { return CGSize(width: width, height: height(subviews[0], width)) }
        guard subviews.count == 2 else { return CGSize(width: width, height: 0) }
        guard let (left, right) = widths(width) else {
            return CGSize(width: width, height: height(subviews[0], width) + Space.xl + height(subviews[1], width))
        }
        return CGSize(width: width, height: max(height(subviews[0], left), height(subviews[1], right)))
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        if subviews.count == 1 {
            return subviews[0].place(at: CGPoint(x: bounds.minX, y: bounds.minY), anchor: .topLeading,
                                     proposal: ProposedViewSize(width: bounds.width, height: nil))
        }
        guard subviews.count == 2 else { return }
        guard let (left, right) = widths(bounds.width) else {
            let first = height(subviews[0], bounds.width)
            let offered = ProposedViewSize(width: bounds.width, height: nil)
            subviews[0].place(at: CGPoint(x: bounds.minX, y: bounds.minY), anchor: .topLeading, proposal: offered)
            subviews[1].place(at: CGPoint(x: bounds.minX, y: bounds.minY + first + Space.xl), anchor: .topLeading, proposal: offered)
            return
        }
        subviews[0].place(at: CGPoint(x: bounds.minX, y: bounds.minY), anchor: .topLeading,
                          proposal: ProposedViewSize(width: left, height: bounds.height))
        subviews[1].place(at: CGPoint(x: bounds.maxX - right, y: bounds.minY), anchor: .topLeading,
                          proposal: ProposedViewSize(width: right, height: bounds.height))
    }
}

/// Two columns of a sheet's sections (round 11 §1): side by side and equal, `Sheet.gutter` apart, when the width it's
/// given is at least `Sheet.twoColumnsFrom`; below that one column of at most `Sheet.singleColumnMax`, at the leading
/// edge, the left sections first and then the right ones, `Space.xl` apart as sections are. Sections never split. Each
/// column is a `VStack` of its sections, `Space.xl` apart. Landings and VoiceOver go left column first.
///
/// `last` (optional) holds sections that close the page: when two columns stand, each goes under whichever column ends
/// higher, measured (the left on a tie; `ColumnBalance`, WO-54), so the columns end together rather than one leaving a
/// hole; in one column they come after the right column's sections, so they end the page rather than its middle (round
/// 11a). Each section of `last` is placed on its own. One marked `.staysInLeftColumn()` (WO-169: Keys & modes' Finish and
/// send and More shortcuts, which are keys) stands in the left column whichever ends higher.
///
///     SheetColumns {
///         CardSection(title: …) { … }      // left
///     } right: {
///         CardSection(title: …) { … }      // right
///     } last: {
///         CardSection(title: …) { … }      // under the shorter column; last of all in one column
///     }
struct SheetColumns<Left: View, Right: View, Last: View>: View {
    @ViewBuilder var left: Left
    @ViewBuilder var right: Right
    @ViewBuilder var last: Last
    /// On a page of one column (WO-101): one under the other at the full width.
    @Environment(\.sheetSingleColumn) private var single

    init(@ViewBuilder left: () -> Left, @ViewBuilder right: () -> Right, @ViewBuilder last: () -> Last) {
        self.left = left()
        self.right = right()
        self.last = last()
    }

    var body: some View {
        SheetColumnsLayout(single: single) {
            VStack(alignment: .leading, spacing: Space.xl) { left }
            VStack(alignment: .leading, spacing: Space.xl) { right }
            // A subview each, so each can go under the column that ends higher.
            Group { last }
        }
    }
}

extension SheetColumns where Last == EmptyView {
    /// Two columns with nothing set apart to close the page.
    init(@ViewBuilder left: () -> Left, @ViewBuilder right: () -> Right) {
        self.init(left: left, right: right, last: { EmptyView() })
    }
}

/// Marks a section of `SheetColumns`' `last` that always stands in the left column when two stand (WO-169), whichever
/// column ends higher.
private struct StaysInLeftColumn: LayoutValueKey {
    static let defaultValue = false
}

extension View {
    /// In `SheetColumns`' `last`: always under the left column's sections when two columns stand (WO-169: Keys & modes'
    /// Finish and send and More shortcuts, which belong with the keys). In one column it closes the page, after the right
    /// column's sections, as any closing section.
    func staysInLeftColumn() -> some View {
        layoutValue(key: StaysInLeftColumn.self, value: true)
    }
}

/// `SheetColumns`' layout: the left column, the right one, then each section that closes the page (`last`): under the
/// column that ends higher when two stand (`ColumnBalance`), or always the left one (marked `staysInLeftColumn`), and
/// after the right one in one column. An empty one takes no room and no gap.
struct SheetColumnsLayout: Layout {
    /// A page of one column's (WO-101): one column at the full width offered.
    var single = false

    /// The two columns' heights as last placed side by side (closing sections included), or nil when no placing since the
    /// snapshots reset it was side by side. The snapshots write them to layout.txt (WO-101), where check_snapshots.py fails a two-column page whose
    /// taller column is over `Sheet.columnRatioMax` its shorter. Only kept in the snapshots.
    nonisolated(unsafe) static var lastPlaced: (left: CGFloat, right: CGFloat)?

    /// The width of one column and whether the two stand side by side, for a width offered.
    func columns(for width: CGFloat) -> (width: CGFloat, sideBySide: Bool) {
        if single { return (width, false) }
        if width >= Sheet.twoColumnsFrom { return ((width - Sheet.gutter) / 2, true) }
        return (min(width, Sheet.singleColumnMax), false)
    }

    /// The column each subview stands in (0 left, 1 right) when two stand: the left column's, the right's, the closing
    /// sections that stay in the left one, then the others as `ColumnBalance` places them.
    private func lanes(_ heights: [CGFloat], _ subviews: Subviews) -> [Int] {
        guard heights.count > 2 else { return Array([0, 1].prefix(heights.count)) }
        let closing = Array(heights.indices.dropFirst(2))
        let stays = closing.filter { subviews[$0][StaysInLeftColumn.self] }
        let free = closing.filter { !subviews[$0][StaysInLeftColumn.self] }
        let left = stacked([heights[0]] + stays.map { heights[$0] })
        let placed = ColumnBalance.lanes(left: Double(left), right: Double(heights[1]), closing: free.map { Double(heights[$0]) },
                                         gap: Double(Space.xl))
        var lanes = [Int](repeating: 0, count: heights.count)
        lanes[1] = 1
        for (index, lane) in zip(free, placed) { lanes[index] = lane }
        return lanes
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let offered = proposal.width.flatMap { $0.isFinite ? $0 : nil } ?? Sheet.columnMax
        let (column, sideBySide) = columns(for: offered)
        let heights = subviews.map { $0.sizeThatFits(ProposedViewSize(width: column, height: nil)).height }
        let height: CGFloat
        if sideBySide {
            let lanes = self.lanes(heights, subviews)
            let left = stacked(zip(heights, lanes).filter { $0.1 == 0 }.map(\.0))
            let right = stacked(zip(heights, lanes).filter { $0.1 == 1 }.map(\.0))
            height = max(left, right)
        } else {
            height = stacked(heights)
        }
        return CGSize(width: offered, height: height)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        let (column, sideBySide) = columns(for: bounds.width)
        let size = ProposedViewSize(width: column, height: nil)
        let heights = subviews.map { $0.sizeThatFits(size).height }
        let lanes = sideBySide ? self.lanes(heights, subviews) : [Int](repeating: 0, count: subviews.count)
        // Kept only from a side-by-side placing: another sheet in one column (a narrower pass, a sheet elsewhere in the
        // window) placed after the page's two columns must not wipe them (the snapshots reset this before each picture).
        if UISnapshots.active, sideBySide {
            Self.lastPlaced = (stacked(zip(heights, lanes).filter { $0.1 == 0 }.map(\.0)),
                               stacked(zip(heights, lanes).filter { $0.1 == 1 }.map(\.0)))
        }
        // Where the next subview goes in each column: one column uses the first.
        var y: [CGFloat] = [bounds.minY, bounds.minY]
        for index in subviews.indices {
            let subview = subviews[index]
            let lane = lanes[index]
            let x = bounds.minX + CGFloat(lane) * (column + Sheet.gutter)
            subview.place(at: CGPoint(x: x, y: y[lane]), anchor: .topLeading, proposal: size)
            if heights[index] > 0 { y[lane] += heights[index] + Space.xl }
        }
    }

    /// One column: the heights one under the other, `Space.xl` between those that aren't empty.
    private func stacked(_ heights: [CGFloat]) -> CGFloat {
        let shown = heights.filter { $0 > 0 }
        return shown.reduce(0, +) + CGFloat(max(0, shown.count - 1)) * Space.xl
    }
}

// MARK: - Bounded lists (WO-51)

/// How far a list of rows may grow on a page (WO-51): no section grows with its data, so a page keeps its proportions
/// with 5 terms or 100, 3 apps or 40, and in two columns a long list doesn't stretch its column past the other. The same
/// numbers on Windows (`BoundedList`).
enum BoundedListMetrics {
    /// The most a list shows before it scrolls inside its panel: about seven rows. It ends partway into a row
    /// (`ListCut`), so the row cut by the edge says there is more.
    static let maxHeight: CGFloat = 340 // metric: list.maxHeight
    /// A list whose rows open in place (a provider's key, an app's settings, a snippet's editor): room for one open row.
    static let tallMaxHeight: CGFloat = 520 // metric: list.maxHeightTall
    /// From this many rows a list has a search field over it.
    static let searchFrom = 9 // metric: list.searchFrom
    /// The fade over an edge with more rows past it.
    static let edgeFade: CGFloat = 24 // metric: list.edgeFade
    /// Past this many rows a list makes a row only as it comes near what can be seen (WO-190).
    static let lazyFrom = 60 // metric: list.lazyFrom
    /// How many of such a list's first rows are measured for its height (`ListCut`): more than can stand in `tallMaxHeight`.
    static let measured = 16
}

/// A section's list of rows that never grows without bound (WO-51). Up to `maxHeight` it is the rows, a hairline between
/// them, as the section's other rows are; past it, it scrolls inside the panel (the scroller at the panel's edge), with a
/// fade over the edge that has more rows past it. From `BoundedListMetrics.searchFrom` rows it has a search field over
/// it (`searchKey` gives an item's text, `ListFilter` keeps the rows it finds), unless the page filters it from a field
/// of its own (`query`, the vocabulary's add field). `divided`: rows stand above it in the section, so a hairline goes on
/// top of its first row (or its field). `reveal`: an item brought into view inside the list, the least scroll that shows
/// it, when it changes (a row just opened or added). Past `BoundedListMetrics.lazyFrom` rows, a row is made as it comes near
/// what can be seen (WO-190). Rows that open in place stay in the list; give such a list `BoundedListMetrics.tallMaxHeight`.
/// `rowHeight`: every row is this tall, the hairline over it included (4.0, the vocabulary's words), so nothing is measured
/// and a keystroke lays out only the rows it brings.
struct BoundedList<Item: Identifiable, Row: View>: View {
    let items: [Item]
    var searchPrompt: String = ""
    var searchKey: ((Item) -> String)? = nil
    /// The page's own field's text, filtering the list in place of a field of the list's own.
    var query: String? = nil
    var maxHeight: CGFloat = BoundedListMetrics.maxHeight
    var divided = false
    var reveal: Item.ID? = nil
    /// How many rows there are without the page's own filter, for a page that passes the ones it leaves; nil: `items`' count.
    var held: Int? = nil
    var rowHeight: CGFloat? = nil
    @ViewBuilder var row: (Item) -> Row

    @State private var ownQuery = ""
    /// The rows' height as last measured; until then, a sheet row's each.
    @State private var contentHeight: CGFloat?
    @State private var edges = ScrollEdges()
    /// Each row's height with its hairline, as last measured: where the list ends cuts one visibly (`ListCut`).
    @State private var rowHeights: [Item.ID: CGFloat] = [:]
    /// Every made row's height, for one that moves up among a long list's first (a word just starred, WO-200): the list's
    /// end is right at once. Not in the view's state, so scrolling draws nothing again.
    @State private var everyHeight = Heights()
    /// The rows' texts folded for the search, once each (WO-215): folding is most of its work, the same at every keystroke.
    @State private var folds = Folds()

    private final class Heights {
        var byID: [Item.ID: CGFloat] = [:]
        /// The last row's made: what a long list's row is taken to be until it's made.
        var last: CGFloat?
    }

    private final class Folds {
        private var byID: [Item.ID: (key: String, folded: ListFilter.Folded)] = [:]

        func folded(_ id: Item.ID, key: String) -> ListFilter.Folded {
            if let known = byID[id], known.key == key { return known.folded }
            let folded = ListFilter.Folded(key)
            byID[id] = (key, folded)
            return folded
        }
    }

    private struct ScrollEdges: Equatable {
        var top = false
        var bottom = false
    }

    /// The list's own search field shows: long enough, or something is typed in it (so removing a row while searching
    /// doesn't take the field away under the pointer).
    private var searches: Bool {
        query == nil && searchKey != nil && (items.count >= BoundedListMetrics.searchFrom || !ownQuery.isEmpty)
    }

    private var shown: [Item] {
        guard let searchKey else { return items }
        let text = query ?? (searches ? ownQuery : "")
        return ListFilter.filter(items, query: text, folded: { folds.folded($0.id, key: searchKey($0)) })
    }

    /// A row's height as far as it's known.
    private func height(of id: Item.ID, isLong: Bool) -> CGFloat {
        rowHeight ?? rowHeights[id] ?? everyHeight.byID[id] ?? (isLong ? everyHeight.last : nil) ?? RowMetrics.sheetMinHeight
    }

    var body: some View {
        let shown = shown
        // By what the list holds, not by what the search leaves of it, so typing doesn't make every row again.
        let isLong = (held ?? items.count) > BoundedListMetrics.lazyFrom
        let counted = CGFloat(max(shown.count, 1)) * (rowHeight ?? RowMetrics.sheetMinHeight)
        let natural = rowHeight == nil ? contentHeight ?? counted : counted
        let scrolls = natural > maxHeight + 1
        // Past its most, the list ends partway into a row, so the row cut by the edge says there is more (WO-64).
        let first = isLong ? shown.prefix(BoundedListMetrics.measured) : shown[...]
        let cut = CGFloat(ListCut.height(rows: first.map { Double(height(of: $0.id, isLong: isLong)) },
                                         maxHeight: Double(maxHeight)))
        VStack(alignment: .leading, spacing: 0) {
            if searches {
                if divided { CardDivider() }
                SheetSearchField(prompt: searchPrompt, text: $ownQuery)
                    .padding(.vertical, RowMetrics.sheetVerticalPadding)
            }
            if !items.isEmpty {
                ScrollViewReader { proxy in
                    ScrollView(.vertical) {
                        RowStack(isLong: isLong) {
                            if let rowHeight { evenRows(shown, rowHeight) } else { measuredRows(shown, isLong: isLong) }
                            if shown.isEmpty, query == nil {
                                if divided || searches { CardDivider() }
                                Text(L("没有匹配“\(ownQuery)”的项", "Nothing matches “\(ownQuery)”"))
                                    .textStyle(.detail)
                                    .foregroundStyle(Sheet.secondary)
                                    .lineLimit(1)
                                    .frame(maxWidth: .infinity, minHeight: RowMetrics.sheetMinHeight, alignment: .leading)
                            }
                        }
                        // The scroller stands at the panel's edge, and a row's hover fill reaching past its ends isn't
                        // cut: the scroll view takes the panel's inset back, and its rows keep it.
                        .padding(.horizontal, Sheet.panelInset)
                        .onGeometryChange(for: CGFloat.self) { $0.size.height } action: { height in
                            // Past the most it only says that it scrolls: a long list's grows as its rows are made.
                            if self.rowHeight == nil { self.contentHeight = min(height, self.maxHeight + 2) }
                        }
                    }
                    .padding(.horizontal, -Sheet.panelInset)
                    .scrollBounceBehavior(.basedOnSize)
                    .scrollIndicators(scrolls ? .automatic : .never)
                    .frame(height: scrolls ? min(cut, maxHeight) : min(natural, maxHeight))
                    .onScrollGeometryChange(for: ScrollEdges.self) { geometry in
                        let offset = geometry.contentOffset.y + geometry.contentInsets.top
                        return ScrollEdges(top: offset > 1,
                                           bottom: offset + geometry.containerSize.height < geometry.contentSize.height - 1)
                    } action: { _, new in
                        edges = new
                    }
                    .overlay(alignment: .top) { EdgeFade(towardTop: true).opacity(scrolls && edges.top ? 1 : 0) }
                    .overlay(alignment: .bottom) { EdgeFade(towardTop: false).opacity(scrolls && edges.bottom ? 1 : 0) }
                    .animation(Motion.reduced ? nil : Motion.quick, value: edges)
                    .onChange(of: reveal) { _, id in
                        guard let id else { return }
                        // After the row has opened, so the scroll knows its height; the least scroll that shows it.
                        DispatchQueue.main.async {
                            withAnimation(Motion.reduced ? nil : Motion.standard) { proxy.scrollTo(id) }
                        }
                    }
                }
            }
        }
        .accessibilityElement(children: .contain)
    }

    /// The rows of a list that doesn't measure them, a hairline over each.
    private func evenRows(_ shown: [Item], _ height: CGFloat) -> some View {
        ForEach(shown) { item in
            VStack(alignment: .leading, spacing: 0) {
                CardDivider()
                row(item).frame(maxHeight: .infinity)
            }
            .frame(height: height)
        }
    }

    private func measuredRows(_ shown: [Item], isLong: Bool) -> some View {
        ForEach(Array(shown.enumerated()), id: \.element.id) { index, item in
            let taken = height(of: item.id, isLong: isLong)
            VStack(alignment: .leading, spacing: 0) {
                if index > 0 || divided || searches { CardDivider() }
                row(item)
            }
            .id(item.id)
            .onGeometryChange(for: CGFloat.self) { $0.size.height } action: { height in
                self.everyHeight.byID[item.id] = height
                self.everyHeight.last = height
                // Scrolling a long list makes rows: only the first ones' heights are used.
                guard !isLong || index < BoundedListMetrics.measured else { return }
                // Drawn again only when the list was drawn with another height: a keystroke's new
                // rows are as tall as the ones before (WO-215).
                if (self.rowHeights[item.id] ?? taken) != height { self.rowHeights[item.id] = height }
            }
        }
    }

    /// The rows, all made at once or, in a long list, as they come near what can be seen.
    private struct RowStack<Rows: View>: View {
        let isLong: Bool
        @ViewBuilder var rows: Rows

        var body: some View {
            if isLong {
                LazyVStack(alignment: .leading, spacing: 0) { rows }
            } else {
                VStack(alignment: .leading, spacing: 0) { rows }
            }
        }
    }

    /// The panel's colour fading to nothing over the list's edge, the panel's whole width; never in the way of a click.
    private struct EdgeFade: View {
        let towardTop: Bool

        var body: some View {
            LinearGradient(colors: [Sheet.panel, Sheet.panel.opacity(0)],
                           startPoint: towardTop ? .top : .bottom, endPoint: towardTop ? .bottom : .top)
                .frame(height: BoundedListMetrics.edgeFade)
                .padding(.horizontal, -Sheet.panelInset)
                .allowsHitTesting(false)
                .accessibilityHidden(true)
        }
    }
}

/// What an empty field says, in the secondary colour (WO-223): a text of ours over the field, since SwiftUI draws a field's own
/// `prompt:` as dark as something typed, whatever colour it's given (9.7:1 beside 5.3:1). Every field's goes through here, a
/// `TextEditor`'s too, and `check_snapshots.py` measures it in the pictures. The field itself gets neither a title nor a
/// prompt (`TextField("", …)`), which it would draw under this one.
struct FieldPrompt: ViewModifier {
    let prompt: String
    /// What the field holds is nothing. What's in it before that knows (letters an input method is still composing, a number
    /// that counts once it's finished) hides the prompt all the same.
    let isEmpty: Bool
    /// The prompt is the field's name, for VoiceOver ("Search dictations"); else it's told as a hint while the field is empty.
    var isLabel = false
    var alignment: Alignment = .leading
    var insets = EdgeInsets()
    /// The text's style, for a field that sets its own under this; nil: the one it's in.
    var style: TextStyle? = nil
    /// It may take several lines, as the field does.
    var wraps = false
    @FocusState private var focused: Bool
    /// Whether the field's editor holds something, from the first key pressed in it on; nil at rest.
    @State private var typed: Bool?

    func body(content: Content) -> some View {
        named(content)
            .focused($focused)
            .onReceive(NotificationCenter.default.publisher(for: NSText.didChangeNotification)) { note in
                guard self.focused, let editor = note.object as? NSText else { return }
                self.typed = !editor.string.isEmpty
            }
            .onChange(of: focused) { _, now in if !now { self.typed = nil } }
            // Emptied or filled by something else than the keyboard: a ✕, a word added.
            .onChange(of: isEmpty) { self.typed = nil }
            .overlay(alignment: alignment) {
                if !prompt.isEmpty, typed.map({ !$0 }) ?? isEmpty { shown.padding(insets) }
            }
    }

    @ViewBuilder private func named(_ field: Content) -> some View {
        if isLabel {
            field.accessibilityLabel(prompt)
        } else {
            field.accessibilityHint(isEmpty ? prompt : "")
        }
    }

    @ViewBuilder private var shown: some View {
        if let style { text.textStyle(style) } else { text }
    }

    private var text: some View {
        Text(prompt)
            .foregroundStyle(Sheet.secondary)
            .lineLimit(wraps ? nil : 1)
            .textRect(prompt, measured: .prompt)
            .allowsHitTesting(false)
            .accessibilityHidden(true)
    }
}

extension View {
    /// What this field says while it's empty (see `FieldPrompt`). Before the field's own padding (`sheetField`), so it stands
    /// where the text will.
    func fieldPrompt(_ prompt: String, isEmpty: Bool, isLabel: Bool = false, alignment: Alignment = .leading) -> some View {
        modifier(FieldPrompt(prompt: prompt, isEmpty: isEmpty, isLabel: isLabel, alignment: alignment))
    }
}

/// A list's search field on a sheet (WO-51): a magnifier and the text on the control fill, the control's height and
/// corners, an accent ring while it has the focus (as the vocabulary's add field), a ✕ that clears it, and Esc clears it.
struct SheetSearchField: View {
    let prompt: String
    @Binding var text: String
    @FocusState private var focused: Bool

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
        HStack(spacing: Space.s) {
            Image(systemName: "magnifyingglass")
                .font(.icon(IconSize.small, weight: .semibold))
                .foregroundStyle(Sheet.secondary)
                .accessibilityHidden(true)
            TextField("", text: $text)
                .fieldPrompt(prompt, isEmpty: text.isEmpty, isLabel: true)
                .textFieldStyle(.plain)
                .textStyle(.body)
                .foregroundStyle(Sheet.primary)
                .multilineTextAlignment(.leading)
                .focused($focused)
                .onExitCommand { text = "" }
            if !text.isEmpty {
                Button { text = "" } label: {
                    Image(systemName: "xmark.circle.fill")
                        .font(.icon(IconSize.small, weight: .medium))
                        .foregroundStyle(Sheet.secondary)
                }
                .buttonStyle(.plain)
                .help(L("清除", "Clear"))
                .accessibilityLabel(L("清除", "Clear"))
            }
        }
        .padding(.horizontal, Space.m)
        .frame(maxWidth: .infinity, minHeight: Sheet.controlHeight, alignment: .leading)
        .background(ControlSurface())
        .overlay(shape.strokeBorder(Sheet.accent.opacity(focused ? 0.6 : 0), lineWidth: 1))
        .contentShape(shape)
        .onTapGesture { focused = true }
        .animation(Motion.reduced ? nil : Motion.quick, value: focused)
    }
}

extension String {
    /// The text on one line for a list of dictations (History's entries, Home's and the panel's Recent, WO-39, WO-52):
    /// its lines joined by " · " and a list's bullets dropped, so a dictated list reads as its items rather than "… -
    /// Update the changelog - Tag the build". `ListLine.of`, as on Windows.
    var asListLine: String { ListLine.of(self) }
}

extension Locale {
    /// The locale dates and times are written in: the system's own format when it's in the app's language (so an
    /// English UI in the UK still writes 26/09 and 24-hour time), otherwise the usual one for the app's language.
    static var app: Locale {
        let language = AppLanguage.resolved
        return AppLanguage.matching(Locale.current.identifier) == language ? .current : language.locale
    }
}

extension Date {
    /// "14:32" today, "Yesterday 09:10", otherwise "9/26 18:02" (in the app's language: "26.9. 18:02" in German).
    var shortStamp: String {
        let calendar = Calendar.current
        let time = appFormatted(time: .shortened)
        if calendar.isDateInToday(self) { return time }
        if calendar.isDateInYesterday(self) { return L("昨天", "Yesterday") + " " + time }
        return formatted(.dateTime.month(.defaultDigits).day().locale(.app)) + " " + time
    }

    /// The date and/or the time in the app's language (see `Locale.app`).
    func appFormatted(date: Date.FormatStyle.DateStyle = .omitted, time: Date.FormatStyle.TimeStyle = .omitted) -> String {
        formatted(Date.FormatStyle(date: date, time: time, locale: .app))
    }
}

/// A horizontal input level bar (green → red) with a peak marker.
struct LevelMeter: View {
    let level: Float
    let peak: Float

    var body: some View {
        GeometryReader { geometry in
            let width = geometry.size.width
            ZStack(alignment: .leading) {
                Capsule().fill(Color.primary.opacity(0.08))
                Capsule()
                    .fill(LinearGradient(colors: [.green, .green, .yellow, .orange, .red], startPoint: .leading, endPoint: .trailing))
                    .mask(alignment: .leading) {
                        Rectangle().frame(width: width * CGFloat(min(1, max(0, level))))
                    }
                Capsule()
                    .fill(Color.primary.opacity(0.55))
                    .frame(width: 2)
                    .offset(x: max(0, width * CGFloat(min(1, peak)) - 2))
                    .opacity(peak > 0.02 ? 1 : 0)
            }
        }
        .frame(height: 8)
        .animation(.linear(duration: 0.08), value: level)
    }
}

// MARK: A text editor's faded edges (WO-133)

/// The edges of a text editor's scroll view that have more text past them: the top once it's scrolled from its start,
/// the bottom while there's more below.
struct ScrollEdges: Equatable {
    var top = false
    var bottom = false
}

/// A text editor's text fades over `AskCardView.fadeHeight` at each edge it's scrolled past (WO-133), as the HUD's long
/// answer does (WO-122), rather than being cut flat. On the editor itself (the `TextEditor`, inside any padding, fill or
/// border), so only the text fades. Which edges fade is read from the editor's own scroll view (`ScrollEdgeProbe`); an
/// editor whose text fits fades nowhere.
struct EditorEdgeFade: ViewModifier {
    /// Off: the editor as it was, nothing added (Style's editors).
    var enabled = true
    @State private var edges = ScrollEdges()

    @ViewBuilder
    func body(content: Content) -> some View {
        if enabled { faded(content) } else { content }
    }

    private func faded(_ content: Content) -> some View {
        content
            .background(ScrollEdgeProbe { found in
                if self.edges != found { self.edges = found }
            }
            .accessibilityHidden(true))
            .mask {
                VStack(spacing: 0) {
                    LinearGradient(colors: [self.edges.top ? Color.clear : Color.black, Color.black],
                                   startPoint: .top, endPoint: .bottom)
                        .frame(height: AskCardView.fadeHeight)
                    Color.black
                    LinearGradient(colors: [Color.black, self.edges.bottom ? Color.clear : Color.black],
                                   startPoint: .top, endPoint: .bottom)
                        .frame(height: AskCardView.fadeHeight)
                }
            }
    }
}

/// A `NoteEditor`'s height (WO-137): `height`, or with `fitLines` the height of its text laid out at the field's width, as
/// the text view sets it (the field's inset all round, the line fragment's 5 pt in from each side), between the range's
/// bounds in lines. The sizing text is hidden under the editor and measured in the same layout pass, so the field is the
/// right height on its first frame (a snapshot has no later one to wait for).
struct EditorHeight: ViewModifier {
    let height: CGFloat
    let fitLines: ClosedRange<Int>?
    let text: String
    let style: TextStyle
    let inset: CGFloat

    /// The text to measure: a last line that's empty (the caret after a return) is a line of its own.
    private var measured: String {
        text.isEmpty || text.hasSuffix("\n") ? text + " " : text
    }

    @ViewBuilder
    func body(content: Content) -> some View {
        if let fitLines {
            // The lower bound's lines reserved by an empty text, the text itself up to the upper bound: as tall as the
            // taller of the two.
            ZStack(alignment: .topLeading) {
                Text(" ").textStyle(style).lineLimit(fitLines.lowerBound, reservesSpace: true)
                Text(measured).textStyle(style).lineLimit(fitLines.upperBound)
            }
            .padding(.horizontal, inset + 5) // spacing-exempt: the text view's line fragment padding, 5 pt in from each side
            .padding(.top, inset)
            // A little room under the last line, so a line the text view wraps a hair later than Text isn't cut.
            .padding(.bottom, inset + Space.xs)
            .frame(maxWidth: .infinity, alignment: .topLeading)
            .hidden()
            .accessibilityHidden(true)
            .overlay { content }
        } else {
            content.frame(height: height)
        }
    }
}

/// Finds the scroll view of the text view whose frame holds the probe's middle (a `TextEditor`'s), and says which of its
/// edges have more text past them whenever it scrolls, resizes or its text grows (`EditorEdgeFade`).
struct ScrollEdgeProbe: NSViewRepresentable {
    let changed: (ScrollEdges) -> Void

    func makeNSView(context: Context) -> Probe {
        let probe = Probe()
        probe.changed = changed
        return probe
    }

    func updateNSView(_ probe: Probe, context: Context) {
        probe.changed = changed
        probe.attachSoon()
    }

    final class Probe: NSView {
        var changed: ((ScrollEdges) -> Void)?
        private weak var scroll: NSScrollView?
        private var last: ScrollEdges?

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            attachSoon()
        }

        override func setFrameSize(_ newSize: NSSize) {
            super.setFrameSize(newSize)
            attachSoon()
        }

        /// On the next turn of the run loop, once the editor is laid out: finds its scroll view (once) and reports.
        func attachSoon() {
            DispatchQueue.main.async { [weak self] in
                guard let self, let window = self.window, self.bounds.width > 0, self.bounds.height > 0 else { return }
                if self.scroll == nil {
                    let frame = self.convert(self.bounds, to: nil)
                    guard let found = Self.textScrollView(in: window.contentView, at: NSPoint(x: frame.midX, y: frame.midY))
                    else { return }
                    self.scroll = found
                    found.contentView.postsBoundsChangedNotifications = true
                    NotificationCenter.default.addObserver(self, selector: #selector(self.moved),
                                                           name: NSView.boundsDidChangeNotification, object: found.contentView)
                    NotificationCenter.default.addObserver(self, selector: #selector(self.moved),
                                                           name: NSView.frameDidChangeNotification, object: found.contentView)
                    if let text = found.documentView {
                        text.postsFrameChangedNotifications = true
                        NotificationCenter.default.addObserver(self, selector: #selector(self.moved),
                                                               name: NSView.frameDidChangeNotification, object: text)
                    }
                }
                self.report()
            }
        }

        @objc private func moved(_ note: Notification) {
            report()
        }

        /// Which edges have text past them now; said only when it changed.
        private func report() {
            guard let scroll, let text = scroll.documentView else { return }
            let visible = scroll.contentView.bounds
            let offset = text.isFlipped ? visible.minY : text.frame.height - visible.maxY
            let edges = ScrollEdges(top: offset > 1, bottom: offset + visible.height < text.frame.height - 1)
            guard edges != last else { return }
            last = edges
            changed?(edges)
        }

        /// The first scroll view of a text view whose frame holds `point` (in window coordinates).
        private static func textScrollView(in view: NSView?, at point: NSPoint) -> NSScrollView? {
            guard let view else { return nil }
            for subview in view.subviews where !subview.isHidden {
                if let scroll = subview as? NSScrollView, scroll.documentView is NSTextView,
                   scroll.convert(scroll.bounds, to: nil).contains(point) {
                    return scroll
                }
                if let found = textScrollView(in: subview, at: point) { return found }
            }
            return nil
        }

        deinit {
            NotificationCenter.default.removeObserver(self)
        }
    }
}
