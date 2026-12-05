import Testing
@testable import TypelessCore

/// The widths the resizable windows give their parts at the minimum, default and wide sizes (WO-11, docs/DESIGN.md
/// "Window sizes"). The Windows app uses the same numbers.
@Suite struct WindowLayoutTests {
    @Test func historyListIsAThirdOfTheCardBetween240And340() {
        #expect(WindowLayout.historyListWidth(cardWidth: 560) == 240)  // the minimum window
        #expect(WindowLayout.historyListWidth(cardWidth: 675) == 240)  // the default window
        #expect(WindowLayout.historyListWidth(cardWidth: 900) == 288)
        #expect(WindowLayout.historyListWidth(cardWidth: 1316) == 340) // 1600 wide
    }

    @Test func scratchpadTextColumnIsCentredAndCappedAt720() {
        let column = WindowLayout.scratchpadColumn
        #expect(column == 720)
        // Narrower than the column: the pane's own margin.
        #expect(WindowLayout.centringInset(paneWidth: 560, column: column, minimum: 14) == 14)
        #expect(WindowLayout.centringInset(paneWidth: 748, column: column, minimum: 14) == 14)
        // Wider: the text is 720 wide whatever the pane, with the same margin on both sides.
        for pane in [800.0, 1379, 2000] {
            let inset = WindowLayout.centringInset(paneWidth: pane, column: column, minimum: 14)
            #expect(pane - 2 * inset == column)
        }
    }

    @Test func fieldsGiveBackWhatThePageLosesBelowItsDefaultWidth() {
        // The model ID field: 270 at the default page width and wider, 180 at the least.
        #expect(WindowLayout.fieldWidth(pageWidth: 739, minimum: 180, maximum: 270) == 270)
        #expect(WindowLayout.fieldWidth(pageWidth: 1379, minimum: 180, maximum: 270) == 270)
        #expect(WindowLayout.fieldWidth(pageWidth: 700, minimum: 180, maximum: 270) == 231)
        #expect(WindowLayout.fieldWidth(pageWidth: 639, minimum: 180, maximum: 270) == 180)
        // The other translation language: 180 down to 140.
        #expect(WindowLayout.fieldWidth(pageWidth: 739, minimum: 140, maximum: 180) == 180)
        #expect(WindowLayout.fieldWidth(pageWidth: 639, minimum: 140, maximum: 180) == 140)
    }

    @Test func readingWidthIs680() {
        #expect(WindowLayout.readingWidth == 680)
    }
}
