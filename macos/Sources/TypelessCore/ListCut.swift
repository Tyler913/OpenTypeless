import Foundation

/// How tall a bounded list shows when its rows go past its most (WO-64): the row at the edge is visibly cut, so the list
/// says there is more below. Seven 48-pt rows in 340 ended 4 pt short of the edge, and under the fade nothing said that
/// nine more providers were there. When the edge would show less than `leastPart` or more than `mostPart` of a row, the
/// list ends `shownPart` of the way into a row instead, never taller than its most. A row taller than half the list (one
/// opened in place) is cut wherever it is. The same on Windows (`ListCut`); both test suites read
/// `testdata/list-cut-cases.json`.
public enum ListCut {
    public static let leastPart = 0.35
    public static let mostPart = 0.75
    public static let shownPart = 0.55

    /// The list's height for rows of `rows` heights, in order, at most `maxHeight`.
    public static func height(rows: [Double], maxHeight: Double) -> Double {
        let total = rows.reduce(0, +)
        if total <= maxHeight { return total }
        var top = 0.0
        for (i, height) in rows.enumerated() {
            if height > 0, top + height > maxHeight {
                if height > maxHeight / 2 { return maxHeight }
                let part = (maxHeight - top) / height
                if part > mostPart { return top + shownPart * height }
                if part >= leastPart { return maxHeight }
                // Too little of this row shows: end in the one before, unless it's a tall one.
                if i > 0, rows[i - 1] > 0, rows[i - 1] <= maxHeight / 2 { return top - rows[i - 1] + shownPart * rows[i - 1] }
                return maxHeight
            }
            top += height
        }
        return maxHeight
    }
}
