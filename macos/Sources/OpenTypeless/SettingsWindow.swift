import AppKit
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

@MainActor
final class SettingsNavigation: ObservableObject {
    @Published var page: SettingsPage = .home
    /// False while the settings window is closed. The window is kept when closed, and SwiftUI never tells the views in
    /// it that they've gone, so the page is taken out instead: its onDisappear then stops the shortcut recorder, the
    /// microphone test and its timers, as hiding the Windows settings window does.
    @Published var isWindowOpen = true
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

    /// The pages that fix what still stands in the way of a dictation: the list Home and the menu-bar panel show.
    private var attentionPages: Set<SettingsPage> {
        Set(SetupIssue.current(settings: settings, permissions: permissions).map(\.page))
    }

    var body: some View {
        let attention = attentionPages
        let current = navigation.page
        List(selection: Binding<SettingsPage?>(
            get: { navigation.page },
            set: { if let page = $0 { navigation.page = page } }
        )) {
            // In groups a gap apart, without headings: eight pages don't need naming twice.
            ForEach(SettingsPage.groups, id: \.self) { group in
                Section {
                    // The name heads the first group, so it sits inside the sidebar's own panel (macOS 26 floats the
                    // sidebar; a safe-area inset sat outside it, on the window, with the panel's edge as a seam under it).
                    if group == SettingsPage.groups.first { header(current: current) }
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
        .listStyle(.sidebar)
        .id(settings.appLanguage)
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
/// selection (10 pt in from the row's edges, the row's full height), whatever has the keyboard focus. Ink at 8 % in
/// Light mode. White at 16 % in Dark mode: on the dark sidebar (#141414) white at 10 % came to only #2C2C2C, a step the
/// eye barely finds; 16 % gives about #3A3A3A.
private struct SidebarSelection: View {
    let isSelected: Bool

    /// The soft selection (WO-17), written here rather than as a token until it's shared.
    private static let fill = Color.dynamic(light: 0x2C2C30, dark: 0xFFFFFF, lightOpacity: 0.08, darkOpacity: 0.16)

    var body: some View {
        RoundedRectangle(cornerRadius: 8, style: .continuous)
            .fill(isSelected ? Self.fill : Color.clear)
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

    var body: some View {
        if scrolls, form, let maxWidth {
            VStack(spacing: 0) {
                header
                    .padding(.horizontal, Space.xxl)
                    .padding(.top, Space.xl)
                    .frame(maxWidth: maxWidth + 2 * Space.xxl)
                Form { content }
                    .formStyle(.grouped)
                    // The window's own background behind the sections, as under the title.
                    .scrollContentBackground(.hidden)
                    .environment(\.inSettingsForm, true)
                    .frame(maxWidth: maxWidth + 40)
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
                ScrollView { stack }.scrollIndicators(.automatic)
            } else {
                stack.frame(maxHeight: .infinity, alignment: .top)
            }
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

    init(controller: SessionController) {
        self.controller = controller
    }

    func show(page: SettingsPage? = nil) {
        if let page { navigation.page = page }
        navigation.isWindowOpen = true
        PermissionsMonitor.shared.setWatching(true, by: .settingsWindow)
        if window == nil {
            let window = Self.makeWindow(navigation: navigation, controller: controller)
            window.delegate = self
            window.center()
            self.window = window
        }
        NSApp.activate(ignoringOtherApps: true)
        window?.makeKeyAndOrderFront(nil)
    }

    /// The window stays around for next time, but its page goes (see `SettingsNavigation.isWindowOpen`).
    func windowWillClose(_ notification: Notification) {
        navigation.isWindowOpen = false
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
        window.title = "OpenTypeless"
        window.toolbar = NSToolbar(identifier: "settings")
        window.toolbarStyle = .unifiedCompact
        window.contentViewController = split
        window.setContentSize(NSSize(width: 960, height: 660))
        window.contentMinSize = NSSize(width: 860, height: 540)
        window.isReleasedWhenClosed = false
        return window
    }
}
