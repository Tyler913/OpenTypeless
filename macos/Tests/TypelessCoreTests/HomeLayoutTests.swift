import Foundation
import Testing
@testable import TypelessCore

/// Home's layout (WO-218); the same cases on Windows.
@Suite struct HomeLayoutTests {
    struct AbreastCase: Decodable {
        let width: Double
        let abreast: Bool
    }

    struct LogCase: Decodable {
        let daysAgo: [Int]
        let lines: [String]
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
        let abreast: [AbreastCase]
        let activity: [ActivityCase]
        let log: [LogCase]
        let strip: [StripCase]
        let spend: SpendCase
    }

    static func file() throws -> File {
        let url = URL(filePath: #filePath).deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().appending(path: "testdata/home-page-cases.json")
        return try JSONDecoder().decode(File.self, from: Data(contentsOf: url))
    }

    @Test func theFirstCardHasTwoColumnsWhereThereIsRoom() throws {
        for item in try Self.file().abreast {
            #expect(HomeLayout.isAbreast(width: item.width) == item.abreast, "\(item.width)")
        }
    }

    @Test func aWiderGridShowsMoreWeeks() throws {
        for item in try Self.file().activity {
            let grid = HomeLayout.activity(width: item.width)
            #expect(grid.weeks == item.weeks, "\(item.width)")
            #expect(abs(grid.square - item.square) < 0.01, "\(item.width): \(grid.square)")
        }
    }

    @Test func theLogNamesEachDayOnce() throws {
        for item in try Self.file().log {
            let lines = HomeLayout.log(daysAgo: item.daysAgo).map { ($0.isDay ? "day " : "") + "\($0.index)" }
            #expect(lines == item.lines, "\(item.daysAgo)")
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
