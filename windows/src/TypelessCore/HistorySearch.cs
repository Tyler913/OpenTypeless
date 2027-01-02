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

    // MARK: A folder whose record can't be taken as it is

    /// <summary>What a folder's <c>session.json</c> turned out to be.</summary>
    public enum RecordState
    {
        Readable,
        /// <summary>There isn't one.</summary>
        Missing,
        /// <summary>Read, and not a record: half written, or emptied by a power cut.</summary>
        Damaged,
        /// <summary>A record, in a form this version can't read (a newer one wrote it).</summary>
        Foreign,
        /// <summary>The system wouldn't give it: in use, or no permission. It may be fine.</summary>
        Unavailable,
    }

    public enum FolderAction
    {
        Load,
        /// <summary>Make a record from the recording (failed, so it can be transcribed again), a damaged one kept beside it.</summary>
        Rebuild,
        /// <summary>Look again a little later (<see cref="RetryDelays"/>), then leave it for this run.</summary>
        Retry,
        /// <summary>Nothing in it is anyone's: what a delete that couldn't finish left behind.</summary>
        RemoveEmpty,
        /// <summary>Stays as it is, and isn't shown.</summary>
        Leave,
    }

    /// <summary>When a folder that couldn't be read at launch is looked at again, each wait after the one before.</summary>
    public static readonly IReadOnlyList<TimeSpan> RetryDelays = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30)];
    /// <summary>A recording written to this lately may still be growing: another copy of the app, on its way out, has it.</summary>
    public static readonly TimeSpan InUseTime = TimeSpan.FromSeconds(10);

    /// <summary>
    /// What to do with a dictation's folder. <paramref name="audioBytes"/> is its <c>audio.wav</c>'s size, null without one;
    /// <paramref name="inUse"/>, whether its sound (a file's, still being read, included) is being written;
    /// <paramref name="hasOthers"/>, whether anything else is in it.
    /// </summary>
    public static FolderAction Action(RecordState record, long? audioBytes, bool inUse, bool hasOthers)
    {
        switch (record)
        {
            case RecordState.Readable: return FolderAction.Load;
            case RecordState.Foreign: return FolderAction.Leave;
            case RecordState.Unavailable: return FolderAction.Retry;
        }
        if (inUse) return FolderAction.Retry;
        if (audioBytes is { } bytes) return bytes > WavHeaderBytes ? FolderAction.Rebuild : FolderAction.Leave;
        return record == RecordState.Missing && !hasOthers ? FolderAction.RemoveEmpty : FolderAction.Leave;
    }

    /// <summary>
    /// What a <c>session.json</c> is that was read but didn't decode: a record has an ID, whatever else a newer version put
    /// in it.
    /// </summary>
    public static RecordState StateOfUndecodable(byte[] data)
    {
        try
        {
            using var json = System.Text.Json.JsonDocument.Parse(data);
            return json.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object
                   && json.RootElement.TryGetProperty("id", out var id)
                   && id.ValueKind == System.Text.Json.JsonValueKind.String && !string.IsNullOrEmpty(id.GetString())
                ? RecordState.Foreign
                : RecordState.Damaged;
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException)
        {
            return RecordState.Damaged;
        }
    }

    /// <summary>When the dictation in the folder <paramref name="name"/> (<c>yyyyMMdd-HHmmss-XXXX</c>) was made; null for a name that isn't a time.</summary>
    public static DateTimeOffset? DateOfFolder(string name, TimeZoneInfo zone)
    {
        if (name.Length < 15 || (name.Length > 15 && name[15] != '-')) return null;
        if (!DateTime.TryParseExact(name[..15], "yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture,
                                    System.Globalization.DateTimeStyles.None, out var local)) return null;
        // A day from either end, so the offset can't take it past what a date holds.
        if (local < DateTime.MinValue.AddDays(1) || local > DateTime.MaxValue.AddDays(-1)) return null;
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    private const long WavHeaderBytes = 44;

    /// <summary>How long a recording of <paramref name="bytes"/> is: the header aside, 16 kHz mono PCM16.</summary>
    public static double SecondsOfRecording(long bytes) =>
        Math.Max(0, bytes - WavHeaderBytes) / (double)(AudioFormat.SampleRate * AudioFormat.BytesPerSample);

    /// <summary>
    /// Whether a recording of <paramref name="bytes"/> is missing some of the <paramref name="duration"/> seconds that were
    /// said: the disk was full, and what was transcribed came from memory. Transcribed again, it would give less than there is.
    /// </summary>
    public static bool IsCutShort(long bytes, double duration) => SecondsOfRecording(bytes) + 1 < duration;
}
