namespace TypelessCore;

/// <summary>
/// What a History record is, for the list's filter chips (WO-99): All · Dictations · Questions · Edits · Translations ·
/// Files. Each record is one kind. A file transcribed is a file whatever else it was; then a question, an edit of a
/// selection and a translation go by the record's mode; anything else is a dictation. The same as macOS's
/// (<c>HistoryKind</c>), with shared cases in <c>testdata/history-kind-cases.json</c>.
/// </summary>
public enum HistoryKind { Dictation, Question, Edit, Translation, File }

/// <summary>History's filter chips (WO-99): which kinds there are, and how many of each. As macOS.</summary>
public static class HistoryKinds
{
    /// <summary>Every kind, in the chips' order.</summary>
    public static readonly HistoryKind[] All =
        [HistoryKind.Dictation, HistoryKind.Question, HistoryKind.Edit, HistoryKind.Translation, HistoryKind.File];

    /// <summary>The kind of a record saved with <paramref name="mode"/>, transcribed from a file or not.</summary>
    public static HistoryKind Of(string? mode, bool isFile)
    {
        if (isFile) return HistoryKind.File;
        if (AskCommand.IsAsk(mode)) return HistoryKind.Question;
        if (SelectionCommand.IsCommand(mode)) return HistoryKind.Edit;
        if (mode == TranslationTarget.RecordMode) return HistoryKind.Translation;
        return HistoryKind.Dictation;
    }

    /// <summary>The name the shared cases (and macOS) give a kind: "dictation", "question", "edit", "translation", "file".</summary>
    public static string RawValue(this HistoryKind kind) => kind.ToString().ToLowerInvariant();

    /// <summary>How many records there are of each kind, in one pass (10,000 records take well under a millisecond).</summary>
    public static Dictionary<HistoryKind, int> Counts(IEnumerable<HistoryKind> kinds)
    {
        var counts = new Dictionary<HistoryKind, int>();
        foreach (var kind in kinds) counts[kind] = counts.GetValueOrDefault(kind) + 1;
        return counts;
    }

    /// <summary>
    /// The chips after All: the kinds there are, in <see cref="All"/>'s order. None while there's one kind or none, when
    /// All would say the same as the one chip.
    /// </summary>
    public static List<HistoryKind> Chips(IReadOnlyDictionary<HistoryKind, int> counts)
    {
        var present = All.Where(kind => counts.GetValueOrDefault(kind) > 0).ToList();
        return present.Count > 1 ? present : [];
    }

    /// <summary>
    /// The filter in force: <paramref name="chosen"/> while it still has records; null (All) once its last one has gone, or
    /// while the chips aren't shown.
    /// </summary>
    public static HistoryKind? Effective(HistoryKind? chosen, IReadOnlyDictionary<HistoryKind, int> counts) =>
        chosen is { } kind && Chips(counts).Contains(kind) ? kind : null;
}

/// <summary>
/// An Ask conversation in History (WO-99): a first question and the follow-ups that point to it by askThread (WO-88),
/// shown under each one's answer as one thread. As macOS, with shared cases in <c>testdata/history-kind-cases.json</c>.
/// </summary>
public static class AskThreads
{
    /// <summary>
    /// The conversation the record <paramref name="id"/> (a follow-up of <paramref name="thread"/>, or null) is in, oldest
    /// first: the first question and every record that points to it. Empty when it's in none: a question nothing follows
    /// up, or one left alone after the others were deleted. One pass over the records, without copying them.
    /// </summary>
    public static List<T> Conversation<T>(string id, string? thread, IEnumerable<T> records, Func<T, string> recordId,
                                          Func<T, string?> recordThread, Func<T, DateTimeOffset> date)
    {
        var root = thread ?? id;
        var turns = new List<(int Offset, T Record)>();
        var offset = 0;
        foreach (var record in records)
        {
            if (recordId(record) == root || recordThread(record) == root) turns.Add((offset, record));
            offset++;
        }
        if (turns.Count < 2) return [];
        // Oldest first; records of the same moment keep their order.
        turns.Sort((a, b) =>
        {
            var byDate = date(a.Record).CompareTo(date(b.Record));
            return byDate != 0 ? byDate : a.Offset.CompareTo(b.Offset);
        });
        return turns.Select(t => t.Record).ToList();
    }
}
