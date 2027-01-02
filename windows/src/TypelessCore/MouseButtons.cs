namespace TypelessCore;

/// <summary>
/// Mouse buttons as shortcut keys (4.12). Every button gets a key code of its own, past the keyboard's, so a button is a
/// <see cref="KeyChord"/> like any key: it can have modifiers, it's saved, compared and refused as one, and
/// <see cref="ShortcutMap"/> finds its action. The codes are saved in settings, so they never change. The same on macOS
/// (<c>MouseButton</c>); both test suites read <c>testdata/mouse-button-cases.json</c>.
///
/// How a button reaches the app depends on the mouse and its software, not on its brand:
/// <list type="bullet">
/// <item>Ordinary buttons (middle, back, forward) come from the system as mouse messages. Windows knows no others.</item>
/// <item>A button that types a key (a Razer Naga's side keys, or one that Synapse, Armoury Crate, G HUB… was told to press a
/// key for) comes as that key, which the keyboard hook reads.</item>
/// <item>A button that Logi Options+ has taken over comes from neither, only as a Logitech HID++ report (see
/// <see cref="LogitechButtonSession"/>).</item>
/// </list>
/// </summary>
public static class MouseButtons
{
    /// <summary>Added to the button's number, as people count them: 3 is the middle one, 4 back, 5 forward.</summary>
    private const int Numbered = 0x10000;
    /// <summary>Added to the number Logitech gives the button (its control ID).</summary>
    private const int Logitech = 0x20000;

    public const int Middle = Numbered + 3;
    public const int Back = Numbered + 4;
    public const int Forward = Numbered + 5;

    /// <summary>The thumb button of the MX Master series (Logitech's "gesture button").</summary>
    public const int GestureControl = 0xC3;
    /// <summary>The button behind the wheel that switches how it scrolls.</summary>
    public const int WheelModeControl = 0xC4;

    /// <summary>The code of button <paramref name="number"/> (3 to 32); null for the left and the right button, which are never a shortcut.</summary>
    public static int? Code(int number) => number is >= 3 and <= 32 ? Numbered + number : null;

    /// <summary>
    /// The code of Logitech's control <paramref name="id"/>; null for the left and the right button. Its middle, back and
    /// forward buttons are the ordinary ones, whichever way they come: the shortcut keeps working when Options+ is set up
    /// otherwise, or gone.
    /// </summary>
    public static int? LogitechCode(int id) => id switch
    {
        <= 0 or > 0xFFFF or 0x50 or 0x51 => null,
        0x52 => Middle,
        0x53 => Back,
        0x56 => Forward,
        _ => Logitech + id,
    };

    public static bool IsMouse(int keyCode) => keyCode is >= Numbered and < Logitech + 0x10000;

    /// <summary>The button's number, 3 to 32; null for a key, or a button only Logitech has.</summary>
    public static int? Number(int keyCode) => keyCode is > Numbered and < Logitech ? keyCode - Numbered : null;

    /// <summary>Logitech's number for the button; null for a key or an ordinary button.</summary>
    public static int? LogitechControl(int keyCode) => IsMouse(keyCode) && keyCode >= Logitech ? keyCode - Logitech : null;
}

/// <summary>
/// One button can come twice: as Logitech's report, and as the click Options+ then makes of it. Only the first counts, and
/// only its own release ends it. The same on macOS. Used on one thread.
/// </summary>
public sealed class MouseButtonTracker
{
    public enum Source
    {
        /// <summary>The system's mouse messages.</summary>
        System,
        /// <summary>Logitech's HID++ reports.</summary>
        Logitech,
    }

    public enum Outcome
    {
        Press,
        Release,
        /// <summary>Nothing new: a repeat, or the same click seen the other way.</summary>
        Ignore,
    }

    /// <summary>The same button from the other source this soon (seconds) after it was last heard of is the same click.</summary>
    public const double EchoWindow = 0.3;

    private readonly Dictionary<int, Source> _held = new();
    private readonly Dictionary<int, (Source Source, double At)> _last = new();

    /// <summary>The buttons <paramref name="source"/> holds down.</summary>
    public IReadOnlyList<int> Held(Source source) => _held.Where(pair => pair.Value == source).Select(pair => pair.Key).Order().ToList();

    public Outcome Note(int code, bool down, Source source, double time)
    {
        if (down)
        {
            if (_held.ContainsKey(code)) return Outcome.Ignore;
            if (_last.TryGetValue(code, out var last) && last.Source != source && time - last.At < EchoWindow) return Outcome.Ignore;
            _held[code] = source;
            _last[code] = (source, time);
            return Outcome.Press;
        }
        if (!_held.TryGetValue(code, out var holder) || holder != source) return Outcome.Ignore;
        _held.Remove(code);
        _last[code] = (source, time);
        return Outcome.Release;
    }

    /// <summary><paramref name="source"/> is gone (unplugged, switched off): the buttons it held, which nothing else would let go of.</summary>
    public IReadOnlyList<int> Lost(Source source)
    {
        var codes = Held(source);
        foreach (var code in codes) _held.Remove(code);
        return codes;
    }
}
