using System.Text;

namespace TypelessCore;

/// <summary>
/// What clean-up changed: the transcript as spoken against the cleaned-up text, token by token, for History's
/// "What clean-up changed". Tokens are whitespace runs, single Chinese characters and kana (as <see cref="WordCount"/>
/// counts them), words (letters, marks and digits, with ' ’ - inside them) and any other single character. The tokens
/// both texts start and end with are left out, and the rest is a longest common subsequence, so a small fix to a long
/// dictation stays cheap, and a long rewrite is compared in parts in little memory (<see cref="TableCells"/>). Two
/// whitespace runs always count as the same token: a line break the clean-up put in for a list isn't a change of words.
/// The macOS twin (macos/Sources/TypelessCore/CleanupDiff.swift) is the same code line by line; both run
/// testdata/cleanup-diff-cases.json.
/// </summary>
public static class CleanupDiff
{
    public enum Kind { Same, Removed, Added }

    /// <summary>A run of text that both have (<see cref="Kind.Same"/>), only the transcript has, or only the cleaned-up text has.</summary>
    public readonly record struct Segment(Kind Kind, string Text);

    /// <summary>
    /// The largest table the comparison builds whole (cells, after the shared start and end are left out): about 8 MB.
    /// Texts that differ over more than this are split in half, again and again, until each part fits
    /// (<see cref="Align"/>), so the memory stays this table and two rows the length of the cleaned-up text.
    /// </summary>
    public const long TableCells = 2_000_000;

    /// <summary>
    /// The most cells compared (rows × columns, after the shared start and end are left out): two texts of 20,000
    /// Chinese characters each that differ throughout, about a second on a laptop, off the UI thread. Past it the texts
    /// differ over too long a stretch to be worth reading as changes, and the comparison stops before it starts.
    /// </summary>
    public const long MaxCells = 400_000_000;

    /// <summary>
    /// The segments that turn <paramref name="raw"/> into <paramref name="cleaned"/>: the non-removed texts joined are
    /// <paramref name="cleaned"/> exactly, and the non-added ones are <paramref name="raw"/> but for whitespace. Null when
    /// the texts differ over too long a stretch to compare (<see cref="MaxCells"/>). With <paramref name="ignoringCase"/>,
    /// a word that only changed its capitals ("so" → "So") is the same word, shown as the cleaned-up text has it (the
    /// strength samples; History shows a capital as a change).
    /// </summary>
    public static List<Segment>? Diff(string raw, string cleaned, bool ignoringCase = false) =>
        Diff(raw, cleaned, ignoringCase, TableCells);

    /// <summary><see cref="Diff(string, string, bool)"/> with the largest table built whole as given (the tests split smaller ones).</summary>
    internal static List<Segment>? Diff(string raw, string cleaned, bool ignoringCase, long tableCells)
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
        Align(a, b, x, y, start, start + rows, start, start + columns, tableCells, segments);
        for (var k = m - end; k < m; k++) segments.Add(new Segment(Kind.Same, b[k]));
        return Tidy(Merge(segments));
    }

    /// <summary>
    /// The changes between tokens <paramref name="i0"/>..<paramref name="i1"/> of the transcript and
    /// <paramref name="j0"/>..<paramref name="j1"/> of the cleaned-up text. A part that fits a table of
    /// <paramref name="tableCells"/> (or is one token long) is compared whole (<see cref="Table"/>); a larger one is split
    /// at its middle row where the two halves together keep the most tokens, the first such column, and each half is
    /// compared the same way (Hirschberg's split): about twice the work of the whole table, in two rows of memory.
    /// </summary>
    private static void Align(List<string> a, List<string> b, int[] x, int[] y, int i0, int i1, int j0, int j1,
                              long tableCells, List<Segment> segments)
    {
        if ((long)(i1 - i0) * (j1 - j0) <= tableCells || i1 - i0 < 2)
        {
            Table(a, b, x, y, i0, i1, j0, j1, segments);
            return;
        }
        var mid = i0 + (i1 - i0) / 2;
        var width = j1 - j0;
        // forward[j]: the longest common subsequence of the transcript's i0..mid and the cleaned-up text's j0..j0+j.
        var forward = new int[width + 1];
        for (var i = i0; i < mid; i++)
        {
            var diagonal = 0;
            for (var j = 1; j <= width; j++)
            {
                var above = forward[j];
                forward[j] = x[i] == y[j0 + j - 1] ? diagonal + 1 : Math.Max(above, forward[j - 1]);
                diagonal = above;
            }
        }
        // backward[j]: the longest common subsequence of the transcript's mid..i1 and the cleaned-up text's j0+j..j1.
        var backward = new int[width + 1];
        for (var i = i1 - 1; i >= mid; i--)
        {
            var diagonal = 0;
            for (var j = width - 1; j >= 0; j--)
            {
                var below = backward[j];
                backward[j] = x[i] == y[j0 + j] ? diagonal + 1 : Math.Max(below, backward[j + 1]);
                diagonal = below;
            }
        }
        // The first column keeps removals ahead of additions, as the table does when it can go either way.
        int split = 0, best = -1;
        for (var j = 0; j <= width; j++)
        {
            if (forward[j] + backward[j] > best)
            {
                best = forward[j] + backward[j];
                split = j;
            }
        }
        Align(a, b, x, y, i0, mid, j0, j0 + split, tableCells, segments);
        Align(a, b, x, y, mid, i1, j0 + split, j1, tableCells, segments);
    }

    /// <summary>The changes between two parts of the texts (as <see cref="Align"/>), from the whole table of the longest common subsequence.</summary>
    private static void Table(List<string> a, List<string> b, int[] x, int[] y, int i0, int i1, int j0, int j1,
                              List<Segment> segments)
    {
        int rows = i1 - i0, columns = j1 - j0;
        // lcs[i, j]: the longest common subsequence of the parts' suffixes from i and j.
        var width = columns + 1;
        var lcs = new int[(rows + 1) * width];
        for (var i = rows - 1; i >= 0; i--)
        {
            for (var j = columns - 1; j >= 0; j--)
            {
                lcs[i * width + j] = x[i0 + i] == y[j0 + j]
                    ? lcs[(i + 1) * width + j + 1] + 1
                    : Math.Max(lcs[(i + 1) * width + j], lcs[i * width + j + 1]);
            }
        }
        int p = 0, q = 0;
        while (p < rows && q < columns)
        {
            if (x[i0 + p] == y[j0 + q])
            {
                segments.Add(new Segment(Kind.Same, b[j0 + q]));
                p++;
                q++;
            }
            else if (lcs[(p + 1) * width + q] >= lcs[p * width + q + 1])
            {
                segments.Add(new Segment(Kind.Removed, a[i0 + p]));
                p++;
            }
            else
            {
                segments.Add(new Segment(Kind.Added, b[j0 + q]));
                q++;
            }
        }
        for (; p < rows; p++) segments.Add(new Segment(Kind.Removed, a[i0 + p]));
        for (; q < columns; q++) segments.Add(new Segment(Kind.Added, b[j0 + q]));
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
    /// A removed run split for drawing: the whitespace it starts and ends with, and what's struck between them
    /// ("um so " → "", "um so", " "), so a strike-through covers the words and stops before the space that separates
    /// them from the next word. Whitespace inside is struck with the words; a run of only whitespace is all
    /// <c>Lead</c>. Display only: the segments themselves are unchanged. The same on macOS.
    /// </summary>
    public static (string Lead, string Body, string Trail) StrikeParts(string text)
    {
        var start = 0;
        while (start < text.Length && char.IsWhiteSpace(text[start])) start++;
        if (start == text.Length) return (text, "", "");
        var end = text.Length;
        while (end > start && char.IsWhiteSpace(text[end - 1])) end--;
        return (text[..start], text[start..end], text[end..]);
    }

    /// <summary>
    /// <paramref name="raw"/> exactly as said, in runs, the words <paramref name="cleaned"/> drops marked struck (WO-180,
    /// Style's Before line): the whitespace between two struck words is struck with them, the whitespace round a struck run
    /// isn't. A word that only changed its capitals stays. The runs joined are <paramref name="raw"/>; one plain run when
    /// the texts can't be compared. The same on macOS, with shared cases in testdata/cleanup-diff-cases.json
    /// (<c>struck</c>).
    /// </summary>
    public static List<(string Text, bool IsStruck)> StruckRuns(string raw, string cleaned)
    {
        if (raw.Length == 0) return [];
        if (Diff(raw, cleaned, ignoringCase: true) is not { } segments) return [(raw, false)];
        // Whether each scalar of raw that isn't whitespace is struck: the non-added segments are raw but for whitespace.
        var flags = new List<bool>();
        foreach (var segment in segments)
        {
            if (segment.Kind == Kind.Added) continue;
            foreach (var rune in segment.Text.EnumerateRunes())
            {
                if (!Rune.IsWhiteSpace(rune)) flags.Add(segment.Kind == Kind.Removed);
            }
        }
        var runes = raw.EnumerateRunes().ToArray();
        if (flags.Count != runes.Count(rune => !Rune.IsWhiteSpace(rune))) return [(raw, false)];
        var runs = new List<(string Text, bool IsStruck)>();
        var text = new StringBuilder();
        var isStruck = false;
        var next = 0;
        foreach (var rune in runes)
        {
            var space = Rune.IsWhiteSpace(rune);
            var struck = space ? next > 0 && next < flags.Count && flags[next - 1] && flags[next] : flags[next];
            if (!space) next++;
            if (struck != isStruck && text.Length > 0)
            {
                runs.Add((text.ToString(), isStruck));
                text.Clear();
            }
            isStruck = struck;
            text.Append(rune.ToString());
        }
        runs.Add((text.ToString(), isStruck));
        return runs;
    }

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

    // MARK: Long dictations (WO-85)

    /// <summary>A dictation of more paragraphs than this (or more words than <see cref="LongWords"/>) shows only what changed.</summary>
    public const int LongParagraphs = 3;

    /// <summary>A dictation of more words than this (as <see cref="WordCount"/> counts them) shows only what changed.</summary>
    public const int LongWords = 400;

    /// <summary>
    /// A changed paragraph of more sentences than this shows only the sentences round its changes; a shorter one shows
    /// whole, as a paragraph reads best.
    /// </summary>
    public const int LongSentences = 8;

    /// <summary>
    /// Inside a long changed paragraph (<see cref="LongSentences"/>), a run of unchanged sentences collapses when it holds at least this many, after the
    /// one that follows a change (kept as context). A single sentence stays: its line would be as long as it.
    /// </summary>
    public const int CollapsedSentences = 2;

    /// <summary>
    /// A part of a long dictation's "What clean-up changed": a changed paragraph, or the part of one round its changes
    /// (<see cref="BlockKind.Changed"/>); the first sentence of the unchanged paragraph after a change
    /// (<see cref="BlockKind.Context"/>); or a run of unchanged paragraphs or sentences, as one quiet line that opens in
    /// place (<see cref="BlockKind.Collapsed"/>).
    /// </summary>
    public enum BlockKind { Changed, Context, Collapsed }

    /// <summary>
    /// One block. <c>Segments</c>: a changed block's segments, or a context block's sentence as one same segment.
    /// <c>Texts</c>: a collapsed block's paragraphs (or its sentences, as one text, when <c>Sentences</c>), to show when
    /// it's opened; <c>Count</c> how many paragraphs or sentences it holds. <c>FirstChange</c>: the number of a changed
    /// block's first change in the whole dictation (from 0), and <c>Changes</c> how many it holds.
    /// </summary>
    public sealed record Block(BlockKind Kind, IReadOnlyList<Segment> Segments, IReadOnlyList<string> Texts, int Count,
                               bool Sentences, int FirstChange, int Changes);

    /// <summary>
    /// A dictation's blocks, with how many changes there are (runs of removed and added segments between unchanged
    /// ones), in how many paragraphs, of how many, for "12 changes in 9 of 14 paragraphs". <c>IsLong</c>: more than
    /// <see cref="LongParagraphs"/> paragraphs or <see cref="LongWords"/> words, so History shows the blocks; a shorter
    /// one shows its segments whole, as before.
    /// </summary>
    public sealed record BlockList(IReadOnlyList<Block> Items, int Changes, int ChangedParagraphs, int Paragraphs, bool IsLong);

    /// <summary>
    /// The segments as blocks (WO-85). Paragraphs are parted by whitespace with a line break in it, in the unchanged
    /// text (the cleaned-up text's breaks; a break clean-up took out joins two). An unchanged paragraph run collapses
    /// into one block; after a change, the first sentence of the run's first paragraph goes before it as context (and
    /// is the whole run when that paragraph is that one sentence). A changed paragraph shows whole; one of more than
    /// <see cref="LongSentences"/> sentences is shown but for its runs of unchanged sentences: each keeps the sentence
    /// after a change, and the rest collapse when they are at least <see cref="CollapsedSentences"/>. Linear in the segments' length. The same on macOS; both run
    /// testdata/diff-blocks-cases.json.
    /// </summary>
    public static BlockList Blocks(IReadOnlyList<Segment> segments)
    {
        var parts = Paragraphs(segments);
        var words = WordCount.Count(string.Concat(segments.Where(s => s.Kind != Kind.Removed).Select(s => s.Text)));
        var isLong = parts.Count > LongParagraphs || words > LongWords;
        var blocks = new List<Block>();
        var changes = 0;
        var changedParagraphs = 0;
        var run = new List<string>();
        var afterChange = false;
        void Flush()
        {
            if (run.Count == 0) return;
            if (afterChange)
            {
                var sentence = FirstSentence(run[0]);
                blocks.Add(new Block(BlockKind.Context, [new Segment(Kind.Same, sentence)], [], 0, false, changes, 0));
                if (run.Count == 1 && string.Equals(sentence, run[0], StringComparison.Ordinal))
                {
                    run.Clear();
                    return;
                }
            }
            blocks.Add(new Block(BlockKind.Collapsed, [], run.ToArray(), run.Count, false, changes, 0));
            run.Clear();
        }
        foreach (var part in parts)
        {
            if (ChangeCount(part) == 0)
            {
                run.Add(string.Concat(part.Select(s => s.Text)));
                continue;
            }
            Flush();
            changedParagraphs++;
            var sentences = Sentences(part);
            var changed = sentences.Select(sentence => ChangeCount(sentence) > 0).ToArray();
            // Shown: a changed sentence, the one after it, and a run of unchanged ones too short to collapse.
            var shown = new bool[sentences.Count];
            var whole = sentences.Count <= LongSentences;
            for (var i = 0; i < sentences.Count; i++) shown[i] = whole || changed[i] || (i > 0 && changed[i - 1]);
            var piece = new List<Segment>();
            var index = 0;
            while (index < sentences.Count)
            {
                if (shown[index])
                {
                    piece.AddRange(sentences[index]);
                    index++;
                    continue;
                }
                var end = index;
                while (end < sentences.Count && !shown[end]) end++;
                if (end - index < CollapsedSentences)
                {
                    for (var k = index; k < end; k++) piece.AddRange(sentences[k]);
                    index = end;
                    continue;
                }
                if (piece.Count > 0)
                {
                    changes += AddChanged(blocks, piece, changes);
                    piece = [];
                }
                var hidden = new StringBuilder();
                for (var k = index; k < end; k++)
                {
                    foreach (var segment in sentences[k]) hidden.Append(segment.Text);
                }
                blocks.Add(new Block(BlockKind.Collapsed, [], [hidden.ToString()], end - index, true, changes, 0));
                index = end;
            }
            if (piece.Count > 0) changes += AddChanged(blocks, piece, changes);
            afterChange = true;
        }
        Flush();
        return new BlockList(blocks, changes, changedParagraphs, parts.Count, isLong);
    }

    /// <summary>Adds a changed block of <paramref name="piece"/>'s segments, joined; returns how many changes it holds.</summary>
    private static int AddChanged(List<Block> blocks, List<Segment> piece, int firstChange)
    {
        var merged = Merge(piece);
        var count = ChangeCount(merged);
        blocks.Add(new Block(BlockKind.Changed, merged, [], 1, false, firstChange, count));
        return count;
    }

    /// <summary>
    /// How many changed blocks a long comparison shows at first, and how many more each "Show more changes" adds, so the
    /// page never grows with a dictation that changed throughout (WO-85).
    /// </summary>
    public const int ChangedBlocksShown = 40;

    /// <summary>
    /// How many of <paramref name="items"/> show while <paramref name="changedBlocks"/> changed blocks may: up to the first
    /// changed block past them (the context and the collapse line after the last one stay), or all.
    /// </summary>
    public static int ShownCount(IReadOnlyList<Block> items, int changedBlocks)
    {
        var seen = 0;
        for (var index = 0; index < items.Count; index++)
        {
            if (items[index].Kind != BlockKind.Changed) continue;
            if (seen == Math.Max(changedBlocks, 0)) return index;
            seen++;
        }
        return items.Count;
    }

    /// <summary>The index of the changed block holding change <paramref name="number"/> (from 0), or -1 when none does.</summary>
    public static int BlockIndex(IReadOnlyList<Block> items, int number)
    {
        for (var index = 0; index < items.Count; index++)
        {
            var block = items[index];
            if (block.Kind == BlockKind.Changed && number >= block.FirstChange && number < block.FirstChange + block.Changes)
                return index;
        }
        return -1;
    }

    /// <summary>
    /// How many changed blocks there are in <paramref name="items"/> up to and including <paramref name="index"/>: what
    /// <see cref="ShownCount"/> needs to show it.
    /// </summary>
    public static int ChangedBlocks(IReadOnlyList<Block> items, int index)
    {
        var count = 0;
        for (var i = 0; i <= Math.Min(index, items.Count - 1); i++)
        {
            if (items[i].Kind == BlockKind.Changed) count++;
        }
        return count;
    }

    /// <summary>
    /// Where Previous (<paramref name="delta"/> -1) or Next (1) goes from the changed block at <paramref name="current"/>
    /// (WO-93): the changed block before or after it, held at both ends. With no current one (-1: nothing gone to or
    /// scrolled to yet), Next goes to the first changed block and Previous to the last one among the first
    /// <paramref name="shown"/> blocks, so it never opens every changed block at once. -1 when nothing changed. As macOS;
    /// testdata/diff-navigation-cases.json.
    /// </summary>
    public static int StepTarget(IReadOnlyList<Block> items, int current, int delta, int shown)
    {
        var changed = new List<int>();
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Kind == BlockKind.Changed) changed.Add(i);
        }
        if (changed.Count == 0) return -1;
        var at = changed.IndexOf(current);
        if (at >= 0) return changed[Math.Clamp(at + delta, 0, changed.Count - 1)];
        if (delta > 0) return changed[0];
        for (var k = changed.Count - 1; k >= 0; k--)
        {
            if (changed[k] < shown) return changed[k];
        }
        return changed[0];
    }

    /// <summary>
    /// How many changed blocks may show once the block at <paramref name="target"/> is gone to: as many as now, or as many
    /// more as each "Show more changes" adds until it's among them (WO-93).
    /// </summary>
    public static int ChangedShown(IReadOnlyList<Block> items, int target, int changedShown)
    {
        var needed = ChangedBlocks(items, target);
        var shown = Math.Max(changedShown, 0);
        while (shown < needed) shown += ChangedBlocksShown;
        return shown;
    }

    /// <summary>The position of the changed block at <paramref name="index"/> among the changed blocks (from 0), -1 when it isn't one.</summary>
    public static int ChangedPosition(IReadOnlyList<Block> items, int index) =>
        index >= 0 && index < items.Count && items[index].Kind == BlockKind.Changed ? ChangedBlocks(items, index) - 1 : -1;

    /// <summary>Where a changed block is drawn, top and bottom, from the top of the scroll viewer showing it.</summary>
    public readonly record struct BlockFrame(int Index, double Top, double Bottom);

    /// <summary>
    /// The changed block the scrolled detail is at (WO-93): of the changed blocks on screen (any part between 0 and
    /// <paramref name="viewport"/>), the one nearest the middle (0 off it when it spans the middle; the earlier on a tie),
    /// or the last of them when the detail is scrolled to its end (<paramref name="atEnd"/>), where the last can't reach
    /// the middle. -1 when none is on screen. As macOS; testdata/diff-navigation-cases.json.
    /// </summary>
    public static int NearestChanged(IReadOnlyList<Block> items, IEnumerable<BlockFrame> frames, double viewport, bool atEnd)
    {
        var visible = frames
            .Where(f => f.Index >= 0 && f.Index < items.Count && items[f.Index].Kind == BlockKind.Changed)
            .Where(f => f.Bottom > 0 && f.Top < viewport)
            .OrderBy(f => f.Index)
            .ToList();
        if (visible.Count == 0) return -1;
        if (atEnd) return visible[^1].Index;
        var middle = viewport / 2;
        var best = -1;
        var bestDistance = double.PositiveInfinity;
        foreach (var frame in visible)
        {
            var distance = frame.Top <= middle && middle <= frame.Bottom ? 0 : Math.Min(Math.Abs(frame.Top - middle), Math.Abs(frame.Bottom - middle));
            if (distance < bestDistance)
            {
                best = frame.Index;
                bestDistance = distance;
            }
        }
        return best;
    }

    /// <summary>How many changes the segments hold: runs of removed and added segments between unchanged ones.</summary>
    public static int ChangeCount(IReadOnlyList<Segment> segments)
    {
        var count = 0;
        for (var i = 0; i < segments.Count; i++)
        {
            if (segments[i].Kind != Kind.Same && (i == 0 || segments[i - 1].Kind == Kind.Same)) count++;
        }
        return count;
    }

    /// <summary>
    /// The segments in paragraphs: an unchanged segment is cut at each whitespace run with a line break in it, which
    /// belongs to neither side. A paragraph is never empty.
    /// </summary>
    public static List<List<Segment>> Paragraphs(IReadOnlyList<Segment> segments)
    {
        var result = new List<List<Segment>>();
        var current = new List<Segment>();
        foreach (var segment in segments)
        {
            if (segment.Kind != Kind.Same)
            {
                current.Add(segment);
                continue;
            }
            var scalars = segment.Text.EnumerateRunes().ToArray();
            var start = 0;
            var index = 0;
            while (index < scalars.Length)
            {
                if (!Rune.IsWhiteSpace(scalars[index]))
                {
                    index++;
                    continue;
                }
                var end = index;
                var breaks = false;
                while (end < scalars.Length && Rune.IsWhiteSpace(scalars[end]))
                {
                    if (IsLineBreak(scalars[end])) breaks = true;
                    end++;
                }
                if (breaks)
                {
                    if (index > start) current.Add(new Segment(Kind.Same, Join(scalars, start, index)));
                    if (current.Count > 0) result.Add(current);
                    current = [];
                    start = end;
                }
                index = end;
            }
            if (scalars.Length > start) current.Add(new Segment(Kind.Same, Join(scalars, start, scalars.Length)));
        }
        if (current.Count > 0) result.Add(current);
        return result;
    }

    /// <summary>
    /// A paragraph's segments in sentences: an unchanged segment is cut after each sentence end (<see cref="SentenceEnd"/>),
    /// the whitespace after it going with the sentence it ends. A sentence is never empty.
    /// </summary>
    public static List<List<Segment>> Sentences(IReadOnlyList<Segment> paragraph)
    {
        var result = new List<List<Segment>>();
        var current = new List<Segment>();
        for (var position = 0; position < paragraph.Count; position++)
        {
            var segment = paragraph[position];
            if (segment.Kind != Kind.Same)
            {
                current.Add(segment);
                continue;
            }
            var scalars = segment.Text.EnumerateRunes().ToArray();
            var open = position + 1 < paragraph.Count;
            var start = 0;
            var index = 0;
            while (index < scalars.Length)
            {
                var end = SentenceEnd(scalars, index, open);
                if (end < 0)
                {
                    index++;
                    continue;
                }
                current.Add(new Segment(Kind.Same, Join(scalars, start, end)));
                result.Add(current);
                current = [];
                start = end;
                index = end;
            }
            if (scalars.Length > start) current.Add(new Segment(Kind.Same, Join(scalars, start, scalars.Length)));
        }
        if (current.Count > 0) result.Add(current);
        return result;
    }

    /// <summary>
    /// A paragraph's first sentence, for context: up to its first sentence end, without the whitespace after it; the
    /// whole paragraph when it has no other.
    /// </summary>
    public static string FirstSentence(string paragraph)
    {
        var scalars = paragraph.EnumerateRunes().ToArray();
        for (var index = 0; index < scalars.Length; index++)
        {
            var end = SentenceEnd(scalars, index, false);
            if (end < 0) continue;
            var rest = end;
            while (rest < scalars.Length && Rune.IsWhiteSpace(scalars[rest])) rest++;
            if (rest == scalars.Length) return paragraph;
            var stop = end;
            while (stop > 0 && Rune.IsWhiteSpace(scalars[stop - 1])) stop--;
            return Join(scalars, 0, stop);
        }
        return paragraph;
    }

    /// <summary>
    /// Where a sentence ending at <paramref name="index"/> stops, or -1: a . ! ? … (or Chinese 。！？) with any closing
    /// quotes and brackets after it, then whitespace (taken with it) or, after a Chinese end, anything. Not at the text's
    /// end (nothing follows to part from), unless it's <paramref name="open"/> (another segment follows) and the end is
    /// Chinese; and not "3.5".
    /// </summary>
    private static int SentenceEnd(Rune[] scalars, int index, bool open)
    {
        var value = scalars[index].Value;
        var wide = value is 0x3002 or 0xFF01 or 0xFF1F;
        if (!wide && value is not ('.' or '!' or '?' or 0x2026)) return -1;
        var end = index + 1;
        while (end < scalars.Length && IsCloser(scalars[end].Value)) end++;
        if (end == scalars.Length) return open && wide ? end : -1;
        if (Rune.IsWhiteSpace(scalars[end]))
        {
            while (end < scalars.Length && Rune.IsWhiteSpace(scalars[end])) end++;
            return end;
        }
        return wide ? end : -1;
    }

    private static bool IsCloser(int value) =>
        value is '"' or '\'' or ')' or ']' or 0x201D or 0x2019 or 0x00BB or 0x203A or 0x300D or 0x300F or 0xFF09;

    private static bool IsLineBreak(Rune scalar) => scalar.Value is 0x0A or 0x0B or 0x0C or 0x0D or 0x85 or 0x2028 or 0x2029;

    private static string Join(Rune[] scalars, int start, int end)
    {
        var builder = new StringBuilder();
        for (var i = start; i < end; i++) builder.Append(scalars[i].ToString());
        return builder.ToString();
    }
}
