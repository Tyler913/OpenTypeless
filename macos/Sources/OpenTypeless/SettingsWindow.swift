import AppKit
import Combine
import SwiftUI
import TypelessCore

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextStyle)
// design-spacing: strict (scripts/ci/test_design_tokens.py: paddings and spacings on the 4-pt grid)

/// The settings window's pages (WO-100, WO-217): their raw values are `TypelessCore.SettingsPages.all`, a tab's after its
/// place's (`settings/ai`). What the sidebar lists is `SettingsPlace`. Earlier versions named pages otherwise: `parse(_:)`
/// takes those names too.
enum SettingsPage: String, CaseIterable, Identifiable {
    case home, history, modes, words, you = "words/you", apps, general = "settings/general", recording = "settings/recording", ai = "settings/ai"

    /// The page's name in a picture's: `settings-ai` in `default-en-settings-ai.png`.
    var id: String { rawValue.replacingOccurrences(of: "/", with: "-") }

    var title: String {
        switch self {
        case .home: return L("主页", "Home")
        case .history: return L("历史记录", "History")
        case .modes: return L("模式", "Modes")
        case .words: return L("词汇", "Words")
        case .you: return L("你", "You")
        case .apps: return L("应用", "Apps")
        case .general: return L("通用", "General")
        case .recording: return L("录音与文字", "Recording & text")
        case .ai: return L("AI 服务商", "AI providers")
        }
    }

    /// The outline symbol of a search result on the page; a place's in the sidebar is `SettingsPlace.symbol`.
    var symbol: String {
        switch self {
        case .you: return "person"
        case .general: return "gearshape"
        case .recording: return "mic"
        case .ai: return "cpu"
        case .home, .history, .modes, .words, .apps: return place.symbol
        }
    }

    /// How the page lays its sections out (WO-101): two columns where its two halves are peers, else one column as wide
    /// (4.0: every page's title and cards stand on the same two edges); Words and AI providers put their sections in pairs in
    /// it (`SheetPairs`). Home, History and Modes lay themselves out.
    enum Layout { case own, twoColumn, single }

    var layout: Layout {
        switch self {
        case .home, .history, .modes: return .own
        case .recording, .general: return .twoColumn
        case .words, .you, .apps, .ai: return .single
        }
    }

    /// The place of the sidebar the page is in.
    var place: SettingsPlace {
        switch self {
        case .home: return .home
        case .history: return .history
        case .modes: return .modes
        case .words, .you: return .words
        case .apps: return .apps
        case .general, .recording, .ai: return .settings
        }
    }

    /// Whether the page is one of its place's tabs: `PlaceHead` has its title then, not the page.
    var isTab: Bool { place.pages.count > 1 }

    /// The page `raw` names: today's raw value, or a name an earlier version used ("keys", "style", "providers"), as
    /// `TypelessCore.SettingsPages.page` maps them; nil for anything else.
    static func parse(_ raw: String?) -> SettingsPage? {
        guard let raw, let page = SettingsPages.page(raw) else { return nil }
        return SettingsPage(rawValue: page)
    }
}

/// The sidebar's places, top to bottom (WO-217): what you come back to look at, then what shapes your text, then the app
/// itself. Settings has three pages and Words two, as tabs in the place's head (`PlaceHead`).
enum SettingsPlace: String, CaseIterable, Identifiable {
    case home, history, modes, words, apps, settings

    var id: String { rawValue }

    /// Its pages, in its tabs' order.
    var pages: [SettingsPage] {
        switch self {
        case .home: return [.home]
        case .history: return [.history]
        case .modes: return [.modes]
        case .words: return [.words, .you]
        case .apps: return [.apps]
        case .settings: return [.general, .recording, .ai]
        }
    }

    var title: String {
        self == .settings ? L("设置", "Settings") : (pages.first ?? .home).title
    }

    /// The place's name in `language` (WO-113: the sidebar is measured from the names in every UI language).
    func title(in language: AppLanguage) -> String {
        inLanguage(language) { self.title }
    }

    /// Every one has a filled form (`.fill`), which the chosen place wears in the sidebar.
    var symbol: String {
        switch self {
        case .home: return "house"
        case .history: return "clock"
        case .modes: return "square.stack.3d.up"
        case .words: return "character.book.closed"
        case .apps: return "square.grid.2x2"
        case .settings: return "gearshape"
        }
    }
}

/// Where a search result, a Fix or the launch lands on a page: a section, and a row in it, by the titles the page shows
/// (in the UI language, as `L(…)` gives them, so the index's pairs and the pages' agree). `scrollID` is for what isn't a
/// titled section or row: a view the page lists by an identity of its own, as Providers lists its cards by `ProviderID`.
/// `opens`: one of the speaker's modes, from Home or the panel (WO-194): it comes before a built-in one of the same name.
struct SettingsAnchor: Equatable {
    let page: SettingsPage
    let section: String
    var row: String? = nil
    var scrollID: AnyHashable? = nil
    var opens = false

    /// Where `modes/<pane>` leads (WO-217): a built-in mode, the keys, or the speaker's mode with that ID; nil for a name with no
    /// pane, or a mode there isn't (Modes opens then).
    @MainActor static func pane(_ raw: String?, settings: AppSettings) -> SettingsAnchor? {
        guard let pane = SettingsPages.modePane(raw) else { return nil }
        switch pane {
        case "dictate": return HomeMode.anchor(.dictate)
        case "ask": return HomeMode.anchor(.ask)
        case "edit": return HomeMode.anchor(.editSelection)
        case "translate": return HomeMode.anchor(.translate)
        case "keys": return SettingsAnchor(page: .modes, section: L("听写快捷键", "Dictation shortcut"))
        default:
            guard let mode = settings.customModes.first(where: { $0.id.caseInsensitiveCompare(pane) == .orderedSame }) else { return nil }
            return SettingsAnchor(page: .modes, section: HomeMode.sectionTitle, row: mode.name, opens: true)
        }
    }
}

/// A landing under way: its anchor, whether the highlight shows, and a number telling it from the landing before.
struct SettingsLanding: Equatable {
    let anchor: SettingsAnchor
    var lit: Bool
    let serial: Int
    /// Whether the page scrolls to it; not for a mode itself, whose pane starts at its top (4.0).
    var scrolls = true

    /// The identities a landed-on section title or row takes (`LandingTarget`), which `PageScaffold` scrolls to.
    static let sectionScrollID = "settings.landing.section"
    static let rowScrollID = "settings.landing.row"
    /// How long after the page appears it scrolls: the page's rows are laid out by then.
    static let scrollDelay: TimeInterval = 0.15
    /// How long after the scroll a landed row or section has to take VoiceOver's focus (`LandingTarget`) before the
    /// landing is announced instead: its row comes into view, and is laid out, within this.
    static let focusWait: TimeInterval = 0.5
}

@MainActor
final class SettingsNavigation: ObservableObject {
    /// The page shown. A page other than the landing's ends the landing: a click in the sidebar never lands.
    @Published var page: SettingsPage = .home {
        didSet {
            if landing?.anchor.page != page { landing = nil }
            if page != .history, historyEntry != nil { historyEntry = nil }
        }
    }
    /// The dictation History opens on, its comparison open (WO-219); nil once the page has taken it.
    @Published var historyEntry: HistoryEntryRequest?
    /// What was chosen last in Modes' list (4.0), which it opens on again while the app runs. Nothing is drawn from it.
    var modePick: ModePick?
    /// False while the settings window is closed. The window is kept when closed, and SwiftUI never tells the views in
    /// it that they've gone, so the page is taken out instead: its onDisappear then stops the shortcut recorder, the
    /// microphone test and its timers, as hiding the Windows settings window does.
    @Published var isWindowOpen = true
    /// The landing on the page shown, if any (`land(on:)`).
    @Published private(set) var landing: SettingsLanding?
    /// Counts the clicks in the sidebar on the page that's shown already (WO-177): Modes shows its list
    /// again where a mode's pane is alone, and the other pages do nothing.
    @Published private(set) var clicksOnShownPage = 0
    /// The sidebar's search: its own object, so typing in it redraws the sidebar and not the page.
    let search = SettingsSearch()
    /// The models a mode's picker has listed (WO-171), kept while the window is open.
    let modelLists = ModelLists()

    private var landings = 0
    private var fade: DispatchWorkItem?

    init() {
        search.navigation = self
    }

    /// Opens the anchor's page, scrolls its row (or section) to the middle and highlights it: the soft selection for
    /// `Motion.feedback`, then fading over `Motion.standard` (gone at once with Reduce Motion). Held in the snapshots.
    /// The row (or section title) takes VoiceOver's focus (`LandingTarget`), and VoiceOver reads it there, as Narrator
    /// reads the control a Windows landing focuses; the keyboard focus stays where it was, since a grouped form gives no
    /// reliable way to move it to a row. Only a landing nothing took the focus for (a provider's card, which the page
    /// lists by identity; a row the page doesn't show now) is announced, "Section, Row", once.
    func land(on anchor: SettingsAnchor) {
        landings += 1
        fade?.cancel()
        landing = SettingsLanding(anchor: anchor, lit: true, serial: landings)
        page = anchor.page
        guard !UISnapshots.active else { return }
        let serial = landings
        let spoken = anchor.row.map { "\(anchor.section), \($0)" } ?? anchor.section
        DispatchQueue.main.asyncAfter(deadline: .now() + SettingsLanding.scrollDelay + SettingsLanding.focusWait) { [weak self] in
            guard let self, self.landing?.serial == serial, LandingTarget.focused != serial else { return }
            SettingsSearch.announce(spoken)
        }
        let work = DispatchWorkItem { [weak self] in
            guard let self, self.landing?.serial == serial else { return }
            withAnimation(Motion.reduced ? nil : Motion.standard) { self.landing?.lit = false }
        }
        fade = work
        // From when the page has scrolled to it.
        DispatchQueue.main.asyncAfter(deadline: .now() + SettingsLanding.scrollDelay + Motion.feedback, execute: work)
    }

    /// As `land(on:)`. No page is gone back to from a mode any more (4.0), so where it was opened from doesn't matter.
    func land(on anchor: SettingsAnchor, returningTo row: SettingsAnchor) { land(on: anchor) }

    /// Opens a place as a click in the sidebar does: on its first tab, or on the tab that's shown already.
    func show(_ place: SettingsPlace) {
        guard page.place != place, let first = place.pages.first else { return }
        page = first
    }

    /// Opens History with `text` in its own search, in place of the sidebar's.
    func searchHistory(_ text: String) {
        search.clear()
        page = .history
        historyEntry = HistoryEntryRequest(search: text)
    }

    /// Leads to what still stands in the way of a dictation, as Home's Fix does.
    func fix(_ issue: SetupIssue) {
        if let anchor = issue.anchor { land(on: anchor) } else { page = issue.page }
    }

    /// The sidebar's selected page was clicked.
    func clickedShownPage() { clicksOnShownPage += 1 }

    /// Opens a search result: its page, landing on its section or row. The search is cleared.
    func open(_ result: SettingsIndex.Result) {
        guard let page = SettingsPage.parse(result.entry.page) else { return }
        search.clear()
        if let section = result.sectionTitle {
            land(on: SettingsAnchor(page: page, section: section, row: result.rowTitle))
        } else {
            self.page = page
        }
    }

    /// Ends a landing and the search, and forgets the models listed: the window closed.
    func reset() {
        fade?.cancel()
        landing = nil
        search.clear()
        modelLists.forget()
    }
}

/// The sidebar's search field and its results (WO-22): the query, the row the arrow keys have selected (the results, and
/// after them the one that looks for the same words in History), and a count that asks the field for the keyboard focus (⌘F).
@MainActor
final class SettingsSearch: ObservableObject {
    @Published var query = "" {
        didSet {
            guard query != oldValue else { return }
            selected = 0
            announceResults()
        }
    }
    @Published var selected = 0
    @Published var focusRequest = 0
    weak var navigation: SettingsNavigation?
    /// The result count's announcement, waiting for typing to pause (`announceResults`).
    private var pendingAnnouncement: DispatchWorkItem?

    /// How long after the last keystroke the result count is announced: each keystroke's own announcement cut off
    /// VoiceOver's echo of the letter typed.
    static let announceDelay: TimeInterval = 0.3

    /// What's looked for: the query without the spaces round it.
    var words: String { query.trimmingCharacters(in: .whitespacesAndNewlines) }

    var isSearching: Bool { !words.isEmpty }

    /// The settings matching the query, in the UI language, best first.
    var results: [SettingsIndex.Result] {
        // Each of the speaker's own modes by its name too (WO-125).
        SettingsIndex.search(query, language: AppLanguage.resolved, platform: .macOS,
                             modes: AppSettings.shared.customModes.map(\.name))
    }

    func clear() { query = "" }

    /// ↓ and ↑ in the field: the selection moves through the rows, the field keeps the focus. VoiceOver, which stays on the
    /// field, is told the row now selected, a result's title and where it is ("Test microphone, Settings › Recording &
    /// text"), as Narrator reads a suggestion of the Windows search box.
    func move(by step: Int) {
        guard isSearching else { return }
        let results = results
        selected = min(max(selected + step, 0), results.count)
        Self.announce(spokenRow(selected, of: results))
    }

    /// What the row at `index` is called: a result, or after the last of them the way on to History.
    private func spokenRow(_ index: Int, of results: [SettingsIndex.Result]) -> String {
        results.indices.contains(index) ? Self.spoken(results[index]) : Self.inHistory(words)
    }

    /// What a result is called for VoiceOver: its title, then where it is, if anywhere. The same as the Windows
    /// suggestion's accessible name.
    static func spoken(_ result: SettingsIndex.Result) -> String {
        result.path.isEmpty ? result.title : "\(result.title), \(result.path)"
    }

    /// Return in the field: opens the selected result, or History on these words.
    func openSelected() {
        guard isSearching else { return }
        let results = results
        if results.indices.contains(selected) {
            navigation?.open(results[selected])
        } else {
            navigation?.searchHistory(words)
        }
    }

    /// The last row, under the results and where there are none: the same words, looked for in History. As on Windows.
    static func inHistory(_ query: String) -> String {
        L("在历史记录中搜索「\(query)」", "Search History for “\(query)”")
    }

    /// What the results say when there are none.
    static func noMatch(_ query: String) -> String {
        L("没有符合「\(query)」的设置", "No settings match “\(query)”")
    }

    /// "{n} settings found", or that none match, and then the first row, which Return opens, once typing pauses
    /// (`announceDelay` after the last change of the query), at the normal priority, so it never cuts off VoiceOver's echo
    /// of a letter. ↓ and ↑ are still said at once.
    private func announceResults() {
        pendingAnnouncement?.cancel()
        pendingAnnouncement = nil
        guard isSearching, !UISnapshots.active else { return }
        let work = DispatchWorkItem { [weak self] in
            guard let self, self.isSearching else { return }
            let results = self.results
            let count = results.count
            let found = count == 0 ? SettingsSearch.noMatch(self.words)
                : count == 1 ? L("找到 1 个设置", "1 setting found") : L("找到 \(count) 个设置", "\(count) settings found")
            SettingsSearch.announce(found + ". " + self.spokenRow(self.selected, of: results), priority: .medium)
        }
        pendingAnnouncement = work
        DispatchQueue.main.asyncAfter(deadline: .now() + Self.announceDelay, execute: work)
    }

    /// Says `text` once with VoiceOver, as the capsule's announcements: at once and over what VoiceOver is saying
    /// (`.high`), or after it (`.medium`).
    static func announce(_ text: String, priority: NSAccessibilityPriorityLevel = .high) {
        guard !UISnapshots.active else { return }
        NSAccessibility.post(element: NSApplication.shared, notification: .announcementRequested,
                             userInfo: [.announcement: text, .priority: priority.rawValue])
    }
}

extension Notification.Name {
    /// ⌘F on History: its own search box takes the focus (`HistoryPage`).
    static let historySearchFocus = Notification.Name("OpenTypeless.historySearchFocus")
}

/// The page area to the right of the sidebar.
struct SettingsDetailView: View {
    /// Only the UI language, not all of `AppSettings`: the pages watch the settings they show themselves, and a container
    /// that redrew on every change (each switch flipped, each key typed) rebuilt the whole page from scratch each time.
    @AppStorage(AppLanguage.defaultsKey) private var appLanguage: AppLanguage = .system
    @ObservedObject var navigation: SettingsNavigation
    let controller: SessionController

    var body: some View {
        content
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            // Round 9 (WO-37): the pages stand on the canvas, their cards raised off it (`surface.canvas`, `surface.card`).
            // A shape style as a background fills past the safe area by itself, under the toolbar too.
            .background(Theme.canvas)
            // The landing, to the page it's on: its sections and rows highlight themselves, its scaffold scrolls.
            .environment(\.settingsLanding, navigation.landing?.anchor.page == navigation.page ? navigation.landing : nil)
            // Rebuild everything when the UI language changes so every L(…) string refreshes.
            .id(appLanguage)
            // What "Try it" runs with (WO-178).
            .environment(\.trialHost, TrialHost(controller: controller, navigation: navigation))
    }

    private var settings: AppSettings { AppSettings.shared }

    @ViewBuilder private var content: some View {
        if !navigation.isWindowOpen {
            Color.clear
        } else {
            // A quick crossfade from one place to the next (WO-20): opacity only, no slide (Windows' entrance is its own
            // motion there). None with Reduce Motion.
            ZStack {
                place(of: navigation.page)
                    .id(navigation.page.place)
                    .transition(.opacity)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .animation(Motion.reduced ? nil : Motion.quick, value: navigation.page.place)
        }
    }

    /// A place's page, under the head with its tabs where it has some (WO-217). The head stays as a tab is chosen, so the
    /// tabs keep the keyboard's and VoiceOver's focus, and only the chosen tab's page is built.
    private func place(of shown: SettingsPage) -> some View {
        VStack(spacing: 0) {
            if shown.isTab {
                PlaceHead(page: shown, settings: settings) { self.navigation.page = $0 }
                    .fitProbeScope(shown.id)
            }
            ZStack {
                page(shown)
                    // WO-126: its probed texts are this page's, for the snapshots' side check (`FitProbe.Scope`).
                    .fitProbeScope(shown.id)
                    .id(shown)
                    .transition(.opacity)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .animation(Motion.reduced ? nil : Motion.quick, value: shown)
        }
    }

    @ViewBuilder private func page(_ shown: SettingsPage) -> some View {
        switch shown {
        case .home: HomePage(settings: settings, navigation: navigation, controller: controller)
        case .modes: ShortcutPage(settings: settings, navigation: navigation)
        case .recording: GeneralPage(settings: settings, part: .recording)
        case .words: StylePage(settings: settings, part: .words)
        case .you: StylePage(settings: settings, part: .style)
        case .apps: AppsPage(settings: settings)
        case .ai: AIProvidersPage(settings: settings, navigation: navigation, controller: controller)
        case .general: GeneralPage(settings: settings, part: .general)
        case .history: HistoryPage(history: HistoryStore.shared, settings: settings, controller: controller, files: controller.files,
                                   wanted: navigation.historyEntry, taken: { navigation.historyEntry = nil })
        }
    }
}

/// The head of a place with tabs (WO-217: Settings, Words): the place's name where every page's title stands, and its tabs at
/// the end of the line, the chosen one raised as `SheetSegmented` raises its choice. A tab that fixes what still stands in
/// the way of a dictation has the sidebar's warning dot. It stays over the page as the page scrolls. Windows' `PlaceHead`.
struct PlaceHead: View {
    let page: SettingsPage
    @ObservedObject var settings: AppSettings
    @ObservedObject private var permissions = PermissionsMonitor.shared
    let select: (SettingsPage) -> Void

    init(page: SettingsPage, settings: AppSettings, select: @escaping (SettingsPage) -> Void) {
        self.page = page
        _settings = ObservedObject(wrappedValue: settings)
        self.select = select
    }

    /// The rest of the gap to the first section is the page's own (`belowHead`), which scrolls.
    static let bottom: CGFloat = Space.s
    static let height: CGFloat = Sheet.titleTop + Space.xxl + PlaceHead.bottom
    static let belowHead: CGFloat = Sheet.titleBottom - PlaceHead.bottom

    var body: some View {
        GeometryReader { outer in
            let frame = SheetPlacement(width: outer.size.width)
            HStack(spacing: Space.m) {
                Text(page.place.title)
                    .textStyle(.pageTitle)
                    .foregroundStyle(Sheet.primary)
                    .lineLimit(1)
                    .fitProbe(page.place.title, .pageTitle)
                    .accessibilityAddTraits(.isHeader)
                Spacer(minLength: 0)
                // Words shows its two tabs side by side where they fit (4.0): nothing to choose there.
                if page.place != .words || !StylePage.isWide(outer.size.width) { tabs }
            }
            .frame(width: frame.column, height: Space.xxl)
            .padding(.top, Sheet.titleTop)
            .padding(.leading, frame.leading)
        }
        .frame(height: Self.height)
        .background(Sheet.page)
    }

    private var tabs: some View {
        let attention = Set(SetupIssue.current(settings: settings, permissions: permissions).map(\.page))
        return HStack(spacing: 2) {
            ForEach(page.place.pages) { tab in
                self.tab(tab, needsAttention: attention.contains(tab))
            }
        }
        .segmentTrack()
        .animation(Motion.choice, value: page)
        .fixedSize()
        // Another place's tabs are others: their thumb is where it is, and comes from nowhere.
        .id(page.place)
        .accessibilityElement(children: .contain)
        .accessibilityLabel(page.place.title)
    }

    private func tab(_ tab: SettingsPage, needsAttention: Bool) -> some View {
        let chosen = tab == page
        return Button { self.select(tab) } label: {
            HStack(spacing: Space.xs) {
                Text(tab.title)
                    .textStyle(.body)
                    .foregroundStyle(chosen ? Sheet.primary : Sheet.secondary)
                    .lineLimit(1)
                    .fitProbe(tab.title, .body)
                if needsAttention {
                    Circle()
                        .fill(Brand.warningFill)
                        .frame(width: SidebarMetrics.dot, height: SidebarMetrics.dot)
                }
            }
            .padding(.horizontal, Space.m)
            .frame(height: Sheet.controlHeight - 4)
            .chosenSegment(chosen)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(tab.title)
        .accessibilityValue(needsAttention ? L("需要处理", "Needs attention") : "")
        // The page's one-line description, as Windows' Narrator reads it (round 9's masthead line).
        .accessibilityHint(PageHue.subtitle(tab))
        .accessibilityAddTraits(chosen ? .isSelected : [])
    }
}

/// Native sidebar list on its own opaque surface (WO-43; on 2.14.1 a floating Liquid Glass panel). The selection is the List's own
/// (`List(selection:)` bound to the page's place), so the arrow keys, type-select, Full Keyboard Access and VoiceOver's
/// "selected" come from the system's table as before; only its drawing is the app's. The system draws a focused sidebar's
/// selection in the accent, ink: a near-black slab in Light mode, which turned light grey whenever another view had the
/// focus. Here the selected row is a soft tint, the same in every focus state (`SidebarSelection`).
struct SettingsSidebar: View {
    @ObservedObject var navigation: SettingsNavigation
    @ObservedObject var settings: AppSettings
    @ObservedObject var permissions = PermissionsMonitor.shared
    /// The search field at the top (WO-22): while it holds text, its results take the places' room.
    @ObservedObject var search: SettingsSearch
    /// What the sidebar's foot says (round 9). Not observed here: only the foot watches it, so a dictation starting or
    /// ending redraws the foot and nothing else in the sidebar.
    let status: SidebarStatus

    /// `status` is the settings window's, which follows its session; without one (a sidebar drawn on its own) the foot
    /// shows dictation at rest.
    init(navigation: SettingsNavigation, settings: AppSettings, status: SidebarStatus? = nil) {
        _navigation = ObservedObject(wrappedValue: navigation)
        _settings = ObservedObject(wrappedValue: settings)
        _search = ObservedObject(wrappedValue: navigation.search)
        self.status = status ?? SidebarStatus(controller: nil)
    }

    /// The places with a page that fixes what still stands in the way of a dictation: the list Home and the menu-bar panel
    /// show.
    private var attentionPlaces: Set<SettingsPlace> {
        Set(SetupIssue.current(settings: settings, permissions: permissions).map(\.page.place))
    }

    var body: some View {
        let attention = attentionPlaces
        let current = navigation.page.place
        let searching = search.isSearching
        List(selection: Binding<SettingsPlace?>(
            get: { navigation.page.place },
            set: { if let place = $0 { navigation.show(place) } }
        )) {
            // The search first, as in System Settings, so it sits inside the sidebar's own panel; it stays put while its
            // results take the places' room.
            searchField(current: current)
            if searching {
                results
            } else {
                ForEach(SettingsPlace.allCases) { place in
                    row(place, current: current, needsAttention: attention.contains(place))
                }
            }
        }
        .listStyle(.sidebar)
        // An opaque sidebar of the app's own colour (WO-43), not the system's glass: nothing under or behind it, and no
        // key or active state, changes what it draws.
        .scrollContentBackground(.hidden)
        .background(Surface.sidebar.ignoresSafeArea())
        // What the app is doing (WO-217), pinned to the sidebar's foot. On the sidebar's own surface (WO-103),
        // so a row the list scrolls under it is hidden rather than drawn through it.
        .safeAreaInset(edge: .bottom, spacing: 0) {
            SidebarFoot(status: status, navigation: navigation)
                .background { if UISnapshots.active { SidebarProbe(part: .footer) } }
                .padding(.horizontal, SidebarSelection.inset) // spacing-exempt: the system selection's own inset
                .padding(.bottom, Space.s)
                .frame(maxWidth: .infinity)
                .background(Surface.sidebar.ignoresSafeArea())
        }
        .id(settings.appLanguage)
    }

    /// A place's row (WO-217): its outline symbol and its name, quiet, with no tile (amber and crimson say what's said and
    /// what's written, so nothing else in the window is a colour of its own); the chosen one in ink on the soft fill. A place
    /// with a page that fixes a setup issue has the warning dot at its end.
    private func row(_ place: SettingsPlace, current: SettingsPlace, needsAttention: Bool) -> some View {
        let isCurrent = place == current
        return HStack(spacing: Space.s) {
            // The chosen place's is solid black, as on Windows.
            Image(systemName: place.symbol)
                .symbolVariant(isCurrent ? .fill : .none)
                .font(.icon(IconSize.medium))
                .foregroundStyle(isCurrent ? Brand.ink : Sheet.secondary)
                .frame(width: IconSize.medium)
                .accessibilityHidden(true)
            // WO-113: probed, so a name cut at the minimum is in trimmed.txt and clipped.txt.
            Text(place.title).lineLimit(1).fitProbe(place.title, nil)
            Spacer(minLength: 0)
            if needsAttention {
                Circle()
                    .fill(Brand.warningFill)
                    .frame(width: SidebarMetrics.dot, height: SidebarMetrics.dot)
                    .accessibilityLabel(L("需要处理", "Needs attention"))
            }
        }
        .frame(height: Sheet.searchHeight + SidebarSelection.gap)
        // The snapshots' sidebar.txt (WO-103): where the last place's row ends.
        .background { if UISnapshots.active && place == SettingsPlace.allCases.last { SidebarProbe(part: .lastRow) } }
        .modifier(SelectedRowInk(isSelected: isCurrent))
        .modifier(ClickOnShownPage(isShown: isCurrent) { navigation.clickedShownPage() })
        .listItemTint(.monochrome)
        .listRowBackground(SidebarSelection(isSelected: isCurrent))
        // Its icon stands under the search's magnifier, its name under the search's words.
        .listRowInsets(EdgeInsets(top: 0, leading: Self.rowInset, bottom: 0, trailing: Self.rowInset))
        .tag(place)
    }

    /// Every search's look (`SearchField`), edge to edge with the selection below it (WO-26): no row insets, as the header has
    /// none, and out past the sidebar's own row margin, which leaves even an inset-less row 5 pt inside the selection's 10 pt
    /// on either side, so the field and the selected page share one left edge (and one right edge).
    ///
    /// ⌘K gives it the focus (⌘F does too, but on History).
    private func searchField(current: SettingsPlace) -> some View {
        SidebarSearch(search: search)
            // From inside the list's first row, the table the rows are in is found and its own highlight turned off.
            .background(SystemSelectionHidden(place: current).accessibilityHidden(true))
            .padding(.top, Space.xs)
            .padding(.horizontal, SidebarSelection.inset - Self.rowMargin) // spacing-exempt: the sidebar's own row margin
            .padding(.bottom, Space.s)
            .listRowInsets(EdgeInsets())
            .selectionDisabled()
    }

    /// A result's "Settings › AI providers" as it's drawn (WO-104): a line breaks only after " › ", never inside a page's name
    /// ("Recording & / text › Microphone" was three lines). Non-breaking spaces and hyphens in the name, word joiners
    /// between its letters where they are Chinese, Japanese or Korean (which break anywhere), and a non-breaking space
    /// before the "›". The section may still wrap. VoiceOver reads `path` as it is.
    static func wrappingPath(_ result: SettingsIndex.Result) -> String {
        var steps = result.pathSteps
        guard let last = steps.popLast() else { return "" }
        let isSection = result.entry.kind == .row && last == result.sectionTitle && !steps.isEmpty
        return steps.map { unbroken($0) + "\u{00A0}› " }.joined() + (isSection ? last : unbroken(last))
    }

    /// `text` with no place a line may break.
    static func unbroken(_ text: String) -> String {
        let joined = text.replacingOccurrences(of: " ", with: "\u{00A0}").replacingOccurrences(of: "-", with: "\u{2011}")
        let breaksAnywhere = joined.unicodeScalars.contains { scalar in
            scalar.properties.isIdeographic || (0x3040...0x30FF).contains(scalar.value) || (0xAC00...0xD7AF).contains(scalar.value)
        }
        return breaksAnywhere ? joined.map { String($0) }.joined(separator: "\u{2060}") : joined
    }

    /// How far in from the row's edges the sidebar lays out an inset-less row's content (measured in the snapshots: the
    /// field drew at 15 pt, the selection at 10 pt).
    private static let rowMargin: CGFloat = 15
    /// From there to where a row's icon starts, `Space.m` inside the selection's edge.
    private static let rowInset: CGFloat = SidebarSelection.inset + Space.m - rowMargin

    /// The results: each row's title with the letters typed heavier, and under it where it is, with its page's symbol
    /// before it, only where that changes, so five settings of one page say it once (VoiceOver hears it with
    /// each). Last the same words looked for in History, which is there when no setting matches too. The row ↓ and ↑ have
    /// selected, at first the first, is on the soft fill; a click or Return opens it.
    @ViewBuilder private var results: some View {
        let results = search.results
        let words = search.words
        if results.isEmpty {
            Text(SettingsSearch.noMatch(words))
                .textStyle(.caption)
                .foregroundStyle(Sheet.secondary)
                .fixedSize(horizontal: false, vertical: true)
                .padding(.vertical, Space.xs)
                .selectionDisabled()
        }
        ForEach(Array(results.enumerated()), id: \.element) { index, result in
            let names = index == 0 || results[index - 1].path != result.path
            resultRow(symbol: names ? (SettingsPage.parse(result.entry.page) ?? .general).symbol : nil,
                      title: Text(result.title, found: words, heavy: TextStyle.headline.font(), wordStarts: true),
                      path: names && !result.path.isEmpty ? Self.wrappingPath(result) : nil,
                      spoken: SettingsSearch.spoken(result), selected: index == search.selected) {
                navigation.open(result)
            }
        }
        // The sign that it leads to another search stays with the last word.
        resultRow(symbol: "magnifyingglass", title: Text(verbatim: SettingsSearch.inHistory(words) + "\u{00A0}›"), path: nil,
                  spoken: SettingsSearch.inHistory(words), selected: search.selected >= results.count, last: true) {
            navigation.searchHistory(words)
        }
    }

    /// A row of the results. Without a `symbol`, its place stays empty and the title keeps its column.
    private func resultRow(symbol: String?, title: Text, path: String?, spoken: String, selected: Bool,
                           last: Bool = false, open: @escaping () -> Void) -> some View {
        Button(action: open) {
            HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                Image(systemName: symbol ?? "circle")
                    .font(.icon(IconSize.regular))
                    .foregroundStyle(selected ? Brand.ink : Sheet.secondary)
                    .frame(width: IconSize.medium)
                    .opacity(symbol == nil ? 0 : 1)
                VStack(alignment: .leading, spacing: 1) {
                    title.lineLimit(2)
                    if let path {
                        Text(path)
                            .textStyle(.caption)
                            .foregroundStyle(Sheet.secondary)
                            .lineLimit(2)
                    }
                }
                .fixedSize(horizontal: false, vertical: true)
            }
            .padding(.vertical, Space.s)
            .frame(maxWidth: .infinity, alignment: .leading)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        // The snapshots' sidebar.txt: where the last row ends.
        .background { if UISnapshots.active && last { SidebarProbe(part: .lastRow) } }
        .modifier(SelectedRowInk(isSelected: selected))
        .listItemTint(.monochrome)
        .listRowBackground(SidebarSelection(isSelected: selected))
        .listRowInsets(EdgeInsets(top: 0, leading: Self.rowInset, bottom: 0, trailing: Self.rowInset))
        .selectionDisabled()
        .accessibilityLabel(spoken)
        .accessibilityAddTraits(selected ? .isSelected : [])
    }
}

/// Tells a click on the page that's shown already (WO-177), which changes no selection, so the list says nothing of it. The
/// other pages' rows keep only the list's own click.
private struct ClickOnShownPage: ViewModifier {
    let isShown: Bool
    let action: () -> Void

    func body(content: Content) -> some View {
        content
            .contentShape(Rectangle())
            .simultaneousGesture(TapGesture().onEnded { action() }, including: isShown ? .all : .subviews)
    }
}

/// Marks where the sidebar's last row and its footer are, for the snapshots' sidebar.txt (WO-103): an empty AppKit view
/// behind each, which `UISnapshots` finds in the hosting view and measures. Drawn only in a snapshot run.
struct SidebarProbe: NSViewRepresentable {
    enum Part { case lastRow, footer }
    let part: Part

    func makeNSView(context: Context) -> Marker {
        let marker = Marker()
        marker.part = part
        return marker
    }

    func updateNSView(_ marker: Marker, context: Context) {
        marker.part = part
    }

    final class Marker: NSView {
        var part = Part.lastRow
    }
}

/// The sidebar's sizes (round 9 §4.1, WO-217): its width, its foot and the dots.
enum SidebarMetrics {
    /// The least the sidebar is wide (4.0's pictures), and the most it grows to for a long name.
    static let minimumWidth: CGFloat = 208
    static let maximumWidth: CGFloat = 280
    /// What a place's row takes besides its name: the selection's inset and the row's on both sides, the symbol and its gap,
    /// and the warning dot with its gap.
    static let rowChrome: CGFloat = 2 * 10 + Sheet.searchText + Space.m + SidebarMetrics.dot + Space.s
    /// The sidebar's width (WO-113): wide enough for its longest name in every UI language, at the sidebar's font, so no
    /// name is cut at the minimum window. Between `minimumWidth` and `maximumWidth`; the page beside it gives the room
    /// (`SettingsWindowController.makeWindow`). The same in every language, so the window's minimum doesn't change with it.
    static let width: CGFloat = {
        let font = NSFont.systemFont(ofSize: NSFont.systemFontSize)
        var widest: CGFloat = 0
        for language in AppLanguage.supported {
            for place in SettingsPlace.allCases {
                let name = place.title(in: language) as NSString
                widest = max(widest, ceil(name.size(withAttributes: [.font: font]).width))
            }
        }
        return min(SidebarMetrics.maximumWidth, max(SidebarMetrics.minimumWidth, widest + SidebarMetrics.rowChrome))
    }()
    static let dot: CGFloat = 8
}

/// What the sidebar's foot says (round 9): ready, with the dictation key; recording; processing; or that something
/// still needs setting up. Its own object, which publishes only when that changes: it watches the session's state, the
/// settings and the permissions, works the chip's state out again from them on the next turn of the run loop, and keeps
/// it if it's the same. So typing in a settings field, the window activating or the permissions being polled never
/// redraws the chip, and the rest of the sidebar never watches it.
@MainActor
final class SidebarStatus: ObservableObject {
    enum Kind: Equatable {
        case ready(key: String)
        case recording
        case processing
        case needsSetup
    }

    @Published private(set) var kind: Kind
    /// The session whose state it shows; nil (the snapshots' sidebar alone) shows it at rest.
    private weak var controller: SessionController?
    private var watch: AnyCancellable?

    init(controller: SessionController?) {
        self.controller = controller
        kind = Self.kind(of: controller?.state ?? .idle)
        var sources: [AnyPublisher<Void, Never>] = [
            AppSettings.shared.objectWillChange.map { _ in () }.eraseToAnyPublisher(),
            PermissionsMonitor.shared.objectWillChange.map { _ in () }.eraseToAnyPublisher(),
        ]
        if let controller { sources.append(controller.$state.map { _ in () }.eraseToAnyPublisher()) }
        watch = Publishers.MergeMany(sources)
            // Once the change is made (the publishers above fire before it).
            .receive(on: RunLoop.main)
            .sink { [weak self] in self?.update() }
    }

    private func update() {
        let kind = Self.kind(of: controller?.state ?? .idle)
        if kind != self.kind { self.kind = kind }
    }

    private static func kind(of state: SessionController.State) -> Kind {
        switch state {
        case .recording: return .recording
        case .processing: return .processing
        case .idle:
            let issues = SetupIssue.current(settings: AppSettings.shared, permissions: PermissionsMonitor.shared)
            return issues.isEmpty ? .ready(key: AppSettings.shared.hotkey.displayName) : .needsSetup
        }
    }
}

/// The sidebar's foot: a dot and a line in the places' two columns while the app has something to say, amber and "Recording",
/// crimson and "Processing", or the warning dot and "Needs setup", which a click leads to. Ready, it keeps its place and
/// says nothing: that's no news, and the version is on Settings › General. Windows: `PlacesSidebar.ShowStatus`.
private struct SidebarFoot: View {
    @ObservedObject var status: SidebarStatus
    let navigation: SettingsNavigation
    @State private var hovering = false

    private var line: (text: String, dot: Color)? {
        switch status.kind {
        case .ready: return nil
        case .recording: return (L("录音中", "Recording"), Brand.voiceFill)
        case .processing: return (L("处理中", "Processing"), Brand.caret)
        case .needsSetup: return (MetaChip.needsSetupText, Brand.warningFill)
        }
    }

    private func open() {
        let issues = SetupIssue.current(settings: AppSettings.shared, permissions: PermissionsMonitor.shared)
        if status.kind == .needsSetup, let issue = issues.first {
            navigation.fix(issue)
        } else if navigation.page != .home {
            navigation.page = .home
        }
    }

    var body: some View {
        if let line {
            Button(action: open) {
                HStack(spacing: Sheet.searchText - Space.m - IconSize.medium) {
                    Circle()
                        .fill(line.dot)
                        .frame(width: SidebarMetrics.dot, height: SidebarMetrics.dot)
                        .frame(width: IconSize.medium)
                    Text(line.text)
                        .textStyle(.detail)
                        .foregroundStyle(Sheet.secondary)
                        .lineLimit(1)
                }
                .padding(.horizontal, Space.m)
                .frame(maxWidth: .infinity, alignment: .leading)
                .frame(height: Sheet.searchHeight)
                .background(RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
                    .fill(hovering ? Brand.selection : Color.clear))
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .onHover { hovering = $0 }
            .accessibilityLabel(line.text)
            .accessibilityHint(status.kind == .needsSetup ? L("需要处理", "Needs attention") : SettingsPage.home.title)
            .accessibilityAddTraits(.updatesFrequently)
        } else {
            Color.clear
                .frame(height: Sheet.searchHeight)
                .accessibilityHidden(true)
        }
    }
}

/// A split view, side by side, whose divider has the sidebar's own colour.
private final class UnruledSplitView: NSSplitView {
    override init(frame: NSRect) {
        super.init(frame: frame)
        // A split view made by hand stacks its panes; only the one `NSSplitViewController` makes itself is side by side.
        isVertical = true
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError("not from a nib") }

    override var dividerColor: NSColor { NSColor(Surface.sidebar) }
}

/// The toolbar of a window split into a sidebar and a page (Settings): no items of its own, only the sidebar's tracking
/// separator, so on macOS 26 the sidebar's glass panel runs the window's full height and holds the traffic lights, as
/// System Settings' and Finder's do. With an empty toolbar the panel started under a band of title bar the height of the
/// toolbar, with nothing in it but the traffic lights (round 9 judge: "the dead title band").
@MainActor
final class SidebarToolbar: NSObject, NSToolbarDelegate {
    static let shared = SidebarToolbar()

    /// A toolbar with the tracking separator, for a window whose content is an `NSSplitViewController`.
    static func make(identifier: String) -> NSToolbar {
        let toolbar = NSToolbar(identifier: identifier)
        toolbar.delegate = shared
        toolbar.allowsUserCustomization = false
        toolbar.displayMode = .iconOnly
        return toolbar
    }

    /// The tracking separator only for the legacy split view (`SettingsOpenTrace.legacy`), whose sidebar is a sidebar
    /// item it can track. Since WO-43 the sidebar is a plain split view item, which the separator has nothing to track:
    /// it drew a stray 20 pt hairline beside the traffic lights (round 9b judge, must-fix 3), so the toolbar holds nothing.
    func toolbarDefaultItemIdentifiers(_ toolbar: NSToolbar) -> [NSToolbarItem.Identifier] { Self.items }

    func toolbarAllowedItemIdentifiers(_ toolbar: NSToolbar) -> [NSToolbarItem.Identifier] { Self.items }

    /// `SettingsOpenTrace.legacy`, read here too: that type is main-actor isolated, and the delegate's methods needn't be.
    private static let items: [NSToolbarItem.Identifier] =
        ProcessInfo.processInfo.environment["OPENTYPELESS_SETTINGS_OPEN"] == "legacy" ? [.sidebarTrackingSeparator] : []

    /// The tracking separator is the system's own item: AppKit makes it, for the split view the window holds.
    func toolbar(_ toolbar: NSToolbar, itemForItemIdentifier itemIdentifier: NSToolbarItem.Identifier,
                 willBeInsertedIntoToolbar flag: Bool) -> NSToolbarItem? { nil }
}

/// The selected sidebar row's fill, drawn by the app: a rounded rectangle with the inset and height of the system's own
/// selection (10 pt in from the row's edges, the row's full height), whatever has the keyboard focus: the soft selection,
/// `Brand.selection` (token `selection.soft`).
private struct SidebarSelection: View {
    let isSelected: Bool

    /// The system selection's own inset from the row's edges, which the search field lines up with too.
    static let inset: CGFloat = 10
    /// Between two rows' fills.
    static let gap: CGFloat = Space.xs

    var body: some View {
        RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
            .fill(isSelected ? Brand.selection : Color.clear)
            .padding(.horizontal, Self.inset) // spacing-exempt: the system selection's own inset
            .padding(.vertical, Self.gap / 2)
    }
}

/// The selected row's name and symbol in ink, dark in Light mode and light in Dark mode on the soft fill, never the
/// white the system gives a row on its accent-coloured selection. Other rows keep the sidebar's own colours.
private struct SelectedRowInk: ViewModifier {
    let isSelected: Bool

    @ViewBuilder func body(content: Content) -> some View {
        if isSelected {
            content.foregroundStyle(Brand.ink)
        } else {
            content
        }
    }
}

/// What the CI flicker burst (`FlickerBurst`, WO-36) and `app.log` read about opening the settings window, and the switch
/// back to 2.14.1's way of opening it, so CI can record both. `OPENTYPELESS_SETTINGS_OPEN=legacy` (CI's
/// `*-flicker-legacy` run only): the sidebar's highlight is corrected on the next turn after every update of the list,
/// and the window comes on screen before the app is active, as in 2.14.1.
@MainActor
enum SettingsOpenTrace {
    static let legacy = ProcessInfo.processInfo.environment["OPENTYPELESS_SETTINGS_OPEN"] == "legacy"
    /// How many times something (SwiftUI, as it updates the list) put the system's highlight back on the sidebar's table.
    static var highlightResets = 0
    /// The sidebar's table, once the probe has found it.
    static weak var sidebarTable: NSTableView?
}

/// Turns off the system's selection highlight on the sidebar's table (the `NSTableView` behind the SwiftUI `List`, found
/// by walking up from a view inside one of its rows). Only the drawing goes: the table keeps its selection, so the arrow
/// keys, type-select, Full Keyboard Access and VoiceOver's "selected" work as before; and with no highlight a row is
/// never "emphasized", so the system doesn't turn its text white either.
private struct SystemSelectionHidden: NSViewRepresentable {
    /// The selected place (kept for the 2.14.1 behaviour, which re-applied the setting when it changed).
    let place: SettingsPlace

    func makeNSView(context: Context) -> Probe { Probe() }

    func updateNSView(_ probe: Probe, context: Context) { probe.update() }

    /// The sidebar flicker (the owner's reports of Dec 12–14, almost every open from the menu bar; WO-36): until 2.14.1
    /// this probe set the highlight style to `.none` on the next turn of the run loop after every update of the list.
    /// SwiftUI puts `.sourceList` back as it updates the list, so after each update one frame was drawn in the
    /// source-list style and the next in `.none`. The two don't only differ in the selection: a table allows vibrancy
    /// only in the source-list style, so every row's text and symbol, and the table's background, changed with it, and
    /// opening from the panel updates the list several times in a row (the window ordered front, the app activating, the
    /// window becoming key, the focus moving). The whole sidebar blinked.
    ///
    /// Now the probe only finds the table, once, and hands it to `SidebarHighlightGuard`, which answers any change of its
    /// highlight style or style in the same call, before anything is drawn. The probe does nothing on later updates.
    final class Probe: NSView {
        private weak var table: NSTableView?

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            update()
        }

        /// Each update of the sidebar: until the table is found, looks for it on the next turn of the run loop (when
        /// the row is in the table and SwiftUI has finished configuring it), and a few times more if it isn't there
        /// yet; after that, nothing.
        func update() {
            if SettingsOpenTrace.legacy {
                applyLegacy()
                return
            }
            guard table == nil, window != nil, !looking else { return }
            looking = true
            DispatchQueue.main.async { [weak self] in self?.locate(attempt: 0) }
        }

        /// A search for the table is under way.
        private var looking = false

        private func locate(attempt: Int) {
            guard table == nil, window != nil else {
                looking = false
                return
            }
            guard let table = enclosingTable() else {
                if attempt < 10 {
                    DispatchQueue.main.asyncAfter(deadline: .now() + 0.05) { [weak self] in
                        self?.locate(attempt: attempt + 1)
                    }
                } else {
                    looking = false
                }
                return
            }
            looking = false
            self.table = table
            SidebarHighlightGuard.watch(table)
        }

        private func enclosingTable() -> NSTableView? {
            var view = superview
            while let candidate = view, !(candidate is NSTableView) { view = candidate.superview }
            return view as? NSTableView
        }

        /// 2.14.1's probe, kept only for CI's before-and-after burst (`SettingsOpenTrace.legacy`): on the next turn of
        /// the run loop after every update, a frame after SwiftUI's own change was drawn.
        private func applyLegacy() {
            DispatchQueue.main.async { [weak self] in
                guard let table = self?.enclosingTable() else { return }
                SettingsOpenTrace.sidebarTable = table
                SidebarHighlightGuard.clearBackground(of: table)
                guard table.selectionHighlightStyle != .none else { return }
                SettingsOpenTrace.highlightResets += 1
                AppLog.info("settings", "sidebar-highlight reset")
                if table.style == .automatic { table.style = table.effectiveStyle }
                table.selectionHighlightStyle = .none
                table.needsDisplay = true
            }
        }
    }
}

/// Keeps the system's highlight off the sidebar's table (WO-36): set up once per table, it watches the table's highlight
/// style and style by key-value observing and puts them back in the same call that changed them (SwiftUI, as it updates
/// the list), before anything is drawn. Kept apart from the probe, which lives in the list's first row: should that row
/// leave the table (a long list of search results scrolled), the table stays watched.
@MainActor
private final class SidebarHighlightGuard {
    private static var guards: [SidebarHighlightGuard] = []

    private weak var table: NSTableView?
    private var observations: [NSKeyValueObservation] = []
    /// The style the table had from the sidebar list, kept when the highlight goes (an automatic style follows it).
    private let pinnedStyle: NSTableView.Style
    /// Inside a correction: the observers' own changes are not answered again.
    private var correcting = false

    /// Starts watching `table`, unless it already is.
    static func watch(_ table: NSTableView) {
        guards.removeAll { $0.table == nil }
        guard !guards.contains(where: { $0.table === table }) else { return }
        guards.append(SidebarHighlightGuard(table))
    }

    private init(_ table: NSTableView) {
        self.table = table
        SettingsOpenTrace.sidebarTable = table
        Self.clearBackground(of: table)
        // A table's style follows its highlight style while it's automatic: keep the sidebar's.
        if table.style == .automatic { table.style = table.effectiveStyle }
        pinnedStyle = table.style
        hideHighlight(of: table)
        observations = [
            table.observe(\.selectionHighlightStyle) { [weak self] table, _ in
                MainActor.assumeIsolated { self?.hideHighlight(of: table) }
            },
            table.observe(\.style) { [weak self] table, _ in
                MainActor.assumeIsolated { self?.keepStyle(of: table) }
            },
        ]
    }

    /// The highlight style back to `.none`, in the same call that changed it.
    private func hideHighlight(of table: NSTableView) {
        guard !correcting, table.selectionHighlightStyle != .none else { return }
        correcting = true
        defer { correcting = false }
        SettingsOpenTrace.highlightResets += 1
        // Each time SwiftUI put the style back (once as the window first opens is expected), now without a visible
        // change. The first few in app.log, then one in a hundred, with the count.
        let count = SettingsOpenTrace.highlightResets
        if count <= 20 || count % 100 == 0 { AppLog.info("settings", "sidebar-highlight reset (held) \(count)") }
        if table.style != pinnedStyle { table.style = pinnedStyle }
        table.selectionHighlightStyle = .none
        Self.clearBackground(of: table)
    }

    /// The sidebar's style back, should something make it automatic again (which, with no highlight, would lay the rows
    /// out full width).
    private func keepStyle(of table: NSTableView) {
        guard !correcting, table.style != pinnedStyle else { return }
        correcting = true
        defer { correcting = false }
        table.style = pinnedStyle
    }

    /// No background behind the rows from the table, its clip view or its scroll view: the sidebar's own material
    /// (Liquid Glass on macOS 26) is all that's drawn there, in every highlight style. Written only when it differs.
    static func clearBackground(of table: NSTableView) {
        if table.backgroundColor != .clear { table.backgroundColor = .clear }
        if let scroll = table.enclosingScrollView {
            if scroll.drawsBackground { scroll.drawsBackground = false }
            if scroll.contentView.drawsBackground { scroll.contentView.drawsBackground = false }
        }
    }
}

/// The sidebar's search in every search's look, ⌘K at its end.
private struct SidebarSearch: View {
    @ObservedObject var search: SettingsSearch
    @State private var focused = false

    var body: some View {
        SearchField(isEmpty: search.query.isEmpty, focused: focused, shortcut: "⌘K", clear: { search.clear() }) {
            SidebarSearchInput(search: search, focused: $focused)
        }
        .onTapGesture { search.focusRequest += 1 }
    }
}

/// What's typed in it: a plain AppKit field with no look of its own, its placeholder ("Search") its name for VoiceOver. Typing
/// searches as you go; ↓ and ↑ move through the results while the field keeps the focus (an input method's own ↓ stays its
/// own), Return opens the selected one, Esc clears the field and gives the pages back. `SettingsSearch.focusRequest` changing
/// (⌘F) gives it the focus.
struct SidebarSearchInput: NSViewRepresentable {
    @ObservedObject var search: SettingsSearch
    @Binding var focused: Bool

    final class Field: NSTextField {
        var onFocus: (() -> Void)?

        override func becomeFirstResponder() -> Bool {
            let took = super.becomeFirstResponder()
            if took {
                // The window's shared editor paints a white ground of its own while it types, over the search's fill.
                (currentEditor() as? NSTextView)?.drawsBackground = false
                onFocus?()
            }
            return took
        }
    }

    func makeCoordinator() -> Coordinator { Coordinator(search: search) }

    func makeNSView(context: Context) -> Field {
        let field = Field()
        let placeholder = L("搜索", "Search")
        field.isBordered = false
        field.isBezeled = false
        field.drawsBackground = false
        field.backgroundColor = .clear
        field.focusRingType = .none
        field.usesSingleLineMode = true
        field.cell?.isScrollable = true
        field.font = .systemFont(ofSize: NSFont.systemFontSize)
        field.placeholderAttributedString = NSAttributedString(string: placeholder, attributes: [
            .foregroundColor: NSColor(Sheet.prompt), .font: NSFont.systemFont(ofSize: NSFont.systemFontSize),
        ])
        field.setAccessibilityLabel(placeholder)
        // The label colour, as any text being typed (WO-26: the off-screen picture drew the query fainter than the
        // placeholder; the live picture of a query typed into the focused field is the check).
        field.textColor = .labelColor
        field.delegate = context.coordinator
        field.stringValue = search.query
        field.setContentHuggingPriority(.defaultLow, for: .horizontal)
        field.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
        context.coordinator.focusRequest = search.focusRequest
        return field
    }

    func updateNSView(_ field: Field, context: Context) {
        context.coordinator.focused = $focused
        field.onFocus = { [coordinator = context.coordinator] in
            DispatchQueue.main.async { coordinator.focused?.wrappedValue = true }
        }
        if field.stringValue != search.query { field.stringValue = search.query }
        if context.coordinator.focusRequest != search.focusRequest {
            context.coordinator.focusRequest = search.focusRequest
            DispatchQueue.main.async { field.window?.makeFirstResponder(field) }
        }
    }

    @MainActor
    final class Coordinator: NSObject, NSTextFieldDelegate {
        let search: SettingsSearch
        var focused: Binding<Bool>?
        var focusRequest = 0

        init(search: SettingsSearch) {
            self.search = search
        }

        func controlTextDidChange(_ notification: Notification) {
            guard let field = notification.object as? NSTextField else { return }
            if search.query != field.stringValue { search.query = field.stringValue }
        }

        func controlTextDidEndEditing(_ notification: Notification) {
            focused?.wrappedValue = false
        }

        func control(_ control: NSControl, textView: NSTextView, doCommandBy commandSelector: Selector) -> Bool {
            guard search.isSearching else { return false }
            switch commandSelector {
            case #selector(NSResponder.moveDown(_:)): search.move(by: 1)
            case #selector(NSResponder.moveUp(_:)): search.move(by: -1)
            case #selector(NSResponder.insertNewline(_:)): search.openSelected()
            case #selector(NSResponder.cancelOperation(_:)): search.clear()
            default: return false
            }
            return true
        }
    }
}

/// The page's title (the sidebar already shows its icon), with an explanation behind a "?" and controls for the whole page at its end, above the content.
/// Shared by every page. Every settings page is a quiet sheet (round 11, see `sheetPage`); Home, History and Modes
/// lay out their own content. Once a sheet is scrolled down from its top a hairline marks the toolbar's edge (WO-26), as System
/// Settings marks it; at the top there is none.
struct PageScaffold<Accessory: View, Content: View>: View {
    let page: SettingsPage
    var help: String? = nil
    var scrolls = true
    /// How wide the content gets; nil lets it fill the window, for pages that have use for the room.
    var maxWidth: CGFloat? = Theme.formWidth
    /// False for a page that opens on a headline of its own (Home).
    var showsTitle = true
    /// A sheet whose sections stand in two columns (`SheetColumns`, round 11): its column is up to `Sheet.columnMax` wide;
    /// a sheet of one column is up to `Sheet.singleColumnMax`.
    var wide = false
    @ViewBuilder var accessory: Accessory
    @ViewBuilder var content: Content

    private var header: some View {
        HStack(spacing: Space.s) {
            Text(page.title)
                .textStyle(.title)
                .lineLimit(1)
                .accessibilityAddTraits(.isHeader)
            if let help { HelpTip(text: help, topic: page.title) }
            Spacer(minLength: Space.m)
            accessory
        }
        .frame(minHeight: 34)
    }

    /// Whether the sheet is scrolled down from its top: the hairline under the toolbar shows.
    @State private var scrolled = false

    var body: some View {
        if scrolls, page.drawsCards, maxWidth != nil {
            sheetPage
        } else {
            let stack = VStack(alignment: .leading, spacing: Space.xl) {
                if showsTitle { header }
                content
            }
            .padding(.horizontal, Space.xxl)
            .padding(.top, Space.xl)
            .padding(.bottom, Space.xxl)
            .frame(maxWidth: maxWidth.map { $0 + 2 * Space.xxl } ?? .infinity, alignment: .leading)
            .frame(maxWidth: .infinity)

            if scrolls {
                ScrollViewReader { proxy in
                    ScrollView { stack }
                        .scrollIndicators(.automatic)
                        .modifier(LandingScroll(proxy: proxy))
                }
            } else {
                stack.frame(maxHeight: .infinity, alignment: .top)
            }
        }
    }

    /// A settings page as a quiet sheet (round 11, design-direction-round11.md §1): on `sheet.page`, a frame centred in
    /// the detail area, `Sheet.padding` in from its sides and at most `Sheet.columnMax` wide (`SheetPlacement`); a page
    /// of two columns (`wide`) fills it, a page of one takes its left `Sheet.singleColumnMax`; at its top the page's plain title in `pageTitle` (its "?" beside it, the page's one quiet
    /// action at its end), 8 under the toolbar and 28 above the first section; then the sections, 24 apart. The title
    /// scrolls with the page; once the page is scrolled from its top a hairline marks the toolbar's edge. Everything in it
    /// takes the sheet's look (`\.settingsCards`): its building blocks, its secondary colour, its accent, its buttons.
    private var sheetPage: some View {
        // Placed against the detail area's own width, measured outside the scroll view: a legacy scroller ("Show scroll
        // bars: Always", a mouse) narrows the scroll view's content when the page overflows, and centring in that moved
        // the column 9 pt between a page that scrolls and one that doesn't (round 11a Models M5). The scroller now only
        // takes room from the right margin.
        GeometryReader { outer in
            let place = SheetPlacement(width: outer.size.width)
            let frame = place.frame(for: page, wide: wide)
            ScrollViewReader { proxy in
                ScrollView {
                    VStack(alignment: .leading, spacing: 0) {
                        if page.isTab {
                            // The place's head over the page has the title and its tabs (`PlaceHead`).
                            Color.clear.frame(height: PlaceHead.belowHead)
                        } else {
                            sheetTitle
                                .padding(.top, Sheet.titleTop)
                                .padding(.bottom, Sheet.titleBottom)
                        }
                        VStack(alignment: .leading, spacing: Space.xl) { content }
                            .frame(maxWidth: .infinity, alignment: .leading)
                    }
                    .environment(\.settingsCards, true)
                    .environment(\.sheetSingleColumn, page.layout == .single)
                    // WO-101: a page of two peer halves fills the frame, and so does a page of one column (`.single`).
                    .frame(width: frame.width, alignment: .leading)
                    .padding(.leading, frame.leading)
                    .padding(.bottom, Space.xxxl)
                    .frame(maxWidth: .infinity, alignment: .leading)
                }
                .scrollIndicators(.automatic)
                .onScrollGeometryChange(for: Bool.self) { geometry in
                    geometry.contentOffset.y + geometry.contentInsets.top > 0.5
                } action: { _, isScrolled in
                    scrolled = isScrolled
                }
                .modifier(LandingScroll(proxy: proxy))
            }
        }
        .frame(maxWidth: .infinity)
        .overlay(alignment: .top) { TitleEdge(shown: scrolled) }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
        // The sheet's page under the toolbar too (a colour as a background fills past the safe area by itself), over
        // the window's canvas, which Home and History keep.
        .background(Sheet.page)
        // `.secondary` on the sheet is the sheet's own secondary; its accent is ink; a button that names no
        // style of its own is the sheet's filled one.
        .foregroundStyle(Sheet.primary, Sheet.secondary)
        .tint(Sheet.accent)
        .buttonStyle(SheetButtonStyle())
    }

    /// The sheet's title: 22 pt semibold, the page's "?" beside it, its one action at the end.
    private var sheetTitle: some View {
        HStack(spacing: Space.s) {
            Text(page.title)
                .textStyle(.pageTitle)
                .foregroundStyle(Sheet.primary)
                .lineLimit(1)
                .accessibilityAddTraits(.isHeader)
                // The page's one-line description, as Windows' Narrator reads it with the title (round 9's masthead line).
                .accessibilityHint(PageHue.subtitle(page))
            if let help { HelpTip(text: help, topic: page.title) }
            Spacer(minLength: Space.m)
            accessory
        }
        .frame(minHeight: Space.xxl)
    }

}

/// Scrolls a page's scroll view to what a landing on it is for (`SettingsNavigation.land(on:)`), once the page is up.
struct LandingScroll: ViewModifier {
    let proxy: ScrollViewProxy
    @Environment(\.settingsLanding) private var landing

    func body(content: Content) -> some View {
        content
            .onAppear { self.scroll(self.proxy) }
            .onChange(of: landing?.serial) { self.scroll(self.proxy) }
    }

    /// Brings the landed-on row (or section, or the view the anchor names) to the middle of the page, a moment after the
    /// page is up. `LandingProbe` centres it too, should a grouped form's rows not scroll by identity.
    private func scroll(_ proxy: ScrollViewProxy) {
        guard let landing, landing.scrolls else { return }
        let anchor = landing.anchor
        DispatchQueue.main.asyncAfter(deadline: .now() + SettingsLanding.scrollDelay) {
            let move = {
                if let id = anchor.scrollID { proxy.scrollTo(id, anchor: .center) }
                if anchor.row == nil {
                    proxy.scrollTo(SettingsLanding.sectionScrollID, anchor: .center)
                } else {
                    proxy.scrollTo(SettingsLanding.rowScrollID, anchor: .center)
                }
            }
            if Motion.reduced || UISnapshots.active { move() } else { withAnimation(Motion.standard) { move() } }
        }
    }
}

/// The settings window's size as it first opens (3.0): wide enough for the pages' two columns (`Sheet.twoColumnsFrom`
/// beside the 232 pt sidebar and the sheet's margins). Windows opens at the same size.
enum SettingsWindowSize {
    static let opening = NSSize(width: 1180, height: 760)
}

/// Where a sheet's column stands in a detail area `width` wide (round 11a): `Sheet.padding` in from the sides and at most
/// `Sheet.columnMax` wide, centred. Every sheet starts at `leading`, so a page's title is in the same place
/// on every page at every width; a page of one column ends `Sheet.singleColumnMax` after it. Windows: `PageBase`.
struct SheetPlacement {
    let leading: CGFloat
    let column: CGFloat

    init(width: CGFloat) {
        let room = max(0, min(Sheet.columnMax, width - 2 * Sheet.padding))
        // 3.0: where two columns don't fit, the one column (at most `Sheet.singleColumnMax`) is centred, so its margins
        // match on both sides instead of the frame's right part standing empty.
        column = room >= Sheet.twoColumnsFrom ? room : min(room, Sheet.singleColumnMax)
        leading = max(Sheet.padding, (width - column) / 2)
    }

    /// The page's own column in it (WO-101): a two-column page (`wide`) fills it, and so does a tab or a
    /// `.single` page (WO-217: the cards of every page end on one line, and nothing jumps from one to the next); any other
    /// sheet takes its left `Sheet.singleColumnMax`. As Windows' `PageBase`.
    func frame(for page: SettingsPage, wide: Bool) -> (leading: CGFloat, width: CGFloat) {
        if page.isTab || page.layout == .single { return (leading, column) }
        return (leading, wide ? column : min(column, Sheet.singleColumnMax))
    }
}

/// The hairline under the toolbar while a sheet is scrolled (WO-26): `Sheet.hairline`, fading in and out on
/// `Motion.quick` (at once with Reduce Motion, and in the snapshots, which capture a still page).
struct TitleEdge: View {
    let shown: Bool

    var body: some View {
        Rectangle()
            .fill(Sheet.hairline)
            .frame(height: 1)
            .opacity(shown ? 1 : 0)
            .animation(Motion.reduced || UISnapshots.active ? nil : Motion.quick, value: shown)
            .allowsHitTesting(false)
            .accessibilityHidden(true)
    }
}

extension PageScaffold where Accessory == EmptyView {
    init(page: SettingsPage, help: String? = nil, scrolls: Bool = true, maxWidth: CGFloat? = Theme.formWidth,
         showsTitle: Bool = true, wide: Bool = false, @ViewBuilder content: () -> Content) {
        self.init(page: page, help: help, scrolls: scrolls, maxWidth: maxWidth, showsTitle: showsTitle, wide: wide,
                  accessory: { EmptyView() }, content: content)
    }
}

extension SettingsPage {
    /// Whether the page is a quiet sheet of settings (`PageScaffold.sheetPage`): every page but Home and History.
    var drawsCards: Bool {
        switch self {
        case .home, .history: return false
        case .modes, .words, .you, .apps, .general, .recording, .ai: return true
        }
    }
}

/// Where an opening of the settings window came from, for its `app.log` line (`settings-open from=…`): the menu-bar
/// panel, a menu (the status item's command menu, the app menu, ⌘1…⌘6), the Dock or Finder opening the app again, a
/// link or a request from inside the app (opentypeless://, a file opened with the app, a Fix), or the launch itself.
/// The same names as on Windows.
enum SettingsOpenSource: String {
    case popover, menu, dock, link, launch
}

/// Opens / focuses the settings window.
@MainActor
final class SettingsWindowController: NSObject, NSWindowDelegate {
    private var window: NSWindow?
    let navigation = SettingsNavigation()
    private let controller: SessionController
    private var titleUpdates: AnyCancellable?

    init(controller: SessionController) {
        self.controller = controller
    }

    /// Opens the window, on `page` if one is given (with none, on the page it showed last). On a page that fixes a
    /// current setup issue (the launch, the panel's and Home's Fix), it lands on the fix: the permission's row, the
    /// provider's card. `landsOnIssue` false (⌘1…⌘6) opens the page as a sidebar click does.
    ///
    /// One step, so the sidebar draws once (WO-28: its material flickered dark and grey when it opened from the panel):
    /// only values that change are published (each write redraws the sidebar, equal or not), the app is activated and
    /// the window made key once, and nothing here gives the search field the focus (only ⌘F does).
    func show(page: SettingsPage? = nil, landsOnIssue: Bool = true, from source: SettingsOpenSource = .link) {
        // Building the window and its page is the main thread's step (see `AppLog.step`), for the hang watch.
        AppLog.during("settings.open") { showNow(page: page, landsOnIssue: landsOnIssue, from: source) }
    }

    /// Opens the window on a place, as a click in the sidebar does (⌘1…⌘6): on the tab that's shown already, or its first.
    func show(place: SettingsPlace) {
        let shown = navigation.page
        show(page: shown.place == place ? shown : place.pages.first, landsOnIssue: false, from: .menu)
    }

    private func showNow(page: SettingsPage?, landsOnIssue: Bool, from source: SettingsOpenSource) {
        // An opening, not a page switch in the window already in front: logged once.
        let opening = !(NSApp.isActive && window?.isVisible == true && window?.isKeyWindow == true)
        if opening { AppLog.info("settings", "settings-open from=\(source.rawValue)") }
        let appearing = window?.isVisible != true
        if let page, navigation.page != page { navigation.page = page }
        if !navigation.isWindowOpen { navigation.isWindowOpen = true }
        PermissionsMonitor.shared.setWatching(true, by: .settingsWindow)
        cancelRelease()
        if window == nil {
            let window = Self.makeWindow(navigation: navigation, controller: controller)
            window.delegate = self
            window.center()
            self.window = window
            // The title names the page (HIG: Settings), for the Window menu, ⌘`, Mission Control and VoiceOver; the
            // title bar itself stays empty. Again after a language change.
            titleUpdates = navigation.$page.map { _ in () }
                .merge(with: NotificationCenter.default.publisher(for: UserDefaults.didChangeNotification).map { _ in () })
                .receive(on: RunLoop.main)
                .sink { [weak self] in self?.updateTitle() }
        }
        if let page, landsOnIssue, let anchor = Self.issueAnchor(on: page) { navigation.land(on: anchor) }
        updateTitle()
        if SettingsOpenTrace.legacy {
            // 2.14.1, for CI's before-and-after burst only: the window comes on screen while the app may not be active yet.
            if !NSApp.isActive { NSApp.activate(ignoringOtherApps: true) }
            guard let window = window else { return }
            if !(window.isVisible && window.isKeyWindow) { window.makeKeyAndOrderFront(nil) }
            if appearing { keepSearchFieldUnfocused(in: window) }
            return
        }
        if NSApp.isActive {
            endActivationWait()
            bringToFront()
        } else {
            frontOnceActive()
        }
    }

    /// The panel's Settings, History and Fix (WO-28): the panel goes at once, without its fade, and the window opens on
    /// the next turn of the run loop, once the panel's window has given up the key status. The app delegate and CI's
    /// flicker burst (`FlickerBurst`) both open it through here, so CI records the path a click takes.
    /// With `anchor` (WO-104: Ask's "Set a key", a Fix), it lands there instead of on the page's first setup issue.
    func showFromPopover(_ page: SettingsPage?, landingOn anchor: SettingsAnchor? = nil, closing popover: StatusPopover) {
        popover.closeAtOnce()
        DispatchQueue.main.async { [weak self] in
            guard let self else { return }
            self.show(page: page, landsOnIssue: anchor == nil, from: .popover)
            if let anchor { self.navigation.land(on: anchor) }
        }
    }

    /// The settings window, once made (CI's flicker burst watches it).
    var currentWindow: NSWindow? { window }

    /// How long a window waits for the app to become active before it comes on screen anyway (WO-36).
    static let activationWait: TimeInterval = 0.25

    private var activationObserver: NSObjectProtocol?
    private var activationFallback: DispatchWorkItem?
    private var activationAsked: TimeInterval = 0

    /// The app isn't active yet (an open from the menu-bar panel, a link, the Dock): it asks to be, and the window comes
    /// on screen once it is (WO-36). Since macOS 14 activation is cooperative and arrives a moment later, so a window
    /// ordered front at once was drawn as a window in the background (grey traffic lights, the sidebar's inactive
    /// material) and redrawn as the key window when the activation came, and the focus moved in it only then. Now its
    /// first frame is already the key window's. Should the activation not come, the window comes on screen after
    /// `activationWait` as before.
    private func frontOnceActive() {
        endActivationWait()
        activationAsked = ProcessInfo.processInfo.systemUptime
        activationObserver = NotificationCenter.default.addObserver(forName: NSApplication.didBecomeActiveNotification,
                                                                    object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.activationArrived(timedOut: false) }
        }
        let fallback = DispatchWorkItem { [weak self] in self?.activationArrived(timedOut: true) }
        activationFallback = fallback
        DispatchQueue.main.asyncAfter(deadline: .now() + Self.activationWait, execute: fallback)
        NSApp.activate(ignoringOtherApps: true)
        if NSApp.isActive { activationArrived(timedOut: false) }
    }

    /// The activation came (or the wait ran out): the window comes on screen, once.
    private func activationArrived(timedOut: Bool) {
        guard activationObserver != nil || activationFallback != nil else { return }
        endActivationWait()
        let waited = Int(((ProcessInfo.processInfo.systemUptime - activationAsked) * 1000).rounded())
        AppLog.info("settings", "settings-front \(timedOut ? "without activation" : "active") after \(waited) ms")
        bringToFront()
    }

    private func endActivationWait() {
        if let activationObserver { NotificationCenter.default.removeObserver(activationObserver) }
        activationObserver = nil
        activationFallback?.cancel()
        activationFallback = nil
    }

    /// Key and in front, once: the search field not given the focus by the window on its own (only ⌘F gives it).
    private func bringToFront() {
        guard let window else { return }
        let appearing = !window.isVisible
        if !(window.isVisible && window.isKeyWindow) { window.makeKeyAndOrderFront(nil) }
        if appearing { keepSearchFieldUnfocused(in: window) }
    }

    /// A window coming on screen may give the first control that takes typing the focus on its own: here the sidebar's
    /// search field, which the sidebar's list can then take back, two changes of focus that each redraw the sidebar as
    /// it opens. Taken back in the same turn, before anything is drawn; ⌘F (`focusSettingsSearch`) still gives it the focus.
    private func keepSearchFieldUnfocused(in window: NSWindow) {
        guard let editor = window.firstResponder as? NSTextView, editor.delegate is SidebarSearchInput.Field else { return }
        window.makeFirstResponder(nil)
    }

    /// The first current setup issue's fix on `page`, if any.
    static func issueAnchor(on page: SettingsPage) -> SettingsAnchor? {
        SetupIssue.current(settings: AppSettings.shared, permissions: PermissionsMonitor.shared)
            .lazy.filter { $0.page == page }.compactMap(\.anchor).first
    }

    /// The page's name, a tab's after its place's: "Settings · AI providers".
    private static func windowTitle(_ page: SettingsPage) -> String {
        page.title == page.place.title ? page.title : page.place.title + " · " + page.title
    }

    private func updateTitle() {
        let title = Self.windowTitle(navigation.page)
        if window?.title != title { window?.title = title }
    }

    /// ⌘F (the Edit menu's Find…, sent to the key window's delegate): the sidebar's search field takes the focus; on
    /// History, History's own search box does.
    @objc func focusSettingsSearch(_ sender: Any?) {
        if navigation.page == .history && !navigation.search.isSearching {
            NotificationCenter.default.post(name: .historySearchFocus, object: nil)
        } else {
            navigation.search.focusRequest += 1
        }
    }

    /// ⌘K (the Edit menu's Find a Setting…): the sidebar's search field takes the focus, on every page.
    @objc func searchSettings(_ sender: Any?) {
        navigation.search.focusRequest += 1
    }

    /// The window stays around for a moment, but its page goes (see `SettingsNavigation.isWindowOpen`), and the search
    /// and any landing with it. Once it has stayed closed for `releaseDelay` the window itself goes too (`releaseWindow`).
    func windowWillClose(_ notification: Notification) {
        navigation.isWindowOpen = false
        navigation.reset()
        PermissionsMonitor.shared.setWatching(false, by: .settingsWindow)
        scheduleRelease()
    }

    /// How long a closed window is kept, so that opening it again right away is as quick as before.
    static let releaseDelay: TimeInterval = 20

    private var pendingRelease: DispatchWorkItem?

    private func scheduleRelease() {
        cancelRelease()
        // The pictures' runs keep their windows; `--measure-ui` releases its own to measure what that gives back.
        if UISnapshots.active { return }
        let release = DispatchWorkItem { [weak self] in self?.releaseWindow() }
        pendingRelease = release
        DispatchQueue.main.asyncAfter(deadline: .now() + Self.releaseDelay, execute: release)
    }

    private func cancelRelease() {
        pendingRelease?.cancel()
        pendingRelease = nil
    }

    /// A closed window and everything in it go (its sidebar, its page's view graph, the layers they drew into), and malloc
    /// gives the memory back: a menu-bar app that only dictates doesn't carry the whole settings window around (the
    /// owner saw 150 MB with the window closed). The next opening builds it again. The navigation stays, so it opens on
    /// the page it showed last.
    func releaseWindow() {
        cancelRelease()
        guard let window, !window.isVisible else { return }
        let before = MemoryUse.megabytes
        titleUpdates = nil
        window.delegate = nil
        window.toolbar = nil
        window.contentViewController = nil
        self.window = nil
        // The views let go of what they held on the next turn of the run loop (autoreleased), then malloc gives it back.
        DispatchQueue.main.async {
            MemoryUse.giveBack()
            if let before, let after = MemoryUse.megabytes {
                AppLog.info("memory", "settings window released: memory \(before) → \(after) MB")
            }
        }
    }

    /// An AppKit split view: the sidebar beside the page on its own opaque surface (WO-43), not AppKit's floating Liquid
    /// Glass sidebar panel.
    static func makeWindow(navigation: SettingsNavigation, controller: SessionController) -> NSWindow {
        let split = NSSplitViewController()
        // Before its view loads: two greys meet there, with no line between (docs/DESIGN-LANGUAGE.md).
        split.splitView = UnruledSplitView()
        let status = SidebarStatus(controller: controller)
        let sidebarHost = NSHostingController(rootView: SettingsSidebar(navigation: navigation, settings: AppSettings.shared,
                                                                        status: status))
        let detailHost = NSHostingController(rootView: SettingsDetailView(navigation: navigation, controller: controller))
        // The split view and the window set the sizes (fixed sidebar, minimum page width, minimum window size). Left to
        // size themselves, the hosting views measured their whole page again for its smallest and largest size after
        // every change, a settings form twice more per click.
        sidebarHost.sizingOptions = []
        detailHost.sizingOptions = []
        // WO-43: a plain split item, so AppKit draws no Liquid Glass panel for it; the sidebar paints its own opaque
        // `Surface.sidebar`. The glass's material followed the window's key state and the content under it, and so
        // changed several times as the window opened from the menu-bar panel (the owner's flicker, which CI's runners,
        // with no glass, never showed). The legacy open (CI's before-and-after burst) keeps the glass panel.
        let sidebar = SettingsOpenTrace.legacy ? NSSplitViewItem(sidebarWithViewController: sidebarHost)
                                               : NSSplitViewItem(viewController: sidebarHost)
        split.splitView.dividerStyle = .thin
        sidebar.minimumThickness = SidebarMetrics.width
        sidebar.maximumThickness = SidebarMetrics.width
        sidebar.canCollapse = false
        // The panel reaches the window's top, holding the traffic lights (with the toolbar's tracking separator).
        sidebar.allowsFullHeightLayout = true
        let detail = NSSplitViewItem(viewController: detailHost)
        // What the minimum window leaves beside the sidebar (860 less its width, WO-113): the page gives the room.
        detail.minimumThickness = 860 - SidebarMetrics.width
        split.addSplitViewItem(sidebar)
        split.addSplitViewItem(detail)

        // 3.0: 1180 × 760 at first, wide enough that the settings pages open in their two columns (the owner's ask),
        // less on a screen that can't hold it; at least 860 × 540. The UI snapshots also draw 960 × 660 (one column),
        // 860 × 540 and 1600 × 1000 (UISnapshots).
        // The UI snapshots' real windows (`--live`) open at their default size, which the checks measure.
        let visible = NSScreen.main?.visibleFrame.size ?? NSSize(width: 1440, height: 900)
        let opening = UISnapshots.active ? UISnapshots.settingsDefault : NSSize(width: max(860, min(SettingsWindowSize.opening.width, visible.width - 48)),
                             height: max(540, min(SettingsWindowSize.opening.height, visible.height - 48)))
        let window = NSWindow(
            contentRect: NSRect(origin: .zero, size: opening),
            styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
            backing: .buffered,
            defer: false
        )
        window.titlebarAppearsTransparent = true
        window.titleVisibility = .hidden
        window.title = windowTitle(navigation.page)
        window.toolbar = SidebarToolbar.make(identifier: "settings")
        window.toolbarStyle = .unifiedCompact
        window.contentViewController = split
        window.setContentSize(opening)
        window.contentMinSize = NSSize(width: 860, height: 540)
        window.isReleasedWhenClosed = false
        return window
    }
}
