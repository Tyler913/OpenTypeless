namespace TypelessCore;

/// <summary>
/// What Esc stops; the capsule's ✕, and its ■ while it works, too, but for a redo's own, which always stop the redo.
/// testdata/session-cases.json "escapes" holds the cases both apps share.
/// </summary>
public enum EscapeTarget
{
    /// <summary>The dictation being recorded or processed (see <see cref="DictationSession.Escape"/>).</summary>
    Dictation,
    /// <summary>A question's card, between dictations (WO-75).</summary>
    AskCard,
    /// <summary>A redo, while its capsule shows between dictations (WO-167).</summary>
    Redo,
    /// <summary>Nothing that shows: the key goes on to the app in front.</summary>
    Nothing,
}

public static class EscapeTargets
{
    /// <param name="phase">Where the dictation stands.</param>
    /// <param name="askCardShown">A question's card is up; it goes before a redo under it.</param>
    /// <param name="redoShown">The capsule is a redo's (<see cref="RedoRuns.ShowsCapsule"/>).</param>
    public static EscapeTarget Of(SessionPhase phase, bool askCardShown, bool redoShown) =>
        phase != SessionPhase.Idle ? EscapeTarget.Dictation
        : askCardShown ? EscapeTarget.AskCard
        : redoShown ? EscapeTarget.Redo : EscapeTarget.Nothing;

    /// <summary>Whether the keyboard hook keeps this Esc from the app in front.</summary>
    public static bool KeepsKey(this EscapeTarget target) => target != EscapeTarget.Nothing;

    /// <summary>Its name, the same as on macOS.</summary>
    public static string RawValue(this EscapeTarget target) => target switch
    {
        EscapeTarget.Dictation => "dictation",
        EscapeTarget.AskCard => "askCard",
        EscapeTarget.Redo => "redo",
        _ => "nothing",
    };
}

/// <summary>
/// The redo under way (WO-167): one at a time, and stopped as soon as Esc says so, not when its request has wound down.
/// Each has a number, so an answer that comes back for one that was stopped is told from the one under way and dropped. UI
/// thread only. The same as macOS'.
/// </summary>
public sealed class RedoRuns
{
    private int _count;

    /// <summary>The number of the redo under way; null between redos.</summary>
    public int? Current { get; private set; }

    /// <summary>
    /// The capsule shows the redo's progress, with ✕ and ■: from when it goes up until a dictation takes the capsule, for
    /// good, or the redo is over.
    /// </summary>
    public bool ShowsCapsule { get; private set; }

    public bool IsRunning => Current != null;

    /// <summary>A redo starts: its number; null while another one is under way.</summary>
    public int? Start()
    {
        if (IsRunning) return null;
        Current = ++_count;
        ShowsCapsule = false;
        return Current;
    }

    /// <summary>The capsule went up for the redo under way.</summary>
    public void CapsuleShown() => ShowsCapsule = IsRunning;

    /// <summary>A dictation took the capsule: the redo goes on without it.</summary>
    public void CapsuleTaken() => ShowsCapsule = false;

    /// <summary>Whether the redo <paramref name="run"/> is still wanted.</summary>
    public bool IsCurrent(int run) => Current == run;

    /// <summary>The redo <paramref name="run"/> is over. False, and nothing changes, when it had been stopped.</summary>
    public bool End(int run) => Current == run && Stop();

    /// <summary>Stops the redo under way; false when there's none. Another can start at once.</summary>
    public bool Stop()
    {
        if (!IsRunning) return false;
        Current = null;
        ShowsCapsule = false;
        return true;
    }
}
