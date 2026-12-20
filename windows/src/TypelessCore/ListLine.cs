namespace TypelessCore;

/// <summary>
/// A dictation on one line for a list of them (WO-39, WO-52): Home's Recent, the tray panel's Recent and History's
/// entries all read it the same way. Its lines are joined by " · " and a list's bullets dropped, so a dictated list reads
/// as its items rather than "… - Update the changelog - Tag the build". The same on macOS (<c>ListLine</c>); both test
/// suites read testdata/list-line-cases.json.
/// </summary>
public static class ListLine
{
    /// <summary>The separator between a dictation's lines, and between a caption's items.</summary>
    public const string Separator = " · ";

    private static readonly string[] Bullets = ["- ", "• ", "* "];

    /// <summary><paramref name="text"/> on one line: each line trimmed, a leading "- ", "• " or "* " dropped, empty lines left out.</summary>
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
        return string.Join(Separator, items);
    }

    /// <summary>
    /// A caption of items joined by " · " ("Speech $0.19 · Clean-up $0.10") that wraps only after a separator, never
    /// inside an item, so a caption with too little room breaks into "Speech $0.19 ·" and "Clean-up $0.10" rather than
    /// "Clean-" and "up $0.10" or an ellipsis (WO-52). Spaces in an item become no-break spaces, a hyphen is followed by
    /// a word joiner, and the "·" stays at the end of the line before it.
    /// </summary>
    public static string WrappingBetweenItems(string caption) =>
        string.Join("\u00A0· ", caption.Split(Separator)
            .Select(item => item.Replace(" ", "\u00A0", StringComparison.Ordinal).Replace("-", "-\u2060", StringComparison.Ordinal)));
}
