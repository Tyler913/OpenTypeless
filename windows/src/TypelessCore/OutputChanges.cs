using System.Globalization;

namespace TypelessCore;

/// <summary>
/// What a recording changed on one output (see <see cref="OtherAudio"/>), to undo: the volume it had and what it was
/// lowered to. Neither for a mute.
/// </summary>
public sealed record OutputChange(string DeviceId, float? Volume = null, float? Lowered = null);

/// <summary>
/// The outputs still to be put back, one change each. An output that goes away while it's muted (headphones switched off
/// mid-recording) keeps its mute, and came back silent: so a change that can't be undone stays on the list until its
/// output is there again.
/// </summary>
public static class OutputChanges
{
    /// <summary>More than anyone has of them; the oldest goes.</summary>
    public const int Limit = 8;

    /// <summary><paramref name="list"/> with <paramref name="change"/>, in place of one on the same output.</summary>
    public static IReadOnlyList<OutputChange> Adding(OutputChange change, IReadOnlyList<OutputChange> list) =>
        list.Where(other => other.DeviceId != change.DeviceId).Append(change).TakeLast(Limit).ToList();

    /// <summary>
    /// Undoes each change, and answers with the ones left for another time: those <paramref name="undo"/> says couldn't be
    /// undone (false), and the one on <paramref name="running"/>, the output a recording under way has changed.
    /// </summary>
    public static IReadOnlyList<OutputChange> Undoing(IReadOnlyList<OutputChange> list, string? running, Func<OutputChange, bool> undo) =>
        list.Where(change => change.DeviceId == running || !undo(change)).ToList();

    /// <summary>
    /// The list as the marker file keeps it, a block of lines each with an empty line between: the endpoint ID alone for a
    /// mute, or <c>lower</c>, the ID, the volume it had and what it was lowered to. One change is the file as versions
    /// before the list wrote and read it.
    /// </summary>
    public static string Format(IReadOnlyList<OutputChange> list) =>
        string.Join("\n\n", list.Select(change => change is { Volume: { } volume, Lowered: { } lowered }
            ? string.Join("\n", "lower", change.DeviceId, volume.ToString("R", CultureInfo.InvariantCulture),
                          lowered.ToString("R", CultureInfo.InvariantCulture))
            : change.DeviceId));

    /// <summary>The list in a marker file; a block that can't be read is left out.</summary>
    public static IReadOnlyList<OutputChange> Parse(string text)
    {
        var list = new List<OutputChange>();
        foreach (var block in text.ReplaceLineEndings("\n").Split("\n\n"))
        {
            var lines = block.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 4 && lines[0] == "lower")
            {
                if (float.TryParse(lines[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var volume)
                    && float.TryParse(lines[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var lowered))
                {
                    list.Add(new OutputChange(lines[1], volume, lowered));
                }
            }
            else if (lines.Length == 1)
            {
                list.Add(new OutputChange(lines[0]));
            }
        }
        return list;
    }
}
