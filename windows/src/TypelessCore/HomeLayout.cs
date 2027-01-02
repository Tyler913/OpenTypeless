namespace TypelessCore;

/// <summary>
/// Home's measures: the band with its chart and figures, the log of the last dictations, and the strip of modes at the page's
/// foot. The same as macOS (<c>HomeLayout</c>), with shared cases in <c>testdata/home-page-cases.json</c>.
/// </summary>
public static class HomeLayout
{
    // The band

    /// <summary>
    /// The narrowest page whose band has its four figures in a row: the chart over them takes the columns of the last three,
    /// so everything in the band stands on the same four lines. Under it the figures stand two and two.
    /// </summary>
    public const double AbreastFrom = 720;
    /// <summary>
    /// The narrowest page whose band has the chart beside the time saved, which then keeps <see cref="SavedWidth"/>; under it the
    /// chart stands under the time saved.
    /// </summary>
    public const double ChartBesideFrom = 560;
    /// <summary>The time saved's column where the figures stand two and two: "8 Std. 58 Min." fits.</summary>
    public const double SavedWidth = 168;
    /// <summary>Between two of the band's columns.</summary>
    public const double FigureGap = 16;

    /// <summary>Whether the band of a page <paramref name="width"/> wide has its four figures in a row.</summary>
    public static bool IsAbreast(double width) => width >= AbreastFrom;

    /// <summary>
    /// How wide the time saved is, in the band of a page <paramref name="width"/> wide whose padding is
    /// <paramref name="inset"/>: the first of the four columns, or its own width, with the chart beside it; 0 where the chart
    /// stands under it.
    /// </summary>
    public static double SavedColumn(double width, double inset) =>
        IsAbreast(width) ? Math.Max(0, width - 2 * inset - 3 * FigureGap) / 4 : width >= ChartBesideFrom ? SavedWidth : 0;

    // The chart

    /// <summary>The chart's height.</summary>
    public const double ChartHeight = 100;
    /// <summary>The busiest day's bar.</summary>
    public const double MostBar = 88;
    /// <summary>A day's bar is this wide, and a day without words a dot of it.</summary>
    public const double BarWidth = 7;
    /// <summary>The caret the bars run up to, and the room before it.</summary>
    public const double CaretWidth = 2;
    public const double CaretHeight = 52;
    public const double CaretGap = 14;

    /// <summary>
    /// A day's bar, for <paramref name="words"/> of the <paramref name="busiest"/> day's: never shorter than it's wide, so the
    /// quietest day is a dot.
    /// </summary>
    public static double Bar(int words, int busiest) =>
        words <= 0 || busiest <= 0 ? BarWidth : Math.Max(BarWidth, MostBar * Math.Min(1, (double)words / busiest));

    /// <summary>From one day's bar to the next, for <paramref name="days"/> of them that run up to the caret in <paramref name="width"/>.</summary>
    public static double BarStep(double width, int days) =>
        days <= 1 ? 0 : Math.Max(0, width - CaretWidth - CaretGap - BarWidth) / (days - 1);

    /// <summary>How long a bar takes to grow, and how much later than the one before it each starts, in milliseconds.</summary>
    public const double GrowthTime = 333;
    public const double GrowthStep = 10;

    /// <summary>
    /// How much of its way from a dot to its height the bar at <paramref name="place"/> has gone, <paramref name="elapsed"/>
    /// milliseconds after the first one started: fast at first, never past its height. It's all of it from
    /// <see cref="GrowthLength"/> on, however late anyone asks, so no bar can stay a dot.
    /// </summary>
    public static double Grown(double elapsed, int place) =>
        1 - Math.Pow(1 - Math.Clamp((elapsed - place * GrowthStep) / GrowthTime, 0, 1), 4);

    /// <summary>When the last of <paramref name="places"/> has grown.</summary>
    public static double GrowthLength(int places) => Math.Max(0, places - 1) * GrowthStep + GrowthTime;

    // The activity

    /// <summary>The weekday names' column, the gap after it included.</summary>
    public const double LabelWidth = 32;
    /// <summary>The months' line over the squares, the gap under it included.</summary>
    public const double MonthRow = 18;
    /// <summary>The least weeks shown, and the most.</summary>
    public const int Weeks = 16;
    public const int MostWeeks = 53;
    /// <summary>The largest a day's square gets: a wider grid shows more weeks instead.</summary>
    public const double MostSquare = 13;
    /// <summary>Between two squares.</summary>
    public const double SquareGap = 3;
    /// <summary>
    /// The grid's width beside the log: the least weeks at the largest square. Under <see cref="ActivityBesideFrom"/> of page it
    /// stands under the log, as wide as the page.
    /// </summary>
    public const double ActivityWidth = LabelWidth + Weeks * MostSquare + (Weeks - 1) * SquareGap;
    /// <summary>Between the log and the grid beside it.</summary>
    public const double ActivityGap = 32;
    public const double ActivityBesideFrom = 800;
    /// <summary>What the shades mean, under the grid: a line of text, and the gap over it.</summary>
    public const double LegendHeight = 16;
    public const double LegendGap = 12;

    /// <summary>How many weeks a grid <paramref name="width"/> wide shows, and a day's square with which they fill it.</summary>
    public static (int Weeks, double Square) Activity(double width)
    {
        var room = Math.Max(0, width - LabelWidth);
        var fits = (int)Math.Ceiling((room + SquareGap) / (MostSquare + SquareGap));
        var weeks = Math.Min(MostWeeks, Math.Max(Weeks, fits));
        var square = (room - SquareGap * (weeks - 1)) / weeks;
        return (weeks, Math.Max(4, Math.Min(MostSquare, square)));
    }

    /// <summary>The grid's height with such a <paramref name="square"/>, the months' line included.</summary>
    public static double GridHeight(double square) => MonthRow + 7 * square + 6 * SquareGap;

    /// <summary>
    /// <paramref name="count"/> squares of <paramref name="cell"/> in a row, each with its gap, on whole pixels at
    /// <paramref name="scale"/>: a track is a square and the gap after it (the last has none). WinUI rounds every track of
    /// a grid by itself, so a row of squares came out some pixels wider than its card and today's was cut off; here a track is
    /// what's left between two rounded edges, so squares differ by a pixel at most and the row ends where it should.
    /// </summary>
    public static (double Track, double Square)[] Tracks(int count, double cell, double scale)
    {
        double Edge(double at) => Math.Round(at * scale, MidpointRounding.AwayFromZero) / scale;
        var tracks = new (double, double)[count];
        for (var i = 0; i < count; i++)
        {
            var start = Edge(i * (cell + SquareGap));
            var square = Edge(i * (cell + SquareGap) + cell) - start;
            tracks[i] = (i == count - 1 ? square : Edge((i + 1) * (cell + SquareGap)) - start, square);
        }
        return tracks;
    }

    // The log

    /// <summary>A dictation's line, and the line that names another day than today over its first.</summary>
    public const double EntryHeight = 36;
    public const double DayHeight = 28;
    /// <summary>The most dictations listed, and the room they and their days have: about five lines, whatever the days.</summary>
    public const int MostEntries = 5;
    public const double LogRoom = 192;

    /// <summary>A line of the log: a dictation, by its place in the list, or the day that it opens.</summary>
    public readonly record struct LogLine(int Index, bool IsDay);

    /// <summary>
    /// The log's lines for dictations made <paramref name="daysAgo"/>, the newest first: each in turn, and before the first
    /// of a day that isn't today that day, as many as <see cref="LogRoom"/> has room for.
    /// </summary>
    public static List<LogLine> Log(IReadOnlyList<int> daysAgo)
    {
        var lines = new List<LogLine>();
        var day = 0;
        double height = 0;
        for (var i = 0; i < daysAgo.Count && i < MostEntries; i++)
        {
            var opens = daysAgo[i] > 0 && daysAgo[i] != day;
            height += EntryHeight + (opens ? DayHeight : 0);
            if (height > LogRoom) break;
            if (opens) lines.Add(new LogLine(i, true));
            lines.Add(new LogLine(i, false));
            day = Math.Max(0, daysAgo[i]);
        }
        return lines;
    }

    // The strip of modes

    /// <summary>How many cells a line has, and how wide each is.</summary>
    public readonly record struct StripFit(int PerRow, double Cell);

    /// <summary>
    /// The strip for <paramref name="modes"/> modes on a page <paramref name="width"/> wide, where the longest name needs a cell
    /// of <paramref name="need"/>: all in one line where they fit, else the fewest lines of nearly the same length (seven in
    /// four and three), so none is out of sight.
    /// </summary>
    public static StripFit Strip(double width, int modes, double need)
    {
        if (modes <= 1 || width <= 0) return new StripFit(1, Math.Max(0, width));
        var fits = need > 0 ? (int)Math.Min(modes, Math.Floor(width / need)) : modes;
        var most = Math.Max(2, fits);
        var lines = (modes + most - 1) / most;
        var perRow = (modes + lines - 1) / lines;
        return new StripFit(perRow, width / perRow);
    }
}

/// <summary>The time Home's spend and AI providers' Spending count (4.0): this month unless another is chosen.</summary>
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
