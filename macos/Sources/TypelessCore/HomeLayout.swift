import Foundation

/// Home as 4.0 draws it (WO-218): Recent beside Activity, its four figures in a 2 × 2 grid (4.5), and the strip of modes at
/// the page's foot. The same as Windows (`HomeLayout`), with shared cases in `testdata/home-page-cases.json`.
public enum HomeLayout {
    /// Between the page's cards, across and down.
    public static let gap: Double = 16
    /// Activity's card beside Recent, whatever the page's width: two figures across.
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

    // The figures

    /// Words, speed, dictations and spend as a 2 × 2 grid, a label over each value, at their own height from the card's top
    /// (4.5: no grid of weeks; the 30-day bars say the trend).
    public static let figureColumns = 2
    /// Between two figures, across and down.
    public static let figureGap: Double = 16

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

    /// The least cell of the strip, whatever its names: without an icon a short name made seven narrow columns (4.3).
    public static let stripLeastCell: Double = 168

    /// The strip for `modes` modes in a card `width` wide, where the longest name needs a cell of `need`: all in one line where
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

/// "Hold Fn and speak" (Home, the menu-bar panel): the sentence round the shortcut's keys, one plain space either side of
/// them, none where both sides are CJK ("按住右 Alt 说话"); the key's weight alone marks it (4.5: a gap of `Space.s` beside
/// it read as a double space). The same as Windows (`HoldLine`).
public enum HoldLine {
    public static func parts(lead: String, keys: [String], tail: String) -> (lead: String, key: String, tail: String) {
        let key = keys.joined(separator: " ")
        return (lead + gap(lead.last, key.first), key, gap(key.last, tail.first) + tail)
    }

    private static func gap(_ before: Character?, _ after: Character?) -> String {
        guard let before, let after, !before.isWhitespace, !after.isWhitespace else { return "" }
        func cjk(_ c: Character) -> Bool { c.unicodeScalars.first.map { RowFit.isIdeographic($0.value) } ?? false }
        return cjk(before) && cjk(after) ? "" : " "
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
