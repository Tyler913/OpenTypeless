import Foundation

/// What Esc stops; the capsule's ✕, and its ■ while it works, too, but for a redo's own, which always stop the redo.
/// testdata/session-cases.json "escapes" holds the cases both apps share.
public enum EscapeTarget: String, CaseIterable, Equatable, Sendable {
    /// The dictation being recorded or processed (see `DictationSession.escape`).
    case dictation
    /// A question's card, between dictations (WO-75).
    case askCard
    /// A redo, while its capsule shows between dictations (WO-167).
    case redo
    /// Nothing that shows: the key goes on to the app in front.
    case nothing

    /// `askCardShown`: a question's card is up; it goes before a redo under it. `redoShown`: the capsule is a redo's
    /// (`RedoRuns.showsCapsule`).
    public static func of(phase: DictationSession.Phase, askCardShown: Bool, redoShown: Bool) -> EscapeTarget {
        guard phase == .idle else { return .dictation }
        if askCardShown { return .askCard }
        return redoShown ? .redo : .nothing
    }

    /// Whether the key tap keeps this Esc from the app in front.
    public var keepsKey: Bool { self != .nothing }
}

/// The redo under way (WO-167): one at a time, and stopped as soon as Esc says so, not when its request has wound down.
/// Each has a number, so an answer that comes back for one that was stopped is told from the one under way and dropped.
/// The same as Windows'.
public struct RedoRuns: Equatable, Sendable {
    /// The number of the redo under way; nil between redos.
    public private(set) var current: Int?
    /// The capsule shows the redo's progress, with ✕ and ■: from when it goes up until a dictation takes the capsule, for
    /// good, or the redo is over.
    public private(set) var showsCapsule = false
    private var count = 0

    public init() {}

    public var isRunning: Bool { current != nil }

    /// A redo starts: its number; nil while another one is under way.
    public mutating func start() -> Int? {
        guard current == nil else { return nil }
        count += 1
        current = count
        showsCapsule = false
        return count
    }

    /// The capsule went up for the redo under way.
    public mutating func capsuleShown() { showsCapsule = isRunning }

    /// A dictation took the capsule: the redo goes on without it.
    public mutating func capsuleTaken() { showsCapsule = false }

    /// Whether the redo `run` is still wanted.
    public func isCurrent(_ run: Int) -> Bool { current == run }

    /// The redo `run` is over. False, and nothing changes, when it had been stopped.
    @discardableResult
    public mutating func end(_ run: Int) -> Bool {
        guard current == run else { return false }
        return stop()
    }

    /// Stops the redo under way; false when there's none. Another can start at once.
    @discardableResult
    public mutating func stop() -> Bool {
        guard isRunning else { return false }
        current = nil
        showsCapsule = false
        return true
    }
}
