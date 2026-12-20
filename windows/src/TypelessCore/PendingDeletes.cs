namespace TypelessCore;

/// <summary>
/// What a page can still undo (WO-79, WO-78): History's deletes, and the removals of a page's Undo foot (Vocabulary &amp;
/// Style, Apps). A stack, newest last, each with its own deadline. Undo brings back
/// the newest first; each delete is made final at its own deadline (<see cref="Expire"/>), never because another delete
/// came, so two quick deletes can both be undone. At quit, and at launch for what a crash left, the caller makes all of
/// them final. Pure: the caller keeps the files (see <see cref="HistoryTrash"/>). The same on macOS
/// (<c>PendingDeletes</c>); both test suites read <c>testdata/pending-delete-cases.json</c>.
/// </summary>
public sealed class PendingDeletes<T>
{
    /// <summary>A delete: the dictation's ID (also its folder's name in the trash), the item, and when its Undo runs out.</summary>
    public sealed record Entry(string Id, T Item, DateTimeOffset Deadline);

    private readonly List<Entry> _entries = new();

    public PendingDeletes(TimeSpan lifetime) => Lifetime = lifetime;

    /// <summary>How long each delete can be undone.</summary>
    public TimeSpan Lifetime { get; }

    /// <summary>Oldest first.</summary>
    public IReadOnlyList<Entry> Entries => _entries;

    public int Count => _entries.Count;

    /// <summary>What Undo brings back next.</summary>
    public Entry? Newest => _entries.Count > 0 ? _entries[^1] : null;

    /// <summary>The earliest deadline, when the next <see cref="Expire"/> has something to do.</summary>
    public DateTimeOffset? NextDeadline => _entries.Count > 0 ? _entries.Min(e => e.Deadline) : null;

    /// <summary>
    /// A delete at <paramref name="now"/>, undoable until <c>now + Lifetime</c>. An earlier entry with the same ID is
    /// replaced (the trash holds one folder per name).
    /// </summary>
    public void Push(T item, string id, DateTimeOffset now)
    {
        _entries.RemoveAll(e => e.Id == id);
        _entries.Add(new Entry(id, item, now + Lifetime));
    }

    /// <summary>Undo: takes the newest delete off the stack; null when there's none.</summary>
    public Entry? PopNewest()
    {
        if (_entries.Count == 0) return null;
        var newest = _entries[^1];
        _entries.RemoveAt(_entries.Count - 1);
        return newest;
    }

    /// <summary>
    /// Undo for one part of a page (WO-78: the Undo foot of one list): takes the newest entry whose item
    /// <paramref name="matches"/> off the stack; null when none does. The others keep their places and deadlines.
    /// </summary>
    public Entry? PopNewest(Func<T, bool> matches)
    {
        var index = _entries.FindLastIndex(e => matches(e.Item));
        if (index < 0) return null;
        var entry = _entries[index];
        _entries.RemoveAt(index);
        return entry;
    }

    /// <summary>
    /// Takes the deletes whose Undo has run out at <paramref name="now"/> off the stack, oldest first: the caller purges
    /// their files. Every other one keeps its own deadline.
    /// </summary>
    public List<Entry> Expire(DateTimeOffset now)
    {
        var expired = _entries.Where(e => e.Deadline <= now).ToList();
        _entries.RemoveAll(e => e.Deadline <= now);
        return expired;
    }

    /// <summary>Quit: every delete, oldest first, made final.</summary>
    public List<Entry> RemoveAll()
    {
        var all = _entries.ToList();
        _entries.Clear();
        return all;
    }
}
