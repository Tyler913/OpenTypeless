namespace TypelessCore;

/// <summary>
/// The speaker's own modes as a list (WO-188): what New mode offers, the name a new one gets, whether a blank one that's
/// left is kept, a mode moved up or down, and a copy of one (WO-202). The order is the array's, and every place that lists the modes follows it.
/// The same as macOS' <c>ModeList</c>; both test suites read <c>testdata/mode-list-cases.json</c>.
/// </summary>
public static class ModeList
{
    /// <summary>An example New mode offers.</summary>
    /// <param name="Name">Its name.</param>
    /// <param name="Instruction">What it asks for.</param>
    /// <param name="Line">What it makes, in a few words (WO-202).</param>
    /// <param name="IsAdded">A mode has its name already, whatever the case of its letters: it says "Added" and can't be picked.</param>
    public sealed record Example(string Name, string Instruction, string Line, bool IsAdded);

    /// <summary><paramref name="starters"/> as New mode offers them beside <paramref name="modes"/>, in their order.</summary>
    public static List<Example> Examples(IEnumerable<CustomModes.Starter> starters, IEnumerable<CustomMode> modes)
    {
        var taken = Names(modes);
        return starters.Select(starter => new Example(starter.Name, starter.Instruction, starter.Line, taken.Contains(Key(starter.Name)))).ToList();
    }

    /// <summary>
    /// <paramref name="name"/> for a new mode beside <paramref name="modes"/>: as it is, or with the first number no mode has
    /// it with ("New mode 2"), cut so it's never longer than a name may be.
    /// </summary>
    public static string FreeName(string name, IEnumerable<CustomMode> modes)
    {
        var taken = Names(modes);
        var basis = CustomModes.TrimmedName(name);
        var whole = Cut(basis, CustomModes.NameLimit);
        return taken.Contains(Key(whole)) ? Numbered(basis, 2, taken) : whole;
    }

    /// <summary><paramref name="basis"/> with the first number from <paramref name="first"/> up no mode has it with, cut so it's never longer than a name may be.</summary>
    private static string Numbered(string basis, int first, HashSet<string> taken)
    {
        for (var number = first; ; number++)
        {
            var end = $" {number}";
            var free = CustomModes.TrimmedName(Cut(basis, CustomModes.NameLimit - end.Length)) + end;
            if (!taken.Contains(Key(free))) return free;
        }
    }

    /// <summary>
    /// The name of a copy of the mode called <paramref name="name"/> (WO-202): "Email reply" gives "Email reply 2", and the copy
    /// "Email reply 2" gives "Email reply 3" while "Email reply" is there too; a number that's the name's own stays ("Report
    /// 2026 2").
    /// </summary>
    public static string CopyName(string name, IEnumerable<CustomMode> modes)
    {
        var taken = Names(modes);
        var basis = CustomModes.TrimmedName(name);
        if (basis.LastIndexOf(' ') is var space and > 0)
        {
            var number = basis[(space + 1)..];
            var original = CustomModes.TrimmedName(basis[..space]);
            // As Numbered writes them: 2 to 99, no zero first.
            if (number.Length is 1 or 2 && number.All(char.IsAsciiDigit) && number[0] != '0'
                && int.Parse(number, System.Globalization.CultureInfo.InvariantCulture) is var copy and >= 2 && taken.Contains(Key(original)))
                return Numbered(original, copy + 1, taken);
        }
        return Numbered(basis, 2, taken);
    }

    /// <summary>
    /// <paramref name="modes"/> with a copy of the mode <paramref name="id"/> right after it (WO-202), everything it has but its
    /// ID, <paramref name="newId"/>, and its name (<see cref="CopyName"/>); its key is kept elsewhere and stays its own. Null when
    /// there are <see cref="CustomModes.Limit"/> modes or none is <paramref name="id"/>.
    /// </summary>
    public static List<CustomMode>? Duplicating(string id, string newId, IReadOnlyList<CustomMode> modes)
    {
        var index = IndexOf(id, modes);
        if (modes.Count >= CustomModes.Limit || index < 0) return null;
        var list = modes.ToList();
        list.Insert(index + 1, modes[index] with { Id = newId, Name = CopyName(modes[index].Name, modes) });
        return list;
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

    /// <summary>
    /// <paramref name="modes"/> with the mode <paramref name="id"/> dragged to the place <paramref name="index"/> in the list
    /// after it (4.0), the first or the last for one past an end, the others in their order; as they are when none is
    /// <paramref name="id"/>. macOS: <c>moved(_:to:in:)</c>.
    /// </summary>
    public static List<CustomMode> MovedTo(string id, int index, IReadOnlyList<CustomMode> modes)
    {
        var from = IndexOf(id, modes);
        return from < 0 ? modes.ToList() : Moved(id, Math.Clamp(index, 0, modes.Count - 1) - from, modes);
    }

    /// <summary>
    /// What <paramref name="mode"/> does, in the list's one line under its name (4.0): its starter's line while the instruction
    /// is still the starter's, in the app's language; else the instruction, its start on one line.
    /// </summary>
    public static string LineOf(CustomMode mode)
    {
        var own = CustomModes.TrimmedInstruction(mode.Instruction);
        return CustomModes.Starters.FirstOrDefault(starter => starter.Instruction == own)?.Line ?? ListLine.StartOf(own);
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
