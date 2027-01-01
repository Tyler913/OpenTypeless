import Foundation

/// When a settings row's control goes on a line of its own under the title (WO-63): a title never breaks inside a
/// word. A wide control (four segments) beside a title used to squeeze it until it broke letter by letter ("Sen / d /
/// key"). The title asks for `titleNeed`: its whole width, or, when it's longer, at least its widest word and
/// `titleFloor`. When the row can't give it that beside the control, the control goes under the title. The same on
/// Windows (`RowFit`); both test suites read `testdata/row-fit-cases.json`.
public enum RowFit {
    /// The least a title that has to wrap keeps beside its control, in points (DIP on Windows).
    public static let titleFloor: Double = 120

    /// The least a row's line (the text under its title) keeps beside the control when it would wrap (WO-110): a line
    /// that needs more than this on one line and gets less stacks the control under the title and the line. In points
    /// (DIP on Windows), the same number on both apps.
    public static let lineMin: Double = 240

    /// The runs of `text` that a line never breaks inside: split at white space (not at a no-break space), after a
    /// hyphen or a slash, and around each Chinese, Japanese or Korean character, which a line may break before or after.
    public static func words(_ text: String) -> [String] {
        var words: [String] = []
        var current = String.UnicodeScalarView()
        func flush() {
            if !current.isEmpty { words.append(String(current)) }
            current = String.UnicodeScalarView()
        }
        for scalar in text.unicodeScalars {
            if isBreakingSpace(scalar.value) {
                flush()
            } else if isIdeographic(scalar.value) {
                flush()
                current.append(scalar)
                flush()
            } else {
                current.append(scalar)
                if breaksAfter(scalar.value) { flush() }
            }
        }
        flush()
        return words
    }

    /// The word of `text` with the most characters (the first of those), or "" when there's none: what a title is
    /// measured by.
    public static func widestWord(_ text: String) -> String {
        var widest = ""
        var count = 0
        for word in words(text) {
            let length = word.unicodeScalars.count
            if length > count {
                widest = word
                count = length
            }
        }
        return widest
    }

    /// The width a title asks for beside its control: all of it (`title`, on one line) when that's less than the
    /// floor, otherwise at least its widest `word` and `floor`.
    public static func titleNeed(title: Double, word: Double, floor: Double = titleFloor) -> Double {
        min(title, max(word, floor))
    }

    /// Whether the control goes under the title: the row's `width` (finite), less what comes before the text (`lead`:
    /// an icon, padding) and the control with its gap (`trailing`), leaves less than the title's `need`. A row with no
    /// control, or not given a width, never stacks.
    public static func stacks(width: Double, lead: Double, trailing: Double, need: Double) -> Bool {
        guard width.isFinite, width > 0, trailing > 0 else { return false }
        return width - lead - trailing < need
    }

    /// Whether the control goes under the title and its line (WO-110): as `stacks(width:lead:trailing:need:)`, or when
    /// the room beside the control is under `min(lineNeed, lineMin)`, `lineNeed` being the line's width on one line. A
    /// short line never forces a stack (it asks only for itself), and a row with no line (`lineNeed` 0) behaves as
    /// without one.
    public static func stacks(width: Double, lead: Double, trailing: Double, need: Double, lineNeed: Double) -> Bool {
        if stacks(width: width, lead: lead, trailing: trailing, need: need) { return true }
        guard width.isFinite, width > 0, trailing > 0, lineNeed > 0 else { return false }
        return width - lead - trailing < min(lineNeed, lineMin)
    }

    /// What a row of a family (WO-123: the chord rows of Keys & modes' Modes card) is measured by: its `width`, what comes
    /// before its text (`lead`), its control with the gap before it (`trailing`), what its title asks for (`need`) and its
    /// line on one line (`lineNeed`, 0 for none), as `stacks(width:lead:trailing:need:lineNeed:)` takes them.
    public struct FamilyRow: Equatable, Sendable {
        public var width: Double
        public var lead: Double
        public var trailing: Double
        public var need: Double
        public var lineNeed: Double

        public init(width: Double, lead: Double, trailing: Double, need: Double, lineNeed: Double) {
            self.width = width
            self.lead = lead
            self.trailing = trailing
            self.need = need
            self.lineNeed = lineNeed
        }
    }

    /// Whether a family's rows stack their controls (WO-123): one answer for all of them, so a card never holds an inline
    /// row beside a stacked one. Each row is measured as on its own (`stacks(width:lead:trailing:need:lineNeed:)`), and if
    /// any would stack, they all do. No rows, none.
    public static func familyStacks(rows: [FamilyRow]) -> Bool {
        rows.contains { row in
            stacks(width: row.width, lead: row.lead, trailing: row.trailing, need: row.need, lineNeed: row.lineNeed)
        }
    }

    /// The least a column of text keeps when texts stand side by side (3.17.0: Home's three tips at the minimum, a German
    /// line four lines deep in a 130-wide column): the squeezed audit's width (squeezed.txt). In points (DIP on
    /// Windows), the same number on both apps.
    public static let columnMin: Double = 160

    /// Whether `count` texts fit side by side in `width`: each column, after the hairlines between them (`divider` each)
    /// and its own `inset` on both sides, keeps at least `columnMin`. Where they don't, they stack. Not given a width, or
    /// one text, they fit.
    public static func columnsFit(width: Double, count: Int, inset: Double, divider: Double) -> Bool {
        guard width.isFinite, width > 0, count > 1 else { return true }
        return (width - Double(count - 1) * divider) / Double(count) - 2 * inset >= columnMin
    }

    /// Whether a wrapped line `lineWidth` wide has broken a word `word` wide inside it (a point of rounding).
    public static func breaksWord(word: Double, lineWidth: Double) -> Bool {
        lineWidth > 0 && word > lineWidth + 1
    }

    // MARK: Home's tiles (WO-132)

    /// The most tiles Home puts side by side (WO-132): past this width the tiles don't grow narrower apart, there are
    /// no more of them across, and each is a column's share of the whole width.
    public static let tileMostColumns = 4
    /// Between two tiles, across and down (`Space.l`).
    public static let tileGap: Double = 16
    /// Under this width the tiles stand two across (macOS' `PageFrame.narrow`, Windows' `HomePage.NarrowWidth`).
    public static let tileNarrow: Double = 760

    /// How many of `count` tiles stand side by side in `width` (WO-132), each at least `minTile` wide (0 for no floor):
    /// as many as fit, at most `tileMostColumns`, two under `tileNarrow` (or for one or two tiles, all of them). Of the
    /// counts that fit, from the most down to 3, the first that fills every row; failing one, the most that fit, with a
    /// short last row (6 → 3; 8 and 12 → 4; 7 → 4 where four fit, otherwise 3). Each tile is `tileWidth` wide, so
    /// the grid always spans the whole width. Windows: `RowFit.TileColumns`.
    public static func tileColumns(width: Double, count: Int, minTile: Double) -> Int {
        guard count > 2, width >= tileNarrow else { return max(1, min(2, count)) }
        var most = tileMostColumns
        while most > 2, minTile > 0, tileWidth(width: width, columns: most) < minTile { most -= 1 }
        guard most >= 3 else { return 2 }
        for columns in stride(from: most, through: 3, by: -1) where count % columns == 0 { return columns }
        return most
    }

    /// A tile's width with `columns` across `width`, `tileGap` between them.
    public static func tileWidth(width: Double, columns: Int) -> Double {
        max(0, (width - tileGap * Double(max(0, columns - 1))) / Double(max(1, columns)))
    }

    // Home's activity grid (WO-139)

    /// Between two squares of Home's activity grid, across and down.
    public static let activityGap: Double = 3
    /// The least square: the number of weeks is what fits the width at this size.
    public static let activityMinCell: Double = 11
    /// The largest square without a height to go by, where the width has room for it.
    public static let activityMaxCell: Double = 16
    /// The square a card tall enough for it asks for (WO-172); it then grows a little, until the grid reaches the right edge.
    public static let activityTallCell: Double = 18
    /// The largest square the grid asks for on its own (its ideal height): 3.19.0's largest, so a grid that only has
    /// its width to go by (stacked under the figures) is as it was, and the card never makes the row taller than it was.
    public static let activityIdealMaxCell: Double = 14
    /// The weekday labels' column, the gap after it included (`Space.xxl`).
    public static let activityLabelWidth: Double = 32

    /// How many weeks Home's activity grid shows and how big a square is (WO-139, WO-172), for the grid's `width` (weekday
    /// labels included) and `height` (the month row included; 0 or less when there's no height to go by), with the month
    /// row `monthRow` tall (its gap under it included).
    ///
    /// With a height, the height chooses the square: what it gives seven rows under the month row, `activityMinCell` to
    /// `activityTallCell`. Then as many weeks of it as fit the width, 4 to 53, and the square grows until the grid reaches
    /// the right edge, never past what the height gives: where it would, one more week is shown and the square shrinks to
    /// fit instead. Without a height the weeks come from the width alone, as many as fit at `activityMinCell`, and the
    /// square fills it, up to `activityMaxCell`. Windows: `RowFit.ActivityGrid`.
    public static func activityGrid(width: Double, height: Double, monthRow: Double) -> (weeks: Int, cell: Double) {
        let available = max(0, width - activityLabelWidth)
        guard height > 0, height.isFinite else {
            let weeks = activityWeeks(of: activityMinCell, in: available)
            return (weeks, max(activityMinCell, min(activityMaxCell, activityCell(weeks: weeks, in: available))))
        }
        let byHeight = (height - monthRow - 6 * activityGap) / 7
        let target = max(activityMinCell, min(activityTallCell, byHeight))
        var weeks = activityWeeks(of: target, in: available)
        if weeks < 53, activityCell(weeks: weeks, in: available) > byHeight,
           activityCell(weeks: weeks + 1, in: available) >= activityMinCell {
            weeks += 1
        }
        return (weeks, max(activityMinCell, min(byHeight, activityCell(weeks: weeks, in: available))))
    }

    /// As many weeks of squares of `cell` as fit `available`, 4 to 53.
    private static func activityWeeks(of cell: Double, in available: Double) -> Int {
        max(4, min(53, Int(((available + activityGap) / (cell + activityGap)).rounded(.down))))
    }

    /// The square with which `weeks` weeks fill `available`.
    private static func activityCell(weeks: Int, in available: Double) -> Double {
        (available - activityGap * Double(weeks - 1)) / Double(weeks)
    }

    /// The grid's height with squares of `cell`: the month row, seven rows and six gaps.
    public static func activityGridHeight(cell: Double, monthRow: Double) -> Double {
        monthRow + 7 * cell + 6 * activityGap
    }

    /// The height the grid asks for at `width` (WO-139): its squares as the width alone gives them, at most
    /// `activityIdealMaxCell`. The card's own height (the figures beside it) may then give it more.
    public static func activityIdealHeight(width: Double, monthRow: Double) -> Double {
        let cell = min(activityIdealMaxCell, activityGrid(width: width, height: 0, monthRow: monthRow).cell)
        return activityGridHeight(cell: cell, monthRow: monthRow)
    }

    /// A one-line row of the panel, whose name leads and whose state or key ends it, `gap` apart: how wide the name and what
    /// stands beside it (`beside`, 0 for nothing) may be in `room`. Both whole where all three fit. Else the end gives way
    /// first, down to two fifths of the row, and then the name: what's beside it is short and says where, and the tooltip has
    /// the whole name. The end takes what's left.
    public static func panelRow(room: Double, name: Double, beside: Double, end: Double,
                                gap: Double) -> (name: Double, beside: Double) {
        if name + beside + gap + end <= room { return (name: name, beside: beside) }
        let lead = max(room * 0.6, room - gap - end)
        let kept = min(beside, lead / 2)
        return (name: min(name, lead - kept), beside: kept)
    }

    private static func isBreakingSpace(_ value: UInt32) -> Bool {
        switch value {
        case 0x00A0, 0x2007, 0x202F: return false // no-break spaces ("0,14 $", "Note :")
        case 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x20, 0x85, 0x1680, 0x2000...0x200A, 0x2028, 0x2029, 0x205F, 0x3000: return true
        default: return false
        }
    }

    private static func breaksAfter(_ value: UInt32) -> Bool {
        value == 0x2D || value == 0x2F || value == 0x2010 || value == 0x2013
    }

    /// A Chinese, Japanese or Korean character (or a full-width form), which a line may break before or after.
    static func isIdeographic(_ value: UInt32) -> Bool {
        (0x2E80...0x9FFF).contains(value) || (0xAC00...0xD7AF).contains(value) || (0xF900...0xFAFF).contains(value)
            || (0xFF00...0xFFEF).contains(value) || (0x20000...0x3FFFF).contains(value)
    }
}
