import Foundation

/// The request one part of a dictation's clean-up sends: hedged between the routes (see HedgedPolish) and asked a second
/// time after a transient failure, but not after a timeout, nor when the system has no connection at all. `key` is
/// everything the request carries (each route's address and body), so two requests with the same key are the same
/// request (see EarlyPolish).
public struct PartRequest: Sendable {
    public let text: String
    public let primary: PolishRoute
    public let backup: PolishRoute?
    public let key: String

    public init(text: String, primary: PolishRoute, backup: PolishRoute?, key: String) {
        self.text = text
        self.primary = primary
        self.backup = backup
        self.key = key
    }

    /// The request for `text`, sent with `surrounding` as the parts around it.
    public static func of(_ text: String, surrounding: SurroundingParts?, primary: PolishRoute, backup: PolishRoute?) -> PartRequest {
        var first = primary
        first.options.surrounding = surrounding
        var second = backup
        second?.options.surrounding = surrounding
        let key = keyOf(text, first) + "\u{0}" + (second.map { keyOf(text, $0) } ?? "")
        return PartRequest(text: text, primary: first, backup: second, key: key)
    }

    private static func keyOf(_ text: String, _ route: PolishRoute) -> String {
        let body = route.client.polishBody(transcript: text, options: route.options, includeOptional: true)
        let json = (try? JSONSerialization.data(withJSONObject: body, options: [.sortedKeys])).flatMap { String(data: $0, encoding: .utf8) } ?? ""
        return route.client.endpoint.id.rawValue + " " + route.client.endpoint.baseURL.absoluteString + "\u{0}" + json
    }

    /// How a dictation's part is tried again.
    public static let dictationPolicy = RetryPolicy(maxAttempts: 2, retriesTimeouts: false,
                                                    longestWait: RetryPolicy.cleanUpLongestWait,
                                                    stopsEarly: { $0.networkFailure == .noConnection })

    /// `meter`: told what each request is billed at (see `RequestMeter`).
    public func send(policy: RetryPolicy = PartRequest.dictationPolicy, meter: RequestMeter? = nil,
                     onPartial: (@Sendable (String) -> Void)? = nil) async throws -> HedgedPolishResult {
        let request = self
        return try await policy.run { _ in
            try await HedgedPolish.run(transcript: request.text, primary: request.primary, backup: request.backup, meter: meter,
                                       onPartial: onPartial)
        }
    }
}

/// The clean-up of a long dictation, started on its parts while the speaker is still talking. A long dictation is cleaned
/// up in parts (see SegmentedPolish), and a part said minutes before the key is released is final long before then: its
/// transcript won't change, nor will where the split puts it (see `SegmentedPolish.settledParts`). So as the chunks'
/// transcripts come in, each part that is settled is sent at once, with the very request the clean-up at release would
/// send for it (PartRequest); at release only the parts said last, and the layout pass when there is one, are left to
/// wait for.
///
/// An answer is used only for a request that is byte for byte the one release sends (`PartRequest.key`: the prompt, the
/// model, the vocabulary, the text around the cursor, the part and the ends of the parts around it). One whose request no
/// longer matches (the vocabulary changed, the text around the cursor came in late) is thrown away: a request still out
/// is cancelled, an answer that came back is billed (see `drop`). Each one thrown away counts against `allowance`; once
/// that is spent, no more are sent, so the feature costs at most about a quarter more than the clean-up at release would
/// (one request more for a short one). Esc throws everything away.
///
/// Thread-safety: every member may be called from any thread; the state is behind a lock.
public final class EarlyPolish: @unchecked Sendable {
    /// A recording shorter than this never starts early: it rarely has a part to spare, and short ones are the most.
    public static let minimumSeconds = 60.0
    /// The share of the parts sent early that may be thrown away, past the first one (see `allowance`).
    public static let wasteShare = 0.25

    /// How many requests sent early may be thrown away, for a dictation with `parts` settled parts at the most: one, and
    /// a quarter of the parts.
    public static func allowance(_ parts: Int) -> Int { 1 + Int(Double(max(0, parts)) * wasteShare) }

    /// Whether a recording `recordedSeconds` long may send its parts early: once it's a minute long, and not while this
    /// month's spend is near the monthly limit or past it (`spend`: the month's spend and the limit, nil without one).
    public static func allowed(recordedSeconds: Double, spend: (spent: Double, limit: Double)?) -> Bool {
        guard recordedSeconds >= minimumSeconds else { return false }
        guard let spend else { return true }
        return SpendLimit.level(spent: spend.spent, limit: spend.limit) == .none
    }

    private final class Entry: @unchecked Sendable {
        let request: PartRequest
        var task: Task<HedgedPolishResult, Error>?
        /// The answer, once it came back (under the lock).
        var answer: HedgedPolishResult?
        /// Its request failed or was cancelled (under the lock).
        var failed = false
        /// Handed to the clean-up at release, which bills it with the rest of its answers.
        var taken = false
        /// No longer the request release would send: thrown away.
        var stale = false

        init(request: PartRequest) { self.request = request }
        var isDone: Bool { answer != nil || failed }
    }

    private let lock = NSLock()
    private var entries: [String: Entry] = [:]
    private let sender: @Sendable (PartRequest) async throws -> HedgedPolishResult
    private let log: (@Sendable (String) -> Void)?
    private var largest = 0
    private var stopped = false
    private var dropped = false
    /// The number of the newest settled transcript applied (see `update`).
    private var latest: Int?

    /// `send`: sends a part's request (by default `PartRequest.send`, with nowhere to stream to). `log`: told, in a line
    /// for the log, what was sent and thrown away (never the text).
    public init(send: (@Sendable (PartRequest) async throws -> HedgedPolishResult)? = nil, log: (@Sendable (String) -> Void)? = nil) {
        sender = send ?? { request in try await request.send() }
        self.log = log
    }

    /// How many requests were sent early.
    public var started: Int { lock.withLock { self.entries.count } }

    /// How many of them were thrown away so far (their request no longer what release would send).
    public var discarded: Int { lock.withLock { self.entries.values.filter(\.stale).count } }

    /// The speaker's transcript so far is `settled` (chunks that are final, laid out as the clean-up will get it): sends
    /// each settled part's request not yet sent (see `SegmentedPolish.settledParts`), and throws away the requests that no
    /// longer match. `primary` and `backup`: the routes the clean-up at release would use, as they are now. Returns how
    /// many requests were sent.
    ///
    /// Splitting a long transcript and building its new requests (each one's body, for its key) takes a while, so the caller
    /// runs this off the main thread. `number` counts the settled transcripts in the order the pipeline passed them on: one older
    /// than a transcript already applied changes nothing, so an older transcript can't overtake a newer one.
    @discardableResult
    public func update(settled: String, primary: PolishRoute, backup: PolishRoute?, number: Int? = nil) -> Int {
        makingLock.withLock {
            guard isNewer(number), let requests = newRequests(settled: settled, primary: primary, backup: backup) else { return 0 }
            return update(requests)
        }
    }

    /// Whether `number` is newer than every transcript applied so far, and then the newest itself (see `update`).
    private func isNewer(_ number: Int?) -> Bool {
        guard let number else { return true }
        return lock.withLock {
            if let latest = self.latest, number <= latest { return false }
            self.latest = number
            return true
        }
    }

    /// What the last settled transcript came to (under `makingLock`): its texts (see `SegmentedPolish.settledTexts`), their
    /// requests, and the key of a request for nothing but a line break on the same routes, which is another once anything
    /// the routes add to a part's text is.
    private var made: (routes: String, texts: [String], requests: [PartRequest]) = ("", [], [])
    private let makingLock = NSLock()

    /// Each settled part's request, or nil when they are the last transcript's. One made before is used again while its
    /// part, the parts around it and the routes are the same: a transcript is passed on for every chunk, and building and
    /// comparing all of them each time cost more the longer the recording got. Should one be out of date all the same,
    /// release asks that part again (`take` goes by the key it builds itself).
    private func newRequests(settled: String, primary: PolishRoute, backup: PolishRoute?) -> [PartRequest]? {
        let texts = SegmentedPolish.settledTexts(settled)
        let routes = PartRequest.of("\n", surrounding: nil, primary: primary, backup: backup).key
        if made.routes != routes { made = (routes, [], []) } else if made.texts == texts { return nil }
        let requests = texts.indices.dropLast().map { index -> PartRequest in
            let around = max(0, index - 1)...(index + 1)
            if index < made.requests.count, made.texts[around] == texts[around] { return made.requests[index] }
            return PartRequest.of(texts[index], surrounding: SegmentedPolish.surrounding(texts, index), primary: primary, backup: backup)
        }
        made = (routes, texts, requests)
        return requests
    }

    /// `update(settled:primary:backup:number:)`, with the settled parts' requests worked out.
    @discardableResult
    public func update(_ requests: [PartRequest], number: Int? = nil) -> Int {
        guard isNewer(number) else { return 0 }
        var sent = 0
        var stoppedNow = 0
        lock.withLock {
            guard !self.dropped else { return }
            self.largest = max(self.largest, requests.count)
            let live = Set(requests.map(\.key))
            for entry in self.entries.values where !entry.stale && !entry.taken && !live.contains(entry.request.key) {
                entry.stale = true
                // An answer that came back stays, to be billed; a request still out is stopped.
                if !entry.isDone { entry.task?.cancel() }
            }
            let stale = self.entries.values.filter(\.stale).count
            for request in requests where self.entries[request.key] == nil {
                if stale >= Self.allowance(self.largest) {
                    if !self.stopped { stoppedNow = stale }
                    self.stopped = true
                    break
                }
                let entry = Entry(request: request)
                let send = self.sender
                entry.task = Task { [weak self] in
                    do {
                        let answer = try await send(request)
                        self?.lock.withLock { entry.answer = answer }
                        return answer
                    } catch {
                        self?.lock.withLock { entry.failed = true }
                        throw error
                    }
                }
                self.entries[request.key] = entry
                sent += 1
            }
        }
        if stoppedNow > 0 { log?("early clean-up stopped: \(stoppedNow) request(s) thrown away") }
        if sent > 0 { log?("early clean-up: \(sent) part(s) sent while recording") }
        return sent
    }

    /// Whether a request sent early is exactly `key` and not handed over yet: its answer is there, or on its way, so the
    /// part isn't also asked on its own at release (see `SegmentedPolish.runParts`).
    public func holds(_ key: String) -> Bool {
        lock.withLock { entries[key].map { !$0.taken } ?? false }
    }

    /// The request sent early that is exactly `key` (see `PartRequest.key`), handed over to the clean-up at release,
    /// which then bills its answer; nil when there is none.
    public func take(_ key: String) -> Task<HedgedPolishResult, Error>? {
        lock.withLock {
            // One that failed is handed over all the same: release sends that part again, as it would have.
            guard let entry = self.entries[key], !entry.taken else { return nil }
            entry.taken = true
            return entry.task
        }
    }

    /// Ends it (the dictation is over, or Esc): every request still out is cancelled, none is sent from now on, and the
    /// answers that came back and weren't handed over are returned, to be billed as thrown away. Once is enough: a second
    /// call returns nothing.
    @discardableResult
    public func drop() -> SegmentedPolishResult? {
        var billed: [SegmentedPolishResult.Part] = []
        var cancelled = 0
        let ended = lock.withLock { () -> Bool in
            guard !self.dropped else { return false }
            self.dropped = true
            for entry in self.entries.values {
                if let answer = entry.answer {
                    if !entry.taken { billed.append(.init(transcript: entry.request.text, answer: answer, fallback: nil, error: nil)) }
                } else if !entry.failed {
                    entry.task?.cancel()
                    cancelled += 1
                }
            }
            return true
        }
        guard ended else { return nil }
        if !billed.isEmpty || cancelled > 0 {
            log?("early clean-up: \(billed.count) answer(s) thrown away, \(cancelled) request(s) cancelled")
        }
        return billed.isEmpty ? nil : SegmentedPolishResult(text: "", parts: billed, firstTokenSeconds: 0, totalSeconds: 0)
    }
}
