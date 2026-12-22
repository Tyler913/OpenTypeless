import Foundation

/// What a long dictation's part race costs (see `SegmentedPolish.runParts`). Each part with the parts around it is also
/// asked on its own, a moment later, so its answer is there the moment the first one turns out to lean on them. That
/// second request is billed whatever becomes of it: an answer that came back and wasn't used is billed like any other
/// (`SegmentedPolishResult.Part.raced`), and one cancelled after it was sent is billed at an estimate of its prompt's input
/// tokens (`Part.racedCancelled`): providers bill a cancelled stream's prompt. And only `maxParallelAlone` of them are out
/// at once per dictation, so a ten-part dictation doesn't put twenty requests on a rate-limited key at the same time.
/// testdata/race-billing-cases.json holds the cases both apps share.
public enum RaceBilling {
    /// How many second requests (a part on its own) one dictation has out at once, at most. A part that finds no slot is
    /// asked on its own only after its first answer turned out to lean on the parts around it.
    public static let maxParallelAlone = 4

    /// What became of a part's second request by the time the part was done with it.
    public enum Second: String, Sendable, CaseIterable {
        /// Never sent: the first answer was used within `SegmentedPolish.aloneDelay`, or no slot was free.
        case notSent = "not-sent"
        /// Sent, and still out when the first answer was used: cancelled.
        case inFlight = "in-flight"
        /// Its answer came back.
        case answered
        /// It failed: nothing to bill.
        case failed
    }

    /// How a second request is billed.
    public enum Billed: String, Sendable {
        /// Nothing was sent, or it failed.
        case none
        /// Its answer is the part's answer, billed with it.
        case used
        /// Its answer came back and wasn't used: billed as reported (`Part.raced`).
        case answer
        /// Cancelled after it was sent: billed at an estimate of its prompt (`Part.racedCancelled`).
        case estimate
    }

    /// How a part's second request is billed: `second`, what became of it; `usedAlone`, whether its answer is the part's.
    public static func billed(_ second: Second, usedAlone: Bool) -> Billed {
        switch second {
        case .notSent, .failed: return .none
        case .inFlight: return .estimate
        case .answered: return usedAlone ? .used : .answer
        }
    }

    /// The input tokens of a prompt made of `messages`, by the rule used for servers that report none
    /// (`APIClient.estimatedUsage`): what a cancelled request is billed at.
    public static func estimatedInputTokens(_ messages: [String]) -> Int {
        messages.reduce(0) { $0 + TokenEstimate.count($1) + 4 }
    }

    /// What a cancelled second request for `transcript` on `route` is billed at: its prompt's input tokens, no output,
    /// marked as an estimate; priced with the price the route's model already has.
    static func cancelled(_ transcript: String, route: PolishRoute) -> CancelledPolish {
        var options = route.options
        options.surrounding = nil
        let messages = APIClient.polishMessages(transcript: transcript, options: options)
        return CancelledPolish(model: options.model, provider: route.client.endpoint.id,
                               usage: RequestUsage(inputTokens: estimatedInputTokens(messages), outputTokens: 0, estimated: true))
    }

    /// How many second requests a clean-up's parts were billed for although none of them was used, and how many of those
    /// at an estimate (the timing summary marks those "≈").
    public static func tally(_ parts: [SegmentedPolishResult.Part]) -> (extra: Int, estimated: Int) {
        let estimated = parts.filter { $0.racedCancelled != nil }.count
        return (parts.filter { $0.raced != nil }.count + estimated, estimated)
    }
}

/// The slots for a dictation's second requests: at most `limit` out at once.
///
/// Thread-safety: every member may be called from any thread; the state is behind a lock.
public final class RaceSlots: @unchecked Sendable {
    private let lock = NSLock()
    private let limit: Int
    private var used = 0
    private var most = 0

    public init(_ limit: Int = RaceBilling.maxParallelAlone) { self.limit = max(0, limit) }

    /// Takes a slot when one is free.
    public func take() -> Bool {
        lock.withLock {
            guard used < limit else { return false }
            used += 1
            most = max(most, used)
            return true
        }
    }

    /// Gives a slot back.
    public func release() { lock.withLock { used = max(0, used - 1) } }

    /// The most slots taken at once so far.
    public var peak: Int { lock.withLock { most } }
}

/// A part's second request, as the part sees it: whether it went out (with what it is billed at if it is cancelled), what
/// came back, and, once the part is done with it (`close`), what becomes of it. Nothing is sent after `close`, and an
/// answer that comes back after it is not the part's to bill: it was billed at the estimate.
final class RaceEntry: @unchecked Sendable {
    private let lock = NSLock()
    private let slots: RaceSlots?
    private var closed = false
    private var sent = false
    private var finished = false
    private var answer: HedgedPolishResult?
    private var estimate: CancelledPolish?

    init(slots: RaceSlots?) { self.slots = slots }

    /// Whether the request may go out now: the part isn't done with it, and a slot is free (which it then holds until
    /// `finish`). `estimate`: what it is billed at if it is cancelled, worked out by the request's own task before it goes
    /// out, so the part's answer never waits for it.
    func start(estimate: CancelledPolish? = nil) -> Bool {
        lock.withLock {
            guard !closed, slots?.take() ?? true else { return false }
            sent = true
            self.estimate = estimate
            return true
        }
    }

    /// The request ended: with `answer`, or nil when it failed or was cancelled. Gives its slot back.
    func finish(_ answer: HedgedPolishResult?) {
        lock.withLock {
            if !closed { self.answer = answer }
            finished = true
        }
        slots?.release()
    }

    /// The part is done with it: what became of it, with its answer when one came back, and its estimate when it was
    /// still out.
    @discardableResult
    func close() -> (second: RaceBilling.Second, answer: HedgedPolishResult?, estimate: CancelledPolish?) {
        lock.withLock {
            closed = true
            if let answer { return (.answered, answer, nil) }
            if !sent { return (.notSent, nil, nil) }
            return finished ? (.failed, nil, nil) : (.inFlight, nil, estimate)
        }
    }
}
