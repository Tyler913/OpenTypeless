// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import Combine
import SwiftUI
import TypelessCore

// MARK: - Undo, one look and one behaviour (WO-78)

/// How every page says what can be undone (WO-78): one pattern, the verb first, as Windows' `UndoNotes`. Vocabulary &
/// Style, Apps and Providers: "Removed “Neovim”". History: "Deleted dictation", "Deleted 3 dictations". With more than
/// one waiting in a list's foot: "Removed “Neovim” and 2 more". VoiceOver hears the message and "Press ⌘Z to undo".
enum UndoNotes {
    /// "Removed “Neovim”".
    static func removed(_ name: String) -> String {
        L("已移除“\(name)”", "Removed “\(name)”")
    }

    /// "Deleted dictation", or "Deleted 3 dictations" while several can come back.
    static func deletedDictations(_ count: Int) -> String {
        guard count > 1 else { return L("已删除听写", "Deleted dictation") }
        let n = UsageFormat.count(count)
        return L("已删除 \(n) 条听写", "Deleted \(n) dictations")
    }

    /// `message` with how many more wait under it: "Removed “Neovim” and 2 more". Just `message` with none.
    static func message(_ message: String, more: Int) -> String {
        guard more > 0 else { return message }
        let n = UsageFormat.count(more)
        return L("\(message)，另有 \(n) 项", "\(message) and \(n) more")
    }

    /// The Undo button's tooltip.
    static var keyHelp: String { L("撤销（⌘Z）", "Undo (⌘Z)") }

    /// Says `message` with VoiceOver, then how to undo it, after what it's saying (as Settings' search results are).
    static func announce(_ message: String) {
        say(message + ". " + L("按 ⌘Z 撤销", "Press ⌘Z to undo"))
    }

    /// Says `message` with VoiceOver, after what it's saying.
    static func say(_ message: String) {
        NSAccessibility.post(element: NSApplication.shared, notification: .announcementRequested,
                             userInfo: [.announcement: message, .priority: NSAccessibilityPriorityLevel.medium.rawValue])
    }
}

/// The one look of an Undo (WO-78), wherever it is: the arrow back, the message in the secondary colour, "·", and Undo
/// in the accent. A list's foot (`UndoFoot`), the small panel at the foot of History's paper and a removed provider's row all draw this. The
/// message may be cut in the middle, never Undo. `iconWidth` puts the arrow in a column that wide, so the message lines
/// up with the names of the rows around it (Providers' marks); `iconGap` is the room after that column. As Windows'
/// `UndoNote`.
struct UndoNote: View {
    let message: String
    var iconWidth: CGFloat?
    var iconGap: CGFloat = Space.s
    let undo: () -> Void

    var body: some View {
        HStack(spacing: Space.s) {
            Image(systemName: "arrow.uturn.backward")
                .font(.icon(IconSize.small, weight: .semibold))
                .foregroundStyle(Sheet.secondary)
                .frame(width: iconWidth)
                .padding(.trailing, iconGap - Space.s)
                .accessibilityHidden(true)
            Text(message)
                .textStyle(.body)
                .foregroundStyle(Sheet.secondary)
                .lineLimit(1)
                .truncationMode(.middle)
            Text("·")
                .textStyle(.body)
                .foregroundStyle(Sheet.secondary)
                .accessibilityHidden(true)
            Button { undo() } label: {
                Text(L("撤销", "Undo"))
                    .textStyle(.body)
                    .fontWeight(.semibold)
            }
            .buttonStyle(.plain)
            .foregroundStyle(Sheet.accent)
            .help(UndoNotes.keyHelp)
            .fixedSize()
        }
        .accessibilityElement(children: .contain)
    }
}

// MARK: - Undo foot

/// A page's removals that can still be undone (WO-68, WO-78): "Removed “Neovim” · Undo" in the foot of the list each
/// item left, for `UndoableRemovals.lifetime` (10 s, as History and Providers). A stack: each removal is added with its
/// own deadline, a list's foot shows its newest, and each Undo (the foot's, or ⌘Z for the page's newest) brings back
/// one, newest first. Applied at once and restored on Undo, so nothing is left to carry out when one runs out.
///
/// The leave-page rule, the same on every page (WO-78): an Undo lasts its time, wherever you go. Leaving the page,
/// closing the window and coming back within it still offer it; only its time running out, or quitting, ends it. So the
/// two pages' models live as long as the app (`style`, `apps`). An edit to the page's lists ends its Undo, so ⌘Z never
/// reaches past the latest change. The same as Windows' `UndoFootModel`.
///
/// A page shows `UndoFoot(model:list:)` at the end of each list, and after a removal calls `offer(_:in:undo:)` with
/// `UndoNotes.removed(name)`; it calls `edited()` when anything else changes the page's data, and puts
/// `.undoFootKeys(model)` on the page for ⌘Z.
final class UndoFootModel: ObservableObject {
    /// What a foot shows: the message, and the list whose foot it's in.
    struct Offer: Equatable {
        let id: UUID
        let list: String
        let message: String
    }

    private struct Pending {
        let offer: Offer
        let undo: () -> Void
    }

    /// Vocabulary & Style's Undo (its vocabulary, learned terms and snippets), for as long as the app runs.
    static let style = UndoFootModel()
    /// Apps' Undo (its profiles), for as long as the app runs.
    static let apps = UndoFootModel()
    /// Modes' Undo (its own modes, WO-125), for as long as the app runs.
    static let keys = UndoFootModel()

    @Published private var stack = PendingDeletes<Pending>(lifetime: UndoableRemovals.lifetime)
    private var expiry: DispatchWorkItem?

    /// A line a list's foot says once where Undo stands, with nothing to undo (WO-177: what a mode's editor couldn't keep).
    struct Note: Equatable {
        let list: String
        let message: String
    }

    /// The line to say; an Undo offered in its list goes first.
    @Published private(set) var note: Note?
    private var noteEnd: DispatchWorkItem?

    init() {}

    /// For the UI snapshots (WO-68's `crowded-<lang>-style-undo.png`): the foot showing `message` under `list`, kept until
    /// the picture is taken, undoing nothing.
    init(sample message: String, in list: String) {
        let offer = Offer(id: UUID(), list: list, message: message)
        stack.push(Pending(offer: offer, undo: {}), id: offer.id.uuidString)
    }

    /// Whether anything on the page can be undone.
    var isEmpty: Bool { stack.isEmpty }

    /// The newest removal from `list` that can still be undone.
    func current(in list: String) -> Offer? {
        stack.entries.last { $0.item.offer.list == list }?.item.offer
    }

    /// What `list`'s foot says: its newest removal, and how many more wait under it.
    func message(in list: String) -> String? {
        guard let offer = current(in: list) else { return nil }
        let more = stack.entries.filter { $0.item.offer.list == list }.count - 1
        return UndoNotes.message(offer.message, more: more)
    }

    /// Adds a removal from `list` to the page's stack, `undo` run if Undo is pressed (or ⌘Z) within `lifetime`.
    func offer(_ message: String, in list: String, undo: @escaping () -> Void) {
        let offer = Offer(id: UUID(), list: list, message: message)
        stack.push(Pending(offer: offer, undo: undo), id: offer.id.uuidString)
        schedule()
        endNote()
        UndoNotes.announce(message)
    }

    /// Says `message` in the foot of `list`, once: from when the foot first shows it (`noteShown`), for as long as an Undo
    /// lasts.
    func tell(_ message: String, in list: String) {
        endNote()
        note = Note(list: list, message: message)
        UndoNotes.say(message)
    }

    /// The foot shows the line: its time starts.
    func noteShown() {
        guard note != nil, noteEnd == nil else { return }
        let work = DispatchWorkItem { [weak self] in self?.endNote() }
        noteEnd = work
        DispatchQueue.main.asyncAfter(deadline: .now() + UndoableRemovals.lifetime, execute: work)
    }

    /// Takes the line away.
    func endNote() {
        noteEnd?.cancel()
        noteEnd = nil
        if note != nil { note = nil }
    }

    /// Undo: brings back the newest removal from `list` (the foot's Undo), or the page's newest (⌘Z, `list` nil).
    /// False when there was none.
    @discardableResult
    func undo(in list: String? = nil) -> Bool {
        let popped: PendingDeletes<Pending>.Entry?
        if let list {
            popped = stack.popNewest { $0.offer.list == list }
        } else {
            popped = stack.popNewest()
        }
        guard let entry = popped else { return false }
        schedule()
        entry.item.undo()
        return true
    }

    /// Something else changed the page's data: nothing offered before can be undone any more.
    func edited() {
        guard !stack.isEmpty else { return }
        _ = stack.removeAll()
        schedule()
    }

    /// One timer for the earliest deadline; on it, the removals whose time has run out leave the stack. Never more than
    /// the lifetime away, should the clock have been set back.
    private func schedule() {
        expiry?.cancel()
        expiry = nil
        guard let deadline = stack.nextDeadline else { return }
        let work = DispatchWorkItem { [weak self] in
            guard let self else { return }
            _ = self.stack.expire(at: Date())
            self.schedule()
        }
        expiry = work
        let wait = min(max(deadline.timeIntervalSinceNow, 0.05), UndoableRemovals.lifetime)
        DispatchQueue.main.asyncAfter(deadline: .now() + wait, execute: work)
    }
}

/// The foot of a list (WO-68, WO-78): while the page can undo a removal from this list, a hairline and its `UndoNote`,
/// "Removed “Neovim” · Undo"; or the one line it was told to say (`UndoFootModel.tell`). Nothing otherwise.
struct UndoFoot: View {
    @ObservedObject var model: UndoFootModel
    /// The list's name, as given to `offer(_:in:undo:)`.
    let list: String

    var body: some View {
        if let offer = model.current(in: list), let message = model.message(in: list) {
            VStack(alignment: .leading, spacing: 0) {
                CardDivider()
                HStack(spacing: 0) {
                    UndoNote(message: message) { self.model.undo(in: self.list) }
                    Spacer(minLength: 0)
                }
                .frame(minHeight: RowMetrics.sheetMinHeight)
            }
            .id(offer.id)
            .transition(.opacity)
        } else if let note = model.note, note.list == list {
            VStack(alignment: .leading, spacing: 0) {
                CardDivider()
                Text(note.message)
                    .textStyle(.body)
                    .foregroundStyle(Sheet.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                    .padding(.vertical, RowMetrics.sheetVerticalPadding)
                    .frame(minHeight: RowMetrics.sheetMinHeight)
            }
            .id(note.message)
            .transition(.opacity)
            .onAppear { self.model.noteShown() }
        }
    }
}

extension View {
    /// ⌘Z for the page's Undo foot (WO-68, WO-78): the page's newest removal, page-wide while the page shows, with
    /// `PageUndoKeys`' rules (by the character; a text field with typing of its own keeps it). The Undo itself outlives
    /// the page (see `UndoFootModel`).
    func undoFootKeys(_ model: UndoFootModel) -> some View {
        modifier(UndoFootKeys(model: model))
    }
}

/// `undoFootKeys(_:)`: the page's own `PageUndoKeys`, undoing the model's newest.
private struct UndoFootKeys: ViewModifier {
    let model: UndoFootModel
    @StateObject private var keys = PageUndoKeys()

    init(model: UndoFootModel) {
        self.model = model
    }

    func body(content: Content) -> some View {
        content
            .onAppear {
                let model = self.model
                self.keys.undo = { model.undo() }
            }
            .pageUndoKeys(keys)
    }
}

// MARK: - Page-wide ⌘Z

/// ⌘Z anywhere on a page that can undo (WO-79, WO-78): History's deletes, Providers' removals, and the Undo foot of
/// Vocabulary & Style and Apps (`undoFootKeys`). A local monitor, so it sees the key before the Edit menu's Undo can
/// take it, wherever the focus is on the page. A text field with text of its own to undo (a search field) keeps ⌘Z. The page sets `undo` and puts
/// `.pageUndoKeys(_:)` on itself.
final class PageUndoKeys: ObservableObject {
    /// The page's window (set by `PageUndoWindow`).
    fileprivate weak var window: NSWindow?
    /// Undoes the newest removal; false when there's none (the key then goes on).
    var undo: (() -> Bool)?
    private var monitor: Any?

    func start() {
        guard monitor == nil else { return }
        monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] event in
            guard let self else { return event }
            return self.handle(event)
        }
    }

    func stop() {
        if let monitor { NSEvent.removeMonitor(monitor) }
        monitor = nil
    }

    private func handle(_ event: NSEvent) -> NSEvent? {
        guard let window, event.window === window,
              event.modifierFlags.intersection(.deviceIndependentFlagsMask) == .command,
              // By the character, never the key code: layouts move Z around.
              event.charactersIgnoringModifiers?.lowercased() == "z" else { return event }
        if let text = window.firstResponder as? NSTextView, !text.string.isEmpty, text.undoManager?.canUndo == true {
            return event
        }
        guard let undo, undo() else { return event }
        return nil
    }
}

extension View {
    /// ⌘Z for a page's own Undo (WO-79): finds the page's window, listens while the page shows.
    func pageUndoKeys(_ keys: PageUndoKeys) -> some View {
        background(PageUndoWindow(keys: keys))
            .onAppear { keys.start() }
            // `undo` holds the page (its view, and with it every state object it owns, PageUndoKeys among them): a cycle
            // that kept each History page left, with its copies of the 5,000 dictations, for as long as the app ran.
            .onDisappear {
                keys.stop()
                keys.undo = nil
            }
    }
}

/// Finds the window a page is in, for its ⌘Z.
private struct PageUndoWindow: NSViewRepresentable {
    let keys: PageUndoKeys

    func makeNSView(context: Context) -> Probe {
        let probe = Probe()
        probe.keys = keys
        return probe
    }

    func updateNSView(_ probe: Probe, context: Context) {
        probe.keys = keys
        if let window = probe.window { keys.window = window }
    }

    final class Probe: NSView {
        weak var keys: PageUndoKeys?

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            if let window { keys?.window = window }
        }
    }
}
