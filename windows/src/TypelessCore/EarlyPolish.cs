namespace TypelessCore;

/// <summary>
/// The clean-up of a long dictation, started on its parts while the speaker is still talking. A long dictation is cleaned
/// up in parts (see <see cref="SegmentedPolish"/>), and a part said minutes before the key is released is final long before
/// then: its transcript won't change, nor will where the split puts it (see <see cref="SegmentedPolish.SettledParts"/>). So
/// as the chunks' transcripts come in, each part that is settled is sent at once, with the very request the clean-up at
/// release would send for it (<see cref="PartRequest"/>); at release only the parts said last, and the layout pass when
/// there is one, are left to wait for.
/// <para>
/// An answer is used only for a request that is byte for byte the one release sends (<see cref="PartRequest.Key"/>: the
/// prompt, the model, the vocabulary, the text around the cursor, the part and the ends of the parts around it). One
/// whose request no longer matches (the vocabulary changed, the text around the cursor came in late) is thrown away: a
/// request still out is cancelled, an answer that came back is billed (see <see cref="Drop"/>). Each one thrown away
/// counts against <see cref="Allowance"/>; once that is spent, no more are sent, so the feature costs at most about a
/// quarter more than the clean-up at release would (one request more for a short one). Esc throws everything away.
/// </para>
/// <para>
/// Thread-safety: every member may be called from any thread; the state is behind a lock.
/// </para>
/// </summary>
public sealed class EarlyPolish
{
    /// <summary>A recording shorter than this never starts early: it rarely has a part to spare, and short ones are the most.</summary>
    public const double MinimumSeconds = 60;

    /// <summary>The share of the parts sent early that may be thrown away, past the first one (see <see cref="Allowance"/>).</summary>
    public const double WasteShare = 0.25;

    /// <summary>
    /// How many requests sent early may be thrown away, for a dictation with <paramref name="parts"/> settled parts at the
    /// most: one, and a quarter of the parts.
    /// </summary>
    public static int Allowance(int parts) => 1 + (int)(Math.Max(0, parts) * WasteShare);

    /// <summary>
    /// Whether a recording <paramref name="recordedSeconds"/> long may send its parts early: once it's a minute long, and
    /// not while this month's spend is near the monthly limit or past it (<paramref name="spend"/>: the month's spend and
    /// the limit, null without one).
    /// </summary>
    public static bool Allowed(double recordedSeconds, (double Spent, double Limit)? spend) =>
        recordedSeconds >= MinimumSeconds && (spend is not { } month || SpendLimit.LevelOf(month.Spent, month.Limit) == SpendLimit.Level.None);

    private sealed class Entry(PartRequest request, Task<HedgedPolishResult> task, CancellationTokenSource cancel)
    {
        public PartRequest Request { get; } = request;
        public Task<HedgedPolishResult> Task { get; } = task;
        public CancellationTokenSource Cancel { get; } = cancel;
        /// <summary>Handed to the clean-up at release, which bills it with the rest of its answers.</summary>
        public bool Taken { get; set; }
        /// <summary>No longer the request release would send: thrown away.</summary>
        public bool Stale { get; set; }
    }

    private readonly object _lock = new();
    private readonly Dictionary<string, Entry> _entries = new();
    private readonly Func<PartRequest, CancellationToken, Task<HedgedPolishResult>> _send;
    private readonly Action<string>? _log;
    private int _largest;
    private bool _stopped;
    private bool _dropped;
    // The number of the newest settled transcript applied (see Update).
    private int? _latest;

    /// <param name="send">Sends a part's request (by default <see cref="PartRequest.Send"/>, with nowhere to stream to).</param>
    /// <param name="log">Told, in a line for the log, what was sent and thrown away (never the text).</param>
    public EarlyPolish(Func<PartRequest, CancellationToken, Task<HedgedPolishResult>>? send = null, Action<string>? log = null)
    {
        _send = send ?? ((request, token) => request.Send(null, token));
        _log = log;
    }

    /// <summary>How many requests were sent early.</summary>
    public int Started
    {
        get { lock (_lock) return _entries.Count; }
    }

    /// <summary>How many of them were thrown away so far (their request no longer what release would send).</summary>
    public int Discarded
    {
        get { lock (_lock) return _entries.Values.Count(e => e.Stale); }
    }

    /// <summary>
    /// The speaker's transcript so far is <paramref name="settled"/> (chunks that are final, laid out as the clean-up will
    /// get it): sends each settled part's request not yet sent (see <see cref="SegmentedPolish.SettledParts"/>), and throws
    /// away the requests that no longer match. <paramref name="primary"/> and <paramref name="backup"/>: the routes the
    /// clean-up at release would use, as they are now. Returns how many requests were sent.
    /// <para>
    /// Splitting a long transcript and building its new requests (each one's body, for its key) takes a while, so the caller
    /// runs this off the UI thread. <paramref name="number"/> counts the settled transcripts in the order the pipeline
    /// passed them on: one older than a transcript already applied changes nothing, so an older transcript can't overtake a
    /// newer one.
    /// </para>
    /// </summary>
    public int Update(string settled, PolishRoute primary, PolishRoute? backup, int? number = null)
    {
        lock (_makingLock)
        {
            if (!IsNewer(number) || NewRequests(settled, primary, backup) is not { } requests) return 0;
            return Update(requests);
        }
    }

    /// <summary>
    /// Whether <paramref name="number"/> is newer than every transcript applied so far, and then the newest itself (see
    /// <see cref="Update(string, PolishRoute, PolishRoute?, int?)"/>).
    /// </summary>
    private bool IsNewer(int? number)
    {
        if (number is not { } current) return true;
        lock (_lock)
        {
            if (_latest is { } latest && current <= latest) return false;
            _latest = current;
            return true;
        }
    }

    /// <summary>
    /// What the last settled transcript came to (under <see cref="_makingLock"/>): its texts (see
    /// <see cref="SegmentedPolish.SettledTexts"/>), their requests, and the key of a request for nothing but a line break on
    /// the same routes, which is another once anything the routes add to a part's text is.
    /// </summary>
    private (string Routes, List<string> Texts, List<PartRequest> Requests) _made = ("", [], []);
    private readonly object _makingLock = new();

    /// <summary>
    /// Each settled part's request, or null when they are the last transcript's. One made before is used again while its
    /// part, the parts around it and the routes are the same: a transcript is passed on for every chunk, and building and
    /// comparing all of them each time cost more the longer the recording got. Should one be out of date all the same,
    /// release asks that part again (<see cref="Take"/> goes by the key it builds itself).
    /// </summary>
    private List<PartRequest>? NewRequests(string settled, PolishRoute primary, PolishRoute? backup)
    {
        var texts = SegmentedPolish.SettledTexts(settled);
        var routes = PartRequest.Of("\n", null, primary, backup).Key;
        if (_made.Routes != routes) _made = (routes, [], []);
        else if (_made.Texts.SequenceEqual(texts)) return null;
        var before = _made;
        // Whether the text at this place is the last transcript's too: both have it, or neither does.
        bool Same(int index) => before.Texts.ElementAtOrDefault(index) == texts.ElementAtOrDefault(index);
        var requests = new List<PartRequest>();
        for (var index = 0; index < texts.Count - 1; index++)
        {
            requests.Add(index < before.Requests.Count && Same(index - 1) && Same(index) && Same(index + 1)
                ? before.Requests[index]
                : PartRequest.Of(texts[index], SegmentedPolish.Surrounding(texts, index), primary, backup));
        }
        _made = (routes, texts, requests);
        return requests;
    }

    /// <summary><see cref="Update(string, PolishRoute, PolishRoute?, int?)"/>, with the settled parts' requests worked out.</summary>
    public int Update(IReadOnlyList<PartRequest> requests, int? number = null)
    {
        if (!IsNewer(number)) return 0;
        var sent = 0;
        lock (_lock)
        {
            if (_dropped) return 0;
            _largest = Math.Max(_largest, requests.Count);
            var live = requests.Select(r => r.Key).ToHashSet();
            foreach (var entry in _entries.Values.Where(e => !e.Stale && !e.Taken && !live.Contains(e.Request.Key)))
            {
                entry.Stale = true;
                // An answer that came back stays, to be billed; a request still out is stopped.
                if (!entry.Task.IsCompleted) entry.Cancel.Cancel();
            }
            var stale = _entries.Values.Count(e => e.Stale);
            foreach (var request in requests)
            {
                if (_entries.ContainsKey(request.Key)) continue;
                if (stale >= Allowance(_largest))
                {
                    if (!_stopped) _log?.Invoke($"early clean-up stopped: {stale} request(s) thrown away");
                    _stopped = true;
                    break;
                }
                var cancel = new CancellationTokenSource();
                Task<HedgedPolishResult> task;
                try
                {
                    task = _send(request, cancel.Token);
                }
                catch (Exception error)
                {
                    task = Task.FromException<HedgedPolishResult>(error);
                }
                // Its failure (often its cancellation) is expected; observe it so it isn't reported.
                _ = task.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                _entries[request.Key] = new Entry(request, task, cancel);
                sent++;
            }
        }
        if (sent > 0) _log?.Invoke($"early clean-up: {sent} part(s) sent while recording");
        return sent;
    }

    /// <summary>
    /// Whether a request sent early is exactly <paramref name="key"/> and not handed over yet: its answer is there, or on
    /// its way, so the part isn't also asked on its own at release (see <see cref="SegmentedPolish.RunParts"/>).
    /// </summary>
    public bool Holds(string key)
    {
        lock (_lock)
        {
            return _entries.TryGetValue(key, out var entry) && !entry.Taken && !entry.Task.IsCanceled;
        }
    }

    /// <summary>
    /// The request sent early that is exactly <paramref name="key"/> (see <see cref="PartRequest.Key"/>), handed over to
    /// the clean-up at release, which then bills its answer; null when there is none.
    /// </summary>
    public Task<HedgedPolishResult>? Take(string key)
    {
        lock (_lock)
        {
            if (!_entries.TryGetValue(key, out var entry) || entry.Taken) return null;
            if (entry.Task.IsCanceled) return null;
            entry.Taken = true;
            return entry.Task;
        }
    }

    /// <summary>
    /// Ends it (the dictation is over, or Esc): every request still out is cancelled, none is sent from now on, and the
    /// answers that came back and weren't handed over are returned, to be billed as thrown away. Once is enough: a second
    /// call returns nothing.
    /// </summary>
    public SegmentedPolishResult? Drop()
    {
        List<SegmentedPolishResult.Part> billed;
        int cancelled;
        lock (_lock)
        {
            if (_dropped) return null;
            _dropped = true;
            billed = [];
            cancelled = 0;
            foreach (var entry in _entries.Values)
            {
                if (entry.Task.IsCompletedSuccessfully)
                {
                    if (!entry.Taken) billed.Add(new SegmentedPolishResult.Part(entry.Request.Text, entry.Task.Result, null, null));
                }
                else if (!entry.Task.IsCompleted)
                {
                    entry.Cancel.Cancel();
                    cancelled++;
                }
            }
        }
        if (billed.Count > 0 || cancelled > 0)
        {
            _log?.Invoke($"early clean-up: {billed.Count} answer(s) thrown away, {cancelled} request(s) cancelled");
        }
        return billed.Count == 0 ? null : new SegmentedPolishResult("", billed, 0, 0);
    }
}
