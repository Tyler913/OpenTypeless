using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Threading.Channels;

namespace TypelessCore;

/// <summary>One way to run the clean-up: a provider plus a model.</summary>
public sealed record PolishRoute(ApiClient Client, PolishOptions Options);

public sealed record HedgedPolishResult(
    PolishResult Result,
    /// <summary>The model whose answer was used.</summary>
    string Model,
    bool UsedBackup,
    /// <summary>From the start of the call until the winning stream's first token.</summary>
    double FirstTokenSeconds,
    double TotalSeconds,
    /// <summary>The provider that answered, to price the answer.</summary>
    ProviderId Provider = ProviderId.OpenRouter,
    /// <summary>The other route's request, when it was sent and then cancelled because this one answered first.</summary>
    IReadOnlyList<CancelledPolish>? Cancelled = null);

/// <summary>
/// A request the hedge sent and then cancelled because the other route answered first. Providers bill the prompt they
/// had already read and any text they had sent, so its usage is estimated (marked so) and counted with the answer's.
/// </summary>
public sealed record CancelledPolish(string Model, ProviderId Provider, RequestUsage Usage);

/// <summary>
/// Hedged clean-up: the primary route starts alone; if it hasn't produced its first token after
/// <c>hedgeDelay</c>, or fails before then, the backup starts too. Whichever streams first is kept and
/// the other is cancelled. A slow provider then costs at most <c>hedgeDelay</c> plus the backup's own
/// first-token time, while the extra spend is limited to the slow tail. With no <c>hedgeDelay</c> there's no race: the
/// backup starts only once the primary has failed (an error, or its first-token deadline), for a model the speaker chose
/// (WO-165); that counts after its first token too (WO-177): the broken stream's text goes, and the backup's shows from its
/// start.
/// </summary>
public static class HedgedPolish
{
    /// <summary>
    /// Fixed on purpose rather than learned at runtime, since flash-model first-token latency is
    /// stable. Measured from the client (Sep 2026): gemini-3.1-flash-lite, the fastest clean-up model,
    /// has its first token at 0.41 s at the median and 0.49 s at p90, so a first token still missing at
    /// 0.55 s is already in the slow tail and the backup is worth asking.
    /// </summary>
    public const double DefaultHedgeDelay = 0.55;

    public static async Task<HedgedPolishResult> Run(string transcript, PolishRoute primary, PolishRoute? backup,
                                                     double? hedgeDelay = DefaultHedgeDelay, CancellationToken cancellationToken = default,
                                                     Action<string>? onPartial = null, double? totalTimeout = null,
                                                     double firstTokenTimeout = ApiClient.PolishFirstTokenTimeout,
                                                     RequestMeter? meter = null)
    {
        // hedgeDelay: null starts the backup only when the primary fails (WO-165). meter: told what each request is billed
        // at, also when this call is cancelled (WO-167).
        // totalTimeout: each route's whole request's cap, passed on to ApiClient.Polish (null: its own, by the transcript's
        // length); a mode's request has its own (WO-149, CustomModes.TotalTimeout). firstTokenTimeout: each route's
        // first-token deadline, passed on the same way; a mode's request has its own (WO-158, CustomModes.FirstTokenTimeout).
        PolishRoute[] routes = backup is null ? [primary] : [primary, backup];
        var clock = Stopwatch.StartNew();
        var events = Channel.CreateUnbounded<Event>();
        var firstToken = new int[routes.Length];
        // Each route's text so far, to estimate what a cancelled one used.
        var streamed = new string?[routes.Length];
        // The route that streamed first, plus one (0 until one has).
        var leader = 0;
        var cancels = new CancellationTokenSource?[routes.Length];
        using var scope = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(scope.Token);

        void Launch(int index)
        {
            if (index >= routes.Length || cancels[index] != null) return;
            var route = routes[index];
            var cancel = CancellationTokenSource.CreateLinkedTokenSource(scope.Token);
            cancels[index] = cancel;
            _ = Task.Run(async () =>
            {
                try
                {
                    var result = await route.Client.Polish(transcript, route.Options, onPartial: text =>
                    {
                        Volatile.Write(ref streamed[index], text);
                        if (Interlocked.Exchange(ref firstToken[index], 1) == 0) events.Writer.TryWrite(new Event.FirstToken(index));
                        // Only the stream that answered first is passed on.
                        Interlocked.CompareExchange(ref leader, index + 1, 0);
                        if (Volatile.Read(ref leader) == index + 1) onPartial?.Invoke(text);
                    }, totalTimeout: totalTimeout, cancellationToken: cancel.Token, firstTokenTimeout: firstTokenTimeout).ConfigureAwait(false);
                    events.Writer.TryWrite(new Event.Finished(index, result, null));
                }
                catch (Exception error)
                {
                    events.Writer.TryWrite(new Event.Finished(index, null, error));
                }
            }, CancellationToken.None);
        }

        if (hedgeDelay is { } delay)
        {
            _ = Task.Delay(TimeSpan.FromSeconds(delay), timer.Token).ContinueWith(t =>
            {
                if (!t.IsCanceled) events.Writer.TryWrite(new Event.HedgeTimer());
            }, TaskScheduler.Default);
        }

        var failures = new Dictionary<int, Exception>();
        // Requests that broke off after their first token with no race on, so that another was asked (WO-177).
        var broken = new HashSet<int>();
        // Answers that came in after the other route had already won.
        var late = new Dictionary<int, PolishResult>();

        // What request `other`, sent and then cancelled, is billed at.
        CancelledPolish Cancelled(int other) =>
            new(routes[other].Options.Model, routes[other].Client.Endpoint.Id,
                late.GetValueOrDefault(other)?.Usage
                ?? ApiClient.EstimatedPolishUsage(transcript, routes[other].Options, Volatile.Read(ref streamed[other]) ?? ""));

        // Whether the failed request `other` was cut off here, at its first-token deadline, with no race on: its prompt was
        // read, so it's billed as a cancelled one is (WO-165). In a race a failure is never billed.
        bool MissedItsDeadline(int other) =>
            hedgeDelay is null && failures.TryGetValue(other, out var failure) && ApiException.From(failure).IsTimeout;

        // Whether request `other`, which was sent and isn't the one that answered, is billed: it was cancelled here, or it
        // broke off with no race on after it had read its prompt and written part of an answer (WO-177).
        bool IsBilled(int other) => !failures.ContainsKey(other) || broken.Contains(other) || MissedItsDeadline(other);

        try
        {
            Launch(0);
            int? winner = null;
            double? firstTokenAt = null;
            await foreach (var e in events.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                switch (e)
                {
                    case Event.HedgeTimer:
                        if (winner == null) Launch(1);
                        break;
                    case Event.FirstToken(var index):
                        if (winner != null) break;
                        winner = index;
                        firstTokenAt = clock.Elapsed.TotalSeconds;
                        timer.Cancel();
                        for (var other = 0; other < cancels.Length; other++)
                        {
                            if (other != index) cancels[other]?.Cancel();
                        }
                        break;
                    case Event.Finished(var index, { } result, _):
                        if (winner != null && winner != index)
                        {
                            late[index] = result;
                            break;
                        }
                        var now = clock.Elapsed.TotalSeconds;
                        // Every other request that was sent and didn't fail was cancelled when this one won.
                        var cancelled = Enumerable.Range(0, routes.Length)
                            .Where(other => other != index && cancels[other] != null && IsBilled(other))
                            .Select(Cancelled).ToList();
                        var answer = new HedgedPolishResult(result, routes[index].Options.Model, UsedBackup: index != 0,
                                                            FirstTokenSeconds: firstTokenAt ?? now, TotalSeconds: now,
                                                            Provider: routes[index].Client.Endpoint.Id, Cancelled: cancelled);
                        meter?.Add(answer);
                        return answer;
                    case Event.Finished(var index, null, { } error):
                        if (winner == index)
                        {
                            // The chosen stream broke mid-way: its partial text is useless. In a race this round is given
                            // up; with none, the backup hasn't been asked yet, and is now (WO-177). A cancelled run starts
                            // nothing.
                            if (hedgeDelay is not null || cancels.All(c => c != null) || ApiException.From(error).IsCancelled)
                                ExceptionDispatchInfo.Throw(error);
                            winner = null;
                            firstTokenAt = null;
                            broken.Add(index);
                            // Its lead is let go of, so the next one to stream takes it.
                            Interlocked.CompareExchange(ref leader, 0, index + 1);
                            onPartial?.Invoke("");
                        }
                        if (winner != null) break;
                        failures[index] = error;
                        if (ApiException.From(error).IsCancelled) ExceptionDispatchInfo.Throw(error);
                        // Failing fast is the other reason to bring in the backup early.
                        Launch(1);
                        if (failures.Count == cancels.Count(c => c != null)) ExceptionDispatchInfo.Throw(failures.GetValueOrDefault(0) ?? error);
                        break;
                }
            }
            throw ApiException.Cancelled();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The whole call was cancelled: every request still out was sent, and is billed, as is one that broke off before.
            meter?.Add(Enumerable.Range(0, routes.Length)
                .Where(other => cancels[other] != null && IsBilled(other)).Select(Cancelled).ToList());
            throw;
        }
        finally
        {
            // Stops the timer and whichever request is still running.
            scope.Cancel();
        }
    }

    private abstract record Event
    {
        public sealed record HedgeTimer : Event;
        public sealed record FirstToken(int Index) : Event;
        public sealed record Finished(int Index, PolishResult? Result, Exception? Error) : Event;
    }
}

/// <summary>
/// What the requests of one run of a clean-up or a mode are billed at, noted as each one ends (WO-167): an answer as it was
/// reported, with the requests its hedge cancelled, and one cancelled with the whole run at the estimate a cancelled race
/// already uses. A run that finishes is billed by its result (<see cref="SegmentedPolishResult.Billed"/>); one that's
/// stopped has none, and is billed by this. Safe to use from any thread. As macOS'.
/// </summary>
public sealed class RequestMeter
{
    private readonly object _lock = new();
    private readonly List<BilledRequest> _requests = [];

    /// <summary>Every request noted so far.</summary>
    public IReadOnlyList<BilledRequest> Billed
    {
        get { lock (_lock) return _requests.ToList(); }
    }

    internal void Add(HedgedPolishResult answer)
    {
        lock (_lock) _requests.Add(new BilledRequest(answer.Model, answer.Provider, answer.Result.Usage));
        Add(answer.Cancelled ?? []);
    }

    internal void Add(IReadOnlyList<CancelledPolish> cancelled)
    {
        lock (_lock) _requests.AddRange(cancelled.Select(c => new BilledRequest(c.Model, c.Provider, c.Usage)));
    }
}
