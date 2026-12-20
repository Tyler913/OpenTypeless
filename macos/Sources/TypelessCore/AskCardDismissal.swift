import Foundation

/// When the Ask card goes on its own, and whether Esc is kept from the app in front meanwhile (WO-80). While the card
/// shows, Esc closes it and is swallowed, so a dialog or vim behind it doesn't get that Esc too. But a card that is read
/// and left alone mustn't keep every later Esc from every app: the user has clearly moved on once they type a key into
/// another app, or click outside the card, from `grace` after the answer was complete (a key already on its way when the
/// answer landed doesn't count). That key or click goes where it was going; nothing but Esc is ever swallowed. With no
/// input at all, the card goes `idleLifetime` after the answer (or after the last click inside it). A click inside the
/// card keeps it. The answer stays in History either way. The app feeds it a listen-only monitor's keys and clicks and
/// a timer's ticks (and scrolls over the card, as `activity`), and closes the card quietly when an input says `close`. Times are seconds on any one clock. The same
/// as the Windows app's, with shared cases in `testdata/ask-dismiss-cases.json`.
public struct AskCardDismissal: Equatable, Sendable {
    /// After the answer is complete, how long keys and clicks elsewhere are let be before they close the card.
    public static let grace: TimeInterval = 1
    /// How long a card with no input at all stays, from its answer or the last click inside it.
    public static let idleLifetime: TimeInterval = 120

    public enum Phase: Equatable, Sendable {
        case hidden
        /// The answer is on its way: only Esc does anything (it cancels the question, and the card goes).
        case answering
        /// The whole answer is in, with its buttons.
        case answered
    }

    /// What an input did.
    public struct Outcome: Equatable, Sendable {
        /// The card goes now.
        public var close: Bool
        /// The input is kept from the app it was going to: only ever an Esc.
        public var swallowed: Bool

        public init(close: Bool, swallowed: Bool) {
            self.close = close
            self.swallowed = swallowed
        }

        public static let stays = Outcome(close: false, swallowed: false)
    }

    public private(set) var phase: Phase = .hidden
    /// When the answer was complete.
    private var answeredAt: TimeInterval = 0
    /// When the answer was complete, or the mouse last went down inside the card since: the idle clock's start.
    private var activeAt: TimeInterval = 0

    public init() {}

    public var isShown: Bool { phase != .hidden }

    /// Whether an Esc now is kept from the app in front: while the card shows, and never once it's gone.
    public var swallowsEscape: Bool { isShown }

    /// When a `tick` closes the card, with no input till then; nil while there's no whole answer.
    public var deadline: TimeInterval? { phase == .answered ? activeAt + Self.idleLifetime : nil }

    /// The card shows for a new question, waiting for its answer.
    public mutating func begin() {
        phase = .answering
    }

    /// The whole answer is in, at `time`.
    public mutating func answerComplete(at time: TimeInterval) {
        guard isShown else { return }
        phase = .answered
        answeredAt = time
        activeAt = time
    }

    /// A key went down in another app at `time` (or reached this app's tap, for Esc). `isEscape`: Esc;
    /// `isAskKey`: one of the Ask shortcut's own keys, which never closes the card.
    public mutating func keyElsewhere(at time: TimeInterval, isEscape: Bool, isAskKey: Bool) -> Outcome {
        guard isShown else { return .stays }
        if isEscape {
            phase = .hidden
            return Outcome(close: true, swallowed: true)
        }
        guard phase == .answered, !isAskKey, time >= answeredAt + Self.grace else { return .stays }
        phase = .hidden
        return Outcome(close: true, swallowed: false)
    }

    /// A mouse button went down at `time`, inside the card or not.
    public mutating func mouseDown(at time: TimeInterval, insideCard: Bool) -> Outcome {
        guard phase == .answered else { return .stays }
        if insideCard {
            activeAt = max(activeAt, time)
            return .stays
        }
        guard time >= answeredAt + Self.grace else { return .stays }
        phase = .hidden
        return Outcome(close: true, swallowed: false)
    }

    /// Something at `time` shows the user is still reading the card, such as a scroll over it (WO-90): the idle clock
    /// starts again, as with a click inside. It never closes the card.
    public mutating func activity(at time: TimeInterval) {
        guard phase == .answered else { return }
        activeAt = max(activeAt, time)
    }

    /// The time is `time`: closes the card once it has had no input for `idleLifetime`.
    public mutating func tick(at time: TimeInterval) -> Outcome {
        guard let deadline, time >= deadline else { return .stays }
        phase = .hidden
        return Outcome(close: true, swallowed: false)
    }

    /// The card went another way: a button, ✕, Esc handled elsewhere, the next dictation, a failed answer.
    public mutating func closed() {
        phase = .hidden
    }
}
