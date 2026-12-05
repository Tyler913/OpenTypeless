namespace TypelessCore;

/// <summary>
/// Home's activity grid in numbers, for the one sentence Narrator reads instead of a square per day: "Activity, last 22
/// weeks: 141 dictations on 63 days; most on Tuesday". Days to come aren't counted. The busiest weekday is the one with
/// the most dictations, and there is none when nothing was dictated or two weekdays tie for the most (saying "most on
/// Monday" of a tie would be wrong).
/// The macOS twin (macos/Sources/TypelessCore/ActivitySummary.swift) is the same code; both run
/// testdata/activity-summary-cases.json.
/// </summary>
/// <param name="Weeks">Columns of the grid, one a week.</param>
/// <param name="Dictations">Dictations on the days shown.</param>
/// <param name="Days">Days with at least one dictation.</param>
/// <param name="BusiestWeekday">0 = Sunday … 6 = Saturday, as <see cref="DayOfWeek"/>.</param>
public sealed record ActivitySummary(int Weeks, int Dictations, int Days, int? BusiestWeekday)
{
    /// <summary>The summary of <paramref name="columns"/>, as <see cref="UsageLedger.Heatmap"/> returns them.</summary>
    public static ActivitySummary Of(IReadOnlyList<HeatmapCell[]> columns)
    {
        var perWeekday = new int[7];
        var dictations = 0;
        var days = 0;
        foreach (var column in columns)
        {
            foreach (var cell in column)
            {
                if (cell.IsFuture || cell.Dictations <= 0) continue;
                dictations += cell.Dictations;
                days++;
                perWeekday[(int)cell.Date.DayOfWeek] += cell.Dictations;
            }
        }
        var most = perWeekday.Max();
        var busiest = Enumerable.Range(0, 7).Where(d => perWeekday[d] == most).ToList();
        return new ActivitySummary(columns.Count, dictations, days, most > 0 && busiest.Count == 1 ? busiest[0] : null);
    }
}
