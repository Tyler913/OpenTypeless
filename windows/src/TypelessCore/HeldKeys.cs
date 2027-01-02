namespace TypelessCore;

/// <summary>
/// The keys physically down, as a low-level keyboard hook sees them. Such a hook gets no auto-repeat flag (macOS key
/// events carry one), and <c>GetAsyncKeyState</c> never hears of the presses it swallows, so both are told from the
/// hook's own events: a key-down for a key already down is an auto-repeat. A key seen down longer ago than
/// <see cref="TimeoutMs"/> without another key-down must have had its key-up missed (Windows drops a hook that ever times
/// out, without a word): keys repeat well within a second. Thread-safe.
/// </summary>
public sealed class HeldKeys
{
    public const uint TimeoutMs = 1500;

    /// <summary>Key → the millisecond tick count of its latest key-down.</summary>
    private readonly Dictionary<int, uint> _down = new();

    /// <summary>Keys that were still repeating when another one went down: only the last key pressed repeats, so their silence says nothing.</summary>
    private readonly HashSet<int> _silenced = new();

    /// <summary>Keys seen repeating since they were pressed: only their silence means anything.</summary>
    private readonly HashSet<int> _repeating = new();

    /// <summary>
    /// Notes <paramref name="key"/> going down or up at <paramref name="time"/> (the hook's 32-bit millisecond tick
    /// count, which wraps every 49.7 days); returns whether a key-down is an auto-repeat.
    /// </summary>
    public bool Note(int key, bool down, uint time)
    {
        lock (_down)
        {
            _silenced.Remove(key);
            if (!down)
            {
                _down.Remove(key);
                _repeating.Remove(key);
                return false;
            }
            var repeat = _down.TryGetValue(key, out var last) && unchecked(time - last) < TimeoutMs;
            if (repeat)
            {
                _repeating.Add(key);
            }
            else
            {
                _repeating.Remove(key);
            }
            // Of what looks like a repeat too: it's a new press when that key's own key-up was missed a moment ago.
            foreach (var (other, at) in _down)
            {
                if (other != key && unchecked(time - at) < TimeoutMs) _silenced.Add(other);
            }
            _down[key] = time;
            return repeat;
        }
    }

    /// <summary>Whether <paramref name="key"/> is down at <paramref name="now"/> (the same tick count).</summary>
    public bool IsHeld(int key, uint now)
    {
        lock (_down) return _down.TryGetValue(key, out var last) && unchecked(now - last) < TimeoutMs;
    }

    /// <summary>Whether the last thing seen of <paramref name="key"/> was a key-down, however long ago.</summary>
    public bool WentDownLast(int key)
    {
        lock (_down) return _down.ContainsKey(key);
    }

    /// <summary>
    /// As <see cref="IsHeld"/>, but a key that stopped repeating because another one was pressed with it counts as held
    /// until its key-up is seen: the dictation key, once a digit was pressed with it (WO-207).
    /// </summary>
    public bool MayBeHeld(int key, uint now)
    {
        lock (_down) return _down.TryGetValue(key, out var last) && (unchecked(now - last) < TimeoutMs || _silenced.Contains(key));
    }

    /// <summary>
    /// Whether <paramref name="key"/> was repeating and has gone silent, with no other key pressed meanwhile to silence it:
    /// its key-up went by unseen (a UAC prompt or an administrator's window had the keyboard). Surer than
    /// <see cref="IsHeld"/> saying no: a key sent by a mouse's own software never repeats, nor does any with repeats
    /// turned off in Windows, and is held all the same. Sure enough to end a recording by, seconds into it.
    /// </summary>
    public bool StoppedRepeating(int key, uint now)
    {
        lock (_down)
        {
            return _repeating.Contains(key) && !_silenced.Contains(key)
                   && _down.TryGetValue(key, out var last) && unchecked(now - last) >= TimeoutMs;
        }
    }
}
