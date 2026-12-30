namespace TypelessCore;

/// <summary>
/// A dictation on one line for a list of them (WO-39, WO-52): Home's Recent, the tray panel's Recent and History's
/// entries all read it the same way. Its lines are joined by " · " (a space after a comma or a colon, WO-143) and a list's bullets dropped, so a dictated list reads
/// as its items rather than "… - Update the changelog - Tag the build". The same on macOS (<c>ListLine</c>); both test
/// suites read testdata/list-line-cases.json.
/// </summary>
public static class ListLine
{
    /// <summary>The separator between a dictation's lines, and between a caption's items.</summary>
    public const string Separator = " · ";

    private static readonly string[] Bullets = ["- ", "• ", "* "];

    /// <summary>
    /// <paramref name="text"/> on one line: each line trimmed, a leading "- ", "• " or "* " dropped, empty lines left out.
    /// A line that ends in a comma, a colon or a semicolon runs on into the next one, so a greeting reads "Hi Dana, Thanks
    /// for the draft." and a list's lead-in "for the release: Update the changelog" rather than "Hi Dana, · Thanks"
    /// (WO-143): one space after <c>,</c> <c>:</c> <c>;</c>, none after <c>，</c> <c>：</c> <c>；</c>. Every other join is " · ".
    /// </summary>
    public static string Of(string text)
    {
        var items = new List<string>();
        foreach (var line in text.Split(['\r', '\n', '\u2028', '\u2029'], StringSplitOptions.RemoveEmptyEntries))
        {
            var item = line.Trim();
            foreach (var bullet in Bullets)
            {
                if (item.StartsWith(bullet, StringComparison.Ordinal)) item = item[bullet.Length..];
            }
            if (item.Length > 0) items.Add(item);
        }
        var result = new System.Text.StringBuilder();
        foreach (var item in items)
        {
            if (result.Length > 0) result.Append(JoinAfter(result[^1]));
            result.Append(item);
        }
        return result.ToString();
    }

    /// <summary>How much of a dictation a list's entry is made of (WO-197), in code points: many times what its two lines hold.</summary>
    public const int StartLength = 400;

    /// <summary>
    /// The start of <paramref name="text"/> on one line (<see cref="Of"/>), for an entry that shows two lines of it however
    /// long it is: a list of long dictations then costs no more than one of short ones.
    /// </summary>
    public static string StartOf(string text)
    {
        if (text.Length <= StartLength) return Of(text);
        var end = 0;
        for (var count = 0; count < StartLength && end < text.Length; count++)
        {
            end += char.IsHighSurrogate(text[end]) && end + 1 < text.Length && char.IsLowSurrogate(text[end + 1]) ? 2 : 1;
        }
        return Of(text[..end]);
    }

    /// <summary>
    /// The join after a line that ends in <paramref name="last"/>: a space after a Latin comma, colon or semicolon,
    /// nothing after a full-width one, otherwise the separator.
    /// </summary>
    internal static string JoinAfter(char last) => last switch
    {
        ',' or ':' or ';' => " ",
        '\uFF0C' or '\uFF1A' or '\uFF1B' => "",
        _ => Separator,
    };

    /// <summary>The joins a caption's or a hint's items may have: ", " (4.4, <see cref="ItemSeparator"/>), "，" and "、" in Chinese and Japanese, and the older " · ".</summary>
    public static readonly string[] ItemSeparators = [" · ", ", ", "\uFF0C", "\u3001"];

    /// <summary>The join between a caption's items in the UI language (4.4: a comma, not " · ").</summary>
    public static string ItemSeparator => L("，", ", ");

    /// <summary><paramref name="text"/>'s items and the joins between them (<see cref="ItemSeparators"/>), in order: one join fewer than items.</summary>
    internal static (List<string> Items, List<string> Joins) Items(string text)
    {
        var items = new List<string>();
        var joins = new List<string>();
        var from = 0;
        while (true)
        {
            var at = -1;
            string? join = null;
            foreach (var separator in ItemSeparators)
            {
                var found = text.IndexOf(separator, from, StringComparison.Ordinal);
                if (found >= 0 && (at < 0 || found < at))
                {
                    at = found;
                    join = separator;
                }
            }
            if (join is null) break;
            items.Add(text[from..at]);
            joins.Add(join);
            from = at + join.Length;
        }
        items.Add(text[from..]);
        return (items, joins);
    }

    /// <summary><paramref name="items"/> put back together, a line break allowed only after each join: " · " keeps its dot at the line's end.</summary>
    private static string Joined(IReadOnlyList<string> items, IReadOnlyList<string> joins)
    {
        var result = new System.Text.StringBuilder(items.Count > 0 ? items[0] : "");
        for (var i = 0; i < joins.Count && i + 1 < items.Count; i++)
        {
            result.Append(joins[i] == " · " ? "\u00A0· " : joins[i]).Append(items[i + 1]);
        }
        return result.ToString();
    }

    /// <summary>
    /// A caption of items joined by ", " ("Speech $0.19, Clean-up $0.10", or " · " and the CJK commas,
    /// <see cref="ItemSeparators"/>) that wraps after a join or between an item's label and its amount, never inside a
    /// label or inside an amount, so a caption with too little room breaks into "Speech $0.19," and "Clean-up $0.10"
    /// (WO-52), or "Nettoyage" and "0,14 $US" in a narrow column, rather than "Clean-" and "up", "$U" and "S" or an
    /// ellipsis (WO-67). The words of an item are runs of amount words (with a digit or a currency sign: "0,14", "$US",
    /// "&lt;$0.01") and runs of label words: a space inside a run becomes a no-break space, the one space between a label
    /// and an amount stays ordinary. A hyphen is followed by a word joiner, and a join stays at the end of the line before it.
    /// </summary>
    public static string WrappingBetweenItems(string caption)
    {
        var (items, joins) = Items(caption);
        return Joined(items.Select(WrappingItem).ToList(), joins);
    }

    private static string WrappingItem(string item)
    {
        var result = new System.Text.StringBuilder();
        bool? previous = null;
        foreach (var word in item.Split(' '))
        {
            var amount = IsAmount(word);
            if (previous is { } before) result.Append(before == amount ? '\u00A0' : ' ');
            result.Append(word.Replace("-", "-\u2060", StringComparison.Ordinal));
            previous = amount;
        }
        return result.ToString();
    }

    /// <summary>
    /// How much of a line <see cref="OnTwoLines"/> takes as one: about what the tray panel's hold card has room for in a
    /// caption, in Latin letters (a Cyrillic one counts 1.25, a Chinese, Japanese or Korean one 2.2).
    /// </summary>
    public const double HintRoom = 42;

    /// <summary>
    /// A hint of two items ("Tap once for hands-free, Esc to cancel") for a place two lines tall (WO-182): it breaks
    /// only after its join, so its second line is the second item, not that item's last word. An item too long for one
    /// line keeps its ordinary spaces (a long chord in "Tap … to finish"), and so does a text of more items: two lines
    /// then still hold it. One item is left as it is.
    /// </summary>
    public static string OnTwoLines(string hint)
    {
        var (items, joins) = Items(hint);
        if (items.Count != 2 || items.Any(item => HintWidth(item) + 2 > HintRoom)) return hint;
        return Joined(items.Select(item => item.Replace(' ', '\u00A0').Replace("-", "-\u2060", StringComparison.Ordinal)).ToList(), joins);
    }

    private static double HintWidth(string text) =>
        text.EnumerateRunes().Sum(rune => RowFit.IsIdeographic(rune.Value) ? 2.2 : rune.Value is >= 0x0400 and <= 0x052F ? 1.25 : 1);

    /// <summary>Whether a word is (part of) an amount: it has a decimal digit or a currency sign.</summary>
    internal static bool IsAmount(string word)
    {
        foreach (var c in word)
        {
            if (char.IsDigit(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.CurrencySymbol) return true;
        }
        return false;
    }
}
