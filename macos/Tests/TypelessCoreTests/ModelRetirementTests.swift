import Foundation
import Testing
@testable import TypelessCore

/// Models their maker shuts down: the shared cases (testdata/model-retirement-cases.json), and what becomes of a request
/// for one.
@Suite struct ModelRetirementTests {
    private static func cases(_ section: String) throws -> [[String: Any]] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/model-retirement-cases.json"))
        let all = try JSONSerialization.jsonObject(with: data) as! [String: Any]
        return try #require(all[section] as? [[String: Any]])
    }

    @Test func expirationsAsTheSharedCasesSay() throws {
        for item in try Self.cases("expirations") {
            let body = try JSONSerialization.data(withJSONObject: item["body"]!)
            #expect(ModelRetirement.expirations(body) == item["days"] as! [String: String], "\(item["name"]!)")
        }
        #expect(ModelRetirement.expirations(Data("not json".utf8)).isEmpty)
    }

    @Test func noticesAsTheSharedCasesSay() throws {
        for item in try Self.cases("notices") {
            let notices = ModelRetirement.notices(item["models"] as! [String], expirations: item["expirations"] as! [String: String],
                                                  today: item["today"] as! String)
            #expect(notices.map(\.text) == item["notices"] as! [String], "\(item["name"]!)")
        }
    }

    @Test func missingModelsAsTheSharedCasesSay() throws {
        for item in try Self.cases("missing") {
            let status = item["status"] as! Int, message = item["message"] as! String, missing = item["missing"] as! Bool
            let error = APIError.http(status: status, message: message)
            #expect(error.isModelMissing == missing, "\(item)")
            guard missing else { continue }
            #expect(!error.isRetryable && error.refusesEveryRequest, "\(item)")
            // The status stays in the message, which History keeps and the diagnostics reduce to it.
            #expect(Diagnostics.errorKind(error.localizedDescription) == "http \(status)", "\(item)")
            #expect(error.localizedDescription.hasSuffix(message) && !error.localizedDescription.hasPrefix("HTTP"), "\(item)")
        }
    }

    @Test func aPriceListKeepsItsExpirations() throws {
        let catalog = PriceCatalog(fetchedAt: Date(timeIntervalSince1970: 1_790_000_000), models: [:], expirations: ["a/b": "2027-05-07"])
        #expect(PriceCatalog(jsonData: try #require(catalog.jsonData())) == catalog)
        // One an earlier version kept.
        let old = PriceCatalog(jsonData: Data(#"{"fetchedAt":"2026-09-21T14:13:20Z","models":{"a/b":{"inputPerMillion":1}}}"#.utf8))
        #expect(old?.models.count == 1 && old?.expirations == [:])
    }
}

// Shares MockOpenRouter.handler with the other suites that do, so it must run in the same serialized suite.
extension PipelineTests {
    /// A server without the model "gone", which says so as `refusal`; it has every other one. `asked`: the models asked for.
    private func serveWithoutModel(_ refusal: (Int, String), asked: AskedModels) {
        MockOpenRouter.handler = { request, body in
            let model = (try? JSONSerialization.jsonObject(with: body) as? [String: Any])?["model"] as? String ?? ""
            asked.add(model)
            if model.hasPrefix("gone") { return (refusal.0, Data(#"{"error":{"message":"\#(refusal.1)"}}"#.utf8)) }
            return request.url!.path.hasSuffix("/chat/completions")
                ? (200, Data("data: {\"choices\":[{\"delta\":{\"content\":\"ok\"}}]}\n\ndata: [DONE]\n\n".utf8))
                : (200, Data(#"{"text":"ok"}"#.utf8))
        }
    }

    private static let refusals = [(404, "No endpoints found for gone-thinking."), (400, "gone-thinking is not a valid model ID")]

    @Test func aModelThatIsGoneIsAskedForOnceAndTheBackupTakesOver() async throws {
        let client = APIClient(endpoint: .openRouter(apiKey: "test"), session: MockOpenRouter.session(), cooldown: RateLimitCooldown())
        let tone = (0..<AudioFormat.sampleCount(forSeconds: 3)).map { Int16(6000 * sin(Double($0) * 0.2)) }
        for refusal in Self.refusals {
            let asked = AskedModels()
            serveWithoutModel(refusal, asked: asked)
            let alone = TranscriptionPipeline(client: client, options: .init(model: "gone-thinking"),
                                              policy: RetryPolicy(maxAttempts: 4, baseDelay: 0.01), speculate: false)
            alone.append(tone)
            await #expect(throws: PipelineFailure.self) { try await alone.finish() }
            #expect(asked.count("gone-thinking") == 1)

            let pipeline = TranscriptionPipeline(client: client, options: .init(model: "gone-thinking"),
                                                 policy: RetryPolicy(maxAttempts: 4, baseDelay: 0.01),
                                                 backup: (client, .init(model: "backup")), speculate: false)
            pipeline.append(tone)
            #expect(try await pipeline.finish() == "ok")
            #expect(pipeline.backupChunkCount() == 1)

            // By a name of its own: the pipeline's request may still be on its way.
            let cleaned = try await HedgedPolish.run(
                transcript: "x", primary: PolishRoute(client: client, options: PolishOptions(model: "gone-thinking-2")),
                backup: PolishRoute(client: client, options: PolishOptions(model: "backup")), hedgeDelay: 30)
            #expect(cleaned.result.text == "ok" && cleaned.model == "backup")
            // Not sent bare as well, for the "thinking" in its name.
            #expect(asked.count("gone-thinking-2") == 1)
        }
    }

    @Test func aModelThatIsGoneIsNotSentTheAudioTwiceForItsHints() async throws {
        let client = APIClient(endpoint: .preset(.openai, apiKey: "test"), session: MockOpenRouter.session(), cooldown: RateLimitCooldown())
        let calls = AskedModels()
        MockOpenRouter.handler = { _, _ in
            calls.add("")
            return (400, Data(#"{"error":{"message":"The model `gpt-4o-transcribe` does not exist"}}"#.utf8))
        }
        let options = APIClient.TranscriptionOptions(model: "gpt-4o-transcribe", vocabulary: ["Siobhan"])
        #expect(client.promptedTerms(options) == ["Siobhan"])
        await #expect(throws: APIError.self) { try await client.transcribe(wav: Data(), options: options, timeout: 5) }
        #expect(calls.count("") == 1)
    }
}

private final class AskedModels: @unchecked Sendable {
    private let lock = NSLock()
    private var models: [String] = []
    func add(_ model: String) { lock.withLock { models.append(model) } }
    func count(_ model: String) -> Int { lock.withLock { models.filter { $0 == model }.count } }
}
