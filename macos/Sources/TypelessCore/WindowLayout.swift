import Foundation

/// How the resizable windows share their width (WO-11). The same numbers as the Windows app's, in points there DIP; the
/// minimum, default and wide sizes they are checked at are in docs/DESIGN.md, "Window sizes".
public enum WindowLayout {
    /// The Settings page's width at the window's default size: 960 less the 220 sidebar and its hairline.
    public static let defaultPageWidth: Double = 739

    /// History: the list takes 32 % of the card, never under 240 nor over 340; the detail takes the rest.
    public static func historyListWidth(cardWidth: Double) -> Double {
        min(max(cardWidth * 0.32, 240), 340)
    }

    /// The longest a line of reading text gets in History's detail, its padding included, from the pane's leading edge.
    public static let readingWidth: Double = 680

    /// The longest a line gets in the Scratchpad editor: its text column, centred in the pane.
    public static let scratchpadColumn: Double = 720

    /// The horizontal inset that centres a column of at most `column` in a pane `paneWidth` wide, never under `minimum`
    /// (the pane's own margin when it is narrower than the column).
    public static func centringInset(paneWidth: Double, column: Double, minimum: Double) -> Double {
        max(minimum, (paneWidth - column) / 2)
    }

    /// A text field beside a row's title: today's width (`maximum`) from the default page width up, and narrower by
    /// every point the page loses below it, down to `minimum`. The title keeps the room it has at the default size.
    public static func fieldWidth(pageWidth: Double, minimum: Double, maximum: Double) -> Double {
        min(max(maximum - (defaultPageWidth - pageWidth), minimum), maximum)
    }
}
