using System.Text.Json.Serialization;
using OpenTypeless.Native;
using TypelessCore;

namespace OpenTypeless.Input;

[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Control = 1,
    Alt = 2,
    Shift = 4,
    Win = 8,
}

/// <summary>
/// The dictation trigger: either a single modifier key held on its own (Right Ctrl, Right Alt …) or a
/// key combination (Alt + Space, Ctrl + Shift + D, F5 …). Key codes are Windows virtual-key codes.
/// </summary>
public sealed record Hotkey(
    [property: JsonPropertyName("keyCode")] int KeyCode,
    /// <summary>Required modifiers for a combination.</summary>
    [property: JsonPropertyName("modifiers")] HotkeyModifiers Modifiers,
    [property: JsonPropertyName("isModifierOnly")] bool IsModifierOnly,
    /// <summary>Key name captured when recording a combination ("Space", "D", "F5").</summary>
    [property: JsonPropertyName("keyLabel")] string KeyLabel = "")
{
    public const int VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3;
    public const int VK_LMENU = 0xA4, VK_RMENU = 0xA5, VK_LWIN = 0x5B, VK_RWIN = 0x5C, VK_ESCAPE = 0x1B;

    public static readonly Hotkey RightControl = new(VK_RCONTROL, HotkeyModifiers.None, true);
    public static readonly Hotkey RightAlt = new(VK_RMENU, HotkeyModifiers.None, true);
    public static readonly Hotkey RightShift = new(VK_RSHIFT, HotkeyModifiers.None, true);

    /// <summary>
    /// Windows keyboards don't expose Fn to software, so the default is Right Alt: rarely used on its own, and on
    /// every keyboard, unlike Right Ctrl, which Copilot+ PCs replace with the Copilot key. A lone tap is masked so it
    /// doesn't open the menu bar, and AltGr combinations still type (they cancel the dictation instead).
    /// Installs from before 1.4.0 keep Right Ctrl (see AppSettings).
    /// </summary>
    public static readonly Hotkey Default = RightAlt;
    public static readonly Hotkey[] Presets = [RightAlt, RightControl, RightShift];

    /// <summary>Virtual-key code → the modifier it represents, for keys usable on their own.</summary>
    public static readonly IReadOnlyDictionary<int, HotkeyModifiers> ModifierKeys = new Dictionary<int, HotkeyModifiers>
    {
        [VK_LCONTROL] = HotkeyModifiers.Control, [VK_RCONTROL] = HotkeyModifiers.Control,
        [VK_LMENU] = HotkeyModifiers.Alt, [VK_RMENU] = HotkeyModifiers.Alt,
        [VK_LSHIFT] = HotkeyModifiers.Shift, [VK_RSHIFT] = HotkeyModifiers.Shift,
        [VK_LWIN] = HotkeyModifiers.Win, [VK_RWIN] = HotkeyModifiers.Win,
    };

    public static bool IsFunctionKey(int vk) => vk is >= 0x70 and <= 0x87; // F1–F24

    private static readonly Dictionary<int, string> NamedKeys = new()
    {
        [0x20] = "Space", [0x0D] = "Enter", [0x09] = "Tab", [0x08] = "Backspace", [0x2E] = "Delete", [0x2D] = "Insert",
        [0x25] = "←", [0x27] = "→", [0x26] = "↑", [0x28] = "↓", [0x24] = "Home", [0x23] = "End",
        [0x21] = "PgUp", [0x22] = "PgDn", [0x13] = "Pause", [0x91] = "ScrLk", [0x2C] = "PrtSc", [0x5D] = "Menu",
        [0x6A] = "Num *", [0x6B] = "Num +", [0x6D] = "Num -", [0x6E] = "Num .", [0x6F] = "Num /",
    };

    [JsonIgnore]
    public HotkeyModifiers ModifierFlag => ModifierKeys.TryGetValue(KeyCode, out var flag) ? flag : HotkeyModifiers.None;

    /// <summary>Alt and Win open the menu bar / Start menu when tapped alone, so their taps need masking.</summary>
    [JsonIgnore]
    public bool NeedsMenuMask => IsModifierOnly && ModifierFlag is HotkeyModifiers.Alt or HotkeyModifiers.Win;

    /// <summary>Pieces shown as separate key caps, e.g. ["Alt", "Space"] or ["Right Ctrl"].</summary>
    [JsonIgnore]
    public IReadOnlyList<string> KeyCaps
    {
        get
        {
            if (IsModifierOnly) return [ModifierName(KeyCode)];
            var caps = new List<string>();
            if (Modifiers.HasFlag(HotkeyModifiers.Control)) caps.Add("Ctrl");
            if (Modifiers.HasFlag(HotkeyModifiers.Alt)) caps.Add("Alt");
            if (Modifiers.HasFlag(HotkeyModifiers.Shift)) caps.Add("Shift");
            if (Modifiers.HasFlag(HotkeyModifiers.Win)) caps.Add("Win");
            caps.Add(MouseButtons.IsMouse(KeyCode) ? MouseName(KeyCode) : KeyLabel);
            return caps;
        }
    }

    [JsonIgnore]
    public string DisplayName => string.Join(IsModifierOnly ? "" : " + ", KeyCaps);

    /// <summary>Ctrl+letter combos shadow everyday shortcuts (copy, paste…) system-wide.</summary>
    [JsonIgnore]
    public bool ShadowsCommonShortcut => !IsModifierOnly && Modifiers == HotkeyModifiers.Control;

    /// <summary>
    /// Ctrl + Alt with a key that types something is AltGr on layouts such as German or French (AltGr + Q is @ there),
    /// so as a shortcut, which is kept from the focused app, it would take those characters away.
    /// </summary>
    [JsonIgnore]
    public bool BlocksAltGr =>
        !IsModifierOnly
        && (Modifiers & (HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Win)) == (HotkeyModifiers.Control | HotkeyModifiers.Alt)
        && KeyCode is >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A or >= 0xBA and <= 0xC0 or >= 0xDB and <= 0xDF or 0xE2;

    /// <summary>
    /// The modifiers that are down while it's held: a modifier on its own is one of them, a combination brings its own.
    /// Right Alt brings Ctrl as well on AltGr keyboard layouts (German, French…), which send a Left Ctrl along with it.
    /// </summary>
    [JsonIgnore]
    public HotkeyModifiers HeldModifiers => !IsModifierOnly ? Modifiers
        : KeyCode == VK_RMENU ? HotkeyModifiers.Alt | HotkeyModifiers.Control
        : ModifierFlag;

    /// <summary>
    /// The modifiers a digit is pressed with in a hands-free recording, to pick a mode (WO-207); null when this key itself is
    /// held again (see <see cref="ModeDigits.HandsFreeModifiers"/>).
    /// </summary>
    [JsonIgnore]
    public HotkeyModifiers? DigitModifiers =>
        (HotkeyModifiers?)ModeDigits.HandsFreeModifiers((int)Modifiers, IsModifierOnly, (int)HotkeyModifiers.Shift);

    /// <summary>
    /// The keys that pick the mode <paramref name="digit"/> stands for while this key's dictation runs (WO-207), as key
    /// caps: "Right Alt" "2", or a combination's modifiers, which work held and hands-free, "Alt" "2".
    /// </summary>
    public IReadOnlyList<string> DigitCaps(int digit) =>
        [.. DigitModifiers is null ? KeyCaps : KeyCaps.SkipLast(1), digit.ToString(System.Globalization.CultureInfo.InvariantCulture)];

    /// <summary>As shortcuts are compared (see <see cref="ShortcutMap"/>).</summary>
    [JsonIgnore]
    public KeyChord Chord => new(KeyCode, (int)Modifiers, IsModifierOnly);

    /// <summary>
    /// A one-sided modifier's name, "Right Alt", with the side where each language puts it: one pattern per side, so
    /// French says "Alt droite" and German "Alt rechts" rather than "Droite Alt" (round 9b). Home's key cap, the sidebar
    /// chip and the tray panel all show this.
    /// </summary>
    public static string ModifierName(int keyCode)
    {
        if (ModifierParts(keyCode) is not { } parts) return "?";
        var key = parts.Key;
        return parts.Right ? L($"右 {key}", $"Right {key}") : L($"左 {key}", $"Left {key}");
    }

    /// <summary>A one-sided modifier's key ("Alt") and whether it's the right one; null for any other key.</summary>
    public static (string Key, bool Right)? ModifierParts(int keyCode) => keyCode switch
    {
        VK_RCONTROL => ("Ctrl", true),
        VK_LCONTROL => ("Ctrl", false),
        VK_RMENU => ("Alt", true),
        VK_LMENU => ("Alt", false),
        VK_RSHIFT => ("Shift", true),
        VK_LSHIFT => ("Shift", false),
        VK_RWIN => ("Win", true),
        VK_LWIN => ("Win", false),
        _ => null,
    };

    /// <summary>A mouse button as a shortcut (4.12, see <see cref="MouseButtons"/>), with the modifiers held with it.</summary>
    public static Hotkey Mouse(int code, HotkeyModifiers modifiers = HotkeyModifiers.None) => new(code, modifiers, false);

    /// <summary>A mouse button's name, in the app's language whatever it was when the button was recorded.</summary>
    public static string MouseName(int code)
    {
        if (MouseButtons.Number(code) is { } number) return number == 3 ? L("鼠标中键", "Middle button") : L($"鼠标 {number}", $"Mouse {number}");
        return MouseButtons.LogitechControl(code) switch
        {
            MouseButtons.GestureControl => L("拇指键", "Thumb button"),
            MouseButtons.WheelModeControl => L("滚轮模式键", "Wheel mode button"),
            { } control => L($"罗技按键 {control}", $"Logitech button {control}"),
            null => "?",
        };
    }

    public static string Label(int keyCode)
    {
        if (IsFunctionKey(keyCode)) return "F" + (keyCode - 0x6F);
        if (NamedKeys.TryGetValue(keyCode, out var name)) return name;
        if (keyCode is >= 0x60 and <= 0x69) return "Num " + (keyCode - 0x60);
        if (keyCode is >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A) return ((char)keyCode).ToString();
        var ch = Win32.MapVirtualKey((uint)keyCode, 2 /* MAPVK_VK_TO_CHAR */) & 0x7FFF;
        return ch > 0x20 ? char.ToUpperInvariant((char)ch).ToString() : $"#{keyCode}";
    }
}

public static class TranslationChordText
{
    /// <summary>Its key cap, as the shortcut page shows it next to the hotkey's.</summary>
    public static string KeyCap(this TranslationChord chord) => chord switch
    {
        TranslationChord.Control => "Ctrl",
        TranslationChord.Alt => "Alt",
        _ => "Shift",
    };

    /// <summary>As Settings names it.</summary>
    public static string Label(this TranslationChord chord) => chord.KeyCap();
}

public static class SendKeyText
{
    /// <summary>Enter (the keypad's has the same virtual key), with Shift and Ctrl as <see cref="HotkeyModifiers"/>.</summary>
    public static readonly SendKeyCodes Codes =
        new(new HashSet<int> { Win32.VK_RETURN }, (int)HotkeyModifiers.Shift, (int)HotkeyModifiers.Control);

    /// <summary>Its keys, as a shortcut is shown and waited on (see <see cref="HotkeyMonitor.WaitForRelease"/>); null when off.</summary>
    public static Hotkey? Keys(this SendKey key) =>
        key.Modifiers(Codes) is { } modifiers ? new Hotkey(Win32.VK_RETURN, (HotkeyModifiers)modifiers, false, "Enter") : null;

    public static string Title(this SendKey key) => key.Keys()?.DisplayName ?? L("关闭", "Off");
}

public static class ShortcutActionText
{
    public static string Title(this ShortcutAction action) => action switch
    {
        ShortcutAction.Dictate => L("鼠标按键", "Mouse button"),
        ShortcutAction.PasteLastDictation => L("粘贴上一次听写", "Paste last dictation"),
        ShortcutAction.OpenScratchpad => L("打开草稿本", "Open Scratchpad"),
        ShortcutAction.UndoLastInsertion => L("撤销上一次插入", "Undo last insertion"),
        ShortcutAction.Ask => L("提问", "Ask"),
        // The slot's own name; Modes shows the mode's (WO-124).
        _ when action.CustomSlot() is { } slot => L($"自定义模式 {slot}", $"Custom mode {slot}"),
        _ => action.ToString(),
    };

    public static string Subtitle(this ShortcutAction action) => action switch
    {
        ShortcutAction.Dictate => L("在这里录制鼠标的侧键、中键或拇指键：和听写快捷键一样，按住说话，点一下免手持，再点一下结束。键盘快捷键照常可用。这个键原来的功能（比如后退）会停用。也可以录制鼠标软件让按键发出的组合键，比如 F13。",
                                    "Record a side, middle or thumb button of your mouse. It works as the dictation shortcut does: hold it to talk, or click once to go hands-free and again to finish. The keyboard shortcut keeps working. What the button did before (going back, say) stops. A key your mouse's software makes the button press, such as F13, can be recorded too."),
        ShortcutAction.PasteLastDictation => L("把最近一次听写的文字再插入到光标处；如果它转写失败了，会先重新转写",
                                               "Inserts your latest dictation at the cursor again; if it failed, it's transcribed again first"),
        ShortcutAction.OpenScratchpad => L("打开一页新笔记，可以直接对着它听写；没有地方输入时的听写也存在这里",
                                           "Opens a fresh note to dictate into; dictations with nowhere to go are kept here too"),
        ShortcutAction.UndoLastInsertion => L("用这个 App 自己的撤销，删掉刚插入的那段文字；五分钟内、在同一个 App 里、文字没被改过时才会撤销",
                                              "Takes back the text that just went in, with the app's own Undo: within five minutes, in the same app, while it's unchanged"),
        ShortcutAction.Ask => L("答案可以插入、复制或存进草稿本，不会自动插入。选中文字时，问的是这段文字。",
                                "Insert the answer, copy it or keep it in the Scratchpad; nothing goes in on its own. With text selected, the question is about that text."),
        _ when action.CustomSlot() is not null => L("按住说话，松开后按这个模式的指令改写，插入到光标处",
                                                    "Hold it and speak; on release it's rewritten as the mode's instruction asks and goes in at the cursor"),
        _ => "",
    };

    public static string Message(this ShortcutConflict conflict) => conflict switch
    {
        ShortcutConflict.ModifierOnly => L("单独的修饰键不能用作这个快捷键，请再加一个键。", "A modifier on its own can't be used here — add a key to it."),
        ShortcutConflict.Escape => L("Esc 用来取消听写，请换一个键。", "Esc cancels a dictation — pick another key."),
        ShortcutConflict.Dictation => L("这是听写快捷键，请换一个。", "That's the dictation shortcut — pick another."),
        ShortcutConflict.Action taken => L($"已被「{taken.Other.Title()}」使用，请换一个。", $"Already used by “{taken.Other.Title()}” — pick another."),
        _ => "",
    };
}
