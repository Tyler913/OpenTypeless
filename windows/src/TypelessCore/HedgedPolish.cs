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
/// first-token time, while the extra spend is limited to the slow tail.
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
                                                     double hedgeDelay = DefaultHedgeDelay, CancellationToken cancellationToken = default,
                                                     Action<string>? onPartial = null, double? totalTimeout = null,
                                                     double firstTokenTimeout = ApiClient.PolishFirstTokenTimeout)
    {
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

        _ = Task.Delay(TimeSpan.FromSeconds(hedgeDelay), timer.Token).ContinueWith(t =>
        {
            if (!t.IsCanceled) events.Writer.TryWrite(new Event.HedgeTimer());
        }, TaskScheduler.Default);

        try
        {
            Launch(0);
            int? winner = null;
            double? firstTokenAt = null;
            var failures = new Dictionary<int, Exception>();
            // Answers that came in after the other route had already won.
            var late = new Dictionary<int, PolishResult>();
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
                        var cancelled = new List<CancelledPolish>();
                        for (var other = 0; other < routes.Length; other++)
                        {
                            if (other == index || cancels[other] == null || failures.ContainsKey(other)) continue;
                            var usage = late.GetValueOrDefault(other)?.Usage
                                ?? ApiClient.EstimatedPolishUsage(transcript, routes[other].Options, Volatile.Read(ref streamed[other]) ?? "");
                            cancelled.Add(new CancelledPolish(routes[other].Options.Model, routes[other].Client.Endpoint.Id, usage));
                        }
                        return new HedgedPolishResult(result, routes[index].Options.Model, UsedBackup: index != 0,
                                                      FirstTokenSeconds: firstTokenAt ?? now, TotalSeconds: now,
                                                      Provider: routes[index].Client.Endpoint.Id, Cancelled: cancelled);
                    case Event.Finished(var index, null, { } error):
                        // The chosen stream broke mid-way: its partial text is useless, so give up this round.
                        if (winner == index) ExceptionDispatchInfo.Throw(error);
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
