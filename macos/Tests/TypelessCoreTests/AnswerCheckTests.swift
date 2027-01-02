import Foundation
import Testing
@testable import TypelessCore

/// Which answers of a speech model are believed (`AnswerCheck`).
@Suite struct AnswerCheckTests {
    /// testdata/answer-check-cases.json, shared with the Windows tests so both apps agree.
    private static func cases(_ name: String) throws -> [[String: Any]] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/answer-check-cases.json"))
        let object = try #require(JSONSerialization.jsonObject(with: data) as? [String: Any])
        return try #require(object[name] as? [[String: Any]])
    }

    @Test func inventionsMatchSharedCases() throws {
        for item in try Self.cases("inventions") {
            let text = item["text"] as! String
            #expect(AnswerCheck.isKnownInvention(text) == item["expected"] as! Bool, "\(text)")
        }
    }

    @Test func answersMatchSharedCases() throws {
        for item in try Self.cases("answers") {
            let name = item["name"] as! String
            let hints = item["hints"] as! [String]
            let evidence = AnswerCheck.Evidence(speechSeconds: (item["speechSeconds"] as! NSNumber).doubleValue,
                                                possibleSeconds: (item["possibleSeconds"] as! NSNumber).doubleValue)
            let first = AnswerCheck.withoutInvention(item["answer"] as! String, evidence: evidence)
            #expect(first == item["first"] as! String, "\(name)")
            let doubt = AnswerCheck.doubt(first, hints: hints, evidence: evidence)
            #expect(doubt?.rawValue == item["doubt"] as? String, "\(name)")
            if let doubt, let second = item["second"] as? String {
                let takes = AnswerCheck.takesSecond(second, over: first, doubt: doubt, evidence: evidence)
                #expect(takes == item["takesSecond"] as! Bool, "\(name)")
            }
        }
    }

    @Test func audioMatchesSharedCases() throws {
        for item in try Self.cases("audio") {
            let evidence = AnswerCheck.evidence(VoiceActivityTests.signal(item["segments"] as! [[String: Any]]))
            #expect(abs(evidence.speechSeconds - (item["speechSeconds"] as! NSNumber).doubleValue) < 0.031, "\(item["name"]!): \(evidence)")
            #expect(abs(evidence.possibleSeconds - (item["possibleSeconds"] as! NSNumber).doubleValue) < 0.031, "\(item["name"]!): \(evidence)")
        }
    }

}

/// What the pipeline does about the answers that aren't. In `PipelineTests`, which has the fake server to itself.
extension PipelineTests {
    /// The requests the fake server got: the model and the prompt of each.
    private final class Requests: @unchecked Sendable {
        private let lock = NSLock()
        private var items: [(model: String, prompt: String?)] = []
        var all: [(model: String, prompt: String?)] { lock.withLock { items } }

        /// Notes the request in `body` and returns its number, from 1.
        func add(_ body: Data) -> (number: Int, model: String, prompt: String?) {
            let json = try! JSONSerialization.jsonObject(with: body) as! [String: Any]
            let options = (json["provider"] as? [String: Any])?["options"] as? [String: Any]
            let prompt = (options?["openai"] as? [String: Any])?["prompt"] as? String
            let model = json["model"] as! String
            return lock.withLock {
                items.append((model, prompt))
                return (items.count, model, prompt)
            }
        }
    }

    private static func answer(_ text: String) -> (Int, Data) {
        (200, try! JSONSerialization.data(withJSONObject: ["text": text, "usage": ["seconds": 2]] as [String: Any]))
    }

    private static func checkedPipeline(model: String = "m", vocabulary: [String] = [], backup: Bool = false, speculate: Bool = false,
                                 chunks: Chunker.Config = Chunker.Config()) -> TranscriptionPipeline {
        let client = APIClient(endpoint: .openRouter(apiKey: "test"), session: MockOpenRouter.session())
        return TranscriptionPipeline(client: client, options: .init(model: model, vocabulary: vocabulary), chunkConfig: chunks,
                                     policy: RetryPolicy(maxAttempts: 2, baseDelay: 0.01),
                                     backup: backup ? (client, .init(model: "backup")) : nil, speculate: speculate)
    }

    private static func tone(_ seconds: Double) -> [[String: Any]] {
        [["kind": "silence", "seconds": 0.5], ["kind": "tone", "seconds": seconds, "amplitude": 6000], ["kind": "silence", "seconds": 0.5]]
    }

    @Test func aBlankAnswerToSpeechIsAskedForAgain() async throws {
        let requests = Requests()
        MockOpenRouter.delay = nil
        MockOpenRouter.handler = { _, body in Self.answer(requests.add(body).number == 1 ? "" : "hello") }
        let pipeline = Self.checkedPipeline()
        pipeline.append(VoiceActivityTests.signal(Self.tone(2)))
        #expect(try await pipeline.finish() == "hello")
        #expect(requests.all.count == 2)
        // Both were billed.
        #expect(pipeline.requestUsages().count == 2)
    }

    @Test func aBlankAnswerIsAskedOfTheBackup() async throws {
        let requests = Requests()
        // The backup races the main route at the end: held back, so the main one's blank answer comes first.
        MockOpenRouter.delay = { String(decoding: $0, as: UTF8.self).contains("\"backup\"") ? 0.3 : 0 }
        defer { MockOpenRouter.delay = nil }
        MockOpenRouter.handler = { _, body in Self.answer(requests.add(body).model == "backup" ? "hello" : " ") }
        let pipeline = Self.checkedPipeline(backup: true)
        pipeline.append(VoiceActivityTests.signal(Self.tone(2)))
        #expect(try await pipeline.finish() == "hello")
        #expect(requests.all.filter { $0.model == "m" }.count == 1)
        #expect(pipeline.requestUsages().count == 1 && pipeline.backupRequestUsages().count == 1)
        #expect(pipeline.backupChunkCount() == 1 && pipeline.lastChunkUsedBackup == true)
    }

    @Test func aSecondBlankIsAccepted() async throws {
        let requests = Requests()
        MockOpenRouter.delay = nil
        MockOpenRouter.handler = { _, body in _ = requests.add(body); return Self.answer("") }
        let pipeline = Self.checkedPipeline()
        pipeline.append(VoiceActivityTests.signal(Self.tone(2)))
        #expect(try await pipeline.finish() == "")
        #expect(requests.all.count == 2)
    }

    @Test func aFailedSecondRequestLeavesTheFirstAnswer() async throws {
        let requests = Requests()
        MockOpenRouter.delay = nil
        MockOpenRouter.handler = { _, body in requests.add(body).number == 1 ? Self.answer("") : (500, Data("{}".utf8)) }
        let pipeline = Self.checkedPipeline()
        pipeline.append(VoiceActivityTests.signal(Self.tone(2)))
        #expect(try await pipeline.finish() == "")
        #expect(requests.all.count == 2)
    }

    @Test func aBlankAnswerToAShortSoundIsBelieved() async throws {
        let requests = Requests()
        MockOpenRouter.delay = nil
        MockOpenRouter.handler = { _, body in _ = requests.add(body); return Self.answer("") }
        let pipeline = Self.checkedPipeline()
        pipeline.append(VoiceActivityTests.signal(Self.tone(0.4)))
        #expect(try await pipeline.finish() == "")
        #expect(requests.all.count == 1)
    }

    @Test func theVocabularyReadBackIsAskedForWithoutIt() async throws {
        let requests = Requests()
        MockOpenRouter.delay = nil
        MockOpenRouter.handler = { _, body in Self.answer(requests.add(body).prompt ?? "We ship it on Monday morning.") }
        let pipeline = Self.checkedPipeline(model: "openai/whisper-1", vocabulary: ["Kwazara", "Zorblax", "Quillon", "Vextor"])
        pipeline.append(VoiceActivityTests.signal(Self.tone(2)))
        #expect(try await pipeline.finish() == "We ship it on Monday morning.")
        #expect(requests.all.map(\.prompt) == ["Kwazara, Zorblax, Quillon, Vextor", nil])
    }

    @Test func aVideosSignOffOnAKnockIsDropped() async throws {
        let requests = Requests()
        MockOpenRouter.delay = nil
        MockOpenRouter.handler = { _, body in _ = requests.add(body); return Self.answer("Thanks for watching!") }
        let knock = Self.checkedPipeline()
        knock.append(VoiceActivityTests.signal(Self.tone(0.12)))
        #expect(try await knock.finish() == "")
        #expect(requests.all.count == 1)
        let said = Self.checkedPipeline()
        said.append(VoiceActivityTests.signal(Self.tone(1.2)))
        #expect(try await said.finish() == "Thanks for watching!")
    }

    @Test func aBlankTailSentAheadIsOnlyAskedForAgainAtTheEnd() async throws {
        let requests = Requests()
        MockOpenRouter.delay = nil
        MockOpenRouter.handler = { _, body in Self.answer(requests.add(body).number <= 2 ? "" : "hello") }
        let pipeline = Self.checkedPipeline(speculate: true)
        func wait(for count: Int) async throws {
            for _ in 0..<200 where requests.all.count < count { try await Task.sleep(nanoseconds: 10_000_000) }
            try await Task.sleep(nanoseconds: 100_000_000)
        }
        pipeline.append(VoiceActivityTests.signal(Self.tone(2)))
        try await wait(for: 1)
        #expect(requests.all.count == 1)
        // The speaker goes on: what was asked ahead is dropped, and never asked for again.
        pipeline.append(VoiceActivityTests.signal(Self.tone(1)))
        try await wait(for: 2)
        #expect(requests.all.count == 2)
        #expect(try await pipeline.finish() == "hello")
        #expect(requests.all.count == 3)
        #expect(pipeline.tailWasSpeculative)
    }

    @Test func evenNoiseInTheMiddleIsNotSent() async throws {
        let requests = Requests()
        MockOpenRouter.delay = nil
        MockOpenRouter.handler = { _, body in Self.answer("\(requests.add(body).number)") }
        let noise: [String: Any] = ["kind": "noise", "seconds": 40.0, "amplitude": 284]
        let speech: [String: Any] = ["kind": "tone", "seconds": 5.0, "amplitude": 6000]
        let chunks = Chunker.Config(minSeconds: 5, maxSeconds: 10)
        let pipeline = Self.checkedPipeline(chunks: chunks)
        pipeline.append(VoiceActivityTests.signal([speech, noise, speech]))
        _ = try await pipeline.finish()
        #expect(requests.all.count == 2, "only the chunks with speech in them")
        #expect(pipeline.chunkTimes().count > 3)
        // All there is: the model decides.
        let only = Self.checkedPipeline(chunks: chunks)
        only.append(VoiceActivityTests.signal([["kind": "noise", "seconds": 4.0, "amplitude": 284]]))
        _ = try await only.finish()
        #expect(requests.all.count == 3)
    }
}
