// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import Combine
import SwiftUI
import TypelessCore

// MARK: - Undo foot

/// One page's Undo for a removal (WO-68): "Removed “Neovim” · Undo" in the foot of the list the item left, for
/// `UndoableRemovals.lifetime` (8 s) or until the next edit. One per page: a newer removal replaces the older one,
/// which can't be undone then. ⌘Z in the page's window does the same as Undo, unless a text field there has typing of
/// its own to undo. The same as Windows' `UndoFoot`.
///
/// A page keeps one in a `@StateObject`, shows `UndoFoot(model:list:)` at the end of each list, and after a removal
/// calls `offer(_:in:undo:)` with `UndoFootModel.removed(name)`; it calls `edited()` when anything else changes the
/// page's data, and puts `.undoFootKeys(model)` on the page for ⌘Z.
final class UndoFootModel: ObservableObject {
    /// What the foot shows: the message, and the list whose foot it's in.
    struct Offer: Equatable {
        let id: UUID
        let list: String
        let message: String
    }

    @Published private(set) var current: Offer?
    private var action: (() -> Void)?
    private var expiry: DispatchWorkItem?
    private var monitor: Any?
    /// The page's window, for ⌘Z (set by `undoFootKeys`).
    fileprivate weak var window: NSWindow?

    init() {}

    /// For the UI snapshots (WO-68's `crowded-<lang>-style-undo.png`): the foot showing `message` under `list`, kept until
    /// the picture is taken, undoing nothing.
    init(sample message: String, in list: String) {
        current = Offer(id: UUID(), list: list, message: message)
    }

    /// The message after removing `name`: "Removed “Neovim”".
    static func removed(_ name: String) -> String {
        L("已移除“\(name)”", "Removed “\(name)”")
    }

    /// Shows the foot under `list` with `message`, `undo` run if Undo is pressed (or ⌘Z) within `lifetime`. Replaces
    /// whatever the foot offered before.
    func offer(_ message: String, in list: String, lifetime: TimeInterval = UndoableRemovals.lifetime, undo: @escaping () -> Void) {
        expiry?.cancel()
        let offer = Offer(id: UUID(), list: list, message: message)
        current = offer
        action = undo
        let work = DispatchWorkItem { [weak self] in
            guard let self, self.current?.id == offer.id else { return }
            self.dismiss()
        }
        expiry = work
        DispatchQueue.main.asyncAfter(deadline: .now() + lifetime, execute: work)
        installKeys()
        // Said with VoiceOver after what it's saying, as Settings' search results are.
        NSAccessibility.post(element: NSApplication.shared, notification: .announcementRequested,
                             userInfo: [.announcement: message + ". " + L("按 ⌘Z 撤销", "Press ⌘Z to undo"),
                                        .priority: NSAccessibilityPriorityLevel.medium.rawValue])
    }

    /// Undo: runs what the removal offered, once, and closes the foot.
    func undo() {
        guard current != nil, let action else { return }
        dismiss()
        action()
    }

    /// Something else changed the page's data: what was offered can't be undone any more.
    func edited() {
        if current != nil { dismiss() }
    }

    /// Closes the foot without undoing.
    func dismiss() {
        expiry?.cancel()
        expiry = nil
        action = nil
        current = nil
        if let monitor { NSEvent.removeMonitor(monitor) }
        monitor = nil
    }

    /// ⌘Z while the foot shows (local monitors run on the main thread).
    private func installKeys() {
        guard monitor == nil else { return }
        monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] event in
            guard let self else { return event }
            return self.handle(event)
        }
    }

    private func handle(_ event: NSEvent) -> NSEvent? {
        guard current != nil, let window, event.window === window,
              event.modifierFlags.intersection(.deviceIndependentFlagsMask) == .command,
              // By the character, never the key code: layouts move Z around (on AZERTY the ANSI-Z key types W, on
              // QWERTZ Y), and matching the key would take ⌘W or ⌘Y (WO-79).
              event.charactersIgnoringModifiers?.lowercased() == "z" else { return event }
        // Typing in a field of the page is undone by its own Undo first, but only while the field holds text: after
        // Enter adds a term and empties the field, the field editor still has the typing on its undo stack, and ⌘Z
        // would put the term back into the field instead of undoing the removal (WO-79).
        if let text = window.firstResponder as? NSTextView, !text.string.isEmpty, text.undoManager?.canUndo == true {
            return event
        }
        undo()
        return nil
    }
}

/// The foot of a list (WO-68): while `model` offers an Undo for this list, a hairline and "Removed “Neovim” · Undo" in
/// the detail text, Undo in the accent. Nothing otherwise.
struct UndoFoot: View {
    @ObservedObject var model: UndoFootModel
    /// The list's name, as given to `offer(_:in:undo:)`.
    let list: String

    var body: some View {
        if let offer = model.current, offer.list == list {
            VStack(alignment: .leading, spacing: 0) {
                CardDivider()
                HStack(spacing: Space.s) {
                    Image(systemName: "arrow.uturn.backward")
                        .font(.icon(IconSize.small, weight: .semibold))
                        .foregroundStyle(Sheet.secondary)
                        .accessibilityHidden(true)
                    Text(offer.message)
                        .textStyle(.detail)
                        .foregroundStyle(Sheet.secondary)
                        .lineLimit(1)
                        .truncationMode(.middle)
                    Text("·")
                        .textStyle(.detail)
                        .foregroundStyle(Sheet.secondary)
                        .accessibilityHidden(true)
                    Button { model.undo() } label: {
                        Text(L("撤销", "Undo"))
                            .textStyle(.detail)
                            .fontWeight(.semibold)
                    }
                    .buttonStyle(.plain)
                    .foregroundStyle(Sheet.accent)
                    .help(L("撤销（⌘Z）", "Undo (⌘Z)"))
                    .fixedSize()
                    Spacer(minLength: 0)
                }
                .frame(minHeight: RowMetrics.sheetMinHeight)
            }
            .id(offer.id)
            .transition(.opacity)
            .accessibilityElement(children: .contain)
        }
    }
}

extension View {
    /// ⌘Z for the page's Undo foot (WO-68): finds the page's window, and closes the foot when the page goes away.
    func undoFootKeys(_ model: UndoFootModel) -> some View {
        background(UndoFootWindow(model: model)).onDisappear { model.dismiss() }
    }
}

/// Finds the window a page is in, for its Undo foot's ⌘Z.
private struct UndoFootWindow: NSViewRepresentable {
    let model: UndoFootModel

    func makeNSView(context: Context) -> Probe {
        let probe = Probe()
        probe.model = model
        return probe
    }

    func updateNSView(_ probe: Probe, context: Context) {
        probe.model = model
        if let window = probe.window { model.window = window }
    }

    final class Probe: NSView {
        weak var model: UndoFootModel?

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            if let window { model?.window = window }
        }
    }
}

// MARK: - Page-wide ⌘Z

/// ⌘Z anywhere on a page whose Undo isn't an Undo foot's (WO-79): History's deletes, Providers' removals. A local
/// monitor, as `UndoFootModel`'s, so it sees the key before the Edit menu's Undo can take it, wherever the focus is on
/// the page. A text field with text of its own to undo (a search field) keeps ⌘Z. The page sets `undo` and puts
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
            .onDisappear { keys.stop() }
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
