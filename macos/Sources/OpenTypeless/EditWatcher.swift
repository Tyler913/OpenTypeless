import AppKit
import ApplicationServices
import Carbon.HIToolbox
import TypelessCore

/// After a dictation is pasted, keeps an eye on that text field to see whether the user fixes any word
/// in it, so the fix can be learned (see CorrectionLearner).
///
/// The field is read through Accessibility, locally; nothing leaves the Mac. Electron apps (Claude, Discord, Slack,
/// Codex…) publish no focused element until their accessibility tree is switched on, so an app that shows none is asked
/// once with AXManualAccessibility, then asked again a few times while it builds the tree. Where the field still can't
/// be read (WeChat, ChatGPT's composer, Firefox here), the keys pressed after the paste are followed instead (see
/// TypedEdit). A watch ends when the user leaves the field, sends or clears it, starts another dictation,
/// or after two minutes. Only the state at that point is compared, never a half-finished edit.
///
/// Everything asked of the app, finding its field included, is asked on a queue of its own, never the main thread: the app
/// may be slow to answer, and the main thread carries the hotkey's event tap and the HUD. One read runs at a time; asks that
/// come while it runs are folded into one more read after it (as the Windows app's watcher does).
@MainActor
final class EditWatcher {
    /// Called with the learnable corrections when a watch ends, and whether it ended quietly (a new
    /// dictation is starting, so nothing should be shown).
    var onCorrections: (([Correction], _ quiet: Bool) -> Void)?
    /// Called with the dictated text and what the user changed it into, when a watch ends with it changed, for learning
    /// how they write (see StyleLearner).
    var onEdit: ((_ inserted: String, _ edited: String) -> Void)?

    /// Reading the field itself.
    private struct FieldSession {
        let element: AXUIElement
        let baseline: String
        var latest: String
        /// Keys pressed since `latest` was read, and whether the last was Return: what tells a dictation that was sent
        /// from one deleted to be typed again, when the field empties.
        var keysSinceRead = 0
        var returnPressed = false
    }

    private struct Watch {
        let app: String?
        let pid: pid_t
        let inserted: String
        let started: Date
        var field: FieldSession?
        /// Following the keys, when the field can't be read.
        var keys: TypedEdit?
        /// Keys seen, for the learning log: none at all means the key monitor heard nothing.
        var keyEvents = 0
    }

    private var watch: Watch?
    private var timer: Timer?
    private var monitors: [Any] = []
    private var activationObserver: NSObjectProtocol?
    private static let pollInterval: TimeInterval = 0.5
    private static let maxDuration: TimeInterval = 120
    /// Big documents and terminal scrollback aren't worth re-reading twice a second.
    nonisolated private static let maxFieldLength = 50_000
    /// How often, and how far apart, an app that shows no focused field (or not yet the pasted text) is asked again:
    /// about two seconds in all. Chrome builds its tree a while after being asked, which `prepare()` does while the
    /// user is still speaking; waiting much longer would leave the first keys of an edit unfollowed.
    private static let focusAttempts = 8
    private static let focusRetryDelay: TimeInterval = 0.3
    private var generation = 0
    /// Everything asked of the app watched, off the main thread, one at a time.
    private let reader = DispatchQueue(label: "OpenTypeless.EditWatcher.read", qos: .userInitiated)
    private var reading = false
    private var readAgain = false

    /// The field handed to the reading queue (AXUIElement is thread-safe, but not marked so).
    private struct FieldRef: @unchecked Sendable { let element: AXUIElement }
    /// A field's text, as far as it's worth having.
    private enum FieldText: Sendable {
        case unreadable
        case text(String)
        /// A big document, by its length, not copied.
        case tooLong(Int)
    }
    /// What one read found: whether the field still has focus, and its text if so.
    private struct FieldRead: Sendable {
        let focused: Bool
        let text: FieldText
    }
    /// What has focus after the paste: nothing that says so, or a field, with its text and whether the dictated text is in it.
    private struct Found: Sendable {
        var field: FieldRef?
        var isSecure = false
        var text = FieldText.unreadable
        var holdsText = false
        /// Of a field whose text can't be read, for the learning log.
        var role: String?
    }

    /// Edits whose two texts are compared off the main thread (see `report`), oldest first.
    private let judge = DispatchQueue(label: "OpenTypeless.EditWatcher.judge", qos: .utility)
    private var reports: [Report] = []
    private struct Report {
        let app: String?
        let quiet: Bool
        let fields: [String: Any]
    }

    /// Asks the app being dictated into to build its accessibility tree now, while the user is still speaking, so its
    /// field can be read by the time the text is pasted.
    func prepare() {
        guard AXIsProcessTrusted(), let front = NSWorkspace.shared.frontmostApplication else { return }
        let pid = front.processIdentifier
        reader.async { Self.switchOnAccessibility(pid) }
    }

    /// Starts watching the focused field, which should now contain `inserted`.
    func watch(inserted: String) {
        finish(quiet: true, reason: "next paste")
        guard let front = NSWorkspace.shared.frontmostApplication else { return }
        let generation = generation
        // Give the target app a moment to apply the paste before taking the baseline.
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.4) { [weak self] in
            self?.locate(front, inserted: inserted, attempt: 1, generation: generation)
        }
    }

    /// Finds the focused field, switching on an Electron app's accessibility tree when it shows none and asking again
    /// while the tree is built.
    private func locate(_ front: NSRunningApplication, inserted: String, attempt: Int, generation: Int) {
        guard isWanted(front, generation: generation) else { return }
        let pid = front.processIdentifier
        reader.async { [weak self] in
            let found = Self.look(pid: pid, for: inserted)
            if !found.holdsText, attempt == 1 { Self.switchOnAccessibility(pid) }
            DispatchQueue.main.async {
                MainActor.assumeIsolated {
                    self?.located(found, front, inserted: inserted, attempt: attempt, generation: generation)
                }
            }
        }
    }

    /// A watch of `front` is still to begin: nothing came after its paste, and it's still in front.
    private func isWanted(_ front: NSRunningApplication, generation: Int) -> Bool {
        generation == self.generation && watch == nil && NSWorkspace.shared.frontmostApplication == front
    }

    private func located(_ found: Found, _ front: NSRunningApplication, inserted: String, attempt: Int, generation: Int) {
        // The app may have taken its time to answer.
        guard isWanted(front, generation: generation) else { return }
        if !found.holdsText, attempt < Self.focusAttempts {
            DispatchQueue.main.asyncAfter(deadline: .now() + Self.focusRetryDelay) { [weak self] in
                self?.locate(front, inserted: inserted, attempt: attempt + 1, generation: generation)
            }
            return
        }
        begin(app: front.bundleIdentifier, pid: front.processIdentifier, found: found, inserted: inserted, attempts: attempt)
    }

    /// What has focus in the app, for `locate`. A password field's text isn't read.
    nonisolated private static func look(pid: pid_t, for inserted: String) -> Found {
        guard let element = focusedElement(pid: pid) else { return Found() }
        var found = Found(field: FieldRef(element: element), isSecure: isSecure(element))
        guard !found.isSecure else { return found }
        found.text = text(of: element)
        switch found.text {
        case let .text(value):
            found.holdsText = CorrectionLearner.editedRegion(inserted: inserted, before: value, after: value) != nil
        case .unreadable: found.role = string(element, kAXRoleAttribute)
        case .tooLong: break
        }
        return found
    }

    private func begin(app: String?, pid: pid_t, found: Found, inserted: String, attempts: Int) {
        var fields: [String: Any] = ["insertedLength": inserted.count, "attempts": attempts]
        let unreadable: String
        if let field = found.field {
            if found.isSecure {
                LearningLog.write("start", app: app, fields.merging(["result": "password field"]) { $1 })
                return
            }
            switch found.text {
            case let .tooLong(length):
                LearningLog.write("start", app: app, fields.merging(["result": "field too long", "fieldLength": length]) { $1 })
                return
            case let .text(value):
                guard value.count <= Self.maxFieldLength else {
                    LearningLog.write("start", app: app, fields.merging(["result": "field too long", "fieldLength": value.count]) { $1 })
                    return
                }
                if found.holdsText {
                    LearningLog.write("start", app: app, fields.merging(["result": "watching", "fieldLength": value.count]) { $1 })
                    start(Watch(app: app, pid: pid, inserted: inserted, started: Date(),
                                field: FieldSession(element: field.element, baseline: value, latest: value)))
                    return
                }
                // Found once spacing is ignored: the app reformatted the text (line breaks, list markers…).
                let squeeze = { (text: String) in text.filter { !$0.isWhitespace } }
                fields["foundIgnoringSpaces"] = squeeze(value).contains(squeeze(inserted))
                fields["fieldLength"] = value.count
                unreadable = "dictated text not found in field"
            case .unreadable:
                unreadable = "field text unreadable"
                fields["role"] = found.role ?? NSNull()
            }
        } else {
            unreadable = "no focused field"
        }
        // The field can't be compared: follow the keys instead.
        fields["field"] = unreadable
        // Secure input is on while a password field has keyboard focus, also in apps whose fields can't be seen.
        guard !IsSecureEventInputEnabled() else {
            LearningLog.write("start", app: app, fields.merging(["result": "password field"]) { $1 })
            return
        }
        guard Self.typesPlainText else {
            LearningLog.write("start", app: app, fields.merging(["result": "input method active"]) { $1 })
            return
        }
        LearningLog.write("start", app: app, fields.merging(["result": "following keys"]) { $1 })
        start(Watch(app: app, pid: pid, inserted: inserted, started: Date(), keys: TypedEdit(pasted: inserted)))
    }

    private func start(_ watch: Watch) {
        self.watch = watch
        timer = Timer.scheduledTimer(withTimeInterval: Self.pollInterval, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.poll() }
        }
        guard watch.keys != nil else {
            // A fix is often followed by Return within one poll, and the field is cleared once sent: read it at every
            // key too, which usually still finds the fixed text (the event comes about when the app gets it, not
            // reliably before).
            if let keys = NSEvent.addGlobalMonitorForEvents(matching: .keyDown, handler: { [weak self] event in
                MainActor.assumeIsolated { self?.fieldKey(event) }
            }) { monitors.append(keys) }
            return
        }
        if let keys = NSEvent.addGlobalMonitorForEvents(matching: .keyDown, handler: { [weak self] event in
            MainActor.assumeIsolated { self?.handle(event) }
        }) { monitors.append(keys) }
        // A click puts the cursor somewhere the keys can't tell; selecting a word (double-click, drag) shows where.
        if let clicks = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .leftMouseUp], handler: { [weak self] event in
            MainActor.assumeIsolated { self?.handleClick(event) }
        }) { monitors.append(clicks) }
        if let menus = NSEvent.addGlobalMonitorForEvents(matching: [.rightMouseDown, .otherMouseDown], handler: { [weak self] _ in
            MainActor.assumeIsolated { self?.finish(quiet: false, reason: "context menu") }
        }) { monitors.append(menus) }
        let pid = watch.pid
        activationObserver = NSWorkspace.shared.notificationCenter.addObserver(
            forName: NSWorkspace.didActivateApplicationNotification, object: nil, queue: .main) { [weak self] note in
            let app = note.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication
            // The same app activating again (a window of its own coming forward) isn't leaving it.
            guard app?.processIdentifier != pid else { return }
            let to = app?.bundleIdentifier
            MainActor.assumeIsolated { self?.finish(quiet: false, reason: "switched app", to: to) }
        }
    }

    /// Ends the current watch now and reports what was learned. `reason` is for the learning log, as is `to`, the app
    /// switched to.
    func finish(quiet: Bool, reason: String, to: String? = nil) {
        generation += 1
        timer?.invalidate()
        timer = nil
        monitors.forEach(NSEvent.removeMonitor)
        monitors = []
        if let activationObserver { NSWorkspace.shared.notificationCenter.removeObserver(activationObserver) }
        activationObserver = nil
        guard let watch else { return }
        self.watch = nil
        var fields: [String: Any] = ["reason": reason, "seconds": Int(Date().timeIntervalSince(watch.started)),
                                     "mode": watch.keys != nil ? "keys" : "field"]
        if watch.keys != nil { fields["keyEvents"] = watch.keyEvents }
        if let to { fields["to"] = to }
        let edited: String?
        if let keys = watch.keys {
            edited = keys.text != watch.inserted ? keys.text : nil
        } else if let field = watch.field, field.latest != field.baseline {
            edited = CorrectionLearner.editedRegion(inserted: watch.inserted, before: field.baseline, after: field.latest)
        } else {
            edited = nil
        }
        guard let edited else {
            fields["edited"] = false
            LearningLog.write("end", app: watch.app, fields)
            return
        }
        fields["edited"] = true
        onEdit?(watch.inserted, edited)
        report(Report(app: watch.app, quiet: quiet, fields: fields), original: watch.inserted, edited: edited)
    }

    /// Judges an edit and hands on what was learned, in the order the edits were made. A watch often ends because the next
    /// dictation is starting, and comparing two long texts that differ a lot would hold that up: those are compared off
    /// the main thread. Short ones are judged at once, so the word just fixed is known to that dictation.
    private func report(_ report: Report, original: String, edited: String) {
        if reports.isEmpty, CorrectionLearner.isQuick(original: original, edited: edited) {
            return learn(from: CorrectionLearner.compare(original: original, edited: edited), report)
        }
        reports.append(report)
        judge.async { [weak self] in
            let comparison = CorrectionLearner.compare(original: original, edited: edited)
            DispatchQueue.main.async {
                MainActor.assumeIsolated {
                    guard let self else { return }
                    self.learn(from: comparison, self.reports.removeFirst())
                }
            }
        }
    }

    private func learn(from comparison: CorrectionLearner.Comparison, _ report: Report) {
        let review = CorrectionLearner.judge(comparison, isCommonWord: Self.isCommonWord)
        LearningLog.write("end", app: report.app, report.fields.merging(LearningLog.review(review)) { $1 })
        let corrections = review.learnable
        if !corrections.isEmpty { onCorrections?(corrections, report.quiet) }
    }

    private func poll() {
        guard let watch else { return }
        if Date().timeIntervalSince(watch.started) > Self.maxDuration { return finish(quiet: false, reason: "2 minutes") }
        guard let field = watch.field else { return }
        guard !reading else {
            readAgain = true
            return
        }
        reading = true
        let pid = watch.pid, ref = FieldRef(element: field.element), generation = generation
        let keysAtRead = field.keysSinceRead
        reader.async { [weak self] in
            let focused = Self.focusedElement(pid: pid).map { CFEqual($0, ref.element) } ?? false
            let read = FieldRead(focused: focused, text: focused ? Self.text(of: ref.element) : .unreadable)
            DispatchQueue.main.async {
                MainActor.assumeIsolated { self?.apply(read, generation: generation, keysAtRead: keysAtRead) }
            }
        }
    }

    /// Takes in a read of the field, unless the watch it was for has ended; `keysAtRead` is how many keys had been
    /// counted when it started, so keys pressed while it ran still count after it.
    private func apply(_ read: FieldRead, generation: Int, keysAtRead: Int) {
        reading = false
        defer {
            if readAgain {
                readAgain = false
                poll()
            }
        }
        guard generation == self.generation, var watch, let field = watch.field else { return }
        guard read.focused else { return finish(quiet: false, reason: "focus left the field") }
        if case .tooLong = read.text {
            return finish(quiet: false, reason: "sent, cleared or edited outside the dictated text")
        }
        if case let .text(value) = read.text, value != field.latest {
            // Sent, cleared or rewritten beyond the dictated text: judge the last state that still made sense.
            guard value.count <= Self.maxFieldLength,
                  let region = CorrectionLearner.editedRegion(inserted: watch.inserted, before: field.baseline, after: value,
                                                              allowingBlank: true)
            else {
                return finish(quiet: false, reason: "sent, cleared or edited outside the dictated text")
            }
            if region.allSatisfy(\.isWhitespace) {
                // Emptied by Return or with no key pressed (the send button): sent. Otherwise deleted to be typed
                // again; the last text stays the one to judge until there is new text.
                if field.returnPressed || field.keysSinceRead == 0 { return finish(quiet: false, reason: "sent or cleared") }
                return
            }
            let keysSince = max(0, field.keysSinceRead - keysAtRead)
            watch.field?.latest = value
            watch.field?.keysSinceRead = keysSince
            watch.field?.returnPressed = keysSince > 0 && field.returnPressed
            self.watch = watch
        }
    }

    private func fieldKey(_ event: NSEvent) {
        guard var watch, watch.field != nil else { return }
        watch.field?.keysSinceRead += 1
        watch.field?.returnPressed = [kVK_Return, kVK_ANSI_KeypadEnter].contains(Int(event.keyCode))
        self.watch = watch
        poll()
    }

    // MARK: Following the keys

    private var mouseDownAt: NSPoint?

    private func handleClick(_ event: NSEvent) {
        guard var watch, var keys = watch.keys else { return }
        if event.type == .leftMouseDown {
            mouseDownAt = NSEvent.mouseLocation
            keys.cursorLost()
            watch.keys = keys
            self.watch = watch
            return
        }
        let dragged = mouseDownAt.map { hypot($0.x - NSEvent.mouseLocation.x, $0.y - NSEvent.mouseLocation.y) > 3 } ?? false
        mouseDownAt = nil
        guard event.clickCount >= 2 || dragged else { return } // a plain click: the cursor stays unknown
        let started = watch.started
        Task { @MainActor [weak self] in
            // Let the app apply the selection first.
            try? await Task.sleep(for: .milliseconds(120))
            guard let self, let selected = await self.selectedText(pid: watch.pid, started: started), self.watch?.started == started,
                  var current = self.watch, var keys = current.keys else { return }
            keys.select(selected)
            current.keys = keys
            self.watch = current
        }
    }

    /// The text selected in the app: from Accessibility where it answers, else copied with ⌘C (the clipboard is put back),
    /// while the watch `started` then is still on.
    private func selectedText(pid: pid_t, started: Date) async -> String? {
        let selected = await withCheckedContinuation { (continuation: CheckedContinuation<String?, Never>) in
            reader.async {
                continuation.resume(returning: Self.focusedElement(pid: pid).flatMap { Self.string($0, kAXSelectedTextAttribute) })
            }
        }
        if let selected, !selected.isEmpty { return selected }
        guard watch?.started == started, !IsSecureEventInputEnabled() else { return nil }
        return await TextInserter.copySelection()
    }

    private func handle(_ event: NSEvent) {
        guard var watch, var keys = watch.keys else { return }
        watch.keyEvents += 1
        self.watch = watch
        let flags = event.modifierFlags.intersection(.deviceIndependentFlagsMask)
        let command = flags.contains(.command), option = flags.contains(.option), shift = flags.contains(.shift)
        let unit: TypedEdit.Unit = option ? .word : .character
        let key: TypedEdit.Key
        switch Int(event.keyCode) {
        case kVK_Return, kVK_ANSI_KeypadEnter: return finish(quiet: false, reason: "return")
        case kVK_Tab: return finish(quiet: false, reason: "tab")
        case kVK_Escape: return
        case kVK_Delete:
            guard !command else { return finish(quiet: false, reason: "key not followed") }
            key = .deleteBackward(unit)
        case kVK_ForwardDelete:
            guard !command else { return finish(quiet: false, reason: "key not followed") }
            key = .deleteForward(unit)
        case kVK_LeftArrow, kVK_RightArrow:
            guard !command, !flags.contains(.control) else { return finish(quiet: false, reason: "key not followed") }
            key = Int(event.keyCode) == kVK_LeftArrow ? .left(unit, extend: shift) : .right(unit, extend: shift)
        // By the letter the layout gives under ⌘, not by the key's place (see `CommandKeys`).
        case _ where command && KeyboardLayout.commandKeys.isKey(event.keyCode, for: "v"):
            guard let pasted = NSPasteboard.general.string(forType: .string) else { return finish(quiet: false, reason: "key not followed") }
            key = .insert(pasted)
        case _ where command && KeyboardLayout.commandKeys.isKey(event.keyCode, for: "c"):
            return
        default:
            // Other shortcuts (undo, select all…), up / down, Home / End, function keys.
            guard !command, !flags.contains(.control), let characters = event.characters, !characters.isEmpty,
                  !characters.unicodeScalars.contains(where: { (0xF700...0xF8FF).contains($0.value) || $0.properties.generalCategory == .control })
            else { return finish(quiet: false, reason: "key not followed") }
            guard Self.typesPlainText else { return finish(quiet: false, reason: "input method") }
            key = .insert(characters)
        }
        guard keys.knowsCursor else { return finish(quiet: false, reason: "clicked somewhere unknown") }
        guard keys.apply(key) else { return finish(quiet: false, reason: "cursor left the dictated text") }
        watch.keys = keys
        self.watch = watch
    }

    /// Whether the current input source types what the keys say: a keyboard layout, not an input method such as
    /// Pinyin, whose keys spell a word before it's chosen.
    private static var typesPlainText: Bool {
        guard let source = TISCopyCurrentKeyboardInputSource()?.takeRetainedValue(),
              let type = TISGetInputSourceProperty(source, kTISPropertyInputSourceType) else { return true }
        let value = Unmanaged<CFString>.fromOpaque(type).takeUnretainedValue()
        return CFEqual(value, kTISTypeKeyboardLayout)
    }

    // MARK: Accessibility

    /// Electron apps (Claude, Discord, Slack, VS Code…) build their accessibility tree when AXManualAccessibility is
    /// set, and it changes nothing else. Google Chrome and Firefox don't know that attribute; they switch theirs on when
    /// an assistive app reads their role. AXEnhancedUserInterface is left alone on purpose: it puts the app in
    /// screen-reader mode, which in Chromium apps such as Claude takes keyboard focus away from the field being typed in
    /// (seen by OpenWhispr).
    nonisolated private static func switchOnAccessibility(_ pid: pid_t) {
        let app = AXUIElementCreateApplication(pid)
        AXUIElementSetMessagingTimeout(app, 0.2)
        _ = string(app, kAXRoleAttribute)
        AXUIElementSetAttributeValue(app, "AXManualAccessibility" as CFString, kCFBooleanTrue)
    }

    /// The focused element of this app, asked of the app itself (some answer that but not the system-wide query), or
    /// else system-wide.
    nonisolated private static func focusedElement(pid: pid_t) -> AXUIElement? {
        guard AXIsProcessTrusted() else { return nil }
        for source in [AXUIElementCreateApplication(pid), AXUIElementCreateSystemWide()] {
            AXUIElementSetMessagingTimeout(source, 0.2)
            var value: CFTypeRef?
            guard AXUIElementCopyAttributeValue(source, kAXFocusedUIElementAttribute as CFString, &value) == .success,
                  let value, CFGetTypeID(value) == AXUIElementGetTypeID() else { continue }
            let element = value as! AXUIElement
            AXUIElementSetMessagingTimeout(element, 0.2)
            // A dormant Chromium tree reports the window itself as focused.
            if string(element, kAXRoleAttribute) == kAXWindowRole { continue }
            return element
        }
        return nil
    }

    /// The field's text: its value, or for editors that have none (rich text, web content), the text of its whole range.
    /// A text area says how long it is first: one well past what's watched (a big document, a terminal's scrollback) isn't
    /// copied to find that out. Twice as long, since this counts an emoji or a Windows line break as two; and only where
    /// the value is the text: a web page has a length too, and an empty value.
    nonisolated private static func text(of element: AXUIElement) -> FieldText {
        var count: CFTypeRef?
        let length = AXUIElementCopyAttributeValue(element, kAXNumberOfCharactersAttribute as CFString, &count) == .success
            ? count as? Int : nil
        if let length, length > 2 * maxFieldLength,
           [kAXTextAreaRole, kAXTextFieldRole].contains(string(element, kAXRoleAttribute)) { return .tooLong(length) }
        var value: CFTypeRef?
        if AXUIElementCopyAttributeValue(element, kAXValueAttribute as CFString, &value) == .success, let text = value as? String {
            return .text(text)
        }
        guard let length, length <= maxFieldLength + 1 else { return .unreadable }
        var range = CFRange(location: 0, length: length)
        guard let rangeValue = AXValueCreate(.cfRange, &range) else { return .unreadable }
        var text: CFTypeRef?
        guard AXUIElementCopyParameterizedAttributeValue(element, kAXStringForRangeParameterizedAttribute as CFString,
                                                         rangeValue, &text) == .success, let text = text as? String else { return .unreadable }
        return .text(text)
    }

    nonisolated private static func string(_ element: AXUIElement, _ attribute: String) -> String? {
        var value: CFTypeRef?
        guard AXUIElementCopyAttributeValue(element, attribute as CFString, &value) == .success else { return nil }
        return value as? String
    }

    nonisolated private static func isSecure(_ element: AXUIElement) -> Bool {
        var value: CFTypeRef?
        guard AXUIElementCopyAttributeValue(element, kAXSubroleAttribute as CFString, &value) == .success else { return false }
        return (value as? String) == kAXSecureTextFieldSubrole
    }

    /// An everyday English word, per the system spelling dictionary.
    static func isCommonWord(_ word: String) -> Bool {
        let checker = NSSpellChecker.shared
        return checker.checkSpelling(of: word.lowercased(), startingAt: 0, language: "en",
                                     wrap: false, inSpellDocumentWithTag: 0, wordCount: nil).location == NSNotFound
    }
}
