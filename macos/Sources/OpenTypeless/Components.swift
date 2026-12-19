import AppKit
import SwiftUI
import TypelessCore

// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
//
// The round 9 ("Ember Stage") building blocks, docs/evolution/research/design-direction-round9.md §5.2: the page hues
// and their tiles, the masthead, the feature card, stat and mode tiles, the large key cap and a chord, monograms, the
// meta chip, the floating action bar, the setup checklist and the picture picker. Windows has the same names in
// windows/src/OpenTypeless/UI/Components.cs. They take every colour, size and space from DesignSystem.swift; the words
// the round 9 pages share are here too (`HomeMode`, `SetupStep`, `UiLines`), so both platforms say the same thing.

// MARK: - Page hues

/// The page hues (`Hue`): one colour per settings page, the same in Light and Dark mode. They mark the navigation, a
/// page's masthead tile and Home's mode tiles (as a glyph tint), nowhere else; amber, crimson and the warning yellow stay
/// the only state colours. Home has no hue: its tile is the app's own (`AppTile`).
enum PageHue {
    /// The page's hue as 0xRRGGBB; nil for Home.
    static func hex(_ page: SettingsPage) -> UInt32? {
        switch page {
        case .home: return nil
        case .history: return Hue.history
        case .general: return Hue.general
        case .shortcut: return Hue.shortcut
        case .style: return Hue.style
        case .apps: return Hue.apps
        case .providers: return Hue.providers
        case .models: return Hue.models
        }
    }

    /// The page's hue; ink for Home.
    static func color(_ page: SettingsPage) -> Color {
        hex(page).map { Color(hex: $0) } ?? Brand.ink
    }

    /// The page's filled SF Symbol, white on its hue tile (the sidebar keeps `SettingsPage.symbol` until WO-38 moves it).
    static func symbol(_ page: SettingsPage) -> String {
        switch page {
        case .home: return "house.fill"
        case .history: return "clock.arrow.circlepath"
        case .general: return "gearshape.fill"
        case .shortcut: return "keyboard.fill"
        case .style: return "character.book.closed.fill"
        case .apps: return "square.grid.2x2.fill"
        case .providers: return "key.fill"
        case .models: return "cpu.fill"
        }
    }

    /// The page's one-line description under its masthead title (`PageScaffold(masthead:)`). Home and History have heads
    /// of their own: empty for Home, and History's line counts its dictations (`historySubtitle`).
    static func subtitle(_ page: SettingsPage) -> String {
        switch page {
        case .home, .history: return ""
        case .general: return L("文字怎么插入、录音时怎么表现，以及应用本身", "How text lands, what happens while you talk, and the app itself")
        case .shortcut: return L("按住一个键说话；再加一个键，就能翻译或用语音编辑。", "Hold a key to talk. Add keys to translate or edit by voice.")
        case .style: return L("要拼对的名字、整理的写法，以及翻译", "Names to spell right, how clean-up writes, and translation")
        case .apps: return L("给不同应用设置不同的整理方式和排版", "Different clean-up and layout for the apps you dictate into")
        case .providers: return L("录音和文字发给谁，用你自己的 API Key", "Where your audio and text go, with your own API keys")
        case .models: return L("用什么把语音变成文字，又用什么整理", "What turns speech into text, and what cleans it up")
        }
    }

    /// History's head line: "2,159 dictations · 90 KB", with both figures already formatted for the UI language.
    static func historySubtitle(count: String, size: String) -> String {
        L("\(count) 条听写 · \(size)", "\(count) dictations · \(size)")
    }
}

/// The two sizes of a hue tile: the sidebar's (20, radius 5, a 12 pt glyph) and the masthead's (52, the card radius, a
/// 26 pt glyph).
enum HueTileSize: Hashable {
    case sidebar
    case masthead

    var side: CGFloat { self == .sidebar ? RowMetrics.iconSide : MastheadMetrics.tileSide }
    var radius: CGFloat { self == .sidebar ? Radius.hueTileSmall : Radius.card }
    var glyph: CGFloat { self == .sidebar ? 12 : 26 }
}

/// A page's hue tile: the hue, a white highlight from 18 % at the top to nothing at the middle, and the page's filled
/// symbol in white; under Increase Contrast, a 1 pt outline in the text colour. Drawn once per page, size, appearance and
/// contrast into an `NSImage` (`HueTileImages`), which AppKit keeps per screen scale, so a sidebar of eight tiles costs
/// eight bitmaps and no layers. Home's tile is the app tile. Hidden from VoiceOver: the page's title says it.
struct HueTile: View {
    let page: SettingsPage
    var size: HueTileSize = .masthead
    @Environment(\.colorScheme) private var scheme
    @Environment(\.colorSchemeContrast) private var contrast

    var body: some View {
        Group {
            if PageHue.hex(page) == nil {
                AppTile(size: size.side)
            } else {
                Image(nsImage: HueTileImages.image(page: page, size: size, dark: scheme == .dark,
                                                   outlined: contrast == .increased))
            }
        }
        .frame(width: size.side, height: size.side)
        .accessibilityHidden(true)
    }
}

/// The drawn hue tiles, kept for the app's life (at most 7 pages × 2 sizes × 2 appearances × 2 contrasts).
@MainActor
enum HueTileImages {
    private static var cache: [String: NSImage] = [:]

    static func image(page: SettingsPage, size: HueTileSize, dark: Bool, outlined: Bool) -> NSImage {
        let key = "\(page.rawValue).\(size.side).\(dark).\(outlined)"
        if let image = cache[key] { return image }
        let image = draw(hex: PageHue.hex(page) ?? 0x6B6B70, symbol: PageHue.symbol(page), size: size,
                         outline: outlined ? NSColor.fromHex(dark ? 0xFFFFFF : 0x000000, alpha: 0.85) : nil)
        image.accessibilityDescription = page.title
        cache[key] = image
        return image
    }

    nonisolated private static func draw(hex: UInt32, symbol: String, size: HueTileSize, outline: NSColor?) -> NSImage {
        let side = size.side
        let radius = size.radius
        let glyph = size.glyph
        return NSImage(size: NSSize(width: side, height: side), flipped: false) { rect in
            let tile = NSBezierPath(roundedRect: rect, xRadius: radius, yRadius: radius)
            NSColor.fromHex(hex).setFill()
            tile.fill()
            // The highlight: white at 18 % along the top edge, gone by the middle.
            NSGraphicsContext.saveGraphicsState()
            tile.addClip()
            let top = NSRect(x: rect.minX, y: rect.midY, width: rect.width, height: rect.height / 2)
            NSGradient(starting: NSColor.white.withAlphaComponent(0.18), ending: NSColor.white.withAlphaComponent(0))?
                .draw(in: top, angle: -90)
            NSGraphicsContext.restoreGraphicsState()
            // The page's symbol in white, centred.
            let configuration = NSImage.SymbolConfiguration(pointSize: glyph, weight: .medium)
                .applying(NSImage.SymbolConfiguration(paletteColors: [NSColor.white]))
            if let mark = NSImage(systemSymbolName: symbol, accessibilityDescription: nil)?
                .withSymbolConfiguration(configuration) {
                let s = mark.size
                mark.draw(in: NSRect(x: rect.midX - s.width / 2, y: rect.midY - s.height / 2, width: s.width, height: s.height))
            }
            if let outline {
                let edge = NSBezierPath(roundedRect: rect.insetBy(dx: 0.5, dy: 0.5), xRadius: radius - 0.5, yRadius: radius - 0.5)
                edge.lineWidth = 1
                outline.setStroke()
                edge.stroke()
            }
            return true
        }
    }
}

// MARK: - Masthead

enum MastheadMetrics {
    /// The masthead's height: the 52 tile and two lines of text, centred.
    static let height: CGFloat = 96
    /// The masthead's hue tile.
    static let tileSide: CGFloat = 52
}

/// A settings page's head (round 9): its hue tile, its title in `title` with the page's "?" beside it, a description of
/// up to two lines in secondary `body` (cut with an ellipsis after that, whole in a tooltip), and the page's actions at the end. It
/// scrolls with the page. `PageScaffold(masthead:)` puts it first; a page can also lay one out itself.
struct Masthead<Trailing: View>: View {
    let page: SettingsPage
    let subtitle: String
    var help: String? = nil
    @ViewBuilder var trailing: Trailing

    var body: some View {
        HStack(spacing: Space.l) {
            HueTile(page: page, size: .masthead)
            VStack(alignment: .leading, spacing: Space.xs) {
                HStack(spacing: Space.s) {
                    Text(page.title)
                        .textStyle(.title)
                        .lineLimit(1)
                        .accessibilityAddTraits(.isHeader)
                    if let help { HelpTip(text: help, topic: page.title) }
                }
                if !subtitle.isEmpty {
                    // Up to two lines (round-9 judge): at the window's minimum a long language (de, fr) was cut
                    // after a few words, and it's the page's one explanation; the 96 masthead holds two.
                    Text(subtitle)
                        .textStyle(.body)
                        .foregroundStyle(.secondary)
                        .lineLimit(2)
                        .truncationMode(.tail)
                        .fixedSize(horizontal: false, vertical: true)
                        .help(subtitle)
                }
            }
            Spacer(minLength: Space.l)
            trailing
        }
        .frame(minHeight: MastheadMetrics.height)
    }
}

extension Masthead where Trailing == EmptyView {
    init(page: SettingsPage, subtitle: String, help: String? = nil) {
        self.init(page: page, subtitle: subtitle, help: help) { EmptyView() }
    }
}

// MARK: - Cards and figures

enum FeatureCardMetrics {
    /// A feature card's padding, all round.
    static let padding: CGFloat = 20
}

/// A page's hero card (round 9): the first card under the masthead, built round the page's main object. A raised
/// `Card` with 20 padding and, if given, a title in `title3`.
struct FeatureCard<Content: View>: View {
    var title: String? = nil
    @ViewBuilder var content: Content

    var body: some View {
        Card {
            VStack(alignment: .leading, spacing: Space.m) {
                if let title {
                    Text(title)
                        .textStyle(.title3)
                        .accessibilityAddTraits(.isHeader)
                }
                content
            }
            .padding(FeatureCardMetrics.padding)
            .frame(maxWidth: .infinity, alignment: .leading)
        }
    }
}

/// A figure split into its numbers and its unit words: "9 h 24 min" gives ("9", number), (" h ", unit), ("24", number),
/// (" min", unit). Digits, the separators between them, a sign, a currency symbol, "%" and "×" belong to the number;
/// letters, CJK words and the spaces round them are the unit.
enum FigureRuns {
    static func split(_ text: String) -> [(text: String, isNumber: Bool)] {
        let characters = Array(text)
        var runs: [(text: String, isNumber: Bool)] = []
        for (index, character) in characters.enumerated() {
            let number = isNumeric(character, at: index, in: characters)
            if let last = runs.last, last.isNumber == number {
                runs[runs.count - 1].text.append(character)
            } else {
                runs.append((String(character), number))
            }
        }
        return runs
    }

    private static func isNumeric(_ character: Character, at index: Int, in characters: [Character]) -> Bool {
        if isDigit(character) || character.isCurrencySymbol || "%×+-−".contains(character) { return true }
        // A separator counts between two digits only: "2,159", "1.5", "9:41", "176 789" (a space as the group mark).
        guard ".,:'’\u{00A0}\u{202F} ".contains(character), index > 0, index + 1 < characters.count else { return false }
        return isDigit(characters[index - 1]) && isDigit(characters[index + 1])
    }

    /// A decimal digit in any script ("7", "٧"), as Windows' `char.IsDigit`; not a CJK numeral, which is a word here.
    private static func isDigit(_ character: Character) -> Bool {
        character.unicodeScalars.count == 1 && character.unicodeScalars.first.map { $0.properties.numericType == .decimal } == true
    }
}

/// A figure in `hero` or `stat`: its numbers in the style (Rounded, tabular), its unit words half the size, regular and
/// secondary, on one baseline, as Apple Fitness sets "9h 24m". VoiceOver reads the figure whole.
struct FigureText: View {
    let value: String
    var style: TextStyle = .stat

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 0) {
            ForEach(Array(FigureRuns.split(value).enumerated()), id: \.offset) { _, run in
                if run.isNumber {
                    Text(run.text).textStyle(style).foregroundStyle(.primary)
                } else {
                    Text(run.text).font(style.unitFont).foregroundStyle(.secondary)
                }
            }
        }
        .lineLimit(1)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(value)
    }
}

enum StatTileMetrics {
    /// A stat tile's height (Home's row of four).
    static let height: CGFloat = 104
}

/// One of Home's stat tiles (round 9): a label in secondary `caption`, the figure in `stat` (`FigureText`), one trend
/// line in `caption`, and an optional accessory under them (the spending limit's bar), on a raised card 104 tall.
struct StatTile<Accessory: View>: View {
    let label: String
    let value: String
    var trend: String? = nil
    var help: String? = nil
    @ViewBuilder var accessory: Accessory

    var body: some View {
        Card {
            VStack(alignment: .leading, spacing: Space.xs) {
                HStack(spacing: Space.xs) {
                    Text(label).textStyle(.caption).foregroundStyle(.secondary).lineLimit(1)
                    if let help { HelpTip(text: help, topic: label) }
                }
                FigureText(value: value, style: .stat)
                if let trend {
                    Text(trend).textStyle(.caption).foregroundStyle(.secondary).lineLimit(1)
                }
                accessory
            }
            .padding(Space.l)
            .frame(maxWidth: .infinity, minHeight: StatTileMetrics.height, alignment: .topLeading)
        }
        .accessibilityElement(children: .combine)
    }
}

extension StatTile where Accessory == EmptyView {
    init(label: String, value: String, trend: String? = nil, help: String? = nil) {
        self.init(label: label, value: value, trend: trend, help: help) { EmptyView() }
    }
}

// MARK: - Modes

/// A mode tile's size: Home's row of four (72 tall), or two lines in less room (56).
enum ModeTileStyle {
    case regular
    case compact

    var height: CGFloat { self == .regular ? 72 : 56 }
}

/// One of Home's mode tiles (round 9): a 20 pt outline glyph in its page's hue, centred in a 24 pt square so the four
/// line up whatever their symbol's own width, the title in `headline` on one line, the chord or state in secondary
/// `caption` on up to two (round 9b: German and French captions were cut even at the widest window), and a small switch
/// at the end. The switch is the setting itself (the page passes the same binding its row uses); clicking the rest of
/// the tile calls `open`, which lands on that row (`navigation.land(on:)`), as settings search does.
struct ModeTile: View {
    let title: String
    let caption: String
    let page: SettingsPage
    var symbol: String? = nil
    @Binding var isOn: Bool
    var style: ModeTileStyle = .regular
    let open: () -> Void

    var body: some View {
        Card {
            HStack(spacing: Space.m) {
                Button(action: open) {
                    HStack(spacing: Space.m) {
                        Image(systemName: symbol ?? PageHue.symbol(page))
                            .symbolVariant(.none)
                            .font(.icon(IconSize.large))
                            .imageScale(.medium)
                            .foregroundStyle(PageHue.color(page))
                            .frame(width: IconSize.hero, height: IconSize.hero)
                            .accessibilityHidden(true)
                        VStack(alignment: .leading, spacing: 2) {
                            Text(title).textStyle(.headline).lineLimit(1)
                            Text(caption)
                                .textStyle(.caption)
                                .foregroundStyle(.secondary)
                                .lineLimit(2)
                                .fixedSize(horizontal: false, vertical: true)
                        }
                        .padding(.vertical, Space.s)
                        Spacer(minLength: 0)
                    }
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityHint(page.title)
                Toggle(title, isOn: $isOn)
                    .toggleStyle(InkSwitchStyle())
                    .labelsHidden()
                    .controlSize(.mini)
            }
            .padding(.horizontal, Space.l)
            .frame(maxWidth: .infinity, minHeight: style.height)
        }
    }
}

/// Home's four modes (round 9 §4.2): their fixed words and the page each lands on. The chord captions ("Fn + ⇧ →
/// English") come from the hotkeys, so Home builds those; Live preview and Learn my style have fixed captions.
enum HomeMode: CaseIterable {
    case translate, editSelection, livePreview, learnStyle

    /// The row's title above the tiles.
    static var sectionTitle: String { L("模式", "Modes") }

    var title: String {
        switch self {
        case .translate: return L("翻译", "Translate")
        case .editSelection: return L("编辑选中文字", "Edit selection")
        case .livePreview: return L("实时预览", "Live preview")
        case .learnStyle: return L("学习写作风格", "Learn my style")
        }
    }

    /// The caption of a mode whose caption isn't a chord; nil for the chord ones.
    var fixedCaption: String? {
        switch self {
        case .translate, .editSelection: return nil
        case .livePreview: return L("边说边显示", "While you speak")
        case .learnStyle: return L("从你发出的文字中学习", "From what you send")
        }
    }

    var page: SettingsPage {
        switch self {
        case .translate, .learnStyle: return .style
        case .editSelection: return .shortcut
        case .livePreview: return .general
        }
    }

    var symbol: String {
        switch self {
        case .translate: return "translate"
        case .editSelection: return "text.cursor"
        case .livePreview: return "text.bubble"
        case .learnStyle: return "wand.and.stars"
        }
    }
}

// MARK: - Keys

/// A large key's state: at rest, picked (a 2 pt ink ring), or held down (the face sits on its lip).
enum KeyCapState {
    case idle, selected, pressed
}

enum KeyCapLargeMetrics {
    static let width: CGFloat = 72
    static let height: CGFloat = 64
}

/// A large keyboard key (round 9): 72 × 64, radius 10, the key's name in `title3` and, if given, a second line in
/// `caption` (which side: "Right"); the face, hairline and lip of `KeyCap`. The Shortcut page's picker and the
/// onboarding use it.
struct KeyCapLarge: View {
    let text: String
    var detail: String? = nil
    var state: KeyCapState = .idle

    var body: some View {
        let key = RoundedRectangle(cornerRadius: Radius.keycapLarge, style: .continuous)
        let pressed = state == .pressed
        VStack(spacing: 2) {
            Text(text).textStyle(.title3).lineLimit(1).minimumScaleFactor(0.7)
            if let detail {
                Text(detail).textStyle(.caption).foregroundStyle(.secondary).lineLimit(1)
            }
        }
        .padding(.horizontal, Space.s)
        .frame(width: KeyCapLargeMetrics.width, height: KeyCapLargeMetrics.height)
        .background {
            ZStack {
                if !pressed { key.fill(KeyCapColors.lip).offset(y: 2) }
                key.fill(KeyCapColors.face)
                key.strokeBorder(KeyCapColors.border, lineWidth: 1)
            }
        }
        .offset(y: pressed ? 2 : 0)
        .overlay {
            if state == .selected {
                RoundedRectangle(cornerRadius: Radius.keycapLarge + Space.xs, style: .continuous)
                    .strokeBorder(Brand.ink, lineWidth: 2)
                    .padding(-Space.xs)
                    .allowsHitTesting(false)
            }
        }
        .accessibilityElement(children: .combine)
        .accessibilityAddTraits(state == .selected ? .isSelected : [])
    }
}

/// A chord: small key caps joined by "+", then "→" and what it does, if given ("Fn + ⇧ → English").
struct Chord: View {
    let keys: [String]
    var result: String? = nil

    var body: some View {
        HStack(spacing: Space.xs) {
            ForEach(Array(keys.enumerated()), id: \.offset) { index, key in
                if index > 0 { Text("+").textStyle(.caption).foregroundStyle(.secondary) }
                KeyCap(text: key)
            }
            if let result {
                Image(systemName: "arrow.right").font(.icon(IconSize.small)).foregroundStyle(.secondary)
                Text(result).textStyle(.caption).foregroundStyle(.secondary).lineLimit(1)
            }
        }
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(keys.joined(separator: " + ") + (result.map { ", \($0)" } ?? ""))
    }
}

// MARK: - Monogram

/// A letter tile for something with no icon of its own (a provider, an app without one): its first letter or two on a
/// hue from the eight monogram hues (`Hue.monograms`), picked by `hue(for:)` from a stable id so a provider keeps its
/// colour; or, with no hue, the neutral `tile` fill with the letter in secondary ink (the look rows had before round 9).
struct Monogram: View {
    let letters: String
    var hue: UInt32? = nil
    var size: CGFloat = RowMetrics.iconSide

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: size >= MastheadMetrics.tileSide ? Radius.card : Radius.tile,
                                     style: .continuous)
        // Two letters at the one-letter scale ran wider than the tile ("Gm" showed as "G…"): smaller, and never cut.
        Text(letters)
            .font(.system(size: size * (letters.count > 1 ? 0.46 : 0.62), weight: .semibold)) // token-exempt: icon (a monogram's letters scale with its tile)
            .lineLimit(1)
            .minimumScaleFactor(0.6)
            .foregroundStyle(hue == nil ? AnyShapeStyle(.secondary) : AnyShapeStyle(Color.white))
            .frame(width: size, height: size)
            .background(shape.fill(hue.map { Color(hex: $0) } ?? Brand.tile))
            .accessibilityHidden(true)
    }

    /// One of the eight monogram hues for `id`, the same on every launch and both platforms (FNV-1a over its UTF-8).
    static func hue(for id: String) -> UInt32 {
        var hash: UInt32 = 2_166_136_261
        for byte in id.utf8 {
            hash ^= UInt32(byte)
            hash = hash &* 16_777_619
        }
        return Hue.monograms[Int(hash % UInt32(Hue.monograms.count))]
    }

    /// The first `count` characters of the name's words (graphemes, so an accented letter or a CJK character comes
    /// whole), upper-cased where that stays one character; "?" for an empty name.
    static func letters(_ name: String, count: Int = 1) -> String {
        let words = name.split(whereSeparator: { $0.isWhitespace || $0 == "-" || $0 == "_" })
        guard !words.isEmpty else { return "?" }
        let initials = words.prefix(max(1, count)).compactMap(\.first)
        return initials.map { character -> String in
            let upper = String(character).uppercased()
            return upper.count == 1 ? upper : String(character)
        }.joined()
    }
}

// MARK: - Chips and bars

enum MetaChipMetrics {
    static let height: CGFloat = 22
}

/// A small capsule of facts beside a title (round 9): 22 tall, the neutral `tile` fill, `caption` in secondary ink, an
/// optional symbol before it. A state belongs in the symbol's colour, not the chip's.
struct MetaChip: View {
    let text: String
    var symbol: String? = nil
    var symbolColor: Color? = nil

    var body: some View {
        HStack(spacing: Space.xs) {
            if let symbol {
                Image(systemName: symbol)
                    .font(.icon(IconSize.small))
                    .foregroundStyle(symbolColor ?? .secondary)
                    .accessibilityHidden(true)
            }
            Text(text).textStyle(.caption).foregroundStyle(.secondary).lineLimit(1)
        }
        .padding(.horizontal, Space.s)
        .frame(height: MetaChipMetrics.height)
        .background(Capsule().fill(Brand.tile))
        .accessibilityElement(children: .combine)
    }

    /// The status chip's words when dictation is ready: "Ready · Fn".
    static func readyText(key: String) -> String { L("就绪 · \(key)", "Ready · \(key)") }
    /// The status chip's words when something blocks dictation.
    static var needsSetupText: String { L("需要设置", "Needs setup") }
}

/// A bar of actions floating over a page's bottom edge (round 9: History's selection): one Liquid Glass capsule with
/// quiet buttons in it, no fill until the pointer is over one (round 9b judge: separate small glass buttons let the
/// text behind show through and between them). Menus in it draw as its buttons do (`.menuStyle(.button)`).
struct FloatingActionBar<Content: View>: View {
    @ViewBuilder var content: Content

    var body: some View {
        HStack(spacing: Space.xs) { content }
            .buttonStyle(ItemStyle())
            .menuStyle(.button)
            .menuIndicator(.hidden)
            .padding(.horizontal, Space.s)
            .padding(.vertical, Space.xs)
            .glassEffect(.regular, in: .capsule)
    }

    /// A bar button: its label 8 in from either side and at least 32 tall, a capsule of the text colour at 6 % under
    /// the pointer and 10 % pressed; dimmed when it's off.
    private struct ItemStyle: ButtonStyle {
        func makeBody(configuration: Configuration) -> some View {
            ItemBody(configuration: configuration)
        }
    }

    private struct ItemBody: View {
        let configuration: ButtonStyleConfiguration
        @Environment(\.isEnabled) private var isEnabled
        @State private var hovering = false

        var body: some View {
            configuration.label
                .font(TextStyle.body.font())
                // Delete in red, as on Windows.
                .foregroundStyle(configuration.role == .destructive ? AnyShapeStyle(Color.red)
                                 : AnyShapeStyle(HierarchicalShapeStyle.primary))
                .padding(.horizontal, Space.s)
                .frame(minWidth: FloatingActionBarMetrics.item, minHeight: FloatingActionBarMetrics.item)
                .contentShape(Capsule())
                .background(Capsule().fill(Color.primary.opacity(configuration.isPressed ? 0.1 : hovering && isEnabled ? 0.06 : 0)))
                .opacity(isEnabled ? 1 : 0.4)
                .onHover { hovering = $0 }
        }
    }
}

/// `FloatingActionBar`'s sizes: a button's least side (generic types can't hold static stored properties).
enum FloatingActionBarMetrics {
    static let item: CGFloat = 32
}

// MARK: - Setup checklist

/// The first-run steps (round 9 §4.2): their titles, the same on both platforms (Windows says "Allow keyboard & paste"
/// where macOS asks for Accessibility).
enum SetupStep: CaseIterable {
    case apiKey, microphone, accessibility, firstDictation

    var title: String {
        switch self {
        case .apiKey: return L("添加 API Key", "Add an API key")
        case .microphone: return L("允许使用麦克风", "Allow the microphone")
        case .accessibility: return L("允许辅助功能", "Allow Accessibility")
        case .firstDictation: return L("试一次听写", "Try your first dictation")
        }
    }

    /// The step's button: Fix for the key (landing on Providers), Grant… for a permission, none for the try step.
    var actionTitle: String? {
        switch self {
        case .apiKey: return L("设置", "Fix")
        case .microphone, .accessibility: return L("授权…", "Grant…")
        case .firstDictation: return nil
        }
    }
}

/// Home's first-run checklist (round 9): "Get started" with a progress ring and "1 of 4", then a row of 32 per step: a
/// 16 pt mark (an ink check when done, a warning dot when it blocks dictation, an empty ring otherwise), the title, and
/// its small button. The items are the existing `SetupIssue`s plus the try step; Home builds them.
struct SetupChecklist: View {
    enum StepState { case done, blocking, todo }

    struct Item: Identifiable {
        let id: String
        let title: String
        let state: StepState
        var actionTitle: String? = nil
        var action: (() -> Void)? = nil
    }

    let items: [Item]

    private var done: Int { items.filter { $0.state == .done }.count }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: Space.s) {
                Text(L("开始使用", "Get started")).textStyle(.headline).accessibilityAddTraits(.isHeader)
                Spacer(minLength: Space.s)
                Text(Self.progressText(done: done, total: items.count))
                    .textStyle(.caption)
                    .foregroundStyle(.secondary)
                ProgressRing(fraction: items.isEmpty ? 0 : Double(done) / Double(items.count))
            }
            .padding(.bottom, Space.xs)
            ForEach(items) { item in
                HStack(spacing: Space.s) {
                    mark(item.state)
                    Text(item.title)
                        .textStyle(.body)
                        .foregroundStyle(item.state == .done ? HierarchicalShapeStyle.secondary : HierarchicalShapeStyle.primary)
                        .lineLimit(1)
                    Spacer(minLength: Space.s)
                    if item.state != .done, let title = item.actionTitle, let action = item.action {
                        Button(title, action: action).controlSize(.small)
                    }
                }
                .frame(minHeight: SetupChecklistMetrics.rowHeight)
                .accessibilityElement(children: .combine)
            }
        }
    }

    /// "1 of 4".
    static func progressText(done: Int, total: Int) -> String { L("\(done)/\(total)", "\(done) of \(total)") }

    @ViewBuilder private func mark(_ state: StepState) -> some View {
        Group {
            switch state {
            case .done:
                Image(systemName: "checkmark.circle.fill")
                    .font(.icon(IconSize.medium))
                    .foregroundStyle(Brand.ink)
                    .accessibilityLabel(L("已完成", "Done"))
            case .blocking:
                Circle().fill(Brand.warning).frame(width: Space.s, height: Space.s)
                    .accessibilityLabel(L("听写需要它", "Needed for dictation"))
            case .todo:
                Circle().strokeBorder(.tertiary, lineWidth: 1.5)
            }
        }
        .frame(width: IconSize.medium, height: IconSize.medium)
    }
}

enum SetupChecklistMetrics {
    static let rowHeight: CGFloat = 32
    static let ringSide: CGFloat = 20
}

/// A small determinate ring: the tile colour all round, ink for the part done.
struct ProgressRing: View {
    let fraction: Double

    var body: some View {
        ZStack {
            Circle().stroke(Brand.tile, lineWidth: 2.5)
            Circle()
                .trim(from: 0, to: max(0, min(1, fraction)))
                .stroke(Brand.ink, style: StrokeStyle(lineWidth: 2.5, lineCap: .round))
                .rotationEffect(.degrees(-90))
        }
        .frame(width: SetupChecklistMetrics.ringSide, height: SetupChecklistMetrics.ringSide)
        .accessibilityHidden(true)
    }
}

// MARK: - Picture picker

/// Where the dictation capsule sits, as `PicturePicker` draws it: the capsule picker's three pictures.
enum CapsulePicture: Hashable, CaseIterable {
    case bottom, top, nearText

    var title: String {
        switch self {
        case .bottom: return L("底部", "Bottom")
        case .top: return L("顶部", "Top")
        case .nearText: return L("文字旁", "Near the text")
        }
    }
}

enum PicturePickerMetrics {
    static let width: CGFloat = 88
    static let height: CGFloat = 56
}

/// A radio group of small drawn pictures, each with its name under it (round 9: where the capsule sits). The picked one
/// has a 2 pt ink ring. VoiceOver reads each as a button, "selected" on the picked one.
struct PicturePicker<Value: Hashable>: View {
    struct Option: Identifiable {
        let value: Value
        let picture: CapsulePicture
        var title: String? = nil

        var id: Value { value }
    }

    @Binding var selection: Value
    let options: [Option]

    var body: some View {
        HStack(alignment: .top, spacing: Space.m) {
            ForEach(options) { option in
                let picked = option.value == selection
                Button {
                    withAnimation(Motion.reduced ? nil : Motion.quick) { selection = option.value }
                } label: {
                    VStack(spacing: Space.xs) {
                        Thumbnail(picture: option.picture)
                            .overlay {
                                if picked {
                                    RoundedRectangle(cornerRadius: Radius.control + Space.xs, style: .continuous)
                                        .strokeBorder(Brand.ink, lineWidth: 2)
                                        .padding(-Space.xs)
                                }
                            }
                        Text(option.title ?? option.picture.title)
                            .textStyle(.caption)
                            .foregroundStyle(picked ? HierarchicalShapeStyle.primary : HierarchicalShapeStyle.secondary)
                            .lineLimit(1)
                    }
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel(option.title ?? option.picture.title)
                .accessibilityAddTraits(picked ? .isSelected : [])
            }
        }
        .accessibilityElement(children: .contain)
    }

    /// A screen in miniature: a few lines of text and the capsule where the option puts it.
    private struct Thumbnail: View {
        let picture: CapsulePicture

        var body: some View {
            let screen = RoundedRectangle(cornerRadius: Radius.control, style: .continuous)
            ZStack(alignment: picture == .top ? .top : .bottom) {
                screen.fill(Theme.canvas)
                VStack(alignment: .leading, spacing: Space.xs) {
                    line(width: 52)
                    line(width: 40)
                    HStack(spacing: 2) {
                        line(width: 28)
                        if picture == .nearText { capsule }
                    }
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
                .padding(.horizontal, Space.s)
                if picture != .nearText {
                    capsule.padding(.vertical, Space.xs)
                }
            }
            .frame(width: PicturePickerMetrics.width, height: PicturePickerMetrics.height)
            .overlay(screen.strokeBorder(Theme.cardBorder, lineWidth: 1))
            .accessibilityHidden(true)
        }

        private func line(width: CGFloat) -> some View {
            Capsule().fill(Brand.tile).frame(width: width, height: 4)
        }

        private var capsule: some View {
            Capsule().fill(HUDColors.fill).frame(width: 24, height: 8)
        }
    }
}

// MARK: - Shared words

/// Short words the round 9 pages share, so both platforms say the same (docs/evolution/research/design-direction-round9.md
/// §5.5). Each later order uses the ones its pages show.
enum UiLines {
    /// Models' pipeline: where it starts and where it ends.
    static var pipelineVoice: String { L("语音", "Voice") }
    static var pipelineCursor: String { L("你的光标", "Your cursor") }
    /// Providers.
    static var addProvider: String { L("添加服务商", "Add a provider") }
    static var failing: String { L("连接失败", "Failing") }
    static func connectedCount(_ count: String) -> String { L("已连接 \(count) 个", "\(count) connected") }
    /// General's About card.
    static var openSourceLicence: String { L("开源 · MIT 许可", "Open source · MIT licence") }
    /// Home's first run, under the hotkey line.
    static var firstRunLine: String { L("松开，整理好的文字就出现在光标处。", "Let go, and clean text appears at your cursor.") }
    /// Vocabulary's empty state.
    static var vocabularyEmpty: String { L("添加人名、产品名、行话", "Add names, products, jargon") }
    /// The onboarding's chips (with "Hold to talk", which exists).
    static var aiCleanUp: String { L("AI 整理", "AI clean-up") }
    static var openSourceShort: String { L("开源 · MIT", "Open source · MIT") }

    /// The clean-up strength samples: what was said, then Light, Standard and Polished, each a step further.
    static var strengthSampleRaw: String { L("嗯那个我觉得我们，呃，周五发吧", "um so I think we should, uh, ship it Friday") }
    static var strengthSampleLight: String { L("那个我觉得我们周五发吧。", "So I think we should ship it Friday.") }
    static var strengthSampleStandard: String { L("我觉得我们周五发吧。", "I think we should ship it Friday.") }
    static var strengthSamplePolished: String { L("我觉得我们可以周五发布。", "I think we should ship it on Friday.") }
}
