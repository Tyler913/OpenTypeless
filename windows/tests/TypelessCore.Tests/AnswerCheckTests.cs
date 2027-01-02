using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>Which answers of a speech model are believed (<see cref="AnswerCheck"/>), and what the pipeline does about the others.</summary>
[Collection("MockServer")]
public class AnswerCheckTests
{
    /// <summary>testdata/answer-check-cases.json, shared with the macOS tests so both apps agree.</summary>
    private static JsonArray Cases(string name, [CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "answer-check-cases.json")))![name]!.AsArray();

    [Fact]
    public void InventionsMatchSharedCases()
    {
        foreach (var item in Cases("inventions"))
        {
            var text = (string)item!["text"]!;
            Assert.True((bool)item["expected"]! == AnswerCheck.IsKnownInvention(text), text);
        }
    }

    [Fact]
    public void AnswersMatchSharedCases()
    {
        foreach (var item in Cases("answers"))
        {
            var name = (string)item!["name"]!;
            var hints = item["hints"]!.AsArray().Select(hint => (string)hint!).ToList();
            var evidence = new AnswerCheck.Evidence((double)item["speechSeconds"]!, (double)item["possibleSeconds"]!);
            var first = AnswerCheck.WithoutInvention((string)item["answer"]!, evidence);
            Assert.True((string)item["first"]! == first, $"{name}: {first}");
            var doubt = AnswerCheck.DoubtOf(first, hints, evidence);
            AnswerCheck.Doubt? expected = (string?)item["doubt"] switch
            {
                "blank" => AnswerCheck.Doubt.Blank,
                "hintEcho" => AnswerCheck.Doubt.HintEcho,
                _ => null,
            };
            Assert.True(expected == doubt, $"{name}: {doubt}");
            if (doubt is { } reason && item["second"] is { } second)
            {
                Assert.True((bool)item["takesSecond"]! == AnswerCheck.TakesSecond((string)second!, first, reason, evidence), name);
            }
        }
    }

    [Fact]
    public void AudioMatchesSharedCases()
    {
        foreach (var item in Cases("audio"))
        {
            var evidence = AnswerCheck.EvidenceIn(LatencyTests.Signal(item!["segments"]!));
            Assert.True(Math.Abs(evidence.SpeechSeconds - (double)item["speechSeconds"]!) < 0.031, $"{item["name"]}: {evidence}");
            Assert.True(Math.Abs(evidence.PossibleSeconds - (double)item["possibleSeconds"]!) < 0.031, $"{item["name"]}: {evidence}");
        }
    }

    // MARK: - In the pipeline

    /// <summary>The requests the fake server got: the model and the prompt of each.</summary>
    private sealed class Requests
    {
        private readonly List<(string Model, string? Prompt)> _items = new();

        public List<(string Model, string? Prompt)> All
        {
            get
            {
                lock (_items) return _items.ToList();
            }
        }

        /// <summary>Notes the request in <paramref name="body"/> and returns its number, from 1.</summary>
        public (int Number, string Model, string? Prompt) Add(byte[] body)
        {
            var json = JsonNode.Parse(body)!;
            var prompt = (string?)json["provider"]?["options"]?["openai"]?["prompt"];
            var model = (string)json["model"]!;
            lock (_items)
            {
                _items.Add((model, prompt));
                return (_items.Count, model, prompt);
            }
        }
    }

    private static (int Status, byte[] Body) Answer(string text) =>
        (200, MockOpenRouter.Utf8(new JsonObject { ["text"] = text, ["usage"] = new JsonObject { ["seconds"] = 2 } }.ToJsonString()));

    private static TranscriptionPipeline Pipeline(string model = "m", string[]? vocabulary = null, bool backup = false, bool speculate = false,
                                                  Chunker.Config? chunks = null)
    {
        var client = new ApiClient(ProviderEndpoint.OpenRouter("test"), MockOpenRouter.Client());
        return new TranscriptionPipeline(client, new TranscriptionOptions(model, Vocabulary: vocabulary), chunks,
                                         new RetryPolicy(MaxAttempts: 2, BaseDelay: 0.01),
                                         backup: backup ? new TranscriptionRoute(client, new TranscriptionOptions("backup")) : null,
                                         speculate: speculate);
    }

    private static JsonObject Segment(string kind, double seconds, double amplitude = 0) =>
        new() { ["kind"] = kind, ["seconds"] = seconds, ["amplitude"] = amplitude };

    private static short[] Tone(double seconds) =>
        LatencyTests.Signal(new JsonArray(Segment("silence", 0.5), Segment("tone", seconds, 6000), Segment("silence", 0.5)));

    [Fact]
    public async Task ABlankAnswerToSpeechIsAskedForAgain()
    {
        var requests = new Requests();
        MockOpenRouter.Delay = null;
        MockOpenRouter.Handler = (_, body) => Answer(requests.Add(body).Number == 1 ? "" : "hello");
        var pipeline = Pipeline();
        pipeline.Append(Tone(2));
        Assert.Equal("hello", await pipeline.Finish());
        Assert.Equal(2, requests.All.Count);
        // Both were billed.
        Assert.Equal(2, pipeline.Usages().Count);
    }

    [Fact]
    public async Task ABlankAnswerIsAskedOfTheBackup()
    {
        var requests = new Requests();
        // The backup races the main route at the end: held back, so the main one's blank answer comes first.
        MockOpenRouter.Delay = body => Encoding.UTF8.GetString(body).Contains("\"backup\"") ? 0.3 : 0;
        MockOpenRouter.Handler = (_, body) => Answer(requests.Add(body).Model == "backup" ? "hello" : " ");
        try
        {
            var pipeline = Pipeline(backup: true);
            pipeline.Append(Tone(2));
            Assert.Equal("hello", await pipeline.Finish());
            Assert.Single(requests.All, request => request.Model == "m");
            Assert.Single(pipeline.Usages());
            Assert.Single(pipeline.BackupUsages());
            Assert.Equal(1, pipeline.BackupChunkCount());
            Assert.True(pipeline.LastChunkUsedBackup);
        }
        finally
        {
            MockOpenRouter.Delay = null;
        }
    }

    [Fact]
    public async Task ASecondBlankIsAccepted()
    {
        var requests = new Requests();
        MockOpenRouter.Delay = null;
        MockOpenRouter.Handler = (_, body) =>
        {
            requests.Add(body);
            return Answer("");
        };
        var pipeline = Pipeline();
        pipeline.Append(Tone(2));
        Assert.Equal("", await pipeline.Finish());
        Assert.Equal(2, requests.All.Count);
    }

    [Fact]
    public async Task AFailedSecondRequestLeavesTheFirstAnswer()
    {
        var requests = new Requests();
        MockOpenRouter.Delay = null;
        MockOpenRouter.Handler = (_, body) => requests.Add(body).Number == 1 ? Answer("") : (500, MockOpenRouter.Utf8("{}"));
        var pipeline = Pipeline();
        pipeline.Append(Tone(2));
        Assert.Equal("", await pipeline.Finish());
        Assert.Equal(2, requests.All.Count);
    }

    [Fact]
    public async Task ABlankAnswerToAShortSoundIsBelieved()
    {
        var requests = new Requests();
        MockOpenRouter.Delay = null;
        MockOpenRouter.Handler = (_, body) =>
        {
            requests.Add(body);
            return Answer("");
        };
        var pipeline = Pipeline();
        pipeline.Append(Tone(0.4));
        Assert.Equal("", await pipeline.Finish());
        Assert.Single(requests.All);
    }

    [Fact]
    public async Task TheVocabularyReadBackIsAskedForWithoutIt()
    {
        var requests = new Requests();
        MockOpenRouter.Delay = null;
        MockOpenRouter.Handler = (_, body) => Answer(requests.Add(body).Prompt ?? "We ship it on Monday morning.");
        var pipeline = Pipeline("openai/whisper-1", ["Kwazara", "Zorblax", "Quillon", "Vextor"]);
        pipeline.Append(Tone(2));
        Assert.Equal("We ship it on Monday morning.", await pipeline.Finish());
        Assert.Equal(new string?[] { "Kwazara, Zorblax, Quillon, Vextor", null }, requests.All.Select(request => request.Prompt));
    }

    [Fact]
    public async Task AVideosSignOffOnAKnockIsDropped()
    {
        var requests = new Requests();
        MockOpenRouter.Delay = null;
        MockOpenRouter.Handler = (_, body) =>
        {
            requests.Add(body);
            return Answer("Thanks for watching!");
        };
        var knock = Pipeline();
        knock.Append(Tone(0.12));
        Assert.Equal("", await knock.Finish());
        Assert.Single(requests.All);
        var said = Pipeline();
        said.Append(Tone(1.2));
        Assert.Equal("Thanks for watching!", await said.Finish());
    }

    [Fact]
    public async Task ABlankTailSentAheadIsOnlyAskedForAgainAtTheEnd()
    {
        var requests = new Requests();
        MockOpenRouter.Delay = null;
        MockOpenRouter.Handler = (_, body) => Answer(requests.Add(body).Number <= 2 ? "" : "hello");
        var pipeline = Pipeline(speculate: true);
        async Task WaitFor(int count)
        {
            for (var i = 0; i < 200 && requests.All.Count < count; i++) await Task.Delay(10);
            await Task.Delay(100);
        }
        pipeline.Append(Tone(2));
        await WaitFor(1);
        Assert.Single(requests.All);
        // The speaker goes on: what was asked ahead is dropped, and never asked for again.
        pipeline.Append(Tone(1));
        await WaitFor(2);
        Assert.Equal(2, requests.All.Count);
        Assert.Equal("hello", await pipeline.Finish());
        Assert.Equal(3, requests.All.Count);
        Assert.True(pipeline.TailWasSpeculative);
    }

    [Fact]
    public async Task EvenNoiseInTheMiddleIsNotSent()
    {
        var requests = new Requests();
        MockOpenRouter.Delay = null;
        MockOpenRouter.Handler = (_, body) => Answer(requests.Add(body).Number.ToString());
        var chunks = new Chunker.Config(MinSeconds: 5, MaxSeconds: 10);
        var pipeline = Pipeline(chunks: chunks);
        pipeline.Append(LatencyTests.Signal(new JsonArray(Segment("tone", 5, 6000), Segment("noise", 40, 284), Segment("tone", 5, 6000))));
        await pipeline.Finish();
        // Only the chunks with speech in them.
        Assert.Equal(2, requests.All.Count);
        Assert.True(pipeline.ChunkTimes().Count > 3);
        // All there is: the model decides.
        var only = Pipeline(chunks: chunks);
        only.Append(LatencyTests.Signal(new JsonArray(Segment("noise", 4, 284))));
        await only.Finish();
        Assert.Equal(3, requests.All.Count);
    }
}
