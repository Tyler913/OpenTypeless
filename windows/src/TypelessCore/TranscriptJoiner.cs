using System.Text;

namespace TypelessCore;

public static class TranscriptJoiner
{
    /// <summary>
    /// Joins per-chunk transcripts. Chinese and Japanese text is concatenated directly; elsewhere (Latin letters,
    /// digits, Korean, which puts spaces between words) a space goes in, so "hello" + "world" doesn't become
    /// "helloworld". Chinese next to a Latin word or a number gets one too, as the clean-up writes it
    /// (<see cref="SpacedFromLatin"/>).
    /// </summary>
    public static string Join(IEnumerable<string> parts)
    {
        var all = parts.ToList();
        return Join(all, IsJapanese(all));
    }

    /// <summary><see cref="Join(IEnumerable{string})"/>, for parts of a text that is known to be Japanese or not.</summary>
    internal static string Join(IEnumerable<string> parts, bool japanese)
    {
        var result = new StringBuilder();
        Rune? last = null;
        foreach (var raw in parts)
        {
            var part = raw.Trim();
            if (part.Length == 0) continue;
            if (last is { } a && Rune.DecodeFromUtf16(part, out var first, out var length) == System.Buffers.OperationStatus.Done)
            {
                Rune? second = Rune.DecodeFromUtf16(part.AsSpan(length), out var after, out _) == System.Buffers.OperationStatus.Done ? after : null;
                if (NeedsSpace(a, first, second, japanese)) result.Append(' ');
            }
            result.Append(part);
            last = Rune.DecodeLastFromUtf16(part, out var final, out _) == System.Buffers.OperationStatus.Done ? final : null;
        }
        return result.ToString();
    }

    private static bool NeedsSpace(Rune a, Rune b, Rune? next, bool japanese)
    {
        if (JoinsWithoutSpace(a) || JoinsWithoutSpace(b))
        {
            return (SnippetExpander.IsLatinWord(b.Value) && SpacedFromLatin(a.Value, japanese))
                   || (SnippetExpander.IsLatinWord(a.Value) && SpacedFromLatin(b.Value, japanese));
        }
        if (Rune.IsWhiteSpace(a) || Opening.Contains(a.Value)) return false;
        // After sentence punctuation like "." or "," a space reads naturally in Latin text, and none goes in before it: only
        // before a mark that opens something ("Está listo. ¿Lo mandamos?"), which a straight quotation mark or a "#" does
        // when a word or a number follows ("see issue" + "#12").
        if (!Rune.IsPunctuation(b)) return true;
        return Opening.Contains(b.Value)
               || (b.Value is '"' or '#' && next is { } c && (Rune.IsLetter(c) || Rune.IsNumber(c)));
    }

    private static readonly HashSet<int> Opening = ['¿', '¡', '(', '[', '“', '„', '«'];

    // MARK: Spaces next to Chinese and Japanese

    /// <summary>
    /// The one place that says whether a space belongs between a Chinese or Japanese character and the Latin word or the number
    /// beside it, for joined parts, words put right, snippets and text fitted to the cursor. Chinese gets one, as the clean-up
    /// prompt asks for ("用 SwiftUI 写 3 个页面"); Japanese doesn't ("Claudeにまとめてもらう"), so kana never do, nor kanji in
    /// a text that <see cref="IsJapanese"/>.
    /// </summary>
    internal static bool SpacedFromLatin(int character, bool japanese) => !japanese && IsHan(character);

    /// <summary>
    /// Whether the text these are pieces of is Japanese: it has kana, and no character that only Chinese writes, so a Chinese
    /// sentence with a Japanese word in it stays Chinese. Kanji alone can't be told from Chinese, and count as that.
    /// </summary>
    internal static bool IsJapanese(params IEnumerable<string> texts)
    {
        var kana = false;
        foreach (var text in texts)
        {
            foreach (var rune in text.EnumerateRunes())
            {
                if (OnlyChinese.Contains(rune.Value)) return false;
                kana |= IsKana(rune.Value);
            }
        }
        return kana;
    }

    /// <summary>Everyday characters of Chinese, simplified and traditional, that Japanese has no use for.</summary>
    private static readonly HashSet<int> OnlyChinese = "这這们們吗嗎呢吧么麼你妳您她很说說对對让讓给还沒".EnumerateRunes().Select(rune => rune.Value).ToHashSet();

    /// <summary>Han in every block, the supplementary planes too (𠮷).</summary>
    internal static bool IsHan(int value) =>
        value is >= 0x3400 and <= 0x4DBF or >= 0x4E00 and <= 0x9FFF or >= 0xF900 and <= 0xFAFF or >= 0x20000 and <= 0x3FFFF;

    /// <summary>Kana, half-width ones too.</summary>
    internal static bool IsKana(int value) =>
        value is >= 0x3040 and <= 0x30FF or >= 0x31F0 and <= 0x31FF or >= 0xFF66 and <= 0xFF9F or >= 0x1B000 and <= 0x1B16F;

    /// <summary>
    /// Script written without spaces between words: Han, kana, CJK punctuation and full-width forms. Not Hangul, unlike
    /// <see cref="IsCJK"/>: Korean separates its words with spaces, so two Korean chunks need one between them.
    /// </summary>
    internal static bool JoinsWithoutSpace(Rune s) => IsCJK(s) && s.Value is not (>= 0xAC00 and <= 0xD7AF);

    internal static bool IsCJK(Rune s) => s.Value switch
    {
        >= 0x3000 and <= 0x303F => true, // CJK punctuation
        >= 0x3040 and <= 0x30FF => true, // Kana
        >= 0x3400 and <= 0x4DBF or >= 0x4E00 and <= 0x9FFF or >= 0xF900 and <= 0xFAFF => true, // Han
        >= 0xAC00 and <= 0xD7AF => true, // Hangul
        >= 0xFF00 and <= 0xFFEF => true, // Full-width forms
        _ => false,
    };
}
