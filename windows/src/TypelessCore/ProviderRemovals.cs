namespace TypelessCore;

/// <summary>
/// What forgets a removed provider for good: its key in Credential Manager, its address and its place on the Providers
/// page (WO-71). The app's settings are one; the tests use a fake credential store.
/// </summary>
public interface IProviderForgetter
{
    void Forget(string provider);
}

/// <summary>
/// Providers removed on the Providers page that can still be brought back (WO-71): Remove shows "Removed OpenRouter ·
/// Undo" for <see cref="UndoWindow"/>, and only once that runs out (or the app quits) is the provider forgotten, its key
/// deleted from Credential Manager. Undo within it changes nothing that was saved. By the provider's raw value. Safe to
/// use from any thread (the timer's). The same as macOS' <c>PendingRemovals</c>.
/// </summary>
public sealed class PendingRemovals
{
    /// <summary>How long Undo stays: the app's one Undo lifetime (WO-78).</summary>
    public static TimeSpan UndoWindow => UndoableRemovals.Lifetime;

    private readonly object _lock = new();
    private readonly Dictionary<string, DateTimeOffset> _deadlines = new();

    public bool IsEmpty
    {
        get { lock (_lock) return _deadlines.Count == 0; }
    }

    public bool Contains(string provider)
    {
        lock (_lock) return _deadlines.ContainsKey(provider);
    }

    /// <summary>The first time a removal is due, for the timer that carries it out.</summary>
    public DateTimeOffset? NextDeadline
    {
        get
        {
            lock (_lock) return _deadlines.Count == 0 ? null : _deadlines.Values.Min();
        }
    }

    /// <summary>The removal made last (the latest deadline; by name between equal ones): what Ctrl+Z brings back (WO-79).</summary>
    public string? Newest
    {
        get
        {
            lock (_lock)
            {
                return _deadlines.Count == 0 ? null
                    : _deadlines.OrderBy(d => d.Value).ThenBy(d => d.Key, StringComparer.Ordinal).Last().Key;
            }
        }
    }

    /// <summary>Removes <paramref name="provider"/> at <paramref name="now"/>, forgotten <see cref="UndoWindow"/> later. Removing it again doesn't move its time.</summary>
    public void Add(string provider, DateTimeOffset now)
    {
        lock (_lock) _deadlines.TryAdd(provider, now + UndoWindow);
    }

    /// <summary>Undo: false when it was no longer pending (its time had run out).</summary>
    public bool Undo(string provider)
    {
        lock (_lock) return _deadlines.Remove(provider);
    }

    /// <summary>The removals due by <paramref name="now"/>, taken off the list (in name order), without forgetting them.</summary>
    public List<string> TakeExpired(DateTimeOffset now)
    {
        lock (_lock)
        {
            var due = _deadlines.Where(d => d.Value <= now).Select(d => d.Key).OrderBy(p => p, StringComparer.Ordinal).ToList();
            foreach (var provider in due) _deadlines.Remove(provider);
            return due;
        }
    }

    /// <summary>Every removal, due or not (the app is quitting), taken off the list.</summary>
    public List<string> TakeAll()
    {
        lock (_lock)
        {
            var all = _deadlines.Keys.OrderBy(p => p, StringComparer.Ordinal).ToList();
            _deadlines.Clear();
            return all;
        }
    }

    /// <summary>Forgets in <paramref name="store"/> every removal due by <paramref name="now"/> (outside the lock); returns them.</summary>
    public List<string> Expire(DateTimeOffset now, IProviderForgetter store)
    {
        var due = TakeExpired(now);
        foreach (var provider in due) store.Forget(provider);
        return due;
    }

    /// <summary>Forgets every removal in <paramref name="store"/> now (the app is quitting); returns them.</summary>
    public List<string> ExpireAll(IProviderForgetter store)
    {
        var all = TakeAll();
        foreach (var provider in all) store.Forget(provider);
        return all;
    }
}

/// <summary>
/// A saved key as its field shows it at rest (WO-71): never whole, "•••• 3f9a" (its last four) for a key of 12 or more,
/// only dots for a shorter one, and nothing when none is saved, so an empty field never shows key-like text. The same as
/// macOS' <c>KeyMask</c>.
/// </summary>
public static class KeyMask
{
    public static string? Masked(string key)
    {
        var trimmed = key.Trim();
        if (trimmed.Length == 0) return null;
        if (trimmed.Length < 12) return "••••";
        return "•••• " + trimmed[^4..];
    }
}
