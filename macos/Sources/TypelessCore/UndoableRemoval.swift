import Foundation

/// How long anything removed or deleted can be undone, on every page (WO-78): a list's Undo foot (Vocabulary & Style,
/// Apps), History's deletes (`HistoryStore.undoSeconds`) and Providers' removals (`PendingRemovals.undoWindow`) all
/// last this long. The same on Windows (`UndoableRemovals.Lifetime`).
public enum UndoableRemovals {
    public static let lifetime: TimeInterval = 10
}

/// An item taken out of a list, with where it was and when, so Undo can put it back at its old index (WO-68). Pure: the
/// caller keeps the list. Undo puts the item back at its old index, or at the end when the list has shrunk since; it
/// refuses once `lifetime` has passed, and when the item is back already (re-added by hand, say). The same on Windows
/// (`UndoableRemoval<T>`); both test suites read `testdata/undoable-removal-cases.json`.
public struct UndoableRemoval<Item> {
    public let item: Item
    /// Where the item was in the list it was removed from.
    public let index: Int
    public let removedAt: Date
    public let lifetime: TimeInterval

    public init(item: Item, index: Int, removedAt: Date = Date(), lifetime: TimeInterval = UndoableRemovals.lifetime) {
        self.item = item
        self.index = index
        self.removedAt = removedAt
        self.lifetime = lifetime
    }

    /// Removes the item at `index` from `list`; nil (and the list unchanged) when there is none there.
    public static func remove(at index: Int, from list: inout [Item], at now: Date = Date(),
                              lifetime: TimeInterval = UndoableRemovals.lifetime) -> UndoableRemoval? {
        guard list.indices.contains(index) else { return nil }
        let item = list.remove(at: index)
        return UndoableRemoval(item: item, index: index, removedAt: now, lifetime: lifetime)
    }

    /// Removes the first item of `list` that `matches`; nil (and the list unchanged) when none does.
    public static func remove(from list: inout [Item], at now: Date = Date(), lifetime: TimeInterval = UndoableRemovals.lifetime,
                              where matches: (Item) -> Bool) -> UndoableRemoval? {
        guard let index = list.firstIndex(where: matches) else { return nil }
        return remove(at: index, from: &list, at: now, lifetime: lifetime)
    }

    /// Whether Undo has run out at `now`. A clock set back since the removal doesn't make it run out.
    public func isExpired(at now: Date = Date()) -> Bool {
        now.timeIntervalSince(removedAt) >= lifetime
    }

    /// Where the item goes back in a list of `count` items: its old index, or the end when the list is shorter now.
    public func restoreIndex(count: Int) -> Int {
        min(max(index, 0), max(count, 0))
    }

    /// Puts the item back into `list` at its old index. Returns where it went, or nil (the list unchanged) when Undo has
    /// run out or `isSame` finds the item in the list already.
    @discardableResult
    public func restore(into list: inout [Item], at now: Date = Date(), isSame: (Item, Item) -> Bool) -> Int? {
        guard !isExpired(at: now), !list.contains(where: { isSame($0, item) }) else { return nil }
        let at = restoreIndex(count: list.count)
        list.insert(item, at: at)
        return at
    }
}

extension UndoableRemoval: Equatable where Item: Equatable {}
extension UndoableRemoval: Sendable where Item: Sendable {}

extension UndoableRemoval where Item: Equatable {
    /// `restore(into:at:isSame:)`, an item being the same as one equal to it.
    @discardableResult
    public func restore(into list: inout [Item], at now: Date = Date()) -> Int? {
        restore(into: &list, at: now, isSame: ==)
    }
}
