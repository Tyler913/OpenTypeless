namespace TypelessCore;

/// <summary>
/// What a recording is for: plain dictation, a translation (see <see cref="TranslationTarget"/>), or an edit of the text
/// selected in the app in front (see <see cref="SelectionCommand"/>), which the translation and command chords (see
/// <see cref="ModeChords{TMode}"/>) switch it to while recording; or a question asked by voice (see
/// <see cref="AskCommand"/>), which only the Ask shortcut starts (see <see cref="DictationSession.AskDown"/>), and nothing
/// switches a recording to or from; or one of the speaker's own modes (WO-124, see <see cref="CustomModes"/>), which only its
/// key starts (<see cref="DictationSession.ModeDown"/>), its slot in <see cref="DictationSession.CustomSlot"/>.
/// </summary>
public enum RecordingMode { Dictation, Translate, Command, Ask, Custom }

public static class RecordingModes
{
    public static readonly RecordingMode[] All = Enum.GetValues<RecordingMode>();

    /// <summary>Its name, the same as on macOS.</summary>
    public static string RawValue(this RecordingMode mode) => mode switch
    {
        RecordingMode.Translate => "translate",
        RecordingMode.Command => "command",
        RecordingMode.Ask => "ask",
        RecordingMode.Custom => "custom",
        _ => "dictation",
    };

    /// <summary>
    /// Recorded while a key of its own is held, not the dictation key: a question's or a custom mode's. No chord switches
    /// it, and the dictation key's release doesn't end it.
    /// </summary>
    public static bool IsHeldMode(this RecordingMode mode) => mode is RecordingMode.Ask or RecordingMode.Custom;
}

/// <summary>Where a dictation stands (see <see cref="DictationSession"/>).</summary>
public enum SessionPhase { Idle, Recording, Processing }

public static class SessionPhases
{
    public static readonly SessionPhase[] All = Enum.GetValues<SessionPhase>();

    /// <summary>Its name, the same as on macOS.</summary>
    public static string RawValue(this SessionPhase phase) => phase switch
    {
        SessionPhase.Recording => "recording",
        SessionPhase.Processing => "processing",
        _ => "idle",
    };
}

/// <summary>
/// What the app is to do next about a dictation, as <see cref="DictationSession"/> decides it. The app carries each out
/// with the microphone, the capsule, History and the paste; the session only says which, and in what order.
/// </summary>
public abstract record SessionEffect
{
    /// <summary>
    /// Open the microphone and start a dictation; the app reports <see cref="DictationSession.Began"/> once it is
    /// recording (nothing, when it couldn't start).
    /// </summary>
    public sealed record StartRecording : SessionEffect;
    /// <summary>
    /// Stop recording and process what was said, or throw it away as an accidental tap
    /// (<see cref="DictationSession.IsAccidental"/>).
    /// </summary>
    public sealed record FinishRecording : SessionEffect;
    /// <summary>
    /// The running recording becomes this mode's, while that mode is still switched on; the app reports
    /// <see cref="DictationSession.Switched"/> when it did.
    /// </summary>
    public sealed record SwitchMode(RecordingMode Mode) : SessionEffect;
    /// <summary>
    /// The running recording becomes the speaker's own mode with this <see cref="CustomMode.Id"/>, or (null) plain
    /// dictation, picked with a digit (WO-207, see <see cref="ModeDigits"/>); the app reports
    /// <see cref="DictationSession.Switched"/>.
    /// </summary>
    public sealed record RunMode(string? Id) : SessionEffect;
    /// <summary>
    /// The dictation key was pressed again in a hands-free recording that digits could still go on in (WO-221): it ends as the
    /// key comes up, and the app counts its wait from now (<see cref="TranscriptionPipeline.StopPressed"/>).
    /// </summary>
    public sealed record StopPressed : SessionEffect;
    /// <summary>A digit came with that press: the recording goes on as if it hadn't been.</summary>
    public sealed record StopTakenBack : SessionEffect;
    /// <summary>
    /// Stop without inserting anything: a recording is thrown away, a dictation being processed keeps what was
    /// transcribed, as cancelled. Silently: without "Cancelled" in the capsule.
    /// </summary>
    public sealed record Cancel(bool Silently) : SessionEffect;
    /// <summary>Esc on a long recording: stop and insert nothing, but keep it (see <see cref="CancelPolicy"/>).</summary>
    public sealed record KeepCancelled : SessionEffect;
    /// <summary>The "Paste last dictation" that was waiting has been dropped, and does nothing more.</summary>
    public sealed record PasteLastDropped : SessionEffect;
    /// <summary>Carry out an action's shortcut.</summary>
    public sealed record Perform(ShortcutAction Action) : SessionEffect;

    /// <summary>The effect by name, the same on both platforms (<c>testdata/session-cases.json</c> and the session log).</summary>
    public string Name => this switch
    {
        StartRecording => "startRecording",
        FinishRecording => "finishRecording",
        SwitchMode switched => "switchMode:" + switched.Mode.RawValue(),
        RunMode run => "runMode:" + (run.Id ?? RecordingMode.Dictation.RawValue()),
        StopPressed => "stopPressed",
        StopTakenBack => "stopTakenBack",
        Cancel cancelled => cancelled.Silently ? "cancel:silently" : "cancel",
        KeepCancelled => "keepCancelled",
        PasteLastDropped => "pasteLastDropped",
        Perform performed => "perform:" + performed.Action.RawValue(),
        _ => GetType().Name,
    };
}

/// <summary>
/// Where one dictation stands, and what each key, click and system event does to it: the decisions of the app's
/// <c>SessionController</c>, without the microphone, the capsule, History or the paste, so both apps make them the same
/// way and <c>testdata/session-cases.json</c> can check them.
///
/// The app tells it what happened (<see cref="HotkeyDown"/>, <see cref="Escape"/>, <see cref="Locked"/>…) and carries
/// out the effects it answers with, in order. What the app alone can know it reports as it happens: that the microphone
/// opened (<see cref="Began"/>), that a recording is being processed (<see cref="Processing"/>), that the dictation is
/// over (<see cref="Ended"/>). Nothing here waits, reads a clock or touches the system: every time and length comes in
/// with the call.
/// </summary>
public sealed class DictationSession
{
    private static readonly SessionEffect[] Nothing = Array.Empty<SessionEffect>();

    private static SessionEffect[] Only(SessionEffect effect) => new[] { effect };

    /// <summary>The phase has changed. Raised last, once everything that changes with it has.</summary>
    public event Action? PhaseChanged;

    public SessionPhase Phase { get; private set; } = SessionPhase.Idle;
    /// <summary>
    /// Which dictation is current: bumped whenever one ends or is cancelled, so work still out for an earlier one (its
    /// paste, its Enter, its reset) can tell it's no longer wanted and leaves the next dictation alone.
    /// </summary>
    public int Generation { get; private set; }
    /// <summary>When the hotkey went down, by the key event's own time (see <see cref="HotkeyPress"/>).</summary>
    public double? PressedAt { get; private set; }
    public bool HandsFree { get; private set; }
    /// <summary>The next recording starts hands-free: a link asked for it (see <see cref="StartRequested"/>), and no key will be let go of.</summary>
    private bool _startsHandsFree;
    /// <summary>The next recording is a question (see <see cref="AskDown"/>, <see cref="AskRequested"/>).</summary>
    private bool _startsAsk;
    /// <summary>The next recording is the custom mode of this slot's (see <see cref="ModeDown"/>).</summary>
    private int? _startsCustom;
    /// <summary>The slot (1 to 6) of the custom mode the running recording is for (WO-124); null for any other.</summary>
    public int? CustomSlot { get; private set; }
    /// <summary>What the running recording is for; plain dictation at every start.</summary>
    public RecordingMode Mode { get; private set; } = RecordingMode.Dictation;
    /// <summary>
    /// The speaker's own mode (<see cref="CustomMode.Id"/>) a recording made with the dictation key is finished in: the one
    /// the app's profile runs (WO-135), or the one picked last with a digit (WO-207); null for the clean-up.
    /// <see cref="Mode"/> is Dictation meanwhile: the key's release ends it as any dictation.
    /// </summary>
    public string? OwnMode { get; private set; }
    /// <summary>
    /// Digits pick modes (<see cref="ModeDigits.Offered"/>), and in a hands-free recording they're pressed with the
    /// dictation key held again: its press then ends the recording only as it's let go of, or once it was held for
    /// <see cref="StopHoldLimit"/>, and not when a digit came with it (WO-207).
    /// </summary>
    public bool DigitsHoldStop { get; set; }
    /// <summary>
    /// How long the dictation key, held again in a hands-free recording, waits for a digit, in seconds: held longer, it
    /// means stop, and the recording ends without waiting for the release (see <see cref="StopHeld"/>).
    /// </summary>
    public const double StopHoldLimit = 1;
    /// <summary>The dictation key is held again in a hands-free recording, which ends as it's let go of (see <see cref="DigitsHoldStop"/>).</summary>
    private bool _stopWaits;
    /// <summary>Counts those presses.</summary>
    private int _stopPresses;
    /// <summary>A digit came with it: the recording goes on.</summary>
    private bool _digitCame;
    /// <summary>
    /// A press of the dictation key ended the recording, and it hasn't been let go of: a digit with it was meant for the
    /// dictation, and mustn't land in the text (<see cref="ModeDigits.Run.Ended"/>).
    /// </summary>
    private bool _endedByPress;
    /// <summary>
    /// The send key that ended this recording (see <see cref="TypelessCore.SendKey"/>): pressed in the app once the text
    /// is pasted there, for this dictation only. Off unless it was pressed.
    /// </summary>
    public SendKey SendKey { get; private set; } = SendKey.Off;
    /// <summary>Between the session locking (or sleep) and unlocking.</summary>
    public bool IsLocked { get; private set; }
    /// <summary>
    /// False when retrying from History, once the screen locked, or when the key was let go of in an app with other
    /// settings: the result goes to the clipboard instead.
    /// </summary>
    public bool DeliversByPaste { get; private set; } = true;
    /// <summary>
    /// Why <see cref="DeliversByPaste"/> is false, for whether the text is also kept in the Scratchpad (see
    /// <see cref="ScratchpadCapture"/>).
    /// </summary>
    public ScratchpadCapture.Outcome NoPasteReason { get; private set; } = ScratchpadCapture.Outcome.FromHistory;
    /// <summary>
    /// The "Paste last dictation" waiting for its keys to be let go, or pasting, by its number. A new dictation, Esc or
    /// the session locking drops it (null), and what it still had to do is left undone.
    /// </summary>
    public int? PendingPasteLast { get; private set; }
    private int _pasteLastCount;
    /// <summary>Second keys that switch the recording's mode while the hotkey is held (see <see cref="ModeChords{TMode}"/>).</summary>
    public ModeChords<RecordingMode> Chords { get; set; } = new();

    // MARK: - What happened

    /// <summary>
    /// The dictation hotkey went down. Between dictations it starts one, and whoever pressed it is at the keyboard: the
    /// session is unlocked, whatever notification was missed, and a "Paste last dictation" still waiting gives way. In a
    /// hands-free recording it ends it. Otherwise (held down already, or the last dictation still being processed)
    /// nothing.
    /// </summary>
    public IReadOnlyList<SessionEffect> HotkeyDown()
    {
        _endedByPress = false;
        switch (Phase)
        {
            case SessionPhase.Idle:
                IsLocked = false;
                _startsHandsFree = false;
                _startsAsk = false;
                _startsCustom = null;
                var effects = new List<SessionEffect>(DropPasteLast());
                effects.Add(new SessionEffect.StartRecording());
                return effects;
            case SessionPhase.Recording when HandsFree:
                if (!DigitsHoldStop || Mode.IsHeldMode())
                {
                    _endedByPress = true;
                    return Only(new SessionEffect.FinishRecording());
                }
                _stopWaits = true;
                _stopPresses++;
                _digitCame = false;
                return Only(new SessionEffect.StopPressed());
            default:
                return Nothing;
        }
    }

    /// <summary>
    /// The press that waits, in a hands-free recording, for a digit or its release, by its number; null when none does.
    /// The app reports it with <see cref="StopHeld"/> once it has waited for <see cref="StopHoldLimit"/>.
    /// </summary>
    public int? WaitingStop => _stopWaits ? _stopPresses : null;

    /// <summary>
    /// The dictation key has been held for <see cref="StopHoldLimit"/> since the press <paramref name="press"/>: without a
    /// digit so far, it means stop. Nothing when it was let go of meanwhile, or the recording ended some other way.
    /// </summary>
    public IReadOnlyList<SessionEffect> StopHeld(int press)
    {
        if (Phase != SessionPhase.Recording || !_stopWaits || press != _stopPresses || _digitCame) return Nothing;
        _stopWaits = false;
        _endedByPress = true;
        return Only(new SessionEffect.FinishRecording());
    }

    /// <summary>
    /// The dictation hotkey was let go of at <paramref name="at"/>: a tap makes the recording hands-free, a hold ends it,
    /// and so does letting go of it when it was held again hands-free (see <see cref="DigitsHoldStop"/>). A question's
    /// recording goes by the Ask shortcut's keys instead (see <see cref="AskUp"/>). Told at every release, whatever the phase.
    /// </summary>
    public IReadOnlyList<SessionEffect> HotkeyUp(double at)
    {
        _endedByPress = false;
        if (_stopWaits)
        {
            _stopWaits = false;
            return Phase == SessionPhase.Recording && !_digitCame ? Only(new SessionEffect.FinishRecording()) : Nothing;
        }
        if (Phase != SessionPhase.Recording || Mode.IsHeldMode() || HandsFree || PressedAt is not { } pressedAt) return Nothing;
        if (HotkeyPress.IsTap(pressedAt, at))
        {
            HandsFree = true;
            return Nothing;
        }
        return Only(new SessionEffect.FinishRecording());
    }

    /// <summary>
    /// Another key went down at <paramref name="at"/> while recording: a registered chord switches the recording's mode
    /// (not to the one it has); otherwise, soon after the press, it makes a key combination with the hotkey, which isn't
    /// a dictation.
    /// </summary>
    public IReadOnlyList<SessionEffect> OtherKey(int keyCode, double at)
    {
        // A question is asked on its own shortcut, not with the hotkey held: there's no chord, nor a combination with it.
        if (Phase != SessionPhase.Recording || Mode.IsHeldMode() || PressedAt is not { } pressedAt) return Nothing;
        // The key held again to end a hands-free recording, and no digit so far: it ends now, before that key does anything
        // in the app in front, as it did when the press itself ended it.
        if (_stopWaits)
        {
            if (_digitCame) return Nothing;
            _stopWaits = false;
            return Only(new SessionEffect.FinishRecording());
        }
        switch (Chords.OtherKey(keyCode, pressedAt, at, HandsFree))
        {
            case OtherKeyOutcome<RecordingMode>.SwitchMode chord when chord.Mode != Mode:
                return Only(new SessionEffect.SwitchMode(chord.Mode));
            case OtherKeyOutcome<RecordingMode>.Cancel:
                return Only(new SessionEffect.Cancel(true));
            default:
                return Nothing;
        }
    }

    /// <summary>
    /// A digit went down that the keyboard kept for the dictation (WO-207, see <see cref="ModeDigits.Takes"/>): the
    /// recording becomes that one's of <paramref name="modes"/>, or with 0 plain dictation, whatever it was before. Nothing
    /// for the mode it has, for a digit without a mode that can run, and for a recording on a key of its own.
    /// </summary>
    public IReadOnlyList<SessionEffect> DigitDown(int digit, IReadOnlyList<CustomMode> modes)
    {
        if (Phase != SessionPhase.Recording || Mode.IsHeldMode()) return Nothing;
        var effects = new List<SessionEffect>();
        if (_stopWaits && !_digitCame)
        {
            _digitCame = true;
            effects.Add(new SessionEffect.StopTakenBack());
        }
        if (ModeDigits.Picked(digit, modes) is { } pick && (Mode != RecordingMode.Dictation || pick.Id != OwnMode))
        {
            effects.Add(new SessionEffect.RunMode(pick.Id));
        }
        return effects;
    }

    /// <summary>What the keyboard is to know about the dictation, for the digits.</summary>
    public ModeDigits.Run DigitRun => Phase switch
    {
        not SessionPhase.Recording when _endedByPress => ModeDigits.Run.Ended,
        SessionPhase.Idle => ModeDigits.Run.Idle,
        SessionPhase.Recording when !Mode.IsHeldMode() => HandsFree ? ModeDigits.Run.HandsFree : ModeDigits.Run.Held,
        _ => ModeDigits.Run.Other,
    };

    /// <summary>
    /// A link asked for a dictation (see <see cref="AppLink"/>): between dictations one starts as with the hotkey,
    /// hands-free from the start, since no key will be let go of. Not while the session is locked, nor while one is under way.
    /// </summary>
    public IReadOnlyList<SessionEffect> StartRequested()
    {
        if (Phase != SessionPhase.Idle || IsLocked) return Nothing;
        _startsHandsFree = true;
        _startsAsk = false;
        _startsCustom = null;
        var effects = new List<SessionEffect>(DropPasteLast());
        effects.Add(new SessionEffect.StartRecording());
        return effects;
    }

    // MARK: - Asking by voice

    /// <summary>
    /// The Ask shortcut went down (see <see cref="AskCommand"/>): it works as the hotkey does, for a question. Between
    /// dictations it starts one, which is a question once it records (see <see cref="Began"/>); in a question being
    /// recorded hands-free it ends it. Otherwise nothing: not while a dictation is recorded or processed, whose recording
    /// it can't turn into a question.
    /// </summary>
    public IReadOnlyList<SessionEffect> AskDown()
    {
        switch (Phase)
        {
            case SessionPhase.Idle:
                IsLocked = false;
                _startsHandsFree = false;
                _startsAsk = true;
                _startsCustom = null;
                var started = new List<SessionEffect>(DropPasteLast());
                started.Add(new SessionEffect.StartRecording());
                return started;
            case SessionPhase.Recording when HandsFree && Mode == RecordingMode.Ask:
                return Only(new SessionEffect.FinishRecording());
            default:
                return Nothing;
        }
    }

    /// <summary>The Ask shortcut was let go of at <paramref name="at"/>: a tap makes the question's recording hands-free, a hold ends it.</summary>
    public IReadOnlyList<SessionEffect> AskUp(double at)
    {
        if (Phase != SessionPhase.Recording || Mode != RecordingMode.Ask || HandsFree || PressedAt is not { } pressedAt) return Nothing;
        if (HotkeyPress.IsTap(pressedAt, at))
        {
            HandsFree = true;
            return Nothing;
        }
        return Only(new SessionEffect.FinishRecording());
    }

    /// <summary>
    /// Another key went down <paramref name="at"/> while the Ask shortcut, a modifier on its own (Right Ctrl…, WO-105),
    /// is held: soon after its press it makes a key combination (Right Ctrl + C), which isn't a question, and the
    /// recording stops as if it never started, as with the dictation key (<see cref="HotkeyPress.IsCombo"/>). Not once
    /// the question is recorded hands-free.
    /// </summary>
    public IReadOnlyList<SessionEffect> AskOtherKey(double at)
    {
        if (Phase != SessionPhase.Recording || Mode != RecordingMode.Ask || HandsFree || PressedAt is not { } pressedAt) return Nothing;
        return HotkeyPress.IsCombo(pressedAt, at) ? Only(new SessionEffect.Cancel(true)) : Nothing;
    }

    /// <summary>
    /// A question was asked for with no key to let go of (the tray panel's Ask tile): between dictations one starts,
    /// hands-free. Not while the session is locked, nor while one is under way.
    /// </summary>
    public IReadOnlyList<SessionEffect> AskRequested()
    {
        if (Phase != SessionPhase.Idle || IsLocked) return Nothing;
        _startsHandsFree = true;
        _startsAsk = true;
        _startsCustom = null;
        var requested = new List<SessionEffect>(DropPasteLast());
        requested.Add(new SessionEffect.StartRecording());
        return requested;
    }

    // MARK: - The speaker's own modes

    /// <summary>
    /// The key of the custom mode in <paramref name="slot"/> went down (WO-124): as Ask's does, between dictations it starts
    /// a recording, which is that mode's once it records (see <see cref="Began"/>). Otherwise nothing: not while anything is
    /// recorded or processed. A custom mode is never hands-free: it's held while speaking, as its release sends it.
    /// </summary>
    public IReadOnlyList<SessionEffect> ModeDown(int slot)
    {
        if (Phase != SessionPhase.Idle) return Nothing;
        IsLocked = false;
        _startsHandsFree = false;
        _startsAsk = false;
        _startsCustom = slot;
        var started = new List<SessionEffect>(DropPasteLast());
        started.Add(new SessionEffect.StartRecording());
        return started;
    }

    /// <summary>
    /// The key of the custom mode in <paramref name="slot"/> was let go of: the recording ends, and goes to the model with
    /// the mode's instruction (one too short is thrown away as an accidental tap, <see cref="IsAccidental"/>). Another
    /// slot's key, nothing.
    /// </summary>
    public IReadOnlyList<SessionEffect> ModeUp(int slot) =>
        Phase == SessionPhase.Recording && Mode == RecordingMode.Custom && CustomSlot == slot
            ? Only(new SessionEffect.FinishRecording())
            : Nothing;

    /// <summary>
    /// Another key went down <paramref name="at"/> while the custom mode's key in <paramref name="slot"/>, a modifier on
    /// its own, is held: soon after its press it makes a key combination, and the recording stops as if it never started,
    /// as with Ask's key.
    /// </summary>
    public IReadOnlyList<SessionEffect> ModeOtherKey(int slot, double at)
    {
        if (Phase != SessionPhase.Recording || Mode != RecordingMode.Custom || CustomSlot != slot || PressedAt is not { } pressedAt) return Nothing;
        return HotkeyPress.IsCombo(pressedAt, at) ? Only(new SessionEffect.Cancel(true)) : Nothing;
    }

    /// <summary>
    /// The recording is to end as letting go of the key would end it: the capsule's ↑, the longest recording reached, or
    /// the microphone gone.
    /// </summary>
    public IReadOnlyList<SessionEffect> FinishRequested() =>
        Phase == SessionPhase.Recording ? Only(new SessionEffect.FinishRecording()) : Nothing;

    /// <summary>
    /// The send key went down while recording (<paramref name="key"/>: the one chosen in Settings): the recording ends,
    /// and that key is pressed in the app once the text is in.
    /// </summary>
    public IReadOnlyList<SessionEffect> SendKeyDown(SendKey key)
    {
        if (Phase != SessionPhase.Recording || key == SendKey.Off) return Nothing;
        SendKey = key;
        return Only(new SessionEffect.FinishRecording());
    }

    /// <summary>Esc, or the capsule's ✕.</summary>
    /// <param name="recordedSeconds">How long the recording is so far, the pre-roll aside.</param>
    public IReadOnlyList<SessionEffect> Escape(double recordedSeconds)
    {
        switch (Phase)
        {
            case SessionPhase.Idle:
                return DropPasteLast();
            case SessionPhase.Recording when CancelPolicy.Keeps(recordedSeconds):
                return Only(new SessionEffect.KeepCancelled());
            default:
                return Only(new SessionEffect.Cancel(false));
        }
    }

    /// <summary>
    /// The session locked, or the computer is going to sleep. A recording stops as with Esc (a long one is kept), so the
    /// microphone isn't left open on the lock screen; a dictation being processed goes to the clipboard instead of into
    /// whatever has focus afterwards; a "Paste last dictation" still waiting is dropped.
    /// </summary>
    public IReadOnlyList<SessionEffect> Locked(double recordedSeconds)
    {
        IsLocked = true;
        var effects = new List<SessionEffect>(DropPasteLast());
        switch (Phase)
        {
            case SessionPhase.Recording:
                effects.AddRange(Escape(recordedSeconds));
                break;
            case SessionPhase.Processing:
                DeliverToClipboard(ScratchpadCapture.Outcome.Locked);
                break;
        }
        return effects;
    }

    /// <summary>The session was unlocked. False when it wasn't locked, and nothing changes.</summary>
    public bool Unlocked()
    {
        if (!IsLocked) return false;
        IsLocked = false;
        return true;
    }

    /// <summary>
    /// An action's shortcut was pressed: only between dictations. Ask is held like the hotkey, not carried out on its own
    /// (see <see cref="AskDown"/>): nothing here.
    /// </summary>
    public IReadOnlyList<SessionEffect> ActionPressed(ShortcutAction action) =>
        Phase == SessionPhase.Idle && !action.IsHeld() ? Only(new SessionEffect.Perform(action)) : Nothing;

    /// <summary>
    /// Command mode found the selection can't be edited, for the dictation that was <paramref name="generation"/>: while
    /// that one is still recording, in command mode, it stops as if it never started.
    /// </summary>
    public IReadOnlyList<SessionEffect> SelectionRefused(int generation) =>
        IsCurrent(generation) && Phase == SessionPhase.Recording && Mode == RecordingMode.Command
            ? Only(new SessionEffect.Cancel(true))
            : Nothing;

    // MARK: - What the app reports

    /// <summary>The microphone is open and the dictation is recording, its hotkey pressed at <paramref name="pressedAt"/>.</summary>
    public void Began(double pressedAt)
    {
        PressedAt = pressedAt;
        HandsFree = _startsHandsFree;
        _startsHandsFree = false;
        SendKey = SendKey.Off;
        Mode = _startsAsk ? RecordingMode.Ask : _startsCustom != null ? RecordingMode.Custom : RecordingMode.Dictation;
        CustomSlot = _startsAsk ? null : _startsCustom;
        OwnMode = null;
        _stopWaits = false;
        _endedByPress = false;
        _startsAsk = false;
        _startsCustom = null;
        DeliversByPaste = true;
        Enter(SessionPhase.Recording);
    }

    /// <summary>
    /// The running recording is <paramref name="mode"/>'s from now on; a dictation's, the speaker's own mode
    /// <paramref name="ownMode"/>'s (null: the clean-up).
    /// </summary>
    public void Switched(RecordingMode mode, string? ownMode = null)
    {
        Mode = mode;
        OwnMode = mode == RecordingMode.Dictation ? ownMode : null;
    }

    /// <summary>The recording has ended and is being transcribed.</summary>
    public void Processing() => Enter(SessionPhase.Processing);

    /// <summary>A saved dictation is being run again, as <paramref name="mode"/>.</summary>
    /// <param name="paste">Whether its text goes to the cursor, or (from History) to the clipboard.</param>
    public void Retrying(bool paste, RecordingMode mode)
    {
        DeliversByPaste = paste;
        NoPasteReason = ScratchpadCapture.Outcome.FromHistory;
        Mode = mode;
        Enter(SessionPhase.Processing);
    }

    /// <summary>This dictation's text goes to the clipboard, not to the cursor.</summary>
    public void DeliverToClipboard(ScratchpadCapture.Outcome reason)
    {
        DeliversByPaste = false;
        NoPasteReason = reason;
    }

    /// <summary>The dictation is over: delivered, failed, cancelled or thrown away. Work still out for it isn't current any more.</summary>
    public void Ended()
    {
        Generation++;
        PressedAt = null;
        HandsFree = false;
        _startsHandsFree = false;
        _startsAsk = false;
        _startsCustom = null;
        CustomSlot = null;
        OwnMode = null;
        _stopWaits = false;
        SendKey = SendKey.Off;
        Mode = RecordingMode.Dictation;
        Enter(SessionPhase.Idle);
    }

    /// <summary>Whether <paramref name="generation"/> is still the dictation under way (or, between dictations, the one to come).</summary>
    public bool IsCurrent(int generation) => generation == Generation;

    private void Enter(SessionPhase phase)
    {
        if (Phase == phase) return;
        Phase = phase;
        PhaseChanged?.Invoke();
    }

    // MARK: - An accidental tap

    /// <summary>A recording shorter than this was a slip of the finger: it's thrown away, with no entry in History.</summary>
    public const double AccidentalSeconds = 0.4;

    /// <param name="recordedSeconds">How long the recording is, the pre-roll aside.</param>
    public static bool IsAccidental(double recordedSeconds) => recordedSeconds < AccidentalSeconds;

    // MARK: - Paste last dictation

    /// <summary>
    /// A "Paste last dictation" was asked for: its number, or null while a dictation is under way or another one is
    /// still waiting.
    /// </summary>
    public int? BeginPasteLast()
    {
        if (Phase != SessionPhase.Idle || PendingPasteLast != null) return null;
        PendingPasteLast = ++_pasteLastCount;
        return PendingPasteLast;
    }

    /// <summary>The "Paste last dictation" <paramref name="id"/> has done what it was going to.</summary>
    public void EndPasteLast(int id)
    {
        if (PendingPasteLast == id) PendingPasteLast = null;
    }

    /// <summary>
    /// Whether the "Paste last dictation" <paramref name="id"/> is still wanted: not dropped, no dictation under way, the
    /// session unlocked.
    /// </summary>
    public bool PasteLastIsCurrent(int id) => PendingPasteLast == id && Phase == SessionPhase.Idle && !IsLocked;

    private SessionEffect[] DropPasteLast()
    {
        if (PendingPasteLast == null) return Nothing;
        PendingPasteLast = null;
        return Only(new SessionEffect.PasteLastDropped());
    }
}
