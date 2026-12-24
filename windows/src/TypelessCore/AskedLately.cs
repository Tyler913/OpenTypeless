namespace TypelessCore;

/// <summary>
/// "Asked lately" on Ask's page (4.0, WO-216): the newest questions History has, with their answers; before the first one,
/// examples of what to ask. The same as macOS' <c>AskedLately</c>, with shared cases in <c>testdata/asked-lately-cases.json</c>.
/// </summary>
public static class AskedLately
{
    /// <summary>At most this many questions.</summary>
    public const int Limit = 4;

    /// <summary>A History record, as far as the list looks at it.</summary>
    /// <param name="Id">The record's ID, which a click opens in History.</param>
    public readonly record struct Candidate(string Id, HistoryPruning.Kind Status, HistoryKind Kind, string Question, string Answer);

    /// <summary>A question as the page shows it: its text and its answer, each on one line.</summary>
    public readonly record struct Entry(string Id, string Question, string Answer);

    /// <summary>
    /// The newest <see cref="Limit"/> finished questions among <paramref name="records"/>, which are newest first: those with a
    /// question and an answer. None where History keeps none.
    /// </summary>
    public static List<Entry> Shown(IEnumerable<Candidate> records)
    {
        var shown = new List<Entry>();
        foreach (var record in records)
        {
            if (record.Kind != HistoryKind.Question || record.Status != HistoryPruning.Kind.Finished) continue;
            var (question, answer) = (OneLine(record.Question), OneLine(record.Answer));
            if (question.Length == 0 || answer.Length == 0) continue;
            shown.Add(new Entry(record.Id, question, answer));
            if (shown.Count == Limit) break;
        }
        return shown;
    }

    /// <summary>What to ask, before the first question: something to know, something about the text selected, something to write.</summary>
    public static IReadOnlyList<string> Examples =>
    [
        L("“截至”和“截止”有什么区别？", "What's the difference between “affect” and “effect”?"),
        L("选中一封信，问：这封信的语气会不会太硬？", "Select an email and ask: does this sound too harsh?"),
        L("怎么在表格里把两列合成一列？", "How do I join two columns in a spreadsheet?"),
    ];

    /// <summary>The start of <paramref name="text"/> with its line breaks and runs of white space as one space; a line never shows more.</summary>
    private static string OneLine(string text)
    {
        var start = text.Length > 400 ? text[..(char.IsHighSurrogate(text[399]) ? 399 : 400)] : text;
        return string.Join(" ", start.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
