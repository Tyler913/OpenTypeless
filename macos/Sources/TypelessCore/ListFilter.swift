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
    private static func words(of query: String) -> [String] {
        query.split(whereSeparator: { $0.isWhitespace }).map { normalized(String($0)) }.filter { !$0.isEmpty }
    }

    private static func matches(_ text: String, words: [String]) -> Bool {
        words.isEmpty || Folded(text).holds(words)
    }

    /// A row's text as the query's words are compared with it, worked out once for a list that keeps its rows (WO-190):
    /// folding is most of a search's work, and it's the same at every keystroke.
    public struct Folded: Equatable, Sendable {
        private let text: String
        /// Spaces in the text don't count, so "open ai" finds "OpenAI" and "lm studio" finds "LMStudio" too.
        private let joined: String

        public init(_ text: String) {
            self.text = ListFilter.normalized(text)
            joined = self.text.replacingOccurrences(of: " ", with: "")
        }

        fileprivate func holds(_ words: [String]) -> Bool {
            words.allSatisfy { text.contains($0) || joined.contains($0) }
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
