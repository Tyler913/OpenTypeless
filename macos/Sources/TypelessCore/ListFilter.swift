import Foundation

/// What a long list on a settings page shows while its search field holds text (WO-51: no list grows without bound; a
/// list past a few rows scrolls inside its panel and gets a field that finds a row). A row is kept when every word of
/// the query is somewhere in its text, in any order, ignoring case, accents and width, as the settings search
/// (`SettingsIndex`) compares them: "open ai" finds "OpenAI", "zhi" finds "智谱 Zhipu GLM", "cafe" finds "Café".
/// The same on Windows (`ListFilter`); both test suites read `testdata/list-filter-cases.json`.
public enum ListFilter {
    /// Whether `text` holds every word of `query`. An empty query (or one of spaces only) keeps every row.
    public static func matches(_ text: String, query: String) -> Bool {
        matches(text, words: words(of: query))
    }

    /// The query's words as they're compared, worked out once for a whole list (WO-190).
    private static func words(of query: String) -> [[UInt8]] {
        query.split(whereSeparator: { $0.isWhitespace }).map { Array(normalized(String($0)).utf8) }.filter { !$0.isEmpty }
    }

    private static func matches(_ text: String, words: [[UInt8]]) -> Bool {
        words.isEmpty || Folded(text).holds(words)
    }

    /// A row's text as the query's words are compared with it, worked out once for a list that keeps its rows (WO-190):
    /// folding is most of a search's work, and it's the same at every keystroke. As bytes (4.0), compared one by one as Windows
    /// compares them: `String.contains` works out each character's bounds, which over 1,000 words was most of a keystroke.
    public struct Folded: Equatable, Sendable {
        private let text: [UInt8]
        /// Spaces in the text don't count, so "open ai" finds "OpenAI" and "lm studio" finds "LMStudio" too. Nil for a text
        /// with none.
        private let joined: [UInt8]?

        public init(_ text: String) {
            let folded = Array(ListFilter.normalized(text).utf8)
            let space = UInt8(ascii: " ")
            self.text = folded
            joined = folded.contains(space) ? folded.filter { $0 != space } : nil
        }

        fileprivate func holds(_ words: [[UInt8]]) -> Bool {
            words.allSatisfy { word in
                Folded.find(word, in: text) || (joined.map { Folded.find(word, in: $0) } ?? false)
            }
        }

        /// Whether `word`, which isn't empty, is somewhere in `text`.
        private static func find(_ word: [UInt8], in text: [UInt8]) -> Bool {
            guard text.count >= word.count else { return false }
            return text.withUnsafeBufferPointer { text in
                word.withUnsafeBufferPointer { word in
                    for start in 0...(text.count - word.count) where text[start] == word[0] {
                        var length = 1
                        while length < word.count, text[start + length] == word[length] { length += 1 }
                        if length == word.count { return true }
                    }
                    return false
                }
            }
        }
    }

    /// The items whose text (`key`) matches `query`, in their order.
    public static func filter<Item>(_ items: [Item], query: String, key: (Item) -> String) -> [Item] {
        let words = words(of: query)
        guard !words.isEmpty else { return items }
        return items.filter { matches(key($0), words: words) }
    }

    /// The same for items that keep their text folded.
    public static func filter<Item>(_ items: [Item], query: String, folded: (Item) -> Folded) -> [Item] {
        let words = words(of: query)
        guard !words.isEmpty else { return items }
        return items.filter { folded($0).holds(words) }
    }

    /// Compatibility-decomposed, without accents, in lower case, white space as single spaces.
    static func normalized(_ text: String) -> String {
        var scalars = String.UnicodeScalarView()
        var lastWasSpace = false
        for scalar in SettingsIndex.normalized(text) {
            if scalar.properties.isWhitespace {
                if !lastWasSpace { scalars.append(" ") }
                lastWasSpace = true
            } else {
                scalars.append(scalar)
                lastWasSpace = false
            }
        }
        return String(scalars)
    }
}
