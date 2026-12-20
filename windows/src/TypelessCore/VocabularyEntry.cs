namespace TypelessCore;

/// <summary>
/// One entry of the vocabulary: a term, or a correction pair "heard → written" (WO-60) such as <c>TypeList → Typeless</c>
/// or <c>克劳德 → Claude</c>, which puts the written side in wherever the heard side comes out of a dictation, in code,
/// after the clean-up (or on the transcript when clean-up is off). Wispr Flow's dictionary, Aqua's Replacements and
/// VoiceInk's Word Replacements do the same; it fixes the names the speech model keeps getting wrong deterministically,
/// instead of hoping the clean-up follows a hint.
/// </summary>
/// <remarks>
/// The vocabulary is still the comma-separated text it always was, so a plain term stays a plain term and every saved
/// vocabulary reads as before; an entry is a pair when it holds an arrow (→, ->, =>, ⇒) with text on both sides. The
/// written side is what speech-to-text and the clean-up get as the vocabulary (see <see cref="Terms"/>), so the hints
/// stay terms. Same as macOS' <c>VocabularyEntry</c>.
/// </remarks>
public sealed record VocabularyEntry
{
    /// <summary>What recognition writes instead, replaced by <see cref="Term"/>; null for a plain term.</summary>
    public string? Heard { get; }
    /// <summary>The term, as it is written.</summary>
    public string Term { get; }

    /// <summary>The arrows a pair may be typed with; it's stored and shown with the first.</summary>
    public static readonly string[] Arrows = ["→", "->", "=>", "⇒"];

    public VocabularyEntry(string? heard, string term)
    {
        var trimmed = heard?.Trim();
        Heard = string.IsNullOrEmpty(trimmed) ? null : trimmed;
        Term = term.Trim();
    }

    /// <summary>
    /// An entry as it's typed or stored: "heard → written", or a term. An arrow with nothing on one side isn't a pair: the
    /// entry is a term, as typed.
    /// </summary>
    public static VocabularyEntry Parse(string text)
    {
        var trimmed = text.Trim();
        int first = -1, length = 0;
        foreach (var arrow in Arrows)
        {
            var found = trimmed.IndexOf(arrow, StringComparison.Ordinal);
            if (found >= 0 && (first < 0 || found < first))
            {
                first = found;
                length = arrow.Length;
            }
        }
        if (first >= 0)
        {
            var heard = trimmed[..first].Trim();
            var term = trimmed[(first + length)..].Trim();
            if (heard.Length > 0 && term.Length > 0) return new VocabularyEntry(heard, term);
        }
        return new VocabularyEntry(null, trimmed);
    }

    public bool IsPair => Heard != null;

    /// <summary>The entry as it's stored and shown: "TypeList → Typeless", or the term.</summary>
    public string Text => Heard is { } heard ? $"{heard} → {Term}" : Term;

    /// <summary>The longer side in UTF-16 code units, which an import holds to <see cref="VocabularyTransfer.MaxTermLength"/>.</summary>
    internal int LongestSide => Math.Max(Term.Length, Heard?.Length ?? 0);

    /// <summary>An entry as it's stored: "TypeList -> Typeless" is "TypeList → Typeless".</summary>
    public static string Normalized(string text) => Parse(text).Text;

    /// <summary>The terms of the entries, the written side of a pair, in order: the vocabulary speech-to-text and the clean-up get.</summary>
    public static List<string> Terms(IEnumerable<string> entries) =>
        entries.Select(entry => Parse(entry).Term).Where(term => term.Length > 0).ToList();

    /// <summary>The entries' pairs, in order, as corrections from the heard side to the written one.</summary>
    public static List<Correction> Pairs(IEnumerable<string> entries) =>
        entries.Select(Parse).Where(entry => entry.Heard != null).Select(entry => new Correction(entry.Heard!, entry.Term)).ToList();

    /// <summary>
    /// <paramref name="text"/> with each pair's heard side replaced by its written side, as written. The heard side is
    /// found the way a snippet's trigger is (<see cref="SnippetExpander"/>): in any case and in full- or half-width forms,
    /// as a whole word at a Latin edge but anywhere next to Chinese or Japanese (克劳德 is found in 我用克劳德写), with a
    /// space put in where Claude then meets Chinese, as the clean-up writes it. The longest heard side wins where two
    /// overlap, the text is searched once (a written side is never searched again), and the punctuation around a match
    /// stays. <c>Count</c>: how many places changed.
    /// </summary>
    public static (string Text, int Count) Replace(string text, IReadOnlyList<Correction> pairs)
    {
        if (pairs.Count == 0 || text.Length == 0) return (text, 0);
        var snippets = pairs.Select(pair => new Snippet { Id = "", Trigger = pair.Heard, Expansion = pair.Corrected }).ToList();
        return SnippetExpander.Substitute(text, snippets, asWords: true);
    }
}
