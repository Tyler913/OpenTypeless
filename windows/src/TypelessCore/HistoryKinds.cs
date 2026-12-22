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

/// <summary>
/// History's list as shown (WO-109): the kinds counted, the chip in force and the records shown, with an index of them by
/// ID for the selection. Worked out again only when the records, the search's finds or the chosen chip change, never on a
/// refresh that changes none of them. Keyed on the store's revision and the search's finds (a new set for each search),
/// so a refresh compares three values instead of 10,000 records. The kinds are counted only when the records change. As
/// macOS (<c>HistoryListMemo</c>).
/// </summary>
public sealed class HistoryListMemo<T>
{
    /// <summary>What the list shows.</summary>
    public sealed class Shown
    {
        internal Shown(Dictionary<HistoryKind, int> counts, HistoryKind? kind, List<T> records,
                       Dictionary<HistoryKind, int> shownCounts, bool searching, Dictionary<string, int> positions)
        {
            Counts = counts;
            Kind = kind;
            Records = records;
            ShownCounts = shownCounts;
            IsFiltered = kind != null || searching;
            _positions = positions;
        }

        /// <summary>How many records there are of each kind, for the chips.</summary>
        public Dictionary<HistoryKind, int> Counts { get; }
        /// <summary>The chip in force (<see cref="HistoryKinds.Effective"/>): null for All.</summary>
        public HistoryKind? Kind { get; }
        /// <summary>The records shown, in History's order. Not to be changed: the next refresh may hand it out again.</summary>
        public List<T> Records { get; }
        /// <summary>How many of the records shown there are of each kind, for the list's foot ("6 dictations · 1 question").</summary>
        public Dictionary<HistoryKind, int> ShownCounts { get; }
        /// <summary>Whether the list shows fewer than all: a chip or a search is on.</summary>
        public bool IsFiltered { get; }
        private readonly Dictionary<string, int> _positions;

        public bool Contains(string id) => _positions.ContainsKey(id);
        public T? Record(string id) => _positions.TryGetValue(id, out var index) ? Records[index] : default;
        /// <summary>The record's place in <see cref="Records"/>, or -1.</summary>
        public int PositionOf(string id) => _positions.TryGetValue(id, out var index) ? index : -1;
    }

    /// <summary>How often the kinds were counted, and the list filtered: for the tests.</summary>
    public int Countings { get; private set; }
    public int Filterings { get; private set; }

    private readonly Func<T, string> _id;
    private readonly Func<T, HistoryKind> _kind;
    private int? _countedRevision;
    private Dictionary<HistoryKind, int> _counts = [];
    private (int Revision, ISet<string>? Matches, HistoryKind? Kind, Shown Shown)? _filtered;

    public HistoryListMemo(Func<T, string> id, Func<T, HistoryKind> kind)
    {
        _id = id;
        _kind = kind;
    }

    /// <summary>
    /// The list for <paramref name="records"/> at <paramref name="revision"/> (which changes whenever they do), filtered to
    /// <paramref name="matches"/> (null: no search; a new set for each search) and to <paramref name="chosen"/> while that
    /// kind still has records.
    /// </summary>
    public Shown Update(IReadOnlyList<T> records, int revision, ISet<string>? matches, HistoryKind? chosen)
    {
        if (_countedRevision != revision)
        {
            _counts = HistoryKinds.Counts(records.Select(_kind));
            _countedRevision = revision;
            Countings++;
        }
        var kind = HistoryKinds.Effective(chosen, _counts);
        if (_filtered is { } last && last.Revision == revision && ReferenceEquals(last.Matches, matches) && last.Kind == kind)
        {
            return last.Shown;
        }
        var list = matches == null && kind == null
            ? records.ToList()
            : records.Where(r => (kind == null || _kind(r) == kind) && (matches == null || matches.Contains(_id(r)))).ToList();
        var positions = new Dictionary<string, int>(list.Count, StringComparer.Ordinal);
        for (var i = 0; i < list.Count; i++) positions.TryAdd(_id(list[i]), i);
        var shownCounts = matches == null && kind == null ? _counts : HistoryKinds.Counts(list.Select(_kind));
        var shown = new Shown(_counts, kind, list, shownCounts, matches != null, positions);
        _filtered = (revision, matches, kind, shown);
        Filterings++;
        return shown;
    }
}

/// <summary>
/// History's list and detail for panes a width wide (WO-114): the list 36 % of what the 16 between them leaves, within
/// 240 and 320 (340 in a wide window, WO-99). Where the detail would get under <see cref="MinimumDetail"/>, the list
/// narrows to <see cref="CompactList"/>; where it still would (the window's minimum), the list and the detail share the
/// page one at a time, as Mail does at small widths: a row selected shows the detail at the panes' whole width with a
/// back button. The same as macOS (<c>HistoryPaneLayout</c>), with shared cases in <c>testdata/history-kind-cases.json</c>.
/// </summary>
public static class HistoryPaneLayout
{
    public const double Gap = 16;
    public const double ListShare = 0.36;
    public const double NarrowestList = 240;
    public const double ListWidth = 320;
    public const double WideList = 340;
    public const double CompactList = 220;
    public const double MinimumDetail = 360;

    /// <summary>
    /// The list's width, and whether the two share the page one at a time (then the list's width is the panes' whole
    /// width), and whether the panes are compact: the list narrowed, or one at a time.
    /// </summary>
    public readonly record struct Panes(double List, bool OneAtATime, bool Compact);

    /// <summary>The panes for <paramref name="width"/>, in a wide window or not.</summary>
    public static Panes For(double width, bool wide)
    {
        if (wide) return new Panes(WideList, false, false);
        var list = Math.Clamp(Math.Round((width - Gap) * ListShare), NarrowestList, ListWidth);
        if (width - Gap - list >= MinimumDetail) return new Panes(list, false, false);
        if (width - Gap - CompactList >= MinimumDetail) return new Panes(CompactList, false, true);
        return new Panes(Math.Max(0, width), true, true);
    }
}
