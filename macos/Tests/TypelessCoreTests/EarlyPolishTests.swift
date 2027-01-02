import Foundation
import Testing
@testable import TypelessCore

/// A fake clean-up provider for the early clean-up tests: each request answered after `latency` seconds, at most
/// `capacity` at once, with the transcript minus its "主要是" (so the answer is a clean-up, and a stale one would show).
/// Separate from the other mock servers so it can't race those tests.
///
/// Each request is recorded with the route that carried it (its host), so a test can count parts rather than requests:
/// a hedge to the backup route and a retry carry a part that was already sent (WO-116).
final class EarlyPolishServer: URLProtocol {
    struct Received: Equatable {
        let transcript: String
        let host: String
    }

    nonisolated(unsafe) static var latency = 0.0
    nonisolated(unsafe) static var capacity: Int?
    /// What it puts before every answer.
    nonisolated(unsafe) static var preamble = ""
    nonisolated(unsafe) static var active = 0
    nonisolated(unsafe) static var waiting: [(request: ObjectIdentifier, start: () -> Void)] = []
    nonisolated(unsafe) static var received: [Received] = []
    nonisolated(unsafe) static var answered: [String] = []
    nonisolated(unsafe) static var cancelledRequests: [String] = []
    static let lock = NSLock()

    private var cancelled = false
    private var finished = false
    private var holdsSlot = false
    private var transcript = ""

    static func reset(latency: Double = 0, capacity: Int? = nil, preamble: String = "") {
        lock.withLock {
            self.preamble = preamble
            self.latency = latency
            self.capacity = capacity
            active = 0
            waiting = []
            received = []
            answered = []
            cancelledRequests = []
        }
    }

    static var receivedCount: Int { lock.withLock { received.count } }
    static var answeredCount: Int { lock.withLock { answered.count } }
    static var cancelledCount: Int { lock.withLock { cancelledRequests.count } }
    static var allReceived: [String] { lock.withLock { received.map(\.transcript) } }
    static var allReceivedRequests: [Received] { lock.withLock { received } }
    /// Requests the server has taken that are neither answered nor cancelled yet.
    static var inFlight: Int { lock.withLock { received.count - answered.count - cancelledRequests.count } }
    /// The host of the primary route that `route()` builds by default.
    static let primaryHost = ProviderEndpoint.openRouter(apiKey: "k").baseURL.host ?? ""
    static var allAnswered: [String] { lock.withLock { answered } }

    static func clean(_ transcript: String) -> String { transcript.replacingOccurrences(of: "主要是", with: "") }

    static func route(model: String = "m", vocabulary: [String] = [], context: String? = nil, strength: PolishStrength = .standard,
                      endpoint: ProviderEndpoint = .openRouter(apiKey: "k")) -> PolishRoute {
        let config = URLSessionConfiguration.ephemeral
        config.protocolClasses = [EarlyPolishServer.self]
        var options = PolishOptions(model: model)
        options.vocabulary = vocabulary
        options.context = context
        options.strength = strength
        return PolishRoute(client: APIClient(endpoint: endpoint, session: URLSession(configuration: config)), options: options)
    }

    override class func canInit(with request: URLRequest) -> Bool { true }
    override class func canonicalRequest(for request: URLRequest) -> URLRequest { request }

    override func stopLoading() {
        let next = Self.lock.withLock { () -> (() -> Void)? in
            guard !self.finished, !self.cancelled else { return nil }
            self.cancelled = true
            Self.cancelledRequests.append(self.transcript)
            // Still waiting for a place: it leaves the queue and frees none.
            if let queued = Self.waiting.firstIndex(where: { $0.request == ObjectIdentifier(self) }) {
                Self.waiting.remove(at: queued)
                self.holdsSlot = false
                return nil
            }
            return self.releaseSlot()
        }
        next?()
    }

    /// Under the lock: frees this request's place, and returns the start of the next one waiting for it.
    private func releaseSlot() -> (() -> Void)? {
        guard holdsSlot else { return nil }
        holdsSlot = false
        Self.active -= 1
        guard !Self.waiting.isEmpty else { return nil }
        Self.active += 1
        return Self.waiting.removeFirst().start
    }

    override func startLoading() {
        // URLSession starts loading a request even when it was cancelled first (the hedge's losing route, say), and on a
        // busy runner that can happen after its test or case has ended: the next case then counted it. A server never
        // sees such a request (as MockOpenRouter).
        guard task?.state == .running else {
            Self.lock.withLock { self.cancelled = true }
            return
        }
        var body = request.httpBody ?? Data()
        if body.isEmpty, let stream = request.httpBodyStream {
            stream.open()
            var buffer = [UInt8](repeating: 0, count: 65536)
            while stream.hasBytesAvailable {
                let n = stream.read(&buffer, maxLength: buffer.count)
                if n <= 0 { break }
                body.append(buffer, count: n)
            }
            stream.close()
        }
        let json = (try? JSONSerialization.jsonObject(with: body)) as? [String: Any]
        let user = ((json?["messages"] as? [[String: Any]])?.last?["content"] as? String) ?? ""
        let start = user.range(of: "<transcript>\n")?.upperBound ?? user.startIndex
        let end = user.range(of: "\n</transcript>")?.lowerBound ?? user.endIndex
        let transcript = String(user[start..<end])
        let host = request.url?.host ?? ""
        let begin: () -> Void = { [self] in
            let delay = Self.lock.withLock { Self.latency }
            DispatchQueue.global().asyncAfter(deadline: .now() + delay) { [self] in self.answer() }
        }
        let now = Self.lock.withLock { () -> Bool in
            self.transcript = transcript
            Self.received.append(Received(transcript: transcript, host: host))
            self.holdsSlot = true
            if let capacity = Self.capacity, Self.active >= capacity {
                Self.waiting.append((ObjectIdentifier(self), begin))
                return false
            }
            Self.active += 1
            return true
        }
        if now { begin() }
    }

    private func answer() {
        let next = Self.lock.withLock { () -> (() -> Void)?? in
            guard !self.cancelled else { return .none }
            self.finished = true
            Self.answered.append(self.transcript)
            return .some(self.releaseSlot())
        }
        guard let next else { return }
        let content = Self.lock.withLock { Self.preamble } + Self.clean(transcript)
        let chunk: [String: Any] = [
            "choices": [["delta": ["content": content], "finish_reason": "stop"]],
            "usage": ["prompt_tokens": 100, "completion_tokens": 50],
        ]
        let data = (try? JSONSerialization.data(withJSONObject: chunk)).flatMap { String(data: $0, encoding: .utf8) } ?? "{}"
        let response = HTTPURLResponse(url: request.url!, statusCode: 200, httpVersion: nil, headerFields: nil)!
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        client?.urlProtocol(self, didLoad: Data("data: \(data)\n\ndata: [DONE]\n\n".utf8))
        client?.urlProtocolDidFinishLoading(self)
        next?()
    }
}

/// WO-74: a long dictation's settled parts are cleaned up while the speaker is still talking (see EarlyPolish).
@Suite(.serialized) struct EarlyPolishTests {
    private struct Allowed: Decodable { let id: String; let seconds: Double; let spent: Double; let limit: Double?; let expect: Bool }
    private struct AllowanceCase: Decodable { let parts: Int; let expect: Int }
    private struct Settled: Decodable {
        let id: String; let template: String; let joiner: String; let count: Int; let settled: Int; let cut: Int; let parts: Int
        var sentences: [String] { (1...count).map { template.replacingOccurrences(of: "{i}", with: String($0)) } }
    }
    private struct Reuse: Decodable { let id: String; let change: String; let reused: Bool }
    private struct Cases: Decodable { let allowed: [Allowed]; let allowance: [AllowanceCase]; let settled: [Settled]; let reuse: [Reuse] }

    /// testdata/early-polish-cases.json, shared with the Windows tests so both apps agree.
    private static func cases() throws -> Cases {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        return try JSONDecoder().decode(Cases.self, from: Data(contentsOf: root.appendingPathComponent("testdata/early-polish-cases.json")))
    }

    /// WO-213: what a model puts before the text comes off each part's answer.
    @Test func everyPartOfALongDictationComesWithoutItsExtraLine() async throws {
        EarlyPolishServer.reset(preamble: "Here is the cleaned text:\n\n")
        defer { EarlyPolishServer.reset() }
        let transcript = (1...60).map { "第\($0)件事我们周五再看一下进度。" }.joined()
        let result = try await SegmentedPolish.run(transcript: transcript, primary: EarlyPolishServer.route(), backup: nil)
        #expect(result.parts.count > 1)
        #expect(result.fallbacks.isEmpty)
        #expect(result.text == transcript)
    }

    @Test func sharedAllowedAndAllowanceCases() throws {
        let cases = try Self.cases()
        for item in cases.allowed {
            let spend = item.limit.map { (spent: item.spent, limit: $0) }
            #expect(EarlyPolish.allowed(recordedSeconds: item.seconds, spend: spend) == item.expect, "\(item.id)")
        }
        for item in cases.allowance { #expect(EarlyPolish.allowance(item.parts) == item.expect) }
    }

    /// What is settled is what the split at release makes of the whole transcript: the same parts, at the same places,
    /// with the same parts around them; and Chinese sentence ends (。！？…, a closing quote) and a run-on are no exception.
    @Test func sharedSettledCases() throws {
        for item in try Self.cases().settled {
            let sentences = item.sentences
            var settled = sentences.prefix(item.settled).joined(separator: item.joiner)
            if item.cut > 0 { settled += item.joiner + String(sentences[item.settled].prefix(item.cut)) }
            let parts = SegmentedPolish.settledParts(settled)
            #expect(parts.count == item.parts, "\(item.id): \(parts.count) settled parts")
            // Whatever is said next, and however long the speaker goes on.
            for count in [item.settled + 1, (item.settled + sentences.count) / 2, sentences.count] {
                let release = SegmentedPolish.parts(of: sentences.prefix(count).joined(separator: item.joiner))
                for index in parts.indices {
                    #expect(release[index] == parts[index].text, "\(item.id): part \(index) of \(count) sentences")
                    #expect(SegmentedPolish.surrounding(release, index) == parts[index].surrounding,
                            "\(item.id): around part \(index) of \(count) sentences")
                }
            }
        }
    }

    /// The split still keeps parts in the size a request is made for, and the text whole.
    @Test func filledPartsStayInSize() throws {
        for item in try Self.cases().settled {
            let sentences = item.sentences
            for count in stride(from: 1, through: sentences.count, by: 7) {
                let whole = sentences.prefix(count).joined(separator: item.joiner)
                guard SegmentedPolish.needsParts(whole) else { continue }
                let parts = SegmentedPolish.parts(of: whole)
                for part in parts { #expect((100...SegmentedPolish.singleRequestLimit).contains(WordCount.count(part)), "\(item.id)") }
                #expect(parts.joined().replacingOccurrences(of: " ", with: "") == whole.replacingOccurrences(of: " ", with: ""))
            }
        }
    }

    private struct TimedOut: Error, CustomStringConvertible {
        let what: String
        var description: String { "timed out waiting for \(what)" }
    }

    /// Waits for `condition`, and fails the test on a timeout (throws) instead of letting the next check fail with a
    /// misleading count.
    private static func waitFor(_ what: String = "the condition", seconds: Double = 10, _ condition: () -> Bool) async throws {
        let start = ProcessInfo.processInfo.systemUptime
        while !condition() {
            if ProcessInfo.processInfo.systemUptime - start >= seconds { throw TimedOut(what: what) }
            try await Task.sleep(nanoseconds: 10_000_000)
        }
    }

    /// Waits until the fake server is quiet: nothing in flight (every request it took is answered or cancelled) and
    /// nothing new, for two polls running. A hedge or a retry still on its way is then in, or never comes.
    private static func waitUntilQuiet() async throws {
        var calm = 0
        var last = -1
        try await waitFor("the server to be quiet") {
            let received = EarlyPolishServer.receivedCount
            calm = EarlyPolishServer.inFlight == 0 && received == last ? calm + 1 : 0
            last = received
            return calm >= 2
        }
    }

    /// The latency `sharedReuseCases` runs at: 0 by default; `OPENTYPELESS_EARLY_POLISH_LATENCY=0.7` makes every
    /// request slower than the hedge delay (WO-116's acceptance runs).
    private static let reuseLatency = ProcessInfo.processInfo.environment["OPENTYPELESS_EARLY_POLISH_LATENCY"].flatMap(Double.init) ?? 0

    private static func replaced(_ whole: String, in part: String, first: Bool) -> String {
        guard let at = whole.range(of: part),
              let word = first ? whole.range(of: "缓存", range: at) : whole.range(of: "缓存", options: .backwards, range: at)
        else { return whole }
        return whole.replacingCharacters(in: word, with: "换存")
    }

    /// An answer sent early is used only when its request is byte for byte the one release sends; the text is the same
    /// either way (the golden test: as if nothing had been sent early).
    @Test func sharedReuseCases() async throws {
        let cases = try Self.cases()
        let item = try #require(cases.settled.first { $0.id == "zh: full stops, cut mid-sentence" })
        let sentences = item.sentences
        let settled = sentences.prefix(90).joined()
        let whole = sentences.joined()
        for reuse in cases.reuse {
            EarlyPolishServer.reset(latency: Self.reuseLatency)
            let early = EarlyPolish()
            #expect(early.update(settled: settled, primary: EarlyPolishServer.route(), backup: nil) > 2, "\(reuse.id)")
            // Parts, not requests: a part counts once whichever route or attempt carried it (WO-116).
            try await Self.waitFor("\(reuse.id): the early answers") { Set(EarlyPolishServer.allAnswered).count >= early.started }
            try await Self.waitUntilQuiet()
            let sentEarly = Set(EarlyPolishServer.allReceivedRequests.filter { $0.host == EarlyPolishServer.primaryHost }.map(\.transcript))
            #expect(sentEarly.count == early.started, "\(reuse.id): \(sentEarly.count) parts sent early, \(early.started) started")
            let index = 1
            let parts = SegmentedPolish.parts(of: whole)
            let transcript = switch reuse.change {
            case "part": Self.replaced(whole, in: parts[index], first: true)
            case "neighbour": Self.replaced(whole, in: parts[index + 1], first: true)
            case "far": Self.replaced(whole, in: parts[index + 1], first: false)
            default: whole
            }
            let primary = switch reuse.change {
            case "vocabulary": EarlyPolishServer.route(vocabulary: ["缓存"])
            case "context": EarlyPolishServer.route(context: "Re: 缓存")
            case "model": EarlyPolishServer.route(model: "m2")
            case "strength": EarlyPolishServer.route(strength: .polished)
            default: EarlyPolishServer.route()
            }
            let backup = reuse.change == "backup"
                ? EarlyPolishServer.route(model: "b", endpoint: ProviderEndpoint(id: .groq, baseURL: URL(string: "https://api.groq.com/openai/v1")!, apiKey: "g"))
                : nil
            let before = EarlyPolishServer.receivedCount
            let result = try await SegmentedPolish.run(transcript: transcript, primary: primary, backup: backup, early: early)
            let sentAtRelease = Array(EarlyPolishServer.allReceived.dropFirst(before))
            let target = SegmentedPolish.parts(of: transcript)[index]
            #expect(reuse.reused == !sentAtRelease.contains(target), "\(reuse.id): part \(index) sent again at release")
            let discarded = early.drop()
            // The golden test: the same text as a clean-up that started at release.
            let fresh = try await SegmentedPolish.run(transcript: transcript, primary: primary, backup: backup)
            #expect(fresh.text == result.text, "\(reuse.id): text differs")
            // A thrown away answer is billed: every early one is either used or handed back.
            #expect(sentEarly.count == result.earlyParts + (discarded?.answers.count ?? 0), "\(reuse.id)")
            if reuse.change == "none" { #expect(result.earlyParts == sentEarly.count) }
            // The hedges and retries of this case are in before the next one resets the server.
            try await Self.waitUntilQuiet()
        }
        EarlyPolishServer.reset()
    }

    private static func answer(_ request: PartRequest) -> HedgedPolishResult {
        HedgedPolishResult(result: .init(text: request.text, truncated: false, usage: RequestUsage(inputTokens: 10, outputTokens: 5)),
                           model: "m", usedBackup: false, firstTokenSeconds: 0.1, totalSeconds: 0.2)
    }

    /// A request that stops matching is thrown away (its answer billed), and only so many are before no more are sent:
    /// when the last part keeps changing, at most `EarlyPolish.allowance` requests go to waste.
    @Test func throwingAwayIsCapped() async throws {
        let route = EarlyPolishServer.route()
        func requests(_ count: Int, last: String) -> [PartRequest] {
            (0..<count).map { PartRequest(text: $0 == count - 1 ? last : "part \($0)", primary: route, backup: nil,
                                          key: $0 == count - 1 ? last : "key \($0)") }
        }
        let logged = Recorded<String>()
        let early = EarlyPolish(send: { Self.answer($0) }, log: { logged.add($0) })
        let parts = 8
        #expect(early.update(requests(parts, last: "last 0")) == parts)
        // The answers are in before the next update, as they would be minutes later.
        try await Task.sleep(nanoseconds: 100_000_000)
        #expect(early.update(requests(parts, last: "last 0")) == 0)
        for round in 1..<10 {
            early.update(requests(parts, last: "last \(round)"))
            try await Task.sleep(nanoseconds: 20_000_000)
        }
        #expect(early.discarded == EarlyPolish.allowance(parts))
        #expect(early.started == parts + EarlyPolish.allowance(parts) - 1)
        #expect(logged.all.contains { $0.hasPrefix("early clean-up stopped") })
        // The answers thrown away are handed back to be billed; the ones still matching too, once nothing takes them.
        #expect(early.drop()?.answers.count == early.started)

        // Every request going stale at once (the vocabulary changed): none is sent after that.
        let churned = EarlyPolish(send: { Self.answer($0) })
        #expect(churned.update(requests(parts, last: "last")) == parts)
        #expect(churned.update((0..<parts).map { PartRequest(text: "part \($0)", primary: route, backup: nil, key: "other \($0)") }) == 0)
        #expect(churned.discarded == parts)
    }

    /// WO-95: the requests are built off the main thread, numbered in the order the pipeline passed the settled
    /// transcripts on; one older than a transcript already applied changes nothing.
    @Test func olderTranscriptDoesNotOvertakeANewerOne() {
        let route = EarlyPolishServer.route()
        func requests(_ keys: String...) -> [PartRequest] {
            keys.map { PartRequest(text: $0, primary: route, backup: nil, key: $0) }
        }
        let early = EarlyPolish(send: { Self.answer($0) })
        #expect(early.update(requests("a", "b"), number: 2) == 2)
        // Number 1 came in late: it would have thrown "b" away.
        #expect(early.update(requests("a"), number: 1) == 0)
        #expect(early.discarded == 0)
        #expect(early.update(requests("a", "b"), number: 2) == 0)
        #expect(early.update(requests("a", "b", "c"), number: 3) == 1)
        #expect(early.started == 3)
        _ = early.drop()
    }

    /// The requests kept from one settled transcript to the next are the ones built anew each time: a few sentences at a
    /// time, with the vocabulary and the line breaks' note changing on the way and changing back, the same ones are sent and
    /// thrown away.
    @Test func keptRequestsAreTheOnesBuiltAnew() async throws {
        for item in try Self.cases().settled {
            let keptSent = Recorded<String>(), builtSent = Recorded<String>()
            let kept = EarlyPolish(send: { keptSent.add($0.key); return Self.answer($0) })
            let built = EarlyPolish(send: { builtSent.add($0.key); return Self.answer($0) })
            let sentences = item.sentences
            for said in stride(from: 1, through: sentences.count, by: 3) {
                let settled = sentences.prefix(said).joined(separator: item.joiner)
                var route = EarlyPolishServer.route(vocabulary: said % 50 < 40 ? ["缓存"] : ["缓存", "Typeless"])
                route.options.dictatedLineBreaks = said > sentences.count / 2
                let anew = SegmentedPolish.settledParts(settled).map {
                    PartRequest.of($0.text, surrounding: $0.surrounding, primary: route, backup: route)
                }
                let sent = kept.update(settled: settled, primary: route, backup: route, number: said)
                #expect(sent == built.update(anew, number: said), "\(item.id): \(said) sentences")
                #expect(kept.discarded == built.discarded, "\(item.id): \(said) sentences")
            }
            try await Self.waitFor("\(item.id): everything sent") { keptSent.all.count == kept.started && builtSent.all.count == built.started }
            #expect(Set(keptSent.all) == Set(builtSent.all), "\(item.id)")
            _ = kept.drop()
            _ = built.drop()
        }
    }

    /// Esc throws the early answers away: the requests still out are cancelled, and nothing more is sent.
    @Test func dropCancelsWhatIsStillOut() async throws {
        let item = try #require(try Self.cases().settled.first { $0.id == "zh: full stops, cut mid-sentence" })
        let sentences = item.sentences
        EarlyPolishServer.reset(latency: 30)
        let early = EarlyPolish()
        let sent = early.update(settled: sentences.prefix(90).joined(), primary: EarlyPolishServer.route(), backup: nil)
        try await Self.waitFor { EarlyPolishServer.receivedCount == sent }
        #expect(early.drop() == nil)
        try await Self.waitFor { EarlyPolishServer.cancelledCount == sent }
        #expect(early.update(settled: sentences.joined(), primary: EarlyPolishServer.route(), backup: nil) == 0)
        #expect(EarlyPolishServer.answeredCount == 0)
        #expect(early.drop() == nil)
        EarlyPolishServer.reset()
    }

    /// A part whose early request failed gets a request of its own at release.
    @Test func failedEarlyRequestIsSentAgain() async throws {
        let item = try #require(try Self.cases().settled.first { $0.id == "zh: full stops, cut mid-sentence" })
        let sentences = item.sentences
        EarlyPolishServer.reset()
        let early = EarlyPolish(send: { _ in throw APIError.http(status: 503, message: "down") })
        #expect(early.update(settled: sentences.prefix(90).joined(), primary: EarlyPolishServer.route(), backup: nil) > 0)
        let whole = sentences.joined()
        let result = try await SegmentedPolish.run(transcript: whole, primary: EarlyPolishServer.route(), backup: nil, early: early)
        #expect(result.earlyParts == 0)
        // Every part was answered at release (a fresh one may also have been asked on its own, see runParts).
        #expect(Set(EarlyPolishServer.allAnswered) == Set(SegmentedPolish.parts(of: whole)))
        #expect(result.text == SegmentedPolish.join(SegmentedPolish.parts(of: whole).map(EarlyPolishServer.clean)))
    }

    /// The 2,915-character Chinese fixture, said sentence by sentence (a replay, about 80 times faster than speech, two
    /// sentences a chunk every 0.15 s), cleaned up by a fake provider that takes 1.5 s a request: the wait from release to
    /// text, with the clean-up starting only at release and with the settled parts sent early. Measured two ways: a
    /// provider that answers three requests at a time, and one that answers any number at once.
    @Test(arguments: [3, 0]) func longDictationLandsSooner(capacity: Int) async throws {
        let sentences = Self.longDictation()
        let whole = sentences.joined()
        #expect((2915...2960).contains(whole.count))
        let parts = SegmentedPolish.parts(of: whole).count
        let cap: Int? = capacity == 0 ? nil : capacity

        EarlyPolishServer.reset(latency: 1.5, capacity: cap)
        var start = ProcessInfo.processInfo.systemUptime
        let atRelease = try await SegmentedPolish.run(transcript: whole, primary: EarlyPolishServer.route(), backup: nil)
        let before = ProcessInfo.processInfo.systemUptime - start

        EarlyPolishServer.reset(latency: 1.5, capacity: cap)
        let early = EarlyPolish()
        for said in stride(from: 2, through: sentences.count, by: 2) {
            early.update(settled: sentences.prefix(said).joined(), primary: EarlyPolishServer.route(), backup: nil)
            try await Task.sleep(nanoseconds: 150_000_000)
        }
        let sentEarly = EarlyPolishServer.receivedCount
        // The early requests still waiting for their answer as the key is let go: those come before anything asked now.
        let pendingAtRelease = sentEarly - EarlyPolishServer.answeredCount
        start = ProcessInfo.processInfo.systemUptime
        let result = try await SegmentedPolish.run(transcript: whole, primary: EarlyPolishServer.route(), backup: nil, early: early)
        let after = ProcessInfo.processInfo.systemUptime - start
        let discarded = early.drop()

        print(String(format: "%@: %d characters, %d parts; release → text %.2f s → %.2f s; %d of %d parts sent early, %d thrown away",
                     cap == nil ? "any number at once" : "three at a time", whole.count, parts, before, after, result.earlyParts,
                     parts, sentEarly - result.earlyParts))
        #expect(atRelease.text == result.text)
        #expect(discarded == nil)
        #expect(result.earlyParts == sentEarly)
        #expect(result.earlyParts >= parts - 3)
        // At release only the last parts are left to ask for, no more than the provider answers at once: one request's wait,
        // not one in turn after another. Counted, not timed: on a busy runner the clock measures the runner (1.5 s of
        // waiting took 3.1 s there, and 4.5 s took 5.4 s).
        let left = Set(EarlyPolishServer.allReceived.dropFirst(sentEarly))
        #expect(!left.isEmpty && left.count <= 3, "\(left.count) parts asked for at release")
        // Sooner, counted in the provider's turns rather than timed (a slow Intel runner once took 5.7 s for 5.0 s of turns):
        // what's still waiting at release plus what's asked then takes fewer turns of `cap` than every part asked at release.
        if let cap {
            let turnsAfter = (pendingAtRelease + left.count + cap - 1) / cap, turnsBefore = (parts + cap - 1) / cap
            #expect(turnsAfter < turnsBefore, "\(turnsAfter) turns after release, \(turnsBefore) without early parts")
        }
        EarlyPolishServer.reset()
    }

    /// A Chinese meeting note of 2,915 characters and more (sentence ends of every kind), sentence by sentence.
    static func longDictation() -> [String] {
        let templates = [
            "我们今天主要讨论了第{0}个问题，主要是关于缓存和数据库的性能。",
            "第{0}点我想说的是“缓存要分层”！",
            "那这个方案到底行不行呢？我觉得还得再测一下。",
            "还有版本3.5的兼容问题，大家回去再看看…",
        ]
        var sentences: [String] = []
        var length = 0
        var i = 1
        while length < 2915 {
            let sentence = templates[i % templates.count].replacingOccurrences(of: "{0}", with: String(i))
            sentences.append(sentence)
            length += sentence.count
            i += 1
        }
        return sentences
    }
}
