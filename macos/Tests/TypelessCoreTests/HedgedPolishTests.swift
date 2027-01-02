import Foundation
import Testing
@testable import TypelessCore

/// Fake chat server whose behaviour depends on the requested model: how long it waits before
/// answering, and whether it fails. Separate from MockOpenRouter so it can't race those tests.
final class MockChatServer: URLProtocol {
    struct Behaviour { var delay: Double = 0; var status = 200; var text = "ok" }
    nonisolated(unsafe) static var behaviours: [String: Behaviour] = [:]
    nonisolated(unsafe) static var requested: [String] = []
    static let lock = NSLock()

    private var cancelled = false

    override class func canInit(with request: URLRequest) -> Bool { true }
    override class func canonicalRequest(for request: URLRequest) -> URLRequest { request }
    override func stopLoading() { Self.lock.withLock { cancelled = true } }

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
        let model = (try? JSONSerialization.jsonObject(with: body) as? [String: Any])?["model"] as? String ?? ""
        let behaviour = Self.lock.withLock {
            Self.requested.append(model)
            return Self.behaviours[model] ?? Behaviour()
        }
        DispatchQueue.global().asyncAfter(deadline: .now() + behaviour.delay) { [self] in
            guard !Self.lock.withLock({ cancelled }) else { return }
            let data = behaviour.status == 200
                ? Data("data: {\"choices\":[{\"delta\":{\"content\":\"\(behaviour.text)\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n".utf8)
                : Data(#"{"error":{"message":"upstream down"}}"#.utf8)
            let response = HTTPURLResponse(url: request.url!, statusCode: behaviour.status, httpVersion: nil, headerFields: nil)!
            client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
            client?.urlProtocol(self, didLoad: data)
            client?.urlProtocolDidFinishLoading(self)
        }
    }

    static func reset(_ behaviours: [String: Behaviour]) {
        lock.withLock {
            self.behaviours = behaviours
            requested = []
        }
    }

    static func route(_ model: String) -> PolishRoute {
        let config = URLSessionConfiguration.ephemeral
        config.protocolClasses = [MockChatServer.self]
        let client = APIClient(endpoint: .openRouter(apiKey: "k"), session: URLSession(configuration: config))
        return PolishRoute(client: client, options: PolishOptions(model: model))
    }
}

@Suite(.serialized) struct HedgedPolishTests {
    /// The text around the cursor goes with the route, and its answer is checked against it.
    @Test func cleanUpIsCheckedAgainstTheRoutesContext() async throws {
        MockChatServer.reset(["primary": .init(text: "Could you send me the Q3 numbers when you get a chance? Sure, I will send them tomorrow.")])
        var route = MockChatServer.route("primary")
        route.options.context = "Hi Tyler,\n\nCould you send me the Q3 numbers when you get a chance?\n\nThanks,\nMarcus"
        let outcome = try await SegmentedPolish.run(transcript: "sure I will send them tomorrow", primary: route, backup: nil)
        #expect(outcome.parts.map(\.fallback) == [.copied])
        #expect(outcome.text == "sure I will send them tomorrow")
    }

    /// History says the text around the cursor went out only when a request carried it: told as each request goes out,
    /// never for a route without it, and never for the backup that was never started.
    @Test func contextSentIsToldOnlyForRequestsThatCarryIt() async throws {
        MockChatServer.reset(["primary": .init(text: "Hi Siobhan."), "backup": .init(text: "Hi Siobhan.")])
        let told = Recorded<String>()
        var primary = MockChatServer.route("primary"), backup = MockChatServer.route("backup")
        primary.options.onContextSent = { told.add("primary") }
        backup.options.onContextSent = { told.add("backup") }
        _ = try await HedgedPolish.run(transcript: "hi shivon", primary: primary, backup: backup, hedgeDelay: 5)
        #expect(told.all.isEmpty)
        // Blank: nothing to send.
        primary.options.context = " \n "
        backup.options.context = "Siobhan Kelly"
        _ = try await HedgedPolish.run(transcript: "hi shivon", primary: primary, backup: backup, hedgeDelay: 5)
        #expect(told.all.isEmpty)
        primary.options.context = "Siobhan Kelly"
        _ = try await HedgedPolish.run(transcript: "hi shivon", primary: primary, backup: backup, hedgeDelay: 5)
        #expect(told.all == ["primary"])
    }

    @Test func fastPrimaryNeverStartsBackup() async throws {
        MockChatServer.reset(["primary": .init(text: "A"), "backup": .init(text: "B")])
        // The primary answers at once; the hedge delay leaves room for a busy test machine (CI's Intel runners).
        let outcome = try await HedgedPolish.run(transcript: "x", primary: MockChatServer.route("primary"),
                                                 backup: MockChatServer.route("backup"), hedgeDelay: 5)
        #expect(outcome.result.text == "A")
        #expect(!outcome.usedBackup)
        #expect(MockChatServer.lock.withLock { MockChatServer.requested } == ["primary"])
        #expect(outcome.cancelled.isEmpty)
    }

    @Test func slowPrimaryIsOvertakenByBackup() async throws {
        // The primary's delay leaves the backup room on a busy runner (CI's Intel machines): it still answers well before.
        MockChatServer.reset(["primary": .init(delay: 4, text: "A"), "backup": .init(text: "B")])
        let outcome = try await HedgedPolish.run(transcript: "x", primary: MockChatServer.route("primary"),
                                                 backup: MockChatServer.route("backup"), hedgeDelay: 0.2)
        #expect(outcome.result.text == "B")
        #expect(outcome.usedBackup && outcome.model == "backup")
        #expect(outcome.totalSeconds < 3)
        // The primary's request was sent, then cancelled: what it read is estimated and billed with the answer.
        #expect(outcome.cancelled.map(\.model) == ["primary"])
        #expect(outcome.cancelled.first?.usage.estimated == true)
        #expect((outcome.cancelled.first?.usage.inputTokens ?? 0) > 1000)
    }

    @Test func partialTextComesOnlyFromTheStreamThatWon() async throws {
        MockChatServer.reset(["primary": .init(delay: 2, text: "A"), "backup": .init(text: "B")])
        let partials = PartialLog()
        let outcome = try await HedgedPolish.run(transcript: "x", primary: MockChatServer.route("primary"),
                                                 backup: MockChatServer.route("backup"), hedgeDelay: 0.2,
                                                 onPartial: { partials.add($0) })
        #expect(outcome.result.text == "B")
        #expect(partials.all == ["B"])
    }

    @Test func primaryFailureStartsBackupWithoutWaiting() async throws {
        MockChatServer.reset(["primary": .init(status: 503), "backup": .init(text: "B")])
        let outcome = try await HedgedPolish.run(transcript: "x", primary: MockChatServer.route("primary"),
                                                 backup: MockChatServer.route("backup"), hedgeDelay: 5)
        #expect(outcome.result.text == "B")
        #expect(outcome.totalSeconds < 2)
        // A request that failed isn't billed.
        #expect(outcome.cancelled.isEmpty)
    }

    @Test func slowBackupDoesNotBeatPrimaryThatAnswersFirst() async throws {
        // The primary's delay leaves the backup's 0.1 s start room on a busy runner; the backup answers well after it.
        MockChatServer.reset(["primary": .init(delay: 1.5, text: "A"), "backup": .init(delay: 4, text: "B")])
        let outcome = try await HedgedPolish.run(transcript: "x", primary: MockChatServer.route("primary"),
                                                 backup: MockChatServer.route("backup"), hedgeDelay: 0.1)
        #expect(outcome.result.text == "A")
        #expect(MockChatServer.lock.withLock { MockChatServer.requested }.sorted() == ["backup", "primary"])
    }

    @Test func bothFailingThrowsThePrimaryError() async {
        MockChatServer.reset(["primary": .init(status: 401), "backup": .init(status: 503)])
        await #expect(throws: APIError.self) {
            try await HedgedPolish.run(transcript: "x", primary: MockChatServer.route("primary"),
                                       backup: MockChatServer.route("backup"), hedgeDelay: 0.1)
        }
    }

    @Test func worksWithoutBackup() async throws {
        MockChatServer.reset(["primary": .init(delay: 0.3, text: "A")])
        let outcome = try await HedgedPolish.run(transcript: "x", primary: MockChatServer.route("primary"),
                                                 backup: nil, hedgeDelay: 0.05)
        #expect(outcome.result.text == "A")
    }

    /// WO-165: with no hedge delay there's no race: a slow primary is waited for, and only its failure starts the backup.
    @Test func withoutAHedgeDelayOnlyAFailureStartsTheBackup() async throws {
        MockChatServer.reset(["primary": .init(delay: 1.5, text: "A"), "backup": .init(text: "B")])
        let waited = try await HedgedPolish.run(transcript: "x", primary: MockChatServer.route("primary"),
                                                backup: MockChatServer.route("backup"), hedgeDelay: nil)
        #expect(waited.result.text == "A")
        #expect(MockChatServer.lock.withLock { MockChatServer.requested } == ["primary"])
        #expect(waited.cancelled.isEmpty)
        MockChatServer.reset(["primary": .init(status: 503), "backup": .init(text: "B")])
        let meter = RequestMeter()
        let answered = try await HedgedPolish.run(transcript: "x", primary: MockChatServer.route("primary"),
                                                  backup: MockChatServer.route("backup"), hedgeDelay: nil, meter: meter)
        #expect(answered.result.text == "B")
        #expect(answered.usedBackup)
        #expect(answered.cancelled.isEmpty)
        #expect(meter.billed.map(\.model) == ["backup"])
        // A missed first-token deadline is billed at the estimate, once; in a race it isn't, as before.
        MockChatServer.reset(["primary": .init(delay: 60), "backup": .init(text: "B")])
        let missed = try await HedgedPolish.run(transcript: "x", primary: MockChatServer.route("primary"),
                                                backup: MockChatServer.route("backup"), hedgeDelay: nil, firstTokenTimeout: 0.5)
        #expect(missed.result.text == "B")
        #expect(missed.cancelled.map(\.model) == ["primary"])
    }

    /// WO-167: a stopped call's requests are noted at the estimate a cancelled race uses, one for each that was out.
    @Test func aStoppedCallIsMetered() async throws {
        MockChatServer.reset(["primary": .init(delay: 60), "backup": .init(delay: 60)])
        let meter = RequestMeter()
        let primary = MockChatServer.route("primary"), backup = MockChatServer.route("backup")
        let running = Task {
            try await HedgedPolish.run(transcript: "x", primary: primary, backup: backup, hedgeDelay: 0.1, meter: meter)
        }
        let start = ProcessInfo.processInfo.systemUptime
        while MockChatServer.lock.withLock({ MockChatServer.requested.count }) < 2, ProcessInfo.processInfo.systemUptime - start < 10 {
            try await Task.sleep(nanoseconds: 5_000_000)
        }
        running.cancel()
        _ = await running.result
        #expect(meter.billed.map(\.model) == ["primary", "backup"])
        #expect(meter.billed.allSatisfy { $0.usage?.estimated == true && ($0.usage?.inputTokens ?? 0) > 1000 })
    }
}

@Suite struct PolishMetricsTests {
    @Test func translatedEnglishLowersRetention() {
        let input = "有没有办法设置一个 shortcut，然后切换 dark mode"
        #expect(PolishMetrics.latinRetention(input: input, output: "有没有办法设置一个 shortcut，切换 dark mode？") == 1)
        #expect(PolishMetrics.latinRetention(input: input, output: "有没有办法设置一个快捷键，切换深色模式？") == 0)
        // Recognition fixes that join words still count as kept.
        #expect(PolishMetrics.latinRetention(input: "我用 swift UI 写的界面", output: "我用 SwiftUI 写的界面。") == 1)
        #expect(PolishMetrics.latinRetention(input: "Send it to Sarah", output: "Send it to Sarah.") == nil)
    }

    @Test func similarityIgnoresPunctuationAndSpacing() {
        #expect(PolishMetrics.similarity("用 SwiftUI 写", "用SwiftUI写。") == 1)
        #expect(PolishMetrics.similarity("abcd", "abcf") == 0.75)
    }

    private struct LinedUp: Decodable {
        struct Case: Decodable {
            let from, to: String
            let distance: Int
            let edits: [[Int]]
        }
        let cases: [Case]
    }

    /// testdata/edit-table-cases.json, shared with the Windows tests, so both apps' guards judge by the same changes.
    @Test func sharedEditTableCases() throws {
        let root = URL(fileURLWithPath: #filePath).deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/edit-table-cases.json"))
        for item in try JSONDecoder().decode(LinedUp.self, from: data).cases {
            #expect(PolishMetrics.distance(Array(item.from), Array(item.to)) == item.distance, "\(item.from) → \(item.to)")
            let edits = PolishMetrics.edits(PolishMetrics.scalars(item.from), PolishMetrics.scalars(item.to))
            #expect(edits == item.edits.map { PolishMetrics.Edit(output: $0[0]..<$0[1], replaced: $0[2]) }, "\(item.from) → \(item.to)")
        }
    }

    /// 64 cells at a time gives what filling the table in cell by cell does, for texts of any length and letters.
    @Test func editTableIsTheTableFilledInCellByCell() {
        var state: UInt64 = 7
        func dice(_ sides: Int) -> Int {
            state = state &* 6_364_136_223_846_793_005 &+ 1_442_695_040_888_963_407
            return Int((state >> 33) % UInt64(sides))
        }
        let letters = Array("abcde预算会议é👨‍👩‍👧")
        for _ in 0..<400 {
            let kinds = 2 + dice(letters.count - 1)
            let x = (0..<dice(150)).map { _ in letters[dice(kinds)] }, y = (0..<dice(150)).map { _ in letters[dice(kinds)] }
            var rows = [Array(0...y.count)]
            for i in 0..<x.count {
                var row = [i + 1]
                for j in 0..<y.count { row.append(min(rows[i][j] + (x[i] == y[j] ? 0 : 1), rows[i][j + 1] + 1, row[j] + 1)) }
                rows.append(row)
            }
            let table = EditTable(x[...], y[...], traced: true)
            #expect(table.distance == rows[x.count][y.count])
            for i in stride(from: 1, through: x.count, by: 1) {
                for j in stride(from: 1, through: y.count, by: 1) where x[i - 1] != y[j - 1] {
                    let cell = rows[i][j]
                    let expected: EditTable.Move = rows[i - 1][j - 1] + 1 == cell ? .replaced : rows[i - 1][j] + 1 == cell ? .leftOut : .added
                    if table.change(i, j) != expected { Issue.record("\(String(x)) → \(String(y)) at \(i), \(j)"); return }
                }
            }
        }
    }
}

private final class PartialLog: @unchecked Sendable {
    private let lock = NSLock()
    private var texts: [String] = []
    func add(_ text: String) { lock.withLock { texts.append(text) } }
    var all: [String] { lock.withLock { texts } }
}
