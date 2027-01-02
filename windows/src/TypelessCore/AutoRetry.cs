using System.Text.Json.Serialization;

namespace TypelessCore;

/// <summary>
/// A dictation, or a file, that failed because the network or the provider was down, transcribed by itself once that has
/// passed (see docs/DESIGN.md §Failed dictations by themselves). What is decided here: which failures time can mend, which
/// entry goes next, when, and how many times. The app only carries it out, on the path Re-transcribe takes. The cases are in
/// <c>testdata/auto-retry-cases.json</c>, read by both test suites.
/// </summary>
public static class AutoRetry
{
    /// <summary>Only dictations of about the last day: an older one's text is no longer waited for.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);
    /// <summary>
    /// How long after a failure the next attempt comes, by how many the entry has had. As many attempts as gaps, ever:
    /// each may cost the user money.
    /// </summary>
    public static readonly IReadOnlyList<TimeSpan> Gaps =
        [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30), TimeSpan.FromHours(2)];
    public static int MaxTries => Gaps.Count;
    /// <summary>Wi-Fi comes and goes a few times as it comes back: the network counts as back once it has been left alone this long.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(5);
    /// <summary>How long after a dictation (or the launch) nothing is sent: the next dictation often follows at once.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromSeconds(10);
    /// <summary>After an attempt by itself failed, the network coming back brings the next one no sooner than this.</summary>
    public static readonly TimeSpan ShortestGap = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Why it failed, when time can mend it; the later, the longer it takes to pass. Stored with the entry
    /// (<see cref="Mark"/>) as its lower-case name, so a name never changes.
    /// </summary>
    public enum Cause
    {
        /// <summary>The provider couldn't be reached.</summary>
        Network,
        /// <summary>It didn't answer in time.</summary>
        Timeout,
        /// <summary>It answered with an error of its own (5xx).</summary>
        Server,
        /// <summary>It asked to be left alone for a while (429, 408).</summary>
        Busy,
    }

    private static string RawValue(Cause cause) => cause switch
    {
        Cause.Network => "network",
        Cause.Timeout => "timeout",
        Cause.Server => "server",
        _ => "busy",
    };

    private static Cause? Parse(string? raw) => raw switch
    {
        "network" => Cause.Network,
        "timeout" => Cause.Timeout,
        "server" => Cause.Server,
        "busy" => Cause.Busy,
        _ => null,
    };

    /// <summary>Whether <paramref name="raw"/> is one of the names a <see cref="Mark"/> is stored with.</summary>
    internal static bool IsCause(string raw) => Parse(raw) != null;

    /// <summary>
    /// Null for a failure that would only come again: a key, credit, a request the provider won't take, an answer it can't
    /// be right about, the recognizer on this PC, or Esc.
    /// </summary>
    public static Cause? CauseOf(ApiException error) => error.Kind switch
    {
        ApiErrorKind.Network => Cause.Network,
        ApiErrorKind.Timeout => Cause.Timeout,
        ApiErrorKind.Http when error.Status is 408 or 429 => Cause.Busy,
        ApiErrorKind.Http when error.Status is >= 500 and <= 599 => Cause.Server,
        _ => null,
    };

    /// <summary>
    /// What a failed entry keeps about it, in its <c>session.json</c>. An entry without one (from before this, or whose
    /// failure time can't mend) is never sent by itself. Never changed in place, so a copy of the entry can share it.
    /// </summary>
    public sealed record Mark
    {
        /// <summary>A <see cref="AutoRetry.Cause"/>'s name; one this version doesn't know counts as none.</summary>
        [JsonPropertyName("cause")] public string Cause { get; init; } = "";
        [JsonPropertyName("failedAt")] public DateTimeOffset FailedAt { get; init; }
        /// <summary>The provider's <c>Retry-After</c>: not before this.</summary>
        [JsonPropertyName("notBefore")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? NotBefore { get; init; }
        /// <summary>How many times it was sent by itself, counted as each attempt starts, so a crash or a quit can't start over. One that isn't there counts as all of them.</summary>
        [JsonPropertyName("tries")] public int Tries { get; init; } = MaxTries;
    }

    /// <summary>
    /// The mark of a run whose segments failed with <paramref name="errors"/>: null unless time can mend every one of them.
    /// </summary>
    /// <param name="before">The entry's mark until now, whose attempts stay counted.</param>
    /// <param name="gained">
    /// The run gained segments (a file's): its attempts start anew, as only what's missing is sent and nothing is paid for twice.
    /// </param>
    public static Mark? MarkFor(IReadOnlyList<ApiException> errors, Mark? before, DateTimeOffset now, bool gained = false)
    {
        var causes = errors.Select(CauseOf).ToList();
        if (causes.Count == 0 || causes.Contains(null)) return null;
        // The one that takes the longest to pass.
        var cause = (Cause)causes.Max(c => (int)c!.Value);
        var wait = errors.Max(error => error.RetryAfter);
        return new Mark
        {
            Cause = RawValue(cause),
            FailedAt = now,
            NotBefore = wait is { } seconds ? now.AddSeconds(Math.Min(seconds, LongestWait)) : null,
            Tries = gained ? 0 : before?.Tries ?? 0,
        };
    }

    /// <summary>A longer <c>Retry-After</c> outlasts <see cref="MaxAge"/> all the same, and a date has an end.</summary>
    private const double LongestWait = 7 * 24 * 60 * 60;

    /// <summary>A failed dictation or file that Re-transcribe could run: its recording is there, and it's no question or edit.</summary>
    public readonly record struct Entry(DateTimeOffset Date, Mark Mark, bool IsFile = false);

    /// <param name="NetworkDown">The system says there's no network (and the provider isn't on this PC).</param>
    /// <param name="NetworkBackAt">When the network last changed while up, the launch included.</param>
    /// <param name="FreeSince">Since when no dictation is recording or being processed (the launch, if none was); null while one is.</param>
    /// <param name="OverLimit">This month's spend has reached the limit the user set.</param>
    public readonly record struct Conditions(bool NetworkDown, DateTimeOffset NetworkBackAt, DateTimeOffset? FreeSince, bool OverLimit);

    public abstract record Decision
    {
        /// <summary>The entry at this index, now.</summary>
        public sealed record Run(int Index) : Decision;
        /// <summary>Nothing before this; ask again then.</summary>
        public sealed record Wait(DateTimeOffset Until) : Decision;
        /// <summary>Nothing, until something changes: a dictation ends, or the network comes back.</summary>
        public sealed record Nothing : Decision;
    }

    /// <summary>What to do at <paramref name="now"/>. Of the entries that are due, the newest dictation goes first.</summary>
    public static Decision Next(IReadOnlyList<Entry> entries, DateTimeOffset now, Conditions conditions)
    {
        if (conditions.NetworkDown || conditions.OverLimit || conditions.FreeSince is not { } freeSince) return new Decision.Nothing();
        // While the provider is in trouble, one entry finds out for all: the others wait as long as the last failure says.
        // A dictation never waits for what a file ran into, an hour's allowance say.
        var byDictations = Later(freeSince + Quiet, conditions.NetworkBackAt + Settle);
        var byAny = byDictations;
        foreach (var entry in entries)
        {
            if (!MayRun(entry, now)) continue;
            var held = HoldAfter(entry.Mark, conditions);
            byAny = Later(byAny, held);
            if (!entry.IsFile) byDictations = Later(byDictations, held);
        }
        int? first = null;
        DateTimeOffset? soonest = null;
        for (var i = 0; i < entries.Count; i++)
        {
            if (!MayRun(entries[i], now)) continue;
            var due = Later(entries[i].IsFile ? byAny : byDictations, Due(entries[i].Mark, conditions));
            if (soonest is not { } sooner || due < sooner) soonest = due;
            if (due <= now && (first is not { } best || entries[i].Date > entries[best].Date)) first = i;
        }
        if (first is { } index) return new Decision.Run(index);
        return soonest is { } until ? new Decision.Wait(until) : new Decision.Nothing();
    }

    /// <summary>What the capsule says once <paramref name="count"/> of them have their text, and no dictation is under way.</summary>
    public static string Message(int count) => count == 1
        ? L("之前的 1 条听写已转写，在历史记录里", "1 earlier dictation transcribed — in History")
        : L($"之前的 {count} 条听写已转写，在历史记录里", $"{count} earlier dictations transcribed — in History");

    private static bool MayRun(Entry entry, DateTimeOffset now) =>
        Parse(entry.Mark.Cause) != null && entry.Mark.Tries < MaxTries && now - entry.Date < MaxAge;

    /// <summary>When <paramref name="mark"/>'s entry is due: after its gap, or as soon as the network it was waiting for is back.</summary>
    private static DateTimeOffset Due(Mark mark, Conditions conditions)
    {
        var due = mark.FailedAt + Gaps[Math.Clamp(mark.Tries, 0, Gaps.Count - 1)];
        if (IsBack(mark, conditions))
        {
            var back = conditions.NetworkBackAt + Settle;
            if (mark.Tries > 0) back = Later(back, mark.FailedAt + ShortestGap);
            if (back < due) due = back;
        }
        return mark.NotBefore is { } asked ? Later(due, asked) : due;
    }

    /// <summary>Until when a failure holds the other entries back: a minute, five once an attempt by itself failed too.</summary>
    private static DateTimeOffset HoldAfter(Mark mark, Conditions conditions)
    {
        var asked = mark.NotBefore ?? DateTimeOffset.MinValue;
        return IsBack(mark, conditions) ? asked : Later(asked, mark.FailedAt + Gaps[Math.Clamp(mark.Tries, 0, 1)]);
    }

    /// <summary>The network has come back since, which may be what it was waiting for.</summary>
    private static bool IsBack(Mark mark, Conditions conditions) =>
        Parse(mark.Cause) is Cause.Network or Cause.Timeout && conditions.NetworkBackAt > mark.FailedAt;

    private static DateTimeOffset Later(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;
}
