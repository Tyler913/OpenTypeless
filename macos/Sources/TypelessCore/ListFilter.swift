import Foundation

/// What a long list on a settings page shows while its search field holds text (WO-51: no list grows without bound; a
/// list past a few rows scrolls inside its panel and gets a field that finds a row). A row is kept when every word of
/// the query is somewhere in its text, in any order, ignoring case, accents and width, as the settings search
/// (`SettingsIndex`) compares them: "open ai" finds "OpenAI", "zhi" finds "智谱 Zhipu GLM", "cafe" finds "Café".
/// The same on Windows (`ListFilter`); both test suites read `testdata/list-filter-cases.json`.
public enum ListFilter {
    /// Whether `text` holds every word of `query`. An empty query (or one of spaces only) keeps every row.
    public static func matches(_ text: String, query: String) -> Bool {
        let words = query.split(whereSeparator: { $0.isWhitespace }).map { normalized(String($0)) }.filter { !$0.isEmpty }
        guard !words.isEmpty else { return true }
        let haystack = normalized(text)
        // Spaces in the text don't count, so "open ai" finds "OpenAI" and "lm studio" finds "LMStudio" too.
        let joined = haystack.replacingOccurrences(of: " ", with: "")
        return words.allSatisfy { haystack.contains($0) || joined.contains($0) }
    }

    /// The items whose text (`key`) matches `query`, in their order.
    public static func filter<Item>(_ items: [Item], query: String, key: (Item) -> String) -> [Item] {
        let trimmed = query.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return items }
        return items.filter { matches(key($0), query: trimmed) }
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
