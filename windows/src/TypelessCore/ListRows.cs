namespace TypelessCore;

/// <summary>
/// Which rows a long list makes, and how it re-uses the ones it has (WO-215): Windows' <c>BoundedList</c> keeps only the
/// rows near what can be seen in its panel, and one that isn't needed any more shows another word instead of a new row
/// being made. This says what goes where, so that a keystroke in the search or a turn of the wheel moves as little as it
/// can; the list does it. macOS has this from the system (<c>LazyVStack</c>).
/// </summary>
public static class ListRows
{
    /// <summary>The rows, of <paramref name="heights"/> heights one under the other, of which any part is between <paramref name="top"/> and <paramref name="bottom"/>: from the first to the one after the last.</summary>
    public static (int From, int To) Within(IReadOnlyList<double> heights, double top, double bottom)
    {
        var from = -1;
        var y = 0.0;
        for (var i = 0; i < heights.Count; i++)
        {
            if (y >= bottom) return from < 0 ? (i, i) : (from, i);
            y += heights[i];
            if (from < 0 && y > top) from = i;
        }
        return from < 0 ? (heights.Count, heights.Count) : (from, heights.Count);
    }

    /// <summary>A row the panel has.</summary>
    /// <param name="Row">Which of the list's rows it shows, by its place in the list; -1: none that's wanted, so it's free.</param>
    /// <param name="IsFixed">It never shows another one: it was made for its own, or the keyboard is in it.</param>
    public readonly record struct Held(int Row, bool IsFixed = false);

    /// <summary>What the panel's child at a place is to be.</summary>
    /// <param name="From">Where the child was; -1: a new one.</param>
    /// <param name="Row">The row it's to show; -1: none, it's kept out of sight for later.</param>
    /// <param name="Moves">It was somewhere else among the children. All the others stand in the order they had.</param>
    public readonly record struct Slot(int From, int Row, bool Moves);

    /// <summary>
    /// The panel's children for the <paramref name="wanted"/> rows (in the list's order), out of those it
    /// <paramref name="held"/>. The rows come in their order, for the Tab key and a screen reader; as many as can stay where
    /// they are and as they are; the free ones show what's missing, in place where there's one between the right neighbours.
    /// A new one only when none is free. Every one held is in the answer once.
    /// </summary>
    public static List<Slot> Arrange(IReadOnlyList<Held> held, IReadOnlyList<int> wanted)
    {
        var stays = InOrder(held);
        // What isn't placed yet, by the row it's for: a child from elsewhere, or null for one still to be found.
        var missing = new SortedDictionary<int, int?>();
        foreach (var row in wanted) missing[row] = null;
        for (var i = 0; i < held.Count; i++)
        {
            if (stays[i]) missing.Remove(held[i].Row);
            else if (held[i] is { IsFixed: true, Row: >= 0 }) missing[held[i].Row] = i;
        }

        // Between two children that stay, the free ones show the rows missing there.
        var shows = new int[held.Count];
        var spare = new Queue<int>();
        var open = missing.Where(row => row.Value == null).Select(row => row.Key).ToList();
        var next = 0;
        void Gap(int start, int end, int before)
        {
            for (var i = start; i < end; i++)
            {
                if (held[i].IsFixed) shows[i] = -1;
                else if (next < open.Count && open[next] < before) missing.Remove(shows[i] = open[next++]);
                else
                {
                    shows[i] = -1;
                    spare.Enqueue(i);
                }
            }
            while (next < open.Count && open[next] < before) next++;
        }
        var after = 0;
        for (var i = 0; i < held.Count; i++)
        {
            if (!stays[i]) continue;
            Gap(after, i, held[i].Row);
            shows[i] = held[i].Row;
            after = i + 1;
        }
        Gap(after, held.Count, int.MaxValue);
        var moved = new HashSet<int>();
        foreach (var (row, from) in missing.ToList())
        {
            var child = from ?? (spare.Count > 0 ? spare.Dequeue() : -1);
            missing[row] = child;
            if (child >= 0) moved.Add(child);
        }

        var slots = new List<Slot>(held.Count + missing.Count);
        var rest = new Queue<KeyValuePair<int, int?>>(missing);
        void Before(int row)
        {
            while (rest.Count > 0 && rest.Peek().Key < row)
            {
                var (at, from) = rest.Dequeue();
                slots.Add(new Slot(from!.Value, at, Moves: from >= 0));
            }
        }
        for (var i = 0; i < held.Count; i++)
        {
            if (moved.Contains(i)) continue;
            if (shows[i] >= 0) Before(shows[i]);
            slots.Add(new Slot(i, shows[i], Moves: false));
        }
        Before(int.MaxValue);
        return slots;
    }

    /// <summary>The most children that are in the list's order already (the longest increasing run of their rows).</summary>
    private static bool[] InOrder(IReadOnlyList<Held> held)
    {
        // The last child of the best run of each length so far, and the one before each child in its run.
        var ends = new List<int>();
        var previous = new int[held.Count];
        for (var i = 0; i < held.Count; i++)
        {
            if (held[i].Row < 0) continue;
            int low = 0, high = ends.Count;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (held[ends[middle]].Row < held[i].Row) low = middle + 1;
                else high = middle;
            }
            previous[i] = low > 0 ? ends[low - 1] : -1;
            if (low == ends.Count) ends.Add(i);
            else ends[low] = i;
        }
        var stays = new bool[held.Count];
        for (var i = ends.Count > 0 ? ends[^1] : -1; i >= 0; i = previous[i]) stays[i] = true;
        return stays;
    }
}
