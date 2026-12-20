namespace TypelessCore;

/// <summary>
/// How tall a bounded list shows when its rows go past its most (WO-64): the row at the edge is visibly cut, so the list
/// says there is more below. Seven 48-DIP rows in 340 ended 4 DIP short of the edge, and under the fade nothing said
/// that nine more providers were there. When the edge would show less than <see cref="LeastPart"/> or more than
/// <see cref="MostPart"/> of a row, the list ends <see cref="ShownPart"/> of the way into a row instead, never taller
/// than its most. A row taller than half the list (one opened in place) is cut wherever it is. The same on macOS
/// (<c>ListCut</c>); both test suites read <c>testdata/list-cut-cases.json</c>.
/// </summary>
public static class ListCut
{
    public const double LeastPart = 0.45;
    public const double MostPart = 0.75;
    public const double ShownPart = 0.55;

    /// <summary>The list's height for rows of <paramref name="rows"/> heights, in order, at most <paramref name="maxHeight"/>.</summary>
    public static double Height(IReadOnlyList<double> rows, double maxHeight)
    {
        var total = rows.Sum();
        if (total <= maxHeight) return total;
        var top = 0.0;
        for (var i = 0; i < rows.Count; i++)
        {
            var height = rows[i];
            if (height > 0 && top + height > maxHeight)
            {
                if (height > maxHeight / 2) return maxHeight;
                var part = (maxHeight - top) / height;
                if (part > MostPart) return top + ShownPart * height;
                if (part >= LeastPart) return maxHeight;
                // Too little of this row shows: end in the one before, unless it's a tall one.
                if (i > 0 && rows[i - 1] > 0 && rows[i - 1] <= maxHeight / 2) return top - rows[i - 1] + ShownPart * rows[i - 1];
                return maxHeight;
            }
            top += height;
        }
        return maxHeight;
    }
}
