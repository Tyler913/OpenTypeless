using System.Globalization;
using System.Text;

namespace TypelessCore;

/// <summary>
/// Where what was typed in a search stands in a text that's shown, so the list can say why the row is there by setting
/// those letters heavier. Compared as the searches compare (no case, no accents, full width as half width, white space as
/// single spaces), and always whole characters: "cafe" finds all of "Café". The same on macOS;
/// <c>testdata/found-text-cases.json</c> holds the cases.
/// </summary>
public static class FoundText
{
    /// <summary>
    /// The first place <paramref name="text"/> holds <paramref name="query"/>, in UTF-16 units; null where it doesn't, as in
    /// a row found by another word. <paramref name="wordStarts"/>: only at the start of a word, unless the query has Chinese,
    /// Japanese or Korean in it, as the settings search matches (<see cref="SettingsIndex"/>).
    /// </summary>
    public static (int Start, int Length)? In(string text, string query, bool wordStarts = false)
    {
        var needle = Folded(query.Trim(), out _);
        if (needle.Length == 0) return null;
        var folded = Folded(text, out var origins);
        var anywhere = !wordStarts || needle.Any(SettingsIndex.IsCjk);
        for (var at = folded.IndexOf(needle, StringComparison.Ordinal); at >= 0; at = folded.IndexOf(needle, at + 1, StringComparison.Ordinal))
        {
            if (!anywhere && at > 0 && SettingsIndex.IsWordCharacter(folded[at - 1])) continue;
            var start = origins[at].Start;
            return (start, origins[at + needle.Length - 1].End - start);
        }
        return null;
    }

    /// <summary><paramref name="text"/> as it's compared, and for each of its characters the one in the text it comes from.</summary>
    private static string Folded(string text, out List<(int Start, int End)> origins)
    {
        var folded = new StringBuilder(text.Length);
        origins = new List<(int Start, int End)>(text.Length);
        var starts = StringInfo.ParseCombiningCharacters(text);
        for (var i = 0; i < starts.Length; i++)
        {
            var end = i + 1 < starts.Length ? starts[i + 1] : text.Length;
            var character = text[starts[i]..end];
            // Rune by rune: half a surrogate pair, which a text box can hold for a moment, becomes U+FFFD; folding throws on one.
            var plain = SettingsIndex.Normalized(string.Concat(text[starts[i]..end].EnumerateRunes()));
            foreach (var c in plain)
            {
                var space = char.IsWhiteSpace(c);
                if (space && folded.Length > 0 && folded[^1] == ' ') continue;
                folded.Append(space ? ' ' : c);
                origins.Add((starts[i], end));
            }
        }
        return folded.ToString();
    }
}
