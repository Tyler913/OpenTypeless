namespace TypelessCore;

/// <summary>
/// Home as 4.0 draws it (WO-218): Recent beside Activity and its four figures, the grid of weeks in that card, and the strip of
/// modes at the page's foot. The same as macOS (<c>HomeLayout</c>), with shared cases in <c>testdata/home-page-cases.json</c>.
/// </summary>
public static class HomeLayout
{
    /// <summary>Between the page's cards, across and down.</summary>
    public const double Gap = 16;
    /// <summary>Activity's card beside Recent, whatever the page's width: 16 weeks and a line of figures.</summary>
    public const double ActivityWidth = 340;
    /// <summary>The narrowest page with the two beside each other; under it Activity stands under Recent, as wide as the page.</summary>
    public const double SideBySideFrom = 720;
    /// <summary>How many dictations Recent lists.</summary>
    public const int RecentRows = 6;

    public readonly record struct Columns(double Recent, double Activity, bool SideBySide);

    /// <summary>Recent's and Activity's widths on a page <paramref name="width"/> wide.</summary>
    public static Columns ColumnsFor(double width) => width >= SideBySideFrom
        ? new Columns(width - Gap - ActivityWidth, ActivityWidth, true)
        : new Columns(width, width, false);

    // The grid of weeks

    /// <summary>The weekday names' column, the gap after it included.</summary>
    public const double LabelWidth = 28;
    /// <summary>The least weeks shown, what the card beside Recent has room for, and the most.</summary>
    public const int Weeks = 16;
    public const int MostWeeks = 53;
    /// <summary>The largest a day's square gets: a wider card shows more weeks instead.</summary>
    public const double MostSquare = 16;
    /// <summary>Between two squares, as in <see cref="RowFit"/>.</summary>
    public const double SquareGap = RowFit.ActivityGap;

    /// <summary>How many weeks a grid <paramref name="width"/> wide shows, and a day's square with which they fill it.</summary>
    public static (int Weeks, double Square) Activity(double width)
    {
        var room = Math.Max(0, width - LabelWidth);
        var fits = (int)Math.Ceiling((room + SquareGap) / (MostSquare + SquareGap));
        var weeks = Math.Min(MostWeeks, Math.Max(Weeks, fits));
        var square = (room - SquareGap * (weeks - 1)) / weeks;
        return (weeks, Math.Max(4, Math.Min(MostSquare, square)));
    }

    // The strip of modes

    /// <summary>How many modes share the strip's width. With more the strip scrolls sideways, half of the next one in sight.</summary>
    public const int StripModes = 6;

    /// <summary>How many cells a line has, how wide each is, and whether it's one line that scrolls sideways (more than <see cref="StripModes"/>).</summary>
    public readonly record struct StripFit(int PerRow, double Cell, bool Scrolls);

    /// <summary>
    /// The strip for <paramref name="modes"/> modes in a card <paramref name="width"/> wide, where the longest name needs a cell
    /// of <paramref name="need"/>. Up to six share the width in one line, in two lines where one is too narrow, else two and two;
    /// more than six stand in one line that scrolls.
    /// </summary>
    public static StripFit Strip(double width, int modes, double need)
    {
        if (modes <= 0 || width <= 0) return new StripFit(Math.Max(1, modes), Math.Max(0, width), false);
        if (modes > StripModes) return new StripFit(modes, Math.Max(need, width / (StripModes + 0.5)), true);
        for (var lines = 1; lines <= 2; lines++)
        {
            var perRow = (modes + lines - 1) / lines;
            if (perRow <= 2 || need * perRow <= width) return new StripFit(perRow, width / perRow, false);
        }
        return new StripFit(2, width / 2, false);
    }
}

/// <summary>The time Home's spend row and AI providers' Spending count (4.0): this month unless another is chosen.</summary>
public enum SpendPeriod { Today, Month, All }

/// <summary>A <see cref="SpendPeriod"/>'s name and what was used in it.</summary>
public static class SpendPeriods
{
    public static string Title(this SpendPeriod period) => period switch
    {
        SpendPeriod.Today => L("今天", "Today"),
        SpendPeriod.All => L("累计", "All time"),
        _ => L("本月", "This month"),
    };

    /// <summary>What was used in it, <paramref name="today"/> being its last day.</summary>
    public static UsageTotals Totals(this SpendPeriod period, UsageLedger ledger, DateOnly today) => period switch
    {
        SpendPeriod.Today => ledger.Today(today),
        SpendPeriod.All => ledger.Totals(),
        _ => ledger.Month(today),
    };
}
