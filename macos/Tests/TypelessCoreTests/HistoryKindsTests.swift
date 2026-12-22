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

    struct PaneCase: Decodable {
        let width: Double
        let wide: Bool
        let list: Double
        let oneAtATime: Bool
        let compact: Bool
    }

    struct PaneCases: Decodable {
        let cases: [PaneCase]
    }

    struct File: Decodable {
        let kinds: [KindCase]
        let chips: [ChipCase]
        let effective: [EffectiveCase]
        let conversations: [ConversationCase]
        let panes: PaneCases
    }

    /// testdata/history-kind-cases.json, shared with the Windows tests.
    static func file() throws -> File {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/history-kind-cases.json"))
        return try JSONDecoder().decode(File.self, from: data)
    }

    private static func kinds(_ names: [String]) -> [HistoryKind] { names.compactMap(HistoryKind.init(rawValue:)) }

    /// WO-114: under 360 for the detail, the list narrows to 220; under that still, the two go one at a time.
    @Test func theListGivesWayWhereTheDetailWouldBeTooNarrow() throws {
        let cases = try Self.file().panes.cases
        #expect(!cases.isEmpty)
        for item in cases {
            let panes = HistoryPaneLayout.panes(width: item.width, wide: item.wide)
            #expect(panes.list == item.list, "\(item.width): list \(panes.list)")
            #expect(panes.oneAtATime == item.oneAtATime, "\(item.width): one at a time")
            #expect(panes.compact == item.compact, "\(item.width): compact")
        }
    }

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
    /// WO-109: History's list is worked out once per change. A live resize redraws the page on every frame; 60 redraws
    /// with nothing changed count no kinds and filter nothing, over 10,000 records. A new chip filters again without
    /// counting; a change to the records counts again; a search's new finds filter again.
    @Test func aResizeDoesNoCounting() {
        struct Item { let id: String; let kind: HistoryKind }
        var records: [Item] = (0..<10_000).map { i in
            Item(id: "r\(i)", kind: i % 7 == 0 ? .question : i % 11 == 0 ? .translation : .dictation)
        }
        let memo = HistoryListMemo<Item>(id: \.id, kind: \.kind)
        var shown = memo.update(records, revision: 1, matches: nil, matchesRevision: 0, chosen: nil)
        #expect(memo.countings == 1 && memo.filterings == 1)
        #expect(shown.records.count == 10_000)
        for _ in 0..<60 {
            shown = memo.update(records, revision: 1, matches: nil, matchesRevision: 0, chosen: nil)
        }
        #expect(memo.countings == 1 && memo.filterings == 1)
        #expect(shown.contains("r9999") && shown.position(of: "r42") == 42)

        // A chip: filtered again, not counted again; then 60 redraws of it.
        for _ in 0..<60 {
            shown = memo.update(records, revision: 1, matches: nil, matchesRevision: 0, chosen: .question)
        }
        #expect(memo.countings == 1 && memo.filterings == 2)
        #expect(shown.kind == .question && shown.records.count == shown.counts[.question])
        #expect(shown.record("r7")?.id == "r7" && !shown.contains("r1"))

        // A search's finds, under the chip.
        shown = memo.update(records, revision: 1, matches: ["r7", "r1"], matchesRevision: 1, chosen: .question)
        #expect(memo.countings == 1 && memo.filterings == 3)
        #expect(shown.records.map(\.id) == ["r7"])

        // A new record: counted and filtered again.
        records.insert(Item(id: "new", kind: .question), at: 0)
        shown = memo.update(records, revision: 2, matches: nil, matchesRevision: 2, chosen: .question)
        #expect(memo.countings == 2 && memo.filterings == 4)
        #expect(shown.records.first?.id == "new")

        // The chip's last record gone: All, as `HistoryKinds.effective`.
        let plain = records.filter { $0.kind != .question }
        shown = memo.update(plain, revision: 3, matches: nil, matchesRevision: 2, chosen: .question)
        #expect(shown.counts[.question] == nil && shown.kind == nil)
    }
}
