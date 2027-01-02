import Foundation
import Testing
@testable import TypelessCore

/// Home's layout (WO-218); the same cases on Windows.
@Suite struct HomeLayoutTests {
    struct AbreastCase: Decodable {
        let width: Double
        let abreast: Bool
    }

    struct SavedCase: Decodable {
        let width: Double
        let inset: Double
        let saved: Double
    }

    struct BarCase: Decodable {
        let words: Int
        let busiest: Int
        let height: Double
    }

    struct StepCase: Decodable {
        let width: Double
        let step: Double
    }

    struct GrowthCase: Decodable {
        let elapsed: Double
        let place: Int
        let grown: Double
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
        let saved: [SavedCase]
        let bars: [BarCase]
        let steps: [StepCase]
        let growth: [GrowthCase]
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

    @Test func theFiguresAndTheChartStandAbreastWhereThereIsRoom() throws {
        let file = try Self.file()
        for item in file.abreast {
            #expect(HomeLayout.isAbreast(width: item.width) == item.abreast, "\(item.width)")
        }
        for item in file.saved {
            #expect(abs(HomeLayout.savedColumn(width: item.width, inset: item.inset) - item.saved) < 0.01, "\(item.width)")
        }
    }

    @Test func aDaysBarIsItsWords() throws {
        let file = try Self.file()
        for item in file.bars {
            #expect(abs(HomeLayout.bar(words: item.words, busiest: item.busiest) - item.height) < 0.01, "\(item.words)")
        }
        for item in file.steps {
            #expect(abs(HomeLayout.barStep(width: item.width, days: 30) - item.step) < 0.01, "\(item.width)")
        }
    }

    @Test func theBarsGrowToTheirHeightAndStayThere() throws {
        for item in try Self.file().growth {
            #expect(abs(HomeLayout.grown(elapsed: item.elapsed, place: item.place) - item.grown) < 0.0001, "\(item.elapsed)")
        }
        #expect(HomeLayout.growthLength(places: 31) == 633)
        #expect(HomeLayout.grown(elapsed: HomeLayout.growthLength(places: 31), place: 30) == 1)
    }

    @Test func theGridShowsSixteenWeeksOrMore() throws {
        for item in try Self.file().activity {
            let grid = HomeLayout.activity(width: item.width)
            #expect(grid.weeks == item.weeks, "\(item.width)")
            #expect(abs(grid.square - item.square) < 0.01, "\(item.width): \(grid.square)")
            // No taller than the log it stands beside.
            let height = HomeLayout.gridHeight(square: grid.square) + HomeLayout.legendGap + HomeLayout.legendHeight
            #expect(height <= HomeLayout.logRoom, "\(item.width)")
        }
        let beside = HomeLayout.activity(width: HomeLayout.activityWidth)
        #expect(beside.weeks == HomeLayout.weeks && beside.square == HomeLayout.mostSquare)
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
