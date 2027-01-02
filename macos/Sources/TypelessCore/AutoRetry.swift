import Foundation

/// A dictation, or a file, that failed because the network or the provider was down, transcribed by itself once that has
/// passed (see docs/DESIGN.md §Failed dictations by themselves). What is decided here: which failures time can mend, which
/// entry goes next, when, and how many times. The app only carries it out, on the path Re-transcribe takes. The cases are in
/// `testdata/auto-retry-cases.json`, read by both test suites.
public enum AutoRetry {
    /// Only dictations of about the last day: an older one's text is no longer waited for.
    public static let maxAge: TimeInterval = 24 * 60 * 60
    /// How long after a failure the next attempt comes, by how many the entry has had. As many attempts as gaps, ever:
    /// each may cost the user money.
    public static let gaps: [TimeInterval] = [60, 5 * 60, 30 * 60, 2 * 60 * 60]
    public static var maxTries: Int { gaps.count }
    /// Wi-Fi comes and goes a few times as it comes back: the network counts as back once it has been left alone this long.
    public static let settle: TimeInterval = 5
    /// How long after a dictation (or the launch) nothing is sent: the next dictation often follows at once.
    public static let quiet: TimeInterval = 10
    /// After an attempt by itself failed, the network coming back brings the next one no sooner than this.
    public static let shortestGap: TimeInterval = 60

    /// Why it failed, when time can mend it. Stored with the entry (`Mark`), so a name never changes.
    public enum Cause: String, Sendable, CaseIterable {
        /// The provider couldn't be reached.
        case network
        /// It didn't answer in time.
        case timeout
        /// It answered with an error of its own (5xx).
        case server
        /// It asked to be left alone for a while (429, 408).
        case busy

        /// Whether the network coming back may be what it was waiting for.
        var endsWithNetwork: Bool { self == .network || self == .timeout }
    }

    /// Nil for a failure that would only come again: a key, credit, a request the provider won't take, an answer it
    /// can't be right about, the recognizer on this computer, or Esc.
    public static func cause(of error: APIError) -> Cause? {
        switch error {
        case .network, .offline: return .network
        case .timeout: return .timeout
        case let .http(status, _, _):
            if status == 408 || status == 429 { return .busy }
            return (500...599).contains(status) ? .server : nil
        case .missingAPIKey, .badResponse, .cancelled, .unavailable, .recognition: return nil
        }
    }

    /// What a failed entry keeps about it, in its `session.json`. An entry without one (from before this, or whose failure
    /// time can't mend) is never sent by itself.
    public struct Mark: Codable, Equatable, Sendable {
        /// `Cause`'s raw value; one this version doesn't know counts as none.
        public var cause: String
        public var failedAt: Date
        /// The provider's `Retry-After`: not before this.
        public var notBefore: Date?
        /// How many times it was sent by itself, counted as each attempt starts, so a crash or a quit can't start over.
        public var tries: Int

        public init(cause: String, failedAt: Date, notBefore: Date? = nil, tries: Int = 0) {
            self.cause = cause
            self.failedAt = failedAt
            self.notBefore = notBefore
            self.tries = tries
        }

        /// Lenient: a mark that can't be read mustn't cost the entry it's in. One that says too little is never run.
        public init(from decoder: Decoder) throws {
            let values = try decoder.container(keyedBy: CodingKeys.self)
            cause = (try? values.decode(String.self, forKey: .cause)) ?? ""
            failedAt = (try? values.decode(Date.self, forKey: .failedAt)) ?? .distantFuture
            notBefore = try? values.decode(Date.self, forKey: .notBefore)
            tries = (try? values.decode(Int.self, forKey: .tries)) ?? AutoRetry.maxTries
        }
    }

    /// The mark of a run whose segments failed with `errors`: nil unless time can mend every one of them. `before`: the
    /// entry's mark until now, whose attempts stay counted; not when the run `gained` segments (a file's): only what's
    /// missing is sent, so nothing is paid for twice.
    public static func mark(errors: [APIError], before: Mark?, gained: Bool = false, now: Date) -> Mark? {
        let causes = errors.map { cause(of: $0) }
        guard !causes.isEmpty, !causes.contains(nil) else { return nil }
        // The one that takes the longest to pass.
        let worst: [Cause] = [.busy, .server, .timeout, .network]
        guard let cause = worst.first(where: { causes.contains($0) }) else { return nil }
        let wait = errors.compactMap(\.retryAfter).max()
        return Mark(cause: cause.rawValue, failedAt: now, notBefore: wait.map { now.addingTimeInterval($0) },
                    tries: gained ? 0 : before?.tries ?? 0)
    }

    /// A failed dictation or file that Re-transcribe could run: its recording is there, and it's no question or edit.
    public struct Entry: Sendable {
        public var date: Date
        public var mark: Mark
        public var isFile: Bool

        public init(date: Date, mark: Mark, isFile: Bool = false) {
            self.date = date
            self.mark = mark
            self.isFile = isFile
        }
    }

    public struct Conditions: Sendable {
        /// The system says there's no network (and the provider isn't on this computer).
        public var networkDown: Bool
        /// When the network last changed while up, the launch included.
        public var networkBackAt: Date
        /// Since when no dictation is recording or being processed (the launch, if none was); nil while one is.
        public var freeSince: Date?
        /// This month's spend has reached the limit the user set.
        public var overLimit: Bool

        public init(networkDown: Bool, networkBackAt: Date, freeSince: Date?, overLimit: Bool) {
            self.networkDown = networkDown
            self.networkBackAt = networkBackAt
            self.freeSince = freeSince
            self.overLimit = overLimit
        }
    }

    public enum Decision: Equatable, Sendable {
        /// The entry at this index, now.
        case run(Int)
        /// Nothing before this; ask again then.
        case wait(Date)
        /// Nothing, until something changes: a dictation ends, or the network comes back.
        case nothing
    }

    /// What to do at `now`. Of the entries that are due, the newest dictation goes first.
    public static func next(_ entries: [Entry], now: Date, _ conditions: Conditions) -> Decision {
        guard !conditions.networkDown, !conditions.overLimit, let freeSince = conditions.freeSince else { return .nothing }
        let waiting = entries.enumerated().filter { mayRun($0.element, now: now) }
        guard !waiting.isEmpty else { return .nothing }
        // While the provider is in trouble, one entry finds out for all: the others wait as long as the last failure says.
        // A dictation never waits for what a file ran into, an hour's allowance say.
        func held(_ entries: [(offset: Int, element: Entry)]) -> Date {
            entries.map { hold(after: $0.element.mark, conditions) }.max() ?? .distantPast
        }
        let byAny = held(waiting), byDictations = held(waiting.filter { !$0.element.isFile })
        let free = max(freeSince.addingTimeInterval(quiet), conditions.networkBackAt.addingTimeInterval(settle))
        let times = waiting.map { (index: $0.offset, date: $0.element.date,
                                   due: max(free, $0.element.isFile ? byAny : byDictations, due($0.element.mark, conditions))) }
        if let first = times.filter({ $0.due <= now }).max(by: { $0.date < $1.date }) { return .run(first.index) }
        return times.map(\.due).min().map { .wait($0) } ?? .nothing
    }

    /// What the capsule says once `count` of them have their text, and no dictation is under way.
    public static func message(count: Int) -> String {
        count == 1 ? L("之前的 1 条听写已转写，在历史记录里", "1 earlier dictation transcribed — in History")
                   : L("之前的 \(count) 条听写已转写，在历史记录里", "\(count) earlier dictations transcribed — in History")
    }

    private static func mayRun(_ entry: Entry, now: Date) -> Bool {
        Cause(rawValue: entry.mark.cause) != nil && entry.mark.tries < maxTries && now.timeIntervalSince(entry.date) < maxAge
    }

    /// When `mark`'s entry is due: after its gap, or as soon as the network it was waiting for is back.
    private static func due(_ mark: Mark, _ conditions: Conditions) -> Date {
        var due = mark.failedAt.addingTimeInterval(gaps[min(max(mark.tries, 0), gaps.count - 1)])
        if isBack(for: mark, conditions) {
            let soonest = mark.tries > 0 ? mark.failedAt.addingTimeInterval(shortestGap) : .distantPast
            due = min(due, max(soonest, conditions.networkBackAt.addingTimeInterval(settle)))
        }
        return max(due, mark.notBefore ?? .distantPast)
    }

    /// Until when a failure holds the other entries back: a minute, five once an attempt by itself failed too.
    private static func hold(after mark: Mark, _ conditions: Conditions) -> Date {
        let asked = mark.notBefore ?? .distantPast
        if isBack(for: mark, conditions) { return asked }
        return max(asked, mark.failedAt.addingTimeInterval(gaps[min(max(mark.tries, 0), 1)]))
    }

    private static func isBack(for mark: Mark, _ conditions: Conditions) -> Bool {
        Cause(rawValue: mark.cause)?.endsWithNetwork == true && conditions.networkBackAt > mark.failedAt
    }
}
