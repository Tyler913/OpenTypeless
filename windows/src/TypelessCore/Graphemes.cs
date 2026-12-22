using System.Globalization;
using System.Text;

namespace TypelessCore;

/// <summary>
/// User-perceived characters counted as macOS' Swift <c>Character</c> counts them (WO-159): .NET's text elements, with
/// an Indic conjunct (a consonant, a virama, a consonant: क्ष) kept as one, as Unicode 15.1's rule GB9c says and Swift
/// does. .NET's text elements don't apply that rule yet. Lazy, so a caller that stops early reads no further.
/// </summary>
public static class Graphemes
{
    /// <summary>The characters of <paramref name="text"/>, in order.</summary>
    public static IEnumerable<string> Of(string text)
    {
        var elements = StringInfo.GetTextElementEnumerator(text);
        string? held = null;
        while (elements.MoveNext())
        {
            var element = elements.GetTextElement();
            if (held == null)
            {
                held = element;
                continue;
            }
            if (EndsInLinker(held) && IsConsonant(First(element)))
            {
                held += element;
                continue;
            }
            yield return held;
            held = element;
        }
        if (held != null) yield return held;
    }

    /// <summary>How many characters <paramref name="text"/> has, as <see cref="Of"/> counts them.</summary>
    public static int Count(string text)
    {
        var count = 0;
        foreach (var _ in Of(text)) count++;
        return count;
    }

    /// <summary>The character's first scalar.</summary>
    public static int First(string character) =>
        character.Length == 0 ? 0 : Rune.TryGetRuneAt(character, 0, out var rune) ? rune.Value : character[0];

    /// <summary>
    /// A consonant, then only marks with at least one virama among them, to the end: what GB9c joins the next consonant to.
    /// </summary>
    private static bool EndsInLinker(string element)
    {
        var runes = element.EnumerateRunes().ToList();
        var linker = false;
        for (var i = runes.Count - 1; i >= 0; i--)
        {
            var value = runes[i].Value;
            if (IsLinker(value))
            {
                linker = true;
                continue;
            }
            if (value == 0x200D || Rune.GetUnicodeCategory(runes[i]) == UnicodeCategory.NonSpacingMark) continue;
            return linker && IsConsonant(value);
        }
        return false;
    }

    /// <summary>Unicode 15.1's InCB=Linker: the virama of Devanagari, Bengali, Gujarati, Oriya, Telugu and Malayalam.</summary>
    private static bool IsLinker(int value) => value is 0x094D or 0x09CD or 0x0ACD or 0x0B4D or 0x0C4D or 0x0D4D;

    /// <summary>InCB=Consonant: a consonant of those six scripts.</summary>
    private static bool IsConsonant(int value) =>
        value is >= 0x0915 and <= 0x0939 or >= 0x0958 and <= 0x095F or >= 0x0978 and <= 0x097F
            or >= 0x0995 and <= 0x09B9 or >= 0x09DC and <= 0x09DF or 0x09F0 or 0x09F1
            or >= 0x0A95 and <= 0x0AB9 or 0x0AF9
            or >= 0x0B15 and <= 0x0B39 or >= 0x0B5C and <= 0x0B5F or 0x0B71
            or >= 0x0C15 and <= 0x0C39 or >= 0x0C58 and <= 0x0C5A
            or >= 0x0D15 and <= 0x0D3A;
}
