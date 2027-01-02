using System.Globalization;

namespace TypelessCore;

/// <summary>
/// How dictations went lately, for the copied diagnostics (docs/DESIGN.md §Diagnostics): counts and waits worked out from
/// History when the report is made, never at launch. The same as macOS's (<c>Reliability.swift</c>), with shared cases in
/// <c>testdata/reliability-cases.json</c>.
/// </summary>
public static class Reliability
{
    /// <summary>The spans reported, in days.</summary>
    public static readonly IReadOnlyList<int> Spans = [7, 30];

    /// <summary>Re-transcribe ran a saved dictation again (a record's <c>timing.rerun</c>). Stored, so the name never changes.</summary>
    public const string RerunByUser = "user";
    /// <summary>A failed dictation sent again once what was wrong had passed (<see cref="AutoRetry"/>).</summary>
    public const string RerunByItself = "itself";

    private const long DayMilliseconds = 86_400_000;

    /// <summary>One History record as it counts here: its kind, states and times, never its text.</summary>
    /// <param name="Status">The record's status by its stored name.</param>
    public sealed record Entry(long EpochMilliseconds, HistoryKind Kind, string Status, bool HasText)
    {
        /// <summary>What a failed one's <see cref="AutoRetry.Mark"/> says; null without one.</summary>
        public string? Cause { get; init; }
        /// <summary><see cref="Diagnostics.ErrorKind(string?)"/> of a failed one's error, never the message.</summary>
        public string? ErrorKind { get; init; }
        public string? Delivery { get; init; }
        /// <summary>Key release → the text ready, in seconds.</summary>
        public double? Wait { get; init; }
        /// <summary><see cref="RerunByUser"/> or <see cref="RerunByItself"/>; null for a dictation's own run.</summary>
        public string? Rerun { get; init; }
    }

    public sealed record Failure(string Cause, int Count);

    public sealed record Figures(int Days)
    {
        /// <summary>Done, or inserted without its clean-up.</summary>
        public int Finished { get; init; }
        /// <summary>Of those, the ones that failed first and got their text with nobody asking.</summary>
        public int Recovered { get; init; }
        /// <summary>Of those, the ones whose clean-up failed.</summary>
        public int WithoutCleanup { get; init; }
        /// <summary>Of those, the ones left on the clipboard: nowhere to paste, or the paste didn't land.</summary>
        public int Copied { get; init; }
        /// <summary>Failed and still so, the most frequent cause first.</summary>
        public IReadOnlyList<Failure> Failures { get; init; } = [];
        public double? MedianWait { get; init; }
        public double? SlowWait { get; init; }
    }

    /// <summary>Entries from before this (epoch milliseconds) count in no span.</summary>
    public static long Oldest(long nowMilliseconds) => nowMilliseconds - Spans.Max() * DayMilliseconds;

    /// <summary>The figures of each span. Dictations and translations only: a question, an edit or a file ends another way.</summary>
    public static List<Figures> FiguresOf(IEnumerable<Entry> entries, long nowMilliseconds)
    {
        var dictations = entries.Where(e => e.Kind is HistoryKind.Dictation or HistoryKind.Translation).ToList();
        return Spans.Select(days =>
        {
            var from = nowMilliseconds - days * DayMilliseconds;
            return Count(dictations.Where(e => e.EpochMilliseconds > from), days);
        }).ToList();
    }

    private static Figures Count(IEnumerable<Entry> entries, int days)
    {
        int finished = 0, recovered = 0, withoutCleanup = 0, copied = 0;
        var failures = new Dictionary<string, int>(StringComparer.Ordinal);
        var waits = new List<double>();
        foreach (var entry in entries)
        {
            switch (entry.Status)
            {
                case "done" or "polishFailed":
                    finished++;
                    if (entry.Status == "polishFailed") withoutCleanup++;
                    if (entry.Rerun == RerunByItself && entry.HasText) recovered++;
                    // A run again says nothing of the wait after the key, and its text may be wanted on the clipboard.
                    if (entry.Rerun != null) break;
                    if (entry.Delivery is "copied" or "failed") copied++;
                    if (entry.Wait is { } wait && double.IsFinite(wait) && wait >= 0) waits.Add(wait);
                    break;
                case "failed":
                    var cause = CauseOf(entry);
                    failures[cause] = failures.GetValueOrDefault(cause) + 1;
                    break;
                // Anything else is under way, or was stopped by the user.
            }
        }
        waits.Sort();
        return new Figures(days)
        {
            Finished = finished,
            Recovered = recovered,
            WithoutCleanup = withoutCleanup,
            Copied = copied,
            Failures = failures.Select(pair => new Failure(pair.Key, pair.Value))
                .OrderByDescending(failure => failure.Count).ThenBy(failure => failure.Cause, StringComparer.Ordinal).ToList(),
            MedianWait = Percentile(50, waits),
            SlowWait = Percentile(95, waits),
        };
    }

    /// <summary>Only names known here: the record's file could say anything.</summary>
    private static string CauseOf(Entry entry) =>
        entry.Cause is { } cause && AutoRetry.IsCause(cause) ? cause : entry.ErrorKind ?? "error";

    /// <summary>The nearest rank: a wait somebody had, the same on both platforms.</summary>
    private static double? Percentile(int percent, List<double> sorted) =>
        sorted.Count == 0 ? null : sorted[(percent * sorted.Count + 99) / 100 - 1];

    /// <summary><c>last 7 days: 42 finished, 1 recovered by themselves, …</c>, as the report says it.</summary>
    public static string Line(Figures figures)
    {
        static string Text(int count) => count.ToString(CultureInfo.InvariantCulture);
        var causes = string.Join(", ", figures.Failures.Select(f => f.Cause + " × " + Text(f.Count)));
        var wait = figures is { MedianWait: { } median, SlowWait: { } slow }
            ? "release to text " + Diagnostics.Seconds(median) + " median, " + Diagnostics.Seconds(slow) + " 95th percentile"
            : "no wait measured";
        return "last " + Text(figures.Days) + " days: " + Text(figures.Finished) + " finished, "
            + Text(figures.Recovered) + " recovered by themselves, "
            + Text(figures.Failures.Sum(f => f.Count)) + " failed" + (causes.Length == 0 ? "" : " (" + causes + ")") + ", "
            + Text(figures.WithoutCleanup) + " without clean-up, "
            + Text(figures.Copied) + " copied instead of pasted, " + wait;
    }
}
