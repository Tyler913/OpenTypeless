import Foundation
import Testing
@testable import TypelessCore

/// How dictations went lately, for the copied diagnostics; the same on both platforms (ReliabilityTests.cs).
@Suite struct ReliabilityTests {
    struct Item: Decodable {
        let ago: Double
        let kind: String?
        let status: String
        let hasText: Bool?
        let cause: String?
        let errorKind: String?
        let delivery: String?
        let wait: Double?
        let rerun: String?
        let count: Int?
    }

    struct Case: Decodable {
        let name: String
        let waits: [Double]?
        let entries: [Item]
        let expected: [String]
    }

    struct Cases: Decodable { let cases: [Case] }

    private static let now: Int64 = 1_796_488_927_123

    @Test func sharedCases() throws {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/reliability-cases.json"))
        let cases = try JSONDecoder().decode(Cases.self, from: data).cases
        #expect(cases.count >= 7)
        for item in cases {
            var entries = (item.waits ?? []).map {
                Reliability.Entry(epochMilliseconds: Self.now - 1000, kind: .dictation, status: "done", hasText: true, delivery: "pasted", wait: $0)
            }
            for entry in item.entries {
                let kind = try #require(HistoryKind(rawValue: entry.kind ?? "dictation"))
                entries += Array(repeating: Reliability.Entry(
                    epochMilliseconds: Self.now - Int64(entry.ago * 1000), kind: kind, status: entry.status, hasText: entry.hasText ?? true,
                    cause: entry.cause, errorKind: entry.errorKind, delivery: entry.delivery, wait: entry.wait, rerun: entry.rerun),
                    count: entry.count ?? 1)
            }
            let lines = Reliability.figures(entries, nowMilliseconds: Self.now).map(Reliability.line)
            #expect(lines == item.expected, "\(item.name)")
        }
    }

    /// Worked out on the main thread when the report is copied.
    @Test func tenThousandAreCheap() {
        let entries = (0..<10_000).map { i -> Reliability.Entry in
            let failed = i % 50 == 0, wait = Double(i * 7919 % 10_000) / 1000
            return Reliability.Entry(epochMilliseconds: Self.now - Int64(i) * 250_000, kind: .dictation, status: failed ? "failed" : "done",
                                     hasText: true, errorKind: failed ? "error" : nil, delivery: "pasted", wait: wait)
        }
        let started = ProcessInfo.processInfo.systemUptime
        let figures = Reliability.figures(entries, nowMilliseconds: Self.now)
        #expect(ProcessInfo.processInfo.systemUptime - started < 2)
        #expect(figures.last?.finished == 9800)
    }
}
