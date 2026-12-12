import Foundation

/// What a row of the menu-bar panel's Recent list shows beside its dictation, so the stamp stays short and the row's
/// text gets the room: the time today, "Yesterday", the weekday two to six days back, otherwise the day and month (with
/// the year only when it isn't this year's). Mail, Messages and Outlook date their lists the same way. The app formats
/// the stamp in its own language; the rule (which kind) is here, and `testdata/recent-stamp-cases.json` holds the cases
/// both platforms check.
public struct RecentStamp: Equatable, Sendable {
    public enum Kind: String, Equatable, Sendable {
        /// Today: the time ("9:04 PM").
        case time
        /// The day before today: "Yesterday".
        case yesterday
        /// Two to six days back: the weekday, abbreviated ("Wed").
        case weekday
        /// Earlier this year (or a day to come, after a clock was set back): the day and month ("Dec 4").
        case monthDay
        /// Another year: the day, month and year ("Dec 25, 2026").
        case monthDayYear
    }

    /// Which stamp the row shows.
    public let kind: Kind
    /// The date it formats: the dictation's.
    public let date: Date

    /// The stamp for a dictation made at `date`, read `now`, counting calendar days in `calendar`'s time zone (so a day
    /// with a clock change is still one day).
    public init(_ date: Date, now: Date = Date(), calendar: Calendar = .current) {
        self.date = date
        let days = calendar.dateComponents([.day], from: calendar.startOfDay(for: date), to: calendar.startOfDay(for: now)).day ?? 0
        switch days {
        case 0: kind = .time
        case 1: kind = .yesterday
        case 2...6: kind = .weekday
        default:
            kind = calendar.component(.year, from: date) == calendar.component(.year, from: now) ? .monthDay : .monthDayYear
        }
    }
}
