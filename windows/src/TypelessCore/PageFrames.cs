namespace TypelessCore;

/// <summary>
/// A list beside what's chosen in it, for panes a width wide (WO-114, History's; 4.0: Modes' too, <c>ListDetail</c>): the list
/// a share of what the 16 between them leaves, within its <see cref="ListWidths"/>. Where the detail would get under
/// <see cref="MinimumDetail"/>, the list narrows to <see cref="CompactList"/>; where it still would (the window's minimum), the
/// list and the detail share the page one at a time, as Mail does at small widths: a row selected shows the detail at the
/// panes' whole width with a back button. The same as macOS (<c>ListDetailLayout</c>), with shared cases in
/// <c>testdata/history-kind-cases.json</c> (History's) and <c>testdata/page-frame-cases.json</c> (Modes').
/// </summary>
public static class ListDetailLayout
{
    public const double Gap = 16;
    public const double CompactList = 220;
    public const double MinimumDetail = 360;

    /// <summary>How wide a page's list is: <c>Share</c> of the panes, within <c>Narrowest</c> and <c>Widest</c>; <c>Wide</c> in a wide window.</summary>
    public sealed record ListWidths(double Share, double Narrowest, double Widest, double Wide);

    /// <summary>History's list: 36 %, within 240 and 320; 340 in a wide window (WO-99).</summary>
    public static readonly ListWidths History = new(0.36, 240, 320, 340);
    /// <summary>Modes' list (4.0): names, a line and a key, so the stage beside it has room for its two sides as the window opens.</summary>
    public static readonly ListWidths Modes = new(0, 232, 232, 280);

    /// <summary>
    /// The list's width, and whether the two share the page one at a time (then the list's width is the panes' whole
    /// width), and whether the panes are compact: the list narrowed, or one at a time.
    /// </summary>
    public readonly record struct Panes(double List, bool OneAtATime, bool Compact);

    /// <summary>The panes for <paramref name="width"/>, in a wide window or not, for a list as wide as <paramref name="list"/> says (History's).</summary>
    public static Panes For(double width, bool wide, ListWidths? list = null)
    {
        var widths = list ?? History;
        if (wide) return new Panes(widths.Wide, false, false);
        var listWidth = Math.Clamp(Math.Round((width - Gap) * widths.Share), widths.Narrowest, widths.Widest);
        if (width - Gap - listWidth >= MinimumDetail) return new Panes(listWidth, false, false);
        if (width - Gap - CompactList >= MinimumDetail) return new Panes(CompactList, false, true);
        return new Panes(Math.Max(0, width), true, true);
    }
}

/// <summary>
/// The stage's two sides (4.0, <c>Stage</c>): what's said on the left, two fifths, and what's written on the right,
/// <see cref="Gap"/> apart, in a card at least <see cref="SideBySideFrom"/> wide; under that what's said stands over what's
/// written, each as wide as the card's inside. The same as macOS (<c>StageLayout</c>), with shared cases in
/// <c>testdata/page-frame-cases.json</c>.
/// </summary>
public static class StageLayout
{
    /// <summary>The narrowest card with two sides: it has them beside Modes' list as the window opens, not at the window's minimum.</summary>
    public const double SideBySideFrom = 600;
    /// <summary>How far the card's content is set in from its sides (<c>Sheet.PanelInset</c>).</summary>
    public const double Inset = 20;
    public const double Gap = 32;
    public const double SaidShare = 0.4;

    public readonly record struct Sides(double Said, double Got, bool SideBySide);

    /// <summary>The sides inside a card whose content is <paramref name="content"/> wide (the card less <see cref="Inset"/> on both sides).</summary>
    public static Sides For(double content)
    {
        if (content + 2 * Inset < SideBySideFrom) return new Sides(content, content, false);
        var said = Math.Round((content - Gap) * SaidShare);
        return new Sides(said, content - Gap - said, true);
    }
}

/// <summary>
/// Which rows of a "How it runs" card share a line (4.0, <c>RunsCard</c>): two and two in a card at least
/// <see cref="StageLayout.SideBySideFrom"/> wide, a row marked wide on a line of its own; under that each has its own. A row
/// left without a second one takes the whole line. The same as macOS (<c>RunsLayout</c>), with shared cases in
/// <c>testdata/page-frame-cases.json</c>.
/// </summary>
public static class RunsLayout
{
    /// <summary>
    /// The lines, each one or two of the rows' indices, for rows that are wide or not in a card whose content is
    /// <paramref name="content"/> wide.
    /// </summary>
    public static List<int[]> Lines(IReadOnlyList<bool> wide, double content)
    {
        var paired = content + 2 * StageLayout.Inset >= StageLayout.SideBySideFrom;
        var lines = new List<int[]>();
        for (var index = 0; index < wide.Count; index++)
        {
            if (paired && !wide[index] && index + 1 < wide.Count && !wide[index + 1])
            {
                lines.Add([index, index + 1]);
                index++;
            }
            else
            {
                lines.Add([index]);
            }
        }
        return lines;
    }
}
