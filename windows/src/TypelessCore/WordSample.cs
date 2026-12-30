namespace TypelessCore;

/// <summary>
/// What stands on Words' stage (4.0, WO-218): how words of the list are heard and what's written for them, up to three, or
/// with no misheard form in the list yet an example of the app's own. The same as macOS (<c>WordSample</c>), with shared cases
/// in <c>testdata/word-sample-cases.json</c>.
/// </summary>
/// <param name="Said">What was heard.</param>
/// <param name="Got">What's written.</param>
public sealed record WordSample(string Said, IReadOnlyList<WordSample.Run> Got)
{
    /// <summary>A piece of what's written; <paramref name="IsWord"/>: a word the list puts right, which is underlined.</summary>
    public readonly record struct Run(string Text, bool IsWord);

    /// <summary>At most this many words, each no longer than this (nor what was heard for it), so they stand on a line.</summary>
    internal const int Most = 3;
    internal const int Longest = 24;
    internal const string Separator = " · ";

    /// <summary>The sample for the page's rows, in their order: a pair says what it replaces, a learned word what it was last heard as.</summary>
    public static WordSample Of(IEnumerable<WordList.Row> rows)
    {
        var said = new List<string>();
        var got = new List<Run>();
        foreach (var row in rows)
        {
            if (said.Count == Most) break;
            var heard = row.Replaces ?? row.Learned?.HeardAs.LastOrDefault();
            if (row.IsMissing || string.IsNullOrEmpty(heard) || heard == row.Term || Length(heard) > Longest || Length(row.Term) > Longest) continue;
            if (got.Count > 0) got.Add(new Run(Separator, false));
            said.Add(heard);
            got.Add(new Run(row.Term, true));
        }
        return said.Count == 0 ? Example : new WordSample(string.Join(Separator, said), got);
    }

    /// <summary>
    /// The sample as one plain line (4.4, under Words' title): each heard form and its word, "story book → Storybook,
    /// type list → Typeless"; the app's example as its two words. macOS: <c>WordSample.line</c>.
    /// </summary>
    public string Line
    {
        get
        {
            if (Said == Example.Said) return L("克劳德 → Claude，get hub → GitHub", "cloud → Claude, get hub → GitHub");
            var heard = Said.Split(Separator);
            var words = Got.Where(run => run.IsWord).Select(run => run.Text).ToList();
            if (heard.Length != words.Count || Got.Count != 2 * words.Count - 1) return Said + " → " + string.Concat(Got.Select(run => run.Text));
            return string.Join(ListLine.ItemSeparator, heard.Zip(words, (h, w) => h + " → " + w));
        }
    }

    /// <summary>The app's own example, whose words are in the vocabulary a new user starts with.</summary>
    public static WordSample Example => new(L("让克劳德在 get hub 上开一个 PR", "ask cloud to open the pull request on get hub"),
        Marked(L("让 Claude 在 GitHub 上开一个 PR。", "Ask Claude to open the pull request on GitHub."), ["Claude", "GitHub"]));

    /// <summary><paramref name="text"/> cut into its runs, the first place of each of <paramref name="words"/> marked.</summary>
    internal static List<Run> Marked(string text, IReadOnlyList<string> words)
    {
        var places = words.Select(word => (At: text.IndexOf(word, StringComparison.Ordinal), word.Length)).Where(place => place.At >= 0)
            .OrderBy(place => place.At);
        var runs = new List<Run>();
        var from = 0;
        foreach (var (at, length) in places)
        {
            if (at < from) continue;
            if (at > from) runs.Add(new Run(text[from..at], false));
            runs.Add(new Run(text.Substring(at, length), true));
            from = at + length;
        }
        if (from < text.Length) runs.Add(new Run(text[from..], false));
        return runs;
    }

    private static int Length(string text) => new System.Globalization.StringInfo(text).LengthInTextElements;
}
