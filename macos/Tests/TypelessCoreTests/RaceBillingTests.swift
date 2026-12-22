import Foundation
import Testing
@testable import TypelessCore

/// WO-95: a long dictation's part race is billed and capped (see RaceBilling). Every request on its own a part sends
/// alongside its request with the parts around it is billed, used or not, and only a few are out at once.
@Suite struct RaceBillingTests {
    private struct Cases: Decodable {
        struct BilledCase: Decodable { let id: String; let second: String; let usedAlone: Bool; let expect: String }
        struct SlotCase: Decodable { let id: String; let limit: Int; let events: [String]; let expect: [Bool?] }
        struct EstimateCase: Decodable { let id: String; let messages: [String]; let inputTokens: Int }
        struct TallyCase: Decodable { let id: String; let parts: [[Bool]]; let extra: Int; let estimated: Int }
        struct RunCase: Decodable { let id: String; let parts: Int; let latency: Double; let limit: Int; let under: Double }
        let billed: [BilledCase]
        let slots: [SlotCase]
        let estimates: [EstimateCase]
        let tally: [TallyCase]
        let runs: [RunCase]
    }

    /// testdata/race-billing-cases.json, shared with the Windows tests so both apps agree.
    private static func cases() throws -> Cases {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        return try JSONDecoder().decode(Cases.self, from: Data(contentsOf: root.appendingPathComponent("testdata/race-billing-cases.json")))
    }

    private static func answer(_ text: String, input: Int = 10) -> HedgedPolishResult {
        HedgedPolishResult(result: .init(text: text, truncated: false, usage: RequestUsage(inputTokens: input, outputTokens: 5)),
                           model: "m", usedBackup: false, firstTokenSeconds: 0.1, totalSeconds: 0.2)
    }

    /// What a cancelled request on its own is billed at, in these tests: one token per character.
    private static func estimate(_ part: String) -> CancelledPolish {
        CancelledPolish(model: "m", provider: .openrouter,
                        usage: RequestUsage(inputTokens: part.utf16.count, outputTokens: 0, estimated: true))
    }

    /// A transcript the split makes `count` parts of, or more.
    private static func transcript(_ count: Int) -> String {
        var sentences: [String] = []
        while SegmentedPolish.parts(of: sentences.joined()).count < count {
            sentences.append("我们把第\(sentences.count + 1)个登录模块重写了一遍，然后测试也补上了。")
        }
        return sentences.joined()
    }

    @Test func sharedBilledCases() throws {
        for item in try Self.cases().billed {
            let second = try #require(RaceBilling.Second(rawValue: item.second), "\(item.id)")
            #expect(RaceBilling.billed(second, usedAlone: item.usedAlone).rawValue == item.expect, "\(item.id)")
        }
    }

    @Test func sharedSlotCases() throws {
        for item in try Self.cases().slots {
            let slots = RaceSlots(item.limit)
            for (index, event) in item.events.enumerated() {
                if event == "take" {
                    #expect(slots.take() == item.expect[index], "\(item.id): event \(index)")
                } else {
                    slots.release()
                }
            }
            #expect(slots.peak <= item.limit, "\(item.id)")
        }
    }

    @Test func sharedEstimateCases() throws {
        for item in try Self.cases().estimates {
            #expect(RaceBilling.estimatedInputTokens(item.messages) == item.inputTokens, "\(item.id)")
        }
    }

    @Test func sharedTallyCases() throws {
        for item in try Self.cases().tally {
            let parts = item.parts.map { flags in
                SegmentedPolishResult.Part(transcript: "part", answer: Self.answer("part"), fallback: nil, error: nil,
                                           raced: flags[0] ? Self.answer("alone") : nil,
                                           racedCancelled: flags[1] ? Self.estimate("part") : nil)
            }
            let tally = RaceBilling.tally(parts)
            #expect(tally.extra == item.extra && tally.estimated == item.estimated, "\(item.id): \(tally)")
        }
    }

    /// Ten parts against a provider that takes 1 s for every request: at most four requests on their own are out at
    /// once, and the dictation still lands in about one request's time, also when every first answer leans on the parts
    /// around it and the parts without a slot are asked again after it (two requests' time). The ledger is the answers
    /// billed plus the estimates. Counted in requests, not timed: on CI's Intel runner the whole test process stood still
    /// for about 30 s while these ran (every test started then, the trivial ones too, took over 32 s), so a wall-clock
    /// budget measured the runner. The Windows twin also times it (run.under).
    @Test(arguments: [false, true]) func tenPartsRaceAtMostFourAtOnce(leaning: Bool) async throws {
        let run = try #require(try Self.cases().runs.first)
        let transcript = Self.transcript(run.parts)
        #expect(SegmentedPolish.parts(of: transcript).count >= run.parts)
        let raced = RaceCount()
        let rounds = Rounds()
        let latency = UInt64(run.latency * 1_000_000_000)
        let result = try await SegmentedPolish.runParts(transcript: transcript, polish: { part, surrounding, partial in
            // Sent with nowhere to stream to: the request on its own a part races. On its own with somewhere to stream
            // to: the part asked again after its first answer.
            let racing = surrounding == nil && partial == nil
            let again = surrounding == nil && partial != nil
            if racing { raced.enter() }
            defer { if racing { raced.leave() } }
            rounds.start(again: again)
            try await Task.sleep(nanoseconds: latency)
            rounds.end(again: again)
            // Leaning on the part after it: the first answer copies its start.
            if leaning, let after = surrounding?.after {
                return Self.answer(part + "另外，" + String(after.prefix(12)) + "部署脚本也改好了", input: part.utf16.count)
            }
            return Self.answer(part, input: part.utf16.count)
        }, sendsSurrounding: true, estimateAlone: { Self.estimate($0) })
        #expect(raced.peak <= run.limit, "\(raced.peak) at once")
        #expect(raced.sent <= run.limit, "\(raced.sent) sent")
        // One request's time: no part is asked again. Leaning: the parts without a slot are, once, and nothing goes out after.
        if leaning {
            #expect(rounds.startedAfterAnAgain == 0, "\(rounds.startedAfterAnAgain) sent after a part asked again came back")
        } else {
            #expect(rounds.agains == 0, "\(rounds.agains) asked again")
        }
        #expect(result.fallbacks.isEmpty)
        if !leaning {
            // Every request on its own that went out is billed: its answer, or an estimate once cancelled.
            #expect(result.parts.filter { $0.raced != nil || $0.racedCancelled != nil }.count == raced.sent)
            #expect(result.billed.count == result.parts.count + raced.sent)
        }
        // The ledger: every answer as reported, plus every estimate.
        let answers = result.answers.reduce(0) { $0 + ($1.result.usage?.inputTokens ?? 0) }
        let estimates = result.parts.reduce(0) { $0 + ($1.racedCancelled?.usage.inputTokens ?? 0) }
        #expect(result.billed.reduce(0) { $0 + ($1.usage?.inputTokens ?? 0) } == answers + estimates)
        #expect(result.billed.count == result.answers.count + result.parts.filter { $0.racedCancelled != nil }.count)
    }

    /// A request on its own that came back while the first answer was still on its way is billed, once.
    @Test func unusedSecondAnswerIsBilledOnce() async throws {
        // The first answer comes back only once the part's request on its own has (and a moment after it), not after a
        // set time: on a busy runner the one on its own could go out late, and then never at all.
        let back = Returned()
        let result = try await SegmentedPolish.runParts(transcript: Self.transcript(3), polish: { part, surrounding, _ in
            if surrounding == nil {
                back.add(part)
                return Self.answer("alone: " + part)
            }
            // 30 s: only how long a starved runner may take to schedule the request on its own (3.18.0's first Intel run:
            // none of the three went out within 10 s while the whole suite ran beside it); it returns as soon as it's in.
            // WO-129: the wait it really took is in the test's output, so a run says how long that was.
            let started = ProcessInfo.processInfo.systemUptime
            let came = await back.wait(for: part, seconds: 30)
            let waited = ProcessInfo.processInfo.systemUptime - started
            print(String(format: "unusedSecondAnswerIsBilledOnce: waited %.2f s for the request on its own (%@)", waited,
                         came ? "came back" : "never came back"))
            #expect(came, "the request on its own never came back")
            try await Task.sleep(nanoseconds: 100_000_000)
            return Self.answer(part)
        }, sendsSurrounding: true, estimateAlone: { Self.estimate($0) })
        #expect(result.fallbacks.isEmpty)
        for part in result.parts {
            #expect(part.raced != nil)
            #expect(part.racedCancelled == nil)
            #expect(!part.text.hasPrefix("alone: "))
        }
        #expect(result.answers.count == 2 * result.parts.count)
        #expect(result.answers.filter { $0.result.text.hasPrefix("alone: ") }.count == result.parts.count)
        #expect(result.billed.count == 2 * result.parts.count)
        let tally = RaceBilling.tally(Array(result.parts.prefix(2)))
        #expect(tally.extra == 2 && tally.estimated == 0)
    }

    /// A first answer used before the request on its own went out: nothing more is sent, or billed.
    @Test func fastFirstAnswerSendsNothingMore() async throws {
        let sent = RaceCount()
        let result = try await SegmentedPolish.runParts(transcript: Self.transcript(3), polish: { part, surrounding, _ in
            if surrounding == nil { sent.enter() }
            return Self.answer(part)
        }, sendsSurrounding: true, estimateAlone: { Self.estimate($0) })
        try await Task.sleep(nanoseconds: 300_000_000)
        #expect(sent.sent == 0)
        #expect(result.billed.count == result.parts.count)
        let tally = RaceBilling.tally(result.parts)
        #expect(tally.extra == 0 && tally.estimated == 0)
    }
}

/// Counts the requests that are out at once, and how many went out.
private final class RaceCount: @unchecked Sendable {
    private let lock = NSLock()
    private var now = 0
    private var most = 0
    private var total = 0

    func enter() {
        lock.withLock {
            now += 1
            total += 1
            most = max(most, now)
        }
    }
    func leave() { lock.withLock { now -= 1 } }
    var peak: Int { lock.withLock { most } }
    var sent: Int { lock.withLock { total } }
}

/// When requests went out and came back, in requests rather than seconds (see `tenPartsRaceAtMostFourAtOnce`): how many
/// parts were asked again after their first answer, and how many requests went out after one of those came back.
private final class Rounds: @unchecked Sendable {
    private let lock = NSLock()
    private var againsBack = 0
    private var againsSent = 0
    private var late = 0

    func start(again: Bool) {
        lock.withLock {
            if self.againsBack > 0 { self.late += 1 }
            if again { self.againsSent += 1 }
        }
    }
    func end(again: Bool) { lock.withLock { if again { self.againsBack += 1 } } }
    var agains: Int { lock.withLock { self.againsSent } }
    var startedAfterAnAgain: Int { lock.withLock { self.late } }
}

/// The parts whose request on its own came back.
private final class Returned: @unchecked Sendable {
    private let lock = NSLock()
    private var parts: Set<String> = []

    func add(_ part: String) { _ = lock.withLock { self.parts.insert(part) } }
    func contains(_ part: String) -> Bool { lock.withLock { self.parts.contains(part) } }

    /// Whether `part`'s request on its own came back within `seconds`.
    func wait(for part: String, seconds: Double) async -> Bool {
        let deadline = ProcessInfo.processInfo.systemUptime + seconds
        while !contains(part) {
            if ProcessInfo.processInfo.systemUptime > deadline { return false }
            try? await Task.sleep(nanoseconds: 10_000_000)
        }
        return true
    }
}
