import Foundation

/// A list beside what's chosen in it, for panes a width wide (WO-114, History's; 4.0: Modes' too, `ListDetail`): the list a
/// share of what the 16 between them leaves, within its `ListWidths`. Where the detail would get under `minimumDetail`, the
/// list narrows to `compactList`; where it still would (the window's minimum), the list and the detail share the page one at
/// a time, as Mail does at small widths: a row selected shows the detail at the panes' whole width with a back button. The
/// same as Windows (`ListDetailLayout`), with shared cases in `testdata/history-kind-cases.json` (History's) and
/// `testdata/page-frame-cases.json` (Modes').
public enum ListDetailLayout {
    public static let gap: Double = 16
    public static let compactList: Double = 220
    public static let minimumDetail: Double = 360

    /// How wide a page's list is: `share` of the panes, within `narrowest` and `widest`; `wide` in a wide window.
    public struct ListWidths: Equatable, Sendable {
        public let share: Double
        public let narrowest: Double
        public let widest: Double
        public let wide: Double

        public init(share: Double, narrowest: Double, widest: Double, wide: Double) {
            self.share = share
            self.narrowest = narrowest
            self.widest = widest
            self.wide = wide
        }
    }

    /// History's list: 36 %, within 240 and 320; 340 in a wide window (WO-99).
    public static let history = ListWidths(share: 0.36, narrowest: 240, widest: 320, wide: 340)
    /// Modes' list (4.0): names, a line and a key, so the stage beside it has room for its two sides as the window opens.
    public static let modes = ListWidths(share: 0, narrowest: 232, widest: 232, wide: 280)

    /// The list's width, and whether the two share the page one at a time (then the list's width is the panes' whole
    /// width), and whether the panes are compact: the list narrowed, or one at a time.
    public struct Panes: Equatable, Sendable {
        public let list: Double
        public let oneAtATime: Bool
        public let compact: Bool

        public init(list: Double, oneAtATime: Bool, compact: Bool) {
            self.list = list
            self.oneAtATime = oneAtATime
            self.compact = compact
        }
    }

    /// The panes for `width`, in a wide window or not.
    public static func panes(width: Double, wide: Bool, list widths: ListWidths = history) -> Panes {
        if wide { return Panes(list: widths.wide, oneAtATime: false, compact: false) }
        let list = min(widths.widest, max(widths.narrowest, ((width - gap) * widths.share).rounded()))
        if width - gap - list >= minimumDetail { return Panes(list: list, oneAtATime: false, compact: false) }
        if width - gap - compactList >= minimumDetail { return Panes(list: compactList, oneAtATime: false, compact: true) }
        return Panes(list: max(0, width), oneAtATime: true, compact: true)
    }
}

/// The stage's two sides (4.0, `Stage`): what's said on the left, two fifths, and what's written on the right, `gap` apart,
/// in a card at least `sideBySideFrom` wide; under that what's said stands over what's written, each as wide as the card's
/// inside. The same as Windows (`StageLayout`), with shared cases in `testdata/page-frame-cases.json`.
public enum StageLayout {
    /// The narrowest card with two sides: it has them beside Modes' list as the window opens, not at the window's minimum.
    public static let sideBySideFrom: Double = 600
    /// How far the card's content is set in from its sides (`Sheet.panelInset`).
    public static let inset: Double = 20
    public static let gap: Double = 32
    public static let saidShare = 0.4

    public struct Sides: Equatable, Sendable {
        public let said: Double
        public let got: Double
        public let sideBySide: Bool

        public init(said: Double, got: Double, sideBySide: Bool) {
            self.said = said
            self.got = got
            self.sideBySide = sideBySide
        }
    }

    /// The sides inside a card whose content is `content` wide (the card less `inset` on both sides).
    public static func sides(content: Double) -> Sides {
        guard content + 2 * inset >= sideBySideFrom else { return Sides(said: content, got: content, sideBySide: false) }
        let said = ((content - gap) * saidShare).rounded()
        return Sides(said: said, got: content - gap - said, sideBySide: true)
    }
}

/// Which rows of a "How it runs" card share a line (4.0, `RunsCard`): two and two in a card at least
/// `StageLayout.sideBySideFrom` wide, a row marked wide on a line of its own; under that each has its own. A row left without
/// a second one takes the whole line. The same as Windows (`RunsLayout`), with shared cases in
/// `testdata/page-frame-cases.json`.
public enum RunsLayout {
    /// The lines, each one or two of the rows' indices, for rows that are wide or not in a card whose content is `content`
    /// wide.
    public static func lines(wide: [Bool], content: Double) -> [[Int]] {
        let paired = content + 2 * StageLayout.inset >= StageLayout.sideBySideFrom
        var lines: [[Int]] = []
        var index = 0
        while index < wide.count {
            if paired, !wide[index], index + 1 < wide.count, !wide[index + 1] {
                lines.append([index, index + 1])
                index += 2
            } else {
                lines.append([index])
                index += 1
            }
        }
        return lines
    }
}
