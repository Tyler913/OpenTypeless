import Foundation

/// Home's measures: the card with its figures and the weeks beside them, the log of the last dictations, and the strip of modes at the page's
/// foot. The same as Windows (`HomeLayout`), with shared cases in `testdata/home-page-cases.json`.
public enum HomeLayout {
    // The card

    /// The narrowest page whose first card, before there's a dictation, has the checklist beside where the key is tried; under it
    /// over it.
    public static let abreastFrom: Double = 720

    /// Whether the first card of a page `width` wide has its two parts beside each other.
    public static func isAbreast(width: Double) -> Bool { width >= abreastFrom }

    /// The figures' column, at the card's start at every width: the time saved, and under it the four others two and two. The
    /// weeks have the rest, so a wider page shows more of them and nothing else moves.
    public static let figuresWidth: Double = 272
    /// Between the figures and the weeks.
    public static let figuresGap: Double = 32
    /// Between two figures beside each other.
    public static let figureGap: Double = 16

    // The activity

    /// The weekday names' column, the gap after it included.
    public static let labelWidth: Double = 32
    /// The months' line over the squares, the gap under it included.
    public static let monthRow: Double = 18
    /// The least weeks shown, and the most.
    public static let weeks = 8
    public static let mostWeeks = 53
    /// The largest a day's square gets, with which the grid, its heading and its legend are as tall as the figures: a wider grid shows
    /// more weeks instead.
    public static let mostSquare: Double = 17
    /// Between two squares.
    public static let squareGap: Double = 4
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
