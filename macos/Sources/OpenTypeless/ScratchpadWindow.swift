// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import SwiftUI
import TypelessCore

/// The Scratchpad's notes on disk (`scratchpad.json` in the data folder, see `Scratchpad`). Typing is saved a second
/// after it stops, everything else at once; the file is written off the main thread, in order. Main thread only.
@MainActor
final class ScratchpadStore: ObservableObject {
    static let shared = ScratchpadStore(file: AppPaths.support.appendingPathComponent("scratchpad.json"))

    @Published private(set) var notes: Scratchpad
    /// nil for the snapshots' sample notes, which are never saved.
    private let file: URL?
    private var saveTimer: Timer?
    private let writer = DispatchQueue(label: "OpenTypeless.scratchpad", qos: .utility)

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
        guard let file, !notes.isUnreadable, let data = notes.jsonData() else { return }
        writer.async { try? data.write(to: file, options: .atomic) }
    }

    /// Saves, and waits until it's on disk: on quit.
    func flush() {
        if saveTimer != nil { save() }
        writer.sync {}
    }
}

/// What the Scratchpad window shows: the selected note, the editor (for dictation to go into), and the note just
/// deleted, which Undo brings back.
@MainActor
final class ScratchpadModel: ObservableObject {
    @Published var selection: String?
    @Published var deletedID: String?
    /// The editor's text view, while the window has one.
    weak var textView: NSTextView?
    /// Set when the window opens: the editor takes keyboard focus as soon as it's there.
    var wantsFocus = false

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
        if window == nil {
            let window = Self.makeWindow(store: store, model: model)
            window.delegate = self
            if !window.setFrameUsingName(Self.frameName) { window.center() }
            window.setFrameAutosaveName(Self.frameName)
            self.window = window
        }
        if !wasOpen {
            model.deletedID = nil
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

    private static let frameName = "Scratchpad"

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
        sidebar.minimumThickness = 220
        sidebar.maximumThickness = 320
        sidebar.canCollapse = false
        let detail = NSSplitViewItem(viewController: detailHost)
        detail.minimumThickness = 360
        split.addSplitViewItem(sidebar)
        split.addSplitViewItem(detail)

        let window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 780, height: 520),
            styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
            backing: .buffered,
            defer: false
        )
        window.titlebarAppearsTransparent = true
        window.titleVisibility = .hidden
        window.title = L("草稿本", "Scratchpad")
        window.toolbar = NSToolbar(identifier: "scratchpad")
        window.toolbarStyle = .unifiedCompact
        window.contentViewController = split
        window.setContentSize(NSSize(width: 780, height: 520))
        window.contentMinSize = NSSize(width: 600, height: 360)
        window.isReleasedWhenClosed = false
        return window
    }
}

/// The notes, the last edited first, each titled by its first line.
struct ScratchpadSidebar: View {
    @ObservedObject var store: ScratchpadStore
    @ObservedObject var model: ScratchpadModel
    @AppStorage(AppLanguage.defaultsKey) private var appLanguage: AppLanguage = .system

    /// The selected note's fill: ink at 8 % in light, white at 16 % in dark (on the dark sidebar's #141414 that comes
    /// out at about 58), the same whether or not the list has focus: the settings sidebar's (WO-17). The system's own
    /// selection would be the accent, a near-black slab with white text.
    private static let selectionFill = Color.dynamic(light: 0x2C2C30, dark: 0xFFFFFF, lightOpacity: 0.08, darkOpacity: 0.16)

    var body: some View {
        // Rows as buttons, so the app draws the selection; ↑ and ↓ move it while the list has the focus, and VoiceOver
        // hears the selected note as selected.
        List {
            ForEach(store.notes.notes) { note in
                row(note, selected: note.id == model.selection)
            }
        }
        .listStyle(.sidebar)
        .focusable()
        .focusEffectDisabled()
        .onMoveCommand { direction in move(direction) }
        .id(appLanguage)
        // Moving on from a note never typed in drops it.
        .onChange(of: model.selection) { _, selection in
            store.removeBlank(except: selection)
        }
        .safeAreaInset(edge: .top, spacing: 0) {
            HStack(spacing: 8) {
                Text(L("草稿本", "Scratchpad")).textStyle(.headline)
                Spacer()
                Button {
                    model.deletedID = nil
                    model.selection = store.add()
                    model.focusEditor()
                } label: {
                    Image(systemName: "square.and.pencil").font(.icon(IconSize.medium))
                }
                .buttonStyle(.borderless)
                .keyboardShortcut("n")
                .help(L("新建笔记", "New Note"))
                .accessibilityLabel(L("新建笔记", "New Note"))
            }
            .padding(.horizontal, 16)
            .padding(.top, 8)
            .padding(.bottom, Space.s)
        }
        .safeAreaInset(edge: .bottom, spacing: 0) {
            if let deleted = model.deletedID {
                HStack(spacing: 8) {
                    Text(L("笔记已删除", "Note deleted")).textStyle(.caption).foregroundStyle(.secondary)
                    Spacer()
                    Button(L("撤销", "Undo")) {
                        store.restore(deleted)
                        model.selection = deleted
                        model.deletedID = nil
                    }
                    .controlSize(.small)
                }
                .padding(.horizontal, 16)
                .padding(.vertical, Space.s)
            }
        }
    }

    /// A note in the list: its first line in `headline`, when it was last edited in `caption`. The selected one is drawn
    /// as the settings sidebar draws its page (WO-17): a pill of radius 8, 10 pt in from the row's edges and the row's
    /// full height, behind the title in the text colour.
    private func row(_ note: ScratchpadNote, selected: Bool) -> some View {
        // The selected title stays in the text colour, like the other rows' (ink is a shade lighter in dark mode).
        let titleStyle: AnyShapeStyle = note.isBlank && !selected
            ? AnyShapeStyle(HierarchicalShapeStyle.secondary) : AnyShapeStyle(HierarchicalShapeStyle.primary)
        return Button {
            model.selection = note.id
        } label: {
            VStack(alignment: .leading, spacing: 2) {
                Text(note.isBlank ? L("新笔记", "New Note") : note.title)
                    .textStyle(.headline)
                    .foregroundStyle(titleStyle)
                    .lineLimit(1)
                Text(note.modified.shortStamp)
                    .textStyle(.caption)
                    .foregroundStyle(.secondary)
            }
            .padding(.vertical, 2)
            .frame(maxWidth: .infinity, alignment: .leading)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .listRowBackground(
            RoundedRectangle(cornerRadius: 8, style: .continuous)
                .fill(selected ? Self.selectionFill : Color.clear)
                .padding(.horizontal, 10) // spacing-exempt: the settings sidebar's selection inset (DESIGN.md, Scratchpad)
        )
        .accessibilityAddTraits(selected ? .isSelected : [])
    }

    /// ↑ and ↓ move the selection to the note above or below.
    private func move(_ direction: MoveCommandDirection) {
        let notes = store.notes.notes
        guard !notes.isEmpty else { return }
        let index = notes.firstIndex { $0.id == model.selection }
        switch direction {
        case .up: model.selection = notes[max(0, (index ?? 0) - 1)].id
        case .down: model.selection = notes[min(notes.count - 1, (index ?? -1) + 1)].id
        default: break
        }
    }
}

/// The selected note: when it was edited, Copy and Delete, and the editor.
struct ScratchpadDetail: View {
    @ObservedObject var store: ScratchpadStore
    @ObservedObject var model: ScratchpadModel
    @AppStorage(AppLanguage.defaultsKey) private var appLanguage: AppLanguage = .system
    @State private var copied = false

    var body: some View {
        Group {
            if let id = model.selection, let note = store.notes.note(id), note.deleted == nil {
                VStack(spacing: 0) {
                    header(note)
                    Divider()
                    ScratchpadEditor(noteID: note.id, text: note.text, store: store, model: model)
                }
            } else {
                VStack(spacing: Space.m) {
                    Image(systemName: "note.text").font(.icon(IconSize.hero)).foregroundStyle(.tertiary)
                    Text(L("没有选中的笔记", "No note selected")).textStyle(.body).foregroundStyle(.secondary)
                    Button(L("新建笔记", "New Note")) {
                        model.selection = store.add()
                        model.focusEditor()
                    }
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            }
        }
        .id(appLanguage)
    }

    private func header(_ note: ScratchpadNote) -> some View {
        HStack(spacing: Space.s) {
            Text(L("编辑于 \(note.modified.shortStamp)", "Edited \(note.modified.shortStamp)"))
                .textStyle(.caption)
                .foregroundStyle(.secondary)
                .help(L("创建于 \(note.created.shortStamp)", "Created \(note.created.shortStamp)"))
            Spacer(minLength: 8)
            Button {
                TextInserter.copyToClipboard(note.text)
                copied = true
                DispatchQueue.main.asyncAfter(deadline: .now() + 1.2) { copied = false }
            } label: {
                Image(systemName: copied ? "checkmark" : "doc.on.doc")
            }
            .buttonStyle(.borderless)
            .disabled(note.isBlank)
            .help(L("复制笔记", "Copy Note"))
            .accessibilityLabel(L("复制笔记", "Copy Note"))
            Button {
                delete(note)
            } label: {
                Image(systemName: "trash")
            }
            .buttonStyle(.borderless)
            .help(L("删除笔记", "Delete Note"))
            .accessibilityLabel(L("删除笔记", "Delete Note"))
        }
        // 20 pt, as the Windows note header: about where the text starts in a narrow pane (the editor's margin and
        // the text view's 5 pt line fragment padding, 19 pt).
        .padding(.horizontal, Space.l + Space.xs)
        .frame(height: 38)
    }

    /// Takes the note off the list, with Undo under the list to bring it back; the next note down is selected.
    private func delete(_ note: ScratchpadNote) {
        let listed = store.notes.notes
        let index = listed.firstIndex(where: { $0.id == note.id }) ?? 0
        store.delete(note.id)
        let rest = store.notes.notes
        model.selection = rest.isEmpty ? nil : rest[min(index, rest.count - 1)].id
        // An empty note goes without a trace; one with text can be brought back.
        model.deletedID = note.isBlank ? nil : note.id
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
        textView.textContainerInset = NSSize(width: Self.margin, height: 12)
        // The text in a column of at most 720, centred: the inset follows the pane's width, the scroll bar stays at
        // the pane's edge.
        textView.postsFrameChangedNotifications = true
        NotificationCenter.default.addObserver(context.coordinator, selector: #selector(Coordinator.frameDidChange(_:)),
                                               name: NSView.frameDidChangeNotification, object: textView)
        Self.centreColumn(of: textView)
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

    /// The text's margin in a pane narrower than the column.
    static let margin: CGFloat = 14

    /// The space between the editor's lines: `TextStyle.reading`'s 6 pt, as SwiftUI's `.lineSpacing(6)` gives a `Text`.
    static let readingLineSpacing: CGFloat = 6

    /// The reading style on the editor: `TextStyle.reading`'s 15 pt with 6 pt between lines, on the text there and on
    /// what's typed or dictated next. Setting `string` keeps neither, so it's applied again after each.
    static func applyReadingStyle(to textView: NSTextView) {
        let font = NSFont.systemFont(ofSize: TextStyle.reading.size)
        let paragraph = NSMutableParagraphStyle()
        paragraph.lineSpacing = readingLineSpacing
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

    /// Sets the horizontal inset so the text is at most `WindowLayout.scratchpadColumn` wide, centred in the text
    /// view's width (the pane's, less the scroll bar), and never closer to its edges than `margin`.
    static func centreColumn(of textView: NSTextView) {
        let inset = CGFloat(WindowLayout.centringInset(paneWidth: textView.frame.width,
                                                       column: WindowLayout.scratchpadColumn, minimum: margin))
        guard abs(textView.textContainerInset.width - inset) >= 0.5 else { return }
        textView.textContainerInset = NSSize(width: inset, height: textView.textContainerInset.height)
    }

    @MainActor
    final class Coordinator: NSObject, NSTextViewDelegate {
        var noteID = ""
        weak var store: ScratchpadStore?

        @objc func frameDidChange(_ notification: Notification) {
            guard let textView = notification.object as? NSTextView else { return }
            ScratchpadEditor.centreColumn(of: textView)
        }

        func textDidChange(_ notification: Notification) {
            guard let textView = notification.object as? NSTextView else { return }
            store?.setText(textView.string, of: noteID)
        }
    }
}
