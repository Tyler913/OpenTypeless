import Foundation

/// Home as 4.0 draws it (WO-218): Recent beside Activity and its four figures, the grid of weeks in that card, and the strip of
/// modes at the page's foot. The same as Windows (`HomeLayout`), with shared cases in `testdata/home-page-cases.json`.
public enum HomeLayout {
    /// Between the page's cards, across and down.
    public static let gap: Double = 16
    /// Activity's card beside Recent, whatever the page's width: 16 weeks and a line of figures.
    public static let activityWidth: Double = 340
    /// The narrowest page with the two beside each other; under it Activity stands under Recent, as wide as the page.
    public static let sideBySideFrom: Double = 720
    /// How many dictations Recent lists.
    public static let recentRows = 6

    public struct Columns: Equatable, Sendable {
        public let recent: Double
        public let activity: Double
        public let sideBySide: Bool

        public init(recent: Double, activity: Double, sideBySide: Bool) {
            self.recent = recent
            self.activity = activity
            self.sideBySide = sideBySide
        }
    }

    /// Recent's and Activity's widths on a page `width` wide.
    public static func columns(width: Double) -> Columns {
        guard width >= sideBySideFrom else { return Columns(recent: width, activity: width, sideBySide: false) }
        return Columns(recent: width - gap - activityWidth, activity: activityWidth, sideBySide: true)
    }

    // The grid of weeks

    /// The weekday names' column, the gap after it included.
    public static let labelWidth: Double = 28
    /// The least weeks shown, what the card beside Recent has room for, and the most.
    public static let weeks = 16
    public static let mostWeeks = 53
    /// The largest a day's square gets: a wider card shows more weeks instead.
    public static let mostSquare: Double = 16
    /// Between two squares, as in `RowFit`.
    public static var squareGap: Double { RowFit.activityGap }

    /// How many weeks a grid `width` wide shows, and a day's square with which they fill it.
    public static func activity(width: Double) -> (weeks: Int, square: Double) {
        let room = max(0, width - labelWidth)
        let fits = Int(((room + squareGap) / (mostSquare + squareGap)).rounded(.up))
        let weeks = min(mostWeeks, max(Self.weeks, fits))
        let square = (room - squareGap * Double(weeks - 1)) / Double(weeks)
        return (weeks, max(4, min(mostSquare, square)))
    }

    // The strip of modes

    /// How many modes share the strip's width. With more the strip scrolls sideways, half of the next one in sight.
    public static let stripModes = 6

    public struct Strip: Equatable, Sendable {
        /// How many cells a line has, and how wide each is.
        public let perRow: Int
        public let cell: Double
        /// One line that scrolls sideways (more than `stripModes`).
        public let scrolls: Bool

        public init(perRow: Int, cell: Double, scrolls: Bool) {
            self.perRow = perRow
            self.cell = cell
            self.scrolls = scrolls
        }
    }

    /// The strip for `modes` modes in a card `width` wide, where the longest name needs a cell of `need`. Up to six share the
    /// width in one line, in two lines where one is too narrow, else two and two; more than six stand in one line that scrolls.
    public static func strip(width: Double, modes: Int, need: Double) -> Strip {
        guard modes > 0, width > 0 else { return Strip(perRow: max(1, modes), cell: max(0, width), scrolls: false) }
        if modes > stripModes {
            return Strip(perRow: modes, cell: max(need, width / (Double(stripModes) + 0.5)), scrolls: true)
        }
        for lines in 1...2 {
            let perRow = (modes + lines - 1) / lines
            if perRow <= 2 || need * Double(perRow) <= width {
                return Strip(perRow: perRow, cell: width / Double(perRow), scrolls: false)
            }
        }
        return Strip(perRow: 2, cell: width / 2, scrolls: false)
    }
}

/// The time Home's spend row and AI providers' Spending count (4.0): this month unless another is chosen.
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
