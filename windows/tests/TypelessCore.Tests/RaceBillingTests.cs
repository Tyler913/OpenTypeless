using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>
/// WO-95: a long dictation's part race is billed and capped (see <see cref="RaceBilling"/>). Every request on its own a part
/// sends alongside its request with the parts around it is billed, used or not, and only a few are out at once.
/// </summary>
public class RaceBillingTests
{
    /// <summary>testdata/race-billing-cases.json, shared with the macOS tests so both apps agree.</summary>
    private static JsonObject Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "race-billing-cases.json")))!.AsObject();

    private static RaceBilling.Second Second(string name) => name switch
    {
        "not-sent" => RaceBilling.Second.NotSent,
        "in-flight" => RaceBilling.Second.InFlight,
        "answered" => RaceBilling.Second.Answered,
        "failed" => RaceBilling.Second.Failed,
        _ => throw new ArgumentException(name),
    };

    private static HedgedPolishResult Answer(string text, int input = 10) =>
        new(new PolishResult(text, false, new RequestUsage(input, 5)), "m", UsedBackup: false, FirstTokenSeconds: 0.1, TotalSeconds: 0.2);

    /// <summary>A transcript the split makes <paramref name="count"/> parts of, or more.</summary>
    private static string Transcript(int count)
    {
        var sentences = new List<string>();
        var i = 0;
        while (SegmentedPolish.Parts(string.Concat(sentences)).Count < count)
        {
            sentences.Add($"我们把第{++i}个登录模块重写了一遍，然后测试也补上了。");
        }
        return string.Concat(sentences);
    }

    /// <summary>What a cancelled request on its own is billed at, in these tests: one token per character.</summary>
    private static CancelledPolish Estimate(string part) => new("m", ProviderId.OpenRouter, new RequestUsage(part.Length, 0, Estimated: true));

    [Fact]
    public void SharedBilledCases()
    {
        foreach (var item in Cases()["billed"]!.AsArray())
        {
            var billed = RaceBilling.BilledAs(Second((string)item!["second"]!), (bool)item["usedAlone"]!);
            Assert.True(billed.ToString().Equals((string)item["expect"]!, StringComparison.OrdinalIgnoreCase), $"{item["id"]}: {billed}");
        }
    }

    [Fact]
    public void SharedSlotCases()
    {
        foreach (var item in Cases()["slots"]!.AsArray())
        {
            var slots = new RaceSlots((int)item!["limit"]!);
            var events = item["events"]!.AsArray().Select(e => (string)e!).ToList();
            var expect = item["expect"]!.AsArray();
            for (var i = 0; i < events.Count; i++)
            {
                if (events[i] == "take") Assert.True(slots.Take() == (bool)expect[i]!, $"{item["id"]}: event {i}");
                else slots.Release();
            }
            Assert.True(slots.Peak <= (int)item["limit"]!, $"{item["id"]}");
        }
    }

    [Fact]
    public void SharedEstimateCases()
    {
        foreach (var item in Cases()["estimates"]!.AsArray())
        {
            var messages = item!["messages"]!.AsArray().Select(m => (string)m!).ToList();
            Assert.True(RaceBilling.EstimatedInputTokens(messages) == (int)item["inputTokens"]!, $"{item["id"]}");
        }
    }

    [Fact]
    public void SharedTallyCases()
    {
        foreach (var item in Cases()["tally"]!.AsArray())
        {
            var parts = item!["parts"]!.AsArray().Select(flags => new SegmentedPolishResult.Part(
                "part", Answer("part"), null, null,
                Raced: (bool)flags![0]! ? Answer("alone") : null,
                RacedCancelled: (bool)flags[1]! ? Estimate("part") : null)).ToList();
            var (extra, estimated) = RaceBilling.Tally(parts);
            Assert.True(extra == (int)item["extra"]! && estimated == (int)item["estimated"]!, $"{item["id"]}: {extra}, {estimated}");
        }
    }

    /// <summary>Counts the requests on their own a part races (sent with nowhere to stream to) that are out at once.</summary>
    private sealed class Concurrency
    {
        private int _now;
        private int _peak;
        public int Sent;
        public void Enter()
        {
            Interlocked.Increment(ref Sent);
            var now = Interlocked.Increment(ref _now);
            int peak;
            while (now > (peak = Volatile.Read(ref _peak)) && Interlocked.CompareExchange(ref _peak, now, peak) != peak) { }
        }
        public void Leave() => Interlocked.Decrement(ref _now);
        public int Peak => Volatile.Read(ref _peak);
    }

    /// <summary>
    /// When requests went out and came back, in requests rather than seconds (see <see cref="TenPartsRaceAtMostFourAtOnce"/>):
    /// how many parts were asked again after their first answer, and how many requests went out after one of those came back.
    /// </summary>
    private sealed class Rounds
    {
        private readonly object _lock = new();
        private int _againsBack;
        private int _againsSent;
        private int _late;
        public void Start(bool again)
        {
            lock (_lock)
            {
                if (_againsBack > 0) _late++;
                if (again) _againsSent++;
            }
        }
        public void End(bool again)
        {
            lock (_lock) if (again) _againsBack++;
        }
        public int Agains { get { lock (_lock) return _againsSent; } }
        public int StartedAfterAnAgain { get { lock (_lock) return _late; } }
    }

    /// <summary>
    /// Ten parts against a provider that takes 1 s for every request: at most four requests on their own are out at once,
    /// and the dictation still lands in about one request's time, also when every first answer leans on the parts around
    /// it and the parts without a slot are asked again after it (two requests' time). The ledger is the answers billed plus
    /// the estimates. Counted in requests as on macOS (where a stalled Intel runner made a wall-clock budget measure the
    /// runner), and here also timed when no first answer leans.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Category", "Timing")] // a wall-clock limit: run without coverage (WO-129)
    public async Task TenPartsRaceAtMostFourAtOnce(bool leaning)
    {
        var run = Cases()["runs"]!.AsArray()[0]!;
        var count = (int)run["parts"]!;
        var latency = TimeSpan.FromSeconds((double)run["latency"]!);
        var transcript = Transcript(count);
        Assert.True(SegmentedPolish.Parts(transcript).Count >= count);
        var raced = new Concurrency();
        var rounds = new Rounds();
        var clock = Stopwatch.StartNew();
        var result = await SegmentedPolish.RunParts(transcript, async (part, surrounding, partial, token) =>
        {
            // Sent with nowhere to stream to: the request on its own a part races. On its own with somewhere to stream to:
            // the part asked again after its first answer.
            var racing = surrounding is null && partial is null;
            var again = surrounding is null && partial is not null;
            if (racing) raced.Enter();
            rounds.Start(again);
            try
            {
                await Task.Delay(latency, token);
                rounds.End(again);
            }
            finally
            {
                if (racing) raced.Leave();
            }
            // Leaning on the part after it: the first answer copies its start.
            return Answer(leaning && surrounding?.After is { } after ? part + "另外，" + after[..Math.Min(12, after.Length)] + "部署脚本也改好了" : part,
                          input: part.Length);
        }, sendsSurrounding: true, estimateAlone: Estimate);
        var seconds = clock.Elapsed.TotalSeconds;
        Assert.True(raced.Peak <= (int)run["limit"]!, $"{raced.Peak} at once");
        Assert.True(raced.Sent <= (int)run["limit"]!, $"{raced.Sent} sent");
        // One request's time: no part is asked again. Leaning: the parts without a slot are, once, and nothing goes out after.
        if (leaning) Assert.True(rounds.StartedAfterAnAgain == 0, $"{rounds.StartedAfterAnAgain} sent after a part asked again came back");
        else Assert.True(rounds.Agains == 0, $"{rounds.Agains} asked again");
        // Timed only in one request's time: two requests' time (about 2.0 s) took up to 2.7 s here beside the other tests.
        if (!leaning) Assert.True(seconds < (double)run["under"]!, $"{seconds:0.00} s");
        Assert.Empty(result.Fallbacks);
        if (!leaning)
        {
            // Every request on its own that went out is billed: its answer, or an estimate once cancelled.
            Assert.Equal(raced.Sent, result.Parts.Count(p => p.Raced != null || p.RacedCancelled != null));
            Assert.Equal(result.Parts.Count + raced.Sent, result.Billed.Count);
        }
        // The ledger: every answer as reported, plus every estimate.
        var answers = result.Answers.Sum(a => a.Result.Usage!.InputTokens ?? 0);
        var estimates = result.Parts.Sum(p => p.RacedCancelled?.Usage.InputTokens ?? 0);
        Assert.Equal(answers + estimates, result.Billed.Sum(b => b.Usage?.InputTokens ?? 0));
        Assert.Equal(result.Answers.Count + result.Parts.Count(p => p.RacedCancelled != null), result.Billed.Count);
    }

    /// <summary>A request on its own that came back while the first answer was still on its way is billed, once.</summary>
    [Fact]
    public async Task UnusedSecondAnswerIsBilledOnce()
    {
        var transcript = Transcript(3);
        // The first answer comes back only once the part's request on its own has (and a moment after it), not after a set
        // time: on a busy runner the one on its own could go out late, and then never at all. As macOS.
        var back = new ConcurrentDictionary<string, bool>();
        var result = await SegmentedPolish.RunParts(transcript, async (part, surrounding, _, token) =>
        {
            if (surrounding is null)
            {
                back[part] = true;
                return Answer("alone: " + part);
            }
            var deadline = Stopwatch.StartNew();
            while (!back.ContainsKey(part) && deadline.Elapsed < TimeSpan.FromSeconds(10)) await Task.Delay(10, token);
            Assert.True(back.ContainsKey(part), "the request on its own never came back");
            await Task.Delay(TimeSpan.FromSeconds(0.1), token);
            return Answer(part);
        }, sendsSurrounding: true, estimateAlone: Estimate);
        Assert.Empty(result.Fallbacks);
        Assert.All(result.Parts, p =>
        {
            Assert.NotNull(p.Raced);
            Assert.Null(p.RacedCancelled);
            Assert.False(p.Text.StartsWith("alone: ", StringComparison.Ordinal));
        });
        Assert.Equal(2 * result.Parts.Count, result.Answers.Count);
        Assert.Equal(result.Parts.Count, result.Answers.Count(a => a.Result.Text.StartsWith("alone: ", StringComparison.Ordinal)));
        Assert.Equal(2 * result.Parts.Count, result.Billed.Count);
        Assert.Equal((2, 0), RaceBilling.Tally(result.Parts.Take(2)));
    }

    /// <summary>A first answer used before the request on its own went out: nothing more is sent, or billed.</summary>
    [Fact]
    public async Task FastFirstAnswerSendsNothingMore()
    {
        var sent = new ConcurrentQueue<string>();
        var result = await SegmentedPolish.RunParts(Transcript(3), (part, surrounding, _, _) =>
        {
            if (surrounding is null) sent.Enqueue(part);
            return Task.FromResult(Answer(part));
        }, sendsSurrounding: true, estimateAlone: Estimate);
        await Task.Delay(300);
        Assert.Empty(sent);
        Assert.Equal(result.Parts.Count, result.Billed.Count);
        Assert.Equal((0, 0), RaceBilling.Tally(result.Parts));
    }
}
