namespace TypelessCore;

/// <summary>
/// How long anything removed or deleted can be undone, on every page (WO-78): a list's Undo foot (Vocabulary &amp; Style,
/// Apps), History's deletes (<c>HistoryStore.UndoTime</c>) and Providers' removals (<see cref="PendingRemovals.UndoWindow"/>)
/// all last this long. The same on macOS (<c>UndoableRemovals.lifetime</c>).
/// </summary>
public static class UndoableRemovals
{
    /// <summary>A property, not a field, so no type initializer's order can ever read it as zero.</summary>
    public static TimeSpan Lifetime => TimeSpan.FromSeconds(10);
}

/// <summary>
/// An item taken out of a list, with where it was and when, so Undo can put it back at its old index (WO-68). Pure: the
/// caller keeps the list. Undo puts the item back at its old index, or at the end when the list has shrunk since; it
/// refuses once <see cref="Lifetime"/> has passed, and when the item is back already (re-added by hand, say). The same
/// on macOS (<c>UndoableRemoval</c>); both test suites read <c>testdata/undoable-removal-cases.json</c>.
/// </summary>
public sealed record UndoableRemoval<T>(T Item, int Index, DateTimeOffset RemovedAt, TimeSpan Lifetime)
{
    public UndoableRemoval(T item, int index, DateTimeOffset removedAt) : this(item, index, removedAt, UndoableRemovals.Lifetime) { }

    /// <summary>Removes the item at <paramref name="index"/> from <paramref name="list"/>; null (and the list unchanged) when there is none there.</summary>
    public static UndoableRemoval<T>? Remove(List<T> list, int index, DateTimeOffset now, TimeSpan? lifetime = null)
    {
        if (index < 0 || index >= list.Count) return null;
        var item = list[index];
        list.RemoveAt(index);
        return new UndoableRemoval<T>(item, index, now, lifetime ?? UndoableRemovals.Lifetime);
    }

    /// <summary>Removes the first item of <paramref name="list"/> that <paramref name="matches"/>; null (and the list unchanged) when none does.</summary>
    public static UndoableRemoval<T>? RemoveFirst(List<T> list, Func<T, bool> matches, DateTimeOffset now, TimeSpan? lifetime = null)
    {
        var index = list.FindIndex(item => matches(item));
        return index < 0 ? null : Remove(list, index, now, lifetime);
    }

    /// <summary>Whether Undo has run out at <paramref name="now"/>. A clock set back since the removal doesn't make it run out.</summary>
    public bool IsExpired(DateTimeOffset now) => now - RemovedAt >= Lifetime;

    /// <summary>Where the item goes back in a list of <paramref name="count"/> items: its old index, or the end when the list is shorter now.</summary>
    public int RestoreIndex(int count) => Math.Min(Math.Max(Index, 0), Math.Max(count, 0));

    /// <summary>
    /// Puts the item back into <paramref name="list"/> at its old index. Returns where it went, or null (the list
    /// unchanged) when Undo has run out or <paramref name="isSame"/> finds the item in the list already (by default, an
    /// equal item).
    /// </summary>
    public int? Restore(List<T> list, DateTimeOffset now, Func<T, T, bool>? isSame = null)
    {
        var same = isSame ?? ((a, b) => EqualityComparer<T>.Default.Equals(a, b));
        if (IsExpired(now) || list.Any(existing => same(existing, Item))) return null;
        var at = RestoreIndex(list.Count);
        list.Insert(at, Item);
        return at;
    }
}
