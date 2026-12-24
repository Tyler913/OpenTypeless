namespace TypelessCore;

/// <summary>
/// The outline a mode has in Modes' list, on Home and in the panel (4.0): a built-in one's own, and for one of the speaker's
/// the one of the starter it was made from, which nobody chooses. Each app draws it from its own symbols. The same as macOS'
/// <c>ModeIcon</c>; both test suites read <c>testdata/mode-list-cases.json</c>.
/// </summary>
public enum ModeIcon
{
    Dictate,
    Ask,
    Edit,
    Translate,
    /// <summary>The speaker's own, by what the starter writes: a reply.</summary>
    Mail,
    /// <summary>Short points.</summary>
    Points,
    /// <summary>Minutes of a meeting.</summary>
    Notes,
    /// <summary>A formal letter.</summary>
    Formal,
    /// <summary>A prompt for an AI.</summary>
    Prompt,
    /// <summary>A commit message.</summary>
    Code,
    /// <summary>A mode made blank, or of a starter this version doesn't know.</summary>
    Own,
}

/// <summary>Which <see cref="ModeIcon"/> a mode has.</summary>
public static class ModeIcons
{
    /// <summary>
    /// The icon of <paramref name="mode"/>: the starter's noted in it, else the one whose instruction it still has (as
    /// <see cref="ModeSamples.Starter(CustomMode)"/>).
    /// </summary>
    public static ModeIcon Of(CustomMode mode)
    {
        if (OfStarter(mode.Starter?.Trim()) is { } made) return made;
        var own = CustomModes.TrimmedInstruction(mode.Instruction);
        return OfStarter(CustomModes.Starters.FirstOrDefault(starter => starter.Instruction == own)?.Id) ?? ModeIcon.Own;
    }

    /// <summary>The icon of the starter with this ID; null for one this version doesn't know.</summary>
    public static ModeIcon? OfStarter(string? id) => id switch
    {
        "email" => ModeIcon.Mail,
        "bullets" => ModeIcon.Points,
        "meeting" => ModeIcon.Notes,
        "formal" => ModeIcon.Formal,
        "prompt" => ModeIcon.Prompt,
        "commit" => ModeIcon.Code,
        _ => null,
    };
}
