import Foundation

/// WO-62: the vocabulary and snippets another dictation app exported, read from a file the user picks, so switching to
/// OpenTypeless doesn't mean typing them in again. Only formats each app documents (or, for an open-source app, defines
/// in its code) are read; nothing is read from another app's own folders. Correction pairs become the vocabulary's
/// "heard → written" entries (`VocabularyEntry`), snippets become snippets. What the file holds is then planned like any
/// vocabulary import (`VocabularyTransfer.plan`, `plan(snippets:existing:)`), so the user sees what's new, what's
/// already there and what's left out before anything is saved. Same as Windows' `AppImport`.
///
/// - Wispr Flow (docs.wisprflow.ai, "How Do I Bulk Import Dictionary Items and Snippets?"): the dictionary as a CSV
///   without a header, a word per row or `misspelling,correction`, surrounding spaces trimmed, quoted fields allowed;
///   snippets as a JSON array of objects with string `name` and `text` (other fields ignored).
/// - VoiceInk (Dictionary › Dictionary Data › Export; `DictionaryArchive.swift` in its source): a JSON object with
///   `"format": "voiceink.dictionary"`, `"schemaVersion": 1`, `vocabulary` [{`term`}] and `replacements`
///   [{`sources`: [String], `replacement`}].
/// - Aqua Voice (aquavoice.com/docs/cli, "Import and export"): `.txt` a word per line (`#` starts a comment) or
///   `from<tab>to`; `.csv`/`.tsv` words in the first column or `from,to` rows, a `from,to` header skipped; `.json` a list
///   of words or of `{"from", "to"}` objects.
public enum AppImport {
    /// The app a file comes from: the user says which, so a file is never read the wrong way.
    public enum Source: String, CaseIterable, Sendable {
        case wisprFlow, voiceInk, aquaVoice

        /// The name shown in the menu and the preview.
        public var name: String {
            switch self {
            case .wisprFlow: return "Wispr Flow"
            case .voiceInk: return "VoiceInk"
            case .aquaVoice: return "Aqua Voice"
            }
        }

        /// The files its exports come as.
        public var extensions: [String] {
            switch self {
            case .wisprFlow: return ["csv", "json"]
            case .voiceInk: return ["json"]
            case .aquaVoice: return ["txt", "csv", "tsv", "json"]
            }
        }
    }

    /// What a file holds.
    public struct File: Sendable, Equatable {
        /// Vocabulary entries in the file's order: terms, and pairs as "heard → written".
        public var entries: [String] = []
        /// Snippets in the file's order.
        public var snippets: [Snippet] = []
        /// Entries that hold a comma or a line break (the vocabulary is a comma-separated list, so it can't keep them), or an
        /// arrow (it would be read back as another pair).
        public var unusable = 0
        /// Entries that couldn't be read (a correction without what it corrects, a snippet without its name or text).
        public var unreadable = 0

        public init(entries: [String] = [], snippets: [Snippet] = [], unusable: Int = 0, unreadable: Int = 0) {
            self.entries = entries
            self.snippets = snippets
            self.unusable = unusable
            self.unreadable = unreadable
        }

        public var isEmpty: Bool { entries.isEmpty && snippets.isEmpty && unusable == 0 && unreadable == 0 }
    }

    /// What importing snippets does.
    public struct SnippetPlan: Sendable, Equatable {
        /// The new snippets, each trigger once, in the file's order.
        public var added: [Snippet] = []
        /// Snippets already there, the same trigger with the same text.
        public var known = 0
        /// Snippets left out because one with the same trigger and other text is already there: that one is kept.
        public var conflicting = 0
        /// Snippets left out for a trigger longer than `SnippetExpander.maxTriggerLength` or a text longer than
        /// `SnippetExpander.maxExpansionLength`.
        public var tooLong = 0

        public init(added: [Snippet] = [], known: Int = 0, conflicting: Int = 0, tooLong: Int = 0) {
            self.added = added
            self.known = known
            self.conflicting = conflicting
            self.tooLong = tooLong
        }
    }

    /// The file's entries and snippets, read as `source` exports them (`fileExtension` without the dot). Nil when the
    /// file isn't in a format that app writes, such as a JSON file of another shape.
    public static func read(_ text: String, fileExtension: String, source: Source) -> File? {
        let kind = fileExtension.lowercased()
        switch source {
        case .wisprFlow:
            if kind == "json" { return wisprSnippets(text) }
            return kind == "csv" ? table(CSV.rows(text, separator: ","), skipsFromTo: false) : nil
        case .voiceInk:
            return kind == "json" ? voiceInk(text) : nil
        case .aquaVoice:
            switch kind {
            case "json": return aquaJSON(text)
            case "csv": return table(CSV.rows(text, separator: ","), skipsFromTo: true)
            case "tsv": return table(CSV.rows(text, separator: "\t"), skipsFromTo: true)
            case "txt": return aquaText(text)
            default: return nil
            }
        }
    }

    /// What importing `imported` next to `existing` does. Triggers are compared the way they're found in a dictation
    /// (`SnippetExpander.key`: any case, full- or half-width).
    public static func plan(snippets imported: [Snippet], existing: [Snippet]) -> SnippetPlan {
        var have: [String: String] = [:]
        for snippet in existing {
            let key = SnippetExpander.key(snippet.trigger)
            if !key.isEmpty, have[key] == nil { have[key] = snippet.expansion }
        }
        var seen = Set<String>()
        var plan = SnippetPlan()
        for snippet in imported {
            let key = SnippetExpander.key(snippet.trigger)
            guard !key.isEmpty, seen.insert(key).inserted else { continue }
            if let expansion = have[key] {
                if expansion == snippet.expansion { plan.known += 1 } else { plan.conflicting += 1 }
            } else if snippet.trigger.utf16.count > SnippetExpander.maxTriggerLength
                        || snippet.expansion.utf16.count > SnippetExpander.maxExpansionLength {
                plan.tooLong += 1
            } else {
                plan.added.append(snippet)
            }
        }
        return plan
    }

    // MARK: Formats

    /// Rows of a word, or of what was heard and what's written (Wispr Flow's dictionary, Aqua Voice's tables). Columns
    /// past the second are ignored, as Wispr ignores a trailing comma.
    private static func table(_ rows: [[String]], skipsFromTo: Bool) -> File {
        var rows = rows
        if skipsFromTo, let header = rows.first, header.count >= 2,
           trimmed(header[0]).lowercased() == "from", trimmed(header[1]).lowercased() == "to" {
            rows.removeFirst()
        }
        var file = File()
        for row in rows {
            add(heard: row.first ?? "", written: row.count > 1 ? row[1] : "", to: &file)
        }
        return file
    }

    /// Aqua Voice's text files: a word or phrase per line, `#` starting a comment, or `from<tab>to`.
    private static func aquaText(_ text: String) -> File {
        var file = File()
        for line in lines(text) {
            if trimmed(line).hasPrefix("#") { continue }
            let columns = line.components(separatedBy: "\t")
            add(heard: columns[0], written: columns.count > 1 ? columns[1] : "", to: &file)
        }
        return file
    }

    /// Wispr Flow's snippets: `[{"name": …, "text": …}]`.
    private static func wisprSnippets(_ text: String) -> File? {
        guard let items = json(text) as? [Any] else { return nil }
        var file = File()
        for item in items {
            guard let object = item as? [String: Any], let name = object["name"] as? String, let body = object["text"] as? String,
                  !trimmed(name).isEmpty, !trimmed(body).isEmpty else {
                file.unreadable += 1
                continue
            }
            file.snippets.append(Snippet(trigger: trimmed(name), expansion: body))
        }
        return file
    }

    /// VoiceInk's dictionary archive, schema version 1.
    private static func voiceInk(_ text: String) -> File? {
        guard let root = json(text) as? [String: Any], root["format"] as? String == "voiceink.dictionary",
              let version = root["schemaVersion"] as? NSNumber, !isBool(version), version.doubleValue == 1 else { return nil }
        var file = File()
        for item in root["vocabulary"] as? [Any] ?? [] {
            guard let term = (item as? [String: Any])?["term"] as? String, !trimmed(term).isEmpty else {
                file.unreadable += 1
                continue
            }
            add(heard: term, written: "", to: &file)
        }
        for item in root["replacements"] as? [Any] ?? [] {
            guard let object = item as? [String: Any], let replacement = object["replacement"] as? String,
                  !trimmed(replacement).isEmpty, let sources = object["sources"] as? [Any] else {
                file.unreadable += 1
                continue
            }
            for source in sources {
                guard let heard = source as? String, !trimmed(heard).isEmpty else {
                    file.unreadable += 1
                    continue
                }
                add(heard: heard, written: replacement, to: &file)
            }
        }
        return file
    }

    /// What Aqua Voice's import takes as JSON: a list of words, or of `{"from": …, "to": …}`.
    private static func aquaJSON(_ text: String) -> File? {
        guard let items = json(text) as? [Any] else { return nil }
        var file = File()
        for item in items {
            if let word = item as? String, !trimmed(word).isEmpty {
                add(heard: word, written: "", to: &file)
            } else if let object = item as? [String: Any], let from = object["from"] as? String, let to = object["to"] as? String,
                      !trimmed(from).isEmpty, !trimmed(to).isEmpty {
                add(heard: from, written: to, to: &file)
            } else {
                file.unreadable += 1
            }
        }
        return file
    }

    // MARK: Helpers

    /// A row: a term (`written` empty), or a pair; a blank row is nothing, and a correction without what it corrects
    /// can't be read. A pair whose sides are the same is that word; one that only fixes the case (github → GitHub) stays
    /// a pair (round 13c SF-6). One holding an arrow would be read back as another pair ("C->D" as C → D), so it's left
    /// out like one holding a comma (SF-5).
    private static func add(heard rawHeard: String, written rawWritten: String, to file: inout File) {
        let heard = trimmed(rawHeard), written = trimmed(rawWritten)
        if heard.isEmpty {
            if !written.isEmpty { file.unreadable += 1 }
            return
        }
        if holdsSeparator(heard) || holdsSeparator(written) || holdsArrow(heard) || holdsArrow(written) {
            file.unusable += 1
        } else if written.isEmpty || heard.unicodeScalars.elementsEqual(written.unicodeScalars) {
            file.entries.append(written.isEmpty ? heard : written)
        } else {
            file.entries.append(VocabularyEntry(heard: heard, term: written).text)
        }
    }

    /// Where the vocabulary field splits (see `VocabularyTransfer`).
    private static func holdsSeparator(_ text: String) -> Bool {
        text.unicodeScalars.contains { $0 == "," || $0 == "，" || $0 == "\n" || $0 == "\r" }
    }

    /// Where a vocabulary entry splits into a pair (`VocabularyEntry.arrows`).
    private static func holdsArrow(_ text: String) -> Bool {
        VocabularyEntry.arrows.contains { text.contains($0) }
    }

    private static func trimmed(_ text: String) -> String { text.trimmingCharacters(in: .whitespacesAndNewlines) }

    /// The lines of a text, at CRLF, LF or CR.
    private static func lines(_ text: String) -> [String] {
        text.replacingOccurrences(of: "\r\n", with: "\n").replacingOccurrences(of: "\r", with: "\n").components(separatedBy: "\n")
    }

    private static func json(_ text: String) -> Any? {
        try? JSONSerialization.jsonObject(with: Data(text.utf8), options: [.fragmentsAllowed])
    }

    /// JSON's `true` comes back as a number too.
    private static func isBool(_ number: NSNumber) -> Bool {
        CFGetTypeID(number) == CFBooleanGetTypeID()
    }
}
