import Foundation
import Testing
@testable import TypelessCore

@Suite struct ActivitySummaryTests {
    private struct SummaryCase: Decodable {
        let name: String
        let start: String
        let dictations: [Int]
        let future: Int
        let weeks: Int
        let total: Int
        let days: Int
        let busiest: Int?
    }

    private struct CaseFile: Decodable {
        let cases: [SummaryCase]
    }

    /// testdata/activity-summary-cases.json, shared with the Windows tests so both apps say the same.
    @Test func sharedCases() throws {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/activity-summary-cases.json"))
        let cases = try JSONDecoder().decode(CaseFile.self, from: data).cases
        #expect(cases.count >= 6)
        for c in cases {
            let parts = c.start.split(separator: "-").compactMap { Int($0) }
            let start = CalendarDay(year: parts[0], month: parts[1], day: parts[2])
            let futureFrom = c.dictations.count - c.future
            let columns = stride(from: 0, to: c.dictations.count, by: 7).map { week in
                (week..<(week + 7)).map { index in
                    HeatmapCell(date: start.adding(days: index), words: c.dictations[index] * 10,
                                dictations: c.dictations[index], level: 0, isFuture: index >= futureFrom)
                }
            }
            let summary = ActivitySummary(columns)
            #expect(summary == ActivitySummary(weeks: c.weeks, dictations: c.total, days: c.days, busiestWeekday: c.busiest),
                    "\(c.name): got \(summary)")
        }
    }
}
