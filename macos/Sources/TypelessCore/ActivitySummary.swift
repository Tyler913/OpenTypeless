import Foundation

/// Home's activity grid in numbers, for the one sentence VoiceOver reads instead of a square per day: "Activity, last 22
/// weeks: 141 dictations on 63 days; most on Tuesday". Days to come aren't counted. The busiest weekday is the one with
/// the most dictations, and there is none when nothing was dictated or two weekdays tie for the most (saying "most on
/// Monday" of a tie would be wrong).
/// The Windows twin (windows/src/TypelessCore/ActivitySummary.cs) is the same code; both run
/// testdata/activity-summary-cases.json.
public struct ActivitySummary: Equatable, Sendable {
    /// Columns of the grid, one a week.
    public let weeks: Int
    public let dictations: Int
    /// Days with at least one dictation.
    public let days: Int
    /// 0 = Sunday … 6 = Saturday, as `CalendarDay.weekday`.
    public let busiestWeekday: Int?

    public init(weeks: Int, dictations: Int, days: Int, busiestWeekday: Int?) {
        self.weeks = weeks
        self.dictations = dictations
        self.days = days
        self.busiestWeekday = busiestWeekday
    }

    /// The summary of `columns`, as `UsageLedger.heatmap` returns them.
    public init(_ columns: [[HeatmapCell]]) {
        var perWeekday = [Int](repeating: 0, count: 7)
        var dictations = 0
        var days = 0
        for column in columns {
            for cell in column where !cell.isFuture && cell.dictations > 0 {
                dictations += cell.dictations
                days += 1
                perWeekday[cell.date.weekday] += cell.dictations
            }
        }
        let most = perWeekday.max() ?? 0
        let busiest = perWeekday.indices.filter { perWeekday[$0] == most }
        self.init(weeks: columns.count, dictations: dictations, days: days,
                  busiestWeekday: most > 0 && busiest.count == 1 ? busiest[0] : nil)
    }
}
