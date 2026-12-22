import Foundation

/// What a History record is, for the list's filter chips (WO-99): All · Dictations · Questions · Edits · Translations ·
/// Files. Each record is one kind. A file transcribed is a file whatever else it was; then a question, an edit of a
/// selection and a translation go by the record's `mode`; anything else is a dictation. The same as the Windows app's,
/// with shared cases in `testdata/history-kind-cases.json`.
public enum HistoryKind: String, CaseIterable, Sendable {
    case dictation, question, edit, translation, file

    /// The kind of a record saved with `mode` (see `AskCommand.recordMode`, `SelectionCommand.recordMode`,
    /// `TranslationTarget.recordMode`), transcribed from a file or not.
    public static func of(mode: String?, isFile: Bool) -> HistoryKind {
        if isFile { return .file }
        if AskCommand.isAsk(mode: mode) { return .question }
        if SelectionCommand.isCommand(mode: mode) { return .edit }
        if mode == TranslationTarget.recordMode { return .translation }
        return .dictation
    }
}

/// History's filter chips (WO-99): which kinds there are, and how many of each.
public enum HistoryKinds {
    /// How many records there are of each kind, in one pass (10,000 records take well under a millisecond).
    public static func counts<S: Sequence>(_ kinds: S) -> [HistoryKind: Int] where S.Element == HistoryKind {
        var counts: [HistoryKind: Int] = [:]
        for kind in kinds { counts[kind, default: 0] += 1 }
        return counts
    }

    /// The chips after All: the kinds there are, in `HistoryKind.allCases` order. None while there's one kind or none,
    /// when All would say the same as the one chip.
    public static func chips(_ counts: [HistoryKind: Int]) -> [HistoryKind] {
        let present = HistoryKind.allCases.filter { (counts[$0] ?? 0) > 0 }
        return present.count > 1 ? present : []
    }

    /// The filter in force: `chosen` while it still has records; nil (All) once its last one has gone, or while the
    /// chips aren't shown.
    public static func effective(_ chosen: HistoryKind?, _ counts: [HistoryKind: Int]) -> HistoryKind? {
        guard let chosen, chips(counts).contains(chosen) else { return nil }
        return chosen
    }
}

/// An Ask conversation in History (WO-99): a first question and the follow-ups that point to it by `askThread`
/// (WO-88), shown under each one's answer as one thread. The same as the Windows app's, with shared cases in
/// `testdata/history-kind-cases.json`.
public enum AskThreads {
    /// The conversation the record `id` (a follow-up of `thread`, or nil) is in, oldest first: the first question and
    /// every record that points to it, in `records`. Empty when it's in none: a question nothing follows up, or one left
    /// alone after the others were deleted. One pass over `records`, without copying them.
    public static func conversation<T>(of id: String, thread: String?, in records: [T], id recordID: (T) -> String,
                                       thread recordThread: (T) -> String?, date: (T) -> Date) -> [T] {
        let root = thread ?? id
        var turns: [(offset: Int, record: T)] = []
        for (offset, record) in records.enumerated() where recordID(record) == root || recordThread(record) == root {
            turns.append((offset, record))
        }
        guard turns.count > 1 else { return [] }
        // Oldest first; records of the same moment keep their order.
        turns.sort { a, b in
            let first = date(a.record), second = date(b.record)
            return first != second ? first < second : a.offset < b.offset
        }
        return turns.map(\.record)
    }
}

/// History's list as shown (WO-109): the kinds counted, the chip in force and the records shown, with an index of them by
/// ID for the selection. Worked out again only when the records, the search's finds or the chosen chip change, never on
/// a redraw that changes none of them: the page sits in a `GeometryReader`, so a live resize redraws it on every frame.
/// Keyed on revisions (the store's and the search's), so a redraw compares three values instead of 10,000 records. The
/// kinds are counted only when the records change. The same as the Windows app's `HistoryListMemo`.
public final class HistoryListMemo<Record> {
    /// What the list shows.
    public struct Shown {
        /// How many records there are of each kind, for the chips.
        public let counts: [HistoryKind: Int]
        /// The chip in force (`HistoryKinds.effective`): nil for All.
        public let kind: HistoryKind?
        /// The records shown, in History's order.
        public let records: [Record]
        /// How many of the records shown there are of each kind, for the list's foot ("6 dictations · 1 question").
        public let shownCounts: [HistoryKind: Int]
        /// Whether the list shows fewer than all: a chip or a search is on.
        public var isFiltered: Bool { kind != nil || searching }
        let searching: Bool
        /// Each shown record's place in `records`, by ID.
        let positions: [String: Int]

        public func contains(_ id: String) -> Bool { positions[id] != nil }
        public func record(_ id: String) -> Record? { positions[id].map { records[$0] } }
        public func position(of id: String) -> Int? { positions[id] }
    }

    /// How often the kinds were counted, and the list filtered: for the tests.
    public private(set) var countings = 0
    public private(set) var filterings = 0

    private let recordID: (Record) -> String
    private let recordKind: (Record) -> HistoryKind
    private var counted: (revision: Int, counts: [HistoryKind: Int])?
    private var filtered: (revision: Int, matches: Int, searching: Bool, kind: HistoryKind?, shown: Shown)?

    public init(id: @escaping (Record) -> String, kind: @escaping (Record) -> HistoryKind) {
        recordID = id
        recordKind = kind
    }

    /// The list for `records` at `revision` (which changes whenever they do), filtered to `matches` (nil: no search) as of
    /// `matchesRevision`, and to `chosen` while that kind still has records.
    public func update(_ records: [Record], revision: Int, matches: Set<String>?, matchesRevision: Int,
                       chosen: HistoryKind?) -> Shown {
        let counts: [HistoryKind: Int]
        if let counted, counted.revision == revision {
            counts = counted.counts
        } else {
            counts = HistoryKinds.counts(records.lazy.map(recordKind))
            counted = (revision: revision, counts: counts)
            countings += 1
        }
        let kind = HistoryKinds.effective(chosen, counts)
        if let filtered, filtered.revision == revision, filtered.matches == matchesRevision,
           filtered.searching == (matches != nil), filtered.kind == kind {
            return filtered.shown
        }
        let list = matches == nil && kind == nil ? records : records.filter { record in
            (kind == nil || recordKind(record) == kind) && (matches?.contains(recordID(record)) ?? true)
        }
        var positions: [String: Int] = [:]
        positions.reserveCapacity(list.count)
        for (offset, record) in list.enumerated() where positions[recordID(record)] == nil {
            positions[recordID(record)] = offset
        }
        let unfiltered = matches == nil && kind == nil
        let shownCounts = unfiltered ? counts : HistoryKinds.counts(list.lazy.map(recordKind))
        let shown = Shown(counts: counts, kind: kind, records: list, shownCounts: shownCounts, searching: matches != nil,
                          positions: positions)
        filtered = (revision: revision, matches: matchesRevision, searching: matches != nil, kind: kind, shown: shown)
        filterings += 1
        return shown
    }
}

/// History's list and detail for panes a width wide (WO-114): the list 36 % of what the 16 between them leaves, within
/// 240 and 320 (340 in a wide window, WO-99). Where the detail would get under `minimumDetail`, the list narrows to
/// `compactList`; where it still would (the window's minimum), the list and the detail share the page one at a time, as
/// Mail does at small widths: a row selected shows the detail at the panes' whole width with a back button. The same as
/// Windows (`HistoryPaneLayout`), with shared cases in `testdata/history-kind-cases.json`.
public enum HistoryPaneLayout {
    public static let gap: Double = 16
    public static let listShare = 0.36
    public static let narrowestList: Double = 240
    public static let listWidth: Double = 320
    public static let wideList: Double = 340
    public static let compactList: Double = 220
    public static let minimumDetail: Double = 360

    /// The list's width, and whether the two share the page one at a time (then the list's width is the panes' whole
    /// width), and whether the panes are compact: the list narrowed, or one at a time.
    public struct Panes: Equatable, Sendable {
        public let list: Double
        public let oneAtATime: Bool
        public let compact: Bool

        public init(list: Double, oneAtATime: Bool, compact: Bool) {
            self.list = list
            self.oneAtATime = oneAtATime
            self.compact = compact
        }
    }

    /// The panes for `width`, in a wide window or not.
    public static func panes(width: Double, wide: Bool) -> Panes {
        if wide { return Panes(list: wideList, oneAtATime: false, compact: false) }
        let list = min(listWidth, max(narrowestList, ((width - gap) * listShare).rounded()))
        if width - gap - list >= minimumDetail { return Panes(list: list, oneAtATime: false, compact: false) }
        if width - gap - compactList >= minimumDetail { return Panes(list: compactList, oneAtATime: false, compact: true) }
        return Panes(list: max(0, width), oneAtATime: true, compact: true)
    }
}
