import Foundation

/// A vocabulary term learned from the user fixing a dictation, with what recognition heard instead.
public struct LearnedTerm: Codable, Identifiable, Equatable, Sendable {
    public var term: String
    public var heardAs: [String]
    public var date: Date
    public var id: String { term }

    public init(term: String, heardAs: [String], date: Date) {
        self.term = term
        self.heardAs = heardAs
        self.date = date
    }
}

/// Words' one list (WO-179): the vocabulary and the words learned from corrections, which are stored apart (as they were,
/// and as the sync files hold them) but are the same words, so the page shows each once. Also what ✕ on a row takes out
/// and what Undo puts back. The same on Windows (`WordList.cs`); both test suites read `testdata/word-list-cases.json`.
public enum WordList {
    /// From this many words on the page offers the segments All, Learned and Replacements over the list.
    public static let segmentsFrom = 12

    /// A word on the page: an entry of the vocabulary, a learned word that isn't in it, or both.
    public struct Row: Identifiable, Equatable, Sendable {
        /// The word, as it's written.
        public let term: String
        /// What it replaces, for a correction pair ("TypeList → Typeless").
        public let replaces: String?
        /// How and when it was learned; nil for a word the user added.
        public let learned: LearnedTerm?
        /// A learned word the vocabulary doesn't hold (✕ took it out of there only, before WO-179): it does nothing until
        /// it's added back.
        public let isMissing: Bool
        /// Its text (the entry as it's typed, and how it was misheard) as the search compares it: folded once, as the row is made (WO-190).
        let folded: ListFilter.Folded

        init(term: String, replaces: String?, learned: LearnedTerm?, isMissing: Bool) {
            self.term = term
            self.replaces = replaces
            self.learned = learned
            self.isMissing = isMissing
            folded = ListFilter.Folded(Self.searchText(term: term, replaces: replaces, learned: learned))
        }

        /// The entry as the vocabulary holds it, ignoring case: one row each.
        public var id: String { entry.text.lowercased() }

        var entry: VocabularyEntry { VocabularyEntry(heard: replaces, term: term) }

        /// What the search finds the row by: the entry as it's typed, and how it was misheard.
        private static func searchText(term: String, replaces: String?, learned: LearnedTerm?) -> String {
            ([VocabularyEntry(heard: replaces, term: term).text] + (learned?.heardAs ?? [])).joined(separator: " ")
        }
    }

    /// What the segments show.
    public enum Filter: String, CaseIterable, Sendable {
        case all, learned, replacements

        public func keeps(_ row: Row) -> Bool {
            switch self {
            case .all: return true
            case .learned: return row.learned != nil
            case .replacements: return row.replaces != nil
            }
        }
    }

    /// The rows, newest first: the vocabulary's entries from the last to the first, one per entry ignoring case, each
    /// learned word joined to its own entry, or to a pair that writes it when it has no entry of its own. A learned word
    /// the vocabulary doesn't hold stands over the next older learned word there is, or last.
    public static func rows(vocabulary: [String], learned: [LearnedTerm]) -> [Row] {
        let entries = vocabulary.map { VocabularyEntry($0) }.filter { !$0.term.isEmpty }
        var plain = Set<String>()
        var written = Set<String>()
        for entry in entries {
            let key = entry.term.lowercased()
            written.insert(key)
            if entry.heard == nil { plain.insert(key) }
        }
        var learnedByKey: [String: LearnedTerm] = [:]
        for term in learned { learnedByKey[term.term.lowercased()] = term }

        var rows: [Row] = []
        var seen = Set<String>()
        // The learned words already on a row, by the row's identity.
        var shownOn: [String: String] = [:]
        for entry in entries.reversed() {
            let key = entry.term.lowercased()
            guard seen.insert(entry.text.lowercased()).inserted else { continue }
            var match: LearnedTerm?
            if entry.heard == nil || (!plain.contains(key) && shownOn[key] == nil) { match = learnedByKey[key] }
            let row = Row(term: entry.term, replaces: entry.heard, learned: match, isMissing: false)
            if match != nil { shownOn[key] = row.id }
            rows.append(row)
        }

        // The learned words that aren't in the vocabulary, each over the row of the learned word before it.
        var over: [String: [Row]] = [:]
        var last: [Row] = []
        var older: String?
        var placed = Set<String>()
        for term in learned {
            let key = term.term.lowercased()
            if let row = shownOn[key] {
                older = row
            } else if !written.contains(key), !key.isEmpty, placed.insert(key).inserted {
                let row = Row(term: term.term, replaces: nil, learned: learnedByKey[key], isMissing: true)
                if let older { over[older, default: []].insert(row, at: 0) } else { last.insert(row, at: 0) }
            }
        }
        guard !placed.isEmpty else { return rows }
        return rows.flatMap { (over[$0.id] ?? []) + [$0] } + last
    }

    /// The query as the list compares it: a pair typed with any arrow finds the pair.
    public static func query(_ typed: String) -> String { VocabularyEntry.normalized(typed) }

    /// The rows a segment and the text in the field leave, in their order.
    public static func shown(_ rows: [Row], filter: Filter, query typed: String) -> [Row] {
        let kept = filter == .all ? rows : rows.filter { filter.keeps($0) }
        return ListFilter.filter(kept, query: query(typed), folded: { $0.folded })
    }

    /// How many words the page lists, which the segment All and the line under the list both say (WO-190), and how many of
    /// them are learned words the vocabulary doesn't hold, so nothing uses them.
    public struct Count: Equatable, Sendable {
        public let words: Int
        public let notInUse: Int
    }

    public static func count(_ rows: [Row]) -> Count {
        Count(words: rows.count, notInUse: rows.reduce(0) { $0 + ($1.isMissing ? 1 : 0) })
    }

    // MARK: Learning

    /// What the user's corrections teach: each word joins the learned words, or its misheard form the word already there,
    /// and the vocabulary when it doesn't hold it. That goes for a learned word something but the user took out of the
    /// vocabulary, too: corrected again, it's back in it (WO-190). One the user removed (`forgotten`) stays forgotten until
    /// they add it. Returns the words the vocabulary got.
    public static func learn(_ corrections: [Correction], into words: inout Words, at now: Date = Date()) -> [String] {
        var held = Set(VocabularyEntry.terms(words.vocabulary).map { $0.lowercased() })
        var added: [String] = []
        for correction in corrections {
            let term = correction.corrected.trimmingCharacters(in: .whitespacesAndNewlines)
            let key = term.lowercased()
            guard !key.isEmpty, !words.forgotten.contains(key) else { continue }
            if let index = words.learned.firstIndex(where: { $0.term.lowercased() == key }) {
                if !words.learned[index].heardAs.contains(correction.heard) { words.learned[index].heardAs.append(correction.heard) }
            } else {
                words.learned.append(LearnedTerm(term: term, heardAs: [correction.heard], date: now))
            }
            if held.insert(key).inserted {
                words.vocabulary.append(term)
                added.append(term)
            }
        }
        return added
    }

    // MARK: Removing

    /// What the page's list is made of: the vocabulary's entries, the learned words and the ones never to learn again
    /// (in lower case).
    public struct Words: Equatable, Sendable {
        public var vocabulary: [String]
        public var learned: [LearnedTerm]
        public var forgotten: Set<String>

        public init(vocabulary: [String], learned: [LearnedTerm], forgotten: Set<String>) {
            self.vocabulary = vocabulary
            self.learned = learned
            self.forgotten = forgotten
        }
    }

    /// What `remove` took out, for Undo.
    public struct Removal: Sendable {
        public let term: String
        let entry: UndoableRemoval<String>?
        let learned: UndoableRemoval<LearnedTerm>?
        /// The word is one not to learn again because of this removal.
        let forgot: Bool
        let removedAt: Date
    }

    /// ✕ on a row: the word is gone from the vocabulary and, if it was learned, from the learned words, and isn't learned
    /// again. Nil when neither held it any more.
    public static func remove(_ row: Row, from words: inout Words, at now: Date = Date()) -> Removal? {
        let id = row.id
        let isEntry = { (text: String) in VocabularyEntry.normalized(text).lowercased() == id }
        var entry: UndoableRemoval<String>?
        if let index = words.vocabulary.lastIndex(where: isEntry) {
            entry = UndoableRemoval<String>.remove(at: index, from: &words.vocabulary, at: now)
            // The same word twice (typed before imports kept them out): both go, one comes back.
            words.vocabulary.removeAll(where: isEntry)
        }
        var learned: UndoableRemoval<LearnedTerm>?
        var forgot = false
        if row.learned != nil {
            let key = row.term.lowercased()
            if let index = words.learned.lastIndex(where: { $0.term.lowercased() == key }) {
                learned = UndoableRemoval<LearnedTerm>.remove(at: index, from: &words.learned, at: now)
                words.learned.removeAll { $0.term.lowercased() == key }
            }
            forgot = words.forgotten.insert(key).inserted
        }
        guard entry != nil || learned != nil else { return nil }
        return Removal(term: row.term, entry: entry, learned: learned, forgot: forgot, removedAt: now)
    }

    /// Undo for `remove`: the word back at its place in both lists, and learnable again. Returns whether anything went
    /// back (nothing does once it has run out).
    @discardableResult
    public static func restore(_ removal: Removal, to words: inout Words, at now: Date = Date()) -> Bool {
        guard now.timeIntervalSince(removal.removedAt) < UndoableRemovals.lifetime else { return false }
        var changed = false
        if let entry = removal.entry,
           entry.restore(into: &words.vocabulary, at: now, isSame: {
               VocabularyEntry.normalized($0).lowercased() == VocabularyEntry.normalized($1).lowercased()
           }) != nil {
            changed = true
        }
        if let learned = removal.learned,
           learned.restore(into: &words.learned, at: now, isSame: { $0.term.lowercased() == $1.term.lowercased() }) != nil {
            changed = true
        }
        if removal.forgot, words.forgotten.remove(removal.term.lowercased()) != nil { changed = true }
        return changed
    }
}
