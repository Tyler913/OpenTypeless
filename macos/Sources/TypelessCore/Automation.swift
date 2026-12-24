import Foundation

/// What an `opentypeless://` link asks for: from Shortcuts, a launcher, a script, a Stream Deck button or a browser.
/// Both apps take the same links (testdata/app-link-cases.json). A link that would open the microphone (`start`,
/// `toggle`) only works while the user lets links start dictation, since any web page can offer one.
public enum AppLink: Equatable, Sendable {
    /// Starts a dictation that runs until it's finished (the hotkey, `stop`, the capsule's ↑), as a tap of the hotkey does.
    case start
    /// Starts a dictation between dictations, or finishes the one recording.
    case toggle
    /// Finishes the dictation that's recording; its text goes in as usual.
    case stop
    /// Cancels the dictation under way, as Esc does.
    case cancel
    /// "Paste last dictation" (see `LastDictation`).
    case pasteLast
    /// "Undo last insertion" (see `InsertionUndo`).
    case undoLast
    /// Cleans up the last dictation's transcript again, or translates it (see `RedoChoice`).
    case redoLast(RedoChoice)
    case scratchpad
    case settings

    public static let scheme = "opentypeless"

    /// Longer than any link anyone writes: a link past this is taken for nothing.
    static let maxLength = 2000

    /// Whether this link opens the microphone, so it waits for the user's "let links start dictation" (a toggle only
    /// opens it between dictations, but the link can't say which it will find).
    public var opensMicrophone: Bool {
        switch self {
        case .start, .toggle: return true
        default: return false
        }
    }

    /// Whether this link waits for the user's "let links start dictation": a link that opens the microphone, and one
    /// that pastes, takes back or redoes the last dictation, since any web page can offer a link and paste-last would
    /// put the last dictation into that page. Stop, cancel, the Scratchpad and Settings always work.
    public var needsPermission: Bool {
        switch self {
        case .start, .toggle, .pasteLast, .undoLast, .redoLast: return true
        case .stop, .cancel, .scratchpad, .settings: return false
        }
    }

    /// The link read from `link` ("opentypeless://redo-last?cleanup=light"); nil for another scheme, an action this
    /// version doesn't know, or a redo that says none of how to clean up, what to translate into and which of the speaker's
    /// modes to run (or says more than one).
    /// The action and the names of its parameters are read without regard to case.
    public init?(_ link: String) {
        guard let parts = Self.split(link) else { return nil }
        let query = parts.query
        switch parts.action {
        case "start": self = .start
        case "toggle": self = .toggle
        case "stop": self = .stop
        case "cancel": self = .cancel
        case "paste-last": self = .pasteLast
        case "undo-last": self = .undoLast
        case "scratchpad": self = .scratchpad
        case "settings": self = .settings
        case "redo-last":
            switch (query["cleanup"], query["translate"], query["mode"]) {
            case let (level?, nil, nil):
                guard let strength = PolishStrength(rawValue: level.trimmingCharacters(in: .whitespacesAndNewlines).lowercased())
                else { return nil }
                self = .redoLast(.cleanUp(strength))
            case let (nil, language?, nil):
                guard let target = TranslationTarget(language) else { return nil }
                self = .redoLast(.translate(target))
            case let (nil, nil, mode?):
                // One of the speaker's own modes (WO-136), by its ID or its name (see `RedoChoice.customMode`).
                let key = mode.trimmingCharacters(in: .whitespacesAndNewlines)
                guard !key.isEmpty else { return nil }
                self = .redoLast(.mode(key))
            default:
                return nil
            }
        default:
            return nil
        }
    }

    /// Where an `opentypeless://settings?page=…` link opens (WO-100, WO-217): the page's raw value or `modes/<pane>`, the
    /// names 3.25 and earlier used mapped to today's (`SettingsPages.target`); nil for any other link, a settings link with no page,
    /// or a page this version doesn't know (the window then opens on the page it showed last).
    public static func settingsPage(_ link: String) -> String? {
        guard let parts = split(link), parts.action == "settings", let page = parts.query["page"] else { return nil }
        return SettingsPages.target(page)
    }

    /// The action (lower case) and the query (names in lower case, values decoded) of an opentypeless: link; nil for
    /// another scheme or a link that's too long.
    private static func split(_ link: String) -> (action: String, query: [String: String])? {
        let text = link.trimmingCharacters(in: .whitespacesAndNewlines)
        let prefix = Self.scheme + ":"
        guard text.count <= maxLength, text.lowercased().hasPrefix(prefix) else { return nil }
        var rest = Substring(text.dropFirst(prefix.count))
        if let hash = rest.firstIndex(of: "#") { rest = rest[..<hash] }
        while rest.hasPrefix("/") { rest = rest.dropFirst() }
        let parts = rest.split(separator: "?", maxSplits: 1, omittingEmptySubsequences: false)
        var action = String(parts.first ?? "").lowercased()
        while action.hasSuffix("/") { action.removeLast() }
        var query: [String: String] = [:]
        if parts.count > 1 {
            for pair in parts[1].split(separator: "&") {
                let field = pair.split(separator: "=", maxSplits: 1, omittingEmptySubsequences: false)
                let name = decode(field[0]).lowercased()
                guard !name.isEmpty, query[name] == nil else { continue }
                query[name] = field.count > 1 ? decode(field[1]) : ""
            }
        }
        return (action, query)
    }

    /// A query value: "+" is a space, then percent escapes are decoded (left as they are when they aren't valid).
    private static func decode(_ value: Substring) -> String {
        let spaced = value.replacingOccurrences(of: "+", with: " ")
        return spaced.removingPercentEncoding ?? spaced
    }

    /// The links, as Settings lists them for copying.
    public static let examples = [
        "opentypeless://start", "opentypeless://toggle", "opentypeless://stop", "opentypeless://cancel",
        "opentypeless://paste-last", "opentypeless://undo-last", "opentypeless://redo-last?cleanup=polished",
        "opentypeless://redo-last?translate=en", "opentypeless://scratchpad", "opentypeless://settings",
    ]
}

/// How "Redo last dictation" makes the new text from the transcript it kept: cleaned up at another strength (`.off` is
/// the transcript as it was heard), translated, or run through one of the speaker's own modes.
public enum RedoChoice: Equatable, Sendable {
    case cleanUp(PolishStrength)
    case translate(TranslationTarget)
    /// One of the speaker's own modes (WO-136): its `CustomMode.id` from History's menu, or its ID or name from a link
    /// (`redo-last?mode=Email+reply`). The record's raw transcript goes through the mode's own request
    /// (`CustomModePrompt`), billed as a clean-up.
    case mode(String)

    /// The mode a `.mode` choice names among `modes`: the one with that ID, else the one with that name (trimmed, whatever
    /// the case of its letters), while it's on; nil for any other choice, or when no such mode is on.
    public func customMode(in modes: [CustomMode]) -> CustomMode? {
        guard case let .mode(key) = self else { return nil }
        let on = modes.filter(\.isOn)
        if let byID = on.first(where: { $0.id == key }) { return byID }
        let name = CustomModes.trimmedName(key).lowercased()
        guard !name.isEmpty else { return nil }
        return on.first { CustomModes.trimmedName($0.name).lowercased() == name }
    }

    /// The ID of the mode a `.mode` choice names; nil for any other choice.
    public var modeKey: String? {
        if case let .mode(key) = self { return key }
        return nil
    }

    /// Whether it needs the clean-up model (a request, which costs): everything but the plain transcript.
    public var usesCleanUpModel: Bool { self != .cleanUp(.off) }

    /// The language it translates into; nil for a clean-up.
    public var translationTarget: TranslationTarget? {
        if case let .translate(target) = self { return target }
        return nil
    }

    public var isTranslation: Bool { translationTarget != nil }
}

extension LastDictation {
    /// The entry "Redo last dictation" works on, of `entries` (newest first, as History keeps them): the newest dictation
    /// that finished with a transcript (`hasText` is the transcript's here, not the text that went in). Edits of a
    /// selection and transcribed files are passed over, as are dictations under way, failed or cancelled.
    public static func redoable(_ entries: [Entry]) -> Int? {
        entries.firstIndex { !$0.isCommand && !$0.isFile && $0.kind == .finished && $0.hasText }
    }
}

/// "Undo last insertion": takes back the newest text the app put at a cursor, with the app's own Undo (⌘Z, Ctrl+Z),
/// which takes a paste back as one step. Only in the app it went into, while it's in front, for five minutes, and only
/// while the text just before the cursor still ends with it, where that text can be read (where it can't, the app's
/// Undo is trusted).
public enum InsertionUndo {
    /// How long an insertion can be taken back.
    public static let window: TimeInterval = 300

    /// Text the app put at the cursor: `app` names where (macOS: the process ID; Windows: the window), `at` is when, in
    /// seconds of the system's uptime.
    public struct Insertion: Equatable, Sendable {
        public var text: String
        public var app: String
        public var at: TimeInterval

        public init(text: String, app: String, at: TimeInterval) {
            self.text = text
            self.app = app
            self.at = at
        }
    }

    public enum Verdict: String, Equatable, Sendable {
        /// Press the app's Undo.
        case undo
        /// Nothing was put in since the app started, or it was taken back already.
        case nothing
        /// Longer ago than `window`.
        case expired
        /// Another app is in front.
        case otherApp
        /// The text before the cursor no longer ends with what went in: it was edited, or the cursor moved.
        case changed
    }

    /// Whether `last` can be taken back now. `textBeforeCursor`: the text just before the cursor in the focused field,
    /// at least as long as the insertion, or nil where it can't be read.
    public static func check(_ last: Insertion?, frontApp: String?, now: TimeInterval, textBeforeCursor: String?) -> Verdict {
        guard let last else { return .nothing }
        guard now >= last.at, now - last.at <= window else { return .expired }
        guard frontApp == last.app else { return .otherApp }
        if let textBeforeCursor, !endsWith(textBeforeCursor, last.text) { return .changed }
        return .undo
    }

    /// Whether `text` ends with `insertion`, with runs of white space (line breaks included) counted as one space, and
    /// any at either end left out: fields turn line breaks into their own, and some trim or add a space as text goes in.
    /// Only the last 2,000 characters are compared.
    static func endsWith(_ text: String, _ insertion: String) -> Bool {
        let want = collapsed(insertion)
        guard !want.isEmpty else { return true }
        return collapsed(text).hasSuffix(String(want.suffix(2000)))
    }

    private static func collapsed(_ text: String) -> String {
        text.components(separatedBy: .whitespacesAndNewlines).filter { !$0.isEmpty }.joined(separator: " ")
    }
}
