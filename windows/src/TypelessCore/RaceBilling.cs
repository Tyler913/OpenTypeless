namespace TypelessCore;

/// <summary>
/// What a long dictation's part race costs (see <see cref="SegmentedPolish.RunParts"/>). Each part with the parts around
/// it is also asked on its own, a moment later, so its answer is there the moment the first one turns out to lean on them.
/// That second request is billed whatever becomes of it: an answer that came back and wasn't used is billed like any other
/// (<see cref="SegmentedPolishResult.Part.Raced"/>), and one cancelled after it was sent is billed at an estimate of its
/// prompt's input tokens (<see cref="SegmentedPolishResult.Part.RacedCancelled"/>): providers bill a cancelled stream's
/// prompt. And only <see cref="MaxParallelAlone"/> of them are out at once per dictation, so a ten-part dictation doesn't
/// put twenty requests on a rate-limited key at the same time. testdata/race-billing-cases.json holds the cases both apps
/// share. As macOS.
/// </summary>
public static class RaceBilling
{
    /// <summary>
    /// How many second requests (a part on its own) one dictation has out at once, at most. A part that finds no slot is
    /// asked on its own only after its first answer turned out to lean on the parts around it.
    /// </summary>
    public const int MaxParallelAlone = 4;

    /// <summary>What became of a part's second request by the time the part was done with it.</summary>
    public enum Second
    {
        /// <summary>Never sent: the first answer was used within the delay, or no slot was free.</summary>
        NotSent,
        /// <summary>Sent, and still out when the first answer was used: cancelled.</summary>
        InFlight,
        /// <summary>Its answer came back.</summary>
        Answered,
        /// <summary>It failed: nothing to bill.</summary>
        Failed,
    }

    /// <summary>How a second request is billed.</summary>
    public enum Billed
    {
        /// <summary>Nothing was sent, or it failed.</summary>
        None,
        /// <summary>Its answer is the part's answer, billed with it.</summary>
        Used,
        /// <summary>Its answer came back and wasn't used: billed as reported.</summary>
        Answer,
        /// <summary>Cancelled after it was sent: billed at an estimate of its prompt.</summary>
        Estimate,
    }

    /// <summary>How a part's second request is billed: what became of it, and whether its answer is the part's.</summary>
    public static Billed BilledAs(Second second, bool usedAlone) => second switch
    {
        Second.InFlight => Billed.Estimate,
        Second.Answered => usedAlone ? Billed.Used : Billed.Answer,
        _ => Billed.None,
    };

    /// <summary>
    /// The input tokens of a prompt made of <paramref name="messages"/>, by the rule used for servers that report none:
    /// what a cancelled request is billed at.
    /// </summary>
    public static int EstimatedInputTokens(IEnumerable<string> messages) => messages.Sum(m => TokenEstimate.Count(m) + 4);

    /// <summary>
    /// What a cancelled second request for <paramref name="transcript"/> on <paramref name="route"/> is billed at: its
    /// prompt's input tokens, no output, marked as an estimate; priced with the price the route's model already has.
    /// </summary>
    internal static CancelledPolish Cancelled(string transcript, PolishRoute route)
    {
        var options = route.Options with { Surrounding = null };
        var tokens = EstimatedInputTokens(ApiClient.PolishMessages(transcript, options));
        return new CancelledPolish(options.Model, route.Client.Endpoint.Id, new RequestUsage(tokens, 0, Estimated: true));
    }

    /// <summary>
    /// How many second requests a clean-up's parts were billed for although none of them was used, and how many of those
    /// at an estimate (the timing summary marks those "≈").
    /// </summary>
    public static (int Extra, int Estimated) Tally(IEnumerable<SegmentedPolishResult.Part> parts)
    {
        var list = parts.ToList();
        var estimated = list.Count(p => p.RacedCancelled != null);
        return (list.Count(p => p.Raced != null) + estimated, estimated);
    }
}

/// <summary>The slots for a dictation's second requests: at most <c>limit</c> out at once. Thread-safe.</summary>
public sealed class RaceSlots(int limit = RaceBilling.MaxParallelAlone)
{
    private readonly object _lock = new();
    private readonly int _limit = Math.Max(0, limit);
    private int _used;
    private int _peak;

    /// <summary>Takes a slot when one is free.</summary>
    public bool Take()
    {
        lock (_lock)
        {
            if (_used >= _limit) return false;
            _used++;
            _peak = Math.Max(_peak, _used);
            return true;
        }
    }

    /// <summary>Gives a slot back.</summary>
    public void Release()
    {
        lock (_lock) _used = Math.Max(0, _used - 1);
    }

    /// <summary>The most slots taken at once so far.</summary>
    public int Peak
    {
        get { lock (_lock) return _peak; }
    }
}

/// <summary>
/// A part's second request, as the part sees it: whether it went out, what came back, and, once the part is done with it
/// (<see cref="Close"/>), what becomes of it. Nothing is sent after <see cref="Close"/>, and an answer that comes back
/// after it is not the part's to bill: it was billed at the estimate. As macOS.
/// </summary>
internal sealed class RaceEntry(RaceSlots? slots)
{
    private readonly object _lock = new();
    private bool _closed;
    private bool _sent;
    private bool _finished;
    private HedgedPolishResult? _answer;
    private CancelledPolish? _estimate;

    /// <summary>
    /// Whether the request may go out now: the part isn't done with it, and a slot is free (held until <see cref="Finish"/>).
    /// <paramref name="estimate"/>: what it is billed at if it is cancelled, worked out by the request's own task before it
    /// goes out, so the part's answer never waits for it.
    /// </summary>
    public bool Start(CancelledPolish? estimate = null)
    {
        lock (_lock)
        {
            if (_closed || !(slots?.Take() ?? true)) return false;
            _sent = true;
            _estimate = estimate;
            return true;
        }
    }

    /// <summary>The request ended: with <paramref name="answer"/>, or null when it failed or was cancelled. Gives its slot back.</summary>
    public void Finish(HedgedPolishResult? answer)
    {
        lock (_lock)
        {
            if (!_closed) _answer = answer;
            _finished = true;
        }
        slots?.Release();
    }

    /// <summary>The part is done with it: what became of it, with its answer when one came back, and its estimate when it was still out.</summary>
    public (RaceBilling.Second Second, HedgedPolishResult? Answer, CancelledPolish? Estimate) Close()
    {
        lock (_lock)
        {
            _closed = true;
            if (_answer != null) return (RaceBilling.Second.Answered, _answer, null);
            if (!_sent) return (RaceBilling.Second.NotSent, null, null);
            return _finished ? (RaceBilling.Second.Failed, null, null) : (RaceBilling.Second.InFlight, null, _estimate);
        }
    }
}
