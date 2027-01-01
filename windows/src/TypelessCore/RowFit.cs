using System.Text;

namespace TypelessCore;

/// <summary>
/// When a settings row's control goes on a line of its own under the title (WO-63): a title never breaks inside a word.
/// A wide control (four segments) beside a title used to squeeze it until it broke letter by letter ("Sen / d / key").
/// The title asks for <see cref="TitleNeed"/>: its whole width, or, when it's longer, at least its widest word and
/// <see cref="TitleFloor"/>. When the row can't give it that beside the control, the control goes under the title. The
/// same on macOS (<c>RowFit</c>); both test suites read testdata/row-fit-cases.json.
/// </summary>
public static class RowFit
{
    /// <summary>The least a title that has to wrap keeps beside its control, in DIP (points on macOS).</summary>
    public const double TitleFloor = 120;

    /// <summary>
    /// The least a row's line (the text under its title) keeps beside the control when it would wrap (WO-110): a line that
    /// needs more than this on one line and gets less stacks the control under the title and the line. In DIP (points on
    /// macOS), the same number on both apps.
    /// </summary>
    public const double LineMin = 240;

    /// <summary>
    /// The runs of <paramref name="text"/> that a line never breaks inside: split at white space (not at a no-break
    /// space), after a hyphen or a slash, and around each Chinese, Japanese or Korean character, which a line may break
    /// before or after.
    /// </summary>
    public static List<string> Words(string text)
    {
        var words = new List<string>();
        var current = new StringBuilder();
        void Flush()
        {
            if (current.Length > 0) words.Add(current.ToString());
            current.Clear();
        }
        foreach (var rune in text.EnumerateRunes())
        {
            var value = rune.Value;
            if (IsBreakingSpace(value))
            {
                Flush();
            }
            else if (IsIdeographic(value))
            {
                Flush();
                current.Append(rune.ToString());
                Flush();
            }
            else
            {
                current.Append(rune.ToString());
                if (BreaksAfter(value)) Flush();
            }
        }
        Flush();
        return words;
    }

    /// <summary>The word with the most characters (the first of those), or "" when there's none: what a title is measured by.</summary>
    public static string WidestWord(string text)
    {
        var widest = "";
        var count = 0;
        foreach (var word in Words(text))
        {
            var length = word.EnumerateRunes().Count();
            if (length <= count) continue;
            widest = word;
            count = length;
        }
        return widest;
    }

    /// <summary>
    /// The width a title asks for beside its control: all of it (<paramref name="title"/>, on one line) when that's less
    /// than the floor, otherwise at least its widest <paramref name="word"/> and <paramref name="floor"/>.
    /// </summary>
    public static double TitleNeed(double title, double word, double floor = TitleFloor) => Math.Min(title, Math.Max(word, floor));

    /// <summary>
    /// Whether the control goes under the title: the row's <paramref name="width"/> (finite), less what comes before the
    /// text (<paramref name="lead"/>: an icon, padding) and the control with its gap (<paramref name="trailing"/>), leaves
    /// less than the title's <paramref name="need"/>. A row with no control, or not given a width, never stacks.
    /// </summary>
    public static bool Stacks(double width, double lead, double trailing, double need)
    {
        if (!double.IsFinite(width) || width <= 0 || trailing <= 0) return false;
        return width - lead - trailing < need;
    }

    /// <summary>
    /// Whether the control goes under the title and its line (WO-110): as <see cref="Stacks(double, double, double, double)"/>,
    /// or when the room beside the control is under <c>min(lineNeed, LineMin)</c>, <paramref name="lineNeed"/> being the
    /// line's width on one line. A short line never forces a stack (it asks only for itself), and a row with no line
    /// (<paramref name="lineNeed"/> 0) behaves as without one.
    /// </summary>
    public static bool Stacks(double width, double lead, double trailing, double need, double lineNeed)
    {
        if (Stacks(width, lead, trailing, need)) return true;
        if (!double.IsFinite(width) || width <= 0 || trailing <= 0 || lineNeed <= 0) return false;
        return width - lead - trailing < Math.Min(lineNeed, LineMin);
    }

    /// <summary>
    /// What a row of a family (WO-123: the chord rows of Keys &amp; modes' Modes card) is measured by: its width, what comes
    /// before its text (lead), its control with the gap before it (trailing), what its title asks for (need) and its line
    /// on one line (lineNeed, 0 for none), as <see cref="Stacks(double, double, double, double, double)"/> takes them.
    /// </summary>
    public readonly record struct FamilyRow(double Width, double Lead, double Trailing, double Need, double LineNeed);

    /// <summary>
    /// Whether a family's rows stack their controls (WO-123): one answer for all of them, so a card never holds an inline
    /// row beside a stacked one. Each row is measured as on its own, and if any would stack, they all do. No rows, none.
    /// </summary>
    public static bool FamilyStacks(IEnumerable<FamilyRow> rows) =>
        rows.Any(row => Stacks(row.Width, row.Lead, row.Trailing, row.Need, row.LineNeed));

    /// <summary>
    /// The least a column of text keeps when texts stand side by side (3.17.0: Home's three tips at the minimum, a German
    /// line four lines deep in a 130-wide column): the squeezed audit's width (squeezed.txt). In DIP (points on macOS),
    /// the same number on both apps.
    /// </summary>
    public const double ColumnMin = 160;

    /// <summary>
    /// Whether <paramref name="count"/> texts fit side by side in <paramref name="width"/>: each column, after the
    /// hairlines between them (<paramref name="divider"/> each) and its own <paramref name="inset"/> on both sides, keeps
    /// at least <see cref="ColumnMin"/>. Where they don't, they stack. Not given a width, or one text, they fit.
    /// </summary>
    public static bool ColumnsFit(double width, int count, double inset, double divider)
    {
        if (!double.IsFinite(width) || width <= 0 || count <= 1) return true;
        return (width - (count - 1) * divider) / count - 2 * inset >= ColumnMin;
    }

    /// <summary>Whether a wrapped line <paramref name="lineWidth"/> wide has broken a word <paramref name="word"/> wide inside it (a DIP of layout rounding).</summary>
    public static bool BreaksWord(double word, double lineWidth) => lineWidth > 0 && word > lineWidth + 1;

    // Home's tiles (WO-132)

    /// <summary>
    /// The most tiles Home puts side by side (WO-132): past this width the tiles don't grow narrower apart, there are no
    /// more of them across, and each is a column's share of the whole width.
    /// </summary>
    public const int TileMostColumns = 4;
    /// <summary>Between two tiles, across and down (<c>Space.L</c>).</summary>
    public const double TileGap = 16;
    /// <summary>Under this width the tiles stand two across (Windows' <c>HomePage.NarrowWidth</c>, macOS' <c>PageFrame.narrow</c>).</summary>
    public const double TileNarrow = 760;

    /// <summary>
    /// How many of <paramref name="count"/> tiles stand side by side in <paramref name="width"/> (WO-132), each at least
    /// <paramref name="minTile"/> wide (0 for no floor): as many as fit, at most <see cref="TileMostColumns"/>, two under
    /// <see cref="TileNarrow"/> (or for one or two tiles, all of them). Of the counts that fit, from the most down to 3,
    /// the first that fills every row; failing one, the most that fit, with a short last row (6 → 3; 8 and 12 → 4; 7 → 4
    /// where four fit, otherwise 3). Each tile is <see cref="TileWidth"/> wide, so the grid always spans the whole width.
    /// macOS: <c>RowFit.tileColumns</c>.
    /// </summary>
    public static int TileColumns(double width, int count, double minTile)
    {
        if (count <= 2 || width < TileNarrow) return Math.Max(1, Math.Min(2, count));
        var most = TileMostColumns;
        while (most > 2 && minTile > 0 && TileWidth(width, most) < minTile) most--;
        if (most < 3) return 2;
        for (var columns = most; columns >= 3; columns--)
        {
            if (count % columns == 0) return columns;
        }
        return most;
    }

    /// <summary>A tile's width with <paramref name="columns"/> across <paramref name="width"/>, <see cref="TileGap"/> between them.</summary>
    public static double TileWidth(double width, int columns) =>
        Math.Max(0, (width - TileGap * Math.Max(0, columns - 1)) / Math.Max(1, columns));

    /// <summary>The least square of Home's activity grid beside Recent (4.0): it has sixteen weeks of them there.</summary>
    public const double ActivityCardCell = 13;

    /// <summary>
    /// The weeks and the square of Home's activity grid (4.0): as many weeks as its width has room for at
    /// <see cref="ActivityCardCell"/>, up to a year, and the square as big as those weeks allow, so the grid reaches both edges.
    /// </summary>
    public static (int Weeks, double Cell) ActivityCard(double width)
    {
        var available = Math.Max(0, width - ActivityLabelWidth);
        var weeks = ActivityWeeks(ActivityCardCell, available);
        return (weeks, Math.Clamp(ActivityCell(weeks, available), 0, ActivityMaxCell));
    }

    // Home's activity grid (WO-139)

    /// <summary>Between two squares of Home's activity grid, across and down.</summary>
    public const double ActivityGap = 3;
    /// <summary>The least square: the number of weeks is what fits the width at this size.</summary>
    public const double ActivityMinCell = 11;
    /// <summary>The largest square without a height to go by, where the width has room for it.</summary>
    public const double ActivityMaxCell = 16;
    /// <summary>The square a card tall enough for it asks for (WO-172); it then grows a little, until the grid reaches the right edge.</summary>
    public const double ActivityTallCell = 18;
    /// <summary>
    /// The largest square the grid asks for on its own (its desired height): 3.19.0's largest, so a grid that only has its
    /// width to go by (stacked under the figures) is as it was, and the card never makes the row taller than it was.
    /// </summary>
    public const double ActivityIdealMaxCell = 14;
    /// <summary>The weekday labels' column, the gap after it included (<c>Space.XXL</c>).</summary>
    public const double ActivityLabelWidth = 32;

    /// <summary>
    /// How many weeks Home's activity grid shows and how big a square is (WO-139, WO-172), for the grid's
    /// <paramref name="width"/> (weekday labels included) and <paramref name="height"/> (the month row included; 0 or
    /// less when there's no height to go by), with the month row <paramref name="monthRow"/> tall (its gap under it
    /// included).
    /// With a height, the height chooses the square: what it gives seven rows under the month row,
    /// <see cref="ActivityMinCell"/> to <see cref="ActivityTallCell"/>. Then as many weeks of it as fit the width, 4 to
    /// 53, and the square grows until the grid reaches the right edge, never past what the height gives: where it would,
    /// one more week is shown and the square shrinks to fit instead. Without a height the weeks come from the width alone,
    /// as many as fit at <see cref="ActivityMinCell"/>, and the square fills it, up to <see cref="ActivityMaxCell"/>.
    /// macOS: <c>RowFit.activityGrid</c>.
    /// </summary>
    public static (int Weeks, double Cell) ActivityGrid(double width, double height, double monthRow)
    {
        var available = Math.Max(0, width - ActivityLabelWidth);
        if (!(height > 0 && double.IsFinite(height)))
        {
            var fitting = ActivityWeeks(ActivityMinCell, available);
            return (fitting, Math.Max(ActivityMinCell, Math.Min(ActivityMaxCell, ActivityCell(fitting, available))));
        }
        var byHeight = (height - monthRow - 6 * ActivityGap) / 7;
        var weeks = ActivityWeeks(Math.Max(ActivityMinCell, Math.Min(ActivityTallCell, byHeight)), available);
        if (weeks < 53 && ActivityCell(weeks, available) > byHeight && ActivityCell(weeks + 1, available) >= ActivityMinCell) weeks++;
        return (weeks, Math.Max(ActivityMinCell, Math.Min(byHeight, ActivityCell(weeks, available))));
    }

    /// <summary>As many weeks of squares of <paramref name="cell"/> as fit <paramref name="available"/>, 4 to 53.</summary>
    private static int ActivityWeeks(double cell, double available) =>
        Math.Clamp((int)Math.Floor((available + ActivityGap) / (cell + ActivityGap)), 4, 53);

    /// <summary>The square with which <paramref name="weeks"/> weeks fill <paramref name="available"/>.</summary>
    private static double ActivityCell(int weeks, double available) => (available - ActivityGap * (weeks - 1)) / weeks;

    /// <summary>
    /// <paramref name="count"/> squares of <paramref name="cell"/> in a row, each with its gap, on whole pixels at
    /// <paramref name="scale"/>: a track is a square and the gap after it (the last has none). WinUI rounds every track of
    /// a grid by itself, so 22 columns of 17.6 came out 9 px wider than the card and today's was cut off; here a track is
    /// what's left between two rounded edges, so squares differ by a pixel at most and the row ends where it should.
    /// </summary>
    public static (double Track, double Square)[] ActivityTracks(int count, double cell, double scale)
    {
        double Edge(double at) => Math.Round(at * scale, MidpointRounding.AwayFromZero) / scale;
        var tracks = new (double, double)[count];
        for (var i = 0; i < count; i++)
        {
            var start = Edge(i * (cell + ActivityGap));
            var square = Edge(i * (cell + ActivityGap) + cell) - start;
            tracks[i] = (i == count - 1 ? square : Edge((i + 1) * (cell + ActivityGap)) - start, square);
        }
        return tracks;
    }

    /// <summary>The grid's height with squares of <paramref name="cell"/>: the month row, seven rows and six gaps.</summary>
    public static double ActivityGridHeight(double cell, double monthRow) => monthRow + 7 * cell + 6 * ActivityGap;

    /// <summary>
    /// The height the grid asks for at <paramref name="width"/> (WO-139): its squares as the width alone gives them, at
    /// most <see cref="ActivityIdealMaxCell"/>. The card's own height (the figures beside it) may then give it more.
    /// </summary>
    public static double ActivityIdealHeight(double width, double monthRow) =>
        ActivityGridHeight(Math.Min(ActivityIdealMaxCell, ActivityGrid(width, 0, monthRow).Cell), monthRow);

    /// <summary>
    /// A one-line row of the panel, whose name leads and whose state or key ends it, <paramref name="gap"/> apart: how wide the
    /// name and what stands beside it (<paramref name="beside"/>, 0 for nothing) may be in <paramref name="room"/>. Both whole
    /// where all three fit. Else the end gives way first, down to two fifths of the row, and then the name: what's beside it
    /// is short and says where, and the tooltip has the whole name. The end takes what's left.
    /// </summary>
    public static (double Name, double Beside) PanelRow(double room, double name, double beside, double end, double gap)
    {
        if (name + beside + gap + end <= room) return (name, beside);
        var lead = Math.Max(room * 0.6, room - gap - end);
        var kept = Math.Min(beside, lead / 2);
        return (Math.Min(name, lead - kept), kept);
    }

    private static bool IsBreakingSpace(int value) => value switch
    {
        0x00A0 or 0x2007 or 0x202F => false, // no-break spaces ("0,14 $", "Note :")
        0x09 or 0x0A or 0x0B or 0x0C or 0x0D or 0x20 or 0x85 or 0x1680 or (>= 0x2000 and <= 0x200A) or 0x2028 or 0x2029 or 0x205F or 0x3000 => true,
        _ => false,
    };

    private static bool BreaksAfter(int value) => value is 0x2D or 0x2F or 0x2010 or 0x2013;

    /// <summary>A Chinese, Japanese or Korean character (or a full-width form), which a line may break before or after.</summary>
    internal static bool IsIdeographic(int value) =>
        value is (>= 0x2E80 and <= 0x9FFF) or (>= 0xAC00 and <= 0xD7AF) or (>= 0xF900 and <= 0xFAFF)
            or (>= 0xFF00 and <= 0xFFEF) or (>= 0x20000 and <= 0x3FFFF);
}
