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

    struct ActivityCase: Decodable {
        let width: Double
        let weeks: Int
        let square: Double
    }

    struct StripCase: Decodable {
        let width: Double
        let modes: Int
        let need: Double
        let perRow: Int
        let cell: Double
        let scrolls: Bool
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
        let activity: [ActivityCase]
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

    @Test func theGridShowsSixteenWeeksOrMore() throws {
        for item in try Self.file().activity {
            let grid = HomeLayout.activity(width: item.width)
            #expect(grid.weeks == item.weeks, "\(item.width)")
            #expect(abs(grid.square - item.square) < 0.01, "\(item.width): \(grid.square)")
        }
    }

    @Test func theStripSharesItsWidthOrScrolls() throws {
        for item in try Self.file().strip {
            let strip = HomeLayout.strip(width: item.width, modes: item.modes, need: item.need)
            #expect(strip.perRow == item.perRow && strip.scrolls == item.scrolls, "\(item.modes) in \(item.width)")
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
