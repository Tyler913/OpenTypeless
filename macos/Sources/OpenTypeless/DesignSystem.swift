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
/// is the caret (text landing). Ink is everything at rest. The macOS system accent is `systemAccent` (`accent.system`):
/// ink in Light mode, a mid grey in Dark mode. Errors stay the system red, success the system green.
enum Brand {
    /// Everything at rest: the app's own selection, fills, focus, step dots and brand-neutral icons. On Windows it is also
    /// the system accent.
    static let ink = Color.dynamic(light: 0x2C2C30, dark: 0xE6E6EA) // token: ink
    /// The system accent (the asset catalog's `AccentColor`): the colour AppKit draws white on, in the selected sidebar
    /// row, an "on" switch, a checkbox and a default button. Ink in Light mode; a mid grey in Dark mode, where white on
    /// ink would be unreadable. macOS only. App code uses `Brand.ink` with `Brand.onInk`, never the accent with white.
    static let systemAccent = Color.dynamic(light: 0x2C2C30, dark: 0x757579) // token: accent.system
    /// An "on" switch's track (`InkSwitchStyle`, WO-37): ink in both modes, as a Windows switch draws "on", with an
    /// `onInk` knob, so "on" stands at least 3:1 off the card and the canvas in Light and Dark alike, and stays ink while
    /// the window is inactive (AppKit's own switch turned grey then, and in Dark drew "on" about 1.5:1 off "off").
    /// macOS only: Windows' `ToggleSwitch` already draws this from the accent ramp.
    static let switchOn = Color.dynamic(light: 0x2C2C30, dark: 0xE6E6EA) // token: switch.on
    /// An "off" switch's track: the text colour faint, as AppKit's own off track, under a white (Light) or light grey
    /// (Dark) knob, `switch.offKnob`.
    static let switchOff = Color.dynamic(light: 0x2C2C30, dark: 0xFFFFFF, lightOpacity: 0.14, darkOpacity: 0.20) // token: switch.off
    static let switchOffKnob = Color.dynamic(light: 0xFFFFFF, dark: 0xD6D6DA) // token: switch.offKnob
    /// Text and glyphs on an `ink` fill.
    static let onInk = Color.dynamic(light: 0xFFFFFF, dark: 0x141416) // token: onInk
    /// Amber text and icons on the page background (4.7:1 on white).
    static let voice = Color.dynamic(light: 0xA86400, dark: 0xFFB020) // token: voice
    /// Amber fills: the heatmap, level bars, the recording state, the onboarding wash.
    static let voiceFill = Color.dynamic(light: 0xFFA000, dark: 0xFFB020) // token: voiceFill
    /// The heatmap's in-between levels (1–3; level 4 is `voiceFill`). Opaque,
    /// so that in Dark mode they stay amber: `voiceFill` faded over the grey card lost its saturation and read as brown.
    /// Light: what `voiceFill` at 30, 50 and 75 % made on the light card. Dark: a ramp from ember (redder and darker) up
    /// toward `voiceFill`, every level at hue 30–42° and HSV saturation at least 0.85, level 1 at least 1.8:1 on the
    /// card and each level at least 1.3:1 above the one before (scripts/ci/test_design_tokens.py checks it).
    static let heat1 = Color.dynamic(light: 0xFADEAE, dark: 0x6C440F) // token: heat.1
    static let heat2 = Color.dynamic(light: 0xFBCC7C, dark: 0x976314) // token: heat.2
    static let heat3 = Color.dynamic(light: 0xFEB63E, dark: 0xC6871A) // token: heat.3
    /// Crimson: "text lands here", the processing ring, the Home hero rule.
    static let caret = Color.dynamic(light: 0xD41239, dark: 0xFF4D6A) // token: caret
    /// The setup-warning dot, and the triangle's tint where the system symbol isn't multicolor.
    static let warning = Color.dynamic(light: 0x8A6700, dark: 0xFFD60A) // token: warning
    /// A warning's dot and its sign (4.10): the text's dark gold is a brown speck at 6 pt. Never a text colour.
    static let warningFill = Color.dynamic(light: 0xEBA500, dark: 0xFFD60A) // token: warningFill
    /// The soft selection: the selected sidebar row and search result, and the row a search or a Fix lands on. Ink at 8 %
    /// in Light mode; white at 10 % in Dark mode, where the chosen place's filled icon and ink words say it too.
    static let selection = Color.dynamic(light: 0x2C2C30, dark: 0xFFFFFF, lightOpacity: 0.08, darkOpacity: 0.10) // token: selection.soft
    /// The neutral tile under a settings row's icon (`RowIcon`, WO-32): ink at 7 % in Light mode, white at 10 % in Dark,
    /// a step off the card so the icon has a place of its own without colour (colour still means state).
    static let tile = Color.dynamic(light: 0x2C2C30, dark: 0xFFFFFF, lightOpacity: 0.07, darkOpacity: 0.10) // token: tile
    /// The stage's wash (round 9, "Ember Stage"): `voiceFill` faint, the top-left of Home's stage band and the onboarding.
    static let stageTint = Color.dynamic(light: 0xFFA000, dark: 0xFFB020, lightOpacity: 0.10, darkOpacity: 0.14) // token: stage.tint
    /// What clean-up changed, in History: a dropped word's letters and its tint (the caret's crimson), and the tint of a
    /// word it wrote (the voice's amber, under letters of the text's own colour). The icon's two colours, for what the app does.
    static let dropped = Color.dynamic(light: 0xB3183C, dark: 0xFF8B9B) // token: change.dropped
    static let droppedTint = Color.dynamic(light: 0xD41239, dark: 0xFF4D6A, lightOpacity: 0.12, darkOpacity: 0.16) // token: change.droppedTint
    static let writtenTint = Color.dynamic(light: 0xFFA000, dark: 0xFFB020, lightOpacity: 0.30, darkOpacity: 0.30) // token: change.writtenTint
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
}

/// The surfaces of the settings window (round 9, macOS only): the detail area is `canvas`, every card `card` with a
/// hairline (`Theme.cardBorder`) and, in Light mode only, `shadow`, so a card is raised off the page as on Windows,
/// where the system's card brushes on Mica already do this.
enum Surface {
    static let canvas = Color.dynamic(light: 0xF5F5F7, dark: 0x151517) // token: surface.canvas
    static let card = Color.dynamic(light: 0xFFFFFF, dark: 0x1F1F22) // token: surface.card
    /// The settings sidebar (WO-43): opaque and a step dimmer than the canvas, as Linear's sidebar, in place of the
    /// system's Liquid Glass panel, whose material changed with the window's key state and what lay under it, so the
    /// sidebar flashed dark and grey as the window opened from the menu-bar panel. In Light a single step under the
    /// canvas (round 9b judge: #E9E9EC made a third grey beside the canvas and the white cards).
    static let sidebar = Color.dynamic(light: 0xEFEFF2, dark: 0x0F0F11) // token: surface.sidebar
    /// A card's shadow: black at 5 %, 1 pt down, 3 pt blur; none in Dark mode.
    static let shadow = Color.dynamic(light: 0x000000, dark: 0x000000, lightOpacity: 0.05, darkOpacity: 0.0) // token: shadow.card
}

/// The quiet sheet (round 11, docs/evolution/research/design-direction-round11.md §3): the colours of every settings page
/// (General, Shortcut, Vocabulary & Style, Apps, Providers, Models). A flat page with no cards: a plain title, quiet
/// section labels, rows with no line between them, a control at each row's end. Home, the sidebar, the capsule and the onboarding
/// keep their own colours. The shared building blocks (`CardSection`, `CardRow`, `Card`, `Banner`, the
/// switch and `SheetButtonStyle`) take these whenever they are on a sheet (`\.settingsCards`, set by `PageScaffold`).
enum Sheet {
    /// The page behind the sections.
    static let page = Color.dynamic(light: 0xF5F5F7, dark: 0x151517) // token: sheet.page
    /// A section's panel (3.0): the rounded group its rows stand in, a step off the page. It stands by light (4.0,
    /// `CardSurface`), with no outline; `panelBorder` is for what floats over a page and a mark's tile. Windows keeps it round
    /// its panels too, where the system draws so soft a shadow too faint on some screens.
    static let panel = Color.dynamic(light: 0xFFFFFF, dark: 0x1F1F22) // token: sheet.panel
    static let panelBorder = Color.dynamic(light: 0xEBEBEE, dark: 0x28282B) // token: sheet.panelBorder
    /// The light round a card (4.0): half a point of it outside the card in Light mode, over `shadow.card`; one in Dark, which
    /// has no shadow. macOS only.
    static let lift = Color.dynamic(light: 0x000000, dark: 0xFFFFFF, lightOpacity: 0.05, darkOpacity: 0.04) // token: card.lift
    /// The 1 px line on top of every row (and under a section's label, the first row's line).
    static let hairline = Color.dynamic(light: 0xECECEF, dark: 0x2B2B2F) // token: sheet.hairline
    /// The 1 px line under an open part's heading (`PartHeading`): it stands on the page, where `hairline`, drawn for a white
    /// panel, all but vanishes.
    static let rule = Color.dynamic(light: 0xE2E2E6, dark: 0x2F2F34) // token: sheet.rule
    /// A section's label, a row's title, a control's value.
    static let primary = Color.dynamic(light: 0x1C1C1E, dark: 0xEDEDEF) // token: sheet.primary
    /// A row's description, a status value ("✓ Allowed"), a link-like action: the quiet text of the
    /// whole app (WO-192; the system's own is about 3.9:1 on white), at least 4.5:1 on every ground it stands on
    /// (test_design_tokens.py). `.secondary` is this one too on a sheet page and in History, which set it as theirs.
    /// `.tertiary` is for glyphs, separators and placeholders only.
    static let secondary = Color.dynamic(light: 0x626267, dark: 0xA9A9AE) // token: sheet.secondary
    /// What an empty field says: as `secondary`, a step quieter on the fields' deep grey in Dark, so it doesn't read as typed.
    static let prompt = Color.dynamic(light: 0x626267, dark: 0x9A9AA0) // token: sheet.prompt
    /// The fill of what is pressed: a pop-up and a button (no border). What is typed in has an edge instead (`field`).
    static let controlFill = Color.dynamic(light: 0xF0F0F3, dark: 0x2D2D31) // token: sheet.controlFill
    static let controlFillHover = Color.dynamic(light: 0xE6E6EA, dark: 0x38383D) // token: sheet.controlFillHover
    /// What is typed in (4.10): white in Light and sunk a step in Dark, inside a one-point edge (`sheetFieldGround`), so a
    /// field never reads as a grey slab or as a button.
    static let field = Color.dynamic(light: 0xFFFFFF, dark: 0x19191B) // token: sheet.field
    static let fieldBorder = Color.dynamic(light: 0xDADADF, dark: 0x3A3A3F) // token: sheet.fieldBorder
    /// A search field's ground, and no edge: a tint of whatever it stands on, so the sidebar's, a list's and a panel's are one
    /// field.
    static let search = Color.dynamic(light: 0x000000, dark: 0xFFFFFF, lightOpacity: 0.05, darkOpacity: 0.06) // token: sheet.search
    /// A row of segments: the track, and the chosen one raised on it (`SegmentThumb`). The track is also the
    /// ground of a list's chosen row, History's and Modes'.
    static let track = Color.dynamic(light: 0xEAEAEE, dark: 0x2A2A2E) // token: sheet.track
    static let thumb = Color.dynamic(light: 0xFFFFFF, dark: 0x48484E) // token: sheet.thumb
    /// What's on: a switch's track, a finished check, Undo. Ink, as the button that leads on and the chosen place: the window
    /// has no colour of its own but the voice's amber and the caret's crimson (docs/DESIGN-LANGUAGE.md).
    static let accent = Color.dynamic(light: 0x2C2C30, dark: 0xE6E6EA) // token: sheet.accent
    /// An "on" switch's knob, and text on an `accent` fill.
    static let onAccent = Color.dynamic(light: 0xFFFFFF, dark: 0x1C1C1E) // token: sheet.onAccent
    /// An "off" switch: a neutral track and knob.
    static let switchOff = Color.dynamic(light: 0xD4D4DA, dark: 0x46464C) // token: sheet.switchOff
    static let switchOffKnob = Color.dynamic(light: 0xFFFFFF, dark: 0xD0D0D5) // token: sheet.switchOffKnob

    /// The page's column: centred, at most this wide, `padding` in from the detail area's sides.
    static let columnMax: CGFloat = 960 // metric: sheet.columnMax
    static let padding: CGFloat = 32 // metric: sheet.padding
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
    /// The title: 8 under the toolbar, 28 above the first section. Sections are 24 apart in a column (`Space.xl`).
    static let titleTop: CGFloat = 12 // metric: sheet.titleTop
    static let titleBottom: CGFloat = 24 // metric: sheet.titleBottom
    /// Between two parts of a page that stand open on it (`PartHeading`), more than any gap inside one.
    static let partGap: CGFloat = 28 // metric: sheet.partGap
    /// Between a section's label and its panel; above and below an open part's rule.
    static let labelGap: CGFloat = 8 // metric: sheet.labelGap
    /// How far a folded group's rows are set in (`FoldRow`).
    static let foldIndent: CGFloat = 16 // metric: sheet.foldIndent
    /// A pop-up's, a button's and a field's height and corners.
    static let controlHeight: CGFloat = 28 // metric: sheet.controlHeight
    static let controlRadius: CGFloat = 8 // metric: sheet.controlRadius
    /// A search field's height, and a place's row's in the sidebar; where its text starts, which is where a place's name does.
    static let searchHeight: CGFloat = 32 // metric: sheet.searchHeight
    static let searchText: CGFloat = 36 // metric: sheet.searchText
    /// Between two controls at a row's end.
    static let controlGap: CGFloat = 10 // metric: sheet.controlGap
    /// The switch: 28 × 16, a 12 pt knob 2 in from the track's edge.
    static let switchWidth: CGFloat = 36 // metric: sheet.switchWidth
    static let switchHeight: CGFloat = 20 // metric: sheet.switchHeight
    static let switchKnob: CGFloat = 16 // metric: sheet.switchKnob
    /// A section's panel (3.0): its corners, and how far its rows are set in from its edges.
    static let panelRadius: CGFloat = 12 // metric: sheet.panelRadius
    static let panelInset: CGFloat = 20 // metric: sheet.panelInset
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
    static let border = Color.dynamic(light: 0x000000, dark: 0xFFFFFF, lightOpacity: 0.12, darkOpacity: 0.10) // token: keycap.border
    static let lip = Color.dynamic(light: 0x000000, dark: 0x000000, lightOpacity: 0.18, darkOpacity: 0.45) // token: keycap.lip
}

// MARK: - Type

/// The text styles, plus one size for reading; nothing else. Colour is separate: add `.foregroundStyle(Sheet.secondary)`.
/// Old sizes map as 9–11.5 → caption; 12–12.5 → caption if secondary, else body; 13–14 → body (headline if bold);
/// 15–16 → body (reading for editors); 17–22 → title2; 24–32 → title; 36–40 → display.
enum TextStyle {
    /// 56 pt semibold Rounded, tabular: the one hero figure of Home's stage band (round 9).
    case hero
    /// 40 pt semibold Rounded: one hero figure per screen, the onboarding title.
    case display
    /// 28 pt bold: page titles (the masthead), the Home headline, onboarding step titles.
    case title
    /// 28 pt semibold Rounded, tabular: a stat tile's number (`StatTile`).
    case stat
    /// 20 pt semibold: secondary figures, the History detail heading.
    case title2
    /// 15 pt semibold: an open part's heading (`PartHeading`), a provider's or an app's name, the sidebar's app name.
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
    /// 22 pt semibold, tight: a page's title, on the line the sidebar's search stands on. As Windows.
    case pageTitle
    /// 14 pt: a row's title on a settings page (3.0; Windows' `RowTitle`, 14 px), a step over `body` so a page of
    /// settings reads without leaning in.
    case rowTitle
    /// 14 pt semibold: a section's label over its panel, in ink: it leads the rows under it.
    case sectionLabel
    /// 12 pt: a row's short description under its title on a sheet (round 11), a link-like action.
    case detail

    var size: CGFloat {
        switch self {
        case .hero: return 40 // metric: text.hero
        case .display: return 40 // metric: text.display
        case .title: return 28 // metric: text.title
        case .stat: return 28 // metric: text.stat
        case .title2: return 20 // metric: text.title2
        case .title3: return 15 // metric: text.title3
        case .headline, .body: return 13 // metric: text.headline, text.body
        case .caption: return 11 // metric: text.caption
        case .reading: return 15 // metric: text.reading
        case .stage: return 17 // metric: text.stage
        case .pageTitle: return 22 // metric: text.pageTitle
        case .rowTitle: return 14 // metric: text.rowTitle
        case .sectionLabel: return 14 // metric: text.sectionLabel
        case .detail: return 12 // metric: text.detail
        }
    }

    var weight: Font.Weight {
        switch self {
        case .hero, .display, .stat, .title2, .title3, .headline, .pageTitle, .sectionLabel: return .semibold
        case .title: return .bold
        case .body, .caption, .reading, .stage, .detail, .rowTitle: return .regular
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
    /// "9 h 24 min" reads as Apple Fitness sets it (`FigureText`). `hero` takes `stat`'s size, `stat` `title3`'s.
    var unitFont: Font {
        let unit: CGFloat = self == .hero ? TextStyle.title2.size : self == .stat ? TextStyle.title3.size : TextStyle.body.size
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
        case .hero: content.font(style.font(numeric: numeric)).tracking(-1)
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
    static let banner: CGFloat = 12 // metric: radius.banner
    /// A card's corners (WO-32): every settings card, Home's and History's, the same on Windows (`Radius.Group`).
    static let card: CGFloat = 12 // metric: radius.card
    /// A small neutral tile's corners (a chip's, the vocabulary's add field); since round 9 a row's icon has no tile.
    static let tile: CGFloat = 7 // metric: radius.tile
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

/// A settings row's measures (WO-32; round 9 took the tile away), shared by `CardRow` and the rows pages
/// draw themselves. Windows' `CardRow` has the same glyph frame, a 16 inset and a 12 gap (its grid), and 48 for one line.
enum RowMetrics {
    /// How far a card's row is set in from the card's edges.
    static let inset: CGFloat = 14 // metric: row.inset
    /// The frame of a row's leading glyph (`RowIcon`): a 16 pt symbol in 20, with no tile (round 9).
    static let iconSide: CGFloat = 20 // metric: row.glyph
    /// Between a row's glyph and its title.
    static let iconGap: CGFloat = 10 // metric: row.glyphGap
    /// Where a row's text starts when it leads with a `RowIcon`: a hairline under such rows starts here, not under the
    /// glyph. 44 (14 + 20 + 10).
    static let textInset: CGFloat = inset + iconSide + iconGap
    /// A row's height at least: with only a title, and with a line under it.
    static let minHeight: CGFloat = 44 // metric: row.minHeight
    static let minHeightWithSubtitle: CGFloat = 56 // metric: row.minHeightWithSubtitle
    /// A row's padding above and below its content.
    static let verticalPadding: CGFloat = 8
    /// A row on a sheet (round 11): no inset and no icon, at least 36 tall, 5 above and below its content.
    static let sheetMinHeight: CGFloat = 44 // metric: row.sheetMinHeight
    static let sheetVerticalPadding: CGFloat = 8 // metric: row.sheetVerticalPadding
}

/// The app's mark in one colour: three voice bars running into a text cursor, so what you say becomes text at your
/// cursor. Two drawings of it. The glyph is the bars and the cursor alone (`VoiceBars`, and the menu-bar icon while it
/// works), in units of its frame (0…1, y down), the same numbers as Windows' `Logo`. The one-colour icon is the artwork's
/// own (`docs/brand/mark-mono.svg`), for the menu bar at rest. The coloured icon is never drawn here: it is a picture
/// (`AppMark`).
enum Logo {
    /// Centre x and height of each voice bar; the bars and the cursor's stem are all `stroke` wide and centred on y = 0.5.
    static let bars: [(x: CGFloat, height: CGFloat)] = [(0.22, 0.26), (0.37, 0.50), (0.52, 0.34)]
    /// The text cursor: a stem with a round-ended arm across its top and its bottom.
    static let caret: (x: CGFloat, height: CGFloat, arm: CGFloat, armHeight: CGFloat) = (0.71, 0.62, 0.25, 0.09)
    static let stroke: CGFloat = 0.104

    /// The glyph's bars in `rect`, its frame.
    static func barsPath(_ items: [(x: CGFloat, height: CGFloat)], in rect: CGRect) -> CGPath {
        let path = CGMutablePath()
        for item in items {
            let bar = CGRect(x: rect.minX + (item.x - stroke / 2) * rect.width,
                             y: rect.minY + (0.5 - item.height / 2) * rect.height,
                             width: stroke * rect.width, height: item.height * rect.height)
            path.addRoundedRect(in: bar, cornerWidth: bar.width / 2, cornerHeight: bar.width / 2)
        }
        return path
    }

    /// The glyph's cursor in `rect`, one outline, so it can be cut out of a shape as it is.
    static func caretPath(in rect: CGRect) -> CGPath {
        cursor(centre: rect.minX + caret.x * rect.width, top: rect.minY + (0.5 - caret.height / 2) * rect.height,
               bottom: rect.minY + (0.5 + caret.height / 2) * rect.height, stem: stroke * rect.width,
               arm: caret.arm * rect.width, armHeight: caret.armHeight * rect.height, fillet: 0)
    }

    /// A text cursor: the stem, an arm with round ends across each of its ends, and a fillet where they meet.
    private static func cursor(centre x: CGFloat, top: CGFloat, bottom: CGFloat, stem: CGFloat, arm: CGFloat, armHeight: CGFloat,
                               fillet: CGFloat) -> CGPath {
        let end = armHeight / 2
        let (left, right) = (x - arm / 2, x + arm / 2)
        let (stemLeft, stemRight) = (x - stem / 2, x + stem / 2)
        let path = CGMutablePath()
        path.move(to: CGPoint(x: left + end, y: top))
        path.addLine(to: CGPoint(x: right - end, y: top))
        path.addArc(center: CGPoint(x: right - end, y: top + end), radius: end, startAngle: -.pi / 2, endAngle: .pi / 2, clockwise: false)
        path.addArc(tangent1End: CGPoint(x: stemRight, y: top + armHeight), tangent2End: CGPoint(x: stemRight, y: bottom), radius: fillet)
        path.addArc(tangent1End: CGPoint(x: stemRight, y: bottom - armHeight), tangent2End: CGPoint(x: right, y: bottom - armHeight), radius: fillet)
        path.addArc(center: CGPoint(x: right - end, y: bottom - end), radius: end, startAngle: -.pi / 2, endAngle: .pi / 2, clockwise: false)
        path.addLine(to: CGPoint(x: left + end, y: bottom))
        path.addArc(center: CGPoint(x: left + end, y: bottom - end), radius: end, startAngle: .pi / 2, endAngle: .pi * 1.5, clockwise: false)
        path.addArc(tangent1End: CGPoint(x: stemLeft, y: bottom - armHeight), tangent2End: CGPoint(x: stemLeft, y: top), radius: fillet)
        path.addArc(tangent1End: CGPoint(x: stemLeft, y: top + armHeight), tangent2End: CGPoint(x: left, y: top + armHeight), radius: fillet)
        path.addArc(center: CGPoint(x: left + end, y: top + end), radius: end, startAngle: .pi / 2, endAngle: .pi * 1.5, clockwise: false)
        path.closeSubpath()
        return path
    }

    /// `UISnapshots` calls this one; the status item goes by `menuBarImage(state:)`.
    static func menuBarImage(recording: Bool) -> NSImage {
        menuBarImage(state: recording ? .recording : .idle)
    }

    /// The status item's three looks, template images the menu bar tints (the Windows tray draws the same three,
    /// `TrayGlyphs`). What you speak into changes shape round the same bars and cursor: at rest the icon's key, at half
    /// strength with the bars cut out of it; recording, a filled disc with the glyph cut out; processing, a ring round
    /// the glyph.
    static func menuBarImage(state: SessionController.State) -> NSImage {
        let image = NSImage(size: NSSize(width: menuBarSide, height: menuBarSide), flipped: true) { rect in
            guard let context = NSGraphicsContext.current?.cgContext else { return false }
            switch state {
            case .recording:
                let frame = Logo.frame(centredIn: rect, caretHeight: 0.54 * rect.height)
                let path = CGMutablePath()
                path.addEllipse(in: rect.insetBy(dx: 0.5, dy: 0.5))
                path.addPath(Logo.barsPath(Logo.bars, in: frame))
                path.addPath(Logo.caretPath(in: frame))
                context.addPath(path)
                context.setFillColor(.black)
                context.fillPath(using: .evenOdd) // the glyph's strokes don't overlap, so each one is a hole
            case .processing:
                // A ring of radius 0.41 of the icon and 0.11 wide, round the glyph with its cursor 0.46 tall.
                let radius = 0.41 * rect.width
                context.setLineWidth(0.11 * rect.width)
                context.setStrokeColor(.black)
                context.strokeEllipse(in: CGRect(x: rect.midX - radius, y: rect.midY - radius, width: radius * 2, height: radius * 2))
                let frame = Logo.frame(centredIn: rect, caretHeight: 0.46 * rect.height)
                context.addPath(Logo.barsPath(Logo.bars, in: frame))
                context.setFillColor(CGColor(gray: 0, alpha: 0.5))
                context.fillPath()
                context.addPath(Logo.caretPath(in: frame))
                context.setFillColor(.black)
                context.fillPath()
            case .idle:
                drawMono(in: rect, height: 16, context: context)
            }
            return true
        }
        image.isTemplate = true
        image.accessibilityDescription = "OpenTypeless"
        return image
    }

    /// The status item's side, in points.
    private static let menuBarSide: CGFloat = 18

    /// The one-colour icon, `height` tall and centred in `rect`, in the artwork's own units (`docs/brand/mark-mono.svg`):
    /// the key at half strength with the bars cut out, and the cursor solid in front of it.
    private static func drawMono(in rect: CGRect, height: CGFloat, context: CGContext) {
        let key = CGRect(x: 166, y: 286, width: 684, height: 452)
        let bars = [CGRect(x: 251, y: 442, width: 66, height: 140), CGRect(x: 353, y: 377, width: 66, height: 270),
                    CGRect(x: 455, y: 420, width: 66, height: 184)]
        let (top, bottom): (CGFloat, CGFloat) = (138, 886)
        let scale = height / (bottom - top)
        context.saveGState()
        context.translateBy(x: rect.midX, y: rect.midY)
        context.scaleBy(x: scale, y: scale)
        context.translateBy(x: -key.midX, y: -key.midY)
        let shape = CGMutablePath()
        shape.addPath(RoundedRectangle(cornerRadius: 120, style: .continuous).path(in: key).cgPath)
        for bar in bars { shape.addRoundedRect(in: bar, cornerWidth: 33, cornerHeight: 33) }
        context.addPath(shape)
        context.setFillColor(CGColor(gray: 0, alpha: 0.5))
        context.fillPath(using: .evenOdd)
        context.addPath(cursor(centre: 642, top: top, bottom: bottom, stem: 88, arm: 236, armHeight: 70, fillet: 34))
        context.setFillColor(.black)
        context.fillPath()
        context.restoreGState()
    }

    /// The frame that centres the glyph in `rect` with its cursor `caretHeight` points tall.
    private static func frame(centredIn rect: CGRect, caretHeight: CGFloat) -> CGRect {
        let side = caretHeight / caret.height
        let centre = (bars[0].x - stroke / 2 + caret.x + caret.arm / 2) / 2
        return CGRect(x: rect.midX - centre * side, y: rect.midY - side / 2, width: side, height: side)
    }
}

/// One voice bar of the glyph, drawn across its frame.
struct LogoBar: Shape {
    let item: (x: CGFloat, height: CGFloat)

    func path(in rect: CGRect) -> Path { Path(Logo.barsPath([item], in: rect)) }
}

/// The glyph's text cursor, drawn across its frame.
struct LogoCaret: Shape {
    func path(in rect: CGRect) -> Path { Path(Logo.caretPath(in: rect)) }
}

/// The app's icon without a plate, beside the app's name: the artwork's own drawings for this size (`Resources/Mark`,
/// which `scripts/app_marks.py` takes out of the icon), as Windows' `AppMark` shows them.
struct AppMark: View {
    var size: CGFloat = 32

    var body: some View {
        Group {
            if let image = Self.image {
                Image(nsImage: image).resizable().interpolation(.high)
            } else {
                Color.clear
            }
        }
        .frame(width: size, height: size)
        .accessibilityHidden(true)
    }

    /// One picture with a drawing for a plain screen and one for Retina; AppKit takes the one that fits.
    private static let image: NSImage? = {
        let side: CGFloat = 32
        let image = NSImage(size: NSSize(width: side, height: side))
        for pixels in [32, 64] {
            guard let url = Bundle.main.url(forResource: "\(pixels)", withExtension: "png", subdirectory: "Mark"),
                  let drawing = NSImageRep(contentsOf: url) else { continue }
            drawing.size = image.size
            image.addRepresentation(drawing)
        }
        return image.representations.isEmpty ? nil : image
    }()
}

/// The brand's glyph: the three voice bars and the text cursor, in `size × size`. For empty states,
/// the menu-bar panel's status and the onboarding's finale. `animated` plays it once as it appears: the bars rise one
/// after another, then the cursor blinks once. With Reduce Motion it is drawn finished at once.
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
                LogoBar(item: Logo.bars[i])
                    .fill(barColor)
                    .scaleEffect(x: 1, y: !animated || played || risen[i] ? 1 : 0.3, anchor: .center)
            }
            LogoCaret()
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
    /// its rows with no card, a row has no icon, a `Card` is flat, a `Banner` is a tinted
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

/// What a card is drawn on (4.0): its fill, standing off the page by light alone: `shadow.card` and half a point of
/// `card.lift` round it in Light mode, one point of it in Dark. No outline, but under Increase Contrast, where it has one.
///
///     content.background { CardSurface() }                                  // a panel of a settings page
///     content.background { CardSurface(fill: Surface.card) }                // a card on Home
struct CardSurface: View {
    var fill: Color = Sheet.panel
    var radius: CGFloat = Sheet.panelRadius
    @Environment(\.colorScheme) private var colorScheme
    @Environment(\.colorSchemeContrast) private var contrast

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: radius, style: .continuous)
        let edge: CGFloat = colorScheme == .dark ? 1 : 0.5
        ZStack {
            shape.inset(by: -edge).fill(Sheet.lift)
            // Black at 5 %, 1 pt down, a 3 pt blur (a radius of 1.5); clear in Dark mode.
            shape.fill(fill).shadow(color: Surface.shadow, radius: 1.5, x: 0, y: 1)
            if contrast == .increased { shape.strokeBorder(Sheet.secondary, lineWidth: 1) }
        }
        .allowsHitTesting(false)
        .accessibilityHidden(true)
    }
}

/// A grouped container (round 9): a raised `surface.card` on the settings window's `surface.canvas`, standing by light
/// (`CardSurface`).
struct Card<Content: View>: View {
    @ViewBuilder var content: Content
    @Environment(\.settingsCards) private var onSheet

    var body: some View {
        if onSheet {
            // On a sheet (round 11) a card is flat: its rows stand on the page.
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

/// A section's title, with its explanation behind a "?".
struct SectionTitle: View {
    let title: String
    var help: String? = nil
    @Environment(\.settingsCards) private var onSheet

    var body: some View {
        HStack(spacing: 5) {
            if onSheet {
                // Ink, on the panel's edge, which is the page's; no uppercase, no icon.
                Text(title)
                    .textStyle(.sectionLabel)
                    .foregroundStyle(Sheet.primary)
                    .accessibilityAddTraits(.isHeader)
            } else {
                // Primary ink in the headline weight, as System Settings heads its groups (WO-32), set in to the rows'
                // own inset so the title stands over the rows' icons.
                Text(title)
                    .textStyle(.headline)
                    .foregroundStyle(.primary)
            }
            if let help { HelpTip(text: help, topic: title) }
        }
        .padding(.leading, onSheet ? 0 : RowMetrics.inset)
    }
}

/// The heading of a part that stands open on the page, with no panel: `title` in `title3` and ink at the page's edge, and
/// `gap` over what follows, which needs no gap of its own. At the line's end, on the title's baseline, what `trailing` says: with an `action`, the way to all of it ("History"
/// with the chevron drawn here); with none, a quiet fact. Between two parts stand `Sheet.partGap`. What's operated stands in
/// a `CardSection`. Windows: `PartHeading`.
struct PartHeading: View {
    let title: String
    var trailing: String? = nil
    var action: (() -> Void)? = nil

    /// Between the title and what it's over.
    private static let gap: CGFloat = Space.m

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: Space.l) {
            Text(title)
                .textStyle(.title3)
                .foregroundStyle(Sheet.primary)
                .lineLimit(1)
                .fitProbe(title, .title3)
                .accessibilityAddTraits(.isHeader)
            Spacer(minLength: 0)
            end
        }
        .padding(.bottom, Self.gap)
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    @ViewBuilder private var end: some View {
        if let trailing {
            if let action {
                Button(action: action) { Text(trailing) }
                    .buttonStyle(SheetLinkButtonStyle(glyph: "chevron.right"))
                    // No taller than the title: what can be hit still reaches past it.
                    .frame(height: Space.l)
            } else {
                Text(trailing)
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .lineLimit(1)
            }
        }
    }
}

/// `help` explains the section; `footer` is for what needs noticing now, such as a warning. Its rows know its title (for
/// landing on one), and a landing on the section itself highlights its title and scrolls to it.
struct CardSection<Content: View>: View {
    let title: String
    var help: String? = nil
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

    /// A landing on this section with no row in it (or none found in it).
    private var landsHere: Bool { landing?.anchor.section == title && landing?.anchor.row == nil }

    private var heading: some View {
        SectionTitle(title: title, help: help)
            .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: SettingsLanding.sectionScrollID))
    }

    var body: some View {
        if onSheet {
            // The label on the panel's edge (4.0), 8 over a rounded panel (`CardSurface`) whose rows
            // stand `Sheet.panelInset` in from its sides, one under the other with no line between. A footer under the panel, on the label's edge.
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
                    .padding(.horizontal, Sheet.panelInset)
                    // With no line between the rows, a step more room round them than between them.
                    .padding(.vertical, Space.s)
                    .frame(maxWidth: .infinity, maxHeight: fills ? CGFloat.infinity : nil, alignment: .topLeading)
                    .background { CardSurface() }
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
    /// An SF Symbol, drawn on a neutral tile before the title.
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
    /// help beside the title, and the control at the end. No inset and no fill. At least 36 tall.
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
        HStack(spacing: 0) {
            if let icon {
                RowIcon(symbol: icon).padding(.trailing, RowMetrics.iconGap)
            }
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

/// The switch at the end of a row: every switch in the app goes through it (`CardRow(isOn:)` and the rows that end in
/// one), drawn by `InkSwitchStyle`. It carries the row's title as its hidden label, so VoiceOver says what it turns on
/// (the title the row shows is a separate text).
struct RowSwitch: View {
    let title: String
    @Binding var isOn: Bool

    var body: some View {
        Toggle(title, isOn: $isOn).toggleStyle(InkSwitchStyle()).labelsHidden()
    }
}

/// The app's switch (WO-37): an ink track with an `onInk` knob when on (`switch.on`), a faint track with a white or
/// light grey knob when off (`switch.off`, `switch.offKnob`), drawn by the app so that "on" is ink in Light and Dark mode
/// and while the window is inactive, at least 3:1 off the card, as a Windows switch draws it. AppKit's own switch took
/// the tint only while its window was key and in Dark mode drew "on" about 1.5:1 off "off". The size follows the
/// control size (regular in a row, `.mini` on a mode tile). For VoiceOver and the keyboard it is a plain toggle with
/// the toggle's own label (`accessibilityRepresentation`); Space or a click flips it; it dims when disabled.
struct InkSwitchStyle: ToggleStyle {
    func makeBody(configuration: Configuration) -> some View {
        InkSwitch(configuration: configuration)
    }
}

private struct InkSwitch: View {
    let configuration: ToggleStyleConfiguration
    @Environment(\.controlSize) private var controlSize
    @Environment(\.isEnabled) private var isEnabled
    @Environment(\.settingsCards) private var onSheet

    /// Track width, track height and the knob's side for the control size. On a sheet (round 11 §2) a row's switch is
    /// 28 × 16 with a 12 knob.
    private var metrics: (width: CGFloat, height: CGFloat, knob: CGFloat) {
        if onSheet, controlSize == .regular || controlSize == .large {
            return (Sheet.switchWidth, Sheet.switchHeight, Sheet.switchKnob)
        }
        switch controlSize {
        case .mini: return (26, 15, 11)
        case .small: return (32, 18, 14)
        default: return (38, 22, 18)
        }
    }

    var body: some View {
        let m = metrics
        let on = configuration.isOn
        let inset = (m.height - m.knob) / 2
        Button {
            withAnimation(Motion.reduced ? nil : Motion.quick) { configuration.isOn.toggle() }
        } label: {
            ZStack(alignment: on ? .trailing : .leading) {
                // On a sheet: an ink track with a light knob when on, a neutral track and knob when off, flat.
                Capsule().fill(onSheet ? (on ? Sheet.accent : Sheet.switchOff) : (on ? Brand.switchOn : Brand.switchOff))
                Circle()
                    .fill(onSheet ? (on ? Sheet.onAccent : Sheet.switchOffKnob) : (on ? Brand.onInk : Brand.switchOffKnob))
                    .shadow(color: .black.opacity(on || onSheet ? 0 : 0.18), radius: 1, x: 0, y: 0.5)
                    .frame(width: m.knob, height: m.knob)
                    .padding(inset)
            }
            .frame(width: m.width, height: m.height)
            .contentShape(Capsule())
        }
        .buttonStyle(.plain)
        .opacity(isEnabled ? 1 : 0.4)
        .accessibilityRepresentation {
            Toggle(isOn: configuration.$isOn) { configuration.label }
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

/// A keyboard key cap: a solid key with a hairline round it and a lip under it. Not glass: glass needs something behind
/// it to refract, and on a flat page it reads as a smudge.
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
            .padding(.horizontal, large ? 14 : 7)
            .frame(minWidth: large ? 44 : 22, minHeight: large ? 38 : 22)
            .background {
                ZStack {
                    key.fill(KeyCapColors.lip).offset(y: 1.5)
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
    /// News and no state ("Updated to 4.13.0"): a ground barely off the page's, like Windows' notice. With the
    /// wash the coloured ones have, ink looked like something switched off.
    var quiet = false
    @ViewBuilder var trailing: Trailing
    @Environment(\.settingsCards) private var onSheet
    @Environment(\.colorScheme) private var colorScheme

    /// What the ground and its edge are washed with: the capsule's yellow for a warning, the state's own colour otherwise.
    private var tint: Color { symbol == "exclamationmark.triangle.fill" ? HUDColors.warning : color }
    private var wash: Double { quiet ? 0.03 : 0.14 }
    private var edge: Double { quiet ? 0.09 : colorScheme == .dark ? 0.28 : 0.45 }

    var body: some View {
        if onSheet {
            // On a sheet: the state's colour as a light wash inside an edge of it (4.10). A warning is a clear yellow: its
            // text colour thinned out read as khaki.
            let shape = RoundedRectangle(cornerRadius: Sheet.panelRadius, style: .continuous)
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
            .background(shape.fill(tint.opacity(wash)))
            .overlay(shape.strokeBorder(tint.opacity(edge), lineWidth: 1).allowsHitTesting(false))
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
            .background(shape.fill(tint.opacity(wash)))
            .overlay(shape.strokeBorder(tint.opacity(edge)))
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

/// The app's own button with weight (round 9b judge, "one light-on-dark accent"): an ink fill with `onInk` text, dark in
/// Light mode and light in Dark mode, as Windows draws its accent button. `.borderedProminent` takes the system accent
/// instead, whose Dark value (`accent.system`, the mid grey AppKit draws white on) read as a disabled button. With
/// `prominent: false` the quiet twin: ink text inside a hairline of ink, on no fill. `large` is the onboarding's footer
/// size (at least 120 wide, as on Windows), else a small control's. Disabled, either fades to 40 %.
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
            let shape = RoundedRectangle(cornerRadius: Radius.control, style: .continuous)
            let pressed = configuration.isPressed
            configuration.label
                .font((large ? TextStyle.body : TextStyle.caption).font().weight(.medium))
                .foregroundStyle(prominent ? Brand.onInk : Brand.ink)
                .lineLimit(1)
                .padding(.horizontal, large ? Space.l + Space.xs : Space.s)
                .padding(.vertical, large ? Space.s : Space.xs)
                .frame(minWidth: large ? 120 : nil)
                .background {
                    if prominent {
                        shape.fill(Brand.ink.opacity(pressed ? 0.8 : hovering ? 0.9 : 1))
                    } else {
                        shape.fill(Color.primary.opacity(pressed ? 0.10 : hovering ? 0.06 : 0))
                    }
                }
                .overlay {
                    if !prominent {
                        shape.strokeBorder(Brand.ink.opacity(0.35), lineWidth: 1)
                    }
                }
                .contentShape(shape)
                .opacity(isEnabled ? 1 : 0.4)
                .onHover { hovering = $0 }
        }
    }
}

// MARK: - The quiet sheet (round 11)

/// The sheet's 1 pt line (`sheet.hairline`), for an edge something scrolls under and the stage's flow; never between rows
/// (docs/DESIGN-LANGUAGE.md).
struct SheetHairline: View {
    var body: some View {
        Rectangle()
            .fill(Sheet.hairline)
            .frame(height: 1)
            .frame(maxWidth: .infinity)
            .accessibilityHidden(true)
    }
}

/// A button on a sheet (round 11 §2): 28 tall, 8 pt corners, filled with `sheet.controlFill` (a step lighter under the
/// pointer), no border, 13 pt text. `popUp` is a menu's look: the value in a softer colour and a small chevron after it.
/// `prominent` fills it with ink, for the one action that must stand out (Restart to update). `PageScaffold` sets
/// it on every sheet, so a button there that names no style of its own takes it. Disabled, it fades to 40 %.
///
/// `keys` (4.10) is a pop-up whose value is key caps: they're keys already, so nothing stands behind them but the hover
/// fill, and the chevron ends on the row's edge.
struct SheetButtonStyle: ButtonStyle {
    var popUp = false
    var prominent = false
    var keys = false

    func makeBody(configuration: Configuration) -> some View {
        SheetButtonBody(configuration: configuration, popUp: popUp, prominent: prominent, keys: keys)
    }

    private struct SheetButtonBody: View {
        let configuration: Configuration
        let popUp: Bool
        let prominent: Bool
        let keys: Bool
        @Environment(\.isEnabled) private var isEnabled
        @State private var hovering = false

        var body: some View {
            let shape = RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
            let pressed = configuration.isPressed
            HStack(spacing: Space.s) {
                configuration.label
                    .lineLimit(1)
                if popUp {
                    Image(systemName: "chevron.down")
                        .font(.icon(IconSize.small, weight: .semibold))
                        .imageScale(.small)
                        .foregroundStyle(Sheet.secondary)
                        .accessibilityHidden(true)
                }
            }
            .textStyle(.body)
            .foregroundStyle(prominent ? Brand.onInk : popUp ? Sheet.primary.opacity(0.8) : Sheet.primary)
            .padding(.leading, keys ? Space.xs : popUp ? 10 : Space.m)
            .padding(.trailing, keys ? Space.xs : popUp ? Space.s : Space.m)
            .frame(height: Sheet.controlHeight)
            .background {
                if prominent {
                    shape.fill(Brand.ink.opacity(pressed ? 0.8 : hovering ? 0.9 : 1))
                } else {
                    shape.fill(hovering || pressed ? Sheet.controlFillHover : keys ? Color.clear : Sheet.controlFill)
                        .overlay(shape.fill(Color.primary.opacity(pressed ? 0.06 : 0)))
                }
            }
            .contentShape(shape)
            .opacity(isEnabled ? 1 : 0.4)
            .onHover { hovering = $0 }
            .padding(.trailing, keys ? -Space.xs : 0)
        }
    }
}

extension View {
    /// The ground of what is typed in (4.10): the field's fill inside a one-point edge, ink while it has the focus. On the
    /// field after its own padding and height.
    func sheetFieldGround(focused: Bool = false, radius: CGFloat = Sheet.controlRadius) -> some View {
        let shape = RoundedRectangle(cornerRadius: radius, style: .continuous)
        return background(shape.fill(Sheet.field))
            .overlay(shape.strokeBorder(focused ? Brand.ink.opacity(0.55) : Sheet.fieldBorder, lineWidth: 1)
                .allowsHitTesting(false))
    }

    /// Marks the chosen segment of a row, which `segmentTrack` puts the thumb under.
    func chosenSegment(_ chosen: Bool) -> some View {
        anchorPreference(key: ChosenSegmentBounds.self, value: .bounds) { chosen ? Optional($0) : nil }
    }

    /// The track a row of segments stands in, and behind them all the one white thumb, under the chosen one (`chosenSegment`).
    /// With `.animation(Motion.choice, value:)` on the choice after this, the thumb slides to it. Windows: `SegmentTrack`.
    func segmentTrack(radius: CGFloat = Sheet.controlRadius) -> some View {
        backgroundPreferenceValue(ChosenSegmentBounds.self) { chosen in
            if let chosen {
                GeometryReader { row in
                    let place = row[chosen]
                    SegmentThumb()
                        .frame(width: place.width, height: place.height)
                        .offset(x: place.minX, y: place.minY)
                }
            }
        }
        .padding(2)
        .background(RoundedRectangle(cornerRadius: radius, style: .continuous).fill(Sheet.track))
    }
}

/// Where the chosen segment of a row stands.
private struct ChosenSegmentBounds: PreferenceKey {
    static var defaultValue: Anchor<CGRect>? { nil }

    static func reduce(value: inout Anchor<CGRect>?, nextValue: () -> Anchor<CGRect>?) {
        value = value ?? nextValue()
    }
}

/// The chosen segment, raised on its track by light alone: no outline, which read as a second box in the first.
struct SegmentThumb: View {
    var radius: CGFloat = Sheet.controlRadius - 2

    var body: some View {
        RoundedRectangle(cornerRadius: radius, style: .continuous)
            .fill(Sheet.thumb)
            .shadow(color: .black.opacity(0.14), radius: 1, x: 0, y: 0.5)
    }
}

/// A link-like action on a sheet ("Show log", "Project page"): text only, secondary, `primary` under the pointer. Its
/// text sits on its own edges (round 11a: it ended 4 pt inside the column's edge), the hit area 4 pt past them.
struct SheetLinkButtonStyle: ButtonStyle {
    var style: TextStyle = .detail
    /// A small symbol after the words: `chevron.right` for a way to another page, `chevron.down` for a menu.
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
                if let glyph { Glyph(name: glyph) }
            }
            .foregroundStyle(hovering || configuration.isPressed ? Sheet.primary : Sheet.secondary)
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
            VStack(spacing: 0) {
                arrow("chevron.up", by: step)
                arrow("chevron.down", by: -step)
            }
            .accessibilityRepresentation { Stepper(title, value: clamped, in: range, step: step) }
        }
        .padding(.leading, 10)
        .padding(.trailing, Space.xs)
        .frame(height: Sheet.controlHeight)
        // The body of the pop-up over it: its number is changed as often with the arrows as it's typed.
        .background(RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous).fill(Sheet.controlFill))
        .fixedSize()
        .accessibilityElement(children: .contain)
    }

    /// Up or down, held for more: the pop-up's chevron, half the field tall. The system's stepper is a second body inside
    /// this one.
    private func arrow(_ symbol: String, by change: Int) -> some View {
        Button { clamped.wrappedValue = value + change } label: {
            Image(systemName: symbol)
                .font(.icon(IconSize.small, weight: .semibold))
                .imageScale(.small)
                .foregroundStyle(Sheet.secondary)
                .frame(width: IconSize.medium, height: Sheet.controlHeight / 2)
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .buttonRepeatBehavior(.enabled)
        .focusable(false)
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

/// A section's list of rows that never grows without bound (WO-51). Up to `maxHeight` it is the rows,
/// as the section's other rows are; past it, it scrolls inside the panel (the scroller at the panel's edge), with a
/// fade over the edge that has more rows past it. From `BoundedListMetrics.searchFrom` rows it has a search field over
/// it (`searchKey` gives an item's text, `ListFilter` keeps the rows it finds), unless the page filters it from a field
/// of its own (`query`, the vocabulary's add field). `reveal`: an item brought into view inside the list, the least scroll that shows
/// it, when it changes (a row just opened or added). Past `BoundedListMetrics.lazyFrom` rows, a row is made as it comes near
/// what can be seen (WO-190). Rows that open in place stay in the list; give such a list `BoundedListMetrics.tallMaxHeight`.
/// `rowHeight`: every row is this tall (4.0, the vocabulary's words), so nothing is measured
/// and a keystroke lays out only the rows it brings.
struct BoundedList<Item: Identifiable, Row: View>: View {
    let items: [Item]
    var searchPrompt: String = ""
    var searchKey: ((Item) -> String)? = nil
    /// The page's own field's text, filtering the list in place of a field of the list's own.
    var query: String? = nil
    var maxHeight: CGFloat = BoundedListMetrics.maxHeight
    var reveal: Item.ID? = nil
    /// How many rows there are without the page's own filter, for a page that passes the ones it leaves; nil: `items`' count.
    var held: Int? = nil
    var rowHeight: CGFloat? = nil
    @ViewBuilder var row: (Item) -> Row

    @State private var ownQuery = ""
    /// The rows' height as last measured; until then, a sheet row's each.
    @State private var contentHeight: CGFloat?
    @State private var edges = ScrollEdges()
    /// Each row's height as last measured: where the list ends cuts one visibly (`ListCut`).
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
                SheetSearchField(prompt: searchPrompt, text: $ownQuery)
                    .padding(.vertical, RowMetrics.sheetVerticalPadding)
            }
            if !items.isEmpty {
                ScrollViewReader { proxy in
                    ScrollView(.vertical) {
                        RowStack(isLong: isLong) {
                            if let rowHeight { evenRows(shown, rowHeight) } else { measuredRows(shown, isLong: isLong) }
                            if shown.isEmpty, query == nil {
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

    /// The rows of a list that doesn't measure them.
    private func evenRows(_ shown: [Item], _ height: CGFloat) -> some View {
        ForEach(shown) { item in
            VStack(alignment: .leading, spacing: 0) {
                row(item).frame(maxHeight: .infinity)
            }
            .frame(height: height)
        }
    }

    private func measuredRows(_ shown: [Item], isLong: Bool) -> some View {
        ForEach(Array(shown.enumerated()), id: \.element.id) { index, item in
            let taken = height(of: item.id, isLong: isLong)
            VStack(alignment: .leading, spacing: 0) {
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

/// What an empty field says, in `Sheet.prompt` (WO-223): a text of ours over the field, since SwiftUI draws a field's own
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
            .foregroundStyle(Sheet.prompt)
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

/// Every search field in the app (the sidebar's, History's, a list's): the magnifier at the left where what follows has its
/// icons, the words where it has its names, a tint of the ground (`Sheet.search`) and no edge but while it's typed in. `shortcut`
/// stands at its end while it's empty, a ✕ that clears it while it isn't. Windows: `Sheet.SearchField`.
struct SearchField<Input: View>: View {
    let isEmpty: Bool
    let focused: Bool
    var shortcut: String? = nil
    let clear: () -> Void
    @ViewBuilder let input: Input

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
        HStack(spacing: Sheet.searchText - Space.m - IconSize.medium) {
            Image(systemName: "magnifyingglass")
                .font(.icon(IconSize.regular, weight: .medium))
                .foregroundStyle(Sheet.secondary)
                .frame(width: IconSize.medium)
                .accessibilityHidden(true)
            input.frame(maxWidth: .infinity, alignment: .leading)
            if !isEmpty {
                Button(action: clear) {
                    Image(systemName: "xmark.circle.fill")
                        .font(.icon(IconSize.small, weight: .medium))
                        .foregroundStyle(Sheet.secondary)
                }
                .buttonStyle(.plain)
                .help(L("清除", "Clear"))
                .accessibilityLabel(L("清除", "Clear"))
            } else if let shortcut {
                Text(verbatim: shortcut)
                    .textStyle(.caption)
                    .foregroundStyle(Sheet.secondary)
                    .allowsHitTesting(false)
                    .accessibilityHidden(true)
            }
        }
        .padding(.horizontal, Space.m)
        .frame(maxWidth: .infinity)
        .frame(height: Sheet.searchHeight)
        .background(shape.fill(Sheet.search))
        .overlay(shape.strokeBorder(Brand.ink.opacity(focused ? 0.55 : 0), lineWidth: 1).allowsHitTesting(false))
        .contentShape(shape)
        .animation(Motion.reduced ? nil : Motion.quick, value: focused)
    }
}

/// A list's own search (WO-51); Esc clears it.
struct SheetSearchField: View {
    let prompt: String
    @Binding var text: String
    @FocusState private var focused: Bool

    var body: some View {
        SearchField(isEmpty: text.isEmpty, focused: focused, clear: { text = "" }) {
            TextField("", text: $text)
                .fieldPrompt(prompt, isEmpty: text.isEmpty, isLabel: true)
                .textFieldStyle(.plain)
                .textStyle(.body)
                .foregroundStyle(Sheet.primary)
                .multilineTextAlignment(.leading)
                .focused($focused)
                .onExitCommand { text = "" }
        }
        .onTapGesture { focused = true }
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

/// The microphone's level as a row of bars (4.10; it was a grey bar with a sliver of green in it): they light up in the
/// voice's amber as you speak, the last few in the caret's crimson when it's too loud, and the peak's bar stays half lit.
/// The same width at rest, so nothing in the row moves. As Windows' `LevelMeter`.
struct LevelMeter: View {
    let level: Float
    let peak: Float

    private static let count = 20
    private static let loud = 17
    private static let barWidth: CGFloat = 3
    private static let barHeight: CGFloat = 14

    var body: some View {
        let lit = Int((min(1, max(0, level)) * Float(Self.count)).rounded())
        let mark = peak > 0.02 ? max(lit, Int((min(1, peak) * Float(Self.count)).rounded())) - 1 : -1
        HStack(spacing: 2) {
            ForEach(0..<Self.count, id: \.self) { index in
                let on = index < lit
                Capsule()
                    .fill(on || index == mark ? (index >= Self.loud ? Brand.caret : Brand.voiceFill) : Sheet.switchOff)
                    .opacity(on || index != mark ? 1 : 0.5)
                    .frame(width: Self.barWidth, height: Self.barHeight)
            }
        }
        .fixedSize()
        .animation(.linear(duration: 0.08), value: lit)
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
