import Foundation

/// Where the sections that close a two-column page go (WO-54): each, in order, under whichever column ends higher (the
/// left on a tie), so the two columns end as close together as whole sections allow and no column leaves a hole under
/// it. The same on Windows (`ColumnBalance`); both test suites read `testdata/column-balance-cases.json`.
public enum ColumnBalance {
    /// The column (0 left, 1 right) each of `closing` goes under, given the heights of the two columns' own sections
    /// (0 for a column with nothing in it) and the gap between sections. A section of height 0 shows nothing: it goes
    /// left and takes no gap.
    public static func lanes(left: Double, right: Double, closing: [Double], gap: Double) -> [Int] {
        var ends = [left, right]
        return closing.map { height in
            guard height > 0 else { return 0 }
            let lane = ends[1] < ends[0] ? 1 : 0
            ends[lane] += (ends[lane] > 0 ? gap : 0) + height
            return lane
        }
    }

    /// The heights of the two columns once `closing` stands under them as `lanes` places it.
    public static func ends(left: Double, right: Double, closing: [Double], gap: Double) -> (left: Double, right: Double) {
        var ends = [left, right]
        for (height, lane) in zip(closing, lanes(left: left, right: right, closing: closing, gap: gap)) where height > 0 {
            ends[lane] += (ends[lane] > 0 ? gap : 0) + height
        }
        return (ends[0], ends[1])
    }
}
