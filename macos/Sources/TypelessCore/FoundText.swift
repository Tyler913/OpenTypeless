import Foundation

/// Where what was typed in a search stands in a text that's shown, so the list can say why the row is there by setting
/// those letters heavier. Compared as the searches compare (no case, no accents, full width as half width, white space as
/// single spaces), and always whole characters: "cafe" finds all of "Café". The same on Windows;
/// `testdata/found-text-cases.json` holds the cases.
public enum FoundText {
    /// The first place `text` holds `query`; nil where it doesn't, as in a row found by another word. `wordStarts`: only at
    /// the start of a word, unless the query has Chinese, Japanese or Korean in it, as the settings search matches
    /// (`SettingsIndex`).
    public static func range(of query: String, in text: String, wordStarts: Bool = false) -> Range<String.Index>? {
        let needle = folded(query.trimmingCharacters(in: .whitespacesAndNewlines)).scalars
        guard !needle.isEmpty else { return nil }
        let (scalars, origins) = folded(text)
        guard scalars.count >= needle.count else { return nil }
        let anywhere = !wordStarts || needle.contains(where: SettingsIndex.isCJK)
        for start in 0...(scalars.count - needle.count) {
            if !anywhere, start > 0, SettingsIndex.isWordCharacter(scalars[start - 1]) { continue }
            let end = start + needle.count
            if scalars[start..<end].elementsEqual(needle) { return origins[start].lowerBound..<origins[end - 1].upperBound }
        }
        return nil
    }

    /// `text` as it's compared, and for each of its scalars the character in the text it comes from.
    private static func folded(_ text: String) -> (scalars: [Unicode.Scalar], origins: [Range<String.Index>]) {
        var scalars: [Unicode.Scalar] = []
        var origins: [Range<String.Index>] = []
        for index in text.indices {
            let character = index..<text.index(after: index)
            for scalar in SettingsIndex.normalized(String(text[character])) {
                let space = scalar.properties.isWhitespace
                if space, scalars.last == " " { continue }
                scalars.append(space ? " " : scalar)
                origins.append(character)
            }
        }
        return (scalars, origins)
    }
}
