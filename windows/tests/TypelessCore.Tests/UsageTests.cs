using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>Word counts, request usage and pricing, and the ledger behind the Home page.</summary>
[Collection("MockServer")]
public class UsageTests : EnglishUi
{
    /// <summary>testdata/usage-cases.json, shared with the macOS tests so both apps agree.</summary>
    private static JsonObject Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "usage-cases.json")))!.AsObject();

    private static ProviderEndpoint Endpoint(ProviderId id) => new(id, new Uri("https://example.com/v1"), "k");

    [Fact]
    public void WordCountsMatchSharedCases()
    {
        foreach (var node in Cases()["wordCounts"]!.AsArray())
        {
            var text = (string)node!["text"]!;
            Assert.True((int)node["words"]! == WordCount.Count(text), $"\"{text}\": expected {node["words"]}, got {WordCount.Count(text)}");
        }
    }

    [Fact]
    public void CostsMatchSharedCases()
    {
        foreach (var node in Cases()["costs"]!.AsArray())
        {
            var u = node!["usage"]!;
            var usage = new RequestUsage((int?)u["input"], (int?)u["output"], (double?)u["seconds"], (double?)u["cost"],
                                         Estimated: (bool?)u["estimated"] ?? false);
            var price = ModelPrice.FromJson(node["price"]);
            var preferReported = (bool)node["preferReported"]!;
            var cost = (string)node["kind"]! == "chat"
                ? CostEstimator.Chat(usage, price, preferReported)
                : CostEstimator.Transcription(usage, price, preferReported);
            var expected = (double?)node["expected"];
            if (expected is null) Assert.Null(cost);
            else Assert.True(cost is { } c && Math.Abs(c - expected.Value) < 1e-12, $"{node.ToJsonString()}: got {cost}");
        }
    }

    [Fact]
    public void TimeSavedMatchesSharedCases()
    {
        foreach (var node in Cases()["timeSaved"]!.AsArray())
        {
            var totals = new UsageTotals((int)node!["words"]!, 1, (double)node["seconds"]!, 0, 0, 0);
            var wpm = (double)node["typingWPM"]!;
            Assert.Equal((double)node["typingSeconds"]!, totals.TypingSeconds(wpm), 6);
            Assert.Equal((double)node["savedSeconds"]!, totals.SavedSeconds(wpm), 6);
            var speaking = (double?)node["speakingWPM"];
            if (speaking is null) Assert.Null(totals.SpeakingWordsPerMinute);
            else Assert.Equal(speaking.Value, totals.SpeakingWordsPerMinute!.Value, 6);
        }
    }

    /// <summary>
    /// testdata/usage-busy-cases.json: time saved against the whole time a dictation took (speaking, then waiting for the
    /// text), with days from before that was kept estimated. Shared with the macOS tests.
    /// </summary>
    private static JsonObject BusyCases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "usage-busy-cases.json")))!.AsObject();

    /// <summary>A ledger read from the days of a case, written as usage.json keeps them.</summary>
    private static UsageLedger LedgerOf(JsonNode days) => UsageLedger.FromJson("{\"version\":1,\"days\":" + days.ToJsonString() + "}");

    [Fact]
    public void BusyTimeMatchesSharedCases()
    {
        var cases = BusyCases()["totals"]!.AsArray();
        Assert.True(cases.Count >= 6);
        foreach (var node in cases)
        {
            var name = (string)node!["name"]!;
            var ledger = LedgerOf(node["days"]!);
            DateOnly? from = node["from"] is { } f ? UsageLedger.ParseKey((string)f!) : null;
            DateOnly? to = node["to"] is { } t ? UsageLedger.ParseKey((string)t!) : null;
            var totals = ledger.Totals(from, to);
            var wpm = (double)node["typingWPM"]!;
            Assert.True(Math.Abs(ledger.EstimatedWait - (double)node["estimatedWait"]!) < 1e-9, $"{name}: wait {ledger.EstimatedWait}");
            Assert.True(Math.Abs(totals.BusySeconds - (double)node["busySeconds"]!) < 1e-9, $"{name}: busy {totals.BusySeconds}");
            Assert.True(Math.Abs(totals.SavedSeconds(wpm) - (double)node["savedSeconds"]!) < 1e-9, $"{name}: saved {totals.SavedSeconds(wpm)}");
        }
    }

    [Fact]
    public void AddingBusyTimeMatchesSharedCases()
    {
        foreach (var node in BusyCases()["adding"]!.AsArray())
        {
            var name = (string)node!["name"]!;
            var ledger = LedgerOf(node["days"]!);
            foreach (var add in node["add"]!.AsArray())
            {
                ledger.AddDictation(UsageLedger.ParseKey((string)add!["day"]!)!.Value, (int)add["words"]!, (double)add["seconds"]!, (double?)add["busy"]);
            }
            foreach (var (key, value) in node["expected"]!.AsObject())
            {
                var day = ledger.Day(UsageLedger.ParseKey(key)!.Value);
                Assert.True(day != null, name);
                Assert.Equal((int)value!["words"]!, day!.Words);
                Assert.Equal((int)value["dictations"]!, day.Dictations);
                Assert.True(Math.Abs(day.SpeakingSeconds - (double)value["seconds"]!) < 1e-9, name);
                Assert.True(day.BusySeconds is { } busy && Math.Abs(busy - (double)value["busy"]!) < 1e-9, $"{name}: busy {day.BusySeconds}");
            }
        }
        // Kept as "busy" in usage.json, and left out on a day without it.
        var written = new UsageLedger();
        written.AddDictation(new DateOnly(2026, 12, 12), 100, 20, 22);
        written.AddCost(new DateOnly(2026, 12, 11), 0.001, 0, 0);
        var json = written.ToJson();
        Assert.Equal(2, json.Split("\"busy\"").Length);
        Assert.Equal(written.Totals(), UsageLedger.FromJson(json).Totals());
    }

    /// <summary>The "spend" cases of testdata/usage-cases.json, one test each.</summary>
    public static IEnumerable<object[]> SpendCases() =>
        Cases()["spend"]!.AsArray().Select(node => new object[] { (double)node!["usd"]!, (string)node["text"]! });

    [Theory]
    [MemberData(nameof(SpendCases))]
    public void SpendMatchesSharedCases(double usd, string text) => Assert.Equal(text, UsageFormat.Spend(usd));

    /// <summary>The "rates" and "money" cases: both apps round half away from zero ("$4.13", not "$4.12" on one).</summary>
    public static IEnumerable<object[]> RateAndMoneyCases() =>
        new[] { "rates", "money" }.SelectMany(key => Cases()[key]!.AsArray()
            .Select(node => new object[] { key, (double)node!["usd"]!, (string)node["text"]! }));

    [Theory]
    [MemberData(nameof(RateAndMoneyCases))]
    public void RatesAndMoneyMatchSharedCases(string key, double usd, string text) =>
        Assert.Equal(text, key == "rates" ? UsageFormat.Rate(usd) : UsageFormat.Money(usd));

    [Fact]
    public void SpendRoundsToCentsWhereMoneyKeepsPrecision()
    {
        Assert.True(Cases()["spend"]!.AsArray().Count >= 8);
        Assert.Equal("$0.175", UsageFormat.Money(0.175));
        Assert.Equal("$0.18", UsageFormat.Spend(0.175));
        Assert.Equal("$0", UsageFormat.Spend(double.NaN));
    }

    [Fact]
    public void ParsesUsageFromTranscriptionsAndChat()
    {
        var stt = RequestUsage.Parse(JsonNode.Parse("""{"seconds":9.2,"total_tokens":113,"input_tokens":83,"output_tokens":30,"cost":0.000508}"""))!;
        Assert.Equal(new RequestUsage(83, 30, 9.2, 0.000508), stt);
        var chat = RequestUsage.Parse(JsonNode.Parse("""{"prompt_tokens":194,"completion_tokens":2,"total_tokens":196,"cost":0.95}"""))!;
        Assert.Equal(new RequestUsage(194, 2, null, 0.95), chat);
        Assert.Null(RequestUsage.Parse(JsonNode.Parse("""{"type":"duration"}""")));
        Assert.Null(RequestUsage.Parse(null));
        Assert.Null(RequestUsage.Parse(JsonNode.Parse("""{"cost":-1}""")));

        var events = new SseParser().Parse("""data: {"choices":[{"delta":{},"finish_reason":"stop"}],"usage":{"prompt_tokens":10,"completion_tokens":5,"cost":0.0001}}""");
        Assert.Contains(new SseEvent.Usage(new RequestUsage(10, 5, null, 0.0001)), events);
        Assert.Contains(new SseEvent.Finished("stop"), events);
    }

    [Fact]
    public void EstimatesTokensFromText()
    {
        Assert.Equal(0, TokenEstimate.Count(""));
        Assert.Equal(4, TokenEstimate.Count("你好世界"));
        Assert.Equal(3, TokenEstimate.Count("hello world")); // 11 characters / 4, rounded up
    }

    [Fact]
    public async Task TranscriptionReportsUsageAndAudioLength()
    {
        MockOpenRouter.Handler = (_, _) => (200, MockOpenRouter.Utf8("""{"text":"hi","usage":{"seconds":1.5,"cost":0.0002}}"""));
        var client = new ApiClient(ProviderEndpoint.OpenRouter("k"), MockOpenRouter.Client());
        var samples = new short[AudioFormat.SampleCount(2)];
        var reported = await client.TranscribeDetailedWithRetry(samples, new TranscriptionOptions("m"));
        Assert.Equal(new RequestUsage(null, null, 1.5, 0.0002), reported.Usage);

        // A server that reports nothing still gives the audio length, so per-minute prices work.
        MockOpenRouter.Handler = (_, _) => (200, MockOpenRouter.Utf8("""{"text":"hi"}"""));
        var bare = await client.TranscribeDetailedWithRetry(samples, new TranscriptionOptions("m"));
        Assert.Equal(2, bare.Usage!.AudioSeconds!.Value, 3);
        Assert.True(bare.Usage.Estimated);
        Assert.Equal("hi", await client.TranscribeWithRetry(samples, new TranscriptionOptions("m")));
    }

    [Fact]
    public async Task PolishReportsStreamUsageOrEstimatesIt()
    {
        MockOpenRouter.Handler = (_, _) => (200, MockOpenRouter.Utf8(
            "data: {\"choices\":[{\"delta\":{\"content\":\"ok\"}}]}\n\n" +
            "data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":900,\"completion_tokens\":3,\"cost\":0.00042}}\n\n" +
            "data: [DONE]\n\n"));
        var openRouter = new ApiClient(ProviderEndpoint.OpenRouter("k"), MockOpenRouter.Client());
        var reported = await openRouter.Polish("x", new PolishOptions("m"));
        Assert.Equal(new RequestUsage(900, 3, null, 0.00042), reported.Usage);

        var bodies = new List<JsonNode>();
        MockOpenRouter.Handler = (_, body) =>
        {
            bodies.Add(JsonNode.Parse(body)!);
            return (200, MockOpenRouter.Utf8("data: {\"choices\":[{\"delta\":{\"content\":\"好的\"}}]}\n\ndata: [DONE]\n\n"));
        };
        var custom = new ApiClient(Endpoint(ProviderId.Custom), MockOpenRouter.Client());
        var estimated = await custom.Polish("x", new PolishOptions("m"));
        Assert.True((bool)bodies[0]["stream_options"]!["include_usage"]!);
        Assert.True(estimated.Usage!.Estimated);
        Assert.Equal(2, estimated.Usage.OutputTokens);
        Assert.True(estimated.Usage.InputTokens > 500); // the system prompt is most of it
    }

    [Fact]
    public async Task PolishDropsStreamOptionsWhenRejected()
    {
        var bodies = new List<JsonNode>();
        MockOpenRouter.Handler = (_, body) =>
        {
            var json = JsonNode.Parse(body)!;
            bodies.Add(json);
            if (json["stream_options"] != null) return (400, MockOpenRouter.Utf8("""{"error":{"message":"Unrecognized request argument supplied: stream_options"}}"""));
            return (200, MockOpenRouter.Utf8("data: {\"choices\":[{\"delta\":{\"content\":\"ok\"}}]}\n\ndata: [DONE]\n\n"));
        };
        var result = await new ApiClient(Endpoint(ProviderId.OpenAI), MockOpenRouter.Client()).Polish("x", new PolishOptions("rejects-stream-options"));
        Assert.Equal("ok", result.Text);
        Assert.Equal(2, bodies.Count);
        Assert.Null(bodies[1]["stream_options"]);
    }

    [Fact]
    public void OpenRouterBodyHasNoStreamOptions()
    {
        var body = new ApiClient(ProviderEndpoint.OpenRouter("k")).PolishBody("x", new PolishOptions("m"), true);
        Assert.Null(body["stream_options"]); // OpenRouter always reports usage; the parameter is deprecated there
    }

    [Fact]
    public async Task PipelineCollectsUsageOfEveryRequest()
    {
        MockOpenRouter.Handler = (_, _) => (200, MockOpenRouter.Utf8("""{"text":"part","usage":{"cost":0.001}}"""));
        var pipeline = new TranscriptionPipeline(new ApiClient(ProviderEndpoint.OpenRouter("k"), MockOpenRouter.Client()), new TranscriptionOptions("m"));
        var samples = new short[AudioFormat.SampleCount(65)];
        for (var i = 0; i < samples.Length; i++) samples[i] = AudioFormat.Seconds(i) % 20 < 0.5 ? (short)0 : (short)(6000 * Math.Sin(i * 0.2));
        pipeline.Append(samples);
        await pipeline.Finish();
        var usages = pipeline.Usages();
        Assert.True(usages.Count >= 3);
        Assert.All(usages, u => Assert.Equal(0.001, u.Cost));
        Assert.Equal(65, usages.Sum(u => u.AudioSeconds ?? 0), 0);
    }

    [Fact]
    public void ParsesOpenRouterPrices()
    {
        var json = MockOpenRouter.Utf8("""
            {"data":[
              {"id":"google/gemini-3.8-flash","pricing":{"prompt":"0.00000075","completion":"0.00000375","web_search":"0.014"}},
              {"id":"openrouter/auto","pricing":{"prompt":"-1","completion":"-1"}},
              {"id":"free/model","pricing":{"prompt":"0","completion":"0"}},
              {"id":"broken"}
            ]}
            """);
        var models = PriceCatalog.ParseModels(json);
        Assert.Equal(2, models.Count);
        Assert.Equal(0.75, models["google/gemini-3.8-flash"].InputPerMillion!.Value, 9);
        Assert.Equal(3.75, models["google/gemini-3.8-flash"].OutputPerMillion!.Value, 9);
        Assert.Equal(0, models["free/model"].InputPerMillion);

        var catalog = new PriceCatalog(new DateTimeOffset(2026, 9, 28, 12, 0, 0, TimeSpan.Zero), models);
        var restored = PriceCatalog.FromJson(catalog.ToJson())!;
        Assert.Equal(catalog.FetchedAt, restored.FetchedAt);
        Assert.Equal(catalog.Price("google/gemini-3.8-flash"), restored.Price("google/gemini-3.8-flash"));
        Assert.True(restored.IsOlderThan(TimeSpan.FromHours(6), catalog.FetchedAt.AddHours(7)));
        Assert.Null(PriceCatalog.FromJson("not json"));
    }

    [Fact]
    public async Task FetchesBothOpenRouterModelLists()
    {
        var urls = new List<string>();
        MockOpenRouter.Handler = (request, _) =>
        {
            urls.Add(request.RequestUri!.PathAndQuery);
            var id = request.RequestUri.Query.Contains("transcription") ? "stt/model" : "chat/model";
            return (200, MockOpenRouter.Utf8("{\"data\":[{\"id\":\"" + id + "\",\"pricing\":{\"prompt\":\"0.000001\",\"completion\":\"0\"}}]}"));
        };
        var catalog = await PriceCatalog.Fetch(new Uri("https://openrouter.ai/api/v1"), MockOpenRouter.Client());
        Assert.Equal(["/api/v1/models", "/api/v1/models?output_modalities=transcription"], urls);
        Assert.NotNull(catalog.Price("stt/model"));
        Assert.NotNull(catalog.Price("chat/model"));
    }

    [Fact]
    public void ModelPriceRoundTripsAndKeys()
    {
        var price = new ModelPrice(0.5, 1.5, 0.006);
        Assert.Equal(price, ModelPrice.FromJson(price.ToJson()));
        Assert.Null(ModelPrice.FromJson(new ModelPrice().ToJson()));
        Assert.Equal("custom|my-model", ModelPrice.Key(ProviderId.Custom, " my-model "));
    }

    [Fact]
    public void LedgerTotalsByDayAndMonth()
    {
        var ledger = new UsageLedger();
        var today = new DateOnly(2026, 9, 28);
        ledger.AddDictation(today, 120, 40);
        ledger.AddDictation(today, 80, 20);
        ledger.AddCost(today, 0.001, 0.002, 0);
        ledger.AddDictation(new DateOnly(2026, 9, 1), 500, 100);
        ledger.AddCost(new DateOnly(2026, 9, 1), 0, 0, 2);
        ledger.AddDictation(new DateOnly(2026, 8, 31), 1000, 300);
        ledger.AddCost(new DateOnly(2026, 8, 31), 0, 0, 0); // nothing to record

        var day = ledger.Today(today);
        Assert.Equal((200, 2, 60.0), (day.Words, day.Dictations, day.SpeakingSeconds));
        Assert.Equal(0.003, day.Cost, 9);
        var month = ledger.Month(today);
        Assert.Equal((700, 3, 2), (month.Words, month.Dictations, month.Unpriced));
        Assert.Equal(1700, ledger.Totals().Words);
        Assert.Equal(3, ledger.Days.Count);

        var restored = UsageLedger.FromJson(ledger.ToJson());
        Assert.Equal(ledger.Totals(), restored.Totals());
        Assert.True(UsageLedger.FromJson("{broken").IsEmpty);
    }

    [Fact]
    public void LedgerSavesAndLoads()
    {
        var path = Path.Combine(Path.GetTempPath(), "usage-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            Assert.Null(UsageLedger.Load(path));
            var ledger = new UsageLedger();
            ledger.AddDictation(new DateOnly(2026, 1, 2), 3, 1.5);
            ledger.Save(path);
            Assert.Equal(3, UsageLedger.Load(path)!.Totals().Words);
            Assert.Contains("\"2026-01-02\"", File.ReadAllText(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Streaks()
    {
        var ledger = new UsageLedger();
        var today = new DateOnly(2026, 9, 28);
        Assert.Equal((0, 0), ledger.Streaks(today));
        foreach (var offset in new[] { 1, 2, 3, 10, 11, 12, 13, 14 }) ledger.AddDictation(today.AddDays(-offset), 10, 5);
        // Today has nothing yet, so the run up to yesterday still counts.
        Assert.Equal((3, 5), ledger.Streaks(today));
        ledger.AddDictation(today, 1, 1);
        Assert.Equal((4, 5), ledger.Streaks(today));
        Assert.Equal((0, 5), ledger.Streaks(today.AddDays(2)));
    }

    [Fact]
    public void HeatmapEndsWithThisWeekAndShadesByQuartile()
    {
        var ledger = new UsageLedger();
        var today = new DateOnly(2026, 9, 30); // a Wednesday
        ledger.AddDictation(today, 400, 10);
        ledger.AddDictation(today.AddDays(-1), 100, 10);
        ledger.AddDictation(today.AddDays(-2), 200, 10);
        ledger.AddDictation(today.AddDays(-3), 300, 10);
        ledger.AddDictation(today.AddDays(-100), 999, 10); // outside the grid

        var sundayFirst = ledger.Heatmap(today, 4, firstWeekday: 0);
        Assert.Equal(4, sundayFirst.Count);
        Assert.All(sundayFirst, week => Assert.Equal(7, week.Length));
        Assert.Equal(DayOfWeek.Sunday, sundayFirst[0][0].Date.DayOfWeek);
        var last = sundayFirst[^1];
        Assert.Equal(new DateOnly(2026, 9, 27), last[0].Date);
        Assert.Equal(today, last[3].Date);
        Assert.False(last[3].IsFuture);
        Assert.True(last[4].IsFuture);
        Assert.Equal([3, 2, 1, 4], last[0..4].Select(c => c.Level)); // 300, 200, 100, 400 words
        Assert.Equal(0, sundayFirst[0][0].Level);
        Assert.Equal((400, 1), (last[3].Words, last[3].Dictations)); // what hovering a day shows
        Assert.Equal(0, last[4].Dictations);

        var mondayFirst = ledger.Heatmap(today, 1, firstWeekday: 1);
        Assert.Equal(new DateOnly(2026, 9, 28), mondayFirst[0][0].Date);
        Assert.Equal(new DateOnly(2026, 10, 4), mondayFirst[0][6].Date);
    }

    [Fact]
    public void HeatmapLevels()
    {
        Assert.Equal([0, 0, 0], UsageLedger.Thresholds([0, 0]));
        var thresholds = UsageLedger.Thresholds([0, 10, 20, 30, 40, 50]);
        Assert.Equal([20, 30, 40], thresholds);
        Assert.Equal(0, UsageLedger.Level(0, thresholds));
        Assert.Equal(1, UsageLedger.Level(5, thresholds));
        Assert.Equal(4, UsageLedger.Level(41, thresholds));
        Assert.Equal(1, UsageLedger.Level(7, UsageLedger.Thresholds([7]))); // a single busy day is level 1…
    }
}

public class UsageFormatTests : EnglishUi
{
    [Fact]
    public void Money()
    {
        Assert.Equal("$0", UsageFormat.Money(0));
        Assert.Equal("< $0.0001", UsageFormat.Money(0.00004));
        Assert.Equal("$0.0042", UsageFormat.Money(0.0042));
        Assert.Equal("$0.034", UsageFormat.Money(0.0341));
        Assert.Equal("$1.20", UsageFormat.Money(1.2));
        Assert.Equal("$1,234.50", UsageFormat.Money(1234.5));
        Assert.Equal("$0.75", UsageFormat.Rate(0.75));
        Assert.Equal("$0.006", UsageFormat.Rate(0.006));
        Assert.Equal("$15.00", UsageFormat.Rate(15));
        Assert.Equal("12,345", UsageFormat.Count(12345));
    }

    [Fact]
    public void TodayLine()
    {
        Assert.Null(UsageFormat.Today(new UsageTotals(0, 0, 0, 0, 0, 0), 40));
        // 1,240 words at 40 wpm is 31 minutes of typing; said in 7, that's 24 minutes saved.
        var line = UsageFormat.Today(new UsageTotals(1240, 6, 420, 0, 0, 0), 40)!;
        Assert.Contains("1,240", line);
        Assert.Contains(UsageFormat.Duration(24 * 60), line);
        // Spoken slower than typing: nothing saved, so only the words.
        var slow = UsageFormat.Today(new UsageTotals(10, 1, 60, 0, 0, 0), 40)!;
        Assert.Contains("10", slow);
        Assert.DoesNotContain(UsageFormat.Duration(0), slow);
    }

    [Fact]
    public void TranscriptionsSumAndCountUnpriced()
    {
        RequestUsage[] usages = [new(AudioSeconds: 30, Cost: 0.001), new(AudioSeconds: 30), new(AudioSeconds: 60, Cost: 0.002)];
        var (cost, unpriced) = CostEstimator.Transcriptions(usages, null, preferReported: true);
        Assert.Equal(0.003, cost, 9);
        Assert.Equal(1, unpriced);
        var (perMinute, none) = CostEstimator.Transcriptions(usages, new ModelPrice(PerMinute: 0.006), preferReported: false);
        Assert.Equal(0.012, perMinute, 9);
        Assert.Equal(0, none);
    }
}

public class CancelPolicyTests
{
    [Fact]
    public void KeepsLongRecordingsForADay()
    {
        Assert.False(CancelPolicy.Keeps(9.9));
        Assert.True(CancelPolicy.Keeps(10));
        Assert.True(CancelPolicy.Keeps(125));
        var at = new DateTimeOffset(2026, 9, 28, 19, 14, 0, TimeSpan.Zero);
        Assert.Equal(at.AddDays(1), CancelPolicy.Expiry(at));
        Assert.False(CancelPolicy.IsExpired(at, at.AddHours(23.9)));
        Assert.True(CancelPolicy.IsExpired(at, at.AddHours(24)));
    }
}

[Collection("MockServer")]
public class ConnectionCheckTests
{
    [Fact]
    public async Task TimesSeveralRoundTrips()
    {
        var calls = 0;
        MockOpenRouter.Handler = (request, _) =>
        {
            Interlocked.Increment(ref calls);
            Assert.EndsWith("/key", request.RequestUri!.AbsolutePath);
            return (200, MockOpenRouter.Utf8("""{"data":{}}"""));
        };
        var check = await new ApiClient(ProviderEndpoint.OpenRouter("k"), MockOpenRouter.Client()).CheckConnection();
        Assert.Equal(3, calls);
        Assert.StartsWith(L("Key 有效", "Key is valid"), check.Summary);
        Assert.EndsWith(" ms", check.Summary);
        Assert.True(check.Milliseconds >= 0);
    }

    [Fact]
    public async Task FailsOnABadKey()
    {
        MockOpenRouter.Handler = (_, _) => (401, MockOpenRouter.Utf8("""{"error":{"message":"No auth credentials found"}}"""));
        var error = await Assert.ThrowsAsync<ApiException>(() => new ApiClient(ProviderEndpoint.OpenRouter("k"), MockOpenRouter.Client()).CheckConnection());
        Assert.Equal(401, error.Status);
    }

    [Fact]
    public void MedianAndSpeed()
    {
        Assert.Equal(120, ConnectionCheck.Median([900, 120, 100]));
        Assert.Equal(150, ConnectionCheck.Median([100, 200]));
        Assert.Equal(0, ConnectionCheck.Median([]));
        Assert.Equal(ConnectionCheck.SpeedRating.Fast, new ConnectionCheck("", 299).Speed);
        Assert.Equal(ConnectionCheck.SpeedRating.Fine, new ConnectionCheck("", 300).Speed);
        Assert.Equal(ConnectionCheck.SpeedRating.Slow, new ConnectionCheck("", 1000).Speed);
        Assert.Equal("ok · 183 ms", new ConnectionCheck("ok", 182.6).Summary);
    }
}

public class AudioSinkTests
{
    [Fact]
    public void HandsOverThePreRollFirstAndKeepsOrder()
    {
        var sink = new AudioSink(preRollSeconds: 0.01); // 160 samples
        for (short i = 0; i < 5; i++) sink.Deliver(Enumerable.Repeat(i, 100).ToArray());
        Assert.False(sink.IsRecording);
        var received = new List<short>();
        Assert.Equal(160, sink.Begin(samples => received.AddRange(samples)));
        sink.Deliver([9, 9]);
        Assert.True(sink.IsRecording);
        // The last 160 samples before the start (60 × 3, 100 × 4), then what came after.
        Assert.Equal(Enumerable.Repeat((short)3, 60).Concat(Enumerable.Repeat((short)4, 100)).Concat(new short[] { 9, 9 }), received);

        sink.End();
        sink.Deliver([7]);
        Assert.Equal(162, received.Count); // nothing after the end
        var next = new List<short>();
        Assert.Equal(1, sink.Begin(samples => next.AddRange(samples)));
        Assert.Equal(new short[] { 7 }, next);
    }

    [Fact]
    public void StartsEmptyWithoutAWarmMicrophone()
    {
        var sink = new AudioSink();
        var calls = 0;
        Assert.Equal(0, sink.Begin(_ => calls++));
        Assert.Equal(0, calls);
    }
}

public class TranscriptionLatencyTests
{
    [Fact]
    public void DelayFollowsTheFittedLineAndTheRouteSpeed()
    {
        var latency = new TranscriptionLatency();
        // No data yet: 0.39 s + 0.02 s per audio second, plus the 0.2 s margin.
        Assert.Equal(0.63, latency.HedgeDelay(2), 6);
        Assert.Equal(1.15, latency.HedgeDelay(28), 6);
        latency.Record(1.59, 10); // 1 s above the line
        latency.Record(1.79, 20); // 1 s above
        latency.Record(30, 5);    // an outlier, which the median ignores
        Assert.Equal(3, latency.Samples);
        Assert.Equal(1, latency.Shift, 6);
        Assert.Equal(1.79, latency.Expected(20), 6);
        Assert.Equal(1.99, latency.HedgeDelay(20), 6);
        for (var i = 0; i < 3; i++) latency.Record(500, 1);
        Assert.Equal(25, latency.HedgeDelay(28), 6); // never above the maximum
        var fast = new TranscriptionLatency();
        for (var i = 0; i < 3; i++) fast.Record(0, 28);
        Assert.Equal(0.5, fast.HedgeDelay(1), 6); // nor below the minimum
    }
}

[Collection("MockServer")]
public class BackupTranscriptionTests
{
    private static short[] Tone(double seconds)
    {
        var samples = new short[AudioFormat.SampleCount(seconds)];
        for (var i = 0; i < samples.Length; i++) samples[i] = (short)(6000 * Math.Sin(i * 0.2));
        return samples;
    }

    private static string Model(byte[] body) => (string)JsonNode.Parse(body)!["model"]!;

    /// <summary>
    /// The backup's answer, a fraction of a second, comes well within this; the primary's (8 s) doesn't, nor a backup asked
    /// only once the primary is 5 s late. Wide, since a busy CI runner can stand still for a second.
    /// </summary>
    private static readonly TimeSpan Overtaken = TimeSpan.FromSeconds(4);

    private static TranscriptionPipeline PipelineWithBackup(TranscriptionLatency latency)
    {
        var client = new ApiClient(ProviderEndpoint.OpenRouter("k"), MockOpenRouter.Client());
        return new TranscriptionPipeline(client, new TranscriptionOptions("primary"), policy: new RetryPolicy(MaxAttempts: 1),
                                         backup: new TranscriptionRoute(client, new TranscriptionOptions("backup")), latency: latency);
    }

    /// <summary>
    /// One chunk of <paramref name="seconds"/>, sent when the recording ends: up to <see cref="TranscriptionPipeline.RaceSeconds"/>
    /// it goes to both routes at once.
    /// </summary>
    private static async Task<(string Text, TranscriptionPipeline Pipeline)> Run(TranscriptionLatency latency, double seconds = 2)
    {
        var pipeline = PipelineWithBackup(latency);
        pipeline.Append(Tone(seconds));
        return (await pipeline.Finish(), pipeline);
    }

    [Fact]
    [Trait("Category", "Timing")] // a wall-clock limit: run without coverage (WO-129)
    public async Task SlowPrimaryIsOvertakenByTheBackup()
    {
        MockOpenRouter.Handler = (_, body) => (200, MockOpenRouter.Utf8($"{{\"text\":\"{Model(body)}\"}}"));
        MockOpenRouter.Delay = body => Model(body) == "primary" ? 8 : 0;
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // Too long to be raced, so the backup waits until the primary is late.
            var (text, pipeline) = await Run(new TranscriptionLatency(minimumDelay: 0.1, maximumDelay: 0.1), seconds: 12);
            Assert.Equal("backup", text);
            Assert.True(clock.Elapsed < Overtaken);
            Assert.Equal(1, pipeline.BackupChunkCount());
            Assert.Empty(pipeline.Usages());
            Assert.True(pipeline.LastChunkUsedBackup);
        }
        finally
        {
            MockOpenRouter.Delay = null;
        }
    }

    [Fact]
    [Trait("Category", "Timing")] // a wall-clock limit: run without coverage (WO-129)
    public async Task ShortLastChunkIsRacedAtOnce()
    {
        var models = new List<string>();
        MockOpenRouter.Handler = (_, body) =>
        {
            lock (models) models.Add(Model(body));
            return (200, MockOpenRouter.Utf8($"{{\"text\":\"{Model(body)}\"}}"));
        };
        MockOpenRouter.Delay = body => Model(body) == "primary" ? 8 : 0.2;
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // The primary isn't late for another 5 s, but the user is waiting on this chunk now.
            var (text, pipeline) = await Run(new TranscriptionLatency(minimumDelay: 5, maximumDelay: 5), seconds: TranscriptionPipeline.RaceSeconds - 1);
            Assert.Equal("backup", text);
            Assert.True(clock.Elapsed < Overtaken, $"took {clock.Elapsed.TotalSeconds:0.00} s");
            lock (models) Assert.Equal(["backup", "primary"], models.Order());
            Assert.True(pipeline.LastChunkUsedBackup);
        }
        finally
        {
            MockOpenRouter.Delay = null;
        }
    }

    [Fact]
    [Trait("Category", "Timing")] // a wall-clock limit: run without coverage (WO-129)
    public async Task ChunkSentWhileTalkingIsOnlyHedgedOnceTheRecordingEnds()
    {
        var models = new List<string>();
        MockOpenRouter.Handler = (_, body) =>
        {
            lock (models) models.Add(Model(body));
            return (200, MockOpenRouter.Utf8($"{{\"text\":\"{Model(body)}\"}}"));
        };
        MockOpenRouter.Delay = body => Model(body) == "primary" ? 8 : 0;
        try
        {
            var pipeline = PipelineWithBackup(new TranscriptionLatency(minimumDelay: 0.1, maximumDelay: 0.1));
            pipeline.Append(Tone(29)); // the first chunk goes out while the user is still talking
            await Task.Delay(600);
            lock (models) Assert.Equal(["primary"], models); // late, but nothing waits on it yet
            var clock = System.Diagnostics.Stopwatch.StartNew();
            await pipeline.Finish();
            Assert.True(clock.Elapsed < Overtaken); // the first chunk went to the backup at once
            Assert.Equal(2, pipeline.BackupChunkCount());
        }
        finally
        {
            MockOpenRouter.Delay = null;
        }
    }

    [Fact]
    [Trait("Category", "Timing")] // a wall-clock limit: run without coverage (WO-129)
    public async Task FailingPrimaryHandsOverAtOnce()
    {
        MockOpenRouter.Handler = (_, body) => Model(body) == "primary"
            ? (401, MockOpenRouter.Utf8("""{"error":{"message":"bad key"}}"""))
            : (200, MockOpenRouter.Utf8("""{"text":"backup"}"""));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        // Too long to be raced: the backup is asked because the primary failed.
        var (text, pipeline) = await Run(new TranscriptionLatency(minimumDelay: 20, maximumDelay: 20), seconds: 12);
        Assert.Equal("backup", text);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5)); // didn't wait for the 20 s delay
        Assert.Equal(1, pipeline.BackupChunkCount());
    }

    [Fact]
    public async Task FastPrimaryNeverAsksTheBackup()
    {
        var models = new List<string>();
        MockOpenRouter.Handler = (_, body) =>
        {
            lock (models) models.Add(Model(body));
            return (200, MockOpenRouter.Utf8("""{"text":"primary"}"""));
        };
        var latency = new TranscriptionLatency(minimumDelay: 5, maximumDelay: 5);
        // Longer than `RaceSeconds`, so the backup is only asked once the primary is late.
        var (text, pipeline) = await Run(latency, seconds: TranscriptionPipeline.RaceSeconds + 2);
        Assert.Equal("primary", text);
        Assert.Equal(["primary"], models);
        Assert.Equal(1, latency.Samples);
        Assert.Equal(0, pipeline.BackupChunkCount());
        Assert.False(pipeline.LastChunkUsedBackup);
    }
}

public class LivePreviewTextTests
{
    [Fact]
    public void KeepsTheEndOnOneLine()
    {
        Assert.Equal("hello there", LivePreviewText.Tail("hello\nthere"));
        Assert.Equal("…jumps over the lazy dog", LivePreviewText.Tail("the quick brown fox jumps over the lazy dog", limit: 26));
        var chinese = string.Concat(Enumerable.Repeat("我们今天讨论一下", 10));
        Assert.Equal("…" + chinese[^60..], LivePreviewText.Tail(chinese));
        Assert.Equal("…👍👍", LivePreviewText.Tail("👍👍👍👍", limit: 2)); // emoji stay whole
    }
}
