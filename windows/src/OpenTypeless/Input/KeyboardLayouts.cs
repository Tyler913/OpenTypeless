using System.Runtime.InteropServices;

namespace OpenTypeless.Input;

/// <summary>
/// Whether the keyboard layouts in use have AltGr (WO-67): on German, French, Polish or US-International, Right Alt is
/// AltGr and Ctrl + Alt with a letter types @, €, ł…; on US English it types nothing. The AltGr notes on Shortcut and in
/// onboarding show only where they're true. A layout has AltGr when <c>VkKeyScanEx</c> reaches one of a set of
/// characters with Ctrl + Alt. Every layout the user has installed counts, not only the active one, so switching to
/// a US layout for a moment doesn't hide a note that's true for the German one beside it.
/// </summary>
public static class KeyboardLayouts
{
    /// <summary>Characters that AltGr types on common layouts: German @ € { [ ] } \ ~ |, French ¤ #, Polish ą ę ł, Nordic £ $ µ.</summary>
    private const string AltGrCharacters = "@€{}[]\\|~#^`¤£$µ²³ąęłśźżćńóßðþæø";

    /// <summary>VkKeyScanEx's shift state for Ctrl + Alt (2 is Ctrl, 4 is Alt).</summary>
    private const int CtrlAlt = 0x06;

    /// <summary>
    /// True when any installed layout (or, if they can't be read, the active one) has AltGr. True as well when nothing
    /// can be read at all, so the note is never hidden on a layout where it matters.
    /// </summary>
    public static bool AnyHasAltGr()
    {
        try
        {
            var layouts = Installed();
            if (layouts.Length == 0) layouts = [GetKeyboardLayout(0)];
            if (layouts.All(layout => layout == 0)) return true;
            return layouts.Any(HasAltGr);
        }
        catch (Exception)
        {
            // user32 without these entry points (never on Windows 10 or 11): keep the note.
            return true;
        }
    }

    /// <summary>Whether <paramref name="layout"/> types one of <see cref="AltGrCharacters"/> with Ctrl + Alt.</summary>
    public static bool HasAltGr(nint layout)
    {
        if (layout == 0) return false;
        foreach (var character in AltGrCharacters)
        {
            var scan = VkKeyScanEx(character, layout);
            if (scan == -1) continue;
            var shift = (scan >> 8) & 0xFF;
            if ((shift & CtrlAlt) == CtrlAlt) return true;
        }
        return false;
    }

    /// <summary>The input locale identifiers of every installed layout.</summary>
    private static nint[] Installed()
    {
        var count = GetKeyboardLayoutList(0, null);
        if (count <= 0) return [];
        var list = new nint[count];
        var read = GetKeyboardLayoutList(count, list);
        return read <= 0 ? [] : list[..Math.Min(read, count)];
    }

    [DllImport("user32.dll")]
    private static extern nint GetKeyboardLayout(uint idThread);

    [DllImport("user32.dll")]
    private static extern int GetKeyboardLayoutList(int nBuff, [Out] nint[]? lpList);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern short VkKeyScanEx(char ch, nint dwhkl);
}
