import Foundation

/// A note in the Scratchpad: plain text, when it was made and when it was last changed.
public struct ScratchpadNote: Equatable, Sendable, Identifiable {
    public var id: String
    public var text: String
    public var created: Date
    public var modified: Date
    /// The local day ("2026-11-07") whose dictations that had nowhere to go are added to this note (see
    /// `Scratchpad.capture`); nil for a note the user started.
    public var captureDay: String?
    /// When it was deleted. A deleted note is never listed; it's kept a while (see `Scratchpad.keepDeleted`) so Undo can
    /// bring it back.
    public var deleted: Date?

    public init(id: String, text: String, created: Date, modified: Date, captureDay: String? = nil, deleted: Date? = nil) {
        self.id = id
        self.text = text
        self.created = created
        self.modified = modified
        self.captureDay = captureDay
        self.deleted = deleted
    }

    /// Its first line with text (see `Scratchpad.title(of:)`); "" for an empty note.
    public var title: String { Scratchpad.title(of: text) }
    /// Nothing but spaces and line breaks in it.
    public var isBlank: Bool { Scratchpad.title(of: text).isEmpty }
    /// "128 words", counted as Home counts words; nil when there are none.
    public var length: String? {
        let words = WordCount.count(text)
        guard words > 0 else { return nil }
        let count = UsageFormat.count(words)
        return words == 1 ? L("1 字", "1 word") : L("\(count) 字", "\(count) words")
    }
}

/// The Scratchpad's notes, as `scratchpad.json` in the data folder keeps them: plain text, listed by when they were last
/// edited. Times are whole seconds (as the file stores them), so a note is listed in the same place after a relaunch.
/// The Windows app ports this line by line; `testdata/scratchpad-cases.json` holds cases both test suites read.
public struct Scratchpad: Equatable, Sendable {
    /// Every note, deleted ones included, in the order the file keeps them (a new note last).
    public private(set) var entries: [ScratchpadNote]
    /// The file is there but couldn't be read (or a damaged one couldn't be moved aside): the notes standing in for it
    /// are never saved over it (see `joinSaved`).
    public var isUnreadable = false

    /// How long a deleted note is kept for Undo.
    public static let keepDeleted: TimeInterval = 30 * 24 * 3600
    /// The most characters a title shows; the list cuts it shorter to fit.
    public static let titleLength = 80

    public init(entries: [ScratchpadNote] = []) {
        self.entries = entries
    }

    /// The notes to list: not deleted, the last edited first (then the last made, then the one further down the file).
    public var notes: [ScratchpadNote] {
        entries.enumerated()
            .filter { $0.element.deleted == nil }
            .sorted { a, b in
                if a.element.modified != b.element.modified { return a.element.modified > b.element.modified }
                if a.element.created != b.element.created { return a.element.created > b.element.created }
                return a.offset > b.offset
            }
            .map(\.element)
    }

    public func note(_ id: String) -> ScratchpadNote? {
        entries.first { $0.id == id }
    }

    /// A new, empty note, made `now`.
    @discardableResult
    public mutating func add(now: Date = Date(), id: String = UUID().uuidString) -> ScratchpadNote {
        let stamp = Self.stamp(now)
        let note = ScratchpadNote(id: id, text: "", created: stamp, modified: stamp)
        entries.append(note)
        return note
    }

    /// The note's text as the user edited it; it counts as edited `now` only when the text changed.
    public mutating func setText(_ text: String, of id: String, now: Date = Date()) {
        guard let index = entries.firstIndex(where: { $0.id == id }), entries[index].text != text else { return }
        entries[index].text = text
        entries[index].modified = Self.stamp(now)
    }

    /// Takes the note off the list; `restore` brings it back.
    public mutating func delete(_ id: String, now: Date = Date()) {
        guard let index = entries.firstIndex(where: { $0.id == id }) else { return }
        entries[index].deleted = Self.stamp(now)
    }

    public mutating func restore(_ id: String) {
        guard let index = entries.firstIndex(where: { $0.id == id }) else { return }
        entries[index].deleted = nil
    }

    /// Drops the notes left empty (a new note never typed in), but `id`'s, the one being edited.
    public mutating func removeBlank(except id: String? = nil) {
        entries.removeAll { $0.isBlank && $0.id != id }
    }

    /// A dictation that had nowhere to go: added to the end of the note for `day` (the local date, "2026-11-07"), or a
    /// new note for that day when there's none (or it was deleted). Returns the note's ID.
    @discardableResult
    public mutating func capture(_ text: String, day: String, now: Date = Date(), newID: String = UUID().uuidString) -> String {
        let stamp = Self.stamp(now)
        if let index = entries.lastIndex(where: { $0.captureDay == day && $0.deleted == nil }) {
            entries[index].text = Self.appending(text, to: entries[index].text)
            entries[index].modified = stamp
            return entries[index].id
        }
        entries.append(ScratchpadNote(id: newID, text: text, created: stamp, modified: stamp, captureDay: day))
        return newID
    }

    /// Forgets the notes deleted longer ago than `keepDeleted`.
    public mutating func purge(now: Date = Date()) {
        entries.removeAll { note in note.deleted.map { now.timeIntervalSince($0) > Self.keepDeleted } ?? false }
    }

    /// The first line that has text, without the spaces around it, cut to `titleLength` characters; "" when there's none.
    public static func title(of text: String) -> String {
        for line in text.split(whereSeparator: \.isNewline) {
            let trimmed = line.trimmingCharacters(in: .whitespacesAndNewlines)
            if !trimmed.isEmpty { return String(trimmed.prefix(titleLength)) }
        }
        return ""
    }

    /// `addition` after `existing`, a blank line between them; the spaces and line breaks `existing` ends with give way
    /// to it. An empty note just gets `addition`.
    public static func appending(_ addition: String, to existing: String) -> String {
        let scalars = existing.unicodeScalars
        var end = scalars.endIndex
        while end > scalars.startIndex, trailingBlanks.contains(scalars[scalars.index(before: end)]) {
            end = scalars.index(before: end)
        }
        let head = String(scalars[..<end])
        return head.isEmpty ? addition : head + "\n\n" + addition
    }

    private static let trailingBlanks: Set<Unicode.Scalar> = [" ", "\t", "\n", "\r"]

    /// `date` cut to whole seconds, as the file keeps it.
    static func stamp(_ date: Date) -> Date {
        Date(timeIntervalSince1970: date.timeIntervalSince1970.rounded(.down))
    }

    // MARK: - Storage

    /// The notes in a saved file. Each one is read on its own: an entry without text is skipped, one without an ID (or
    /// with one already taken) gets a new one, a time that can't be read falls back to the note's other time or `now`,
    /// and fields this version doesn't know are ignored. Nil when the data isn't a notes file at all.
    public static func decode(_ data: Data, now: Date = Date()) -> Scratchpad? {
        guard let object = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let items = object["notes"] as? [Any] else { return nil }
        var notes: [ScratchpadNote] = []
        var ids = Set<String>()
        for case let item as [String: Any] in items {
            guard let text = item["text"] as? String else { continue }
            var id = (item["id"] as? String) ?? ""
            if id.isEmpty || ids.contains(id) { id = UUID().uuidString }
            ids.insert(id)
            let created = (item["created"] as? String).flatMap(parseDate)
            let modified = (item["modified"] as? String).flatMap(parseDate)
            let captureDay = (item["captureDay"] as? String).flatMap { $0.isEmpty ? nil : $0 }
            notes.append(ScratchpadNote(id: id, text: text, created: created ?? modified ?? stamp(now),
                                        modified: modified ?? created ?? stamp(now), captureDay: captureDay,
                                        deleted: (item["deleted"] as? String).flatMap(parseDate)))
        }
        return Scratchpad(entries: notes)
    }

    /// The file's contents. Empty notes aren't kept.
    public func jsonData() -> Data? {
        let notes: [[String: Any]] = entries.filter { !$0.isBlank }.map { note in
            var item: [String: Any] = ["id": note.id, "text": note.text,
                                       "created": Self.formatDate(note.created), "modified": Self.formatDate(note.modified)]
            if let day = note.captureDay { item["captureDay"] = day }
            if let deleted = note.deleted { item["deleted"] = Self.formatDate(deleted) }
            return item
        }
        return try? JSONSerialization.data(withJSONObject: ["version": 1, "notes": notes] as [String: Any],
                                           options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes])
    }

    /// The saved notes, without those deleted too long ago; none when there's no file yet. A file that isn't a notes file
    /// is moved aside (see SafeFile) before an empty Scratchpad takes its place, so the next save doesn't overwrite it.
    public static func load(from url: URL, now: Date = Date()) -> Scratchpad {
        guard FileManager.default.fileExists(atPath: url.path) else { return Scratchpad() }
        // One that can't be read at all isn't damaged: it stays, and the notes standing in for it aren't saved.
        guard let data = try? Data(contentsOf: url) else {
            var notes = Scratchpad()
            notes.isUnreadable = true
            return notes
        }
        if var notes = decode(data, now: now) {
            notes.purge(now: now)
            return notes
        }
        var notes = Scratchpad()
        // Not moved aside (the folder is read-only, say): then it's the only copy, and isn't saved over either.
        if SafeFile.moveAside(url) == nil { notes.isUnreadable = true }
        return notes
    }

    /// Reads the saved notes again when they couldn't be read: they go before the ones made meanwhile, which can then be
    /// saved with them. False while they still can't be read.
    @discardableResult
    public mutating func joinSaved(at url: URL, now: Date = Date()) -> Bool {
        guard isUnreadable else { return true }
        let saved = Self.load(from: url, now: now)
        guard !saved.isUnreadable else { return false }
        entries = saved.entries + entries
        isUnreadable = false
        return true
    }

    /// Writes the file whole (atomically). False when it wasn't written.
    @discardableResult
    public func save(to url: URL) -> Bool {
        guard !isUnreadable, let data = jsonData() else { return false }
        return (try? data.write(to: url, options: .atomic)) != nil
    }

    /// "2026-11-07T09:30:00Z", as History's files write their dates.
    static func formatDate(_ date: Date) -> String {
        let formatter = ISO8601DateFormatter()
        formatter.formatOptions = [.withInternetDateTime]
        return formatter.string(from: date)
    }

    /// ISO 8601, with or without fractions of a second (kept to whole seconds).
    static func parseDate(_ text: String) -> Date? {
        let formatter = ISO8601DateFormatter()
        formatter.formatOptions = [.withInternetDateTime]
        if let date = formatter.date(from: text) { return date }
        formatter.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        return formatter.date(from: text).map(stamp)
    }
}

/// "Save to Scratchpad when there's nowhere to type": whether a dictation's text, once delivered, is also added to the
/// Scratchpad (see `Scratchpad.capture`).
public enum ScratchpadCapture {
    /// Where a dictation's text ended up.
    public enum Outcome: String, CaseIterable, Sendable {
        /// Pasted at the cursor.
        case pasted
        /// Typed into the Scratchpad's own editor.
        case scratchpad
        /// Focus was on something that takes no text: the clipboard.
        case notEditable
        /// Another app (or window) came to the front, or one with other settings: the clipboard.
        case movedAway
        /// The paste was sent but nothing took it: the clipboard.
        case notPasted
        /// No permission to paste: the clipboard.
        case noPermission
        /// The screen locked while it was processed: the clipboard.
        case locked
        /// Re-transcribed from History, which copies it and keeps it: the clipboard.
        case fromHistory
        /// Esc, or another dictation took over: nowhere.
        case cancelled
    }

    /// Only text that went to the clipboard because there was nowhere to put it, while the setting is on.
    public static func saves(_ text: String, after outcome: Outcome, enabled: Bool) -> Bool {
        guard enabled, !Scratchpad.title(of: text).isEmpty else { return false }
        switch outcome {
        case .notEditable, .movedAway, .notPasted, .noPermission, .locked: return true
        case .pasted, .scratchpad, .fromHistory, .cancelled: return false
        }
    }
}

/// The day group a note is listed under, by its last edit: Today, Yesterday, Previous 7 days, Earlier. The same on
/// Windows; `testdata/scratchpad-cases.json` holds the cases.
public enum ScratchpadDay: String, CaseIterable, Sendable {
    case today, yesterday, week, earlier

    public var title: String {
        switch self {
        case .today: return L("今天", "Today")
        case .yesterday: return L("昨天", "Yesterday")
        case .week: return L("前 7 天", "Previous 7 days")
        case .earlier: return L("更早", "Earlier")
        }
    }

    /// By calendar days in `calendar`'s time zone, not by hours: a note edited at 23:59 is Yesterday's a minute later.
    /// One a clock set ahead put in the future is Today's.
    public static func of(_ modified: Date, now: Date, calendar: Calendar) -> ScratchpadDay {
        let days = calendar.dateComponents([.day], from: calendar.startOfDay(for: modified),
                                           to: calendar.startOfDay(for: now)).day ?? 0
        if days <= 0 { return .today }
        if days == 1 { return .yesterday }
        return days <= 7 ? .week : .earlier
    }
}

extension Scratchpad {
    /// The notes of one day group, in their order.
    public struct DayGroup: Identifiable, Equatable, Sendable {
        public let day: ScratchpadDay
        public let notes: [ScratchpadNote]
        public var id: ScratchpadDay { day }
    }

    /// `notes` in their day groups, the newest group first; one with no notes isn't there.
    public static func groups(_ notes: [ScratchpadNote], now: Date = Date(), calendar: Calendar = .current) -> [DayGroup] {
        let byDay = Dictionary(grouping: notes) { ScratchpadDay.of($0.modified, now: now, calendar: calendar) }
        return ScratchpadDay.allCases.compactMap { day in byDay[day].map { DayGroup(day: day, notes: $0) } }
    }
}

/// The Scratchpad's search: the notes whose text holds what's typed, compared as History's search compares (no case, no
/// accents, full width as half width), each with the line it's in. A note is folded once, and again only when its text
/// changes, so a keystroke is one scan. The same on Windows; `testdata/scratchpad-cases.json` holds the cases.
public struct ScratchpadSearch: Sendable {
    /// A note the search found. `line` is the line to show under its title: the first one that holds what's typed; nil
    /// when the title itself shows it (or when it runs over a line break).
    public struct Hit: Equatable, Sendable {
        public let note: ScratchpadNote
        public let line: String?
    }

    /// The list has a search field from this many notes on; with fewer, ⌘F (Ctrl+F) brings it up.
    public static let fieldFrom = 8
    /// The most characters of a line shown under a title; the list cuts it shorter to fit.
    static let lineLength = 80
    /// A match that starts further into its line than this is shown from `lead` characters before it.
    static let farIn = 24
    static let lead = 12
    /// How much of the title is sure to be on screen: a match that ends within it needs no line of its own.
    static let titleShown = 30
    private static let blockLength = 32

    private var index = HistorySearchIndex()
    /// Each note's lines as `line` reads them, by ID, while its text stays the same: a keystroke then searches folded
    /// bytes and walks the one line that holds the match, instead of splitting, trimming and folding every hit's text
    /// again (most of a keystroke's time, WO-185). Only the notes of the last search are kept, and a note's only once
    /// it was a hit.
    private var noteLines: [String: NoteLines] = [:]

    /// A note's non-empty lines, trimmed, with their folded text.
    struct NoteLines: Sendable {
        struct Line: Sendable {
            let text: String
            let folded: [UInt8]
        }

        let text: String
        let lines: [Line]

        init(_ text: String) {
            self.text = text
            lines = text.split(whereSeparator: \.isNewline).compactMap { part in
                let line = part.trimmingCharacters(in: .whitespacesAndNewlines)
                return line.isEmpty ? nil : Line(text: line, folded: HistorySearchIndex.fold(line))
            }
        }
    }

    public init() {}

    /// The notes of `notes` that hold `query`, in their order; nil when it's blank (everything is listed).
    public mutating func hits(_ query: String, in notes: [ScratchpadNote]) -> [Hit]? {
        index = index.updated(notes.map { HistorySearchIndex.Document(id: $0.id, texts: [$0.text]) })
        guard let found = index.matches(query) else { return nil }
        let ids = Set(found)
        let needle = Self.needle(query)
        var kept: [String: NoteLines] = [:]
        kept.reserveCapacity(min(notes.count, noteLines.count + ids.count))
        var hits: [Hit] = []
        for note in notes {
            var lines = noteLines[note.id]
            if let cached = lines, cached.text != note.text { lines = nil }
            if ids.contains(note.id) {
                let prepared = lines ?? NoteLines(note.text)
                kept[note.id] = prepared
                hits.append(Hit(note: note, line: Self.line(needle: needle, in: prepared.lines)))
            } else if let lines {
                kept[note.id] = lines
            }
        }
        noteLines = kept
        return hits
    }

    /// See `Hit.line`.
    static func line(matching query: String, in text: String) -> String? {
        line(needle: needle(query), in: NoteLines(text).lines)
    }

    /// What's typed, as it's searched for in the folded lines.
    private static func needle(_ query: String) -> [UInt8] {
        HistorySearchIndex.fold(query.trimmingCharacters(in: .whitespacesAndNewlines))
    }

    /// See `Hit.line`: `needle` in a note's `lines`, the first of them its title.
    private static func line(needle: [UInt8], in lines: [NoteLines.Line]) -> String? {
        guard !needle.isEmpty else { return nil }
        for (number, prepared) in lines.enumerated() {
            guard let offset = position(of: needle, in: prepared.folded) else { continue }
            let line = prepared.text
            var characters = Characters(line)
            let match = mapped(needle, foldedAt: offset, in: line, characters: &characters)
                ?? place(of: needle, foldedAt: offset, in: &characters)
            if number == 0, match.upperBound <= titleShown { return nil }
            guard match.lowerBound > farIn else {
                let end = characters.clamp(lineLength)
                return characters.text(0..<end)
            }
            // From a word's start where there's one in the characters before the match.
            var start = match.lowerBound - lead
            if let space = (start..<match.lowerBound).first(where: { characters.isWhitespace($0) }), space + 1 < match.lowerBound {
                start = space + 1
            }
            let end = characters.clamp(start + lineLength - 1)
            return "…" + characters.text(start..<end)
        }
        return nil
    }

    /// A line's characters, counted only as far as they're asked for: a note can be one long line, and counting takes
    /// longer than the search.
    private struct Characters {
        private let line: String
        /// Where each character counted so far starts, and where the next one does.
        private var starts: [String.Index]

        init(_ line: String) {
            self.line = line
            starts = [line.startIndex]
        }

        /// `count`, or how many characters there are when that's fewer.
        mutating func clamp(_ count: Int) -> Int {
            while starts.count <= count, let last = starts.last, last < line.endIndex {
                starts.append(line.index(after: last))
            }
            return min(count, starts.count - 1)
        }

        func text(_ range: Range<Int>) -> String { String(line[starts[range.lowerBound]..<starts[range.upperBound]]) }
        func isWhitespace(_ index: Int) -> Bool { line[starts[index]].isWhitespace }
    }

    /// Which characters of `line` the match is, from each character's own fold, in one walk: a line's folded text is its
    /// characters' folds end to end, but for white space, which is one space however much of it there is. ASCII, CJK
    /// ideographs and full-width ASCII, most of what's written, are counted without folding (one byte, three, one). With
    /// any other character before the match's end, the range is checked by `place`'s own rule: the match is in it, and
    /// not in it without its first or last character. Nil when that fails, and `place` searches instead, a fold a step:
    /// that was most of a search's time (WO-185).
    private static func mapped(_ needle: [UInt8], foldedAt offset: Int, in line: String, characters: inout Characters) -> Range<Int>? {
        let space = UInt8(ascii: " ")
        let matchEnd = offset + needle.count
        var count = 0, index = 0
        var lastWasSpace = false
        var first: Int?
        var plain = true
        for character in line {
            var length: Int
            let scalars = character.unicodeScalars
            if scalars.count == 1, let value = scalars.first?.value, let bytes = plainLength(value) {
                if value == 0x20 {
                    length = lastWasSpace ? 0 : 1
                    lastWasSpace = true
                } else {
                    length = bytes
                    lastWasSpace = false
                }
            } else {
                plain = false
                let folded = HistorySearchIndex.fold(String(character))
                length = folded.count
                if lastWasSpace, folded.first == space { length -= 1 }
                if let last = folded.last { lastWasSpace = last == space }
            }
            if first == nil, count + length > offset { first = index }
            count += length
            index += 1
            if first != nil, count >= matchEnd { break }
        }
        guard let first, count >= matchEnd, characters.clamp(index) == index else { return nil }
        let end = index
        if !plain {
            func holds(_ range: Range<Int>) -> Bool { position(of: needle, in: HistorySearchIndex.fold(characters.text(range))) != nil }
            guard holds(first..<end), !holds((first + 1)..<end), !holds(first..<(end - 1)) else { return nil }
        }
        return first..<end
    }

    /// How many bytes a character folds to when it's one of those that fold by themselves: ASCII from the space to "~"
    /// (white space aside, which `mapped` counts), CJK ideographs, full-width ASCII. Nil for any other.
    private static func plainLength(_ value: UInt32) -> Int? {
        switch value {
        case 0x20...0x7E, 0xFF01...0xFF5E: return 1
        case 0x4E00...0x9FFF: return 3
        default: return nil
        }
    }

    /// Which of `characters` the match is, given where it starts in their folded text (folding can add and drop
    /// characters, so the two don't count alike).
    private static func place(of needle: [UInt8], foldedAt offset: Int, in characters: inout Characters) -> Range<Int> {
        func holds(_ text: String) -> Bool { position(of: needle, in: HistorySearchIndex.fold(text)) != nil }
        // The block it starts in, counting folded bytes a block at a time...
        var block = 0, count = 0
        var afterSpace = false
        let space = UInt8(ascii: " ")
        while characters.clamp(block + blockLength) == block + blockLength {
            let piece = HistorySearchIndex.fold(characters.text(block..<(block + blockLength)))
            // White space over a block's end is one space.
            let length = piece.count - (afterSpace && piece.first == space ? 1 : 0)
            if count + length > offset { break }
            count += length
            if let last = piece.last { afterSpace = last == space }
            block += blockLength
        }
        // ...then enough of the line from there, the shortest beginning of that, and the shortest end of that again.
        var high = characters.clamp(block + blockLength)
        while characters.clamp(high + 1) > high, !holds(characters.text(block..<high)) {
            high = characters.clamp(block + 2 * (high - block))
        }
        var low = block + 1
        while low < high {
            let middle = (low + high) / 2
            if holds(characters.text(block..<middle)) { high = middle } else { low = middle + 1 }
        }
        let end = low
        low = block
        high = end - 1
        while low < high {
            let middle = (low + high + 1) / 2
            if holds(characters.text(middle..<end)) { low = middle } else { high = middle - 1 }
        }
        return low..<end
    }

    private static func position(of needle: [UInt8], in haystack: [UInt8]) -> Int? {
        haystack.withUnsafeBytes { bytes in
            needle.withUnsafeBytes { HistorySearchIndex.find($0, in: bytes, from: 0) }
        }
    }
}
