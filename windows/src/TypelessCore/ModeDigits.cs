namespace TypelessCore;

/// <summary>
/// Another mode while the speaker talks (WO-207): 1 to 6 give the running dictation one of the speaker's own modes, by its
/// place in their list, and 0 plain dictation. What was said already counts: the whole dictation is finished in the mode
/// that stands when the recording ends (<see cref="DictationSession.OwnMode"/>).
///
/// The digits are kept from the app in front only while <see cref="Takes"/> says so, which is never between dictations.
/// They are the dictation key's: held, or in a hands-free recording held again (or a key combination's own modifiers), so
/// a digit typed on its own is always the app's. The same as macOS' <c>ModeDigits</c>; both test suites read
/// <c>testdata/mode-switch-cases.json</c>.
/// </summary>
public static class ModeDigits
{
    /// <summary>What the keyboard is to know about the dictation.</summary>
    public enum Run
    {
        /// <summary>None: the dictation key would start one.</summary>
        Idle,
        /// <summary>Recording for as long as the dictation key is held.</summary>
        Held,
        /// <summary>Recording hands-free.</summary>
        HandsFree,
        /// <summary>Nothing a digit could change: a question or a mode recorded on a key of its own, or a text on its way.</summary>
        Other,
        /// <summary>
        /// Over, by a press of the dictation key that hasn't been let go of yet: a digit with it came too late to change the
        /// dictation, and mustn't type into the text either.
        /// </summary>
        Ended,
    }

    /// <summary>
    /// The digit of a virtual-key code, the top row's ('0' to '6', which AZERTY's keys have too) or the keypad's
    /// (VK_NUMPAD0 to VK_NUMPAD6); null for any other key.
    /// </summary>
    public static int? DigitOf(int virtualKey) => virtualKey switch
    {
        >= 0x30 and <= 0x36 => virtualKey - 0x30,
        >= 0x60 and <= 0x66 => virtualKey - 0x60,
        _ => null,
    };

    /// <summary>Whether a virtual-key code is one of the keypad's digits.</summary>
    public static bool IsKeypad(int virtualKey) => virtualKey is >= 0x60 and <= 0x69;

    /// <summary>
    /// A digit this soon after the dictation key went down, when that key is a modifier, is a key combination (AltGr + 0,
    /// "@" on a French keyboard; Right Ctrl + 2, a tab) and nobody has spoken yet: it's the app's, as it always was. The
    /// same as the send key's.
    /// </summary>
    public const double CombinationWindow = SendKeys.CombinationWindow;

    /// <summary>Whether digits mean anything at all: switched on in Settings, and there's a mode to pick.</summary>
    public static bool Offered(bool isOn, IReadOnlyList<CustomMode> modes) => isOn && modes.Any(CanRun);

    /// <summary>The digit that picks the mode <paramref name="id"/> (its place in the list, 1 to 6); null when it isn't there.</summary>
    public static int? DigitFor(string id, IReadOnlyList<CustomMode> modes)
    {
        for (var index = 0; index < Math.Min(modes.Count, CustomModes.Limit); index++)
        {
            if (modes[index].Id == id) return index + 1;
        }
        return null;
    }

    /// <summary>What a digit picks: one of the speaker's modes, or (null) plain dictation.</summary>
    public sealed record Pick(CustomMode? Mode)
    {
        /// <summary>The mode's <see cref="CustomMode.Id"/>; null for plain dictation.</summary>
        public string? Id => Mode?.Id;
    }

    /// <summary>
    /// What <paramref name="digit"/> picks of <paramref name="modes"/>; null when there's no such mode, or it's off or has no
    /// instruction yet: the dictation stays as it is.
    /// </summary>
    public static Pick? Picked(int digit, IReadOnlyList<CustomMode> modes)
    {
        if (digit == 0) return new Pick((CustomMode?)null);
        if (digit is < 1 or > CustomModes.Limit || digit > modes.Count) return null;
        var mode = modes[digit - 1];
        return CanRun(mode) ? new Pick(mode) : null;
    }

    private static bool CanRun(CustomMode mode) => mode.IsOn && !string.IsNullOrWhiteSpace(mode.Instruction);

    /// <summary>
    /// The modifiers a digit is pressed with in a hands-free recording, for a dictation key that is a combination: its own
    /// (Alt of Alt + Space). Null when the key itself is held again instead: a modifier on its own, a key without modifiers
    /// (F5), or one with Shift alone (<paramref name="shift"/>), whose digits are characters.
    /// </summary>
    public static int? HandsFreeModifiers(int modifiers, bool isModifierOnly, int shift) =>
        isModifierOnly || (modifiers & ~shift) == 0 ? null : modifiers;

    /// <summary>A digit going down, and what's held with it.</summary>
    /// <param name="IsStarting">
    /// The dictation key's press hasn't been answered yet: the microphone may take a second to open. Only then does a held
    /// key without a dictation count as one.
    /// </param>
    /// <param name="KeyHeld">The dictation key is down.</param>
    /// <param name="HeldFor">How long it has been, in seconds.</param>
    /// <param name="KeyIsFree">Holding it makes no combination with a digit: a key that isn't a modifier (on macOS, or Fn).</param>
    /// <param name="Modifiers">The modifiers held (those shortcuts are made of), without a chord's that's kept from the app.</param>
    /// <param name="KeyModifiers">Those the dictation key brings.</param>
    /// <param name="HandsFreeModifiers">See <see cref="ModeDigits.HandsFreeModifiers"/>.</param>
    public readonly record struct Press(Run Run, bool IsStarting, bool KeyHeld, double HeldFor, bool KeyIsFree, int Modifiers,
                                        int KeyModifiers, int? HandsFreeModifiers);

    /// <summary>
    /// Whether the digit is the dictation's, and kept from the app in front. All of 0 to 6 are while digits are
    /// <paramref name="offered"/>, one without a mode too: a slip shouldn't type into the text.
    /// </summary>
    public static bool Takes(Press press, bool offered)
    {
        if (!offered) return false;
        if (press.KeyHeld)
        {
            // Another modifier makes it another shortcut (Win + Shift + 2).
            if ((press.Modifiers & ~press.KeyModifiers) != 0) return false;
            var alone = press.KeyIsFree || press.HeldFor >= CombinationWindow;
            return press.Run switch
            {
                // The key held again, after the tap that made it hands-free: this can only be about the dictation.
                // Nor can a digit with the press that has just ended it.
                Run.HandsFree or Run.Ended => true,
                Run.Held => alone,
                Run.Idle => press.IsStarting && alone,
                _ => false,
            };
        }
        return press.Run == Run.HandsFree && press.HandsFreeModifiers == press.Modifiers;
    }
}
