namespace TypelessCore;

/// <summary>
/// What a shortcut of its own can do besides dictating; the dictation hotkey stays separate (see
/// <see cref="HotkeyPress"/>). An action fires as its keys go down, is ignored while a dictation is under way, and its
/// keys are kept from the focused app. None has a shortcut until the user records one. A new action is a new member here.
/// </summary>
public enum ShortcutAction
{
    /// <summary>Puts the newest finished dictation at the cursor again (see <see cref="LastDictation"/>).</summary>
    PasteLastDictation,
    /// <summary>Brings up the Scratchpad, to dictate a note when there's no text field to dictate into.</summary>
    OpenScratchpad,
    /// <summary>Takes back the newest text put at a cursor, with the app's own Undo (see <see cref="InsertionUndo"/>).</summary>
    UndoLastInsertion,
    /// <summary>
    /// Held like the hotkey to ask a question by voice, answered in a card above the capsule (see <see cref="AskCommand"/>).
    /// Unlike the others it isn't carried out as its keys go down: the session starts a recording
    /// (<see cref="DictationSession.AskDown"/>) and ends it as they're let go of (<see cref="DictationSession.AskUp"/>).
    /// </summary>
    Ask,
}

public static class ShortcutActions
{
    public static readonly ShortcutAction[] All = Enum.GetValues<ShortcutAction>();

    /// <summary>The name its shortcut is saved under, the same as on macOS.</summary>
    public static string RawValue(this ShortcutAction action) => action switch
    {
        ShortcutAction.PasteLastDictation => "pasteLastDictation",
        ShortcutAction.OpenScratchpad => "openScratchpad",
        ShortcutAction.UndoLastInsertion => "undoLastInsertion",
        ShortcutAction.Ask => "ask",
        _ => action.ToString(),
    };

    /// <summary>
    /// Whether a modifier on its own can be this action's shortcut: only Ask's (WO-105), which is held like the dictation
    /// key, so a combination made with it (Right Ctrl + C) is told apart as the dictation key's is
    /// (<see cref="DictationSession.AskOtherKey"/>). The others fire as their keys go down, with every other shortcut that
    /// uses the modifier.
    /// </summary>
    public static bool AllowsModifierOnly(this ShortcutAction action) => action == ShortcutAction.Ask;

    public static ShortcutAction? Parse(string raw)
    {
        foreach (var action in All)
        {
            if (action.RawValue() == raw) return action;
        }
        return null;
    }
}

/// <summary>
/// A key and the modifiers held with it, in the platform's own codes (Windows: a virtual-key code and
/// <c>HotkeyModifiers</c>; macOS: a virtual key code and <c>CGEventFlags</c> bits), or a modifier key held on its own.
/// </summary>
public readonly record struct KeyChord
{
    public int KeyCode { get; }
    /// <summary>Only the modifiers shortcuts are made of (Ctrl Alt Shift Win, or ⌃⌥⇧⌘); none for a modifier on its own.</summary>
    public int Modifiers { get; }
    public bool IsModifierOnly { get; }

    public KeyChord(int keyCode, int modifiers = 0, bool isModifierOnly = false)
    {
        KeyCode = keyCode;
        Modifiers = isModifierOnly ? 0 : modifiers;
        IsModifierOnly = isModifierOnly;
    }
}

/// <summary>Why a key combination can't be an action's shortcut.</summary>
public abstract record ShortcutConflict
{
    /// <summary>A modifier on its own would fire with every other shortcut that uses it.</summary>
    public sealed record ModifierOnly : ShortcutConflict;
    /// <summary>Esc cancels a dictation (and is kept from the focused app meanwhile).</summary>
    public sealed record Escape : ShortcutConflict;
    /// <summary>It's the dictation hotkey.</summary>
    public sealed record Dictation : ShortcutConflict;
    /// <summary>It's already this action's shortcut.</summary>
    public sealed record Action(ShortcutAction Other) : ShortcutConflict;
}

/// <summary>The shortcuts the user gave to actions, and which action a key going down fires. Immutable.</summary>
public sealed class ShortcutMap
{
    public static readonly ShortcutMap Empty = new(new Dictionary<ShortcutAction, KeyChord>());

    public IReadOnlyDictionary<ShortcutAction, KeyChord> Chords { get; }

    /// <summary>
    /// A modifier on its own never makes a shortcut here (see <see cref="ShortcutConflict.ModifierOnly"/>), whatever was
    /// saved, but for Ask's (WO-105: Right Ctrl, right ⌘…), which is held like the dictation key and read as that key is.
    /// </summary>
    public ShortcutMap(IReadOnlyDictionary<ShortcutAction, KeyChord> chords)
    {
        Chords = chords.Where(pair => !pair.Value.IsModifierOnly || pair.Key.AllowsModifierOnly())
                       .ToDictionary(pair => pair.Key, pair => pair.Value);
    }

    /// <summary>
    /// Ask's key when it's a modifier on its own (Right Ctrl…), which the hotkey monitor reads as it reads a modifier-only
    /// dictation key; null otherwise.
    /// </summary>
    public int? AskModifierKey =>
        Chords.TryGetValue(ShortcutAction.Ask, out var chord) && chord.IsModifierOnly ? chord.KeyCode : null;

    public bool IsEmpty => Chords.Count == 0;

    /// <summary>
    /// The action whose shortcut is this key with exactly these modifiers held (counting only those shortcuts are made
    /// of), if any: Ctrl + Alt + V doesn't also fire on Ctrl + Alt + Shift + V.
    /// </summary>
    public ShortcutAction? ActionFor(int keyCode, int modifiers)
    {
        var pressed = new KeyChord(keyCode, modifiers);
        foreach (var action in ShortcutActions.All)
        {
            if (Chords.TryGetValue(action, out var chord) && chord == pressed) return action;
        }
        return null;
    }

    /// <summary>Why <paramref name="chord"/> can't be the shortcut of <paramref name="action"/>, or null when it can.</summary>
    /// <param name="dictation">The dictation hotkey.</param>
    public ShortcutConflict? Conflict(KeyChord chord, ShortcutAction action, KeyChord dictation, int escapeKeyCode)
    {
        if (chord.IsModifierOnly && !action.AllowsModifierOnly()) return new ShortcutConflict.ModifierOnly();
        if (chord.KeyCode == escapeKeyCode) return new ShortcutConflict.Escape();
        if (chord == dictation) return new ShortcutConflict.Dictation();
        foreach (var other in ShortcutActions.All)
        {
            if (other != action && Chords.TryGetValue(other, out var taken) && taken == chord) return new ShortcutConflict.Action(other);
        }
        return null;
    }
}

/// <summary>
/// Which dictation "Paste last dictation" puts at the cursor again: the newest that finished with text. When the newest
/// one failed and its recording is saved, that one is re-sent instead and pasted once it's done, as the tray panel's
/// Retry does: what the user is after is what they said last, not the dictation before it.
/// </summary>
public static class LastDictation
{
    /// <param name="HasText">Its text (cleaned up, or as transcribed) isn't empty.</param>
    /// <param name="IsCommand">
    /// An edit of a selection by voice (see <see cref="SelectionCommand"/>), not a dictation: its text replaced a selection,
    /// and without that selection (which isn't kept) it can't be run again.
    /// </param>
    /// <param name="IsFile">
    /// A transcribed audio file, not a dictation: it's never pasted, and its retry belongs to the file transcriber
    /// (<c>FileTranscriber</c>), not to the dictation pipeline.
    /// </param>
    public readonly record struct Entry(HistoryPruning.Kind Kind, bool HasText, bool HasAudio, bool IsCommand = false,
                                        bool IsFile = false);

    public abstract record Choice
    {
        /// <summary>Paste the text of the entry at this index.</summary>
        public sealed record Paste(int Index) : Choice;
        /// <summary>Re-send the recording of the entry at this index, and paste what comes back.</summary>
        public sealed record Retry(int Index) : Choice;
        /// <summary>There's nothing to paste.</summary>
        public sealed record Nothing : Choice;
    }

    /// <summary>
    /// <paramref name="entries"/> are newest first, as History keeps them. Passed over: dictations still under way,
    /// cancelled ones (the user threw them away with Esc), ones that heard no speech, failed ones whose recording is gone,
    /// edits of a selection by voice, and transcribed files (<c>FileTranscriber</c> owns those), finished or failed.
    /// </summary>
    public static Choice Choose(IReadOnlyList<Entry> entries)
    {
        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            if (entry.IsCommand || entry.IsFile) continue;
            if (entry.Kind == HistoryPruning.Kind.Finished && entry.HasText) return new Choice.Paste(index);
            if (entry.Kind == HistoryPruning.Kind.Failed && entry.HasAudio) return new Choice.Retry(index);
        }
        return new Choice.Nothing();
    }

    /// <summary>
    /// The entry "Redo last dictation" works on, of <paramref name="entries"/> (newest first, as History keeps them): the
    /// newest dictation that finished with a transcript (<c>HasText</c> is the transcript's here, not the text that went
    /// in). Edits of a selection and transcribed files are passed over, as are dictations under way, failed or cancelled.
    /// </summary>
    public static int? Redoable(IReadOnlyList<Entry> entries)
    {
        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            if (!entry.IsCommand && !entry.IsFile && entry.Kind == HistoryPruning.Kind.Finished && entry.HasText) return index;
        }
        return null;
    }
}
