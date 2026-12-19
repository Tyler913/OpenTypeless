namespace TypelessCore;

/// <summary>
/// Where the sections that close a two-column page go (WO-54): each, in order, under whichever column ends higher (the
/// left on a tie), so the two columns end as close together as whole sections allow and no column leaves a hole under
/// it. The same on macOS (<c>ColumnBalance</c>); both test suites read testdata/column-balance-cases.json.
/// </summary>
public static class ColumnBalance
{
    /// <summary>
    /// The column (0 left, 1 right) each of <paramref name="closing"/> goes under, given the heights of the two columns'
    /// own sections (0 for a column with nothing in it) and the gap between sections. A section of height 0 shows
    /// nothing: it goes left and takes no gap.
    /// </summary>
    public static int[] Lanes(double left, double right, IReadOnlyList<double> closing, double gap)
    {
        var ends = new[] { left, right };
        var lanes = new int[closing.Count];
        for (var i = 0; i < closing.Count; i++)
        {
            var height = closing[i];
            if (height <= 0) continue;
            var lane = ends[1] < ends[0] ? 1 : 0;
            ends[lane] += (ends[lane] > 0 ? gap : 0) + height;
            lanes[i] = lane;
        }
        return lanes;
    }

    /// <summary>The heights of the two columns once <paramref name="closing"/> stands under them as <see cref="Lanes"/> places it.</summary>
    public static (double Left, double Right) Ends(double left, double right, IReadOnlyList<double> closing, double gap)
    {
        var ends = new[] { left, right };
        var lanes = Lanes(left, right, closing, gap);
        for (var i = 0; i < closing.Count; i++)
        {
            if (closing[i] <= 0) continue;
            ends[lanes[i]] += (ends[lanes[i]] > 0 ? gap : 0) + closing[i];
        }
        return (ends[0], ends[1]);
    }
}
