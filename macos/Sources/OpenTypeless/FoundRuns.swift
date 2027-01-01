// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

extension Text {
    /// A search's row with what was typed in it set heavier (`FoundText`), so it's plain why the row is there: `heavy` is
    /// the text's own font in semibold, and its colour stays as it is, never a mark. The text as it is where it doesn't
    /// hold `query`. `wordStarts` as `FoundText.range`. The settings search and the Scratchpad's; the same on Windows.
    init(_ text: String, found query: String, heavy: Font, wordStarts: Bool = false) {
        guard let range = FoundText.range(of: query, in: text, wordStarts: wordStarts) else {
            self.init(verbatim: text)
            return
        }
        var line = AttributedString(String(text[..<range.lowerBound]))
        var hit = AttributedString(String(text[range]))
        hit.font = heavy
        line.append(hit)
        line.append(AttributedString(String(text[range.upperBound...])))
        self.init(line)
    }
}
