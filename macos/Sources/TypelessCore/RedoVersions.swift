import Foundation

/// A text a dictation had before a Redo (or "Use this version") replaced it (WO-142): what it was, what made it, and
/// enough of the record as it was to put it back. Kept on the History entry, newest first, at most `RedoVersions.limit`.
/// The same as the Windows app's, checked by `testdata/redo-version-cases.json`.
public struct EarlierVersion: Codable, Equatable, Sendable {
    /// What went in (or was copied) with this version: what Copy takes and History shows.
    public var text: String
    /// What made it, in the app's language when it was kept: "Clean-up · Standard", "Email reply", "Translated · German",
    /// "As said" (see `RedoVersions.label`); "Before the redo" for one an older version kept as `redoneFrom`.
    public var label: String
    /// When it was replaced; nil for one an older version kept, which didn't say.
    public var at: Date?
    /// The record's fields as they were, so "Use this version" puts the version back as it was made. All nil for one an
    /// older version kept (only its text is known).
    public var polishedText: String?
    public var insertedText: String?
    public var mode: String?
    public var targetLanguage: String?
    public var customModeName: String?
    public var customModeID: String?

    public init(text: String, label: String, at: Date? = nil, polishedText: String? = nil, insertedText: String? = nil,
                mode: String? = nil, targetLanguage: String? = nil, customModeName: String? = nil,
                customModeID: String? = nil) {
        self.text = text
        self.label = label
        self.at = at
        self.polishedText = polishedText
        self.insertedText = insertedText
        self.mode = mode
        self.targetLanguage = targetLanguage
        self.customModeName = customModeName
        self.customModeID = customModeID
    }
}

/// The earlier versions a Redo keeps (WO-142): newest first, at most `limit`, the oldest dropped, never the same text
/// twice and never the text the entry has now. As Windows'.
public enum RedoVersions {
    /// At most this many earlier versions per entry.
    public static let limit = 3
    /// History shows a version's text in at most this many lines, then "Show all" (`folds`).
    public static let foldedLines = 6
    /// About how many characters a line of a version's text holds in History's detail column, for `folds`.
    public static let charactersPerLine = 70

    /// Whether History folds a version's `text` at `foldedLines` behind "Show all": its lines, each counted as the lines it
    /// wraps to at `charactersPerLine`, are more than `foldedLines`. An estimate on the long side; a text it leaves whole
    /// is never cut.
    public static func folds(_ text: String) -> Bool {
        lines(text, past: foldedLines)
    }

    /// History shows a version's whole text ("Show all") in a box this many lines high at most, which then scrolls inside
    /// (`scrolls`, WO-150): a file's version can be 60,000 characters.
    public static let scrollLines = 16

    /// Whether History shows `text`, unfolded, in a box of `scrollLines` that scrolls (WO-150): it's estimated at more
    /// lines than that, as `folds` counts them. Below that, "Show all" just unfolds it.
    public static func scrolls(_ text: String) -> Bool {
        lines(text, past: scrollLines)
    }

    /// Whether `text` is estimated at more than `limit` lines, each paragraph counted as the lines it wraps to at
    /// `charactersPerLine`.
    private static func lines(_ text: String, past limit: Int) -> Bool {
        var lines = 0
        for paragraph in text.split(separator: "\n", omittingEmptySubsequences: false) {
            lines += max(1, (paragraph.count + charactersPerLine - 1) / charactersPerLine)
            if lines > limit { return true }
        }
        return false
    }

    /// What History keys an unfolded version by (WO-150): when it was replaced and its text, so a redo, which moves every
    /// version down one, never unfolds another one. The same text kept at two times gives two keys.
    public static func unfoldKey(_ version: EarlierVersion) -> String {
        let at = version.at.map { String(Int64(($0.timeIntervalSince1970 * 1000).rounded())) } ?? "-"
        return at + "\n" + version.text
    }

    /// How History draws a version (WO-164), from one walk of its text that stops early: a long version is 60,000
    /// characters, and there are 3.
    public struct VersionDisplay: Equatable, Sendable {
        /// What History keys an unfolded version by: when it was replaced (in ms, "-" when unknown), its UTF-8 length and a
        /// 64-bit FNV-1a hash of its UTF-8, as "1766397600000:42:9f3a…". The same text at two times gives two keys.
        public let key: String
        /// As `folds`.
        public let folds: Bool
        /// As `scrolls`.
        public let scrolls: Bool
        /// What a folded version draws: the shortest prefix that covers `foldedLines` + 1 whole estimated lines, at most
        /// (`foldedLines` + 1) × `charactersPerLine` characters, cut at a character; the whole text when that's shorter.
        /// The line limit still cuts it, with "…".
        public let preview: String
    }

    /// How History draws `version` (WO-164): its key, whether it folds and scrolls (as `folds` and `scrolls` count, but
    /// stopping once past `scrollLines`), and its folded preview. Characters are Swift's `Character`s (Windows'
    /// `Graphemes`); "\n" or "\r\n" ends a line. As Windows', checked by `testdata/redo-version-cases.json`.
    public static func display(_ version: EarlierVersion) -> VersionDisplay {
        let text = version.text
        let at = version.at.map { String(Int64(($0.timeIntervalSince1970 * 1000).rounded())) } ?? "-"
        var hash: UInt64 = 0xcbf2_9ce4_8422_2325
        var length = 0
        for byte in text.utf8 {
            hash = (hash ^ UInt64(byte)) &* 0x0000_0100_0000_01b3
            length += 1
        }
        let digits = String(hash, radix: 16)
        let key = at + ":" + String(length) + ":" + String(repeating: "0", count: max(0, 16 - digits.count)) + digits
        let previewLines = foldedLines + 1
        let previewLimit = previewLines * charactersPerLine
        var completed = 0
        var characters = 0
        var count = 0
        var previewEnd: String.Index?
        var past = false
        var index = text.startIndex
        while index < text.endIndex {
            let character = text[index]
            let next = text.index(after: index)
            let newline = character == "\n" || character == "\r\n"
            if newline {
                completed += max(1, (characters + charactersPerLine - 1) / charactersPerLine)
                characters = 0
            } else {
                characters += 1
            }
            count += 1
            if previewEnd == nil {
                if newline {
                    if completed >= previewLines || count >= previewLimit { previewEnd = index }
                } else if completed + characters / charactersPerLine >= previewLines || count >= previewLimit {
                    previewEnd = next
                }
            }
            if completed + (characters + charactersPerLine - 1) / charactersPerLine > scrollLines {
                past = true
                break
            }
            index = next
        }
        let lines = past ? scrollLines + 1 : completed + max(1, (characters + charactersPerLine - 1) / charactersPerLine)
        let preview = previewEnd.map { String(text[..<$0]) } ?? text
        return VersionDisplay(key: key, folds: lines > foldedLines, scrolls: lines > scrollLines, preview: preview)
    }

    /// Whether re-transcribing a file keeps the text it has, `current`, as its newest earlier version before the new
    /// transcript replaces it (WO-147): when it isn't blank and isn't the new transcript itself (scalar by scalar). A
    /// mode's notes from an hour of audio are kept so; a plain transcript the same as the new one isn't.
    public static func keptBeforeRetranscribe(current: String, newTranscript: String) -> Bool {
        !current.allSatisfy(\.isWhitespace) && !same(current, newTranscript)
    }

    /// Whether a retry of a dictation that comes to nothing (stopped with Esc, failed, nothing heard) leaves the entry as it
    /// was: when it was finished and has its text, `current`. Saved as cancelled it would go within a day, and a failed
    /// run's half a transcript or an empty one would take the text's place.
    public static func keptThroughRetry(finished: Bool, current: String) -> Bool {
        finished && !current.allSatisfy(\.isWhitespace)
    }

    /// `versions` without the one that reads as `current`, the text the entry has now; nil when none is left. A retry keeps
    /// the text it replaces before the new one is ready, which may then turn out the same.
    public static func without(_ current: String, in versions: [EarlierVersion]?) -> [EarlierVersion]? {
        guard let kept = versions?.filter({ !same($0.text, current) }), !kept.isEmpty else { return nil }
        return kept
    }

    /// `versions` with `earlier` put first: a version with the same text (scalar by scalar) goes, so it's kept once, as
    /// the newest; so does one whose text is `current`'s, the text the entry has now. A blank `earlier` isn't kept. At
    /// most `limit`, the oldest dropped.
    public static func push(_ earlier: EarlierVersion, into versions: [EarlierVersion], current: String? = nil) -> [EarlierVersion] {
        var kept = versions.filter { version in
            !same(version.text, earlier.text) && !(current.map { same(version.text, $0) } ?? false)
        }
        if !earlier.text.allSatisfy(\.isWhitespace), !(current.map { same(earlier.text, $0) } ?? false) {
            kept.insert(earlier, at: 0)
        }
        return Array(kept.prefix(limit))
    }

    /// An entry's earlier versions as it was read: `versions` when it has them; otherwise the one text an older version
    /// kept as `redoneFrom` (WO-136), labelled `label` ("Before the redo") with no time; otherwise none. At most `limit`.
    public static func loaded(_ versions: [EarlierVersion]?, redoneFrom: String?, label: String) -> [EarlierVersion] {
        if let versions, !versions.isEmpty { return Array(versions.prefix(limit)) }
        guard let redoneFrom, !redoneFrom.allSatisfy(\.isWhitespace) else { return [] }
        return [EarlierVersion(text: redoneFrom, label: label)]
    }

    /// "Use this version": the version at `index` comes out of `versions` to be the entry's text, and `current`, the
    /// entry's text as it is now, goes in as the newest. Nil when there's no such version.
    public static func use(_ index: Int, of versions: [EarlierVersion],
                           current: EarlierVersion) -> (chosen: EarlierVersion, versions: [EarlierVersion])? {
        guard versions.indices.contains(index) else { return nil }
        let chosen = versions[index]
        var rest = versions
        rest.remove(at: index)
        return (chosen, push(current, into: rest, current: chosen.text))
    }

    /// What made a text, for its label: the mode's name for a mode's (`modeName`), "Translated · German" for a translation,
    /// "As said" for the transcript as it was said (`asSaid`, or `strength` off), and "Clean-up · Standard" otherwise.
    public static func label(modeName: String?, translation: TranslationTarget?, asSaid: Bool, strength: PolishStrength) -> String {
        if let name = modeName.map(CustomModes.trimmedName), !name.isEmpty { return name }
        if let translation {
            let language = translation.localizedName()
            return L("翻译 · \(language)", "Translated · \(language)")
        }
        if asSaid || strength == .off { return L("原话", "As said") }
        let name = strength.displayName
        return L("整理 · \(name)", "Clean-up · \(name)")
    }

    private static func same(_ a: String, _ b: String) -> Bool {
        a.unicodeScalars.elementsEqual(b.unicodeScalars)
    }
}
