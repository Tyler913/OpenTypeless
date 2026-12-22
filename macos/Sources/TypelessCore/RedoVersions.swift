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
        var lines = 0
        for paragraph in text.split(separator: "\n", omittingEmptySubsequences: false) {
            lines += max(1, (paragraph.count + charactersPerLine - 1) / charactersPerLine)
            if lines > foldedLines { return true }
        }
        return false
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
