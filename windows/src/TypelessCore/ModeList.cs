namespace TypelessCore;

/// <summary>
/// The speaker's own modes as a list (WO-188): what New mode offers, the name a new one gets, whether a blank one that's
/// left is kept, and a mode moved up or down. The order is the array's, and every place that lists the modes follows it.
/// The same as macOS' <c>ModeList</c>; both test suites read <c>testdata/mode-list-cases.json</c>.
/// </summary>
public static class ModeList
{
    /// <summary>An example New mode offers.</summary>
    /// <param name="Name">Its name.</param>
    /// <param name="Instruction">What it asks for.</param>
    /// <param name="IsAdded">A mode has its name already, whatever the case of its letters: it says "Added" and can't be picked.</param>
    public sealed record Example(string Name, string Instruction, bool IsAdded);

    /// <summary><paramref name="starters"/> as New mode offers them beside <paramref name="modes"/>, in their order.</summary>
    public static List<Example> Examples(IEnumerable<CustomModes.Starter> starters, IEnumerable<CustomMode> modes)
    {
        var taken = Names(modes);
        return starters.Select(starter => new Example(starter.Name, starter.Instruction, taken.Contains(Key(starter.Name)))).ToList();
    }

    /// <summary>
    /// <paramref name="name"/> for a new mode beside <paramref name="modes"/>: as it is, or with the first number no mode has
    /// it with ("New mode 2"), cut so it's never longer than a name may be.
    /// </summary>
    public static string FreeName(string name, IEnumerable<CustomMode> modes)
    {
        var taken = Names(modes);
        var basis = CustomModes.TrimmedName(name);
        var free = Cut(basis, CustomModes.NameLimit);
        for (var number = 2; taken.Contains(Key(free)); number++)
        {
            var end = $" {number}";
            free = CustomModes.TrimmedName(Cut(basis, CustomModes.NameLimit - end.Length)) + end;
        }
        return free;
    }

    /// <summary>
    /// Whether a mode made blank stays when its editor is left with <paramref name="instruction"/> in its field: a mode
    /// without one does nothing. One without a name stays, under the name it was given.
    /// </summary>
    public static bool KeepsBlank(string instruction) => CustomModes.TrimmedInstruction(instruction).Length > 0;

    /// <summary>Whether the mode <paramref name="id"/> can go <paramref name="steps"/> places down the list (up when negative).</summary>
    public static bool CanMove(string id, int steps, IReadOnlyList<CustomMode> modes)
    {
        var index = IndexOf(id, modes);
        return steps != 0 && index >= 0 && index + steps >= 0 && index + steps < modes.Count;
    }

    /// <summary>
    /// <paramref name="modes"/> with the mode <paramref name="id"/> moved <paramref name="steps"/> places down (up when
    /// negative), the others in their order; as they are when it can't go there.
    /// </summary>
    public static List<CustomMode> Moved(string id, int steps, IReadOnlyList<CustomMode> modes)
    {
        var list = modes.ToList();
        if (!CanMove(id, steps, modes)) return list;
        var index = IndexOf(id, modes);
        var mode = list[index];
        list.RemoveAt(index);
        list.Insert(index + steps, mode);
        return list;
    }

    private static int IndexOf(string id, IReadOnlyList<CustomMode> modes)
    {
        for (var index = 0; index < modes.Count; index++)
            if (modes[index].Id == id) return index;
        return -1;
    }

    /// <summary>The first <paramref name="count"/> characters of <paramref name="text"/>, whole ones (an emoji counts one).</summary>
    private static string Cut(string text, int count)
    {
        var info = new System.Globalization.StringInfo(text);
        return info.LengthInTextElements <= count ? text : info.SubstringByTextElements(0, count);
    }

    private static string Key(string name) => CustomModes.TrimmedName(name).ToLowerInvariant();

    private static HashSet<string> Names(IEnumerable<CustomMode> modes) => modes.Select(mode => Key(mode.Name)).ToHashSet();
}
