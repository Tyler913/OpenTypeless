import Foundation
import Testing
@testable import TypelessCore

/// How a provider's answers are read and how it's waited for: the shared cases, and what the client and the pipeline do
/// with a server that limits them, breaks off or sends a null error.
@Suite struct NetworkCaseTests {
    /// testdata/network-cases.json, shared with the Windows tests.
    static func cases(_ section: String) throws -> [[String: Any]] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/network-cases.json"))
        let all = try JSONSerialization.jsonObject(with: data) as! [String: Any]
        return all[section] as? [[String: Any]] ?? [["value": all[section]!]]
    }

    private static func number(_ value: Any?) -> Double? { (value as? NSNumber)?.doubleValue }

    /// A string's bytes, one at a time, as a connection gives them.
    private struct Bytes: AsyncSequence {
        let text: String
        func makeAsyncIterator() -> Iterator { Iterator(rest: Array(text.utf8)[...]) }
        struct Iterator: AsyncIteratorProtocol {
            var rest: ArraySlice<UInt8>
            mutating func next() async throws -> UInt8? { rest.popFirst() }
        }
    }

    @Test func linesEndOnlyAtLineFeedsAndReturns() async throws {
        for item in try Self.cases("lines") {
            var lines: [String] = []
            for try await line in ByteLines(Bytes(text: item["text"] as! String)) { lines.append(line) }
            #expect(lines == item["lines"] as! [String], "\(item)")
        }
    }

    @Test func anErrorBodyIsCutAtAWholeCharacter() throws {
        for item in try Self.cases("errorText") {
            let text = APIClient.utf8Prefix(Data((item["text"] as! String).utf8), (item["limit"] as! NSNumber).intValue)
            #expect(text == item["prefix"] as? String, "\(item)")
        }
        // 300 bytes end inside a character here: the message was "unknown error".
        let body = Data(("x" + String(repeating: "服", count: 200)).utf8)
        #expect(APIClient.errorMessage(from: body) == "x" + String(repeating: "服", count: 99))
        #expect(APIClient.utf8Prefix(Data([0xFF, 0xFE, 0x41]), 300) == nil)
        #expect(APIClient.utf8Prefix(Data([0x80, 0x80, 0x80, 0x80, 0x80, 0x80]), 5) == nil)
    }

    @Test func aNullErrorIsNone() throws {
        for item in try Self.cases("carriesError") {
            #expect(APIClient.carriesError(item["body"] as! [String: Any]) == item["error"] as! Bool, "\(item)")
        }
    }

    @Test func onlyANamedParameterMakesTheRequestBare() throws {
        for item in try Self.cases("namesOptionalParameter") {
            #expect(APIClient.namesOptionalParameter(item["message"] as! String) == item["names"] as! Bool, "\(item)")
        }
    }

    @Test func retryAfterAsTheSharedCasesSay() throws {
        let format = DateFormatter()
        format.locale = Locale(identifier: "en_US_POSIX")
        format.dateFormat = "EEE, dd MMM yyyy HH:mm:ss zzz"
        let now = try #require(format.date(from: try Self.cases("retryAfterNow")[0]["value"] as! String))
        for item in try Self.cases("retryAfter") {
            #expect(RetryAfter.seconds(item["header"] as? String, now: now) == Self.number(item["seconds"]), "\(item)")
        }
    }

    @Test func waitsAsTheSharedCasesSay() throws {
        for item in try Self.cases("retryWait") {
            let wait = RetryPolicy.wait(backoff: Self.number(item["backoff"])!, retryAfter: Self.number(item["retryAfter"]),
                                        waited: Self.number(item["waited"])!, longest: Self.number(item["longest"])!)
            #expect(wait == Self.number(item["wait"]), "\(item)")
        }
        for item in try Self.cases("heldBack") {
            let error = APIError.http(status: (item["status"] as! NSNumber).intValue, message: "",
                                      retryAfter: Self.number(item["retryAfter"]))
            #expect(RateLimitCooldown.seconds(after: error, backoff: Self.number(item["backoff"])!) == Self.number(item["seconds"]),
                    "\(item)")
        }
        #expect(RateLimitCooldown.seconds(after: .timeout(seconds: 3), backoff: 1) == nil)
    }

    @Test func whatFollowsAnAttemptAsTheSharedCasesSay() throws {
        for item in try Self.cases("retryNext") {
            let status = (item["status"] as! NSNumber).intValue
            let error = status == 0 ? APIError.network("The network connection was lost.")
                : .http(status: status, message: "", retryAfter: Self.number(item["retryAfter"]))
            let policy = item["patient"] as! Bool ? FileTranscription.retryPolicy : RetryPolicy()
            let next = policy.next(after: error, attempt: (item["attempt"] as! NSNumber).intValue,
                                   counted: (item["counted"] as! NSNumber).intValue, waited: Self.number(item["waited"])!)
            let expected = item["next"] as? [String: Any]
            #expect(next?.wait == Self.number(expected?["wait"]), "\(item)")
            #expect(next?.counted == (expected?["counted"] as? NSNumber)?.intValue, "\(item)")
            #expect(next?.waited == Self.number(expected?["waited"]), "\(item)")
        }
    }

    @Test func anEmptyAccountIsNoRateLimit() throws {
        for item in try Self.cases("classified") {
            let body = try JSONSerialization.data(withJSONObject: item["body"]!)
            #expect(APIClient.httpStatus((item["status"] as! NSNumber).intValue, body: body) == (item["as"] as! NSNumber).intValue,
                    "\(item)")
        }
    }

    @Test func transcriptionTimeoutsAsTheSharedCasesSay() throws {
        for item in try Self.cases("transcriptionTimeout") {
            let seconds = APIClient.transcriptionTimeout(
                audioSeconds: Self.number(item["audio"])!, attempt: (item["attempt"] as! NSNumber).intValue,
                maxAttempts: (item["maxAttempts"] as! NSNumber).intValue, local: item["local"] as! Bool)
            #expect(seconds == Self.number(item["seconds"]), "\(item)")
        }
        func mayBeLocal(_ id: ProviderID, _ url: String) -> Bool {
            APIClient(endpoint: ProviderEndpoint(id: id, baseURL: URL(string: url)!, apiKey: "")).mayBeLocal
        }
        #expect(mayBeLocal(.custom, "https://whisper.example.com/v1") && mayBeLocal(.ollama, "http://192.168.1.20:11434/v1"))
        #expect(mayBeLocal(.openai, "http://localhost:9000/v1") && !mayBeLocal(.groq, ProviderID.groq.defaultBaseURL))
    }

    @Test func aCooldownEndsAndNeverShortens() async throws {
        let now = NetworkClock(100)
        let cooldown = RateLimitCooldown(clock: { now.value })
        let limited = APIError.http(status: 429, message: "slow down", retryAfter: 10)
        cooldown.note("a", after: limited, backoff: 1)
        cooldown.note("a", after: .http(status: 429, message: "", retryAfter: 2), backoff: 1)
        // A limit that doesn't say when it ends: a file waits half a minute, but holds a dictation back for less than that waits.
        cooldown.note("file", after: .http(status: 429, message: ""), backoff: 30)
        #expect(cooldown.remaining("file")?.seconds == 8)
        #expect(cooldown.remaining("a")?.seconds == 10 && cooldown.remaining("a")?.error == limited)
        // Another model, or key, isn't held back.
        #expect(cooldown.remaining("b") == nil)
        // More than is waited: the provider's own error at once, asking for too long to be tried again.
        await #expect(throws: APIError.http(status: 429, message: "slow down", retryAfter: 10)) {
            try await cooldown.waitOut("a", longest: 5)
        }
        now.value = 110
        #expect(cooldown.remaining("a") == nil)
        try await cooldown.waitOut("a", longest: 5)
    }
}

/// A clock the test sets.
final class NetworkClock: @unchecked Sendable {
    private let lock = NSLock()
    private var now: Double
    init(_ now: Double) { self.now = now }
    var value: Double {
        get { lock.withLock { now } }
        set { lock.withLock { now = newValue } }
    }
}

// Shares MockOpenRouter.handler with the other suites that do, so it must run in the same serialized suite.
extension PipelineTests {
    /// A client of the fake server, with a cool-down no other test sees.
    private func limitedClient() -> APIClient {
        APIClient(endpoint: .openRouter(apiKey: "test"), session: MockOpenRouter.session(), cooldown: RateLimitCooldown())
    }

    private func tone(seconds: Double) -> [Int16] {
        (0..<AudioFormat.sampleCount(forSeconds: seconds)).map { Int16(6000 * sin(Double($0) * 0.2)) }
    }

    private static let limited = Data(#"{"error":{"message":"Rate limit reached"}}"#.utf8)

    @Test func aRateLimitIsWaitedOutAsLongAsItSays() async throws {
        let calls = NetworkClock(0)
        MockOpenRouter.headers = { $0 == 429 ? ["Retry-After": "0.4"] : [:] }
        defer { MockOpenRouter.headers = nil }
        MockOpenRouter.handler = { _, _ in
            calls.value += 1
            return calls.value == 1 ? (429, Self.limited) : (200, Data(#"{"text":"ok"}"#.utf8))
        }
        let client = limitedClient()
        let start = ProcessInfo.processInfo.systemUptime
        let text = try await client.transcribeWithRetry(samples: tone(seconds: 1), options: .init(model: "m"),
                                                        policy: RetryPolicy(maxAttempts: 3, baseDelay: 0.01))
        #expect(text == "ok" && calls.value == 2)
        #expect(ProcessInfo.processInfo.systemUptime - start >= 0.38)
    }

    @Test func aLongRateLimitIsNotAskedAgain() async throws {
        let calls = NetworkClock(0)
        MockOpenRouter.headers = { $0 == 429 ? ["Retry-After": "300"] : [:] }
        defer { MockOpenRouter.headers = nil }
        MockOpenRouter.handler = { _, _ in
            MockOpenRouter.lock.withLock { calls.value += 1 }
            return (429, Self.limited)
        }
        let client = limitedClient()
        let pipeline = TranscriptionPipeline(client: client, options: .init(model: "m"),
                                             policy: RetryPolicy(maxAttempts: 4, baseDelay: 0.01), speculate: false)
        pipeline.append(tone(seconds: 3))
        await #expect(throws: PipelineFailure.self) { try await pipeline.finish() }
        // One upload: neither the retries nor the last round sends the audio into the limit again.
        #expect(calls.value == 1)
        #expect(client.isHeldBack(.init(model: "m")) && !client.isHeldBack(.init(model: "other")))
        // Nor is the next dictation's.
        await #expect(throws: APIError.self) {
            try await client.transcribeWithRetry(samples: tone(seconds: 1), options: .init(model: "m"))
        }
        #expect(calls.value == 1)
    }

    @Test func aRateLimitedChunkGetsOneMoreAttemptInTheLastRound() async {
        let calls = NetworkClock(0)
        MockOpenRouter.handler = { _, _ in
            MockOpenRouter.lock.withLock { calls.value += 1 }
            return (429, Self.limited)
        }
        let pipeline = TranscriptionPipeline(client: limitedClient(), options: .init(model: "m"),
                                             policy: RetryPolicy(maxAttempts: 4, baseDelay: 0.01), speculate: false)
        pipeline.append(tone(seconds: 3))
        await #expect(throws: PipelineFailure.self) { try await pipeline.finish() }
        #expect(calls.value == 5)
    }

    /// A dictation would have given up after four attempts; a file keeps asking until its waiting is used up.
    @Test func aFileWaitsARateLimitOut() async throws {
        let calls = NetworkClock(0)
        MockOpenRouter.handler = { _, _ in
            MockOpenRouter.lock.withLock {
                calls.value += 1
                return calls.value <= 6 ? (429, Self.limited) : (200, Data(#"{"text":"ok"}"#.utf8))
            }
        }
        func pipeline(longestWait: Double) -> TranscriptionPipeline {
            TranscriptionPipeline(client: limitedClient(), options: .init(model: "m"),
                                  policy: RetryPolicy(baseDelay: 0.01, longestWait: longestWait, waitsOutLimits: true), speculate: false)
        }
        let patient = pipeline(longestWait: 10)
        patient.append(tone(seconds: 3))
        #expect(try await patient.finish() == "ok")
        #expect(calls.value == 7)

        // Once it is used up the chunk counts as kept out, and the file stops there.
        calls.value = -1_000
        let spent = pipeline(longestWait: 0.05)
        spent.append(tone(seconds: 3))
        await #expect(throws: PipelineFailure.self) { try await spent.finish() }
        #expect(spent.chunkCounts().limited == 1 && FileTranscription.shouldGiveUp(spent.chunkCounts()))
        #expect(calls.value < -990)
    }

    @Test func theTimeARateLimitTookIsNotTheProvidersSpeed() async throws {
        let calls = NetworkClock(0)
        MockOpenRouter.headers = { $0 == 429 ? ["Retry-After": "0.2"] : [:] }
        defer { MockOpenRouter.headers = nil }
        MockOpenRouter.handler = { _, _ in
            MockOpenRouter.lock.withLock { calls.value += 1 }
            return calls.value == 1 ? (429, Self.limited) : (200, Data(#"{"text":"ok"}"#.utf8))
        }
        let latency = TranscriptionLatency()
        for timed in [0, 1] {
            let pipeline = TranscriptionPipeline(client: limitedClient(), options: .init(model: "m"),
                                                 policy: RetryPolicy(maxAttempts: 3, baseDelay: 0.01), latency: latency, speculate: false)
            pipeline.append(tone(seconds: 2))
            #expect(try await pipeline.finish() == "ok")
            #expect(latency.samples == timed)
        }
    }

    @Test func nothingIsSentAheadWhileHeldBack() async throws {
        let calls = NetworkClock(0)
        MockOpenRouter.handler = { _, _ in
            MockOpenRouter.lock.withLock { calls.value += 1 }
            return (200, Data(#"{"text":"ok"}"#.utf8))
        }
        let now = NetworkClock(100)
        let cooldown = RateLimitCooldown(clock: { now.value })
        let client = APIClient(endpoint: .openRouter(apiKey: "test"), session: MockOpenRouter.session(), cooldown: cooldown)
        cooldown.note(RateLimitCooldown.key(client.endpoint, "m"), after: .http(status: 429, message: "", retryAfter: 10), backoff: 1)
        let pipeline = TranscriptionPipeline(client: client, options: .init(model: "m"))
        pipeline.append(tone(seconds: 2) + [Int16](repeating: 0, count: AudioFormat.sampleCount(forSeconds: 0.5)))
        #expect(!pipeline.endsInCoveredPause)
        // The limit has passed and the pause is still on.
        now.value = 111
        pipeline.append([Int16](repeating: 0, count: AudioFormat.sampleCount(forSeconds: 0.1)))
        #expect(pipeline.endsInCoveredPause)
        #expect(try await pipeline.finish() == "ok")
        #expect(pipeline.tailWasSpeculative && calls.value == 1)
    }

    @Test func aNullErrorInAGoodAnswerIsNone() async throws {
        MockOpenRouter.handler = { request, _ in
            request.url!.path.hasSuffix("/chat/completions")
                ? (200, Data("data: {\"error\":null,\"choices\":[{\"delta\":{\"content\":\"ok\"}}]}\n\ndata: [DONE]\n\n".utf8))
                : (200, Data(#"{"text":"hi","error":null,"err_code":null}"#.utf8))
        }
        let client = limitedClient()
        #expect(try await client.transcribe(wav: Data(), options: .init(model: "m"), timeout: 5) == "hi")
        #expect(try await client.polish(transcript: "x", options: PolishOptions(model: "m")).text == "ok")
    }

    @Test func aLineSeparatorInAnAnswerStays() async throws {
        MockOpenRouter.handler = { _, _ in
            (200, Data("data: {\"choices\":[{\"delta\":{\"content\":\"one\u{2028}two \"}}]}\r\n\r\ndata: {\"choices\":[{\"delta\":{\"content\":\"three\u{85}four\"}}]}\r\n\r\ndata: [DONE]\r\n\r\n".utf8))
        }
        // A mode's answer comes as it is, with nothing tidied.
        var options = PolishOptions(model: "m")
        options.customInstruction = "as it is"
        let result = try await limitedClient().polish(transcript: "x", options: options)
        #expect(result.text == "one\u{2028}two three\u{85}four")
    }

    @Test func aRefusalThatNamesNoParameterKeepsTheFullRequest() async throws {
        var bodies: [[String: Any]] = []
        var answer = (400, Data(#"{"error":{"message":"Provider returned error","metadata":{"raw":"{\"message\":\"context too long\"}"}}}"#.utf8))
        MockOpenRouter.handler = { _, body in
            bodies.append(try! JSONSerialization.jsonObject(with: body) as! [String: Any])
            return answer
        }
        let client = limitedClient()
        let options = PolishOptions(model: "refuses-once")
        await #expect(throws: APIError.self) { try await client.polish(transcript: "x", options: options) }
        #expect(bodies.count == 1)
        // A parameter is named, but the bare request fails too: it wasn't the trouble, and the model isn't marked.
        answer = (400, Data(#"{"error":{"message":"temperature out of range"}}"#.utf8))
        await #expect(throws: APIError.self) { try await client.polish(transcript: "x", options: options) }
        #expect(bodies.count == 3 && bodies[2]["temperature"] == nil)
        answer = (200, Data("data: {\"choices\":[{\"delta\":{\"content\":\"ok\"}}]}\n\ndata: [DONE]\n\n".utf8))
        #expect(try await client.polish(transcript: "x", options: options).text == "ok")
        #expect(bodies.count == 4 && bodies[3]["temperature"] != nil)
    }

    @Test func aStreamThatBreaksOffIsAskedForOnceMore() async throws {
        let part = "data: {\"choices\":[{\"delta\":{\"content\":\"half\"}}]}\n\n"
        let whole = "data: {\"choices\":[{\"delta\":{\"content\":\"the whole\"}}]}\n\ndata: [DONE]\n\n"
        var answers = [(200, part), (200, whole)]
        var calls = 0
        MockOpenRouter.handler = { _, _ in
            calls += 1
            let (status, text) = answers.isEmpty ? (200, part) : answers.removeFirst()
            return (status, Data(text.utf8))
        }
        let client = limitedClient()
        let options = PolishOptions(model: "breaks-off")
        let result = try await client.polish(transcript: "x", options: options)
        #expect(result.text == "the whole" && !result.truncated && calls == 2)
        // The second try fails: what came first is returned, cut off, as without it.
        answers = [(200, part), (503, "{}")]
        #expect(try await client.polish(transcript: "x", options: options).truncated)
        #expect(calls == 4)
        // A server that never says it has finished: asked twice once, then once each time, until it does say.
        #expect(try await client.polish(transcript: "x", options: options).truncated)
        #expect(calls == 6)
        #expect(try await client.polish(transcript: "x", options: options).truncated)
        #expect(calls == 7)
        answers = [(200, whole), (200, part), (200, whole)]
        #expect(try await client.polish(transcript: "x", options: options).truncated == false)
        #expect(try await client.polish(transcript: "x", options: options).truncated == false)
        #expect(calls == 10)
    }

    @Test func aFailedOrForgottenWarmUpIsDoneAgain() async {
        let config = URLSessionConfiguration.ephemeral
        config.protocolClasses = [NoConnection.self]
        let down = APIClient(endpoint: .openRouter(apiKey: "k"), session: URLSession(configuration: config))
        MockOpenRouter.handler = { _, _ in (404, Data()) }
        let preconnector = Preconnector(minimumInterval: 20, clock: { 100 })
        for task in preconnector.warm([down]) { await task.value }
        // It failed, so the next key down tries again at once.
        let second = preconnector.warm([limitedClient()])
        #expect(second.count == 1)
        for task in second { await task.value }
        #expect(preconnector.warm([limitedClient()]).isEmpty)
        // The network changed.
        preconnector.forget()
        let third = preconnector.warm([limitedClient()])
        #expect(third.count == 1)
        for task in third { await task.value }
    }
}

/// A host that can't be reached.
private final class NoConnection: URLProtocol {
    override class func canInit(with request: URLRequest) -> Bool { true }
    override class func canonicalRequest(for request: URLRequest) -> URLRequest { request }
    override func startLoading() { client?.urlProtocol(self, didFailWithError: URLError(.cannotConnectToHost)) }
    override func stopLoading() {}
}
