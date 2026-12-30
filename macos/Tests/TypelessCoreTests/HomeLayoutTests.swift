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

    struct TrendCase: Decodable {
        let days: Int
    }

    struct HoldLineCase: Decodable {
        let lead: String
        let keys: [String]
        let tail: String
        let parts: [String]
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
        let trend: TrendCase
        let holdLine: [HoldLineCase]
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

    @Test func theBarsAndTheTimeSavedCountTheSameDays() throws {
        #expect(HomeLayout.trendDays == (try Self.file().trend.days))
    }

    @Test func theHoldLineHasOneSpaceBesideTheKey() throws {
        for item in try Self.file().holdLine {
            let parts = HoldLine.parts(lead: item.lead, keys: item.keys, tail: item.tail)
            #expect([parts.lead, parts.key, parts.tail] == item.parts, "\(item.lead) \(item.keys)")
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
