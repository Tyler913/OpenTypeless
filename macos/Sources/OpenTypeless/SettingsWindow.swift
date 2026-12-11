import AppKit
import Combine
import SwiftUI
import TypelessCore

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextStyle)

enum SettingsPage: String, CaseIterable, Identifiable {
    case home, general, shortcut, providers, models, style, apps, history

    var id: String { rawValue }

    var title: String {
        switch self {
        case .home: return L("主页", "Home")
        case .general: return L("通用", "General")
        case .shortcut: return L("快捷键", "Shortcut")
        case .providers: return L("服务商", "Providers")
        case .models: return L("模型", "Models")
        case .style: return L("词汇与风格", "Vocabulary & Style")
        case .apps: return L("应用", "Apps")
        case .history: return L("历史记录", "History")
        }
    }

    var symbol: String {
        switch self {
        case .home: return "house"
        case .general: return "gearshape"
        case .shortcut: return "keyboard"
        case .providers: return "key"
        case .models: return "cpu"
        case .style: return "textformat"
        case .apps: return "square.grid.2x2"
        case .history: return "clock"
        }
    }

    /// The sidebar, top to bottom: what you come back to look at, then how dictation behaves, then the services behind it.
    static let groups: [[SettingsPage]] = [[.home, .history], [.general, .shortcut, .style, .apps], [.providers, .models]]
}

/// Where a search result, a Fix or the launch lands on a page: a section, and a row in it, by the titles the page shows
/// (in the UI language, as `L(…)` gives them, so the index's pairs and the pages' agree). `scrollID` is for what isn't a
/// titled section or row: a view the page lists by an identity of its own, as Providers lists its cards by `ProviderID`.
struct SettingsAnchor: Equatable {
    let page: SettingsPage
    let section: String
    var row: String? = nil
    var scrollID: AnyHashable? = nil
}

/// A landing under way: its anchor, whether the highlight shows, and a number telling it from the landing before.
struct SettingsLanding: Equatable {
    let anchor: SettingsAnchor
    var lit: Bool
    let serial: Int

    /// The identities a landed-on section title or row takes (`LandingTarget`), which `PageScaffold` scrolls to.
    static let sectionScrollID = "settings.landing.section"
    static let rowScrollID = "settings.landing.row"
    /// How long after the page appears it scrolls: the page's rows are laid out by then.
    static let scrollDelay: TimeInterval = 0.15
}

@MainActor
final class SettingsNavigation: ObservableObject {
    /// The page shown. A page other than the landing's ends the landing: a click in the sidebar never lands.
    @Published var page: SettingsPage = .home {
        didSet { if landing?.anchor.page != page { landing = nil } }
    }
    /// False while the settings window is closed. The window is kept when closed, and SwiftUI never tells the views in
    /// it that they've gone, so the page is taken out instead: its onDisappear then stops the shortcut recorder, the
    /// microphone test and its timers, as hiding the Windows settings window does.
    @Published var isWindowOpen = true
    /// The landing on the page shown, if any (`land(on:)`).
    @Published private(set) var landing: SettingsLanding?
    /// The sidebar's search: its own object, so typing in it redraws the sidebar and not the page.
    let search = SettingsSearch()

    private var landings = 0
    private var fade: DispatchWorkItem?

    init() {
        search.navigation = self
    }

    /// Opens the anchor's page, scrolls its row (or section) to the middle and highlights it: the soft selection for
    /// `Motion.feedback`, then fading over `Motion.standard` (gone at once with Reduce Motion). Held in the snapshots.
    func land(on anchor: SettingsAnchor) {
        landings += 1
        fade?.cancel()
        landing = SettingsLanding(anchor: anchor, lit: true, serial: landings)
        page = anchor.page
        SettingsSearch.announce(anchor.row.map { "\(anchor.section), \($0)" } ?? anchor.section)
        guard !UISnapshots.active else { return }
        let serial = landings
        let work = DispatchWorkItem { [weak self] in
            guard let self, self.landing?.serial == serial else { return }
            withAnimation(Motion.reduced ? nil : Motion.standard) { self.landing?.lit = false }
        }
        fade = work
        // From when the page has scrolled to it.
        DispatchQueue.main.asyncAfter(deadline: .now() + SettingsLanding.scrollDelay + Motion.feedback, execute: work)
    }

    /// Opens a search result: its page, landing on its section or row. The search is cleared.
    func open(_ result: SettingsIndex.Result) {
        guard let page = SettingsPage(rawValue: result.entry.page) else { return }
        search.clear()
        if let section = result.sectionTitle {
            land(on: SettingsAnchor(page: page, section: section, row: result.rowTitle))
        } else {
            self.page = page
        }
    }

    /// Ends a landing and the search: the window closed.
    func reset() {
        fade?.cancel()
        landing = nil
        search.clear()
    }
}

/// The sidebar's search field and its results (WO-22): the query, the result the arrow keys have selected, and a count
/// that asks the field for the keyboard focus (⌘F).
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

    var isSearching: Bool { !query.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }

    /// The settings matching the query, in the UI language, best first.
    var results: [SettingsIndex.Result] {
        SettingsIndex.search(query, language: AppLanguage.resolved, platform: .macOS)
    }

    func clear() { query = "" }

    /// ↓ and ↑ in the field: the selection moves through the results, the field keeps the focus. VoiceOver, which stays
    /// on the field, is told the result now selected, its title and where it is ("Test microphone, General ›
    /// Microphone"), as Narrator reads a suggestion of the Windows search box.
    func move(by step: Int) {
        let results = results
        guard !results.isEmpty else { return }
        selected = min(max(selected + step, 0), results.count - 1)
        Self.announce(Self.spoken(results[selected]))
    }

    /// What a result is called for VoiceOver: its title, then where it is, if anywhere. The same as the Windows
    /// suggestion's accessible name.
    static func spoken(_ result: SettingsIndex.Result) -> String {
        result.path.isEmpty ? result.title : "\(result.title), \(result.path)"
    }

    /// Return in the field: opens the selected result.
    func openSelected() {
        let results = results
        guard results.indices.contains(selected) else { return }
        navigation?.open(results[selected])
    }

    /// What the results say when there are none.
    static func noMatch(_ query: String) -> String {
        L("没有符合「\(query)」的设置", "No settings match “\(query)”")
    }

    /// "{n} settings found", or that none match, once after each change of the results.
    private func announceResults() {
        guard isSearching else { return }
        let count = results.count
        Self.announce(count == 0 ? Self.noMatch(query.trimmingCharacters(in: .whitespacesAndNewlines))
                      : count == 1 ? L("找到 1 个设置", "1 setting found") : L("找到 \(count) 个设置", "\(count) settings found"))
    }

    /// Says `text` once with VoiceOver, as the capsule's announcements.
    static func announce(_ text: String) {
        guard !UISnapshots.active else { return }
        NSAccessibility.post(element: NSApplication.shared, notification: .announcementRequested,
                             userInfo: [.announcement: text, .priority: NSAccessibilityPriorityLevel.high.rawValue])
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
            // The landing, to the page it's on: its sections and rows highlight themselves, its scaffold scrolls.
            .environment(\.settingsLanding, navigation.landing?.anchor.page == navigation.page ? navigation.landing : nil)
            // Rebuild everything when the UI language changes so every L(…) string refreshes.
            .id(appLanguage)
    }

    private var settings: AppSettings { AppSettings.shared }

    @ViewBuilder private var content: some View {
        if !navigation.isWindowOpen {
            Color.clear
        } else {
            // A quick crossfade from one page to the next (WO-20): opacity only, no slide (Windows' entrance is its own
            // motion there). None with Reduce Motion.
            ZStack {
                page
                    .id(navigation.page)
                    .transition(.opacity)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .animation(Motion.reduced ? nil : Motion.quick, value: navigation.page)
        }
    }

    @ViewBuilder private var page: some View {
        switch navigation.page {
        case .home: HomePage(settings: settings, navigation: navigation, controller: controller)
        case .general: GeneralPage(settings: settings)
        case .shortcut: ShortcutPage(settings: settings)
        case .providers: ProvidersPage(settings: settings)
        case .models: ModelsPage(settings: settings, navigation: navigation, controller: controller)
        case .style: StylePage(settings: settings)
        case .apps: AppsPage(settings: settings)
        case .history: HistoryPage(history: HistoryStore.shared, settings: settings, controller: controller, files: controller.files)
        }
    }
}

/// Native sidebar list — on macOS 26+ this is drawn as a floating Liquid Glass panel. The selection is the List's own
/// (`List(selection:)` bound to `navigation.page`), so the arrow keys, type-select, Full Keyboard Access and VoiceOver's
/// "selected" come from the system's table as before; only its drawing is the app's. The system draws a focused sidebar's
/// selection in the accent, ink: a near-black slab in Light mode, which turned light grey whenever another view had the
/// focus. Here the selected row is a soft tint, the same in every focus state (`SidebarSelection`).
struct SettingsSidebar: View {
    @ObservedObject var navigation: SettingsNavigation
    @ObservedObject var settings: AppSettings
    @ObservedObject var permissions = PermissionsMonitor.shared
    /// The search field under the app's name (WO-22): while it holds text, its results take the pages' place.
    @ObservedObject var search: SettingsSearch

    init(navigation: SettingsNavigation, settings: AppSettings) {
        _navigation = ObservedObject(wrappedValue: navigation)
        _settings = ObservedObject(wrappedValue: settings)
        _search = ObservedObject(wrappedValue: navigation.search)
    }

    /// The pages that fix what still stands in the way of a dictation: the list Home and the menu-bar panel show.
    private var attentionPages: Set<SettingsPage> {
        Set(SetupIssue.current(settings: settings, permissions: permissions).map(\.page))
    }

    var body: some View {
        let attention = attentionPages
        let current = navigation.page
        let searching = search.isSearching
        List(selection: Binding<SettingsPage?>(
            get: { navigation.page },
            set: { if let page = $0 { navigation.page = page } }
        )) {
            // In groups a gap apart, without headings: eight pages don't need naming twice.
            ForEach(SettingsPage.groups, id: \.self) { group in
                let first = group == SettingsPage.groups.first
                if first || !searching {
                Section {
                    // The name heads the first group, so it sits inside the sidebar's own panel (macOS 26 floats the
                    // sidebar; a safe-area inset sat outside it, on the window, with the panel's edge as a seam under it).
                    // The search field under it, as in System Settings, stays put while its results replace the pages.
                    if first {
                        header(current: current)
                        searchField
                        if searching { results }
                    }
                    if !searching {
                    ForEach(group) { page in
                        // Plain symbols in the sidebar's own tint, as in Mail or Finder: no colour per page. A page
                        // that fixes a setup issue has a warning dot at its end. The selected page: its name in the
                        // headline weight, name and symbol in ink, on the soft fill.
                        HStack(spacing: Space.s) {
                            Label {
                                Text(page.title).fontWeight(page == current ? TextStyle.headline.weight : nil)
                            } icon: {
                                Image(systemName: page.symbol)
                            }
                            Spacer(minLength: 0)
                            if attention.contains(page) {
                                Circle()
                                    .fill(Brand.warning)
                                    .frame(width: 7, height: 7)
                                    .accessibilityLabel(L("需要处理", "Needs attention"))
                            }
                        }
                        .modifier(SelectedRowInk(isSelected: page == current))
                        .listItemTint(.monochrome)
                        .listRowBackground(SidebarSelection(isSelected: page == current))
                        .tag(page)
                    }
                    }
                }
                }
            }
        }
        .listStyle(.sidebar)
        .id(settings.appLanguage)
    }

    /// A native search field, the sidebar's width less its margins: no row insets, as the header has none.
    private var searchField: some View {
        SidebarSearchField(search: search)
            .padding(.bottom, Space.s)
            .listRowInsets(EdgeInsets())
            .selectionDisabled()
    }

    /// The results: each with its page's symbol, the row's title and "Page › Section" under it; the one ↓ and ↑ have
    /// selected on the soft fill. A click or Return opens it.
    @ViewBuilder private var results: some View {
        let results = search.results
        if results.isEmpty {
            Text(SettingsSearch.noMatch(search.query.trimmingCharacters(in: .whitespacesAndNewlines)))
                .textStyle(.caption)
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
                .padding(.vertical, Space.xs)
                .selectionDisabled()
        } else {
            ForEach(Array(results.enumerated()), id: \.element) { index, result in
                let selected = index == search.selected
                Button { navigation.open(result) } label: {
                    Label {
                        VStack(alignment: .leading, spacing: 1) {
                            Text(result.title)
                                .fontWeight(selected ? TextStyle.headline.weight : nil)
                                .lineLimit(2)
                            if !result.path.isEmpty {
                                Text(result.path)
                                    .textStyle(.caption)
                                    .foregroundStyle(.secondary)
                                    .lineLimit(2)
                            }
                        }
                        .fixedSize(horizontal: false, vertical: true)
                    } icon: {
                        Image(systemName: SettingsPage(rawValue: result.entry.page)?.symbol ?? SettingsPage.general.symbol)
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .modifier(SelectedRowInk(isSelected: selected))
                .listItemTint(.monochrome)
                .listRowBackground(SidebarSelection(isSelected: selected))
                .selectionDisabled()
                .accessibilityAddTraits(selected ? .isSelected : [])
            }
        }
    }

    /// The app's name above the pages: a row without a tag, so it is never selected or highlighted. Its own padding,
    /// as when it sat above the list, in place of the row's insets, so the pages below keep their place.
    private func header(current: SettingsPage) -> some View {
        HStack(spacing: 10) {
            AppTile(size: 28)
            Text("OpenTypeless").textStyle(.headline)
            Spacer()
        }
        // The sidebar keeps its own row margin even with zero insets (the tile sat 10 pt right of the row icons at
        // Space.l, WO-09 review K3), so 6 pt more lines the tile's left edge up with the icons'.
        .padding(.leading, 6)
        .padding(.trailing, Space.l)
        .padding(.top, Space.s)
        .padding(.bottom, Space.m)
        // From inside the list's first row, the table the rows are in is found and its own highlight turned off.
        .background(SystemSelectionHidden(page: current).accessibilityHidden(true))
        .listRowInsets(EdgeInsets())
        .selectionDisabled()
        .accessibilityElement(children: .combine)
        .accessibilityAddTraits(.isHeader)
    }
}

/// The selected sidebar row's fill, drawn by the app: a rounded rectangle with the inset and height of the system's own
/// selection (10 pt in from the row's edges, the row's full height), whatever has the keyboard focus: the soft selection,
/// `Brand.selection` (token `selection.soft`).
private struct SidebarSelection: View {
    let isSelected: Bool

    var body: some View {
        RoundedRectangle(cornerRadius: 8, style: .continuous)
            .fill(isSelected ? Brand.selection : Color.clear)
            .padding(.horizontal, 10)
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

/// Turns off the system's selection highlight on the sidebar's table (the `NSTableView` behind the SwiftUI `List`, found
/// by walking up from a view inside one of its rows). Only the drawing goes: the table keeps its selection, so the arrow
/// keys, type-select, Full Keyboard Access and VoiceOver's "selected" work as before; and with no highlight a row is
/// never "emphasized", so the system doesn't turn its text white either.
private struct SystemSelectionHidden: NSViewRepresentable {
    /// The selected page: a new one re-applies the setting after SwiftUI's own update of the table.
    let page: SettingsPage

    func makeNSView(context: Context) -> Probe { Probe() }

    func updateNSView(_ probe: Probe, context: Context) { probe.apply() }

    final class Probe: NSView {
        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            apply()
        }

        /// On the next turn of the run loop: by then the row is in the table, and SwiftUI has finished configuring it.
        func apply() {
            DispatchQueue.main.async { [weak self] in
                var view = self?.superview
                while let candidate = view, !(candidate is NSTableView) { view = candidate.superview }
                guard let table = view as? NSTableView, table.selectionHighlightStyle != .none else { return }
                // A table's style follows its highlight style while it's automatic: keep the sidebar's.
                if table.style == .automatic { table.style = table.effectiveStyle }
                table.selectionHighlightStyle = .none
                table.needsDisplay = true
            }
        }
    }
}

/// The sidebar's search field: an `NSSearchField`, its placeholder ("Search") its name for VoiceOver. Typing searches as
/// you go; ↓ and ↑ move through the results while the field keeps the focus, Return opens the selected one, Esc clears
/// the field and gives the pages back. `SettingsSearch.focusRequest` changing (⌘F) gives it the focus.
private struct SidebarSearchField: NSViewRepresentable {
    @ObservedObject var search: SettingsSearch

    func makeCoordinator() -> Coordinator { Coordinator(search: search) }

    func makeNSView(context: Context) -> NSSearchField {
        let field = NSSearchField()
        let placeholder = L("搜索", "Search")
        field.placeholderString = placeholder
        field.setAccessibilityLabel(placeholder)
        field.controlSize = .regular
        field.sendsSearchStringImmediately = true
        field.delegate = context.coordinator
        // The clear button sends the action without a text change.
        field.target = context.coordinator
        field.action = #selector(Coordinator.searched(_:))
        field.stringValue = search.query
        context.coordinator.focusRequest = search.focusRequest
        return field
    }

    func updateNSView(_ field: NSSearchField, context: Context) {
        if field.stringValue != search.query { field.stringValue = search.query }
        if context.coordinator.focusRequest != search.focusRequest {
            context.coordinator.focusRequest = search.focusRequest
            DispatchQueue.main.async { field.window?.makeFirstResponder(field) }
        }
    }

    @MainActor
    final class Coordinator: NSObject, NSSearchFieldDelegate {
        let search: SettingsSearch
        var focusRequest = 0

        init(search: SettingsSearch) {
            self.search = search
        }

        @objc func searched(_ sender: NSSearchField) {
            if search.query != sender.stringValue { search.query = sender.stringValue }
        }

        func controlTextDidChange(_ notification: Notification) {
            guard let field = notification.object as? NSSearchField else { return }
            searched(field)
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
/// Shared by every page. A page of settings is a grouped `Form`, drawn by the system as in System Settings; Home and
/// History lay out their own content.
struct PageScaffold<Accessory: View, Content: View>: View {
    let page: SettingsPage
    var help: String? = nil
    var scrolls = true
    /// How wide the content gets; nil lets it fill the window, for pages that have use for the room.
    var maxWidth: CGFloat? = Theme.formWidth
    /// False for a page that opens on a headline of its own (Home).
    var showsTitle = true
    /// Whether a scrolling page of limited width is a grouped form, drawn by the system; false lays the content out as given.
    var form = true
    @ViewBuilder var accessory: Accessory
    @ViewBuilder var content: Content

    private var header: some View {
        HStack(spacing: 6) {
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

    /// A landing on this page (`SettingsNavigation.land(on:)`): scrolled to once the page is up.
    @Environment(\.settingsLanding) private var landing

    var body: some View {
        if scrolls, form, let maxWidth {
            VStack(spacing: 0) {
                header
                    .padding(.horizontal, Space.xxl)
                    .padding(.top, Space.xl)
                    .frame(maxWidth: maxWidth + 2 * Space.xxl)
                ScrollViewReader { proxy in
                    Form { content }
                        .formStyle(.grouped)
                        // The window's own background behind the sections, as under the title.
                        .scrollContentBackground(.hidden)
                        .environment(\.inSettingsForm, true)
                        .frame(maxWidth: maxWidth + 40)
                        .onAppear { scroll(proxy) }
                        .onChange(of: landing?.serial) { scroll(proxy) }
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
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
                        .onAppear { scroll(proxy) }
                        .onChange(of: landing?.serial) { scroll(proxy) }
                }
            } else {
                stack.frame(maxHeight: .infinity, alignment: .top)
            }
        }
    }

    /// Brings the landed-on row (or section, or the view the anchor names) to the middle of the page, a moment after the
    /// page is up. `LandingProbe` centres it too, should a grouped form's rows not scroll by identity.
    private func scroll(_ proxy: ScrollViewProxy) {
        guard let anchor = landing?.anchor else { return }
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

extension PageScaffold where Accessory == EmptyView {
    init(page: SettingsPage, help: String? = nil, scrolls: Bool = true, maxWidth: CGFloat? = Theme.formWidth,
         showsTitle: Bool = true, form: Bool = true, @ViewBuilder content: () -> Content) {
        self.init(page: page, help: help, scrolls: scrolls, maxWidth: maxWidth, showsTitle: showsTitle, form: form,
                  accessory: { EmptyView() }, content: content)
    }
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
    /// provider's card. `landsOnIssue` false (⌘1…⌘8) opens the page as a sidebar click does.
    func show(page: SettingsPage? = nil, landsOnIssue: Bool = true) {
        if let page { navigation.page = page }
        navigation.isWindowOpen = true
        PermissionsMonitor.shared.setWatching(true, by: .settingsWindow)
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
        NSApp.activate(ignoringOtherApps: true)
        window?.makeKeyAndOrderFront(nil)
    }

    /// The first current setup issue's fix on `page`, if any.
    static func issueAnchor(on page: SettingsPage) -> SettingsAnchor? {
        SetupIssue.current(settings: AppSettings.shared, permissions: PermissionsMonitor.shared)
            .lazy.filter { $0.page == page }.compactMap(\.anchor).first
    }

    private func updateTitle() {
        let title = navigation.page.title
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

    /// The window stays around for next time, but its page goes (see `SettingsNavigation.isWindowOpen`), and the search
    /// and any landing with it.
    func windowWillClose(_ notification: Notification) {
        navigation.isWindowOpen = false
        navigation.reset()
        PermissionsMonitor.shared.setWatching(false, by: .settingsWindow)
    }

    /// An AppKit split view with a sidebar item: on macOS 26+ AppKit draws that sidebar as a floating
    /// Liquid Glass panel, with the page content extending underneath it.
    static func makeWindow(navigation: SettingsNavigation, controller: SessionController) -> NSWindow {
        let split = NSSplitViewController()
        let sidebarHost = NSHostingController(rootView: SettingsSidebar(navigation: navigation, settings: AppSettings.shared))
        let detailHost = NSHostingController(rootView: SettingsDetailView(navigation: navigation, controller: controller))
        // The split view and the window set the sizes (fixed sidebar, minimum page width, minimum window size). Left to
        // size themselves, the hosting views measured their whole page again for its smallest and largest size after
        // every change, a settings form twice more per click.
        sidebarHost.sizingOptions = []
        detailHost.sizingOptions = []
        let sidebar = NSSplitViewItem(sidebarWithViewController: sidebarHost)
        sidebar.minimumThickness = 220
        sidebar.maximumThickness = 220
        sidebar.canCollapse = false
        let detail = NSSplitViewItem(viewController: detailHost)
        detail.minimumThickness = 640
        split.addSplitViewItem(sidebar)
        split.addSplitViewItem(detail)

        let window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 960, height: 660),
            styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
            backing: .buffered,
            defer: false
        )
        window.titlebarAppearsTransparent = true
        window.titleVisibility = .hidden
        window.title = navigation.page.title
        window.toolbar = NSToolbar(identifier: "settings")
        window.toolbarStyle = .unifiedCompact
        window.contentViewController = split
        window.setContentSize(NSSize(width: 960, height: 660))
        window.contentMinSize = NSSize(width: 860, height: 540)
        window.isReleasedWhenClosed = false
        return window
    }
}
