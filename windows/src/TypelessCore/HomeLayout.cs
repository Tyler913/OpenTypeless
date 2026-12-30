namespace TypelessCore;

/// <summary>
/// Home as 4.0 draws it (WO-218): Recent beside Activity, its four figures as plain rows (4.6), and the list of modes at
/// the page's foot. The same as macOS (<c>HomeLayout</c>), with shared cases in <c>testdata/home-page-cases.json</c>.
/// </summary>
public static class HomeLayout
{
    /// <summary>Between the page's sections, across and down (4.6.1: 24, sections without panels).</summary>
    public const double Gap = 24;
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

    // The stage

    /// <summary>The days the stage's bars draw, and the time saved over them counts (4.6: "Saved 9 h 7 min in the last 30 days").</summary>
    public const int TrendDays = 30;
}

/// <summary>
/// "Hold Right Alt and speak" (Home, the tray panel): the sentence round the shortcut's keys, one plain space either side
/// of them, CJK beside CJK too ("按住 右 Alt 说话": 4.5 dropped that one and the key ran into the word); the key's weight
/// alone marks it (4.5: a gap of Space.S beside it read as a double space). The same as macOS (<c>HoldLine</c>).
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
        return " ";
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
