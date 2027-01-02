// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import Combine
import SwiftUI
import TypelessCore

/// The Scratchpad's notes on disk (`scratchpad.json` in the data folder, see `Scratchpad`). Typing is saved a second
/// after it stops, everything else at once; the file is written off the main thread, in order (`AppDataWrites`). Main
/// thread only.
@MainActor
final class ScratchpadStore: ObservableObject {
    static let shared = ScratchpadStore(file: AppPaths.support.appendingPathComponent("scratchpad.json"))

    @Published private(set) var notes: Scratchpad
    /// nil for the snapshots' sample notes, which are never saved.
    private let file: URL?
    private var saveTimer: Timer?

    init(file: URL?, notes: Scratchpad? = nil) {
        self.file = file
        self.notes = notes ?? file.map { Scratchpad.load(from: $0) } ?? Scratchpad()
    }

    /// A few notes for the UI snapshots (the user's own words, so not translated; the same on Windows).
    static func sample() -> ScratchpadStore {
        let now = Date()
        var notes = Scratchpad()
        let first = notes.add(now: now.addingTimeInterval(-86_400 * 3))
        notes.setText("Launch review on Thursday\n- Check the demo setup\n- Draft the release notes",
                      of: first.id, now: now.addingTimeInterval(-86_400 * 2))
        let second = notes.add(now: now.addingTimeInterval(-3_600))
        notes.setText("Call Sam back about the contract.", of: second.id, now: now.addingTimeInterval(-3_600))
        notes.capture("Send the weekly update to the team and mention the new launch date.",
                      day: CalendarDay(now).key, now: now.addingTimeInterval(-600))
        return ScratchpadStore(file: nil, notes: notes)
    }

    /// What the picture of the search types (WO-185).
    static let sampleQuery = "launch"

    /// Twelve notes in every day group for the picture of the search (WO-185; the same on Windows): `sampleQuery` is in a
    /// title, at a title's end, on a second line and on a third one.
    static func sampleToSearch() -> ScratchpadStore {
        let now = Date()
        let midnight = Calendar.current.startOfDay(for: now)
        func today(minutesAgo: Double) -> Date { now.addingTimeInterval(-minutesAgo * 60) }
        func hoursBefore(_ hours: Double) -> Date { midnight.addingTimeInterval(-hours * 3_600) }
        func daysBefore(_ days: Double) -> Date { midnight.addingTimeInterval(-days * 86_400) }
        let texts: [(modified: Date, text: String)] = [
            (today(minutesAgo: 1), "Send the weekly update to the team and mention the new launch date."),
            (today(minutesAgo: 2), "Call Sam back about the contract."),
            (hoursBefore(6), "Questions for the design review\n- Which colors in dark mode?\n- Do we keep the old icon for the launch?"),
            (hoursBefore(9), "Groceries\nMilk, eggs, coffee"),
            (hoursBefore(12), "Ideas for the offsite\nA walk along the river, then lunch"),
            (daysBefore(2), "Launch review on Thursday\n- Check the demo setup\n- Draft the release notes"),
            (daysBefore(3), "Books to read\nThe one Anna talked about"),
            (daysBefore(4), "Flight on Monday\nLeaves at 9:40, window seat"),
            (daysBefore(5), "Feedback from Anna\nShe likes the new guide.\nWould move the launch to spring."),
            (daysBefore(12), "Standup\nWaiting for the new laptops"),
            (daysBefore(20), "Press list\nAsk Tom who writes about launches in Berlin"),
            (daysBefore(40), "Gift ideas\nA good pen"),
        ]
        return ScratchpadStore(file: nil, notes: Scratchpad(entries: texts.enumerated().map { i, item in
            ScratchpadNote(id: "sample\(i)", text: item.text, created: item.modified, modified: item.modified)
        }))
    }

    @discardableResult
    func add() -> String {
        let id = notes.add().id
        scheduleSave()
        return id
    }

    func setText(_ text: String, of id: String) {
        guard notes.note(id)?.text != text else { return }
        notes.setText(text, of: id)
        scheduleSave()
    }

    func delete(_ id: String) {
        notes.delete(id)
        save()
    }

    func restore(_ id: String) {
        notes.restore(id)
        save()
    }

    /// Drops the notes left empty, but `id`'s.
    func removeBlank(except id: String?) {
        guard notes.entries.contains(where: { $0.isBlank && $0.id != id }) else { return }
        notes.removeBlank(except: id)
    }

    /// A dictation that had nowhere to go, added to today's note (see `Scratchpad.capture`) and saved at once.
    func capture(_ text: String) {
        notes.capture(text, day: CalendarDay(Date()).key)
        save()
    }

    private func scheduleSave() {
        saveTimer?.invalidate()
        saveTimer = Timer.scheduledTimer(withTimeInterval: 1, repeats: false) { [weak self] _ in
            MainActor.assumeIsolated { self?.save() }
        }
    }

    /// Writes what's there now (in the background; `flush` waits for it).
    func save() {
        saveTimer?.invalidate()
        saveTimer = nil
        guard let file else { return }
        // Not readable at launch: read now, or what was added since would be gone when the app quits.
        if notes.isUnreadable { notes.joinSaved(at: file) }
        guard !notes.isUnreadable, let data = notes.jsonData() else { return }
        AppDataWrites.queue.enqueue(data, to: file)
    }

    /// Saves, and waits until it's on disk: on quit.
    func flush() {
        if saveTimer != nil || (notes.isUnreadable && !notes.entries.isEmpty) { save() }
        AppDataWrites.queue.flush()
    }
}

/// What the Scratchpad window shows: the selected note, the editor (for dictation to go into), and the note just
/// deleted, which Undo brings back.
@MainActor
final class ScratchpadModel: ObservableObject {
    @Published var selection: String?
    @Published var deletedID: String?
    /// What's typed in the search field; only the notes that hold it are listed.
    @Published var query = ""
    /// ⌘F brought the search field up, though there are few notes.
    @Published private(set) var searching = false
    /// Goes up when ⌘F asks for the search field: it takes the keyboard.
    @Published private(set) var searchRequest = 0
    private var search = ScratchpadSearch()
    /// The last search, its notes and what it found: a body asks again on every change of anything it shows.
    private var searched: (query: String, notes: [ScratchpadNote], hits: [ScratchpadSearch.Hit]?)?
    /// The editor's text view, while the window has one.
    weak var textView: NSTextView?
    /// Set when the window opens: the editor takes keyboard focus as soon as it's there.
    var wantsFocus = false

    /// What the search found in `notes`; nil while nothing is typed.
    func hits(in notes: [ScratchpadNote]) -> [ScratchpadSearch.Hit]? {
        if let searched, searched.query == query, searched.notes == notes { return searched.hits }
        let hits = search.hits(query, in: notes)
        searched = (query, notes, hits)
        return hits
    }

    /// The notes the list shows: all of them, or what the search found.
    func listed(_ store: ScratchpadStore) -> [ScratchpadNote] {
        let notes = store.notes.notes
        return hits(in: notes)?.map(\.note) ?? notes
    }

    /// The search field stands over the list from eight notes on (`ScratchpadSearch.fieldFrom`), or once ⌘F asked for it.
    func showsSearch(over store: ScratchpadStore) -> Bool {
        searching || !query.isEmpty || store.notes.notes.count >= ScratchpadSearch.fieldFrom
    }

    /// ⌘F.
    func startSearch() {
        searching = true
        searchRequest += 1
    }

    /// Every note listed again, and a field only ⌘F brought up gone.
    func endSearch() {
        query = ""
        searching = false
    }

    /// A new note, listed (so out of any search), the cursor in it.
    func startNote(in store: ScratchpadStore) {
        deletedID = nil
        endSearch()
        selection = store.add()
        focusEditor()
    }

    /// Gives the editor keyboard focus, with the cursor at the end of the note.
    func focusEditor() {
        guard let textView, let window = textView.window else {
            wantsFocus = true
            return
        }
        wantsFocus = false
        window.makeFirstResponder(textView)
        let end = (textView.string as NSString).length
        textView.setSelectedRange(NSRange(location: end, length: 0))
        textView.scrollRangeToVisible(NSRange(location: end, length: 0))
    }
}

/// Opens the Scratchpad: a window of plain-text notes to dictate into when there's no text field to dictate into, and
/// where dictations with nowhere to go are kept (see `ScratchpadCapture`). Closing it keeps it for next time.
@MainActor
final class ScratchpadWindowController: NSObject, NSWindowDelegate {
    static let shared = ScratchpadWindowController(store: .shared)

    let store: ScratchpadStore
    let model = ScratchpadModel()
    private var window: NSWindow?

    init(store: ScratchpadStore) {
        self.store = store
    }

    /// Brings the window up. Opened anew, it starts a fresh note at the top (unless the newest one is still empty), with
    /// the cursor in it, ready to dictate.
    func show() {
        let wasOpen = window?.isVisible == true
        makeWindowIfNeeded()
        if !wasOpen {
            model.deletedID = nil
            model.endSearch()
            if let newest = store.notes.notes.first, newest.isBlank {
                model.selection = newest.id
            } else {
                model.selection = store.add()
            }
        }
        NSApp.activate(ignoringOtherApps: true)
        window?.makeKeyAndOrderFront(nil)
        model.focusEditor()
    }

    /// Brings the window up on a new note holding `text` (an answer to a question asked by voice, WO-75), the cursor at
    /// its end. The note is saved at once.
    func show(note text: String) {
        makeWindowIfNeeded()
        let id = store.add()
        store.setText(text, of: id)
        store.save()
        model.deletedID = nil
        model.endSearch()
        model.selection = id
        NSApp.activate(ignoringOtherApps: true)
        window?.makeKeyAndOrderFront(nil)
        model.focusEditor()
    }

    private func makeWindowIfNeeded() {
        guard window == nil else { return }
        let window = Self.makeWindow(store: store, model: model)
        window.delegate = self
        if !window.setFrameUsingName(Self.frameName) { window.center() }
        window.setFrameAutosaveName(Self.frameName)
        self.window = window
    }

    private static let frameName = "Scratchpad"

    /// ⌘F: the Edit menu's Find…, sent to the key window's delegate (as the settings window takes it).
    @objc func focusSettingsSearch(_ sender: Any?) {
        model.startSearch()
    }

    func windowWillClose(_ notification: Notification) {
        store.removeBlank(except: nil)
        store.save()
        model.deletedID = nil
        // Back to the app that was in front before, unless another of this app's windows is still open.
        let others = NSApp.windows.contains { $0 !== window && $0.isVisible && $0.canBecomeMain }
        if !others { NSApp.hide(nil) }
    }

    /// The editor, while dictation should go into it: this app in front, the Scratchpad its key window, the cursor in it.
    private var focusedEditor: NSTextView? {
        guard NSApp.isActive, let window, window.isKeyWindow, let textView = model.textView,
              window.firstResponder === textView else { return nil }
        return textView
    }

    /// Types `text` at the editor's cursor (over a selection), as one change Undo takes back, when the cursor is in the
    /// editor. Nothing goes through the clipboard: a paste into this app's own window would only be slower and less sure.
    /// With `fit`, the spacing and capitals are fitted to the text either side, as for a paste (see InsertionJoiner).
    /// False when the editor doesn't have the cursor.
    func insert(_ text: String, fit: Bool, vocabulary: [String]) -> Bool {
        guard let textView = focusedEditor else { return false }
        let range = textView.selectedRange()
        var inserted = text
        if fit {
            let string = textView.string
            let start = String.Index(utf16Offset: range.location, in: string)
            let end = String.Index(utf16Offset: range.location + range.length, in: string)
            inserted = InsertionJoiner.fit(text, before: String(string[..<start].suffix(12)),
                                           after: String(string[end...].prefix(8)),
                                           vocabulary: vocabulary, isCommonWord: EditWatcher.isCommonWord).text
        }
        textView.breakUndoCoalescing()
        textView.insertText(inserted, replacementRange: range)
        textView.breakUndoCoalescing()
        textView.scrollRangeToVisible(textView.selectedRange())
        return true
    }

    static func makeWindow(store: ScratchpadStore, model: ScratchpadModel) -> NSWindow {
        let split = NSSplitViewController()
        let sidebarHost = NSHostingController(rootView: ScratchpadSidebar(store: store, model: model))
        let detailHost = NSHostingController(rootView: ScratchpadDetail(store: store, model: model))
        sidebarHost.sizingOptions = []
        detailHost.sizingOptions = []
        let sidebar = NSSplitViewItem(sidebarWithViewController: sidebarHost)
        // 256 (round 9 §4.12's 240, WO-122), the system's glass sidebar, to the window's top (the toolbar's tracking
        // separator).
        sidebar.minimumThickness = ScratchpadMetrics.sidebar
        sidebar.maximumThickness = 320
        sidebar.canCollapse = false
        sidebar.allowsFullHeightLayout = true
        let detail = NSSplitViewItem(viewController: detailHost)
        detail.minimumThickness = 360
        split.addSplitViewItem(sidebar)
        split.addSplitViewItem(detail)

        let window = ScratchpadNSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 780, height: 520),
            styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
            backing: .buffered,
            defer: false
        )
        window.titlebarAppearsTransparent = true
        // The window's name over "Edited 3:04 AM" (the subtitle), in the toolbar after the sidebar (round 9 §4.12).
        window.titleVisibility = .visible
        window.title = L("草稿本", "Scratchpad")
        // New note over the sidebar, Copy and Delete at the trailing edge: the toolbar's own buttons (Liquid Glass on
        // macOS 26), in place of the sidebar's "+" and the editor's header icons.
        let toolbar = ScratchpadToolbar(store: store, model: model, window: window)
        window.toolbarController = toolbar
        window.toolbar = toolbar.make()
        window.toolbarStyle = .unified
        window.contentViewController = split
        window.setContentSize(NSSize(width: 780, height: 520))
        // The sidebar's least and the editor's least side by side (WO-122: 256 + 360).
        window.contentMinSize = NSSize(width: ScratchpadMetrics.sidebar + 360, height: 360)
        window.isReleasedWhenClosed = false
        return window
    }
}

/// The notes, the last edited first, each titled by its first line.
struct ScratchpadSidebar: View {
    @ObservedObject var store: ScratchpadStore
    @ObservedObject var model: ScratchpadModel
    @AppStorage(AppLanguage.defaultsKey) private var appLanguage: AppLanguage = .system

    /// The keyboard is in the search field, or in the list.
    @FocusState private var searchFocused: Bool
    @FocusState private var listFocused: Bool

    var body: some View {
        VStack(spacing: 0) {
            if model.showsSearch(over: store) { searchField }
            list
        }
        .id(appLanguage)
        // Moving on from a note never typed in drops it.
        .onChange(of: model.selection) { _, selection in
            store.removeBlank(except: selection)
        }
        // On the next turn: the field may only just be coming up.
        .onChange(of: model.searchRequest) { DispatchQueue.main.async { searchFocused = true } }
        // ⌘N, now that New note is a toolbar button (toolbar items take no key equivalents): a button that isn't drawn.
        .background {
            Button(L("新建笔记", "New note")) { model.startNote(in: store) }
                .keyboardShortcut("n")
                .opacity(0)
                .frame(width: 0, height: 0)
                .accessibilityHidden(true)
        }
        .safeAreaInset(edge: .bottom, spacing: 0) { undoBar }
    }

    /// Rows as buttons, so the app draws the selection; ↑ and ↓ move it while the list has the focus, and VoiceOver
    /// hears the selected note as selected.
    private var list: some View {
        let hits = model.hits(in: store.notes.notes)
        let lines = Dictionary((hits ?? []).map { ($0.note.id, $0.line) }, uniquingKeysWith: { first, _ in first })
        return List {
            if let hits, hits.isEmpty { noMatch }
            // Day groups, as History's (round 9 §4.12): Today, Yesterday, Previous 7 days, Earlier (WO-185).
            ForEach(Scratchpad.groups(model.listed(store))) { group in
                Section {
                    ForEach(group.notes) { note in
                        row(note, in: group.day, match: lines[note.id] ?? nil, selected: note.id == model.selection)
                    }
                } header: {
                    // A day's name, small and ink, on the titles' edge, as History's. The system's own section gap is over it.
                    Text(group.day.title)
                        .font(TextStyle.detail.font().weight(.semibold))
                        .foregroundStyle(Sheet.primary)
                        .padding(.leading, 2)
                        .padding(.top, Space.xs)
                        .padding(.bottom, Space.s)
                }
            }
        }
        .listStyle(.sidebar)
        .focusable()
        .focusEffectDisabled()
        .focused($listFocused)
        .onMoveCommand { direction in move(direction) }
    }

    /// Over the list (WO-185): the notes that hold what's typed, as it's typed. Esc clears it, then goes back to the
    /// note; ↓ and Return go into the list.
    private var searchField: some View {
        HStack(spacing: Space.s) {
            Image(systemName: "magnifyingglass").foregroundStyle(Sheet.secondary).accessibilityHidden(true)
            TextField("", text: $model.query)
                .fieldPrompt(L("搜索笔记", "Search notes"), isEmpty: model.query.isEmpty, isLabel: true)
                .textFieldStyle(.plain)
                .focused($searchFocused)
                .onExitCommand { leaveSearch() }
                .onKeyPress(.downArrow, phases: .down) { _ in
                    enterList()
                    return .handled
                }
                .onSubmit { enterList() }
            if !model.query.isEmpty {
                Button { model.query = "" } label: { Image(systemName: "xmark.circle.fill") }
                    .buttonStyle(.plain)
                    .foregroundStyle(.tertiary)
                    .accessibilityLabel(L("清除", "Clear"))
            }
        }
        .font(TextStyle.body.font())
        .padding(.horizontal, Space.s)
        .frame(height: Sheet.controlHeight)
        .background(RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous).fill(Brand.selection))
        .padding(.horizontal, 10) // spacing-exempt: on the selection's edges (DESIGN.md, Scratchpad)
        .padding(.vertical, Space.s)
    }

    private var noMatch: some View {
        Text(L("没有符合「\(model.query)」的笔记", "No notes match “\(model.query)”"))
            .textStyle(.caption)
            .foregroundStyle(Sheet.secondary)
            .fixedSize(horizontal: false, vertical: true)
            .padding(.vertical, Space.xs)
    }

    @ViewBuilder private var undoBar: some View {
        if let deleted = model.deletedID {
            HStack(spacing: 8) {
                Text(L("笔记已删除", "Note deleted")).textStyle(.caption).foregroundStyle(Sheet.secondary)
                Spacer()
                Button(L("撤销", "Undo")) {
                    store.restore(deleted)
                    // Listed again, whatever is being searched for.
                    model.endSearch()
                    model.selection = deleted
                    model.deletedID = nil
                }
                .controlSize(.small)
            }
            .padding(.horizontal, 16)
            .padding(.vertical, Space.s)
        }
    }

    /// Esc: what's typed goes first, then the field gives the keyboard back to the note (and goes, if ⌘F brought it up).
    private func leaveSearch() {
        guard model.query.isEmpty else {
            model.query = ""
            return
        }
        model.endSearch()
        model.focusEditor()
    }

    /// ↓ and Return: the keyboard goes to the list, on the first note found unless the one shown is there.
    private func enterList() {
        let notes = model.listed(store)
        guard let first = notes.first else { return }
        if !notes.contains(where: { $0.id == model.selection }) { model.selection = first.id }
        listFocused = true
    }

    /// A note in the list, at least 56 tall (round 9 §4.12): its first line on up to two lines, semibold only while it's
    /// the selected one; under it when it was last edited (`stamp`) and the first words of its next line, or of the line a
    /// search found (`match`), in `caption`. What's typed in the search is heavier in both. The selected one is drawn
    /// as the settings sidebar draws its page (WO-17): a pill of radius 8, 10 pt in from the row's edges and the row's
    /// full height, behind the title in the text colour.
    private func row(_ note: ScratchpadNote, in day: ScratchpadDay, match: String?, selected: Bool) -> some View {
        // The selected title stays in the text colour, like the other rows' (ink is a shade lighter in dark mode).
        let titleStyle: AnyShapeStyle = note.isBlank && !selected
            ? AnyShapeStyle(Sheet.secondary) : AnyShapeStyle(HierarchicalShapeStyle.primary)
        let titleSize: TextStyle = selected ? .headline : .body
        let query = model.query
        return Button {
            model.selection = note.id
        } label: {
            VStack(alignment: .leading, spacing: 2) {
                (note.isBlank ? Text(L("新笔记", "New note")) : Text(note.title, found: query, heavy: TextStyle.headline.font()))
                    .textStyle(titleSize)
                    .foregroundStyle(titleStyle)
                    // Up to two lines, the row growing with them (WO-70): a note's title is all there is to find it by.
                    // It's the note's whole first line, which can be a paragraph, so past two lines it's meant to be
                    // cut: a preview, listed apart in trimmed.txt (WO-91), as on Windows.
                    .lineLimit(2)
                    .fixedSize(horizontal: false, vertical: true)
                    .fitProbe(note.isBlank ? L("新笔记", "New note") : note.title, titleSize, expected: true)
                HStack(spacing: Space.s) {
                    Text(Self.stamp(note.modified, in: day))
                        .textStyle(.caption)
                        .foregroundStyle(Sheet.secondary)
                        .fixedSize()
                    if let preview = match.map(ScratchpadPreview.withoutListMarker) ?? ScratchpadPreview.of(note.text) {
                        Text(preview, found: query, heavy: TextStyle.caption.font().weight(.semibold))
                            .textStyle(.caption)
                            .foregroundStyle(Sheet.secondary)
                            .lineLimit(1)
                            // The note's next line, at most 80 characters: meant to be cut (WO-72).
                            .fitProbe(preview, .caption, expected: true)
                    }
                }
            }
            .padding(.vertical, Space.xs)
            .frame(maxWidth: .infinity, minHeight: ScratchpadMetrics.row - 2 * Space.xs, alignment: .leading)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .listRowBackground(
            RoundedRectangle(cornerRadius: 8, style: .continuous)
                // The soft selection, as the settings sidebar's (this one is glass too), whether or not the list has the focus: the
                // system's own would be the accent, a near-black slab with white text.
                .fill(selected ? Brand.selection : Color.clear)
                .padding(.horizontal, 10) // spacing-exempt: the settings sidebar's selection inset (DESIGN.md, Scratchpad)
        )
        .accessibilityAddTraits(selected ? .isSelected : [])
    }

    /// When a note was last edited, as short as its day group lets it be: the time under Today and Yesterday, else the
    /// date, with its year only where that's another ("5:28 PM", "Dec 30", "Nov 4, 2025"). The window's subtitle says the
    /// time too.
    private static func stamp(_ modified: Date, in day: ScratchpadDay) -> String {
        switch day {
        case .today, .yesterday: return modified.appFormatted(time: .shortened)
        case .week: return modified.formatted(.dateTime.month(.abbreviated).day().locale(.app))
        case .earlier: return RecentStamp.text(of: modified)
        }
    }

    /// ↑ and ↓ move the selection to the note above or below, among those listed.
    private func move(_ direction: MoveCommandDirection) {
        let notes = model.listed(store)
        guard !notes.isEmpty else { return }
        let index = notes.firstIndex { $0.id == model.selection }
        switch direction {
        case .up: model.selection = notes[max(0, (index ?? 0) - 1)].id
        case .down: model.selection = notes[min(notes.count - 1, (index ?? -1) + 1)].id
        default: break
        }
    }
}

/// The selected note's editor, or New Note when there's none.
struct ScratchpadDetail: View {
    @ObservedObject var store: ScratchpadStore
    @ObservedObject var model: ScratchpadModel
    @AppStorage(AppLanguage.defaultsKey) private var appLanguage: AppLanguage = .system

    var body: some View {
        Group {
            if let id = model.selection, let note = store.notes.note(id), note.deleted == nil {
                // The note on white paper, as History's entry, the text under the toolbar's title on one edge with it and 24
                // from the top; when it was edited is the window's subtitle and Copy and Delete are in the toolbar (round 9
                // §4.12).
                ScratchpadEditor(noteID: note.id, text: note.text, store: store, model: model)
                    .overlay(alignment: .topLeading) {
                        if note.text.isEmpty {
                            // Where the cursor is.
                            Text(L("按住 \(AppSettings.shared.hotkey.displayName) 听写",
                                   "Hold \(AppSettings.shared.hotkey.displayName) to dictate"))
                                .textStyle(.reading)
                                .foregroundStyle(.tertiary)
                                .padding(.leading, ScratchpadEditor.margin)
                                .padding(.top, ScratchpadEditor.top)
                                .allowsHitTesting(false)
                                .accessibilityHidden(true)
                        }
                    }
                    .background(Sheet.panel)
            } else {
                // No note: two lines from one left edge in the middle of the paper, as History's empty page.
                VStack(alignment: .leading, spacing: Space.m) {
                    Text(L("没有选中的笔记", "No note selected")).textStyle(.body).foregroundStyle(Sheet.secondary)
                    Button { model.startNote(in: store) } label: {
                        Label(L("新建笔记", "New note"), systemImage: "square.and.pencil")
                    }
                    .buttonStyle(SheetButtonStyle())
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .background(Sheet.panel)
            }
        }
        .id(appLanguage)
    }
}

/// The note's text in a plain-text `NSTextView`: undo, spelling and input methods as in any Mac text view, and a cursor
/// dictation can type at (see `ScratchpadWindowController.insert`).
struct ScratchpadEditor: NSViewRepresentable {
    let noteID: String
    let text: String
    let store: ScratchpadStore
    let model: ScratchpadModel

    func makeCoordinator() -> Coordinator { Coordinator() }

    func makeNSView(context: Context) -> NSScrollView {
        let scroll = NSTextView.scrollableTextView()
        scroll.drawsBackground = false
        let textView = scroll.documentView as! NSTextView
        textView.isRichText = false
        textView.importsGraphics = false
        textView.allowsUndo = true
        textView.drawsBackground = false
        Self.applyReadingStyle(to: textView)
        textView.textContainerInset = NSSize(width: Self.margin, height: Self.top)
        // The margin is the whole of it: without the 5 pt the text view adds to each line, the text stands on the title's edge.
        textView.textContainer?.lineFragmentPadding = 0
        // The text in a column of at most 720 from that edge, whatever the pane's width; the scroll bar stays at the pane's edge.
        textView.postsFrameChangedNotifications = true
        NotificationCenter.default.addObserver(context.coordinator, selector: #selector(Coordinator.frameDidChange(_:)),
                                               name: NSView.frameDidChangeNotification, object: textView)
        textView.delegate = context.coordinator
        textView.string = text
        Self.applyReadingStyle(to: textView)
        textView.setAccessibilityLabel(L("笔记", "Note"))
        context.coordinator.noteID = noteID
        context.coordinator.store = store
        model.textView = textView
        if model.wantsFocus { DispatchQueue.main.async { model.focusEditor() } }
        return scroll
    }

    func updateNSView(_ scroll: NSScrollView, context: Context) {
        guard let textView = scroll.documentView as? NSTextView else { return }
        model.textView = textView
        if context.coordinator.noteID != noteID {
            // Another note: its own text, its own undo.
            context.coordinator.noteID = noteID
            textView.string = text
            Self.applyReadingStyle(to: textView)
            textView.undoManager?.removeAllActions()
            textView.setSelectedRange(NSRange(location: (text as NSString).length, length: 0))
        } else if textView.string != text, !textView.hasMarkedText() {
            // Changed from elsewhere (a dictation with nowhere to go, added to this note): the cursor stays put.
            let selection = textView.selectedRange()
            textView.string = text
            Self.applyReadingStyle(to: textView)
            textView.undoManager?.removeAllActions()
            textView.setSelectedRange(NSRange(location: min(selection.location, (text as NSString).length), length: 0))
        }
        if model.wantsFocus { DispatchQueue.main.async { model.focusEditor() } }
    }

    /// The text's margin: where the toolbar puts the window's title over it, 20 in from the sidebar. And its inset from the
    /// top (24).
    static let margin: CGFloat = 20
    static let top: CGFloat = Space.xl

    /// The space between the editor's lines: `TextStyle.reading`'s 6 pt, as SwiftUI's `.lineSpacing(6)` gives a `Text`.
    static let readingLineSpacing: CGFloat = 6

    /// The reading style on the editor: `TextStyle.reading`'s 15 pt with 6 pt between lines, on the text there and on
    /// what's typed or dictated next. Setting `string` keeps neither, so it's applied again after each. In a pane wider
    /// than the column its lines end at the column's width, so the text stays under the title rather than in the middle.
    static func applyReadingStyle(to textView: NSTextView) {
        let font = NSFont.systemFont(ofSize: TextStyle.reading.size)
        let paragraph = NSMutableParagraphStyle()
        paragraph.lineSpacing = readingLineSpacing
        paragraph.tailIndent = lineEnd(in: textView)
        textView.font = font
        textView.defaultParagraphStyle = paragraph
        textView.typingAttributes[.font] = font
        textView.typingAttributes[.paragraphStyle] = paragraph
        if let storage = textView.textStorage, storage.length > 0 {
            storage.beginEditing()
            storage.addAttributes([.font: font, .paragraphStyle: paragraph], range: NSRange(location: 0, length: storage.length))
            storage.endEditing()
        }
    }

    /// Where a line ends, from its start: at the column's width (`WindowLayout.scratchpadColumn`) where there's more room
    /// than that; 0, the text view's own edge, where there isn't.
    static func lineEnd(in textView: NSTextView) -> CGFloat {
        let column = CGFloat(WindowLayout.scratchpadColumn)
        return textView.frame.width - 2 * margin > column ? column : 0
    }

    @MainActor
    final class Coordinator: NSObject, NSTextViewDelegate {
        var noteID = ""
        weak var store: ScratchpadStore?

        @objc func frameDidChange(_ notification: Notification) {
            guard let textView = notification.object as? NSTextView else { return }
            // Only as the pane gets wider or narrower than the column: every other width wraps by itself.
            guard textView.defaultParagraphStyle?.tailIndent != ScratchpadEditor.lineEnd(in: textView) else { return }
            ScratchpadEditor.applyReadingStyle(to: textView)
        }

        func textDidChange(_ notification: Notification) {
            guard let textView = notification.object as? NSTextView else { return }
            store?.setText(textView.string, of: noteID)
        }
    }
}

/// The Scratchpad's sizes (round 9 §4.12).
enum ScratchpadMetrics {
    /// The sidebar's width (round 9 §4.12's 240). WO-122: a note's title wraps at the row's whole width less its padding,
    /// and at 240 that was about 199, so "Call Sam back about the contract." (about 210 in headline) took two lines,
    /// "Call Sam back about / the contract.", the system moving "the" down so "contract." wasn't alone. At 256 it's
    /// about 215: one line, as on Windows (also 256).
    static let sidebar: CGFloat = 256
    static let row: CGFloat = 56
}

/// The first words of a note's second line, for its row.
enum ScratchpadPreview {
    /// The note's second line with text in it, trimmed, without a list's marker ("- ", "* ", "• ", "1. ") and at most 80
    /// characters; nil when it has only one.
    static func of(_ text: String) -> String? {
        let lines = text.split(whereSeparator: \.isNewline)
            .map { $0.trimmingCharacters(in: .whitespaces) }
            .filter { !$0.isEmpty }
        guard lines.count > 1 else { return nil }
        let line = withoutListMarker(lines[1])
        return line.isEmpty ? nil : String(line.prefix(80))
    }

    /// A line without the list marker it starts with: "-", "*", "•" or a number and "." or ")", then a space (round 9b
    /// judge: "- Check the demo set…"). The same rule on Windows.
    static func withoutListMarker(_ line: String) -> String {
        var rest = Substring(line)
        if let first = rest.first, first == "-" || first == "*" || first == "•" {
            rest = rest.dropFirst()
        } else {
            let digits = rest.prefix(while: { $0.isASCII && $0.isNumber })
            let after = rest.dropFirst(digits.count)
            guard !digits.isEmpty, digits.count <= 3, let mark = after.first, mark == "." || mark == ")" else { return line }
            rest = after.dropFirst()
        }
        // Only a marker with a space after it: "-5 °C" and "3.5 hours" stay as they are.
        guard let space = rest.first, space == " " || space == "\t" else { return line }
        return rest.trimmingCharacters(in: .whitespaces)
    }
}

/// The Scratchpad's window: it keeps its toolbar's delegate, which `NSToolbar` holds only weakly.
final class ScratchpadNSWindow: NSWindow {
    var toolbarController: ScratchpadToolbar?
}

/// The Scratchpad's toolbar (round 9 §4.12): New note over the sidebar, Copy and Delete at the trailing edge, as the
/// toolbar's own bordered buttons (Liquid Glass on macOS 26); and when the note was edited as the window's subtitle.
@MainActor
final class ScratchpadToolbar: NSObject, NSToolbarDelegate, NSToolbarItemValidation {
    private static let newNote = NSToolbarItem.Identifier("scratchpad.new")
    private static let copy = NSToolbarItem.Identifier("scratchpad.copy")
    private static let delete = NSToolbarItem.Identifier("scratchpad.delete")

    private let store: ScratchpadStore
    private let model: ScratchpadModel
    private weak var window: NSWindow?
    private weak var copyItem: NSToolbarItem?
    private var subscriptions = Set<AnyCancellable>()

    init(store: ScratchpadStore, model: ScratchpadModel, window: NSWindow) {
        self.store = store
        self.model = model
        self.window = window
        super.init()
        // The subtitle follows the note shown and its edits; it is set only when its words change (a word more, or a
        // minute later), so the title bar isn't redrawn on every key.
        store.objectWillChange.merge(with: model.objectWillChange)
            .receive(on: RunLoop.main)
            .sink { [weak self] _ in self?.updateSubtitle() }
            .store(in: &subscriptions)
        updateSubtitle()
    }

    func make() -> NSToolbar {
        let toolbar = NSToolbar(identifier: "scratchpad")
        toolbar.delegate = self
        toolbar.allowsUserCustomization = false
        toolbar.displayMode = .iconOnly
        return toolbar
    }

    /// New note at the sidebar's trailing edge, as Notes puts compose (round 9b judge: after the sidebar it stood alone
    /// next to Copy and Delete); the window's name and subtitle after the sidebar; Copy and Delete at the trailing edge.
    func toolbarDefaultItemIdentifiers(_ toolbar: NSToolbar) -> [NSToolbarItem.Identifier] {
        [.flexibleSpace, Self.newNote, .sidebarTrackingSeparator, .flexibleSpace, Self.copy, Self.delete]
    }

    func toolbarAllowedItemIdentifiers(_ toolbar: NSToolbar) -> [NSToolbarItem.Identifier] {
        toolbarDefaultItemIdentifiers(toolbar)
    }

    func toolbar(_ toolbar: NSToolbar, itemForItemIdentifier itemIdentifier: NSToolbarItem.Identifier,
                 willBeInsertedIntoToolbar flag: Bool) -> NSToolbarItem? {
        let item = NSToolbarItem(itemIdentifier: itemIdentifier)
        let title: String
        let symbol: String
        switch itemIdentifier {
        case Self.newNote:
            title = L("新建笔记", "New note")
            symbol = "square.and.pencil"
            item.action = #selector(newNote(_:))
            item.toolTip = title + " (⌘N)"
        case Self.copy:
            title = L("复制笔记", "Copy note")
            symbol = "doc.on.doc"
            item.action = #selector(copyNote(_:))
            item.toolTip = title
            copyItem = item
        case Self.delete:
            title = L("删除笔记", "Delete note")
            symbol = "trash"
            item.action = #selector(deleteNote(_:))
            item.toolTip = title
        default:
            return nil
        }
        item.label = title
        item.paletteLabel = title
        item.image = NSImage(systemSymbolName: symbol, accessibilityDescription: title)
        item.isBordered = true
        item.target = self
        return item
    }

    /// Copy wants a note with text; Copy and Delete want a note.
    func validateToolbarItem(_ item: NSToolbarItem) -> Bool {
        guard item.itemIdentifier != Self.newNote else { return true }
        guard let id = model.selection, let note = store.notes.note(id), note.deleted == nil else { return false }
        return item.itemIdentifier == Self.copy ? !note.isBlank : true
    }

    @objc private func newNote(_ sender: Any?) {
        model.startNote(in: store)
    }

    /// Copies the note; the button shows a check for a moment.
    @objc private func copyNote(_ sender: Any?) {
        guard let id = model.selection, let note = store.notes.note(id), !note.isBlank else { return }
        TextInserter.copyToClipboard(note.text)
        copyItem?.image = NSImage(systemSymbolName: "checkmark", accessibilityDescription: L("复制笔记", "Copy note"))
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.2) { [weak self] in
            self?.copyItem?.image = NSImage(systemSymbolName: "doc.on.doc", accessibilityDescription: L("复制笔记", "Copy note"))
        }
    }

    /// Takes the note off the list, with Undo under the list to bring it back; the next note down is selected.
    @objc private func deleteNote(_ sender: Any?) {
        guard let id = model.selection, let note = store.notes.note(id) else { return }
        let index = model.listed(store).firstIndex(where: { $0.id == note.id }) ?? 0
        store.delete(note.id)
        let rest = model.listed(store)
        model.selection = rest.isEmpty ? nil : rest[min(index, rest.count - 1)].id
        // An empty note goes without a trace; one with text can be brought back.
        model.deletedID = note.isBlank ? nil : note.id
    }

    /// "Edited 3:04 AM · 128 words" under the window's name while a note is shown (objectWillChange fires before the change, so this
    /// reads on the next turn of the run loop).
    private func updateSubtitle() {
        DispatchQueue.main.async { [weak self] in
            guard let self, let window = self.window else { return }
            var subtitle = ""
            if let id = self.model.selection, let note = self.store.notes.note(id), note.deleted == nil {
                subtitle = L("编辑于 \(note.modified.shortStamp)", "Edited \(note.modified.shortStamp)")
                if let length = note.length { subtitle += " · " + length }
            }
            if window.subtitle != subtitle { window.subtitle = subtitle }
            if window.title != L("草稿本", "Scratchpad") { window.title = L("草稿本", "Scratchpad") }
        }
    }
}
