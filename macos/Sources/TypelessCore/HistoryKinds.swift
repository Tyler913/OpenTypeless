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
