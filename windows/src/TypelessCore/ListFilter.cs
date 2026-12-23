namespace TypelessCore;

/// <summary>
/// What a long list on a settings page shows while its search field holds text (WO-51: no list grows without bound; a
/// list past a few rows scrolls inside its panel and gets a field that finds a row). A row is kept when every word of
/// the query is somewhere in its text, in any order, ignoring case, accents and width, as the settings search
/// (<see cref="SettingsIndex"/>) compares them: "open ai" finds "OpenAI", "zhi" finds "智谱 Zhipu GLM", "cafe" finds
/// "Café". The same on macOS (<c>ListFilter</c>); both test suites read <c>testdata/list-filter-cases.json</c>.
/// </summary>
public static class ListFilter
{
    /// <summary>Whether <paramref name="text"/> holds every word of <paramref name="query"/>. An empty query (or one of spaces only) keeps every row.</summary>
    public static bool Matches(string text, string query) => Matches(text, Words(query));

    /// <summary>The query's words as they're compared, worked out once for a whole list (WO-190).</summary>
    private static List<string> Words(string query) =>
        query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Normalized).Where(w => w.Length > 0).ToList();

    private static bool Matches(string text, List<string> words) => words.Count == 0 || new Folded(text).Holds(words);

    /// <summary>
    /// A row's text as the query's words are compared with it, worked out once for a list that keeps its rows (WO-190):
    /// folding is most of a search's work, and it's the same at every keystroke.
    /// </summary>
    public sealed record Folded
    {
        private readonly string _text;
        /// <summary>Spaces in the text don't count, so "open ai" finds "OpenAI" and "lm studio" finds "LMStudio" too.</summary>
        private readonly string _joined;

        public Folded(string text)
        {
            _text = Normalized(text);
            _joined = _text.Replace(" ", "");
        }

        internal bool Holds(List<string> words) =>
            words.All(w => _text.Contains(w, StringComparison.Ordinal) || _joined.Contains(w, StringComparison.Ordinal));
    }

    /// <summary>The items whose text (<paramref name="key"/>) matches <paramref name="query"/>, in their order.</summary>
    public static List<T> Filter<T>(IEnumerable<T> items, string query, Func<T, string> key)
    {
        var words = Words(query);
        return words.Count == 0 ? items.ToList() : items.Where(item => Matches(key(item), words)).ToList();
    }

    /// <summary>The same for items that keep their text folded.</summary>
    public static List<T> Filter<T>(IEnumerable<T> items, string query, Func<T, Folded> folded)
    {
        var words = Words(query);
        return words.Count == 0 ? items.ToList() : items.Where(item => folded(item).Holds(words)).ToList();
    }

    /// <summary>Compatibility-decomposed, without accents, in lower case, white space as single spaces.</summary>
    internal static string Normalized(string text)
    {
        var decomposed = SettingsIndex.Normalized(text);
        var kept = new System.Text.StringBuilder(decomposed.Length);
        var lastWasSpace = false;
        foreach (var c in decomposed)
        {
            if (char.IsWhiteSpace(c))
            {
                if (!lastWasSpace) kept.Append(' ');
                lastWasSpace = true;
            }
            else
            {
                kept.Append(c);
                lastWasSpace = false;
            }
        }
        return kept.ToString();
    }
}
