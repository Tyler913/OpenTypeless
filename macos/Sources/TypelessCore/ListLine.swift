import Foundation

/// A dictation on one line for a list of them (WO-39, WO-52): Home's Recent, the menu-bar panel's Recent and History's
/// entries all read it the same way. Its lines are joined by " · " (a space after a comma or a colon, WO-143) and a list's bullets dropped, so a dictated list reads
/// as its items rather than "… - Update the changelog - Tag the build". The same on Windows (`ListLine`); both test
/// suites read `testdata/list-line-cases.json`.
public enum ListLine {
    /// The separator between a dictation's lines, and between a caption's items.
    public static let separator = " · "

    /// `text` on one line: each line trimmed, a leading "- ", "• " or "* " dropped, empty lines left out. A line that
    /// ends in a comma, a colon or a semicolon runs on into the next one, so a greeting reads "Hi Dana, Thanks for the
    /// draft." and a list's lead-in "for the release: Update the changelog" rather than "Hi Dana, · Thanks" (WO-143):
    /// one space after `,` `:` `;`, none after `，` `：` `；`. Every other join is " · ".
    public static func of(_ text: String) -> String {
        let items = text.split(whereSeparator: \.isNewline)
            .map { line -> String in
                var item = line.trimmingCharacters(in: .whitespaces)
                for bullet in ["- ", "• ", "* "] where item.hasPrefix(bullet) {
                    item = String(item.dropFirst(bullet.count))
                }
                return item
            }
            .filter { !$0.isEmpty }
        var result = ""
        for item in items {
            if let last = result.last {
                result += join(after: last)
            }
            result += item
        }
        return result
    }

    /// How much of a dictation a list's entry is made of (WO-197), in code points: many times what its two lines hold.
    public static let startLength = 400

    /// The start of `text` on one line (`of`), for an entry that shows two lines of it however long it is: a list of long
    /// dictations then costs no more than one of short ones.
    public static func start(of text: String) -> String {
        let scalars = text.unicodeScalars
        guard let end = scalars.index(scalars.startIndex, offsetBy: startLength, limitedBy: scalars.endIndex),
              end < scalars.endIndex else { return of(text) }
        return of(String(scalars[..<end]))
    }

    /// The join after a line that ends in `last`: a space after a Latin comma, colon or semicolon, nothing after a
    /// full-width one, otherwise the separator.
    static func join(after last: Character) -> String {
        switch last {
        case ",", ":", ";": return " "
        case "\u{FF0C}", "\u{FF1A}", "\u{FF1B}": return ""
        default: return separator
        }
    }

    /// The joins a caption's or a hint's items may have: ", " (4.4, `itemSeparator`), "，" and "、" in Chinese and
    /// Japanese, and the older " · ".
    public static let itemSeparators = [" · ", ", ", "\u{FF0C}", "\u{3001}"]

    /// The join between a caption's items in the UI language (4.4: a comma, not " · ").
    public static var itemSeparator: String { L("，", ", ") }

    /// `text`'s items and the joins between them (`itemSeparators`), in order: one join fewer than items.
    static func items(_ text: String) -> (items: [String], joins: [String]) {
        var items: [String] = []
        var joins: [String] = []
        var rest = Substring(text)
        while let hit = itemSeparators
            .compactMap({ join in rest.range(of: join).map { (join, $0) } })
            .min(by: { $0.1.lowerBound < $1.1.lowerBound }) {
            items.append(String(rest[..<hit.1.lowerBound]))
            joins.append(hit.0)
            rest = rest[hit.1.upperBound...]
        }
        items.append(String(rest))
        return (items, joins)
    }

    /// `items` put back together, a line break allowed only after each join: " · " keeps its dot at the line's end.
    private static func joined(_ items: [String], _ joins: [String]) -> String {
        var result = items.first ?? ""
        for (index, join) in joins.enumerated() where index + 1 < items.count {
            result += (join == " · " ? "\u{00A0}· " : join) + items[index + 1]
        }
        return result
    }

    /// A caption of items joined by ", " ("Speech $0.19, Clean-up $0.10", or " · " and the CJK commas, `itemSeparators`)
    /// that wraps after a join or between an item's label and its amount, never inside a label or inside an amount, so a
    /// caption with too little room breaks into "Speech $0.19," and "Clean-up $0.10" (WO-52), or "Nettoyage" and
    /// "0,14 $US" in a narrow column, rather than "Clean-" and "up", "$U" and "S" or an ellipsis (WO-67). The words of an
    /// item are runs of amount words (with a digit or a currency sign: "0,14", "$US", "<$0.01") and runs of label words: a
    /// space inside a run becomes a no-break space, the one space between a label and an amount stays ordinary. A hyphen
    /// is followed by a word joiner, and a join stays at the end of the line before it.
    public static func wrappingBetweenItems(_ caption: String) -> String {
        let parts = items(caption)
        let wrapped = parts.items.map { item -> String in
            var result = ""
            var previous: Bool?
            for word in item.components(separatedBy: " ") {
                let amount = isAmount(word)
                if let previous {
                    result += previous == amount ? "\u{00A0}" : " "
                }
                result += word.replacingOccurrences(of: "-", with: "-\u{2060}")
                previous = amount
            }
            return result
        }
        return joined(wrapped, parts.joins)
    }

    /// How much of a line `onTwoLines` takes as one: about what the menu-bar panel's hold card has room for in a caption,
    /// in Latin letters (a Cyrillic one counts 1.25, a Chinese, Japanese or Korean one 2.2).
    public static let hintRoom: Double = 42

    /// A hint of two items ("Tap once for hands-free, Esc to cancel") for a place two lines tall (WO-182): it breaks
    /// only after its join, so its second line is the second item, not that item's last word. An item too long for one
    /// line keeps its ordinary spaces (a long chord in "Tap … to finish"), and so does a text of more items: two lines
    /// then still hold it. One item is left as it is.
    public static func onTwoLines(_ hint: String) -> String {
        let parts = items(hint)
        guard parts.items.count == 2, parts.items.allSatisfy({ hintWidth($0) + 2 <= hintRoom }) else { return hint }
        let kept = parts.items
            .map { $0.replacingOccurrences(of: " ", with: "\u{00A0}").replacingOccurrences(of: "-", with: "-\u{2060}") }
        return joined(kept, parts.joins)
    }

    private static func hintWidth(_ text: String) -> Double {
        text.unicodeScalars.reduce(0) { width, scalar in
            if RowFit.isIdeographic(scalar.value) { return width + 2.2 }
            return width + ((0x0400...0x052F).contains(scalar.value) ? 1.25 : 1)
        }
    }

    /// Whether a word is (part of) an amount: it has a decimal digit or a currency sign.
    static func isAmount(_ word: String) -> Bool {
        word.unicodeScalars.contains { scalar in
            let category = scalar.properties.generalCategory
            return category == .decimalNumber || category == .currencySymbol
        }
    }
}
