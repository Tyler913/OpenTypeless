import Foundation

/// What a page can still undo (WO-79, WO-78): History's deletes, and the removals of a page's Undo foot (Vocabulary &
/// Style, Apps). A stack, newest last, each with its own deadline. Undo brings
/// back the newest first; each delete is made final at its own deadline (`expire`), never because another delete came,
/// so two quick deletes can both be undone. At quit, and at launch for what a crash left, the caller makes all of them
/// final. Pure: the caller keeps the files (see `HistoryTrash`). The same on Windows (`PendingDeletes<T>`); both test
/// suites read `testdata/pending-delete-cases.json`.
public struct PendingDeletes<Item> {
    public struct Entry {
        /// The dictation's ID, also its folder's name in the trash.
        public let id: String
        public let item: Item
        /// When its Undo runs out.
        public let deadline: Date
    }

    /// How long each delete can be undone.
    public let lifetime: TimeInterval
    /// Oldest first.
    public private(set) var entries: [Entry] = []

    public init(lifetime: TimeInterval) {
        self.lifetime = lifetime
    }

    public var count: Int { entries.count }
    public var isEmpty: Bool { entries.isEmpty }
    /// What Undo brings back next.
    public var newest: Entry? { entries.last }
    /// The earliest deadline, when the next `expire` has something to do.
    public var nextDeadline: Date? { entries.map(\.deadline).min() }

    /// A delete at `now`, undoable until `now + lifetime`. An earlier entry with the same ID is replaced (the trash
    /// holds one folder per name).
    public mutating func push(_ item: Item, id: String, at now: Date = Date()) {
        entries.removeAll { $0.id == id }
        entries.append(Entry(id: id, item: item, deadline: now.addingTimeInterval(lifetime)))
    }

    /// Undo: takes the newest delete off the stack; nil when there's none.
    public mutating func popNewest() -> Entry? {
        entries.popLast()
    }

    /// Undo for one part of a page (WO-78: the Undo foot of one list): takes the newest entry whose item `matches` off
    /// the stack; nil when none does. The others keep their places and deadlines.
    public mutating func popNewest(where matches: (Item) -> Bool) -> Entry? {
        guard let index = entries.lastIndex(where: { matches($0.item) }) else { return nil }
        return entries.remove(at: index)
    }

    /// Takes the deletes whose Undo has run out at `now` off the stack, oldest first: the caller purges their files.
    /// Every other one keeps its own deadline.
    public mutating func expire(at now: Date = Date()) -> [Entry] {
        let expired = entries.filter { $0.deadline <= now }
        entries.removeAll { $0.deadline <= now }
        return expired
    }

    /// Quit: every delete, oldest first, made final.
    public mutating func removeAll() -> [Entry] {
        let all = entries
        entries = []
        return all
    }
}

extension PendingDeletes: Sendable where Item: Sendable {}
extension PendingDeletes.Entry: Sendable where Item: Sendable {}
extension PendingDeletes: Equatable where Item: Equatable {}
extension PendingDeletes.Entry: Equatable where Item: Equatable {}
