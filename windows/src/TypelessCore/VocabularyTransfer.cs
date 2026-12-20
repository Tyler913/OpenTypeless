using System.Text;

namespace TypelessCore;

/// <summary>
/// The vocabulary in and out of a file. Exported as CSV (each term with what recognition heard instead, when it was
/// learned from a correction, for reference) or as plain text, a term per line; imported from either, or from a list
/// another app exported, and merged into the vocabulary without duplicates. Only terms and the user's own correction
/// pairs (WO-60, a "replaces" column, or "heard → written" in a text file) are imported, never the misheard forms
/// learned from corrections: those are for reference.
/// </summary>
public static class VocabularyTransfer
{
    /// <summary>
    /// A vocabulary term, and the misheard forms it was learned from (none for a term the user typed in); for a correction
    /// pair (<see cref="VocabularyEntry"/>), what it replaces.
    /// </summary>
    public sealed record Term(string Text, IReadOnlyList<string> HeardAs, string? Replaces = null)
    {
        /// <summary>The entry, as the vocabulary and a text file hold it.</summary>
        public string Entry => string.IsNullOrEmpty(Replaces) ? Text : new VocabularyEntry(Replaces, Text).Text;
    }

    /// <summary>A header with any of these as its first column is a header, not a term ("term" is what the export writes).</summary>
    internal static readonly HashSet<string> Headers = ["term", "terms", "word", "words", "phrase", "phrases", "vocabulary", "词", "词汇", "术语"];

    /// <summary>A header's column of what a correction pair replaces ("replaces" is what the export writes).</summary>
    internal static readonly HashSet<string> ReplacesHeaders = ["replaces", "replace", "替换"];

    /// <summary>The files the import takes: a CSV or tab-separated table (its first column), or text.</summary>
    public static readonly string[] ImportExtensions = ["csv", "tsv", "txt"];

    /// <summary>
    /// Every term goes into every clean-up request, so an import leaves out any longer than this, in UTF-16 code units
    /// (which both apps count the same way): that's a sentence or a pasted paragraph, not a name.
    /// </summary>
    public const int MaxTermLength = 64;

    /// <summary>Nor does an import take the vocabulary past this many terms (a few thousand tokens in every request).</summary>
    public const int MaxTerms = 1000;

    /// <summary>What importing a file does to the vocabulary.</summary>
    /// <param name="Added">The new terms, each once and spelled as it first appears, in the file's order.</param>
    /// <param name="Known">Terms already in the vocabulary.</param>
    /// <param name="TooLong">Terms left out for being longer than <see cref="MaxTermLength"/>.</param>
    /// <param name="OverLimit">New terms left out because the vocabulary would hold more than <see cref="MaxTerms"/>.</param>
    /// <param name="SameHeard">Pairs left out because a pair already there (or earlier in the file) corrects the same
    /// heard form: only the first is ever applied, so this one would do nothing (round 13c SF-7).</param>
    public sealed record ImportPlan(List<string> Added, int Known, int TooLong, int OverLimit, int SameHeard = 0);

    private static readonly char[] LineBreaks = ['\r', '\n'];
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly UnicodeEncoding StrictUtf16LittleEndian = new(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: true);
    private static readonly UnicodeEncoding StrictUtf16BigEndian = new(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: true);

    /// <summary>
    /// "term,heardAs" and a line per term, misheard forms separated by "; ", CRLF line ends; with a third column,
    /// "replaces", when there are correction pairs (a vocabulary without any is written as before).
    /// </summary>
    public static string ToCsv(IEnumerable<Term> terms)
    {
        var list = terms.ToList();
        var pairs = list.Any(term => !string.IsNullOrEmpty(term.Replaces));
        var builder = new StringBuilder(pairs ? "term,heardAs,replaces\r\n" : "term,heardAs\r\n");
        foreach (var term in list)
        {
            builder.Append(Csv.SpreadsheetField(term.Text)).Append(',').Append(Csv.SpreadsheetField(string.Join("; ", term.HeardAs)));
            if (pairs) builder.Append(',').Append(Csv.SpreadsheetField(term.Replaces ?? ""));
            builder.Append("\r\n");
        }
        return builder.ToString();
    }

    /// <summary>An entry per line: a term, or "heard → written".</summary>
    public static string ToText(IEnumerable<Term> terms) => string.Concat(terms.Select(term => term.Entry + "\n"));

    /// <summary>The file's bytes: UTF-8, the CSV with a byte-order mark so Excel reads it as UTF-8.</summary>
    public static byte[] Data(IEnumerable<Term> terms, bool csv)
    {
        if (csv) return [.. HistoryExport.ByteOrderMark, .. Encoding.UTF8.GetBytes(ToCsv(terms))];
        return Encoding.UTF8.GetBytes(ToText(terms));
    }

    /// <summary>A file's terms, read the way its extension (without the dot) says: a table's first column, or text.</summary>
    public static List<string> TermsFromFile(string text, string extension) =>
        extension.ToLowerInvariant() is "csv" or "tsv" ? TermsFromCsv(text) : TermsFromText(text);

    /// <summary>
    /// An imported file's text: UTF-8 with or without a byte-order mark, or UTF-16 with one (Excel's "Unicode text").
    /// Null for anything else, such as a CSV Excel saved in the system's legacy encoding: guessing that would import
    /// garbled terms.
    /// </summary>
    public static string? Decode(byte[] data)
    {
        // An odd byte at the end of UTF-16 is half a character: the strict decoder refuses it, as macOS does.
        try
        {
            if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF) return StrictUtf8.GetString(data, 3, data.Length - 3);
            if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE) return StrictUtf16LittleEndian.GetString(data, 2, data.Length - 2);
            if (data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF) return StrictUtf16BigEndian.GetString(data, 2, data.Length - 2);
            return StrictUtf8.GetString(data);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>
    /// The terms in a CSV: the first column of each row (the others, like the export's misheard forms, aren't terms),
    /// after a header row; with a "replaces" column, a row's term as a correction pair ("TypeList → Typeless").
    /// </summary>
    public static List<string> TermsFromCsv(string text) => TermsFromTable(Csv.Rows(text));

    /// <summary>
    /// The terms in a text file: a term per line, or separated by commas the way the vocabulary field takes them. A file
    /// whose first line holds a tab is a table (Excel saves "Unicode Text" as a .txt with tabs between the columns), so
    /// its first column is read.
    /// </summary>
    public static List<string> TermsFromText(string text)
    {
        var lineEnd = text.IndexOfAny(LineBreaks);
        var firstLine = lineEnd < 0 ? text : text[..lineEnd];
        return firstLine.Contains('\t') ? TermsFromTable(Csv.Rows(text, '\t')) : Split(text);
    }

    /// <summary>
    /// What importing <paramref name="imported"/> into a vocabulary holding <paramref name="existing"/> does. Terms are
    /// compared without case (<c>ToLowerInvariant()</c> here, <c>lowercased()</c> on macOS: they differ only for a few
    /// letters such as Turkish İ, the same as everywhere else the vocabulary is compared).
    /// </summary>
    /// <remarks>
    /// An entry is compared and added as it's stored (<see cref="VocabularyEntry.Normalized"/>: "a -> b" is "a → b"), and
    /// a pair is held to the length on each side. A pair whose heard side, as compared (<see cref="SnippetExpander.Key"/>),
    /// another pair already corrects is left out: the first is the one applied.
    /// </remarks>
    public static ImportPlan Plan(IEnumerable<string> imported, IReadOnlyCollection<string> existing, int limit = MaxTerms)
    {
        var known = existing.Select(item => VocabularyEntry.Normalized(item).ToLowerInvariant()).ToHashSet();
        var heardKeys = existing.Select(item => HeardKey(VocabularyEntry.Parse(item))).OfType<string>().ToHashSet();
        var seen = new HashSet<string>();
        var added = new List<string>();
        int knownCount = 0, tooLong = 0, overLimit = 0, sameHeard = 0;
        foreach (var item in imported)
        {
            var entry = VocabularyEntry.Parse(item);
            var term = entry.Text;
            var key = term.ToLowerInvariant();
            if (!seen.Add(key)) continue;
            var heardKey = HeardKey(entry);
            if (known.Contains(key)) knownCount++;
            else if (entry.LongestSide > MaxTermLength) tooLong++;
            else if (heardKey != null && heardKeys.Contains(heardKey)) sameHeard++;
            else if (existing.Count + added.Count >= limit) overLimit++;
            else
            {
                added.Add(term);
                if (heardKey != null) heardKeys.Add(heardKey);
            }
        }
        return new ImportPlan(added, knownCount, tooLong, overLimit, sameHeard);
    }

    /// <summary>A pair's heard side as compared, null for a plain term (or a heard side with nothing to find).</summary>
    private static string? HeardKey(VocabularyEntry entry)
    {
        if (entry.Heard is not { } heard) return null;
        var key = SnippetExpander.Key(heard);
        return key.Length == 0 ? null : key;
    }

    /// <summary>The vocabulary field's text with <paramref name="terms"/> added after what's there, separated by commas.</summary>
    public static string Merged(string vocabulary, IReadOnlyCollection<string> terms)
    {
        if (terms.Count == 0) return vocabulary;
        var current = vocabulary.Trim();
        var joined = string.Join(", ", terms);
        return current.Length == 0 ? joined : current + ", " + joined;
    }

    private static List<string> TermsFromTable(List<List<string>> rows)
    {
        var replacesColumn = -1;
        if (rows.Count > 0 && rows[0].Count > 0 && Headers.Contains(rows[0][0].Trim().ToLowerInvariant()))
        {
            replacesColumn = rows[0].FindIndex(cell => ReplacesHeaders.Contains(cell.Trim().ToLowerInvariant()));
            rows.RemoveAt(0);
        }
        return rows.SelectMany(row =>
        {
            var terms = Split(Csv.Unprotected(row.Count > 0 ? row[0] : ""));
            if (replacesColumn <= 0 || replacesColumn >= row.Count || terms.Count != 1) return terms;
            // Each of what it replaces, separated by semicolons, as a pair with the term.
            var heard = Csv.Unprotected(row[replacesColumn]).Split(';').Select(h => h.Trim()).Where(h => h.Length > 0).ToList();
            return heard.Count == 0 ? terms : heard.Select(h => new VocabularyEntry(h, terms[0]).Text).ToList();
        }).ToList();
    }

    /// <summary>
    /// Splits where the vocabulary field does (commas, full-width commas, line breaks), since a term that held one would
    /// be cut there once it's in the field anyway.
    /// </summary>
    private static List<string> Split(string text) =>
        text.Split([',', '，', '\n', '\r']).Select(term => term.Trim()).Where(term => term.Length > 0).ToList();
}
