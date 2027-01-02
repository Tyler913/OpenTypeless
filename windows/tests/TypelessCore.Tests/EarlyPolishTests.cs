using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using Xunit.Abstractions;

namespace TypelessCore.Tests;

/// <summary>
/// WO-74: a long dictation's settled parts are cleaned up while the speaker is still talking (see <see cref="EarlyPolish"/>).
/// The clean-up provider is faked over HTTP, as in the pipeline tests: it answers each request after a delay, a few at a
/// time if asked to, with the transcript minus its "主要是" (so the answer is a clean-up, and a stale one would show).
/// </summary>
public class EarlyPolishTests(ITestOutputHelper output)
{
    /// <summary>testdata/early-polish-cases.json, shared with the macOS tests so both apps agree.</summary>
    private static JsonObject Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "early-polish-cases.json")))!.AsObject();

    /// <summary>The sentences a shared 'settled' case is made of.</summary>
    private static List<string> Sentences(JsonNode item) =>
        Enumerable.Range(1, (int)item["count"]!).Select(i => ((string)item["template"]!).Replace("{i}", i.ToString())).ToList();

    private static string Joined(IEnumerable<string> sentences, string joiner) => string.Join(joiner, sentences);

    /// <summary>A request the fake provider took: its part (the transcript inside it) and the route that carried it (its host).</summary>
    private sealed record Request(string Transcript, string Host);

    /// <summary>
    /// A fake clean-up provider: each request answered after <c>latency</c>, at most <c>capacity</c> at once. Each request
    /// is recorded with its route, so a test can count parts rather than requests: a hedge to the backup route and a retry
    /// carry a part that was already sent (WO-116).
    /// </summary>
    private sealed class FakeProvider : HttpMessageHandler
    {
        public Func<string, double> Latency { get; set; } = _ => 0;
        private readonly SemaphoreSlim? _capacity;
        /// <summary>The transcript of every request that was answered, and of every one cancelled before its answer.</summary>
        public ConcurrentQueue<string> Answered { get; } = new();
        public ConcurrentQueue<string> Cancelled { get; } = new();
        public ConcurrentQueue<Request> Received { get; } = new();
        /// <summary>Requests taken that are neither answered nor cancelled yet.</summary>
        public int InFlight => Received.Count - Answered.Count - Cancelled.Count;

        public FakeProvider(int? capacity = null) => _capacity = capacity is { } n ? new SemaphoreSlim(n) : null;

        public static string Clean(string transcript) => transcript.Replace("主要是", "");

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!;
            var user = (string)body["messages"]![1]!["content"]!;
            var start = user.IndexOf("<transcript>\n", StringComparison.Ordinal) + "<transcript>\n".Length;
            var transcript = user[start..user.IndexOf("\n</transcript>", StringComparison.Ordinal)];
            Received.Enqueue(new Request(transcript, request.RequestUri?.Host ?? ""));
            try
            {
                if (_capacity != null) await _capacity.WaitAsync(cancellationToken);
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(Latency(transcript)), cancellationToken);
                }
                finally
                {
                    _capacity?.Release();
                }
            }
            catch (OperationCanceledException)
            {
                Cancelled.Enqueue(transcript);
                throw;
            }
            Answered.Enqueue(transcript);
            var chunk = new JsonObject
            {
                ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject { ["content"] = Clean(transcript) }, ["finish_reason"] = "stop" }),
                ["usage"] = new JsonObject { ["prompt_tokens"] = 100, ["completion_tokens"] = 50 },
            };
            var sse = $"data: {chunk.ToJsonString()}\n\ndata: [DONE]\n\n";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(sse)), RequestMessage = request };
        }
    }

    private const string PrimaryUrl = "https://openrouter.ai/api/v1";

    private static PolishRoute Route(FakeProvider provider, string model = "m", IReadOnlyList<string>? vocabulary = null, string? context = null,
                                     PolishStrength strength = PolishStrength.Standard, string url = PrimaryUrl) =>
        new(new ApiClient(new ProviderEndpoint(ProviderId.OpenRouter, new Uri(url), "k"),
                          new HttpClient(provider) { Timeout = Timeout.InfiniteTimeSpan }),
            new PolishOptions(model, vocabulary, Context: context, Strength: strength));

    [Fact]
    public void SharedAllowedAndAllowanceCases()
    {
        foreach (var item in Cases()["allowed"]!.AsArray())
        {
            (double, double)? spend = item!["limit"] is { } limit ? ((double)item["spent"]!, (double)limit) : null;
            Assert.True((bool)item["expect"]! == EarlyPolish.Allowed((double)item["seconds"]!, spend), (string?)item["id"]);
        }
        foreach (var item in Cases()["allowance"]!.AsArray()) Assert.Equal((int)item!["expect"]!, EarlyPolish.Allowance((int)item["parts"]!));
    }

    /// <summary>
    /// What is settled is what the split at release makes of the whole transcript: the same parts, at the same places,
    /// with the same parts around them; and Chinese sentence ends (。！？…, a closing quote) and a run-on are no exception.
    /// </summary>
    [Fact]
    public void SharedSettledCases()
    {
        var counts = new List<string>();
        foreach (var item in Cases()["settled"]!.AsArray())
        {
            var id = (string)item!["id"]!;
            var sentences = Sentences(item);
            var joiner = (string)item["joiner"]!;
            var said = (int)item["settled"]!;
            var settled = Joined(sentences.Take(said), joiner);
            var cut = (int)item["cut"]!;
            if (cut > 0) settled += joiner + sentences[said][..cut];
            var parts = SegmentedPolish.SettledParts(settled);
            if ((int)item["parts"]! != parts.Count) counts.Add($"{id}: {parts.Count} settled parts");
            // Whatever is said next, and however long the speaker goes on.
            foreach (var count in new[] { said + 1, (said + sentences.Count) / 2, sentences.Count })
            {
                var whole = Joined(sentences.Take(count), joiner);
                var release = SegmentedPolish.Parts(whole);
                for (var index = 0; index < parts.Count; index++)
                {
                    Assert.True(release[index] == parts[index].Text, $"{id}: part {index} of {count} sentences");
                    Assert.True(SegmentedPolish.Surrounding(release, index) == parts[index].Surrounding, $"{id}: around part {index} of {count} sentences");
                }
            }
        }
        Assert.True(counts.Count == 0, string.Join("; ", counts));
    }

    /// <summary>The split still keeps parts in the size a request is made for, and the text whole.</summary>
    [Fact]
    public void FilledPartsStayInSize()
    {
        foreach (var item in Cases()["settled"]!.AsArray())
        {
            var sentences = Sentences(item!);
            var joiner = (string)item!["joiner"]!;
            for (var count = 1; count <= sentences.Count; count += 7)
            {
                var whole = Joined(sentences.Take(count), joiner);
                var parts = SegmentedPolish.Parts(whole);
                if (!SegmentedPolish.NeedsParts(whole)) continue;
                Assert.All(parts, p => Assert.InRange(WordCount.Count(p), 100, SegmentedPolish.SingleRequestLimit));
                Assert.Equal(whole.Replace(" ", ""), string.Concat(parts).Replace(" ", ""));
            }
        }
    }

    /// <summary>
    /// An answer sent early is used only when its request is byte for byte the one release sends; the text is the same
    /// either way (the golden test: as if nothing had been sent early).
    /// </summary>
    [Fact]
    public async Task SharedReuseCases()
    {
        var item = Cases()["settled"]!.AsArray().First(c => (string)c!["id"]! == "zh: full stops, cut mid-sentence")!;
        var sentences = Sentences(item);
        var settled = Joined(sentences.Take(90), "");
        var whole = Joined(sentences, "");
        foreach (var reuse in Cases()["reuse"]!.AsArray())
        {
            var id = (string)reuse!["id"]!;
            var change = (string)reuse["change"]!;
            var provider = new FakeProvider { Latency = _ => ReuseLatency };
            var early = new EarlyPolish();
            Assert.True(early.Update(settled, Route(provider), null) > 2, id);
            // Parts, not requests: a part counts once whichever route or attempt carried it (WO-116).
            await WaitFor(() => provider.Answered.ToHashSet().Count >= early.Started, $"{id}: the early answers");
            await WaitUntilQuiet(provider);
            var primaryHost = new Uri(PrimaryUrl).Host;
            var sentEarly = provider.Received.Where(r => r.Host == primaryHost).Select(r => r.Transcript).ToHashSet();
            Assert.True(sentEarly.Count == early.Started, $"{id}: {sentEarly.Count} parts sent early, {early.Started} started");
            const int index = 1;
            var parts = SegmentedPolish.Parts(whole);
            var transcript = change switch
            {
                "part" => Replaced(whole, parts[index], first: true),
                "neighbour" => Replaced(whole, parts[index + 1], first: true),
                "far" => Replaced(whole, parts[index + 1], first: false),
                _ => whole,
            };
            var primary = change switch
            {
                "vocabulary" => Route(provider, vocabulary: ["缓存"]),
                "context" => Route(provider, context: "Re: 缓存"),
                "model" => Route(provider, model: "m2"),
                "strength" => Route(provider, strength: PolishStrength.Polished),
                _ => Route(provider),
            };
            var backup = change == "backup" ? Route(provider, model: "b", url: "https://api.groq.com/openai/v1") : null;
            var before = provider.Received.Count;
            var result = await SegmentedPolish.Run(transcript, primary, backup, early: early);
            var sentAtRelease = provider.Received.Skip(before).Select(r => r.Transcript).ToList();
            var target = SegmentedPolish.Parts(transcript)[index];
            Assert.True((bool)reuse["reused"]! == !sentAtRelease.Contains(target), $"{id}: part {index} sent again at release");
            var discarded = early.Drop();
            // The golden test: the same text as a clean-up that started at release.
            var fresh = await SegmentedPolish.Run(transcript, primary, backup);
            Assert.True(fresh.Text == result.Text, $"{id}: text differs");
            // A thrown away answer is billed: every early one is either used or handed back.
            Assert.True(sentEarly.Count == result.EarlyParts + (discarded?.Answers.Count ?? 0),
                        $"{id}: {sentEarly.Count} parts sent early, {result.EarlyParts} used, {discarded?.Answers.Count ?? 0} thrown away");
            if (change == "none") Assert.Equal(sentEarly.Count, result.EarlyParts);
            // The hedges and retries of this case are in before the next one.
            await WaitUntilQuiet(provider);
        }
    }

    /// <summary>
    /// The latency <see cref="SharedReuseCases"/> runs at: 0 by default; <c>OPENTYPELESS_EARLY_POLISH_LATENCY=0.7</c> makes
    /// every request slower than the hedge delay (WO-116's acceptance runs).
    /// </summary>
    private static readonly double ReuseLatency =
        double.TryParse(Environment.GetEnvironmentVariable("OPENTYPELESS_EARLY_POLISH_LATENCY"), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var seconds) ? seconds : 0;

    /// <summary>
    /// Waits until the fake provider is quiet: nothing in flight (every request it took is answered or cancelled) and nothing
    /// new, for two polls running. A hedge or a retry still on its way is then in, or never comes.
    /// </summary>
    private static async Task WaitUntilQuiet(FakeProvider provider)
    {
        var calm = 0;
        var last = -1;
        await WaitFor(() =>
        {
            var received = provider.Received.Count;
            calm = provider.InFlight == 0 && received == last ? calm + 1 : 0;
            last = received;
            return calm >= 2;
        }, "the provider to be quiet");
    }

    private static string Replaced(string whole, string part, bool first)
    {
        var at = whole.IndexOf(part, StringComparison.Ordinal);
        var offset = first ? part.IndexOf("缓存", StringComparison.Ordinal) : part.LastIndexOf("缓存", StringComparison.Ordinal);
        return whole[..(at + offset)] + "换存" + whole[(at + offset + 2)..];
    }

    /// <summary>Waits for <paramref name="condition"/>, and fails the test on a timeout.</summary>
    private static async Task WaitFor(Func<bool> condition, string what = "the condition")
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            if (clock.Elapsed >= TimeSpan.FromSeconds(10)) Assert.Fail($"timed out waiting for {what}");
            await Task.Delay(10);
        }
    }

    /// <summary>
    /// A request that stops matching is thrown away (its answer billed), and only so many are before no more are sent: when
    /// the last part keeps changing, at most <see cref="EarlyPolish.Allowance"/> requests go to waste.
    /// </summary>
    [Fact]
    public void ThrowingAwayIsCapped()
    {
        var route = Route(new FakeProvider());
        static Task<HedgedPolishResult> Answer(PartRequest request, CancellationToken _) =>
            Task.FromResult(new HedgedPolishResult(new PolishResult(request.Text, false, new RequestUsage(10, 5)), "m", false, 0.1, 0.2));
        static List<PartRequest> Requests(PolishRoute route, int count, string last) =>
            Enumerable.Range(0, count).Select(i => new PartRequest(i == count - 1 ? last : $"part {i}", route, null, i == count - 1 ? last : $"key {i}")).ToList();
        var logged = new ConcurrentQueue<string>();
        var early = new EarlyPolish(send: Answer, log: logged.Enqueue);
        const int parts = 8;
        Assert.Equal(parts, early.Update(Requests(route, parts, "last 0")));
        Assert.Equal(0, early.Update(Requests(route, parts, "last 0")));
        for (var round = 1; round < 10; round++) early.Update(Requests(route, parts, $"last {round}"));
        Assert.Equal(EarlyPolish.Allowance(parts), early.Discarded);
        Assert.Equal(parts + EarlyPolish.Allowance(parts) - 1, early.Started);
        Assert.Contains(logged, line => line.StartsWith("early clean-up stopped", StringComparison.Ordinal));
        // The answers thrown away are handed back to be billed; the ones still matching too, once nothing takes them.
        Assert.Equal(early.Started, early.Drop()!.Answers.Count);

        // Every request going stale at once (the vocabulary changed): none is sent after that.
        var churned = new EarlyPolish(send: Answer);
        Assert.Equal(parts, churned.Update(Requests(route, parts, "last")));
        Assert.Equal(0, churned.Update(Enumerable.Range(0, parts).Select(i => new PartRequest($"part {i}", route, null, $"other {i}")).ToList()));
        Assert.Equal(parts, churned.Discarded);
    }

    /// <summary>
    /// WO-95: the requests are built off the UI thread, numbered in the order the pipeline passed the settled transcripts
    /// on; one older than a transcript already applied changes nothing.
    /// </summary>
    [Fact]
    public void OlderTranscriptDoesNotOvertakeANewerOne()
    {
        var route = Route(new FakeProvider());
        static Task<HedgedPolishResult> Answer(PartRequest request, CancellationToken _) =>
            Task.FromResult(new HedgedPolishResult(new PolishResult(request.Text, false, new RequestUsage(10, 5)), "m", false, 0.1, 0.2));
        static List<PartRequest> Requests(PolishRoute route, params string[] keys) =>
            keys.Select(key => new PartRequest(key, route, null, key)).ToList();
        var early = new EarlyPolish(send: Answer);
        Assert.Equal(2, early.Update(Requests(route, "a", "b"), number: 2));
        // Number 1 came in late: it would have thrown "b" away.
        Assert.Equal(0, early.Update(Requests(route, "a"), number: 1));
        Assert.Equal(0, early.Discarded);
        Assert.Equal(0, early.Update(Requests(route, "a", "b"), number: 2));
        Assert.Equal(1, early.Update(Requests(route, "a", "b", "c"), number: 3));
        Assert.Equal(3, early.Started);
    }

    /// <summary>
    /// The requests kept from one settled transcript to the next are the ones built anew each time: a few sentences at a
    /// time, with the vocabulary and the line breaks' note changing on the way and changing back, the same ones are sent and
    /// thrown away.
    /// </summary>
    [Fact]
    public void KeptRequestsAreTheOnesBuiltAnew()
    {
        foreach (var item in Cases()["settled"]!.AsArray())
        {
            var id = (string)item!["id"]!;
            var joiner = (string)item["joiner"]!;
            var sentences = Sentences(item);
            List<string> keptSent = [], builtSent = [];
            static Func<PartRequest, CancellationToken, Task<HedgedPolishResult>> Into(List<string> sent) => (request, _) =>
            {
                sent.Add(request.Key);
                return Task.FromResult(new HedgedPolishResult(new PolishResult(request.Text, false, new RequestUsage(10, 5)), "m", false, 0.1, 0.2));
            };
            var kept = new EarlyPolish(send: Into(keptSent));
            var built = new EarlyPolish(send: Into(builtSent));
            for (var said = 1; said <= sentences.Count; said += 3)
            {
                var settled = Joined(sentences.Take(said), joiner);
                var route = Route(new FakeProvider(), vocabulary: said % 50 < 40 ? ["缓存"] : ["缓存", "Typeless"]);
                route = route with { Options = route.Options with { DictatedLineBreaks = said > sentences.Count / 2 } };
                var anew = SegmentedPolish.SettledParts(settled)
                    .Select(part => PartRequest.Of(part.Text, part.Surrounding, route, route)).ToList();
                Assert.True(kept.Update(settled, route, route, said) == built.Update(anew, said), $"{id}: {said} sentences");
                Assert.True(kept.Discarded == built.Discarded, $"{id}: {said} sentences");
            }
            Assert.Equal(builtSent, keptSent);
        }
    }

    /// <summary>Esc throws the early answers away: the requests still out are cancelled, and nothing more is sent.</summary>
    [Fact]
    public async Task DropCancelsWhatIsStillOut()
    {
        var item = Cases()["settled"]!.AsArray().First(c => (string)c!["id"]! == "zh: full stops, cut mid-sentence")!;
        var sentences = Sentences(item);
        var provider = new FakeProvider { Latency = _ => 30 };
        var early = new EarlyPolish();
        var sent = early.Update(Joined(sentences.Take(90), ""), Route(provider), null);
        await WaitFor(() => provider.Received.Count == sent);
        Assert.Null(early.Drop());
        await WaitFor(() => provider.Cancelled.Count == sent);
        Assert.Equal(0, early.Update(Joined(sentences, ""), Route(provider), null));
        Assert.Empty(provider.Answered);
        Assert.Null(early.Drop());
    }

    /// <summary>A part whose early request failed gets a request of its own at release.</summary>
    [Fact]
    public async Task FailedEarlyRequestIsSentAgain()
    {
        var item = Cases()["settled"]!.AsArray().First(c => (string)c!["id"]! == "zh: full stops, cut mid-sentence")!;
        var sentences = Sentences(item);
        var provider = new FakeProvider();
        var early = new EarlyPolish(send: (_, _) => Task.FromException<HedgedPolishResult>(ApiException.Http(503, "down")));
        Assert.True(early.Update(Joined(sentences.Take(90), ""), Route(provider), null) > 0);
        var whole = Joined(sentences, "");
        var result = await SegmentedPolish.Run(whole, Route(provider), null, early: early);
        Assert.Equal(0, result.EarlyParts);
        // Every part was answered at release (a fresh one may also have been asked on its own, see RunParts).
        Assert.Equal(SegmentedPolish.Parts(whole).ToHashSet(), provider.Answered.ToHashSet());
        Assert.Equal(SegmentedPolish.Join(SegmentedPolish.Parts(whole).Select(FakeProvider.Clean)), result.Text);
    }

    /// <summary>
    /// The 2,915-character Chinese fixture, said sentence by sentence (a replay, about 80 times faster than speech, two
    /// sentences a chunk every 0.15 s), cleaned up by a fake provider that takes 1.5 s a request: the wait from release to text, with
    /// the clean-up starting only at release and with the settled parts sent early. Measured two ways: a provider that
    /// answers three requests at a time, and one that answers any number at once.
    /// </summary>
    [Theory]
    [InlineData("three at a time", 3)]
    [InlineData("any number at once", null)]
    [Trait("Category", "Timing")] // a wall-clock limit: run without coverage (WO-129)
    public async Task LongDictationLandsSooner(string name, int? capacity)
    {
        var sentences = LongDictation();
        var whole = string.Concat(sentences);
        Assert.InRange(whole.Length, 2915, 2960);
        static double Latency(string _) => 1.5;
        var parts = SegmentedPolish.Parts(whole).Count;

        var baseline = new FakeProvider(capacity) { Latency = Latency };
        var clock = Stopwatch.StartNew();
        var atRelease = await SegmentedPolish.Run(whole, Route(baseline), null);
        var before = clock.Elapsed.TotalSeconds;

        var provider = new FakeProvider(capacity) { Latency = Latency };
        var early = new EarlyPolish();
        for (var said = 2; said <= sentences.Count; said += 2)
        {
            early.Update(string.Concat(sentences.Take(said)), Route(provider), null);
            await Task.Delay(150);
        }
        var sentEarly = provider.Received.Count;
        clock.Restart();
        var result = await SegmentedPolish.Run(whole, Route(provider), null, early: early);
        var after = clock.Elapsed.TotalSeconds;
        var discarded = early.Drop();

        output.WriteLine(FormattableString.Invariant(
            $"{name}: {whole.Length} characters, {parts} parts; release → text {before:0.00} s → {after:0.00} s; {result.EarlyParts} of {parts} parts sent early, {sentEarly - result.EarlyParts} thrown away"));
        Assert.Equal(atRelease.Text, result.Text);
        Assert.Null(discarded);
        Assert.Equal(sentEarly, result.EarlyParts);
        Assert.True(result.EarlyParts >= parts - 3, $"{result.EarlyParts} of {parts} early");
        // At release only the last parts are left: about one request's wait. A provider that answers any number at once
        // was already that fast, and stays so.
        // Under two requests' wait (1.5 s each): a second one in turn would show, a slow runner's own work doesn't fail it.
        Assert.True(after < 2 * 1.5, $"{after:0.00} s after release");
        if (capacity != null) Assert.True(after < before / 2, $"{before:0.00} s → {after:0.00} s");
        else Assert.True(after < before + 1.5 / 2, $"{before:0.00} s → {after:0.00} s");
    }

    /// <summary>A Chinese meeting note of 2,915 characters and more (sentence ends of every kind), sentence by sentence.</summary>
    internal static List<string> LongDictation()
    {
        string[] templates =
        [
            "我们今天主要讨论了第{0}个问题，主要是关于缓存和数据库的性能。",
            "第{0}点我想说的是“缓存要分层”！",
            "那这个方案到底行不行呢？我觉得还得再测一下。",
            "还有版本3.5的兼容问题，大家回去再看看…",
        ];
        var sentences = new List<string>();
        var length = 0;
        for (var i = 1; length < 2915; i++)
        {
            var sentence = string.Format(templates[i % templates.Length], i);
            sentences.Add(sentence);
            length += sentence.Length;
        }
        return sentences;
    }
}
