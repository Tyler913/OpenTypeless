namespace TypelessCore;

/// <summary>
/// "Asked lately", on Ask's page (4.0): the last questions History has, each with the start of its answer, at most
/// <see cref="Limit"/>; none while History keeps nothing. Before the first question there are <see cref="Examples"/> of what to
/// ask. Nothing is kept for it, sent or logged. The same as macOS' <c>AskedLately</c>; both test suites read
/// <c>testdata/asked-lately-cases.json</c>.
/// </summary>
public static class AskedLately
{
    public const int Limit = 4;

    /// <summary>A History record, as far as the choice looks at it: its question is as it was said.</summary>
    public readonly record struct Candidate(string Id, HistoryPruning.Kind Status, HistoryKind Kind, string Question, string? Answer,
                                            DateTimeOffset Date)
    {
        /// <summary>Its texts aren't for a log.</summary>
        public override string ToString() => nameof(Candidate);
    }

    /// <summary>A question asked, on one line, and the start of its answer on another; <paramref name="Id"/> is its History record's.</summary>
    public sealed record Asked(string Id, string Question, string Answer, DateTimeOffset Date)
    {
        /// <summary>Its texts aren't for a log.</summary>
        public override string ToString() => nameof(Asked);
    }

    /// <summary>
    /// The newest answered questions among <paramref name="records"/>, which are newest first; one asked again only once, as it
    /// was asked last. <paramref name="isKept"/>: false while History keeps nothing.
    /// </summary>
    public static IReadOnlyList<Asked> Questions(IEnumerable<Candidate> records, bool isKept = true)
    {
        var found = new List<Asked>();
        if (!isKept) return found;
        foreach (var record in records)
        {
            if (record.Kind != HistoryKind.Question || record.Status != HistoryPruning.Kind.Finished) continue;
            var question = ListLine.StartOf(record.Question);
            var answer = ListLine.StartOf(record.Answer ?? "");
            if (question.Length == 0 || answer.Length == 0
                || found.Any(asked => asked.Question.ToLowerInvariant() == question.ToLowerInvariant())) continue;
            found.Add(new Asked(record.Id, question, answer, record.Date));
            if (found.Count == Limit) break;
        }
        return found;
    }

    /// <summary>What one might ask, in the app's language: a question of its own, one about the text selected, and one about a word.</summary>
    public static IReadOnlyList<string> Examples =>
    [
        L("怎么礼貌地推掉一个会议？", "How do I politely turn down a meeting?"),
        L("我选中的这段文字主要说了什么？", "What are the main points of the text I selected?"),
        L("「重要」还可以怎么说？", "What's another word for “important”?"),
    ];
}
