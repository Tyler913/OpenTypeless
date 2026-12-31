import Foundation
import Testing
@testable import TypelessCore

/// Home's layout (WO-218); the same cases on Windows.
@Suite struct HomeLayoutTests {
    struct ColumnsCase: Decodable {
        let width: Double
        let recent: Double
        let activity: Double
        let sideBySide: Bool
    }

    struct FiguresCase: Decodable {
        let columns: Int
        let gap: Double
    }

    struct HoldLineCase: Decodable {
        let lead: String
        let keys: [String]
        let tail: String
        let parts: [String]
    }

    struct StripCase: Decodable {
        let width: Double
        let modes: Int
        let need: Double
        let perRow: Int
        let cell: Double
    }

    struct SpendDay: Decodable {
        let day: String
        let speech: Double
        let cleanup: Double
    }

    struct SpendCase: Decodable {
        let today: String
        let days: [SpendDay]
        let today_cost: Double
        let month_cost: Double
        let all_cost: Double
    }

    struct File: Decodable {
        let columns: [ColumnsCase]
        let figures: FiguresCase
        let holdLine: [HoldLineCase]
        let strip: [StripCase]
        let spend: SpendCase
    }

    static func file() throws -> File {
        let url = URL(filePath: #filePath).deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().appending(path: "testdata/home-page-cases.json")
        return try JSONDecoder().decode(File.self, from: Data(contentsOf: url))
    }

    @Test func recentStandsBesideActivityWhereThereIsRoom() throws {
        for item in try Self.file().columns {
            let expected = HomeLayout.Columns(recent: item.recent, activity: item.activity, sideBySide: item.sideBySide)
            #expect(HomeLayout.columns(width: item.width) == expected, "\(item.width)")
        }
    }

    @Test func theFiguresStandTwoByTwo() throws {
        let figures = try Self.file().figures
        #expect(HomeLayout.figureColumns == figures.columns)
        #expect(HomeLayout.figureGap == figures.gap)
    }

    @Test func theHoldLineHasOneSpaceBesideTheKey() throws {
        for item in try Self.file().holdLine {
            let parts = HoldLine.parts(lead: item.lead, keys: item.keys, tail: item.tail)
            #expect([parts.lead, parts.key, parts.tail] == item.parts, "\(item.lead) \(item.keys)")
        }
    }

    @Test func theStripShowsEveryMode() throws {
        for item in try Self.file().strip {
            let strip = HomeLayout.strip(width: item.width, modes: item.modes, need: item.need)
            #expect(strip.perRow == item.perRow, "\(item.modes) in \(item.width)")
            #expect(abs(strip.cell - item.cell) < 0.01, "\(item.modes) in \(item.width): \(strip.cell)")
        }
    }

    @Test func eachPeriodCountsItsDays() throws {
        let spend = try Self.file().spend
        var ledger = UsageLedger()
        for item in spend.days {
            let day = try #require(CalendarDay(key: item.day))
            ledger.addCost(on: day, transcription: item.speech, cleanup: item.cleanup, unpriced: 0)
        }
        let today = try #require(CalendarDay(key: spend.today))
        let expected: [SpendPeriod: Double] = [.today: spend.today_cost, .month: spend.month_cost, .all: spend.all_cost]
        for period in SpendPeriod.allCases {
            let cost = period.totals(in: ledger, today: today).cost
            #expect(abs(cost - (expected[period] ?? -1)) < 0.0001, "\(period)")
        }
    }
}
