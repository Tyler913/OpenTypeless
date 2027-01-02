import AppKit
import Carbon

/// Inserts text at the cursor of the frontmost app by pasting it.
///
/// The text goes on the pasteboard as *promised* data: macOS asks this app for it only when some
/// app actually pastes. That tells us whether ⌘V landed, even in browsers and Electron apps that don't
/// expose their text fields to Accessibility. If it landed, the previous clipboard is restored; if
/// nothing asked for the text, it's left on the clipboard for the user to paste themselves.
enum TextInserter {
    enum Outcome {
        /// The frontmost app read the text in response to ⌘V.
        case pasted
        /// ⌘V was sent but nothing read the text; it's on the clipboard.
        case notPasted
        /// No Accessibility permission to send ⌘V; the text is on the clipboard.
        case noPermission
        /// The paste was no longer wanted when ⌘V was due, so it wasn't sent; the clipboard is as it was.
        case skipped
    }

    private static let transientType = NSPasteboard.PasteboardType("org.nspasteboard.TransientType")
    /// Text that isn't for keeping or showing (a password manager's mark): some clipboard managers heed only this one.
    private static let concealedType = NSPasteboard.PasteboardType("org.nspasteboard.ConcealedType")
    /// How long to wait for the target app to read the pasteboard after ⌘V.
    private static let pasteTimeout: Duration = .milliseconds(1200)
    /// A bigger clipboard (a huge copied image) isn't kept for putting back: copying it would stall the paste.
    private static let maxSnapshotBytes = 64 * 1024 * 1024

    private final class PasteTracker: NSObject, NSPasteboardItemDataProvider {
        /// What a read gets: the text, or its plain version once it no longer suits the cursor.
        var text: String
        /// ⌘V has been sent. A read before that is a clipboard manager, not the paste.
        var armed = false
        var requested = false

        init(text: String) { self.text = text }

        func pasteboard(_ pasteboard: NSPasteboard?, item: NSPasteboardItem,
                        provideDataForType type: NSPasteboard.PasteboardType) {
            // Provided once, the data stays on the pasteboard: a later read by the target app is invisible, so an
            // early read by a clipboard manager ends up as "not pasted", which keeps the text on the clipboard.
            if armed { requested = true }
            item.setString(text, forType: type)
        }
    }

    /// `shouldPaste` is asked before the clipboard is touched, and again right before ⌘V goes out (the dictation may have
    /// been cancelled, or focus moved, while the clipboard was being prepared). `fallback` is the plain version of `text`,
    /// when that was fitted to the text around the cursor (see InsertionJoiner): what's left on the clipboard whenever
    /// the text stays there, and what's pasted after all when `stillFits`, asked right before ⌘V, says the cursor has
    /// moved since. `stillFits` is awaited (it asks the other app through Accessibility, off the main thread: see
    /// FocusProbe); the clipboard is only ever touched here, on the main actor.
    ///
    /// Each insertion is one line in the log: how it ended, how long it took, and what became of the clipboard (never
    /// the text). The clipboard's snapshot, its write and its restore are marked as the main thread's step (`AppLog.step`),
    /// since a huge clipboard or a slow clipboard manager can hold the main thread there.
    @MainActor
    static func insert(_ text: String, fallback: String? = nil, restoreClipboard: Bool,
                       shouldPaste: () -> Bool = { true }, stillFits: () async -> Bool = { true }) async -> Outcome {
        let clock = ContinuousClock()
        let started = clock.now
        let (outcome, clipboard) = await paste(text, fallback: fallback, restoreClipboard: restoreClipboard,
                                               shouldPaste: shouldPaste, stillFits: stillFits)
        let elapsed = started.duration(to: clock.now).components
        let milliseconds = elapsed.seconds * 1000 + elapsed.attoseconds / 1_000_000_000_000_000
        AppLog.info("insert", "paste \(outcome) in \(milliseconds) ms, clipboard \(clipboard)")
        return outcome
    }

    /// `insert`'s work: its outcome, and what became of the clipboard, for the log.
    @MainActor
    private static func paste(_ text: String, fallback: String?, restoreClipboard: Bool,
                              shouldPaste: () -> Bool, stillFits: () async -> Bool) async -> (Outcome, String) {
        let plain = fallback ?? text
        guard shouldPaste() else { return (.skipped, "untouched") }
        guard AXIsProcessTrusted() else {
            AppLog.during("clipboard.write") { copyToClipboard(plain) }
            return (.noPermission, "holds the text")
        }
        let pasteboard = NSPasteboard.general
        let saved = AppLog.during("clipboard.snapshot") { snapshot(pasteboard) }

        let tracker = PasteTracker(text: text)
        let item = NSPasteboardItem()
        item.setDataProvider(tracker, forTypes: [.string])
        // Tells clipboard managers not to record (or eagerly read) this temporary entry. An app that pastes asks for the
        // text and never looks at these. Text that's to stay on the clipboard is written anew, without them.
        item.setString("", forType: transientType)
        item.setString("", forType: concealedType)
        AppLog.during("clipboard.write") {
            pasteboard.clearContents()
            pasteboard.writeObjects([item])
        }
        let ourChange = pasteboard.changeCount

        await pause(.milliseconds(60))
        if plain != text {
            let fits = await stillFits()
            if !fits { tracker.text = plain }
        }
        guard shouldPaste() else {
            if pasteboard.changeCount == ourChange {
                AppLog.during("clipboard.restore") {
                    pasteboard.clearContents()
                    if !saved.isEmpty { pasteboard.writeObjects(saved) }
                }
                return (.skipped, "restored")
            }
            return (.skipped, "changed by another app, left alone")
        }
        tracker.armed = true
        AppLog.during("paste.post") { postCommandV() }

        let clock = ContinuousClock()
        let deadline = clock.now + pasteTimeout
        while !tracker.requested, clock.now < deadline {
            await pause(.milliseconds(20))
        }
        // Someone else changed the clipboard meanwhile: leave their content alone.
        guard pasteboard.changeCount == ourChange else {
            return (tracker.requested ? .pasted : .notPasted, "changed by another app, left alone")
        }

        if tracker.requested {
            // Let the app finish reading any other representations before swapping the clipboard.
            await pause(.milliseconds(150))
            guard pasteboard.changeCount == ourChange else { return (.pasted, "changed by another app, left alone") }
            if restoreClipboard {
                AppLog.during("clipboard.restore") {
                    pasteboard.clearContents()
                    if !saved.isEmpty { pasteboard.writeObjects(saved) }
                }
                return (.pasted, saved.isEmpty ? "restored (was empty)" : "restored")
            } else {
                AppLog.during("clipboard.write") { copyToClipboard(plain) }
                return (.pasted, "holds the text (restore is off)")
            }
        }
        // Nothing pasted: replace the promise with a plain copy so the text stays available (and
        // clipboard managers may record it) after this app stops serving it.
        AppLog.during("clipboard.write") { copyToClipboard(plain) }
        return (.notPasted, "holds the text")
    }

    static func copyToClipboard(_ text: String) {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(text, forType: .string)
    }

    /// Presses Return in the frontmost app, with `flags` held (⇧Return, ⌘Return), after a paste, to send what was
    /// inserted, unless `shouldPress` says it's no longer wanted by then. Returns whether it was pressed.
    @MainActor
    static func pressReturn(flags: CGEventFlags = [], if shouldPress: () -> Bool = { true }) async -> Bool {
        // Let the app take in the pasted text first (web apps update their state asynchronously).
        await pause(.milliseconds(120))
        guard shouldPress() else {
            AppLog.info("insert", "return not pressed: no longer wanted")
            return false
        }
        postKey(CGKeyCode(kVK_Return), flags: flags)
        AppLog.info("insert", "return pressed")
        return true
    }

    /// A snippet's `{cursor}` (WO-94): presses ← `count` times in the frontmost app once the paste is in, unless
    /// `shouldMove` says it's no longer wanted by then. With no modifier, explicitly (a hotkey's ⌘ still held would make
    /// it ⌘←). Past `maxCaretMoves` the caret is left at the end, rather than send a stream of keys. Returns whether it moved.
    @MainActor
    static func moveCaretLeft(by count: Int, if shouldMove: () -> Bool = { true }) async -> Bool {
        guard count > 0, count <= maxCaretMoves else { return false }
        await pause(.milliseconds(80))
        guard shouldMove() else { return false }
        let location = Permissions.postLocation
        for _ in 0..<count { postKey(CGKeyCode(kVK_LeftArrow), flags: [], at: location) }
        AppLog.info("insert", "caret moved back for a snippet's cursor")
        return true
    }

    static let maxCaretMoves = 1000

    /// Presses ⌘Z in the frontmost app: its own Undo, which takes back a paste as one step (see `InsertionUndo`).
    @MainActor
    static func pressUndo() {
        AppLog.info("insert", "undo pressed")
        postKey(KeyboardLayout.keyCode(for: "z"), flags: .maskCommand)
    }

    /// Waits even when the dictation was cancelled meanwhile: a cancelled `Task.sleep` returns at once, which would turn
    /// the wait for the paste into a busy loop on the main thread, and once ⌘V is out the clipboard still has to be put back.
    private static func pause(_ duration: Duration) async {
        await Task { try? await Task.sleep(for: duration) }.value
    }

    /// The text selected in the frontmost app, read by pressing ⌘C; the clipboard is put back as it was. nil when nothing
    /// was copied (no selection, or the app didn't answer).
    @MainActor
    static func copySelection() async -> String? {
        await copySelection(by: {
            postKey(KeyboardLayout.keyCode(for: "c"), flags: .maskCommand)
            return true
        })
    }

    /// The text `copy` puts on the clipboard (false: it couldn't be done), the clipboard put back as it was. The
    /// clipboard's change count tells a copy from no copy, also one of the very text that was there before. nil when
    /// nothing was copied within 400 ms; an app that copies only just after that still has the clipboard put back (a
    /// moment later), so its copy is never left there to be taken for the user's own clipboard.
    @MainActor
    static func copySelection(by copy: () async -> Bool) async -> String? {
        let clock = ContinuousClock()
        let started = clock.now
        let (text, what) = await copyingSelection(by: copy)
        let elapsed = started.duration(to: clock.now).components
        let milliseconds = elapsed.seconds * 1000 + elapsed.attoseconds / 1_000_000_000_000_000
        AppLog.info("insert", "selection read: \(what) in \(milliseconds) ms")
        return text
    }

    /// `copySelection`'s work: the text, and how it went, for the log (never the text).
    @MainActor
    private static func copyingSelection(by copy: () async -> Bool) async -> (String?, String) {
        let pasteboard = NSPasteboard.general
        let saved = AppLog.during("clipboard.snapshot") { snapshot(pasteboard) }
        let before = pasteboard.changeCount
        guard await copy() else { return (nil, "couldn't copy") }
        let clock = ContinuousClock()
        let deadline = clock.now + .milliseconds(400)
        while pasteboard.changeCount == before, clock.now < deadline {
            // Not `Task.sleep`, which returns at once in a cancelled task (Esc while the selection is read).
            await pause(.milliseconds(20))
        }
        if pasteboard.changeCount == before {
            await pause(.milliseconds(250))
            guard pasteboard.changeCount != before else { return (nil, "nothing copied") }
            AppLog.during("clipboard.restore") {
                pasteboard.clearContents()
                if !saved.isEmpty { pasteboard.writeObjects(saved) }
            }
            return (nil, "copied too late, clipboard restored")
        }
        let text = pasteboard.string(forType: .string)
        AppLog.during("clipboard.restore") {
            pasteboard.clearContents()
            if !saved.isEmpty { pasteboard.writeObjects(saved) }
        }
        return (text, text == nil ? "no text copied, clipboard restored" : "copied, clipboard restored")
    }

    /// A copy of every type on the clipboard, up to `maxSnapshotBytes` in all; types beyond that are left out (and items
    /// left with none). The pasteboard has no way to tell a type's size before reading it, so a huge one is still read
    /// once, but it isn't kept or written back.
    private static func snapshot(_ pasteboard: NSPasteboard) -> [NSPasteboardItem] {
        var total = 0
        return (pasteboard.pasteboardItems ?? []).compactMap { item in
            let copy = NSPasteboardItem()
            for type in item.types {
                guard let data = item.data(forType: type), total + data.count <= maxSnapshotBytes else { continue }
                copy.setData(data, forType: type)
                total += data.count
            }
            return copy.types.isEmpty ? nil : copy
        }
    }

    @MainActor
    private static func postCommandV() {
        postKey(KeyboardLayout.keyCode(for: "v"), flags: .maskCommand)
    }

    /// Marks the key events this app posts (`eventSourceUserData`), so its own event tap lets them through untouched:
    /// a ⌘V set as an action's shortcut must not swallow the paste of a dictation. The Windows app tags its keys the same.
    static let eventSignature: Int64 = 0x4F544C53 // "OTLS"

    /// Explicit flags, so a modifier still held (or stuck) doesn't turn the key into a shortcut.
    private static func postKey(_ key: CGKeyCode, flags: CGEventFlags, at location: CGEventTapLocation = Permissions.postLocation) {
        let source = CGEventSource(stateID: .privateState)
        guard let down = CGEvent(keyboardEventSource: source, virtualKey: key, keyDown: true),
              let up = CGEvent(keyboardEventSource: source, virtualKey: key, keyDown: false) else { return }
        for event in [down, up] {
            event.flags = flags
            event.setIntegerValueField(.eventSourceUserData, value: eventSignature)
        }
        down.post(tap: location)
        up.post(tap: location)
    }
}
