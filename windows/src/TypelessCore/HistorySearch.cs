using System.Globalization;
using System.Text;

namespace TypelessCore;

/// <summary>
/// History's search over every dictation kept (WO-56): text is kept forever, so a daily user has thousands. Each
/// dictation's texts are folded once (compatibility-decomposed, lower case, without accents, white space as single
/// spaces, as the settings search compares them) and laid end to end in one string, so a keystroke is one scan of that
/// string rather than three case-insensitive comparisons per dictation. Built and searched off the UI thread; a rebuild
/// after a change folds only the dictations whose texts changed. Immutable, so a search can read one while the next is
/// built. The same on macOS (<c>HistorySearchIndex</c>).
/// </summary>
public sealed class HistorySearchIndex
{
    /// <summary>One dictation: its ID and the texts a search looks in (what went in, the clean-up, the transcript, a file's name).</summary>
    public sealed record Document(string Id, IReadOnlyList<string> Texts);

    /// <summary>Where a document's folded texts are in <see cref="_buffer"/>, with the texts they were folded from.</summary>
    private sealed record Folded(IReadOnlyList<string> Texts, int Start, int Length);

    /// <summary>
    /// Each document's place in <see cref="_buffer"/> by ID: a rebuild copies the ones whose texts didn't change rather
    /// than fold them again.
    /// </summary>
    private readonly Dictionary<string, Folded> _folded = new();
    /// <summary>The documents' IDs, in their order.</summary>
    private readonly List<string> _ids = new();
    /// <summary>Every document's folded texts, each followed by a NUL (which nothing typed contains). Each is held only here, once.</summary>
    private string _buffer = "";
    /// <summary>Where each document starts in <see cref="_buffer"/>.</summary>
    private readonly List<int> _starts = new();

    public static HistorySearchIndex Empty { get; } = new();

    /// <summary>How many documents it holds.</summary>
    public int Count => _ids.Count;

    /// <summary>An index of <paramref name="documents"/>, in their order, folding only those whose texts aren't already folded here.</summary>
    public HistorySearchIndex Updated(IReadOnlyList<Document> documents)
    {
        var next = new HistorySearchIndex();
        next._folded.EnsureCapacity(documents.Count);
        next._ids.Capacity = documents.Count;
        next._starts.Capacity = documents.Count;
        var buffer = new StringBuilder(_buffer.Length + _buffer.Length / 8);
        foreach (var document in documents)
        {
            var start = buffer.Length;
            if (_folded.TryGetValue(document.Id, out var known) && known.Texts.SequenceEqual(document.Texts, StringComparer.Ordinal))
            {
                buffer.Append(_buffer, known.Start, known.Length);
            }
            else
            {
                buffer.Append(Fold(string.Join(FieldSeparator, document.Texts)));
            }
            next._folded[document.Id] = new Folded(document.Texts, start, buffer.Length - start);
            next._ids.Add(document.Id);
            next._starts.Add(start);
            buffer.Append('\0');
        }
        next._buffer = buffer.ToString();
        return next;
    }

    /// <summary>The IDs of the documents that hold <paramref name="query"/> (folded the same way), in the documents' order; null when it's blank.</summary>
    public List<string>? Matches(string query)
    {
        var needle = Fold(query.Trim());
        if (needle.Length == 0) return null;
        var found = new List<string>();
        var offset = 0;
        while (offset < _buffer.Length)
        {
            var hit = _buffer.IndexOf(needle, offset, StringComparison.Ordinal);
            if (hit < 0) break;
            var document = DocumentIndex(hit);
            found.Add(_ids[document]);
            // On to the next document: one hit is enough.
            offset = document + 1 < _starts.Count ? _starts[document + 1] : _buffer.Length;
        }
        return found;
    }

    /// <summary>The document whose text includes <paramref name="position"/>: the last one starting at or before it.</summary>
    private int DocumentIndex(int position)
    {
        int low = 0, high = _starts.Count - 1;
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (_starts[middle] <= position) low = middle; else high = middle - 1;
        }
        return low;
    }

    /// <summary>Between a document's texts: a control character nothing typed contains, so a query can't match across two.</summary>
    internal const string FieldSeparator = "\u001F";

    /// <summary>
    /// <paramref name="text"/> compatibility-decomposed, in lower case, without accents (non-spacing marks), each run of
    /// white space a single space: "Café\n  Crème" → "cafe creme". As the settings search folds (<see cref="SettingsIndex"/>),
    /// with the common scripts' letters let through without looking up their category, which is most of the time spent.
    /// </summary>
    public static string Fold(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormKD).ToLowerInvariant();
        var kept = new StringBuilder(decomposed.Length);
        var lastWasSpace = false;
        foreach (var c in decomposed)
        {
            if (c < 0x80)
            {
                // ASCII: its white space by hand, every other character as it is.
                if (c == ' ' || c is >= '\t' and <= '\r')
                {
                    if (!lastWasSpace) kept.Append(' ');
                    lastWasSpace = true;
                }
                else
                {
                    kept.Append(c);
                    lastWasSpace = false;
                }
                continue;
            }
            // CJK ideographs and Hangul syllables are neither marks nor white space.
            var plainLetter = c is (>= '\u4E00' and <= '\u9FFF') or (>= '\uAC00' and <= '\uD7AF');
            if (!plainLetter)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                if (char.IsWhiteSpace(c))
                {
                    if (!lastWasSpace) kept.Append(' ');
                    lastWasSpace = true;
                    continue;
                }
            }
            kept.Append(c);
            lastWasSpace = false;
        }
        return kept.ToString();
    }
}

/// <summary>
/// How History reads its dictations at launch without holding up the UI thread (WO-56): the newest
/// <see cref="FirstPage"/> there, so the window, the panel and Paste Last have them at once, and the rest on a
/// background thread, spread over the cores. Record IDs, and so their folders' names, start with the local time
/// (<c>yyyyMMdd-HHmmss-XXXX</c>), so the newest sort last by name. The same on macOS (<c>HistoryLoading</c>).
/// </summary>
public static class HistoryLoading
{
    /// <summary>How many of the newest dictations are read on the UI thread at launch: History's first screens and more.</summary>
    public const int FirstPage = 200;

    /// <summary><paramref name="names"/> newest first (by name, see above), cut after the first <paramref name="first"/>.</summary>
    public static (List<string> First, List<string> Others) Split(IEnumerable<string> names, int first = FirstPage)
    {
        var ordered = names.ToList();
        // Ordinal, as macOS compares the names: they're ASCII, and the culture's order could put "-" elsewhere.
        ordered.Sort((a, b) => string.CompareOrdinal(b, a));
        var cut = Math.Min(first, ordered.Count);
        return (ordered.GetRange(0, cut), ordered.GetRange(cut, ordered.Count - cut));
    }

    /// <summary>
    /// <paramref name="load"/> of every item, spread over the cores, in the items' order. <paramref name="load"/> must be
    /// safe to call from several threads at once (reading and decoding a file is).
    /// </summary>
    public static T?[] ConcurrentMap<T>(IReadOnlyList<string> items, Func<string, T?> load) where T : class
    {
        var results = new T?[items.Count];
        if (items.Count <= 1)
        {
            for (var i = 0; i < items.Count; i++) results[i] = load(items[i]);
            return results;
        }
        var lanes = Math.Min(items.Count, Math.Max(1, Environment.ProcessorCount) * 2);
        Parallel.For(0, lanes, lane =>
        {
            // Interleaved, so each lane gets old and new, large and small alike.
            for (var index = lane; index < items.Count; index += lanes) results[index] = load(items[index]);
        });
        return results;
    }
}
