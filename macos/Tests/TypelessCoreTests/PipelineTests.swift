import Foundation
import Testing
@testable import TypelessCore

/// Fake OpenRouter: answers each STT request with the chunk's sample count so ordering can be checked,
/// and injects failures on demand.
final class MockOpenRouter: URLProtocol {
    nonisolated(unsafe) static var handler: ((URLRequest, Data) -> (Int, Data))?
    /// Seconds to hold a response back (answered later on another queue, so other requests aren't held up).
    nonisolated(unsafe) static var delay: ((Data) -> TimeInterval)?
    /// Header fields a response with this status carries; none when unset.
    nonisolated(unsafe) static var headers: ((Int) -> [String: String])?
    nonisolated(unsafe) static var lock = NSLock()
    private var stopped = false

    override class func canInit(with request: URLRequest) -> Bool { true }
    override class func canonicalRequest(for request: URLRequest) -> URLRequest { request }
    override func stopLoading() { MockOpenRouter.lock.withLock { stopped = true } }

    override func startLoading() {
        // URLSession starts loading a request even when it was cancelled first (a dropped speculative tail, say), and on
        // a busy runner that can happen after its test has ended: the next test's handler then counted it. A server
        // never sees such a request.
        guard task?.state == .running else { return }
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
        let (status, data) = Self.handler!(request, body)
        let wait = Self.delay?(body) ?? 0
        guard wait > 0 else { return respond(status, data) }
        DispatchQueue.global().asyncAfter(deadline: .now() + wait) { [self] in
            if !MockOpenRouter.lock.withLock({ stopped }) { respond(status, data) }
        }
    }

    private func respond(_ status: Int, _ data: Data) {
        let response = HTTPURLResponse(url: request.url!, statusCode: status, httpVersion: nil,
                                       headerFields: MockOpenRouter.headers?(status))!
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        client?.urlProtocol(self, didLoad: data)
        client?.urlProtocolDidFinishLoading(self)
    }

    static func session() -> URLSession {
        let config = URLSessionConfiguration.ephemeral
        config.protocolClasses = [MockOpenRouter.self]
        return URLSession(configuration: config)
    }
}

/// Sends nothing but OpenRouter's keep-alive comments, every 50 ms: a model that never starts answering.
final class KeepAliveServer: URLProtocol {
    private let lock = NSLock()
    private var stopped = false

    override class func canInit(with request: URLRequest) -> Bool { true }
    override class func canonicalRequest(for request: URLRequest) -> URLRequest { request }
    override func stopLoading() { lock.withLock { stopped = true } }

    override func startLoading() {
        let response = HTTPURLResponse(url: request.url!, statusCode: 200, httpVersion: nil,
                                       headerFields: ["Content-Type": "text/event-stream"])!
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        tick()
    }

    private func tick() {
        guard !lock.withLock({ stopped }) else { return }
        client?.urlProtocol(self, didLoad: Data(": OPENROUTER PROCESSING\n\n".utf8))
        DispatchQueue.global().asyncAfter(deadline: .now() + 0.05) { [self] in tick() }
    }
}

@Suite(.serialized) struct PipelineTests {
    private func speech(seconds: Double) -> [Int16] {
        let n = AudioFormat.sampleCount(forSeconds: seconds)
        return (0..<n).map { i in
            // Loud tone with a short pause every 7 seconds.
            let t = AudioFormat.seconds(forSampleCount: i)
            return t.truncatingRemainder(dividingBy: 7) < 0.4 ? 0 : Int16(6000 * sin(Double(i) * 0.2))
        }
    }

    @Test func longRecordingSurvivesTransientFailures() async throws {
        var attemptsPerChunk: [String: Int] = [:]
        MockOpenRouter.handler = { _, body in
            let json = try! JSONSerialization.jsonObject(with: body) as! [String: Any]
            let audio = json["input_audio"] as! [String: String]
            let wav = Data(base64Encoded: audio["data"]!)!
            let samples = WAV.decodeSamples(wav)!
            let key = audio["data"]!
            MockOpenRouter.lock.lock()
            attemptsPerChunk[key, default: 0] += 1
            let attempt = attemptsPerChunk[key]!
            MockOpenRouter.lock.unlock()
            // Every chunk fails with 503 on its first attempt.
            if attempt == 1 { return (503, Data(#"{"error":{"message":"upstream timeout"}}"#.utf8)) }
            return (200, try! JSONSerialization.data(withJSONObject: ["text": "[\(samples.count)]"]))
        }

        let client = APIClient(endpoint: .openRouter(apiKey: "test"), session: MockOpenRouter.session())
        // Counts every sample and every request, so without trimming and speculative tails (tested on their own).
        let pipeline = TranscriptionPipeline(
            client: client,
            options: .init(model: "m"),
            policy: RetryPolicy(maxAttempts: 3, baseDelay: 0.01),
            trimSilence: false,
            speculate: false
        )
        let audio = speech(seconds: 130)
        let block = AudioFormat.sampleCount(forSeconds: 0.1)
        var i = 0
        while i < audio.count {
            pipeline.append(Array(audio[i..<min(i + block, audio.count)]))
            i += block
        }
        let text = try await pipeline.finish()

        // Every chunk's sample count shows up, in order, and they add up to the whole recording.
        let counts = text.split(separator: "]").map { Int($0.drop(while: { $0 == "[" || $0 == " " }))! }
        #expect(counts.count >= 5)
        #expect(counts.reduce(0, +) == audio.count)
        #expect(attemptsPerChunk.values.allSatisfy { $0 == 2 })
    }

    @Test func permanentFailureKeepsPartialText() async throws {
        let audio = speech(seconds: 40)
        let reference = Chunker()
        let cut = reference.append(audio)
        let firstChunkSize = cut.first!.samples.count
        let chunkCount = cut.count + (reference.finish() == nil ? 0 : 1)
        MockOpenRouter.handler = { _, body in
            let json = try! JSONSerialization.jsonObject(with: body) as! [String: Any]
            let data = (json["input_audio"] as! [String: String])["data"]!
            let samples = WAV.decodeSamples(Data(base64Encoded: data)!)!
            if samples.count == firstChunkSize { return (200, Data(#"{"text":"第一段"}"#.utf8)) }
            return (500, Data(#"{"error":{"message":"down"}}"#.utf8))
        }
        let client = APIClient(endpoint: .openRouter(apiKey: "test"), session: MockOpenRouter.session())
        // Recognises the first chunk by its length, so it's sent untrimmed.
        let pipeline = TranscriptionPipeline(client: client, options: .init(model: "m"),
                                             policy: RetryPolicy(maxAttempts: 2, baseDelay: 0.01), trimSilence: false)
        pipeline.append(audio)
        do {
            _ = try await pipeline.finish()
            Issue.record("expected failure")
        } catch let failure as PipelineFailure {
            #expect(failure.partialText == "第一段")
            #expect(chunkCount >= 2 && failure.failedChunks == Array(1..<chunkCount))
            #expect(pipeline.completedTranscripts() == [0: "第一段"])
            // What each of them failed with, for sending it again by itself (see `AutoRetry`).
            #expect(failure.errors.count == failure.failedChunks.count)
            #expect(AutoRetry.mark(errors: failure.errors, before: nil, now: Date())?.cause == "server")
        }
    }

    @Test func authErrorIsNotRetried() async throws {
        var calls = 0
        MockOpenRouter.handler = { _, _ in
            MockOpenRouter.lock.lock(); calls += 1; MockOpenRouter.lock.unlock()
            return (401, Data(#"{"error":{"message":"No auth credentials found"}}"#.utf8))
        }
        let client = APIClient(endpoint: .openRouter(apiKey: "bad"), session: MockOpenRouter.session())
        let pipeline = TranscriptionPipeline(client: client, options: .init(model: "m"),
                                             policy: RetryPolicy(maxAttempts: 4, baseDelay: 0.01))
        pipeline.append(speech(seconds: 5))
        let failure = await #expect(throws: PipelineFailure.self) { try await pipeline.finish() }
        #expect(AutoRetry.mark(errors: failure?.errors ?? [], before: nil, now: Date()) == nil)
        // Permanent errors are neither retried nor re-sent in the final round.
        #expect(calls == 1)
    }

    @Test func silenceIsSkippedWithoutRequests() async throws {
        var calls = 0
        MockOpenRouter.handler = { _, _ in calls += 1; return (200, Data(#"{"text":"Thanks for watching!"}"#.utf8)) }
        let client = APIClient(endpoint: .openRouter(apiKey: "k"), session: MockOpenRouter.session())
        let pipeline = TranscriptionPipeline(client: client, options: .init(model: "m"))
        pipeline.append([Int16](repeating: 3, count: AudioFormat.sampleCount(forSeconds: 4)))
        #expect(try await pipeline.finish() == "")
        #expect(calls == 0)
    }

    @Test func polishStreamsAndSanitizes() async throws {
        MockOpenRouter.handler = { request, body in
            #expect(request.url!.path.hasSuffix("/chat/completions"))
            let json = try! JSONSerialization.jsonObject(with: body) as! [String: Any]
            #expect(json["stream"] as? Bool == true)
            let sse = """
            : OPENROUTER PROCESSING

            data: {"choices":[{"delta":{"content":"我想做一个"}}]}

            data: {"choices":[{"delta":{"content":"语音输入软件。"},"finish_reason":"stop"}]}

            data: [DONE]

            """
            return (200, Data(sse.utf8))
        }
        let client = APIClient(endpoint: .openRouter(apiKey: "k"), session: MockOpenRouter.session())
        let result = try await client.polish(transcript: "嗯我想做一个呃语音输入软件", options: PolishOptions(model: "m"))
        #expect(result.text == "我想做一个语音输入软件。")
        #expect(result.truncated == false)
    }
}

// Shares MockOpenRouter.handler with the tests above, so it must run in the same serialized suite.
extension PipelineTests {
    private func endpoint(_ id: ProviderID, key: String = "k") -> ProviderEndpoint {
        ProviderEndpoint(id: id, baseURL: URL(string: id == .custom ? "http://localhost:9000/v1" : id.defaultBaseURL)!, apiKey: key)
    }

    @Test func multipartTranscriptionForOpenAICompatible() async throws {
        MockOpenRouter.handler = { request, body in
            #expect(request.url!.absoluteString == "https://api.groq.com/openai/v1/audio/transcriptions")
            #expect(request.value(forHTTPHeaderField: "Content-Type")!.hasPrefix("multipart/form-data; boundary="))
            #expect(request.value(forHTTPHeaderField: "Authorization") == "Bearer gsk_test")
            let text = String(decoding: body, as: UTF8.self)
            #expect(text.contains(#"name="file"; filename="audio.wav""#))
            #expect(text.contains("name=\"model\"\r\n\r\nwhisper-large-v3-turbo\r\n"))
            #expect(text.contains("name=\"language\"\r\n\r\nzh\r\n"))
            #expect(!text.contains("input_audio"))
            return (200, Data(#"{"text":"你好"}"#.utf8))
        }
        let client = APIClient(endpoint: endpoint(.groq, key: "gsk_test"), session: MockOpenRouter.session())
        let text = try await client.transcribe(wav: WAV.encode(samples: [1, 2, 3]),
                                               options: .init(model: "whisper-large-v3-turbo", language: "zh"), timeout: 5)
        #expect(text == "你好")
    }

    @Test func customEndpointWorksWithoutKey() async throws {
        MockOpenRouter.handler = { request, _ in
            #expect(request.value(forHTTPHeaderField: "Authorization") == nil)
            return (200, Data(#"{"text":"local"}"#.utf8))
        }
        let client = APIClient(endpoint: endpoint(.custom, key: ""), session: MockOpenRouter.session())
        #expect(try await client.transcribe(wav: WAV.encode(samples: [1]), options: .init(model: "w"), timeout: 5) == "local")
    }

    @Test func missingKeyIsReported() async {
        let client = APIClient(endpoint: endpoint(.openai, key: " "), session: MockOpenRouter.session())
        await #expect(throws: APIError.missingAPIKey("OpenAI")) {
            try await client.transcribe(wav: Data(), options: .init(model: "m"), timeout: 5)
        }
    }

    @Test func polishBodyAdaptsToProvider() {
        let options = PolishOptions(model: "m")
        let openRouter = APIClient(endpoint: endpoint(.openrouter)).polishBody(transcript: "x", options: options, includeOptional: true)
        #expect(openRouter["provider"] != nil && openRouter["temperature"] != nil && openRouter["max_tokens"] != nil)
        let openAI = APIClient(endpoint: endpoint(.openai)).polishBody(transcript: "x", options: options, includeOptional: true)
        #expect(openAI["temperature"] == nil && openAI["provider"] == nil && openAI["reasoning"] == nil)
        let deepSeek = APIClient(endpoint: endpoint(.deepseek)).polishBody(transcript: "x", options: options, includeOptional: true)
        #expect(deepSeek["temperature"] as? Double == 0.2 && deepSeek["provider"] == nil)
        let bare = APIClient(endpoint: endpoint(.openrouter)).polishBody(transcript: "x", options: options, includeOptional: false)
        #expect(Set(bare.keys) == ["model", "stream", "messages"])
    }

    @Test func polishAsksTheChosenHostFirst() {
        let client = APIClient(endpoint: endpoint(.openrouter))
        let automatic = client.polishBody(transcript: "x", options: PolishOptions(model: "m"), includeOptional: true)
        let routing = automatic["provider"] as? [String: Any]
        #expect(routing?["sort"] as? String == "latency" && routing?["order"] == nil)
        let pinned = client.polishBody(transcript: "x", options: PolishOptions(model: "m", host: "groq"), includeOptional: true)
        let pinnedRouting = pinned["provider"] as? [String: Any]
        // The chosen host goes first, and the others stay behind it in case it's down.
        #expect(pinnedRouting?["order"] as? [String] == ["groq"])
        #expect(pinnedRouting?["allow_fallbacks"] as? Bool == true && pinnedRouting?["sort"] as? String == "latency")
        let blank = client.polishBody(transcript: "x", options: PolishOptions(model: "m", host: " "), includeOptional: true)
        #expect((blank["provider"] as? [String: Any])?["order"] == nil)
        // Only OpenRouter routes between hosts.
        let groq = APIClient(endpoint: endpoint(.groq)).polishBody(transcript: "x", options: PolishOptions(model: "m", host: "groq"),
                                                                   includeOptional: true)
        #expect(groq["provider"] == nil)
    }

    @Test func hostsAreParsedCheapestFirst() {
        let json = #"""
        {"data":{"id":"openai/gpt-oss-120b","endpoints":[
          {"provider_name":"Groq","tag":"groq","pricing":{"prompt":"0.00000015"},"uptime_last_30m":100},
          {"provider_name":"DeepInfra","tag":"deepinfra/bf16","pricing":{"prompt":"0.000000037"},"uptime_last_30m":96.5},
          {"provider_name":"DeepInfra","tag":"deepinfra/bf16","pricing":{"prompt":"0.000000037"}},
          {"provider_name":"Odd","pricing":{"prompt":"0"}},
          {"provider_name":"Cerebras","tag":"cerebras/fp16","pricing":{}}
        ]}}
        """#
        let hosts = APIClient.parseHosts(Data(json.utf8))
        #expect(hosts.map(\.tag) == ["deepinfra/bf16", "groq", "cerebras/fp16"])
        #expect(hosts[0].name == "DeepInfra" && hosts[0].uptime == 96.5 && hosts[0].inputPrice == 0.000000037)
        #expect(hosts[2].inputPrice == nil)
        #expect(APIClient.parseHosts(Data("{}".utf8)).isEmpty)
    }

    @Test func listHostsAsksForTheModelsEndpoints() async throws {
        MockOpenRouter.handler = { request, _ in
            #expect(request.url?.path.hasSuffix("/models/openai/gpt-oss-120b/endpoints") == true)
            return (200, Data(#"{"data":{"endpoints":[{"provider_name":"Groq","tag":"groq"}]}}"#.utf8))
        }
        let client = APIClient(endpoint: endpoint(.openrouter), session: MockOpenRouter.session())
        #expect(try await client.listHosts(model: "openai/gpt-oss-120b:nitro").map(\.tag) == ["groq"])
        #expect(try await APIClient(endpoint: endpoint(.groq), session: MockOpenRouter.session()).listHosts(model: "a/b").isEmpty)
    }

    @Test func polishRetriesWithoutRejectedParameter() async throws {
        var bodies: [[String: Any]] = []
        MockOpenRouter.handler = { _, body in
            let json = try! JSONSerialization.jsonObject(with: body) as! [String: Any]
            bodies.append(json)
            if json["temperature"] != nil {
                return (400, Data(#"{"error":{"message":"Unsupported value: 'temperature' does not support 0.2"}}"#.utf8))
            }
            return (200, Data("data: {\"choices\":[{\"delta\":{\"content\":\"ok\"}}]}\n\ndata: [DONE]\n\n".utf8))
        }
        let client = APIClient(endpoint: endpoint(.deepseek), session: MockOpenRouter.session())
        let result = try await client.polish(transcript: "x", options: PolishOptions(model: "rejects-temperature"))
        #expect(result.text == "ok")
        #expect(bodies.count == 2)
        // The next clean-up with that model goes out bare at once, without paying for the refusal again.
        #expect(try await client.polish(transcript: "y", options: PolishOptions(model: "rejects-temperature")).text == "ok")
        #expect(bodies.count == 3)
        #expect(bodies.last?["temperature"] == nil)
    }

    @Test func aConnectionLostMidAnswerIsANetworkError() async throws {
        // The network goes away after the first token: a failure, not a hang nor a half answer taken for the whole one,
        // and one that asking again can help (as on Windows).
        let config = URLSessionConfiguration.ephemeral
        config.protocolClasses = [DroppingStream.self]
        let client = APIClient(endpoint: .openRouter(apiKey: "k"), session: URLSession(configuration: config))
        do {
            _ = try await client.polish(transcript: "x", options: PolishOptions(model: "m"))
            Issue.record("a stream that broke off answered")
        } catch {
            let api = APIError.from(error)
            #expect(api.isRetryable)
            #expect(api.networkFailure == .connectionLost)
        }
    }

    @Test func aTranscriptionWhoseConnectionIsLostIsSentAgain() async throws {
        // Each chunk's first request finds the connection gone, as after a sleep or a network change: sent again, and
        // the text is whole.
        ResettingTranscriptions.attempts = [:]
        let config = URLSessionConfiguration.ephemeral
        config.protocolClasses = [ResettingTranscriptions.self]
        let client = APIClient(endpoint: .openRouter(apiKey: "test"), session: URLSession(configuration: config))
        let pipeline = TranscriptionPipeline(
            client: client, options: .init(model: "m"), policy: RetryPolicy(maxAttempts: 3, baseDelay: 0.01),
            trimSilence: false, speculate: false
        )
        let audio = speech(seconds: 40)
        pipeline.append(audio)
        let text = try await pipeline.finish()
        let counts = text.split(separator: "]").map { Int($0.drop(while: { $0 == "[" || $0 == " " }))! }
        #expect(counts.reduce(0, +) == audio.count)
        let attempts = ResettingTranscriptions.lock.withLock { ResettingTranscriptions.attempts }
        #expect(attempts.count >= 2)
        #expect(attempts.values.allSatisfy { $0 == 2 })
    }

    @Test func cutOffAnswersAreTruncated() async throws {
        let client = APIClient(endpoint: .openRouter(apiKey: "k"), session: MockOpenRouter.session())
        func polish(_ sse: String) async throws -> APIClient.PolishResult {
            MockOpenRouter.handler = { _, _ in (200, Data(sse.utf8)) }
            return try await client.polish(transcript: "x", options: PolishOptions(model: "m"))
        }
        let content = "data: {\"choices\":[{\"delta\":{\"content\":\"ok\"}}]}\n\n"
        let filtered = "data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"content_filter\"}]}\n\ndata: [DONE]\n\n"
        #expect(try await polish(content + filtered).truncated)
        // The connection broke off: neither a finish reason nor [DONE].
        #expect(try await polish(content).truncated)
        #expect(try await polish(content + "data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"stop\"}]}\n\n").truncated == false)
        #expect(try await polish(content + "data: [DONE]\n\n").truncated == false)
    }

    @Test func streamErrorKeepsItsStatus() async {
        let client = APIClient(endpoint: .openRouter(apiKey: "k"), session: MockOpenRouter.session())
        MockOpenRouter.handler = { _, _ in
            (200, Data("data: {\"error\":{\"code\":402,\"message\":\"Insufficient credits\"}}\n\n".utf8))
        }
        await #expect(throws: APIError.http(status: 402, message: "Insufficient credits")) {
            try await client.polish(transcript: "x", options: PolishOptions(model: "m"))
        }
        MockOpenRouter.handler = { _, _ in (200, Data("data: {\"error\":{\"message\":\"boom\"}}\n\n".utf8)) }
        await #expect(throws: APIError.http(status: 502, message: "boom")) {
            try await client.polish(transcript: "x", options: PolishOptions(model: "m"))
        }
    }

    @Test func transcriptionErrorBodyKeepsItsStatus() async {
        var calls = 0
        MockOpenRouter.handler = { _, _ in
            MockOpenRouter.lock.withLock { calls += 1 }
            return (200, Data(#"{"error":{"code":401,"message":"No auth credentials found"}}"#.utf8))
        }
        let client = APIClient(endpoint: .openRouter(apiKey: "k"), session: MockOpenRouter.session())
        await #expect(throws: APIError.http(status: 401, message: "No auth credentials found")) {
            try await client.transcribeWithRetry(samples: [1, 2, 3], options: .init(model: "m"),
                                                 policy: RetryPolicy(maxAttempts: 3, baseDelay: 0.01))
        }
        // A 401 isn't retried, even inside a 200.
        #expect(calls == 1)
    }

    @Test func keepAliveCommentsDontPostponeTheFirstTokenDeadline() async {
        let config = URLSessionConfiguration.ephemeral
        config.protocolClasses = [KeepAliveServer.self]
        let client = APIClient(endpoint: .openRouter(apiKey: "k"), session: URLSession(configuration: config))
        let start = Date()
        await #expect(throws: APIError.timeout(seconds: 0.3)) {
            try await client.polish(transcript: "x", options: PolishOptions(model: "m"), firstTokenTimeout: 0.3)
        }
        #expect(Date().timeIntervalSince(start) < 3)
    }

    @Test func localization() {
        UserDefaults.standard.set("en", forKey: AppLanguage.defaultsKey)
        #expect(L("中文", "English") == "English")
        UserDefaults.standard.set("zh", forKey: AppLanguage.defaultsKey)
        #expect(L("中文", "English") == "中文")
        UserDefaults.standard.removeObject(forKey: AppLanguage.defaultsKey)
    }
}

/// The two responses differ only in whether the prelude contains a real content token. Both hold [DONE] back
/// well past the first-token deadline, while staying inside the idle/total limits. No elapsed-time assertions.
private final class FirstTokenServer: URLProtocol {
    private let lock = NSLock()
    private var stopped = false
    override class func canInit(with request: URLRequest) -> Bool { true }
    override class func canonicalRequest(for request: URLRequest) -> URLRequest { request }
    override func stopLoading() { lock.withLock { stopped = true } }
    override func startLoading() {
        let response = HTTPURLResponse(url: request.url!, statusCode: 200, httpVersion: nil,
                                       headerFields: ["Content-Type": "text/event-stream"])!
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        let prelude = request.url?.host == "content.test"
            ? "data: {\"choices\":[{\"delta\":{\"content\":\"hello\"}}]}\n\n"
            : "data: {\"choices\":[{\"delta\":{\"role\":\"assistant\",\"content\":\"\",\"reasoning\":\"thinking\"}}],\"usage\":{\"prompt_tokens\":12}}\n\n"
        client?.urlProtocol(self, didLoad: Data(prelude.utf8))
        DispatchQueue.global().asyncAfter(deadline: .now() + 2) { [self] in
            lock.withLock {
                guard !stopped else { return }
                client?.urlProtocol(self, didLoad: Data("data: [DONE]\n\n".utf8))
                client?.urlProtocolDidFinishLoading(self)
            }
        }
    }
}

extension PipelineTests {
    @Test func onlyContentDisarmsTheFirstTokenDeadline() async throws {
        let config = URLSessionConfiguration.ephemeral
        config.protocolClasses = [FirstTokenServer.self]
        let session = URLSession(configuration: config)
        defer { session.invalidateAndCancel() }
        func client(_ host: String) -> APIClient {
            APIClient(endpoint: .init(id: .custom, baseURL: URL(string: "https://\(host)/v1")!, apiKey: "k"), session: session)
        }
        await #expect(throws: APIError.timeout(seconds: 1)) {
            try await client("metadata.test").polish(transcript: "hello", options: .init(model: "m"),
                                                     idleTimeout: 10, totalTimeout: 10, firstTokenTimeout: 1)
        }
        let partials = Recorded<String>()
        let result = try await client("content.test").polish(transcript: "hello", options: .init(model: "m"),
                                                            idleTimeout: 10, totalTimeout: 10, firstTokenTimeout: 1,
                                                            onPartial: { partials.add($0) })
        #expect(result.text == "hello" && !result.truncated)
        #expect(partials.all == ["hello"])
    }

    @Test func usageDoesNotCompleteAStreamAndDoneStopsParsing() async throws {
        let client = APIClient(endpoint: .openRouter(apiKey: "k"), session: MockOpenRouter.session())
        let content = "data: {\"choices\":[{\"delta\":{\"content\":\"partial\"}}]}\n\n"
        let usage = "data: {\"choices\":[],\"usage\":{\"prompt_tokens\":12,\"completion_tokens\":3}}\n\n"
        for ending in ["", "data: {\"choices\":[{\"finish_reason\":\"content_filter\"}]}\n\n"] {
            MockOpenRouter.handler = { _, _ in (200, Data((content + ending + usage).utf8)) }
            let result = try await client.polish(transcript: "original", options: .init(model: "m"))
            #expect(result.text == "partial" && result.truncated)
            #expect(result.usage?.inputTokens == 12 && result.usage?.outputTokens == 3)
            #expect(Prompts.fallback(input: "original", output: result.text, truncated: result.truncated) == .truncated)
        }
        MockOpenRouter.handler = { _, _ in
            (200, Data((content + usage + "data: [DONE]\n\ndata: {\"error\":{\"message\":\"too late\"}}\n\n").utf8))
        }
        let result = try await client.polish(transcript: "original", options: .init(model: "m"))
        #expect(result.text == "partial" && !result.truncated)
    }
}

/// A clean-up stream whose connection is lost after its first token.
final class DroppingStream: URLProtocol {
    override class func canInit(with request: URLRequest) -> Bool { true }
    override class func canonicalRequest(for request: URLRequest) -> URLRequest { request }
    override func stopLoading() {}

    override func startLoading() {
        let response = HTTPURLResponse(url: request.url!, statusCode: 200, httpVersion: nil,
                                       headerFields: ["Content-Type": "text/event-stream"])!
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        client?.urlProtocol(self, didLoad: Data("data: {\"choices\":[{\"delta\":{\"content\":\"partial\"}}]}\n\n".utf8))
        client?.urlProtocol(self, didFailWithError: URLError(.networkConnectionLost))
    }
}

/// Answers every chunk with its sample count, after a lost connection on its first try.
final class ResettingTranscriptions: URLProtocol {
    nonisolated(unsafe) static var attempts: [String: Int] = [:]
    static let lock = NSLock()

    override class func canInit(with request: URLRequest) -> Bool { true }
    override class func canonicalRequest(for request: URLRequest) -> URLRequest { request }
    override func stopLoading() {}

    override func startLoading() {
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
        let json = try! JSONSerialization.jsonObject(with: body) as! [String: Any]
        let audio = json["input_audio"] as! [String: String]
        let key = audio["data"]!
        let attempt = Self.lock.withLock { () -> Int in
            Self.attempts[key, default: 0] += 1
            return Self.attempts[key]!
        }
        if attempt == 1 {
            client?.urlProtocol(self, didFailWithError: URLError(.networkConnectionLost))
            return
        }
        let samples = WAV.decodeSamples(Data(base64Encoded: key)!)!
        let response = HTTPURLResponse(url: request.url!, statusCode: 200, httpVersion: nil, headerFields: nil)!
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        client?.urlProtocol(self, didLoad: try! JSONSerialization.data(withJSONObject: ["text": "[\(samples.count)]"]))
        client?.urlProtocolDidFinishLoading(self)
    }
}
