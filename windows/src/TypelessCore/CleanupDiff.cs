using System.Text;

namespace TypelessCore;

/// <summary>
/// What clean-up changed: the transcript as spoken against the cleaned-up text, token by token, for History's
/// "What clean-up changed". Tokens are whitespace runs, single Chinese characters and kana (as <see cref="WordCount"/>
/// counts them), words (letters, marks and digits, with ' ’ - inside them) and any other single character. The tokens
/// both texts start and end with are left out of the table, and the rest is a longest common subsequence, so a small
/// fix to a long dictation stays cheap. Two whitespace runs always count as the same token: a line break the clean-up
/// put in for a list isn't a change of words.
/// The macOS twin (macos/Sources/TypelessCore/CleanupDiff.swift) is the same code line by line; both run
/// testdata/cleanup-diff-cases.json.
/// </summary>
public static class CleanupDiff
{
    public enum Kind { Same, Removed, Added }

    /// <summary>A run of text that both have (<see cref="Kind.Same"/>), only the transcript has, or only the cleaned-up text has.</summary>
    public readonly record struct Segment(Kind Kind, string Text);

    /// <summary>The largest table the comparison builds (cells, after the shared start and end are left out): about 8 MB.</summary>
    public const long MaxCells = 2_000_000;

    /// <summary>
    /// The segments that turn <paramref name="raw"/> into <paramref name="cleaned"/>: the non-removed texts joined are
    /// <paramref name="cleaned"/> exactly, and the non-added ones are <paramref name="raw"/> but for whitespace. Null when
    /// the texts differ over too long a stretch to compare (<see cref="MaxCells"/>). With <paramref name="ignoringCase"/>,
    /// a word that only changed its capitals ("so" → "So") is the same word, shown as the cleaned-up text has it (the
    /// strength samples; History shows a capital as a change).
    /// </summary>
    public static List<Segment>? Diff(string raw, string cleaned, bool ignoringCase = false)
    {
        var a = Tokens(raw);
        var b = Tokens(cleaned);
        // Each distinct token as a number, every whitespace run as 0, so comparing tokens is comparing numbers.
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        var x = Ids(a, ids, ignoringCase);
        var y = Ids(b, ids, ignoringCase);
        int n = a.Count, m = b.Count;
        var start = 0;
        while (start < n && start < m && x[start] == y[start]) start++;
        var end = 0;
        while (end < n - start && end < m - start && x[n - 1 - end] == y[m - 1 - end]) end++;
        int rows = n - start - end, columns = m - start - end;
        if ((long)rows * columns > MaxCells) return null;

        var segments = new List<Segment>(rows + columns + 2);
        // The shared start and end take their text from the cleaned-up side (they differ at most in whitespace).
        for (var k = 0; k < start; k++) segments.Add(new Segment(Kind.Same, b[k]));
        // lcs[i, j]: the longest common subsequence of the middles' suffixes from i and j.
        var width = columns + 1;
        var lcs = new int[(rows + 1) * width];
        for (var i = rows - 1; i >= 0; i--)
        {
            for (var j = columns - 1; j >= 0; j--)
            {
                lcs[i * width + j] = x[start + i] == y[start + j]
                    ? lcs[(i + 1) * width + j + 1] + 1
                    : Math.Max(lcs[(i + 1) * width + j], lcs[i * width + j + 1]);
            }
        }
        int p = 0, q = 0;
        while (p < rows && q < columns)
        {
            if (x[start + p] == y[start + q])
            {
                segments.Add(new Segment(Kind.Same, b[start + q]));
                p++;
                q++;
            }
            else if (lcs[(p + 1) * width + q] >= lcs[p * width + q + 1])
            {
                segments.Add(new Segment(Kind.Removed, a[start + p]));
                p++;
            }
            else
            {
                segments.Add(new Segment(Kind.Added, b[start + q]));
                q++;
            }
        }
        for (; p < rows; p++) segments.Add(new Segment(Kind.Removed, a[start + p]));
        for (; q < columns; q++) segments.Add(new Segment(Kind.Added, b[start + q]));
        for (var k = m - end; k < m; k++) segments.Add(new Segment(Kind.Same, b[k]));
        return Tidy(Merge(segments));
    }

    /// <summary>
    /// The words clean-up removed and added, counted as <see cref="WordCount"/> counts them (a Chinese character or kana
    /// is a word), for "Removed 4 words · added 1". A word that only changed its capitals or how its accents are encoded
    /// within one change ("hello" → "Hello") is neither: that's the "only punctuation and capitals" case.
    /// </summary>
    public static (int RemovedWords, int AddedWords) Summary(IReadOnlyList<Segment> segments)
    {
        int removed = 0, added = 0;
        var index = 0;
        while (index < segments.Count)
        {
            if (segments[index].Kind == Kind.Same)
            {
                index++;
                continue;
            }
            // One change: the removed and added segments between two unchanged ones.
            var removedText = new StringBuilder();
            var addedText = new StringBuilder();
            for (; index < segments.Count && segments[index].Kind != Kind.Same; index++)
            {
                (segments[index].Kind == Kind.Removed ? removedText : addedText).Append(segments[index].Text);
            }
            var matched = MatchedWords(removedText.ToString(), addedText.ToString());
            removed += Math.Max(0, WordCount.Count(removedText.ToString()) - matched);
            added += Math.Max(0, WordCount.Count(addedText.ToString()) - matched);
        }
        return (removed, added);
    }

    /// <summary>How many words of <paramref name="removed"/> come back in <paramref name="added"/> but for capitals and accent encoding.</summary>
    private static int MatchedWords(string removed, string added)
    {
        if (removed.Length == 0 || added.Length == 0) return 0;
        var left = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var key in WordKeys(removed)) left[key] = left.GetValueOrDefault(key) + 1;
        var matched = 0;
        foreach (var key in WordKeys(added))
        {
            if (left.GetValueOrDefault(key) is > 0 and var count)
            {
                left[key] = count - 1;
                matched++;
            }
        }
        return matched;
    }

    /// <summary>The word tokens of <paramref name="text"/>, composed (NFC) and in lower case, scalar by scalar.</summary>
    private static IEnumerable<string> WordKeys(string text)
    {
        foreach (var token in Tokens(text))
        {
            var first = token.EnumerateRunes().First();
            if (!WordCount.IsCjkWordCharacter(first.Value) && !IsWordScalar(first)) continue;
            yield return LowerKey(token);
        }
    }

    /// <summary>A token composed (NFC) and in lower case, scalar by scalar.</summary>
    private static string LowerKey(string token)
    {
        var key = new StringBuilder();
        foreach (var scalar in token.Normalize(NormalizationForm.FormC).EnumerateRunes())
        {
            // Unicode's full lower-case mapping, as Swift's: only İ differs from the simple one.
            if (scalar.Value == 0x130) key.Append("i̇");
            else key.Append(Rune.ToLowerInvariant(scalar).ToString());
        }
        return key.ToString();
    }

    /// <summary>The most words "Removed: …" and "Added: …" each list before an ellipsis, so a rewrite isn't read out twice.</summary>
    public const int SpokenWordCap = 12;

    /// <summary>
    /// What clean-up changed, for the ear: the cleaned-up text, then the words it removed and the words it added, as
    /// "I think we should go. Removed: Um, so, uh." The strike-through is visual only, so this is the Changes view's
    /// accessible name. <paramref name="removed"/> and <paramref name="added"/> turn a list ("um, uh") into a translated
    /// sentence; <paramref name="separator"/> joins the words. Words are listed in order, Chinese characters and kana in a
    /// row as one; a word that only changed its capitals or accent encoding within one change isn't listed (as
    /// <see cref="Summary"/> doesn't count it); each list stops at <see cref="SpokenWordCap"/> words and an ellipsis.
    /// </summary>
    public static string SpokenSummary(IReadOnlyList<Segment> segments, Func<string, string> removed, Func<string, string> added,
                                       string separator = ", ")
    {
        var removedWords = new List<string>();
        var addedWords = new List<string>();
        var index = 0;
        while (index < segments.Count)
        {
            if (segments[index].Kind == Kind.Same)
            {
                index++;
                continue;
            }
            // One change: the removed and added segments between two unchanged ones.
            var removedText = new StringBuilder();
            var addedText = new StringBuilder();
            for (; index < segments.Count && segments[index].Kind != Kind.Same; index++)
            {
                (segments[index].Kind == Kind.Removed ? removedText : addedText).Append(segments[index].Text);
            }
            var left = SpokenWords(removedText.ToString());
            var right = SpokenWords(addedText.ToString());
            var keys = left.Select(SpokenKey).ToList();
            var kept = new List<string>();
            foreach (var word in right)
            {
                var match = keys.IndexOf(SpokenKey(word));
                if (match >= 0)
                {
                    keys.RemoveAt(match);
                    left.RemoveAt(match);
                }
                else
                {
                    kept.Add(word);
                }
            }
            removedWords.AddRange(left);
            addedWords.AddRange(kept);
        }
        var text = string.Concat(segments.Where(s => s.Kind != Kind.Removed).Select(s => s.Text));
        var parts = new List<string>();
        var trimmed = text.Trim();
        if (trimmed.Length > 0) parts.Add(trimmed);
        if (removedWords.Count > 0) parts.Add(removed(SpokenList(removedWords, separator)));
        if (addedWords.Count > 0) parts.Add(added(SpokenList(addedWords, separator)));
        return string.Join(" ", parts);
    }

    /// <summary>The words of <paramref name="text"/> in order, Chinese characters and kana next to each other as one ("那个嗯").</summary>
    internal static List<string> SpokenWords(string text)
    {
        var words = new List<string>();
        var joinsLast = false;
        foreach (var token in Tokens(text))
        {
            if (token.Length == 0) continue;
            var first = token.EnumerateRunes().First();
            var cjk = WordCount.IsCjkWordCharacter(first.Value);
            if (!cjk && !IsWordScalar(first))
            {
                joinsLast = false;
                continue;
            }
            if (cjk && joinsLast) words[^1] += token;
            else words.Add(token);
            joinsLast = cjk;
        }
        return words;
    }

    /// <summary>A word for matching, as <see cref="MatchedWords"/> matches: composed, lower case, a Chinese run character by character.</summary>
    private static string SpokenKey(string word) => string.Join("\0", WordKeys(word));

    private static string SpokenList(List<string> words, string separator) =>
        words.Count <= SpokenWordCap
            ? string.Join(separator, words)
            : string.Join(separator, words.Take(SpokenWordCap).Append("…"));

    /// <summary>Whether anything but whitespace differs, so there's something to show.</summary>
    public static bool HasChanges(IReadOnlyList<Segment> segments) => segments.Any(s => s.Kind != Kind.Same);

    /// <summary>
    /// The texts as tokens, in order: a whitespace run, a Chinese character or kana, a word (letters, marks and digits,
    /// with ' ’ - between two of them), or any other single character.
    /// </summary>
    internal static List<string> Tokens(string text)
    {
        var scalars = text.EnumerateRunes().ToArray();
        var tokens = new List<string>();
        var builder = new StringBuilder();
        var index = 0;
        while (index < scalars.Length)
        {
            var scalar = scalars[index];
            builder.Clear();
            if (Rune.IsWhiteSpace(scalar))
            {
                while (index < scalars.Length && Rune.IsWhiteSpace(scalars[index]))
                {
                    builder.Append(scalars[index].ToString());
                    index++;
                }
            }
            else if (WordCount.IsCjkWordCharacter(scalar.Value))
            {
                builder.Append(scalar.ToString());
                index++;
            }
            else if (IsWordScalar(scalar))
            {
                while (index < scalars.Length)
                {
                    var current = scalars[index];
                    if (IsWordScalar(current))
                    {
                        builder.Append(current.ToString());
                        index++;
                    }
                    else if (IsJoiner(current) && index + 1 < scalars.Length && IsWordScalar(scalars[index + 1]))
                    {
                        // Inside a word: "don't", "it’s", "e-mail".
                        builder.Append(current.ToString());
                        index++;
                    }
                    else
                    {
                        break;
                    }
                }
            }
            else
            {
                builder.Append(scalar.ToString());
                index++;
            }
            tokens.Add(builder.ToString());
        }
        return tokens;
    }

    /// <summary>A letter, mark or digit that isn't a Chinese character or kana (those are tokens of their own).</summary>
    private static bool IsWordScalar(Rune scalar) =>
        !WordCount.IsCjkWordCharacter(scalar.Value) && WordCount.IsWordCharacter(scalar.Value);

    private static bool IsJoiner(Rune scalar) => scalar.Value is '\'' or '’' or '-';

    private static bool IsWhitespace(string token) => token.Length > 0 && token.EnumerateRunes().All(Rune.IsWhiteSpace);

    private static int[] Ids(List<string> tokens, Dictionary<string, int> ids, bool ignoringCase)
    {
        var result = new int[tokens.Count];
        for (var i = 0; i < tokens.Count; i++)
        {
            if (IsWhitespace(tokens[i])) continue;
            var key = ignoringCase ? LowerKey(tokens[i]) : tokens[i];
            if (!ids.TryGetValue(key, out var id))
            {
                id = ids.Count + 1;
                ids[key] = id;
            }
            result[i] = id;
        }
        return result;
    }

    /// <summary>Joins neighbours of the same kind.</summary>
    private static List<Segment> Merge(List<Segment> segments)
    {
        var result = new List<Segment>(segments.Count);
        var builder = new StringBuilder();
        foreach (var segment in segments)
        {
            if (segment.Text.Length == 0) continue;
            if (result.Count > 0 && result[^1].Kind == segment.Kind)
            {
                builder.Clear().Append(result[^1].Text).Append(segment.Text);
                result[^1] = segment with { Text = builder.ToString() };
            }
            else
            {
                result.Add(segment);
            }
        }
        return result;
    }

    /// <summary>
    /// Whitespace alone isn't shown as a change: added whitespace becomes the same as around it, and removed whitespace
    /// is left out, so what isn't struck through reads exactly as the cleaned-up text, without struck-out spaces.
    /// </summary>
    private static List<Segment> Tidy(List<Segment> segments)
    {
        var tidied = new List<Segment>(segments.Count);
        foreach (var segment in segments)
        {
            if (segment.Kind == Kind.Same || !IsWhitespace(segment.Text)) tidied.Add(segment);
            else if (segment.Kind == Kind.Added) tidied.Add(segment with { Kind = Kind.Same });
        }
        return Merge(tidied);
    }
}
