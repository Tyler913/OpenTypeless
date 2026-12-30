namespace TypelessCore;

/// <summary>
/// Home as 4.0 draws it (WO-218): Recent beside Activity, its four figures in a 2 × 2 grid (4.5), and the strip of modes at
/// the page's foot. The same as macOS (<c>HomeLayout</c>), with shared cases in <c>testdata/home-page-cases.json</c>.
/// </summary>
public static class HomeLayout
{
    /// <summary>Between the page's cards, across and down.</summary>
    public const double Gap = 16;
    /// <summary>Activity's card beside Recent, whatever the page's width: two figures across.</summary>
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

    // The figures

    /// <summary>
    /// Words, speed, dictations and spend as a 2 × 2 grid, a label over each value, at their own height from the card's top
    /// (4.5: no grid of weeks; the 30-day bars say the trend).
    /// </summary>
    public const int FigureColumns = 2;
    /// <summary>Between two figures, across and down.</summary>
    public const double FigureGap = 16;

    // The strip of modes

    /// <summary>How many cells a line has, and how wide each is.</summary>
    public readonly record struct StripFit(int PerRow, double Cell);

    /// <summary>The least cell of the strip, whatever its names: without an icon a short name made seven narrow columns (4.3).</summary>
    public const double StripLeastCell = 168;

    /// <summary>
    /// The strip for <paramref name="modes"/> modes in a card <paramref name="width"/> wide, where the longest name needs a cell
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

/// <summary>
/// "Hold Right Alt and speak" (Home, the tray panel): the sentence round the shortcut's keys, one plain space either side
/// of them, none where both sides are CJK ("按住右 Alt 说话"); the key's weight alone marks it (4.5: a gap of Space.S beside
/// it read as a double space). The same as macOS (<c>HoldLine</c>).
/// </summary>
public static class HoldLine
{
    public static (string Lead, string Key, string Tail) Parts(string lead, IReadOnlyList<string> keys, string tail)
    {
        var key = string.Join(" ", keys);
        return (lead + Gap(Last(lead), First(key)), key, Gap(Last(key), First(tail)) + tail);
    }

    private static System.Text.Rune? First(string text) => text.Length == 0 ? null : text.EnumerateRunes().First();
    private static System.Text.Rune? Last(string text) => text.Length == 0 ? null : text.EnumerateRunes().Last();

    private static string Gap(System.Text.Rune? before, System.Text.Rune? after)
    {
        if (before is not { } b || after is not { } a || System.Text.Rune.IsWhiteSpace(b) || System.Text.Rune.IsWhiteSpace(a)) return "";
        return RowFit.IsIdeographic(b.Value) && RowFit.IsIdeographic(a.Value) ? "" : " ";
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
