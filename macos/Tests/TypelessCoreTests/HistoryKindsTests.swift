import Foundation
import Testing
@testable import TypelessCore

/// WO-99: History's filter chips and Ask conversations, the same on both platforms (HistoryKindsTests.cs).
@Suite struct HistoryKindsTests {
    struct KindCase: Decodable {
        let mode: String?
        let file: Bool
        let kind: String
    }

    struct ChipCase: Decodable {
        let kinds: [String]
        let chips: [String]
    }

    struct EffectiveCase: Decodable {
        let kinds: [String]
        let chosen: String?
        let effective: String?
    }

    struct Record: Decodable {
        let id: String
        let date: Double
        let thread: String?
    }

    struct ConversationCase: Decodable {
        let about: String
        let records: [Record]
        let of: String
        let turns: [String]
    }

    struct File: Decodable {
        let kinds: [KindCase]
        let chips: [ChipCase]
        let effective: [EffectiveCase]
        let conversations: [ConversationCase]
    }

    /// testdata/history-kind-cases.json, shared with the Windows tests.
    static func file() throws -> File {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/history-kind-cases.json"))
        return try JSONDecoder().decode(File.self, from: data)
    }

    private static func kinds(_ names: [String]) -> [HistoryKind] { names.compactMap(HistoryKind.init(rawValue:)) }

    @Test func eachRecordIsOneKind() throws {
        let cases = try Self.file().kinds
        #expect(!cases.isEmpty)
        for item in cases {
            #expect(HistoryKind.of(mode: item.mode, isFile: item.file).rawValue == item.kind, "\(item.mode ?? "nil") \(item.file)")
        }
    }

    @Test func theChipsAreTheKindsThereAre() throws {
        for item in try Self.file().chips {
            let counts = HistoryKinds.counts(Self.kinds(item.kinds))
            #expect(HistoryKinds.chips(counts).map(\.rawValue) == item.chips, "\(item.kinds)")
        }
    }

    @Test func aChipWhoseKindHasGoneFallsBackToAll() throws {
        for item in try Self.file().effective {
            let counts = HistoryKinds.counts(Self.kinds(item.kinds))
            let chosen = item.chosen.flatMap(HistoryKind.init(rawValue:))
            #expect(HistoryKinds.effective(chosen, counts)?.rawValue == item.effective, "\(item.kinds) \(item.chosen ?? "nil")")
        }
    }

    @Test func conversationsAreOldestFirst() throws {
        let cases = try Self.file().conversations
        #expect(!cases.isEmpty)
        for item in cases {
            let record = try #require(item.records.first { $0.id == item.of })
            let turns = AskThreads.conversation(of: record.id, thread: record.thread, in: item.records, id: \.id,
                                                thread: \.thread, date: { Date(timeIntervalSince1970: $0.date) })
            #expect(turns.map(\.id) == item.turns, "\(item.about)")
        }
    }

    /// 10,000 records, counted and searched for a conversation on every redraw of the page: both stay far under a frame.
    @Test func tenThousandRecordsStayFast() {
        let records: [Record] = (0..<10_000).map { i in
            Record(id: "r\(i)", date: Double(10_000 - i), thread: i % 50 == 1 ? "r9999" : nil)
        }
        let modes = (0..<10_000).map { i -> String? in i % 7 == 0 ? AskCommand.recordMode : i % 11 == 0 ? "translate" : nil }
        let started = Date()
        let counts = HistoryKinds.counts(modes.lazy.map { HistoryKind.of(mode: $0, isFile: false) })
        let turns = AskThreads.conversation(of: "r1", thread: "r9999", in: records, id: \.id, thread: \.thread,
                                            date: { Date(timeIntervalSince1970: $0.date) })
        let elapsed = Date().timeIntervalSince(started)
        #expect(counts.values.reduce(0, +) == 10_000)
        #expect(turns.first?.id == "r9999")
        #expect(turns.count == 201)
        #expect(elapsed < 0.25)
    }
}
