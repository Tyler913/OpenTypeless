using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>
/// How a provider's answers are read and how it's waited for: the shared cases, and what the client and the pipeline do
/// with a server that limits them, breaks off, sends a null error or can't be connected to.
/// </summary>
[Collection("MockServer")]
public class NetworkTests
{
    /// <summary>testdata/network-cases.json, shared with the macOS tests.</summary>
    private static JsonObject Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "network-cases.json")))!.AsObject();

    private static double? Number(JsonNode? node) => node is null ? null : (double)node;

    // MARK: Shared cases

    [Fact]
    public async Task LinesEndOnlyAtLineFeedsAndReturns()
    {
        // What the clean-up's stream is read with.
        foreach (var node in Cases()["lines"]!.AsArray())
        {
            using var reader = new StreamReader(new MemoryStream(Encoding.UTF8.GetBytes((string)node!["text"]!)), Encoding.UTF8);
            var lines = new List<string>();
            while (await reader.ReadLineAsync() is { } line) lines.Add(line);
            Assert.Equal(node["lines"]!.AsArray().Select(n => (string)n!).ToList(), lines);
        }
    }

    [Fact]
    public void AnErrorBodyIsCutAtAWholeCharacter()
    {
        foreach (var node in Cases()["errorText"]!.AsArray())
        {
            Assert.Equal((string?)node!["prefix"], ApiClient.Utf8Prefix(Encoding.UTF8.GetBytes((string)node["text"]!), (int)node["limit"]!));
        }
        // 300 bytes end inside a character here: the message was "unknown error".
        var body = Encoding.UTF8.GetBytes("x" + new string('服', 200));
        Assert.Equal("x" + new string('服', 99), ApiClient.ErrorMessage(body));
        Assert.Null(ApiClient.Utf8Prefix(new byte[] { 0xFF, 0xFE, 0x41 }, 300));
        Assert.Null(ApiClient.Utf8Prefix(new byte[] { 0x80, 0x80, 0x80, 0x80, 0x80, 0x80 }, 5));
    }

    [Fact]
    public void ANullErrorIsNone()
    {
        foreach (var node in Cases()["carriesError"]!.AsArray())
        {
            Assert.True(ApiClient.CarriesError(node!["body"]!.AsObject()) == (bool)node["error"]!, node.ToJsonString());
        }
    }

    [Fact]
    public void OnlyANamedParameterMakesTheRequestBare()
    {
        foreach (var node in Cases()["namesOptionalParameter"]!.AsArray())
        {
            Assert.True(ApiClient.NamesOptionalParameter((string)node!["message"]!) == (bool)node["names"]!, node.ToJsonString());
        }
    }

    [Fact]
    public void RetryAfterAsTheSharedCasesSay()
    {
        var cases = Cases();
        var now = DateTimeOffset.ParseExact((string)cases["retryAfterNow"]!, "r", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
        foreach (var node in cases["retryAfter"]!.AsArray())
        {
            Assert.True(RetryAfterHeader.Seconds((string?)node!["header"], now) == Number(node["seconds"]), node.ToJsonString());
        }
    }

    [Fact]
    public void WaitsAsTheSharedCasesSay()
    {
        foreach (var node in Cases()["retryWait"]!.AsArray())
        {
            var wait = RetryPolicy.Wait((double)node!["backoff"]!, Number(node["retryAfter"]), (double)node["waited"]!, (double)node["longest"]!);
            Assert.True(wait == Number(node["wait"]), node.ToJsonString());
        }
        foreach (var node in Cases()["heldBack"]!.AsArray())
        {
            var error = ApiException.Http((int)node!["status"]!, "", Number(node["retryAfter"]));
            Assert.True(RateLimitCooldown.Seconds(error, (double)node["backoff"]!) == Number(node["seconds"]), node.ToJsonString());
        }
        Assert.Null(RateLimitCooldown.Seconds(ApiException.TimedOut(3), 1));
    }

    [Fact]
    public void WhatFollowsAnAttemptAsTheSharedCasesSay()
    {
        foreach (var node in Cases()["retryNext"]!.AsArray())
        {
            var status = (int)node!["status"]!;
            var error = status == 0 ? ApiException.Network("The network connection was lost.")
                : ApiException.Http(status, "", Number(node["retryAfter"]));
            var policy = (bool)node["patient"]! ? FileTranscription.RetryPolicy : new RetryPolicy();
            var next = policy.Next(error, (int)node["attempt"]!, (int)node["counted"]!, (double)node["waited"]!);
            RetryPolicy.Step? expected = node["next"] is { } step
                ? new RetryPolicy.Step((double)step["wait"]!, (int)step["counted"]!, (double)step["waited"]!) : null;
            Assert.True(next == expected, node.ToJsonString());
        }
    }

    [Fact]
    public void AnEmptyAccountIsNoRateLimit()
    {
        foreach (var node in Cases()["classified"]!.AsArray())
        {
            var body = MockOpenRouter.Utf8(node!["body"]!.ToJsonString());
            Assert.True(ApiClient.HttpStatus((int)node["status"]!, body) == (int)node["as"]!, node.ToJsonString());
        }
    }

    [Fact]
    public void TranscriptionTimeoutsAsTheSharedCasesSay()
    {
        foreach (var node in Cases()["transcriptionTimeout"]!.AsArray())
        {
            var seconds = ApiClient.TranscriptionTimeout((double)node!["audio"]!, (int)node["attempt"]!, (int)node["maxAttempts"]!, (bool)node["local"]!);
            Assert.True(seconds.Equals((double)node["seconds"]!), node.ToJsonString());
        }
        static bool MayBeLocal(ProviderId id, string url) => new ApiClient(new ProviderEndpoint(id, new Uri(url), "")).MayBeLocal;
        Assert.True(MayBeLocal(ProviderId.Custom, "https://whisper.example.com/v1"));
        Assert.True(MayBeLocal(ProviderId.Ollama, "http://192.168.1.20:11434/v1"));
        Assert.True(MayBeLocal(ProviderId.OpenAI, "http://localhost:9000/v1"));
        Assert.False(MayBeLocal(ProviderId.Groq, ProviderId.Groq.DefaultBaseUrl()));
    }

    [Fact]
    public async Task ACooldownEndsAndNeverShortens()
    {
        var now = 100.0;
        var cooldown = new RateLimitCooldown(() => now);
        var limited = ApiException.Http(429, "slow down", 10);
        cooldown.Note("a", limited, 1);
        cooldown.Note("a", ApiException.Http(429, "", 2), 1);
        // A limit that doesn't say when it ends: a file waits half a minute, but holds a dictation back for less than that waits.
        cooldown.Note("file", ApiException.Http(429, ""), 30);
        Assert.Equal(8, cooldown.Remaining("file")!.Value.Seconds);
        Assert.Equal(10, cooldown.Remaining("a")!.Value.Seconds);
        Assert.Equal(limited, cooldown.Remaining("a")!.Value.Error);
        // Another model, or key, isn't held back.
        Assert.Null(cooldown.Remaining("b"));
        // More than is waited: the provider's own error at once, asking for too long to be tried again.
        Assert.Equal(limited, await Assert.ThrowsAsync<ApiException>(() => cooldown.WaitOut("a", 5, CancellationToken.None)));
        now = 110;
        Assert.Null(cooldown.Remaining("a"));
        await cooldown.WaitOut("a", 5, CancellationToken.None);
    }

    // MARK: Rate limits

    /// <summary>A client of the fake server, with a cool-down no other test sees.</summary>
    private static ApiClient LimitedClient(RateLimitCooldown? cooldown = null) =>
        new(ProviderEndpoint.OpenRouter("test"), MockOpenRouter.Client(), cooldown ?? new RateLimitCooldown());

    private static short[] Tone(double seconds) =>
        Enumerable.Range(0, AudioFormat.SampleCount(seconds)).Select(i => (short)(6000 * Math.Sin(i * 0.2))).ToArray();

    private static readonly byte[] Limited = MockOpenRouter.Utf8("""{"error":{"message":"Rate limit reached"}}""");

    /// <summary>Answers every request with <paramref name="answer"/>, by its number from 1, while <paramref name="test"/> runs.</summary>
    private static async Task<int> Serving(Func<int, (int, byte[])> answer, string? retryAfter, Func<Task> test)
    {
        var calls = 0;
        MockOpenRouter.Handler = (_, _) => answer(Interlocked.Increment(ref calls));
        MockOpenRouter.RetryAfter = status => status == 429 ? retryAfter : null;
        try
        {
            await test();
        }
        finally
        {
            MockOpenRouter.RetryAfter = null;
        }
        return calls;
    }

    [Fact]
    public async Task ARateLimitIsWaitedOutAsLongAsItSays()
    {
        var clock = Stopwatch.StartNew();
        var calls = await Serving(n => n == 1 ? (429, Limited) : (200, MockOpenRouter.Utf8("""{"text":"ok"}""")), "0.4", async () =>
            Assert.Equal("ok", await LimitedClient().TranscribeWithRetry(Tone(1), new TranscriptionOptions("m"), new RetryPolicy(3, 0.01))));
        Assert.Equal(2, calls);
        Assert.True(clock.Elapsed.TotalSeconds >= 0.35);
    }

    [Fact]
    public async Task ALongRateLimitIsNotAskedAgain()
    {
        var client = LimitedClient();
        var calls = await Serving(_ => (429, Limited), "300", async () =>
        {
            var pipeline = new TranscriptionPipeline(client, new TranscriptionOptions("m"), policy: new RetryPolicy(4, 0.01), speculate: false);
            pipeline.Append(Tone(3));
            await Assert.ThrowsAsync<PipelineFailure>(() => pipeline.Finish());
            // Nor is the next dictation's.
            await Assert.ThrowsAsync<ApiException>(() => client.TranscribeWithRetry(Tone(1), new TranscriptionOptions("m")));
        });
        // One upload: neither the retries nor the last round sends the audio into the limit again.
        Assert.Equal(1, calls);
        Assert.True(client.IsHeldBack(new TranscriptionOptions("m")));
        Assert.False(client.IsHeldBack(new TranscriptionOptions("other")));
    }

    [Fact]
    public async Task ARateLimitedChunkGetsOneMoreAttemptInTheLastRound()
    {
        var calls = await Serving(_ => (429, Limited), null, async () =>
        {
            var pipeline = new TranscriptionPipeline(LimitedClient(), new TranscriptionOptions("m"), policy: new RetryPolicy(4, 0.01), speculate: false);
            pipeline.Append(Tone(3));
            await Assert.ThrowsAsync<PipelineFailure>(() => pipeline.Finish());
        });
        Assert.Equal(5, calls);
    }

    [Fact]
    public async Task TheEndOfACooldownIsWaitedForNotCountedUp()
    {
        // The clock stands still, as Windows' does for some 15 ms at a time, with less than a millisecond of the wait left on it.
        var now = 100.0;
        var cooldown = new RateLimitCooldown(() => Volatile.Read(ref now));
        cooldown.Note("a", ApiException.Http(429, "slow down", 0.0009), 1);
        var wait = cooldown.WaitOut("a", 5, CancellationToken.None);
        await Task.Delay(50);
        Assert.False(wait.IsCompleted);
        Volatile.Write(ref now, 101);
        await wait;
    }

    /// <summary>A dictation would have given up after four attempts; a file keeps asking until its waiting is used up.</summary>
    [Fact]
    public async Task AFileWaitsARateLimitOut()
    {
        static TranscriptionPipeline Patient(double longestWait) =>
            new(LimitedClient(), new TranscriptionOptions("m"),
                policy: new RetryPolicy(BaseDelay: 0.01, LongestWait: longestWait, WaitsOutLimits: true), speculate: false);
        var calls = await Serving(n => n <= 6 ? (429, Limited) : (200, MockOpenRouter.Utf8("""{"text":"ok"}""")), null, async () =>
        {
            var pipeline = Patient(10);
            pipeline.Append(Tone(3));
            Assert.Equal("ok", await pipeline.Finish());
        });
        Assert.Equal(7, calls);

        // Once it is used up the chunk counts as kept out, and the file stops there.
        calls = await Serving(_ => (429, Limited), null, async () =>
        {
            var pipeline = Patient(0.05);
            pipeline.Append(Tone(3));
            await Assert.ThrowsAsync<PipelineFailure>(() => pipeline.Finish());
            Assert.Equal(1, pipeline.ChunkCounts().Limited);
            Assert.True(FileTranscription.ShouldGiveUp(pipeline.ChunkCounts()));
        });
        Assert.InRange(calls, 2, 9);
    }

    [Fact]
    public async Task TheTimeARateLimitTookIsNotTheProvidersSpeed()
    {
        var latency = new TranscriptionLatency();
        await Serving(n => n == 1 ? (429, Limited) : (200, MockOpenRouter.Utf8("""{"text":"ok"}""")), "0.2", async () =>
        {
            foreach (var timed in new[] { 0, 1 })
            {
                var pipeline = new TranscriptionPipeline(LimitedClient(), new TranscriptionOptions("m"), policy: new RetryPolicy(3, 0.01),
                                                         latency: latency, speculate: false);
                pipeline.Append(Tone(2));
                Assert.Equal("ok", await pipeline.Finish());
                Assert.Equal(timed, latency.Samples);
            }
        });
    }

    [Fact]
    public async Task NothingIsSentAheadWhileHeldBack()
    {
        var now = 100.0;
        var cooldown = new RateLimitCooldown(() => Volatile.Read(ref now));
        var client = LimitedClient(cooldown);
        cooldown.Note(RateLimitCooldown.Key(client.Endpoint, "m"), ApiException.Http(429, "", 10), 1);
        var calls = await Serving(_ => (200, MockOpenRouter.Utf8("""{"text":"ok"}""")), null, async () =>
        {
            var pipeline = new TranscriptionPipeline(client, new TranscriptionOptions("m"));
            pipeline.Append(Tone(2).Concat(new short[AudioFormat.SampleCount(0.5)]).ToArray());
            Assert.False(pipeline.EndsInCoveredPause);
            // The limit has passed and the pause is still on.
            Volatile.Write(ref now, 111);
            pipeline.Append(new short[AudioFormat.SampleCount(0.1)]);
            Assert.True(pipeline.EndsInCoveredPause);
            Assert.Equal("ok", await pipeline.Finish());
            Assert.True(pipeline.TailWasSpeculative);
        });
        Assert.Equal(1, calls);
    }

    // MARK: Answers

    private static string Delta(string text) => "data: " + new JsonObject
    {
        ["error"] = null,
        ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject { ["content"] = text } }),
    }.ToJsonString() + "\n\n";

    private const string Done = "data: [DONE]\n\n";

    [Fact]
    public async Task ANullErrorInAGoodAnswerIsNone()
    {
        var client = LimitedClient();
        MockOpenRouter.Handler = (_, _) => (200, MockOpenRouter.Utf8("""{"text":"hi","error":null,"err_code":null}"""));
        Assert.Equal("hi", await client.Transcribe([], new TranscriptionOptions("m"), 5));
        MockOpenRouter.Handler = (_, _) => (200, MockOpenRouter.Utf8(Delta("ok") + Done));
        Assert.Equal("ok", (await client.Polish("x", new PolishOptions("m"))).Text);
    }

    [Fact]
    public async Task ALineSeparatorInAnAnswerStays()
    {
        const string stream = "data: {\"choices\":[{\"delta\":{\"content\":\"one\u2028two \"}}]}\r\n\r\n"
                              + "data: {\"choices\":[{\"delta\":{\"content\":\"three\u0085four\"}}]}\r\n\r\ndata: [DONE]\r\n\r\n";
        MockOpenRouter.Handler = (_, _) => (200, MockOpenRouter.Utf8(stream));
        // A mode's answer comes as it is, with nothing tidied.
        var result = await LimitedClient().Polish("x", new PolishOptions("m", CustomInstruction: "as it is"));
        Assert.Equal("one\u2028two three\u0085four", result.Text);
    }

    [Fact]
    public async Task ARefusalThatNamesNoParameterKeepsTheFullRequest()
    {
        var bodies = new List<JsonNode>();
        var answer = (Status: 400, Text: """{"error":{"message":"Provider returned error","metadata":{"raw":"{\"message\":\"context too long\"}"}}}""");
        MockOpenRouter.Handler = (_, body) =>
        {
            bodies.Add(JsonNode.Parse(body)!);
            return (answer.Status, MockOpenRouter.Utf8(answer.Text));
        };
        var client = LimitedClient();
        var options = new PolishOptions("refuses-once");
        await Assert.ThrowsAsync<ApiException>(() => client.Polish("x", options));
        Assert.Single(bodies);
        // A parameter is named, but the bare request fails too: it wasn't the trouble, and the model isn't marked.
        answer = (400, """{"error":{"message":"temperature out of range"}}""");
        await Assert.ThrowsAsync<ApiException>(() => client.Polish("x", options));
        Assert.Equal(3, bodies.Count);
        Assert.Null(bodies[2]["temperature"]);
        answer = (200, Delta("ok") + Done);
        Assert.Equal("ok", (await client.Polish("x", options)).Text);
        Assert.Equal(4, bodies.Count);
        Assert.NotNull(bodies[3]["temperature"]);
    }

    [Fact]
    public async Task AStreamThatBreaksOffIsAskedForOnceMore()
    {
        var part = Delta("half");
        var whole = Delta("the whole") + Done;
        var answers = new Queue<(int Status, string Text)>([(200, part), (200, whole)]);
        var calls = 0;
        MockOpenRouter.Handler = (_, _) =>
        {
            calls++;
            var (status, text) = answers.Count == 0 ? (200, part) : answers.Dequeue();
            return (status, MockOpenRouter.Utf8(text));
        };
        var client = LimitedClient();
        var options = new PolishOptions("breaks-off");
        var result = await client.Polish("x", options);
        Assert.Equal("the whole", result.Text);
        Assert.False(result.Truncated);
        Assert.Equal(2, calls);
        // The second try fails: what came first is returned, cut off, as without it.
        answers.Enqueue((200, part));
        answers.Enqueue((503, "{}"));
        Assert.True((await client.Polish("x", options)).Truncated);
        Assert.Equal(4, calls);
        // A server that never says it has finished: asked twice once, then once each time, until it does say.
        Assert.True((await client.Polish("x", options)).Truncated);
        Assert.Equal(6, calls);
        Assert.True((await client.Polish("x", options)).Truncated);
        Assert.Equal(7, calls);
        answers.Enqueue((200, whole));
        answers.Enqueue((200, part));
        answers.Enqueue((200, whole));
        Assert.False((await client.Polish("x", options)).Truncated);
        Assert.False((await client.Polish("x", options)).Truncated);
        Assert.Equal(10, calls);
    }

    // MARK: Connections

    /// <summary>The app's own handler, with a server that takes forever to connect to.</summary>
    private static HttpClient Unconnectable()
    {
        var handler = ApiClient.NewHandler(2);
        handler.ConnectTimeout = TimeSpan.FromSeconds(0.2);
        handler.ConnectCallback = async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException("never connects");
        };
        return new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    [Fact]
    public async Task AConnectTimeoutIsANetworkErrorAndACancelACancel()
    {
        Assert.Equal(ApiErrorKind.Network, ApiException.From(new TaskCanceledException("", new TimeoutException())).Kind);
        Assert.True(ApiException.From(new TaskCanceledException("", new TaskCanceledException("", new TimeoutException()))).IsCancelled);
        Assert.True(ApiException.From(new OperationCanceledException()).IsCancelled);

        using var http = Unconnectable();
        var client = new ApiClient(ProviderEndpoint.OpenRouter("k"), http, new RateLimitCooldown());
        var attempts = 0;
        var error = await Assert.ThrowsAsync<ApiException>(() => client.TranscribeWithRetry(
            [1, 2, 3], new TranscriptionOptions("m"), new RetryPolicy(2, 0.01), onRetry: (_, _) => attempts++));
        Assert.Equal(ApiErrorKind.Network, error.Kind);
        Assert.True(error.IsRetryable);
        Assert.Equal(1, attempts);
        // The clean-up's idle timer doesn't take it for a stalled stream.
        var thrown = await Assert.ThrowsAnyAsync<Exception>(() => client.Polish("x", new PolishOptions("m")));
        Assert.Equal(ApiErrorKind.Network, ApiException.From(thrown).Kind);

        using var cancel = new CancellationTokenSource(50);
        var cancelled = await Assert.ThrowsAnyAsync<Exception>(() => client.TranscribeWithRetry(
            [1, 2, 3], new TranscriptionOptions("m"), cancellationToken: cancel.Token));
        Assert.True(ApiException.From(cancelled).IsCancelled);
    }

    [Fact]
    public async Task AFailedOrForgottenWarmUpIsDoneAgain()
    {
        MockOpenRouter.Handler = (_, _) => throw new HttpRequestException("no network");
        var preconnector = new Preconnector(minimumInterval: 20, clock: () => 100);
        await Task.WhenAll(preconnector.Warm([LimitedClient()]));
        // It failed, so the next key down tries again at once.
        MockOpenRouter.Handler = (_, _) => (404, []);
        var second = preconnector.Warm([LimitedClient()]);
        Assert.Single(second);
        await Task.WhenAll(second);
        Assert.Empty(preconnector.Warm([LimitedClient()]));
        // The network changed.
        preconnector.Forget();
        var third = preconnector.Warm([LimitedClient()]);
        Assert.Single(third);
        await Task.WhenAll(third);
    }
}
