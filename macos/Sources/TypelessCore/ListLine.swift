import Foundation

/// A dictation on one line for a list of them (WO-39, WO-52): Home's Recent, the menu-bar panel's Recent and History's
/// entries all read it the same way. Its lines are joined by " · " and a list's bullets dropped, so a dictated list reads
/// as its items rather than "… - Update the changelog - Tag the build". The same on Windows (`ListLine`); both test
/// suites read `testdata/list-line-cases.json`.
public enum ListLine {
    /// The separator between a dictation's lines, and between a caption's items.
    public static let separator = " · "

    /// `text` on one line: each line trimmed, a leading "- ", "• " or "* " dropped, empty lines left out.
    public static func of(_ text: String) -> String {
        text.split(whereSeparator: \.isNewline)
            .map { line -> String in
                var item = line.trimmingCharacters(in: .whitespaces)
                for bullet in ["- ", "• ", "* "] where item.hasPrefix(bullet) {
                    item = String(item.dropFirst(bullet.count))
                }
                return item
            }
            .filter { !$0.isEmpty }
            .joined(separator: separator)
    }

    /// A caption of items joined by " · " ("Speech $0.19 · Clean-up $0.10") that wraps only after a separator, never
    /// inside an item, so a caption with too little room breaks into "Speech $0.19 ·" and "Clean-up $0.10" rather than
    /// "Clean-" and "up $0.10" or an ellipsis (WO-52). Spaces in an item become no-break spaces, a hyphen is followed by
    /// a word joiner, and the "·" stays at the end of the line before it.
    public static func wrappingBetweenItems(_ caption: String) -> String {
        caption.components(separatedBy: separator)
            .map { $0.replacingOccurrences(of: " ", with: "\u{00A0}").replacingOccurrences(of: "-", with: "-\u{2060}") }
            .joined(separator: "\u{00A0}· ")
    }
}
