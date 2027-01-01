import Foundation

/// Home's measures: the band with its chart and figures, the log of the last dictations, and the strip of modes at the page's
/// foot. The same as Windows (`HomeLayout`), with shared cases in `testdata/home-page-cases.json`.
public enum HomeLayout {
    // The band

    /// The narrowest page whose band has its four figures in a row: the chart over them takes the columns of the last three,
    /// so everything in the band stands on the same four lines. Under it the figures stand two and two.
    public static let abreastFrom: Double = 720
    /// The narrowest page whose band has the chart beside the time saved, which then keeps `savedWidth`; under it the chart
    /// stands under the time saved.
    public static let chartBesideFrom: Double = 560
    /// The time saved's column where the figures stand two and two: "8 Std. 58 Min." fits.
    public static let savedWidth: Double = 168
    /// Between two of the band's columns.
    public static let figureGap: Double = 16

    /// Whether the band of a page `width` wide has its four figures in a row.
    public static func isAbreast(width: Double) -> Bool { width >= abreastFrom }

    /// How wide the time saved is, in the band of a page `width` wide whose padding is `inset`: the first of the four columns,
    /// or its own width, with the chart beside it; 0 where the chart stands under it.
    public static func savedColumn(width: Double, inset: Double) -> Double {
        if isAbreast(width: width) { return max(0, width - 2 * inset - 3 * figureGap) / 4 }
        return width >= chartBesideFrom ? savedWidth : 0
    }

    // The chart

    /// The chart's height.
    public static let chartHeight: Double = 100
    /// The busiest day's bar.
    public static let mostBar: Double = 88
    /// A day's bar is this wide, and a day without words a dot of it.
    public static let barWidth: Double = 7
    /// The caret the bars run up to, and the room before it.
    public static let caretWidth: Double = 2
    public static let caretHeight: Double = 52
    public static let caretGap: Double = 14

    /// A day's bar, for `words` of the `busiest` day's: never shorter than it's wide, so the quietest day is a dot.
    public static func bar(words: Int, busiest: Int) -> Double {
        guard words > 0, busiest > 0 else { return barWidth }
        return max(barWidth, mostBar * min(1, Double(words) / Double(busiest)))
    }

    /// From one day's bar to the next, for `days` of them that run up to the caret in `width`.
    public static func barStep(width: Double, days: Int) -> Double {
        guard days > 1 else { return 0 }
        return max(0, width - caretWidth - caretGap - barWidth) / Double(days - 1)
    }

    /// How long a bar takes to grow, and how much later than the one before it each starts, in milliseconds.
    public static let growthTime: Double = 333
    public static let growthStep: Double = 10

    /// How much of its way from a dot to its height the bar at `place` has gone, `elapsed` milliseconds after the first one
    /// started: fast at first, never past its height. It's all of it from `growthLength` on, however late anyone asks, so no bar
    /// can stay a dot.
    public static func grown(elapsed: Double, place: Int) -> Double {
        1 - pow(1 - min(1, max(0, (elapsed - Double(place) * growthStep) / growthTime)), 4)
    }

    /// When the last of `places` has grown.
    public static func growthLength(places: Int) -> Double { Double(max(0, places - 1)) * growthStep + growthTime }

    // The activity

    /// The weekday names' column, the gap after it included.
    public static let labelWidth: Double = 32
    /// The months' line over the squares, the gap under it included.
    public static let monthRow: Double = 18
    /// The least weeks shown, and the most.
    public static let weeks = 16
    public static let mostWeeks = 53
    /// The largest a day's square gets: a wider grid shows more weeks instead.
    public static let mostSquare: Double = 13
    /// Between two squares.
    public static let squareGap: Double = 3
    /// The grid's width beside the log: the least weeks at the largest square. Under `activityBesideFrom` of page it stands
    /// under the log, as wide as the page.
    public static let activityWidth: Double = labelWidth + Double(weeks) * mostSquare + Double(weeks - 1) * squareGap
    /// Between the log and the grid beside it.
    public static let activityGap: Double = 32
    public static let activityBesideFrom: Double = 800
    /// What the shades mean, under the grid: a line of text, and the gap over it.
    public static let legendHeight: Double = 16
    public static let legendGap: Double = 12

    /// How many weeks a grid `width` wide shows, and a day's square with which they fill it.
    public static func activity(width: Double) -> (weeks: Int, square: Double) {
        let room = max(0, width - labelWidth)
        let fits = Int(((room + squareGap) / (mostSquare + squareGap)).rounded(.up))
        let weeks = min(mostWeeks, max(Self.weeks, fits))
        let square = (room - squareGap * Double(weeks - 1)) / Double(weeks)
        return (weeks, max(4, min(mostSquare, square)))
    }

    /// The grid's height with such a `square`, the months' line included.
    public static func gridHeight(square: Double) -> Double { monthRow + 7 * square + 6 * squareGap }

    // The log

    /// A dictation's line, and the line that names another day than today over its first.
    public static let entryHeight: Double = 36
    public static let dayHeight: Double = 28
    /// The most dictations listed, and the room they and their days have: about five lines, whatever the days.
    public static let mostEntries = 5
    public static let logRoom: Double = 192

    /// A line of the log: a dictation, by its place in the list, or the day that it opens.
    public struct LogLine: Equatable, Hashable, Sendable {
        public let index: Int
        public let isDay: Bool

        public init(index: Int, isDay: Bool) {
            self.index = index
            self.isDay = isDay
        }
    }

    /// The log's lines for dictations made `daysAgo`, the newest first: each in turn, and before the first of a day that
    /// isn't today that day, as many as `logRoom` has room for.
    public static func log(daysAgo: [Int]) -> [LogLine] {
        var lines: [LogLine] = []
        var day = 0
        var height = 0.0
        for (index, ago) in daysAgo.prefix(mostEntries).enumerated() {
            let opens = ago > 0 && ago != day
            height += entryHeight + (opens ? dayHeight : 0)
            if height > logRoom { break }
            if opens { lines.append(LogLine(index: index, isDay: true)) }
            lines.append(LogLine(index: index, isDay: false))
            day = max(0, ago)
        }
        return lines
    }

    // The strip of modes

    public struct Strip: Equatable, Sendable {
        /// How many cells a line has, and how wide each is.
        public let perRow: Int
        public let cell: Double

        public init(perRow: Int, cell: Double) {
            self.perRow = perRow
            self.cell = cell
        }
    }

    /// The strip for `modes` modes on a page `width` wide, where the longest name needs a cell of `need`: all in one line where
    /// they fit, else the fewest lines of nearly the same length (seven in four and three), so none is out of sight.
    public static func strip(width: Double, modes: Int, need: Double) -> Strip {
        guard modes > 1, width > 0 else { return Strip(perRow: 1, cell: max(0, width)) }
        let fits = need > 0 ? Int(min(Double(modes), (width / need).rounded(.down))) : modes
        let most = max(2, fits)
        let lines = (modes + most - 1) / most
        let perRow = (modes + lines - 1) / lines
        return Strip(perRow: perRow, cell: width / Double(perRow))
    }
}

/// The time Home's spend and AI providers' Spending count (4.0): this month unless another is chosen.
public enum SpendPeriod: String, CaseIterable, Sendable {
    case today, month, all

    public var title: String {
        switch self {
        case .today: return L("今天", "Today")
        case .month: return L("本月", "This month")
        case .all: return L("累计", "All time")
        }
    }

    /// What was used in it, `today` being its last day.
    public func totals(in ledger: UsageLedger, today: CalendarDay) -> UsageTotals {
        switch self {
        case .today: return ledger.today(today)
        case .month: return ledger.month(today)
        case .all: return ledger.totals()
        }
    }
}
