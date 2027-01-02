using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>
/// Models their maker shuts down: the shared cases (testdata/model-retirement-cases.json), and what becomes of a request
/// for one.
/// </summary>
[Collection("MockServer")]
public class ModelRetirementTests
{
    private static JsonArray Cases(string section, [CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata",
                                                     "model-retirement-cases.json")))![section]!.AsArray();

    private static Dictionary<string, string> Days(JsonNode? node) => node!.AsObject().ToDictionary(d => d.Key, d => (string)d.Value!);

    [Fact]
    public void ExpirationsAsTheSharedCasesSay()
    {
        foreach (var item in Cases("expirations"))
        {
            var days = ModelRetirement.Expirations(Encoding.UTF8.GetBytes(item!["body"]!.ToJsonString()));
            Assert.Equal(Days(item["days"]), days);
        }
        Assert.Empty(ModelRetirement.Expirations(Encoding.UTF8.GetBytes("not json")));
    }

    [Fact]
    public void NoticesAsTheSharedCasesSay()
    {
        foreach (var item in Cases("notices"))
        {
            var notices = ModelRetirement.Notices(item!["models"]!.AsArray().Select(m => (string)m!), Days(item["expirations"]), (string)item["today"]!);
            Assert.Equal(item["notices"]!.AsArray().Select(n => (string)n!).ToList(), notices.Select(n => n.Text).ToList());
        }
    }

    [Fact]
    public void MissingModelsAsTheSharedCasesSay()
    {
        foreach (var item in Cases("missing"))
        {
            var (status, message, missing) = ((int)item!["status"]!, (string)item["message"]!, (bool)item["missing"]!);
            var error = ApiException.Http(status, message);
            Assert.True(error.IsModelMissing == missing, item.ToJsonString());
            if (!missing) continue;
            Assert.False(error.IsRetryable, message);
            Assert.True(error.RefusesEveryRequest, message);
            // The status stays in the message, which History keeps and the diagnostics reduce to it.
            Assert.Equal($"http {status}", Diagnostics.ErrorKind(error.Message));
            Assert.EndsWith(message, error.Message, StringComparison.Ordinal);
            Assert.False(error.Message.StartsWith("HTTP", StringComparison.Ordinal), message);
        }
    }

    [Fact]
    public void APriceListKeepsItsExpirations()
    {
        var catalog = new PriceCatalog(new DateTimeOffset(2026, 9, 28, 12, 0, 0, TimeSpan.Zero), new Dictionary<string, ModelPrice>(),
                                       new Dictionary<string, string> { ["a/b"] = "2027-05-07" });
        Assert.Equal("2027-05-07", PriceCatalog.FromJson(catalog.ToJson())!.Expirations["a/b"]);
        // One an earlier version kept.
        var old = PriceCatalog.FromJson("""{"fetchedAt":"2026-09-21T14:13:20Z","models":{"a/b":{"inputPerMillion":1}}}""")!;
        Assert.Single(old.Models);
        Assert.Empty(old.Expirations);
    }

    [Theory]
    [InlineData(404, "No endpoints found for gone-thinking.")]
    [InlineData(400, "gone-thinking is not a valid model ID")]
    public async Task AModelThatIsGoneIsAskedForOnceAndTheBackupTakesOver(int status, string refusal)
    {
        var asked = new System.Collections.Concurrent.ConcurrentQueue<string>();
        MockOpenRouter.Handler = (request, body) =>
        {
            var model = (string?)JsonNode.Parse(body)!["model"] ?? "";
            asked.Enqueue(model);
            if (model.StartsWith("gone", StringComparison.Ordinal)) return (status, MockOpenRouter.Utf8("{\"error\":{\"message\":\"" + refusal + "\"}}"));
            return request.RequestUri!.AbsolutePath.EndsWith("/chat/completions", StringComparison.Ordinal)
                ? (200, MockOpenRouter.Utf8("data: {\"choices\":[{\"delta\":{\"content\":\"ok\"}}]}\n\ndata: [DONE]\n\n"))
                : (200, MockOpenRouter.Utf8("""{"text":"ok"}"""));
        };
        var client = new ApiClient(ProviderEndpoint.OpenRouter("test"), MockOpenRouter.Client(), new RateLimitCooldown());
        var tone = Enumerable.Range(0, AudioFormat.SampleCount(3)).Select(i => (short)(6000 * Math.Sin(i * 0.2))).ToArray();
        var alone = new TranscriptionPipeline(client, new TranscriptionOptions("gone-thinking"), policy: new RetryPolicy(4, 0.01), speculate: false);
        alone.Append(tone);
        await Assert.ThrowsAsync<PipelineFailure>(() => alone.Finish());
        Assert.Equal(1, asked.Count(m => m == "gone-thinking"));

        var pipeline = new TranscriptionPipeline(client, new TranscriptionOptions("gone-thinking"), policy: new RetryPolicy(4, 0.01),
                                                 backup: new TranscriptionRoute(client, new TranscriptionOptions("backup")), speculate: false);
        pipeline.Append(tone);
        Assert.Equal("ok", await pipeline.Finish());
        Assert.Equal(1, pipeline.BackupChunkCount());

        // By a name of its own: the pipeline's request may still be on its way.
        var cleaned = await HedgedPolish.Run("x", new PolishRoute(client, new PolishOptions("gone-thinking-2")),
                                             new PolishRoute(client, new PolishOptions("backup")), hedgeDelay: 30);
        Assert.Equal("ok", cleaned.Result.Text);
        Assert.Equal("backup", cleaned.Model);
        // Not sent bare as well, for the "thinking" in its name.
        Assert.Equal(1, asked.Count(m => m == "gone-thinking-2"));
    }

    [Fact]
    public async Task AModelThatIsGoneIsNotSentTheAudioTwiceForItsHints()
    {
        var calls = 0;
        MockOpenRouter.Handler = (_, _) =>
        {
            Interlocked.Increment(ref calls);
            return (400, MockOpenRouter.Utf8("""{"error":{"message":"The model `gpt-4o-transcribe` does not exist"}}"""));
        };
        var client = new ApiClient(ProviderEndpoint.Preset(ProviderId.OpenAI, "test"), MockOpenRouter.Client(), new RateLimitCooldown());
        var options = new TranscriptionOptions("gpt-4o-transcribe", Vocabulary: ["Siobhan"]);
        Assert.Equal(["Siobhan"], client.PromptedTerms(options));
        await Assert.ThrowsAsync<ApiException>(() => client.Transcribe([], options, 5));
        Assert.Equal(1, calls);
    }
}
