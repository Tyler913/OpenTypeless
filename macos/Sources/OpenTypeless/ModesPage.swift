// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - Modes, one view (4.0, WO-216)

/// What's chosen in Modes' list, and shown beside it: a built-in mode, one of the speaker's own by its ID, or the keys.
/// Windows: `ModesList`'s keys.
enum ModePick: Hashable {
    case builtIn(HomeMode), own(String), keys

    /// The modes over the speaker's own, in the list's order.
    static let builtInModes: [HomeMode] = [.dictate, .ask, .editSelection, .translate]

    static var keysTitle: String { L("按键", "Keys") }

    /// What's shown beside the list's heading "Your modes", which search and the panel land on: the first of them.
    static func besideYourModes(_ anchor: SettingsAnchor, in settings: AppSettings) -> ModePick? {
        guard anchor.page == .modes, anchor.section == HomeMode.sectionTitle, anchor.row == L("自定义模式", "Custom modes") else { return nil }
        return settings.customModes.first.map { ModePick.own($0.id) }
    }

    /// What `anchor` leads to: a mode by its section (its pane's rows) or by its row under "Modes", an own one first where the
    /// anchor opens it, the keys for their sections; nil for the list itself, its heading and New mode.
    static func of(_ anchor: SettingsAnchor, in settings: AppSettings) -> ModePick? {
        guard anchor.page == .modes else { return nil }
        guard anchor.section == HomeMode.sectionTitle else {
            return builtInModes.first { $0.title == anchor.section }.map { ModePick.builtIn($0) } ?? .keys
        }
        guard let row = anchor.row else { return nil }
        if row == keysTitle, !anchor.opens { return .keys }
        let own = settings.customModes.first { $0.name == row }.map { ModePick.own($0.id) }
        let fixed = builtInModes.first { $0.title == row }.map { ModePick.builtIn($0) }
        return anchor.opens ? own ?? fixed : fixed ?? own
    }
}

extension ModeIcon {
    /// Its outline in the list. As Windows' `Glyphs`, each app from its own symbols.
    var symbol: String {
        switch self {
        case .dictate: return ModeRowMetrics.symbol(.dictate)
        case .ask: return ModeRowMetrics.symbol(.ask)
        case .edit: return ModeRowMetrics.symbol(.editSelection)
        case .translate: return ModeRowMetrics.symbol(.translate)
        case .mail: return "envelope"
        case .points: return "list.bullet"
        case .notes: return "list.clipboard"
        case .formal: return "briefcase"
        case .prompt: return "text.bubble"
        case .code: return "chevron.left.forwardslash.chevron.right"
        case .own: return "square.and.pencil"
        }
    }
}

/// The look of a sheet round the list and the pane (as `PageScaffold.sheetPage`'s): its page, its inks, its buttons.
struct ModesSheet: ViewModifier {
    func body(content: Content) -> some View {
        content
            .environment(\.settingsCards, true)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .background(Sheet.page)
            .foregroundStyle(Sheet.primary, Sheet.secondary)
            .tint(Sheet.accent)
            .buttonStyle(SheetButtonStyle())
    }
}

// MARK: The list

enum ModeListMetrics {
    /// A row with its line, and one without.
    static let row: CGFloat = 50
    static let short: CGFloat = 40
    /// A row's text and icon stand this far in from its fill, and the page's title with them.
    static let inset: CGFloat = Space.m
}

/// A row of the list that's a button (New mode): the row draws itself.
struct ModeListButtonStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View { configuration.label }
}

/// A row of Modes' list: its icon, its name with its key at the end, and at most one line of what it does. The chosen one is
/// on the sidebar's soft selection. The whole row is the target. Windows: `ModesList.MakeRow`.
struct ModeListRow: View {
    let symbol: String
    let title: String
    var line: String? = nil
    /// Its key in a few signs ("Fn ⌃"), or "Off".
    var key: String? = nil
    var isChosen = false
    /// Drawn quietly: New mode, which is no mode.
    var isQuiet = false
    /// Nil for a row that's a button's label.
    var choose: (() -> Void)? = nil
    @Environment(\.isEnabled) private var isEnabled
    @State private var hovering = false

    var body: some View {
        if let choose {
            face
                .onTapGesture { if self.isEnabled { choose() } }
                .accessibilityElement(children: .ignore)
                .accessibilityLabel(title)
                .accessibilityValue([key, line].compactMap { $0 }.joined(separator: ", "))
                .accessibilityAddTraits(isChosen ? [.isButton, .isSelected] : .isButton)
                .accessibilityAction { if self.isEnabled { choose() } }
        } else {
            face
        }
    }

    private var face: some View {
        HStack(alignment: .center, spacing: Space.m) {
            Image(systemName: symbol)
                .font(.icon(IconSize.medium))
                .foregroundStyle(isChosen ? Sheet.primary : Sheet.secondary)
                .frame(width: IconSize.large)
            VStack(alignment: .leading, spacing: 0) {
                name
                if let line { lineText(line) }
            }
        }
        .padding(.horizontal, ModeListMetrics.inset)
        .frame(maxWidth: .infinity, alignment: .leading)
        .frame(height: line == nil ? ModeListMetrics.short : ModeListMetrics.row)
        .background { fill }
        .opacity(isEnabled ? 1 : 0.55)
        .contentShape(Rectangle())
        .onHover { self.hovering = $0 }
    }

    private var name: some View {
        HStack(alignment: .firstTextBaseline, spacing: Space.s) {
            Text(title)
                .textStyle(.rowTitle)
                .foregroundStyle(isQuiet ? Sheet.secondary : Sheet.primary)
                .lineLimit(1)
                .truncationMode(.tail)
                // A name of the speaker's own may be longer than the list.
                .fitProbe(title, .rowTitle, expected: true)
                .fontWeight(isChosen ? .semibold : nil)
                .frame(maxWidth: .infinity, alignment: .leading)
            if let key {
                Text(key)
                    .textStyle(.detail, numeric: true)
                    .foregroundStyle(Sheet.secondary)
                    .lineLimit(1)
                    .fixedSize()
            }
        }
    }

    private func lineText(_ line: String) -> some View {
        Text(line)
            .textStyle(.detail)
            .foregroundStyle(Sheet.secondary)
            .lineLimit(1)
            .truncationMode(.tail)
            .fitProbe(line, .detail, expected: true)
    }

    @ViewBuilder private var fill: some View {
        if isChosen {
            // The sidebar's soft selection (round 10), no card.
            RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
                .fill(Brand.selection)
        } else {
            RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
                .fill(Sheet.controlFill)
                .opacity(hovering && isEnabled ? 0.6 : 0)
                .animation(Motion.reduced ? nil : Motion.quick, value: hovering)
        }
    }
}

// MARK: The pane

/// Where the pane stands: alone in the page (the narrow window) or beside the list, and how far its cards end from the
/// window's edge.
struct ModePanePlace: Equatable {
    var isAlone = false
    var trailing: CGFloat = Sheet.padding
}

private struct ModePanePlaceKey: EnvironmentKey {
    static let defaultValue = ModePanePlace()
}

extension EnvironmentValues {
    var modePanePlace: ModePanePlace {
        get { self[ModePanePlaceKey.self] }
        set { self[ModePanePlaceKey.self] = newValue }
    }
}

/// The pane beside the list: the mode's name with its switch and its menu at the end of the line, how it's used under it, then
/// its stage, its text and how it runs, `Space.xl` apart. It scrolls by itself. Windows: `ModePage`.
struct ModePane<Name: View, Controls: View, Content: View>: View {
    /// How it's used, in a line; the rest is behind the "?" after it.
    let use: String?
    let help: String?
    /// The mode, for the "?".
    let topic: String
    let name: Name
    let controls: Controls
    let content: Content
    @Environment(\.modePanePlace) private var place
    @State private var scrolled = false

    init(topic: String, use: String? = nil, help: String? = nil, @ViewBuilder name: () -> Name,
         @ViewBuilder controls: () -> Controls, @ViewBuilder content: () -> Content) {
        self.topic = topic
        self.use = use
        self.help = help
        self.name = name()
        self.controls = controls()
        self.content = content()
    }

    var body: some View {
        GeometryReader { outer in
            let lead: CGFloat = place.isAlone ? Space.l : Space.xl
            let width: CGFloat = max(0, min(HistoryWidth.detailText, outer.size.width - lead - place.trailing))
            ScrollViewReader { proxy in
                ScrollView {
                    VStack(alignment: .leading, spacing: 0) {
                        head
                            .padding(.top, place.isAlone ? Space.s : Sheet.titleTop)
                            .padding(.bottom, Space.l)
                        VStack(alignment: .leading, spacing: Space.xl) { content }
                            .frame(maxWidth: .infinity, alignment: .leading)
                    }
                    .frame(width: width, alignment: .leading)
                    .padding(.leading, lead)
                    .padding(.bottom, Space.xxxl)
                    .frame(maxWidth: .infinity, alignment: .leading)
                }
                .scrollIndicators(.automatic)
                .onScrollGeometryChange(for: Bool.self) { geometry in
                    geometry.contentOffset.y + geometry.contentInsets.top > 0.5
                } action: { _, isScrolled in
                    self.scrolled = isScrolled
                }
                .modifier(LandingScroll(proxy: proxy))
            }
        }
        .overlay(alignment: .top) { TitleEdge(shown: scrolled) }
    }

    private var head: some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            HStack(alignment: .center, spacing: Space.m) {
                name.frame(maxWidth: .infinity, alignment: .leading)
                controls
            }
            .frame(minHeight: Space.xxl)
            if let use {
                HStack(alignment: .firstTextBaseline, spacing: Space.xs) {
                    Text(use)
                        .textStyle(.body)
                        .foregroundStyle(Sheet.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                        .fitProbe(use, .body)
                        .help(help ?? "")
                }
            }
        }
    }
}

extension ModePane where Name == ModePaneTitle {
    /// A pane whose name can't be changed: a built-in mode's, and the keys'.
    init(_ title: String, use: String? = nil, help: String? = nil, @ViewBuilder controls: () -> Controls,
         @ViewBuilder content: () -> Content) {
        self.init(topic: title, use: use, help: help, name: { ModePaneTitle(title: title) }, controls: controls, content: content)
    }
}

/// The name over a pane. A landing on the mode itself gives it VoiceOver's focus, with nothing lit: the whole pane is what was
/// asked for.
struct ModePaneTitle: View {
    let title: String
    @Environment(\.settingsLanding) private var landing

    var body: some View {
        Text(title)
            .textStyle(.pageTitle)
            .foregroundStyle(Sheet.primary)
            .lineLimit(1)
            .truncationMode(.tail)
            .fitProbe(title, .pageTitle)
            .accessibilityAddTraits(.isHeader)
            .modifier(ModeNameLanding(title: title, landing: landing))
    }
}

/// VoiceOver's focus on a pane's name for a landing on the mode `title`, rather than on a row of its pane.
struct ModeNameLanding: ViewModifier {
    let title: String
    let landing: SettingsLanding?

    private var quiet: SettingsLanding? {
        guard var landing else { return nil }
        let anchor = landing.anchor
        let isItself = anchor.section == HomeMode.sectionTitle ? anchor.row == title : anchor.section == title && anchor.row == nil
        guard isItself else { return nil }
        landing.lit = false
        landing.scrolls = false
        return landing
    }

    func body(content: Content) -> some View {
        content.modifier(LandingTarget(landing: quiet, scrollID: SettingsLanding.sectionScrollID))
    }
}

/// The … beside a mode's switch: what's done with the mode and isn't done often.
struct ModeMenu<Items: View>: View {
    @ViewBuilder var items: Items

    var body: some View {
        Menu {
            items
        } label: {
            Image(systemName: "ellipsis")
                .font(.icon(IconSize.regular, weight: .semibold))
                .accessibilityHidden(true)
        }
        .menuStyle(.button)
        .buttonStyle(SheetButtonStyle())
        .menuIndicator(.hidden)
        .fixedSize()
        .help(L("更多操作", "More actions"))
        .accessibilityLabel(L("更多操作", "More actions"))
    }
}

/// A card under its name, with quiet links at the end of the name's line (the instruction's Examples, Asked lately's History).
/// As `CardSection`, which has none.
struct ModePaneCard<Links: View, Content: View>: View {
    let title: String
    @ViewBuilder var links: Links
    @ViewBuilder var content: Content

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(alignment: .center, spacing: Space.l) {
                SectionTitle(title: title)
                Spacer(minLength: 0)
                links
            }
            // The name on the card's edge, as drawn (4.0) and as `CardSection`'s.
            .padding(.bottom, Sheet.labelGap)
            VStack(alignment: .leading, spacing: 0) { content }
                .padding(.horizontal, Sheet.panelInset)
                .padding(.vertical, Space.xs)
                .frame(maxWidth: .infinity, alignment: .leading)
                .background { CardSurface() }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }
}

/// Makes a pane's trial as the pane appears and keeps it while it shows. The pane isn't drawn again as the trial changes, only
/// what watches it (`ModeStage`).
struct WithTrial<Content: View>: View {
    @StateObject private var kept: Kept
    private let content: (TrialModel) -> Content

    private final class Kept: ObservableObject {
        let trial: TrialModel
        init(_ trial: TrialModel) { self.trial = trial }
    }

    init(_ make: @escaping @MainActor () -> TrialModel, @ViewBuilder content: @escaping (TrialModel) -> Content) {
        _kept = StateObject(wrappedValue: Kept(make()))
        self.content = content
    }

    var body: some View { content(kept.trial) }
}

// MARK: Asked lately

/// The last questions asked, on Ask's pane, at most four (`AskedLately`): each with its answer's first line and when it was, a
/// click opens it in History. Before the first question, three things one might ask, which a click puts on the stage. Windows:
/// `AskPage.ShowAsked`.
struct AskedLatelyCard: View {
    /// A question of the picture's own (`modes-ask-<lang>.png`).
    struct Sample {
        let question: String
        let answer: String
        let stamp: String
    }

    /// What the pictures show instead of what History holds; empty: the examples.
    nonisolated(unsafe) static var picture: [Sample] = []

    @ObservedObject private var history = HistoryStore.shared
    let openHistory: () -> Void
    /// Opens the record with this ID.
    let open: (String) -> Void
    /// Puts a question on the stage.
    let ask: (String) -> Void

    init(openHistory: @escaping () -> Void, open: @escaping (String) -> Void, ask: @escaping (String) -> Void) {
        self.openHistory = openHistory
        self.open = open
        self.ask = ask
    }

    private var questions: [AskedLately.Question] {
        AskedLately.questions(history.records.lazy.map { (record: DictationRecord) -> AskedLately.Candidate in
            AskedLately.Candidate(id: record.id, status: record.status.pruningKind, kind: record.kind, question: record.rawText,
                                  answer: record.answer, date: record.date)
        })
    }

    var body: some View {
        if UISnapshots.active {
            if Self.picture.isEmpty {
                examples
            } else {
                asked {
                    ForEach(Array(Self.picture.enumerated()), id: \.offset) { index, sample in
                        if index > 0 { CardDivider() }
                        AskedRow(question: sample.question, answer: sample.answer, stamp: sample.stamp) {}
                    }
                }
            }
        } else {
            let questions = self.questions
            if questions.isEmpty {
                examples
            } else {
                asked {
                    ForEach(questions) { question in
                        if question.id != questions.first?.id { CardDivider() }
                        AskedRow(question: question.question, answer: question.answer,
                                 stamp: RecentStamp.text(of: question.date)) { self.open(question.id) }
                    }
                }
            }
        }
    }

    private func asked<Rows: View>(@ViewBuilder rows: () -> Rows) -> some View {
        ModePaneCard(title: L("最近的提问", "Recent questions")) {
            Button(SettingsPage.history.title + " ›", action: openHistory)
                .buttonStyle(SheetLinkButtonStyle())
                .frame(height: Space.l)
        } content: {
            rows()
        }
    }

    private var examples: some View {
        ModePaneCard(title: L("示例问题", "Example questions")) {
            EmptyView()
        } content: {
            ForEach(Array(AskedLately.examples.enumerated()), id: \.offset) { index, example in
                if index > 0 { CardDivider() }
                AskedRow(question: example, answer: nil, stamp: nil) { self.ask(example) }
            }
        }
    }
}

/// A question, its answer under it and when it was asked at the end of its line; the whole row is the button.
private struct AskedRow: View {
    let question: String
    let answer: String?
    let stamp: String?
    let action: () -> Void
    @State private var hovering = false

    var body: some View {
        Button(action: action) {
            VStack(alignment: .leading, spacing: 0) {
                HStack(alignment: .firstTextBaseline, spacing: Space.m) {
                    Text(question)
                        .textStyle(.rowTitle)
                        .foregroundStyle(Sheet.primary)
                        // An example is read whole; a question is known by its start.
                        .lineLimit(answer == nil ? nil : 1)
                        .truncationMode(.tail)
                        .multilineTextAlignment(.leading)
                        .fixedSize(horizontal: false, vertical: true)
                        .fitProbe(question, .rowTitle, expected: answer != nil)
                        .frame(maxWidth: .infinity, alignment: .leading)
                    if let stamp {
                        Text(stamp).textStyle(.detail, numeric: true).foregroundStyle(Sheet.secondary).fixedSize()
                    }
                }
                if let answer {
                    Text(answer)
                        .textStyle(.detail)
                        .foregroundStyle(Sheet.secondary)
                        .lineLimit(1)
                        .truncationMode(.tail)
                        .fitProbe(answer, .detail, expected: true)
                }
            }
            .padding(.vertical, Space.s)
            .frame(maxWidth: .infinity, minHeight: RowMetrics.sheetMinHeight, alignment: .leading)
            .background {
                RoundedRectangle(cornerRadius: Radius.control, style: .continuous)
                    .fill(Sheet.controlFill)
                    .padding(.horizontal, -Space.s)
                    .opacity(hovering ? 0.6 : 0)
                    .animation(Motion.reduced ? nil : Motion.quick, value: hovering)
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .onHover { self.hovering = $0 }
        .accessibilityLabel(question)
        .accessibilityValue([stamp, answer].compactMap { $0 }.joined(separator: ", "))
    }
}
