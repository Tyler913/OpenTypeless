namespace TypelessCore;

/// <summary>
/// Which picture a mode of the speaker's own has in the lists (4.0, WO-216): the ready-made mode's it was made from, kept as its
/// instruction is changed; any other has one of its own. It isn't chosen. The same as macOS' <c>ModeIcon</c>, with shared cases
/// in <c>testdata/mode-icon-cases.json</c>; each app has its own drawing for each.
/// </summary>
public enum ModeIcon
{
    /// <summary>A mode written from nothing.</summary>
    Own, Email, Bullets, Meeting, Formal, Prompt, Commit,
}

public static class ModeIcons
{
    /// <summary>The icon of <paramref name="mode"/>: the starter's noted in it, or whose instruction it still has.</summary>
    public static ModeIcon Of(CustomMode mode) => Parse(StarterOf(mode)?.Id);

    /// <summary>The icon of the starter <paramref name="starter"/> names; <see cref="ModeIcon.Own"/> for none, and one this version doesn't know.</summary>
    public static ModeIcon Parse(string? starter) => starter switch
    {
        "email" => ModeIcon.Email,
        "bullets" => ModeIcon.Bullets,
        "meeting" => ModeIcon.Meeting,
        "formal" => ModeIcon.Formal,
        "prompt" => ModeIcon.Prompt,
        "commit" => ModeIcon.Commit,
        _ => ModeIcon.Own,
    };

    /// <summary>The ready-made mode <paramref name="mode"/> was made from; null for any other.</summary>
    public static CustomModes.Starter? StarterOf(CustomMode mode) =>
        CustomModes.Starters.FirstOrDefault(starter => starter.Id == mode.Starter)
        ?? CustomModes.Starters.FirstOrDefault(starter => starter.Instruction == CustomModes.TrimmedInstruction(mode.Instruction));

    /// <summary>Its name in the shared cases: "email", "own".</summary>
    public static string RawValue(this ModeIcon icon) => icon.ToString().ToLowerInvariant();
}
