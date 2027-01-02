namespace TypelessCore;

/// <summary>
/// Lower case for a key that both apps write or compare (the sync folder's keys, a word's in the vocabulary): each
/// character's own full mapping from Unicode, whatever the language and the letters around it, as Swift's
/// <c>lowercased()</c> gives it. <see cref="string.ToLowerInvariant"/> differs for one letter: it leaves İ as it is, where
/// Unicode has "i̇" (i and a combining dot). So "İstanbul" had one key on the Mac and another here, and each app took the
/// other's for a word removed there. Checked against <c>testdata/sync-cases.json</c> ("folds").
/// </summary>
public static class KeyFold
{
    /// <summary>The letter older versions left as it was in a key.</summary>
    internal const char DottedI = '\u0130';

    public static string Lower(string text) =>
        (text.Contains(DottedI) ? text.Replace("\u0130", "i\u0307", StringComparison.Ordinal) : text).ToLowerInvariant();
}
