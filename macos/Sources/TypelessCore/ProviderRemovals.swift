import Foundation

/// What forgets a removed provider for good: its key in secure storage, its address and its place on the Providers page
/// (WO-71). The app's settings are one; the tests use a fake keychain.
public protocol ProviderForgetting {
    func forget(_ provider: String)
}

/// Providers removed on the Providers page that can still be brought back (WO-71): Remove shows "Removed OpenRouter ·
/// Undo" for `undoWindow`, and only once that runs out (or the app quits) is the provider forgotten, its key deleted
/// from secure storage. Undo within it changes nothing that was saved. By the provider's raw value. The same on Windows
/// (`PendingRemovals`).
public struct PendingRemovals: Equatable, Sendable {
    /// How long Undo stays: the app's one Undo lifetime (WO-78).
    public static var undoWindow: TimeInterval { UndoableRemovals.lifetime }

    /// When each removal is carried out.
    public private(set) var deadlines: [String: Date] = [:]

    public init() {}

    public var isEmpty: Bool { deadlines.isEmpty }

    public func contains(_ provider: String) -> Bool { deadlines[provider] != nil }

    /// The first time a removal is due, for the timer that carries it out.
    public var nextDeadline: Date? { deadlines.values.min() }

    /// The removal made last (the latest deadline; by name between equal ones): what ⌘Z brings back (WO-79).
    public var newest: String? {
        deadlines.max { $0.value != $1.value ? $0.value < $1.value : $0.key < $1.key }?.key
    }

    /// Removes `provider` at `now`, forgotten `undoWindow` later. Removing it again doesn't move its time.
    public mutating func add(_ provider: String, at now: Date) {
        guard deadlines[provider] == nil else { return }
        deadlines[provider] = now.addingTimeInterval(Self.undoWindow)
    }

    /// Undo: false when it was no longer pending (its time had run out).
    @discardableResult
    public mutating func undo(_ provider: String) -> Bool {
        deadlines.removeValue(forKey: provider) != nil
    }

    /// The removals due by `now`, taken off the list (in name order), without forgetting them.
    public mutating func takeExpired(at now: Date) -> [String] {
        let due = deadlines.filter { $0.value <= now }.keys.sorted()
        for provider in due { deadlines.removeValue(forKey: provider) }
        return due
    }

    /// Every removal, due or not (the app is quitting), taken off the list.
    public mutating func takeAll() -> [String] {
        let all = deadlines.keys.sorted()
        deadlines.removeAll()
        return all
    }

    /// Forgets in `store` every removal due by `now`; returns them.
    @discardableResult
    public mutating func expire(at now: Date, in store: some ProviderForgetting) -> [String] {
        let due = takeExpired(at: now)
        for provider in due { store.forget(provider) }
        return due
    }

    /// Forgets every removal in `store` now (the app is quitting); returns them.
    @discardableResult
    public mutating func expireAll(in store: some ProviderForgetting) -> [String] {
        let all = takeAll()
        for provider in all { store.forget(provider) }
        return all
    }
}

/// A saved key as its field shows it at rest (WO-71): never whole, "•••• 3f9a" (its last four) for a key of 12 or more,
/// only dots for a shorter one, and nothing when none is saved, so an empty field never shows key-like text. The same on
/// Windows (`KeyMask`).
public enum KeyMask {
    public static func masked(_ key: String) -> String? {
        let trimmed = key.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }
        guard trimmed.count >= 12 else { return "••••" }
        return "•••• " + String(trimmed.suffix(4))
    }
}
