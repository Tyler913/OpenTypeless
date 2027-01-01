// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import SwiftUI
import TypelessCore
import UniformTypeIdentifiers

/// Settings for particular apps (see AppProfile), on the quiet sheet (round 11 §4): one column. "App profiles" has each
/// as a row between hairlines: the app's own icon (it identifies the app) or a website's globe, its name and what it
/// changes in one line. Clicking a row folds its settings open under it, from the name's edge on, one app at a time. What
/// adds an app and a website (WO-209) stands at the end of the section's title line; until there's a profile, which there
/// is none of to start with, the two are the card's rows and say what they're for. Below them, the recommended settings for
/// common apps (see `RecommendedApps`) and the apps they cover.
struct AppsPage: View {
    @ObservedObject var settings: AppSettings
    /// The app whose settings are open under its row, if any: one at a time.
    @State private var expanded: String?
    /// Undo for the removed profiles (WO-68, WO-78), in the foot of the list. It outlives the page (`UndoFootModel`).
    @ObservedObject private var undo = UndoFootModel.apps

    /// Whether Add website's field is open as the card's first row. Until there's a profile, its own row knows.
    @State private var addingWebsite: Bool
    /// How wide the section is, and how wide its title and the two links are side by side: under it where they don't fit.
    @State private var sectionWidth: CGFloat = 0
    @State private var headWidth: CGFloat = 0

    /// A landing on this page (a search's result): one on a row that is folded away opens it (`openForLanding`).
    @Environment(\.settingsLanding) private var landing

    /// The section the apps are in, as the settings index names it.
    static var profilesTitle: String { L("应用配置", "App profiles") }

    init(settings: AppSettings) {
        self.settings = settings
        // The snapshots show the first sample profile opened, but for `apps-closed-<lang>.png`: the page as it opens.
        _expanded = State(initialValue: UISnapshots.active ? settings.appProfiles.first?.id : nil)
        if UISnapshots.appsClosed { _expanded = State(initialValue: nil) }
        _addingWebsite = State(initialValue: UISnapshots.websiteTyped != nil)
    }

    var body: some View {
        PageScaffold(page: .apps,
                     help: L("给一个应用添加配置后，在它里面听写时就用这里的设置，比如在 Slack 里说完直接发送，在邮件里用更正式的语气。其他应用照常使用你平时的设置。",
                             "Add an app to give it its own settings: send messages right away in Slack, say, or a more formal tone in your email app. Everywhere else your usual settings apply.")
                         + "\n\n" + L("开始录音时在最前面的应用决定用哪个配置，松开按键前换到别的应用也不变。配置里设为「默认」的项目跟随你平时的设置。",
                                       "The app in front when you start recording decides which profile is used, even if you switch apps before you finish. Whatever a profile leaves on Default follows your usual settings."),
                     wide: true) {
            // 3.0: two columns on a wide window, your apps on the left, the recommended settings on the right.
            SheetColumns {
                profiles
            } right: {
                RecommendedAppsSection(settings: settings)
            }
        }
        .undoFootKeys(undo)
        .onAppear { openForLanding() }
        .onChange(of: landing?.serial) { openForLanding() }
    }

    private var hasProfiles: Bool { !settings.appProfiles.isEmpty }
    /// The links under the title, both, where they don't fit beside it (Russian in the narrowest of two columns).
    private var linksGoUnder: Bool { sectionWidth > 0 && headWidth > sectionWidth }

    private var profiles: some View {
        CardSection(title: Self.profilesTitle,
                    lead: hasProfiles && linksGoUnder ? AnyView(addLinks.padding(.bottom, Space.s)) : nil,
                    accessory: hasProfiles && !linksGoUnder ? AnyView(addLinks) : nil) {
            if hasProfiles {
                if addingWebsite {
                    AddWebsiteField(asRow: true, add: { addWebsite(host: $0) }, close: closeWebsite)
                        .transition(.opacity)
                    CardDivider()
                }
            } else {
                AddAppRow(add: chooseApp)
                CardDivider()
                AddWebsiteRow { addWebsite(host: $0) }
            }
            profileList
            UndoFoot(model: undo, list: Self.undoList)
        }
        .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { self.sectionWidth = $0 }
        .background(alignment: .topLeading) { headMeasure }
    }

    /// The title and the links beside each other, out of sight, to know how much room that takes.
    private var headMeasure: some View {
        HStack(spacing: Space.l) {
            Text(Self.profilesTitle).textStyle(.sectionLabel)
            addLinks
        }
        .fixedSize()
        .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { self.headWidth = $0 }
        .hidden()
        .accessibilityHidden(true)
    }

    /// Once there's a profile: done once or twice, not each time, so they stand at the title's end, and what the card starts
    /// with is an app.
    private var addLinks: some View {
        HStack(spacing: Space.l) {
            Button(action: chooseApp) { Text(AddText.app) }
                .buttonStyle(SheetLinkButtonStyle(leading: "plus"))
                .help(AddText.appLine)
            Button(action: toggleWebsite) { Text(AddText.website) }
                .buttonStyle(SheetLinkButtonStyle(leading: "plus"))
                .help(AddText.websiteLine)
                .accessibilityValue(addingWebsite ? L("已展开", "Expanded") : L("已收起", "Collapsed"))
        }
    }

    /// WO-51: the apps in a list that scrolls inside the panel past a few rows, with room for one open and a search field
    /// over it once there are enough, so forty apps don't run the column down the page.
    private var profileList: some View {
        BoundedList(items: settings.appProfiles, searchPrompt: L("搜索应用", "Search apps"),
                    searchKey: { "\($0.name) \($0.app)" }, maxHeight: BoundedListMetrics.tallMaxHeight,
                    reveal: expanded) { profile in
            VStack(alignment: .leading, spacing: 0) {
                AppProfileRow(profile: profile, modes: settings.customModes, open: expanded == profile.id) {
                    toggle(profile.id)
                }
                if expanded == profile.id {
                    AppProfileFold(settings: settings, profile: profile, undo: undo,
                                   close: { toggle(profile.id) }, remove: { remove(profile) })
                        .transition(.opacity)
                }
            }
        }
    }

    private func chooseApp() {
        AppChooser.show(taken: settings.appProfiles) { add(bundleID: $0, name: $1) }
    }

    private func toggleWebsite() {
        withAnimation(Motion.reduced ? nil : Motion.quick) { addingWebsite.toggle() }
    }

    private func closeWebsite() {
        withAnimation(Motion.reduced ? nil : Motion.quick) { addingWebsite = false }
    }

    /// WO-173: a landing on a row of "Clean-up and layout" (search: "layout", "strength") opens an app to show it in: the
    /// one that's open, else the first. Its fold opens the line itself (`AppProfileFold.openForLanding`).
    private func openForLanding() {
        guard AppProfileFold.landsInLine(landing), expanded == nil || !settings.appProfiles.contains(where: { $0.id == expanded }),
              let first = settings.appProfiles.first else { return }
        expanded = first.id
    }

    /// The name of the profiles' list for its Undo foot.
    private static let undoList = "apps"

    /// Removes the profile, with Undo in the list's foot (WO-68), which puts the whole profile back at its place, its
    /// preferences included, and opens it again.
    private func remove(_ profile: AppProfile) {
        let store = self.settings
        guard let removal = store.removeAppProfile(id: profile.id) else { return }
        if expanded == profile.id { expanded = nil }
        let reopen = { (id: String) in
            withAnimation(Motion.reduced ? nil : Motion.quick) { self.expanded = id }
        }
        undo.offer(UndoNotes.removed(profile.name), in: Self.undoList) {
            if store.restoreAppProfile(removal) { reopen(removal.item.id) }
        }
    }

    private func toggle(_ id: String) {
        withAnimation(Motion.reduced ? nil : Motion.quick) { expanded = expanded == id ? nil : id }
    }

    private func add(bundleID: String, name: String) {
        undo.edited()
        let profile = settings.addAppProfile(bundleID: bundleID, name: name)
        withAnimation(Motion.reduced ? nil : Motion.quick) { expanded = profile.id }
    }

    /// Settings for a website (WO-209), opened; one that has them already is opened as it is.
    private func addWebsite(host: String) {
        undo.edited()
        let profile = settings.addWebsite(host: host)
        withAnimation(Motion.reduced ? nil : Motion.quick) { expanded = profile.id }
    }
}

/// Chooses an app to give a profile: this page's Add app, and a mode's editor's "Another app…" (WO-177).
@MainActor
enum AppChooser {
    /// A menu at the pointer: the running apps that have no profile in `taken`, read now (names only, which is quick), and
    /// the Applications folder for any other. Their icons are looked up off the main thread and fill in as they come (see
    /// `AppIcons`). Nothing about running apps is read until then: not when a page is shown, nor while it's open. `add` is
    /// told the app chosen.
    static func show(taken: [AppProfile], add: @escaping (_ bundleID: String, _ name: String) -> Void) {
        let candidates = RunningApp.list().filter { app in !taken.contains { $0.matches(app.bundleID) } }
        let menu = NSMenu()
        menu.addItem(.sectionHeader(title: L("正在运行的应用", "Running apps")))
        if candidates.isEmpty {
            menu.addItem(NSMenuItem(title: L("没有其他正在运行的应用", "No other running apps"), action: nil, keyEquivalent: ""))
        }
        for app in candidates {
            let item = MenuAction.item(app.name) { add(app.bundleID, app.name) }
            item.image = AppIcons.monogram(for: app.name)
            menu.addItem(item)
            Task { if let icon = await AppIcons.icon(for: app.bundleID) { item.image = AppIcons.menuSized(icon) } }
        }
        menu.addItem(.separator())
        menu.addItem(MenuAction.item(L("从「应用程序」文件夹选择…", "Choose from Applications…")) { chooseApplication(add) })
        menu.popUp(positioning: nil, at: NSEvent.mouseLocation, in: nil)
    }

    /// An app that isn't running: picked from /Applications (or anywhere else) by its bundle.
    private static func chooseApplication(_ add: @escaping (_ bundleID: String, _ name: String) -> Void) {
        let panel = NSOpenPanel()
        panel.directoryURL = URL(fileURLWithPath: "/Applications", isDirectory: true)
        panel.allowedContentTypes = [.application]
        panel.allowsMultipleSelection = false
        panel.canChooseDirectories = false
        panel.prompt = L("添加", "Add")
        panel.begin { response in
            guard response == .OK, let url = panel.url, let bundleID = Bundle(url: url)?.bundleIdentifier else { return }
            let name = FileManager.default.displayName(atPath: url.path)
            add(bundleID, name.hasSuffix(".app") ? String(name.dropLast(4)) : name)
        }
    }
}

private enum AppRowMetrics {
    /// An app's icon in its row, and the add row's "+" in the same place, so the names line up under it.
    static let iconSide: CGFloat = 24
    /// Where the names start, from the row's edge, and under them the open app's settings.
    static let nameEdge: CGFloat = iconSide + Space.m
}

/// A row of the list that is a button (round 11): no fill until the pointer is over it, then the control's hover fill
/// reaching 8 past the row's ends, as a landing's soft selection does; the content stays at the row's own edges.
private struct RowHover: ViewModifier {
    let hovering: Bool

    func body(content: Content) -> some View {
        content
            .background {
                RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
                    .fill(Sheet.controlFillHover)
                    .padding(.horizontal, -Space.s)
                    .opacity(hovering ? 1 : 0)
                    .allowsHitTesting(false)
            }
            .contentShape(Rectangle())
    }
}

/// What the two that add are called, and what each is for: under its row's title, or its link's tooltip.
private enum AddText {
    static var app: String { L("添加应用", "Add app") }
    static var website: String { L("添加网站", "Add website") }
    static var appLine: String { L("让某个应用用自己的设置，比如在 Slack 里说完直接发送", "Give an app its own settings, like sending right away in Slack") }
    static var websiteLine: String { L("让某个网站用自己的设置，比如在 Gmail 里用更正式的语气", "Give a website its own settings, like a formal tone in Gmail") }
}

/// The first row of "App profiles" while there are none: a "+" where the apps' icons will stand, "Add app" and what it's
/// for. It opens a menu (the running apps, and the Applications folder), which the "+" alone says.
private struct AddAppRow: View {
    let add: () -> Void
    @State private var hovering = false

    var body: some View {
        Button(action: add) {
            AddRowLabel(title: AddText.app, line: AddText.appLine, hovering: hovering)
                .modifier(RowHover(hovering: hovering))
        }
        .buttonStyle(.plain)
        .onHover { hovering = $0 }
        .accessibilityLabel(AddText.app)
    }
}

/// What the two adding rows show: a "+" where the apps' icons stand, the title and what it's for.
private struct AddRowLabel: View {
    let title: String
    let line: String
    let hovering: Bool

    var body: some View {
        HStack(spacing: Space.m) {
            Image(systemName: "plus")
                .font(.icon(IconSize.regular, weight: .medium))
                .foregroundStyle(hovering ? Sheet.primary : Sheet.secondary)
                .frame(width: AppRowMetrics.iconSide, height: AppRowMetrics.iconSide)
                .background(RoundedRectangle(cornerRadius: Radius.tile, style: .continuous).fill(Sheet.controlFill))
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 0) {
                Text(title)
                    .textStyle(.body)
                    .foregroundStyle(Sheet.primary)
                Text(line)
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .lineLimit(2)
                    .fixedSize(horizontal: false, vertical: true)
                    .fitProbe(line, .detail)
            }
            Spacer(minLength: Space.l)
        }
        .padding(.vertical, RowMetrics.sheetVerticalPadding)
        .frame(maxWidth: .infinity, minHeight: RowMetrics.sheetMinHeight, alignment: .leading)
    }
}

/// The second row (WO-209): "Add website", with a "?" at its end that says what the app asks a browser for and what it
/// keeps. A click folds the field open under it (`AddWebsiteField`).
private struct AddWebsiteRow: View {
    /// Told the host, as `WebSite.parse` gives it.
    let add: (String) -> Void
    @State private var isOpen = UISnapshots.websiteTyped != nil
    @State private var hovering = false

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: 0) {
                Button { setOpen(!isOpen) } label: {
                    AddRowLabel(title: AddText.website, line: AddText.websiteLine, hovering: hovering)
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel(AddText.website)
                .accessibilityValue(isOpen ? L("已展开", "Expanded") : L("已收起", "Collapsed"))
                // In the box the rows' chevrons have, so it stands in their column.
                HelpTip(text: AddWebsiteField.helpText, topic: AddText.website)
                    .frame(width: IconSize.medium, height: IconSize.medium)
            }
            .modifier(RowHover(hovering: hovering))
            .onHover { hovering = $0 }
            if isOpen {
                AddWebsiteField(asRow: false, add: add, close: { setOpen(false) })
                    .transition(.opacity)
            }
        }
    }

    private func setOpen(_ open: Bool) {
        withAnimation(Motion.reduced ? nil : Motion.quick) { isOpen = open }
    }
}

/// The field that takes "mail.google.com" or a pasted address, with Add at its end; what is wrong with one is said under it,
/// and nothing is added. Return adds, Esc closes it, and what was typed is forgotten with it. Under its row it's set in to
/// the row's text; as a row of the card by itself it has a globe where the apps' icons stand, and the "?" at its end.
private struct AddWebsiteField: View {
    let asRow: Bool
    /// Told the host, as `WebSite.parse` gives it.
    let add: (String) -> Void
    let close: () -> Void
    @State private var address: String
    @State private var problem: WebSite.Problem?
    @FocusState private var focused: Bool

    init(asRow: Bool, add: @escaping (String) -> Void, close: @escaping () -> Void) {
        self.asRow = asRow
        self.add = add
        self.close = close
        // `apps-website-error-<lang>.png`: the field with something no website is called, and what it says about it.
        let typed = UISnapshots.websiteTyped
        _address = State(initialValue: typed ?? "")
        _problem = State(initialValue: typed.flatMap(Self.problem(in:)))
    }

    var body: some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            HStack(spacing: 0) {
                if asRow {
                    GlyphMark(symbol: "globe", size: AppRowMetrics.iconSide)
                        .padding(.trailing, Space.m)
                        .accessibilityHidden(true)
                }
                line
                if asRow {
                    HelpTip(text: Self.helpText, topic: AddText.website)
                        .frame(width: IconSize.medium, height: IconSize.medium)
                        .padding(.leading, Space.s)
                }
            }
            if let problem {
                Text(Self.message(problem))
                    .textStyle(.caption)
                    .foregroundStyle(Brand.voice)
                    .fixedSize(horizontal: false, vertical: true)
                    .padding(.leading, asRow ? AppRowMetrics.nameEdge : 0)
            }
        }
        .padding(.leading, asRow ? 0 : AppRowMetrics.nameEdge)
        .padding(.top, asRow ? Space.s : Space.xs)
        .padding(.bottom, Space.s)
        .onChange(of: address) { problem = nil }
        .onExitCommand(perform: close)
        .onAppear {
            guard !UISnapshots.active else { return }
            DispatchQueue.main.async { self.focused = true }
        }
    }

    private var line: some View {
        HStack(spacing: Space.s) {
            TextField("", text: $address)
                .fieldPrompt("mail.google.com", isEmpty: address.isEmpty)
                .sheetField()
                .focused($focused)
                .onSubmit(submit)
                .accessibilityLabel(L("网址", "Website address"))
                .accessibilityHint(problem.map(Self.message) ?? (address.isEmpty ? "mail.google.com" : ""))
            Button(L("添加", "Add"), action: submit)
                .buttonStyle(SheetButtonStyle(prominent: true))
                .disabled(isBlank)
        }
    }

    /// What is read, when, and what becomes of it, in two sentences.
    static var helpText: String {
        L("只要这里有网站，开始录音时，以及替你发送之前，会向最前面的浏览器要当前网页的地址，只取网站名（如 mail.google.com）用于这一次听写，无痕窗口也一样。它不写进日志和历史记录，也不会发送；浏览器不给地址时，就用浏览器自己的设置。",
          "While you have a website here, the app asks the browser in front for its page's address as a recording starts, and again before it sends the text for you, and keeps only the site's name (mail.google.com) for that one dictation, in a private window too. It's never logged, kept in History or sent; a browser that doesn't give it uses its own settings.")
    }

    private var isBlank: Bool { address.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }

    /// What is wrong with a typed address; nil for a website's.
    private static func problem(in text: String) -> WebSite.Problem? {
        guard case let .failure(problem) = WebSite.parse(text) else { return nil }
        return problem
    }

    private static func message(_ problem: WebSite.Problem) -> String {
        switch problem {
        case .notWeb:
            return L("这不是网站的地址。可以填 mail.google.com 这样的地址。", "That isn't a website's address. Try one like mail.google.com.")
        case .empty, .incomplete:
            return L("请填写完整的地址，例如 mail.google.com。", "Type the whole address, like mail.google.com.")
        case .invalid:
            return L("没有网站会叫这个名字，请检查有没有打错。", "No website can be called that. Check for a typo.")
        }
    }

    private func submit() {
        guard !isBlank else { return }
        switch WebSite.parse(address) {
        case let .success(host):
            close()
            add(host)
        case let .failure(found):
            problem = found
            SettingsSearch.announce(Self.message(found))
        }
    }
}

/// An app's row: its real icon at 24 (its monogram on a hue from its name until the icon is found, or when there's none;
/// a website's globe, WO-209, whose own icon would have to be fetched), its name, and what its profile changes on up to two lines in the secondary colour; a chevron at the end that turns down while
/// its settings are open under it. Clicking it opens or closes them.
private struct AppProfileRow: View {
    let profile: AppProfile
    /// The speaker's own modes, which the summary names the profile's by (WO-135).
    let modes: [CustomMode]
    let open: Bool
    let toggle: () -> Void
    @State private var icon: NSImage?
    @State private var hovering = false

    var body: some View {
        Button(action: toggle) {
            HStack(spacing: Space.m) {
                Group {
                    if profile.site != nil {
                        GlyphMark(symbol: "globe", size: AppRowMetrics.iconSide)
                    } else if let icon {
                        Image(nsImage: icon).resizable().frame(width: AppRowMetrics.iconSide, height: AppRowMetrics.iconSide)
                    } else {
                        Monogram(letters: Monogram.letters(profile.name), hue: Monogram.hue(for: profile.name),
                                 size: AppRowMetrics.iconSide)
                    }
                }
                .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 0) {
                    Text(profile.name)
                        .textStyle(.body)
                        .foregroundStyle(Sheet.primary)
                        .lineLimit(1)
                        .truncationMode(.tail)
                    // Up to two lines (round 13c SF-10: "Bereinigung: Normal · English · Eigene Vorlieben für…" was cut).
                    Text(AppProfileFold.summary(profile, modes: modes))
                        .textStyle(.detail)
                        .foregroundStyle(Sheet.secondary)
                        .lineLimit(2)
                        .truncationMode(.tail)
                        .fixedSize(horizontal: false, vertical: true)
                        .fitProbe(AppProfileFold.summary(profile, modes: modes), .detail)
                }
                Spacer(minLength: Space.l)
                Image(systemName: "chevron.right")
                    .font(.icon(IconSize.small, weight: .semibold))
                    .foregroundStyle(Sheet.secondary)
                    .rotationEffect(.degrees(open ? 90 : 0))
                    // In the box every row's chevron has (`FoldRow`), so they stand in one column (WO-193).
                    .frame(width: IconSize.medium, height: IconSize.medium)
                    .accessibilityHidden(true)
            }
            .padding(.vertical, RowMetrics.sheetVerticalPadding)
            .frame(maxWidth: .infinity, minHeight: RowMetrics.sheetMinHeight, alignment: .leading)
            .modifier(RowHover(hovering: hovering))
        }
        .buttonStyle(.plain)
        .onHover { hovering = $0 }
        // The app's name and what it matches (its bundle ID, a website's host) in the tooltip, as the fold's last row shows it quietly.
        .help(tooltip)
        .accessibilityLabel(profile.name)
        .accessibilityValue(open ? L("已展开", "Expanded") : L("已收起", "Collapsed"))
        .accessibilityHint(AppProfileFold.summary(profile, modes: modes))
        .task(id: profile.app) {
            guard profile.site == nil else { return }
            icon = await AppIcons.icon(for: profile.app)
        }
    }

    /// Put together by itself: inside the row's chain of modifiers it's more than the compiler works out in time.
    private var tooltip: String {
        let matches: String = profile.site ?? profile.app
        return "\(profile.name) (\(matches))\n\(AppProfileFold.summary(profile, modes: modes))"
    }
}

/// An app in the Add menu: one with a Dock icon (not a background helper), other than OpenTypeless itself.
private struct RunningApp {
    let bundleID: String
    let name: String

    /// Read when the Add menu opens; a fixed pair for the UI snapshots, which never ask the system.
    @MainActor static func list() -> [RunningApp] {
        if UISnapshots.active {
            return [RunningApp(bundleID: "com.apple.Notes", name: "Notes"), RunningApp(bundleID: "com.apple.Safari", name: "Safari")]
        }
        var seen = Set<String>()
        return NSWorkspace.shared.runningApplications.compactMap { app -> RunningApp? in
            guard app.activationPolicy == .regular, let id = app.bundleIdentifier, id != Bundle.main.bundleIdentifier,
                  seen.insert(id).inserted else { return nil }
            return RunningApp(bundleID: id, name: app.localizedName ?? id)
        }
        .sorted { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }
    }
}

/// App icons by bundle ID, looked up off the main thread and once each: LaunchServices and the icon service can be slow
/// to answer. None are looked up for the off-screen UI snapshots, which show every app's monogram: a lookup on a fresh CI
/// runner can block for minutes while LaunchServices builds its database, and the pictures stay the same on every machine.
/// A `--live` capture does look them up (round-9b judge: no picture had shown the real icons): it shows the real window,
/// and a lookup that's slow only leaves the monogram in place, since it runs off the main thread.
@MainActor
private enum AppIcons {
    private static var cache: [String: NSImage] = [:]

    /// The menu-size stand-in for an app's icon, shown until its own is found or when it has none: the card's monogram
    /// tile (`AppMonogram`) at 16 pt, drawn in the menu's appearance.
    static func monogram(for name: String) -> NSImage {
        let text = AppMonogram.letter(name)
        let image = NSImage(size: NSSize(width: 16, height: 16), flipped: false) { rect in
            let letter = text as NSString
            // Radius 7 on 28 pt, scaled to 16.
            NSColor.labelColor.withAlphaComponent(0.08).setFill()
            NSBezierPath(roundedRect: rect, xRadius: 4, yRadius: 4).fill()
            let attributes: [NSAttributedString.Key: Any] = [
                .font: NSFont.systemFont(ofSize: NSFont.smallSystemFontSize, weight: .semibold),
                .foregroundColor: NSColor.labelColor,
            ]
            let size = letter.size(withAttributes: attributes)
            letter.draw(at: NSPoint(x: rect.midX - size.width / 2, y: rect.midY - size.height / 2), withAttributes: attributes)
            return true
        }
        return image
    }

    static func icon(for bundleID: String) async -> NSImage? {
        if let cached = cache[bundleID] { return cached }
        guard !UISnapshots.active || liveCapture else { return nil }
        let found = await Task.detached(priority: .utility) {
            IconBox(image: NSWorkspace.shared.urlForApplication(withBundleIdentifier: bundleID).map { NSWorkspace.shared.icon(forFile: $0.path) })
        }.value
        if let image = found.image { cache[bundleID] = image }
        return found.image
    }

    /// A `--live` snapshot run, read from the command line as the snapshots read it.
    private static var liveCapture: Bool { CommandLine.arguments.contains("--live") }

    /// A copy at menu size: a menu item shows its image at the image's own size.
    static func menuSized(_ icon: NSImage) -> NSImage {
        let small = (icon.copy() as? NSImage) ?? icon
        small.size = NSSize(width: 16, height: 16)
        return small
    }
}

/// Hands an icon back from the lookup: NSImage isn't Sendable, but this one is passed on, never shared.
private struct IconBox: @unchecked Sendable {
    let image: NSImage?
}

/// A menu item that runs a closure.
private final class MenuAction: NSObject {
    private let action: () -> Void

    private init(_ action: @escaping () -> Void) {
        self.action = action
    }

    @objc private func run() { action() }

    static func item(_ title: String, action: @escaping () -> Void) -> NSMenuItem {
        let handler = MenuAction(action)
        let item = NSMenuItem(title: title, action: #selector(run), keyEquivalent: "")
        item.target = handler
        // The item keeps it: `target` is weak.
        item.representedObject = handler
        return item
    }
}

/// The stand-in for an app's icon until it's found, or when there's none: a tile with the app's initial, as 1Password,
/// Craft or Notion Calendar show, in place of a grey square that looked like an icon still loading. 28 pt, the key-cap
/// radius, a faint fill of the text colour, and the name's first character in the headline style. Also the providers'
/// mark (`Monogram`, Components.swift). Since WO-34 the settings rows' own icon tile (`RowIcon`: `RowMetrics.iconSide`,
/// `Radius.tile`, `Brand.tile`), so an app's card leads the way every row does.
struct AppMonogram: View {
    let name: String

    var body: some View {
        RoundedRectangle(cornerRadius: Radius.tile, style: .continuous)
            .fill(Brand.tile)
            .frame(width: RowMetrics.iconSide, height: RowMetrics.iconSide)
            .overlay {
                Text(Self.letter(name))
                    .textStyle(.headline)
                    .foregroundStyle(.primary)
            }
            .accessibilityHidden(true)
    }

    /// The name's first character (a grapheme, so an accented letter or a CJK character comes whole), upper-cased where
    /// the script has case and that stays one character ("ß" stays as it is).
    nonisolated static func letter(_ name: String) -> String {
        guard let first = name.trimmingCharacters(in: .whitespacesAndNewlines).first else { return "?" }
        let letter = String(first)
        let upper = letter.uppercased()
        return upper.count == 1 ? upper : letter
    }
}


/// One app's settings, folded open under its row (round 11 §4): from the app's name on (`AppRowMetrics.nameEdge`),
/// so one edge runs through the names and the settings, with a hairline on top of each row. First what people change (WO-173): the mode, the spoken language and Return as pop-ups
/// that name what Default gives, and the app's own preferences in a field under their title (for the clean-up and the
/// mode, WO-141). Then the strength and the layout (only used while the text is cleaned up) under one line, "Clean-up and
/// layout ›", which says both while it's closed; under a mode that runs they're for when it can't, and say so. Last, what
/// the profile matches and Remove. Esc closes it, as clicking its row again does.
private struct AppProfileFold: View {
    @ObservedObject var settings: AppSettings
    let profile: AppProfile
    /// The page's Undo foot (WO-68): changing a setting is an edit, after which a removal can't be undone.
    let undo: UndoFootModel
    let close: () -> Void
    /// Removes the profile (with Undo, `AppsPage.remove`).
    let remove: () -> Void
    /// Whether the strength and the layout show under "Clean-up and layout" (WO-173).
    @State private var lineOpen: Bool
    @Environment(\.settingsLanding) private var landing

    init(settings: AppSettings, profile: AppProfile, undo: UndoFootModel, close: @escaping () -> Void,
         remove: @escaping () -> Void) {
        self.settings = settings
        self.profile = profile
        self.undo = undo
        self.close = close
        self.remove = remove
        // As the app is opened: a choice of its own is never hidden.
        _lineOpen = State(initialValue: Self.cleanUpLine(profile, settings: settings).startsOpen)
    }

    /// The profile as it's stored now (the row's copy is from when the page last drew).
    private var current: AppProfile { settings.appProfiles.first { $0.id == profile.id } ?? profile }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            CardDivider()
            // WO-135: what the dictation key runs here, first, since it decides what the other rows are for.
            CardRow(title: L("模式", "Mode"), help: modeHelp) {
                SheetPopUp(title: L("模式", "Mode"), selection: modeSelection, value: Self.modeName(current, modes: settings.customModes)) {
                    Text(Self.dictateName).tag(String?.none)
                    if !settings.customModes.isEmpty { Divider() }
                    ForEach(settings.customModes) { mode in
                        Text(Self.modeName(mode)).tag(String?.some(mode.id))
                    }
                    // A mode deleted since it was chosen, kept as it was saved: Undo in Modes brings it back.
                    if current.modeChoice(in: settings.customModes) == .deleted, let id = current.modeID {
                        Text(Self.modeDeletedName).tag(String?.some(id))
                    }
                    Divider()
                    Text(L("新建模式…", "New mode…")).tag(String?.some(Self.newModeTag))
                }
            }
            CardDivider()
            CardRow(title: L("说话语言", "Spoken language")) {
                SheetPopUp(title: L("说话语言", "Spoken language"), selection: binding(\.language),
                           value: current.language.map(Self.languageName) ?? defaultLanguageName) {
                    Text(defaultLanguageName).tag(String?.none)
                    Divider()
                    Text(L("自动检测", "Auto-detect")).tag(String?.some(""))
                    // The list keeps each language's own name; the closed pop-up's value and the summary name it in
                    // the UI language (WO-120, WO-111's rule).
                    ForEach(AppLanguage.supported) { language in
                        Text(Self.nativeLanguageName(language.rawValue)).tag(String?.some(language.rawValue))
                    }
                    // A language this version doesn't list, kept as it was saved.
                    if let code = current.language, !code.isEmpty, !AppLanguage.supported.contains(where: { $0.rawValue == code }) {
                        Text(code).tag(String?.some(code))
                    }
                }
            }
            CardDivider()
            CardRow(title: L("插入后自动回车", "Press Return after inserting")) {
                SheetPopUp(title: L("插入后自动回车", "Press Return after inserting"), selection: binding(\.pressEnter),
                           value: Self.overrideName(current.pressEnter, global: settings.pressEnterAfterInsert)) {
                    Text(Self.overrideName(nil, global: settings.pressEnterAfterInsert)).tag(Bool?.none)
                    Divider()
                    Text(L("开", "On")).tag(Bool?.some(true))
                    Text(L("关", "Off")).tag(Bool?.some(false))
                }
            }
            CardDivider()
            // They go with the clean-up and with a mode that runs (WO-141): dimmed only when neither runs.
            preferences
                .disabled(!usesPreferences)
                .opacity(usesPreferences ? 1 : 0.5)
            CardDivider()
            cleanUpLine
            if lineOpen {
                Group {
                    CardDivider(inset: FoldIndent.divider)
                    strengthRow
                    CardDivider(inset: FoldIndent.divider)
                    layoutRow
                }
                .padding(.leading, FoldIndent.rows)
            }
            CardDivider()
            footer
        }
        .padding(.leading, AppRowMetrics.nameEdge)
        .accessibilityElement(children: .contain)
        .accessibilityLabel(profile.name)
        .onExitCommand(perform: close)
        .onAppear { openForLanding() }
        .onChange(of: landing?.serial) { openForLanding() }
    }

    /// Opens the line for a landing on one of its rows (search), so the row is there to land on.
    private func openForLanding() {
        if Self.landsInLine(landing) { lineOpen = true }
    }

    /// Whether `landing` is on a row that "Clean-up and layout" folds away.
    static func landsInLine(_ landing: SettingsLanding?) -> Bool {
        guard let anchor = landing?.anchor, anchor.page == .apps, anchor.section == AppsPage.profilesTitle else { return false }
        return anchor.row == strengthTitle || anchor.row == layoutTitle
    }

    private static var strengthTitle: String { L("用 AI 整理文字", "Clean up with AI") }
    private static var layoutTitle: String { L("排版", "Layout") }

    /// "Clean-up and layout ›" (WO-173): the strength and the layout in words while it's closed. A click anywhere on it
    /// opens the two rows.
    private var cleanUpLine: some View {
        FoldRow(title: L("整理与排版", "Clean-up and layout"),
                summary: Self.lineSummary(Self.cleanUpLine(current, settings: settings), site: isSite), isOpen: $lineOpen) {
            EmptyView()
        }
        .contentShape(Rectangle())
        .onTapGesture { withAnimation(Motion.reduced ? nil : Motion.quick) { lineOpen.toggle() } }
    }

    private static func cleanUpLine(_ profile: AppProfile, settings: AppSettings) -> AppProfileSummary.CleanUpLine {
        AppProfileSummary.cleanUpLine(profile, modes: settings.customModes,
                                      defaultStrength: defaultStrength(for: profile, settings: settings))
    }

    /// "Standard · as the app does", "Light · Chat", or "If “Email reply” can't run: Standard". A website has no layout of
    /// its own to follow, so Default is the natural one, by name.
    private static func lineSummary(_ line: AppProfileSummary.CleanUpLine, site: Bool) -> String {
        var parts = [line.strength.displayName]
        if line.namesLayout {
            parts.append(line.layout.map(layoutName) ?? (site ? layoutName(.natural) : L("跟随应用", "as the app does")))
        }
        let said = parts.joined(separator: " · ")
        guard let mode = line.mode else { return said }
        return L("“\(mode.name)”无法运行时：\(said)", "If “\(mode.name)” can't run: \(said)")
    }

    // WO-141: under a mode that runs, the strength and the layout are for when it can't, and say so.
    private var strengthRow: some View {
        CardRow(title: Self.strengthTitle, subtitle: fallbackCaption) {
            SheetPopUp(title: Self.strengthTitle, selection: binding(\.strength),
                       value: current.strength?.displayName ?? defaultStrengthName) {
                Text(defaultStrengthName).tag(PolishStrength?.none)
                Divider()
                ForEach(PolishStrength.allCases) { strength in
                    Text(strength.displayName).tag(PolishStrength?.some(strength))
                }
            }
        }
    }

    /// Only used while the text is cleaned up.
    private var layoutRow: some View {
        CardRow(title: Self.layoutTitle, subtitle: fallbackCaption, help: Self.layoutHelp) {
            SheetPopUp(title: Self.layoutTitle, selection: binding(\.layout),
                       value: current.layout.map(Self.layoutName) ?? defaultLayoutName) {
                Text(defaultLayoutName).tag(TextLayout?.none)
                Divider()
                ForEach(TextLayout.allCases) { layout in
                    Label(Self.layoutName(layout), systemImage: Self.layoutSymbol(layout)).tag(TextLayout?.some(layout))
                }
            }
        }
        .disabled(!cleansUp)
        .opacity(cleansUp ? 1 : 0.5)
    }

    /// The app's own preferences: the title with its "?", and a field of a few lines under it. They go with the clean-up
    /// and, since WO-141, with the mode that runs here, so the title names neither.
    private var preferences: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            HStack(spacing: Space.xs) {
                Text(preferencesTitle)
                    .textStyle(.body)
                    .foregroundStyle(Sheet.primary)
                HelpTip(text: preferencesHelp, topic: preferencesTitle)
            }
            // Style's field (`NoteEditor`), so both pages set the text at one inset and show no scroller until it overflows.
            NoteEditor(text: binding(\.instructions), placeholder: L("例如：「语气正式一些」", "e.g. “Use a more formal tone”"),
                       height: AppFoldMetrics.preferencesHeight, fitLines: AppFoldMetrics.preferencesLines)
                .accessibilityLabel(preferencesTitle)
        }
        .padding(.vertical, Space.s)
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    /// What the profile matches (its bundle ID, a website's host, selectable) and Remove, quiet, on the fold's last row: the ID small
    /// and in the secondary colour (WO-192: in tertiary it was about 1.9:1).
    private var footer: some View {
        HStack(spacing: Space.s) {
            Text(profile.site ?? profile.app)
                .textStyle(.detail)
                .foregroundStyle(Sheet.secondary)
                .lineLimit(1)
                .truncationMode(.middle)
                .textSelection(.enabled)
            Spacer(minLength: Space.m)
            Button(role: .destructive, action: remove) {
                Text(L("移除", "Remove")).textStyle(.detail)
            }
            .buttonStyle(.plain)
            .foregroundStyle(.red)
            .frame(minHeight: Sheet.controlHeight)
            .contentShape(Rectangle())
        }
    }

    /// The Mode pop-up's choice: "New mode…" opens Modes › Your modes and leaves the profile as it is.
    private var modeSelection: Binding<String?> {
        Binding(
            get: { current.modeID },
            set: { value in
                if value == Self.newModeTag {
                    Self.openNewMode()
                    return
                }
                binding(\.modeID).wrappedValue = value
            }
        )
    }

    /// The tag of "New mode…", which no mode's UUID can be.
    private static let newModeTag = "\u{1}new-mode"

    /// Settings lands on Modes' New mode row (the `.openSettings` notification, as onboarding's link opens it).
    private static func openNewMode() {
        NotificationCenter.default.post(name: .openSettings, object: nil, userInfo: [
            "page": SettingsPage.modes.rawValue, "section": HomeMode.sectionTitle, "row": L("新建模式", "New mode"),
        ])
    }

    /// The clean-up, the Mode pop-up's first choice.
    static var dictateName: String { L("听写（整理）", "Dictate (clean-up)") }

    /// A mode that's gone, in the pop-up and the summary.
    static var modeDeletedName: String { L("模式已删除", "Mode deleted") }

    /// A mode in the pop-up and the summary: its name, and that it's off when it is (the clean-up runs then).
    static func modeName(_ mode: CustomMode) -> String {
        mode.isOn ? mode.name : L("\(mode.name)（已关闭）", "\(mode.name) (off)")
    }

    /// What the Mode pop-up shows for `profile`.
    static func modeName(_ profile: AppProfile, modes: [CustomMode]) -> String {
        switch profile.modeChoice(in: modes) {
        case .cleanUp: return dictateName
        case let .mode(mode), let .off(mode): return modeName(mode)
        case .deleted: return modeDeletedName
        }
    }

    /// Whether these are a website's settings (WO-209), which its rows' texts say.
    private var isSite: Bool { profile.site != nil }

    private var modeHelp: String {
        guard !isSite else {
            return L("在这个网站上按听写键时用哪个模式。选你的模式后，说的话按它的说明改写；模式删除或关闭后，照常整理。",
                     "What the dictation key does on this website. With one of your modes, what you say is rewritten as its instruction asks; if the mode is deleted or off, it's cleaned up as usual.")
        }
        return L("在这个应用里按听写键时用哪个模式。选你的模式后，说的话按它的说明改写；模式删除或关闭后，照常整理。",
                 "What the dictation key does in this app. With one of your modes, what you say is rewritten as its instruction asks; if the mode is deleted or off, it's cleaned up as usual.")
    }

    /// One setting of this profile, saved as it's changed.
    private func binding<Value>(_ keyPath: WritableKeyPath<AppProfile, Value>) -> Binding<Value> {
        Binding(
            get: { current[keyPath: keyPath] },
            set: { value in
                var updated = current
                updated[keyPath: keyPath] = value
                if updated != current { undo.edited() }
                settings.updateAppProfile(updated)
            }
        )
    }

    /// The preferences' title (WO-141: they go with the clean-up and with your modes).
    private var preferencesTitle: String {
        isSite ? L("这个网站的偏好", "Preferences for this website") : L("这个应用的偏好", "Preferences for this app")
    }

    private var preferencesHelp: String {
        guard !isSite else {
            return L("只在这个网站上生效：整理时加在「词汇 › 你」里的整理偏好之后，在这里用你的模式时也交给模式（模式的说明优先）。例如：「语气正式一些」「落款写 Sam」。",
                     "On this website only. They're added after your clean-up preferences under You in Words, and go with your mode when one runs here (its instruction wins). e.g. “Use a more formal tone”, “Sign off as Sam”.")
        }
        return L("只在这个应用里生效：整理时加在「词汇 › 你」里的整理偏好之后，在这里用你的模式时也交给模式（模式的说明优先）。例如：「语气正式一些」「落款写 Sam」。",
                 "In this app only. They're added after your clean-up preferences under You in Words, and go with your mode when one runs here (its instruction wins). e.g. “Use a more formal tone”, “Sign off as Sam”.")
    }

    /// The caption of the strength and the layout under a mode that runs (WO-141): they're for when it can't. nil without.
    private var fallbackCaption: String? {
        current.modeChoice(in: settings.customModes).runs.map(Self.cantRunCaption)
    }

    static func cantRunCaption(_ mode: CustomMode) -> String {
        L("“\(mode.name)”无法运行时", "If “\(mode.name)” can't run")
    }

    /// Whether this app's preferences are used: by the clean-up, or by the mode that runs here (WO-141).
    private var usesPreferences: Bool { cleansUp || current.modeChoice(in: settings.customModes).runs != nil }

    /// "Email reply · English · Own preferences" under a mode that runs (WO-141: what runs, not the strength or the
    /// layout), else "Clean-up off · Return on · English", or that everything follows the usual settings. The mode first
    /// (WO-135), by name, "Mode deleted" when it's gone. The parts are `AppProfileSummary`'s, as on Windows.
    static func summary(_ profile: AppProfile, modes: [CustomMode]) -> String {
        let parts = AppProfileSummary.parts(profile, modes: modes).map { part -> String in
            switch part {
            case let .mode(mode), let .modeOff(mode): return modeName(mode)
            case .modeDeleted: return modeDeletedName
            case let .strength(strength): return L("整理：\(strength.displayName)", "Clean-up: \(strength.displayName)")
            case let .pressEnter(enter): return enter ? L("回车：开", "Return on") : L("回车：关", "Return off")
            case let .language(language): return languageName(language)
            case let .layout(layout): return layoutName(layout)
            case .cleanUpPreferences: return L("自定义整理偏好", "Own clean-up preferences")
            case .preferences: return L("自定义偏好", "Own preferences")
            }
        }
        return parts.isEmpty ? L("全部跟随你平时的设置", "Uses your usual settings") : parts.joined(separator: " · ")
    }

    /// The strength this app gets when its profile leaves it on Default: the one recommended for it while the recommended
    /// settings are on, else the global one (off while clean-up is off).
    private var defaultStrength: PolishStrength { Self.defaultStrength(for: profile, settings: settings) }

    private static func defaultStrength(for profile: AppProfile, settings: AppSettings) -> PolishStrength {
        settings.globalDictationSettings.applying(nil, recommendation: settings.recommendation(for: profile.app)).effectiveStrength
    }

    private var defaultStrengthName: String {
        L("默认（\(defaultStrength.displayName)）", "Default (\(defaultStrength.displayName))")
    }

    private var defaultLanguageName: String {
        L("默认（\(Self.languageName(settings.sttLanguage))）", "Default (\(Self.languageName(settings.sttLanguage)))")
    }

    /// The layout this app gets when its profile leaves it on Default: its built-in one, or the prompt's own.
    private var defaultLayoutName: String {
        let builtIn = Self.layoutName(TextLayout.builtIn(for: profile.app) ?? .natural)
        return L("默认（\(builtIn)）", "Default (\(builtIn))")
    }

    /// Whether this app's dictations are cleaned up.
    private var cleansUp: Bool { (current.strength ?? defaultStrength) != .off }

    /// On, off, or the global setting (named with its current value).
    static func overrideName(_ value: Bool?, global: Bool) -> String {
        switch value {
        case .some(true): return L("开", "On")
        case .some(false): return L("关", "Off")
        case .none: return global ? L("默认（开）", "Default (on)") : L("默认（关）", "Default (off)")
        }
    }

    /// A layout's name in the pop-up and the row's summary.
    static func layoutName(_ layout: TextLayout) -> String {
        switch layout {
        case .natural: return L("自然", "Natural")
        case .chat: return L("聊天", "Chat")
        case .structured: return L("轻结构", "Light structure")
        case .email: return L("邮件", "Email")
        }
    }

    /// A layout's glyph in the pop-up's menu, as Windows' (a paragraph, a speech bubble, a list, an envelope).
    static func layoutSymbol(_ layout: TextLayout) -> String {
        switch layout {
        case .natural: return "text.alignleft"
        case .chat: return "bubble.left"
        case .structured: return "list.bullet"
        case .email: return "envelope"
        }
    }

    static var layoutHelp: String {
        L("整理后的文字怎么分段、要不要列表。聊天：一整段，不列表，句尾不加句号。自然：短的不分段，明确列举三项以上才列表。轻结构（写给 AI 的提示词、文档）：更积极地分段，两项以上的并列就列表。邮件：说了称呼和落款就各占一行。只改排版，不改你说的话。常见的聊天、AI、邮件应用默认就用对应的排版。",
          "How the cleaned-up text is laid out. Chat: one block, no lists, no full stop at the end. Natural: short text stays one paragraph, a list only for three or more items you enumerate. Light structure (prompts for an AI, documents): more paragraphs, and a list for two or more parallel items. Email: a greeting and sign-off you dictate go on lines of their own. Only the layout changes, never your words. Common chat, AI and mail apps use their layout by default.")
    }

    /// A spoken-language code as a sentence, a summary or a closed pop-up names it, in the UI language (WO-120, WO-111's
    /// rule): "英语" in Chinese, "Englisch" in German, from WO-111's table (`TranslationLanguage.localizedName(in:)`).
    /// Chinese is the spoken language, not the written "Simplified Chinese". "" is auto-detect. As Windows'
    /// `AppProfileFold.LanguageName`.
    static func languageName(_ code: String) -> String {
        if code.isEmpty { return L("自动检测", "Auto-detect") }
        guard let language = AppLanguage(rawValue: code), language != .system else { return code }
        if language == .zh { return L("中文", "Chinese") }
        return TranslationLanguage(rawValue: code)?.localizedName() ?? language.nativeName
    }

    /// A spoken-language code as a pop-up's list names it: in its own name ("English", "中文"); "" is auto-detect.
    static func nativeLanguageName(_ code: String) -> String {
        if code.isEmpty { return L("自动检测", "Auto-detect") }
        guard let language = AppLanguage(rawValue: code), language != .system else { return code }
        return language == .zh ? "中文" : language.nativeName
    }
}

private enum AppFoldMetrics {
    /// The clean-up preferences' field: as tall as its text, from one line to four (WO-173: an open app fits in one look);
    /// `preferencesHeight` where it can't be measured.
    static let preferencesHeight: CGFloat = 76
    static let preferencesLines = 1...4
}

/// The recommended settings for common apps: a switch, and the apps they cover by kind with the strength each kind gets,
/// shown whether it's on or off, so it's plain which apps a profile of their own would override.
private struct RecommendedAppsSection: View {
    @ObservedObject var settings: AppSettings

    var body: some View {
        CardSection(title: L("推荐设置", "Recommended settings")) {
            // The rows under it say what each kind gets, so the switch needs no line of its own (WO-34).
            CardRow(icon: "slider.horizontal.3", title: L("常用应用的推荐设置", "Recommended settings for common apps"),
                    help: L("下面这些常用应用自动用推荐的整理强度。只改整理强度，不会自动回车，也不改说话语言；文字整理关闭时不起作用。给某个应用添加配置并设了整理强度，就按你的配置来。",
                            "These common apps get the recommended clean-up strength. Only the strength changes, never Return or the spoken language, and nothing while clean-up is off. An app's own profile with a strength set wins."),
                    isOn: $settings.recommendedAppSettings)
            ForEach(AppCategory.allCases) { kind in
                CardDivider()
                // The first few apps on one line and how many more, the whole list in the tooltip (round-9b judge: it
                // wrapped to three lines).
                CardRow(icon: Self.symbol(kind), title: kind.displayName, subtitle: Self.shortNames(kind)) {
                    Text(kind.strength.displayName).foregroundStyle(Sheet.secondary)
                }
                .help(Self.names(kind))
                .opacity(settings.recommendedAppSettings ? 1 : 0.5)
            }
        }
    }

    /// A kind's icon, as Windows' glyph for it: a speech bubble, a paper plane, code.
    static func symbol(_ kind: AppCategory) -> String {
        switch kind {
        case .chat: return "bubble.left"
        case .email: return "paperplane"
        case .code: return "chevron.left.forwardslash.chevron.right"
        }
    }

    /// The Mac apps of this kind the table covers.
    static func names(_ kind: AppCategory) -> String {
        apps(kind).joined(separator: ", ")
    }

    /// The first three of them and how many more ("Slack, WeChat, QQ +11"), as Windows'.
    static func shortNames(_ kind: AppCategory) -> String {
        let all = apps(kind)
        let shown = all.prefix(shortCount).joined(separator: ", ")
        return all.count > shortCount ? "\(shown) +\(all.count - shortCount)" : shown
    }

    private static let shortCount = 3

    private static func apps(_ kind: AppCategory) -> [String] {
        RecommendedApps.all.filter { $0.category == kind && !$0.mac.isEmpty }.map(\.displayName)
    }
}

