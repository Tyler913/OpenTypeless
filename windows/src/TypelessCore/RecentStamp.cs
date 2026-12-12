namespace TypelessCore;

/// <summary>
/// What a row of the tray panel's Recent list shows beside its dictation, so the stamp stays short and the row's text
/// gets the room: the time today, "Yesterday", the weekday two to six days back, otherwise the day and month (with the
/// year only when it isn't this year's). Mail, Messages and Outlook date their lists the same way. The app formats the
/// stamp in its own language; the rule (which kind) is here.
/// The macOS twin (macos/Sources/TypelessCore/RecentStamp.swift) is the same code; both run
/// testdata/recent-stamp-cases.json.
/// </summary>
/// <param name="Kind">Which stamp the row shows.</param>
/// <param name="Date">The date it formats: the dictation's.</param>
public sealed record RecentStamp(RecentStampKind Kind, DateTimeOffset Date)
{
    /// <summary>
    /// The stamp for a dictation made at <paramref name="date"/>, read at <paramref name="now"/>, counting calendar days
    /// in <paramref name="zone"/> (so a day with a clock change is still one day).
    /// </summary>
    public static RecentStamp Of(DateTimeOffset date, DateTimeOffset now, TimeZoneInfo zone)
    {
        var day = TimeZoneInfo.ConvertTime(date, zone).DateTime.Date;
        var today = TimeZoneInfo.ConvertTime(now, zone).DateTime.Date;
        var days = (today - day).Days;
        var kind = days switch
        {
            0 => RecentStampKind.Time,
            1 => RecentStampKind.Yesterday,
            >= 2 and <= 6 => RecentStampKind.Weekday,
            _ => day.Year == today.Year ? RecentStampKind.MonthDay : RecentStampKind.MonthDayYear,
        };
        return new RecentStamp(kind, date);
    }

    /// <summary>The stamp for a dictation made at <paramref name="date"/>, now, in this computer's time zone.</summary>
    public static RecentStamp Of(DateTimeOffset date) => Of(date, DateTimeOffset.Now, TimeZoneInfo.Local);

    /// <summary>The kind's name in testdata/recent-stamp-cases.json: "time", "yesterday", "weekday", "monthDay", "monthDayYear".</summary>
    public static string Name(RecentStampKind kind) => kind switch
    {
        RecentStampKind.Time => "time",
        RecentStampKind.Yesterday => "yesterday",
        RecentStampKind.Weekday => "weekday",
        RecentStampKind.MonthDay => "monthDay",
        _ => "monthDayYear",
    };
}

/// <summary>Which stamp a Recent row shows (see <see cref="RecentStamp"/>).</summary>
public enum RecentStampKind
{
    /// <summary>Today: the time ("9:04 PM").</summary>
    Time,
    /// <summary>The day before today: "Yesterday".</summary>
    Yesterday,
    /// <summary>Two to six days back: the weekday, abbreviated ("Wed").</summary>
    Weekday,
    /// <summary>Earlier this year (or a day to come, after a clock was set back): the day and month ("Dec 4").</summary>
    MonthDay,
    /// <summary>Another year: the day, month and year ("Dec 25, 2026").</summary>
    MonthDayYear,
}
