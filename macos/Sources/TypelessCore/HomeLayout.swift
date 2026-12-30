import Foundation

/// Home as 4.0 draws it (WO-218): Recent beside Activity, its four figures as plain rows (4.6), and the list of modes at
/// the page's foot. The same as Windows (`HomeLayout`), with shared cases in `testdata/home-page-cases.json`.
public enum HomeLayout {
    /// Between the page's sections, across and down (4.6.1: 24, sections without panels).
    public static let gap: Double = 24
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

    // The stage

    /// The days the stage's bars draw, and the time saved over them counts (4.6: "Saved 9 h 7 min in the last 30 days").
    public static let trendDays = 30
}

/// "Hold Fn and speak" (Home, the menu-bar panel): the sentence round the shortcut's keys, one plain space either side of
/// them, CJK beside CJK too ("按住 右 Alt 说话": 4.5 dropped that one and the key ran into the word); the key's weight alone
/// marks it (4.5: a gap of `Space.s` beside it read as a double space). The same as Windows (`HoldLine`).
public enum HoldLine {
    public static func parts(lead: String, keys: [String], tail: String) -> (lead: String, key: String, tail: String) {
        let key = keys.joined(separator: " ")
        return (lead + gap(lead.last, key.first), key, gap(key.last, tail.first) + tail)
    }

    private static func gap(_ before: Character?, _ after: Character?) -> String {
        guard let before, let after, !before.isWhitespace, !after.isWhitespace else { return "" }
        return " "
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
