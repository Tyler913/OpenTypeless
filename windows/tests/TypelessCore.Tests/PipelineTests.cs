using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>
/// Fake OpenRouter: answers each STT request with the chunk's sample count so ordering can be checked,
/// and injects failures on demand.
/// </summary>
public sealed class MockOpenRouter : HttpMessageHandler
{
    public static Func<HttpRequestMessage, byte[], (int Status, byte[] Body)>? Handler;
    /// <summary>Seconds to hold a response back, without blocking a thread, so other requests aren't held up.</summary>
    public static Func<byte[], double>? Delay;
    /// <summary>A <c>Retry-After</c> for a response with this status; none when unset or null.</summary>
    public static Func<int, string?>? RetryAfter;
    public static readonly object Lock = new();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content == null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        var (status, data) = Handler!(request, body);
        var wait = Delay?.Invoke(body) ?? 0;
        if (wait > 0) await Task.Delay(TimeSpan.FromSeconds(wait), cancellationToken);
        var response = new HttpResponseMessage((HttpStatusCode)status) { Content = new ByteArrayContent(data), RequestMessage = request };
        if (RetryAfter?.Invoke(status) is { } seconds) response.Headers.TryAddWithoutValidation("Retry-After", seconds);
        return response;
    }

    public static HttpClient Client() => new(new MockOpenRouter()) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };

    public static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s);
}

[CollectionDefinition("MockServer", DisableParallelization = true)]
public class MockServerCollection { }

[Collection("MockServer")]
public class PipelineTests
{

    [Fact]
    public async Task OnlyContentDisarmsTheFirstTokenDeadline()
    {
        const string metadata = "data: {\"choices\":[{\"delta\":{\"role\":\"assistant\",\"content\":\"\",\"reasoning\":\"thinking\"}}],\"usage\":{\"prompt_tokens\":12}}\n\n";
        using var metadataHttp = new HttpClient(new FirstTokenHandler(metadata));
        var metadataClient = new ApiClient(ProviderEndpoint.OpenRouter("k"), metadataHttp);
        var error = await Assert.ThrowsAsync<ApiException>(() => metadataClient.Polish("hello", new PolishOptions("m"),
            idleTimeout: 10, totalTimeout: 10, firstTokenTimeout: 1));
        Assert.Equal(ApiException.TimedOut(1), error);

        const string content = "data: {\"choices\":[{\"delta\":{\"content\":\"hello\"}}]}\n\n";
        using var contentHttp = new HttpClient(new FirstTokenHandler(content));
        var contentClient = new ApiClient(ProviderEndpoint.OpenRouter("k"), contentHttp);
        var partials = new List<string>();
        var result = await contentClient.Polish("hello", new PolishOptions("m"), idleTimeout: 10, totalTimeout: 10,
                                               firstTokenTimeout: 1, onPartial: partials.Add);
        Assert.Equal("hello", result.Text);
        Assert.False(result.Truncated);
        Assert.Equal(["hello"], partials);
    }

    // Both streams hold [DONE] back well past the first-token deadline and inside the other limits.
    // No elapsed-time assertions; the timeout kind and completed content prove which timer applied.
    private sealed class FirstTokenHandler(string prelude) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new FirstTokenStream(prelude)) });

        private sealed class FirstTokenStream(string prelude) : Stream
        {
            private int _read;
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => 0; set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                var read = _read++;
                if (read > 1) return 0;
                if (read == 1) await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
                var bytes = Encoding.UTF8.GetBytes(read == 0 ? prelude : "data: [DONE]\n\n");
                bytes.CopyTo(buffer);
                return bytes.Length;
            }
        }
    }

    [Fact]
    public async Task UsageDoesNotCompleteAStreamAndDoneStopsParsing()
    {
        var client = new ApiClient(ProviderEndpoint.OpenRouter("k"), MockOpenRouter.Client());
        const string content = "data: {\"choices\":[{\"delta\":{\"content\":\"partial\"}}]}\n\n";
        const string usage = "data: {\"choices\":[],\"usage\":{\"prompt_tokens\":12,\"completion_tokens\":3}}\n\n";
        foreach (var ending in new[] { "", "data: {\"choices\":[{\"finish_reason\":\"content_filter\"}]}\n\n" })
        {
            MockOpenRouter.Handler = (_, _) => (200, MockOpenRouter.Utf8(content + ending + usage));
            var result = await client.Polish("original", new PolishOptions("m"));
            Assert.Equal("partial", result.Text);
            Assert.True(result.Truncated);
            Assert.Equal(12, result.Usage!.InputTokens);
            Assert.Equal(3, result.Usage.OutputTokens);
            Assert.Equal(PolishFallback.Truncated, Prompts.Fallback("original", result.Text, result.Truncated));
        }
        MockOpenRouter.Handler = (_, _) => (200, MockOpenRouter.Utf8(content + usage + "data: [DONE]\n\ndata: {\"error\":{\"message\":\"too late\"}}\n\n"));
        var complete = await client.Polish("original", new PolishOptions("m"));
        Assert.Equal("partial", complete.Text);
        Assert.False(complete.Truncated);
    }

    private static short[] Speech(double seconds)
    {
        var n = AudioFormat.SampleCount(seconds);
        var output = new short[n];
        for (var i = 0; i < n; i++)
        {
            // Loud tone with a short pause every 7 seconds.
            var t = AudioFormat.Seconds(i);
            output[i] = t % 7 < 0.4 ? (short)0 : (short)(6000 * Math.Sin(i * 0.2));
        }
        return output;
    }

    private static (string Data, short[] Samples) Audio(byte[] body)
    {
        var json = JsonNode.Parse(body)!;
        var data = (string)json["input_audio"]!["data"]!;
        return (data, Wav.DecodeSamples(Convert.FromBase64String(data))!);
    }

    [Fact]
    public async Task LongRecordingSurvivesTransientFailures()
    {
        var attemptsPerChunk = new Dictionary<string, int>();
        MockOpenRouter.Handler = (_, body) =>
        {
            var (key, samples) = Audio(body);
            int attempt;
            lock (MockOpenRouter.Lock)
            {
                attemptsPerChunk[key] = attemptsPerChunk.GetValueOrDefault(key) + 1;
                attempt = attemptsPerChunk[key];
            }
            // Every chunk fails with 503 on its first attempt.
            if (attempt == 1) return (503, MockOpenRouter.Utf8("""{"error":{"message":"upstream timeout"}}"""));
            return (200, MockOpenRouter.Utf8(new JsonObject { ["text"] = $"[{samples.Length}]" }.ToJsonString()));
        };

        var client = new ApiClient(ProviderEndpoint.OpenRouter("test"), MockOpenRouter.Client());
        // Counts every sample and every request, so without trimming and speculative tails (tested on their own).
        var pipeline = new TranscriptionPipeline(client, new TranscriptionOptions("m"), policy: new RetryPolicy(3, 0.01),
                                                 trimSilence: false, speculate: false);
        var audio = Speech(130);
        var block = AudioFormat.SampleCount(0.1);
        for (var i = 0; i < audio.Length; i += block)
        {
            pipeline.Append(audio.AsSpan(i, Math.Min(block, audio.Length - i)));
        }
        var text = await pipeline.Finish();

        // Every chunk's sample count shows up, in order, and they add up to the whole recording.
        var counts = text.Split(']', StringSplitOptions.RemoveEmptyEntries).Select(s => int.Parse(s.TrimStart('[', ' '))).ToList();
        Assert.True(counts.Count >= 5);
        Assert.Equal(audio.Length, counts.Sum());
        Assert.All(attemptsPerChunk.Values, v => Assert.Equal(2, v));
    }

    [Fact]
    public async Task ProgressCountsChunksOnceTheRecordingHasEnded()
    {
        MockOpenRouter.Handler = (_, _) => (200, MockOpenRouter.Utf8("""{"text":"好"}"""));
        var client = new ApiClient(ProviderEndpoint.OpenRouter("test"), MockOpenRouter.Client());
        var pipeline = new TranscriptionPipeline(client, new TranscriptionOptions("m"), policy: new RetryPolicy(2, 0.01));
        pipeline.Append(Speech(40));
        // The tail isn't handed out yet, so the total isn't known.
        Assert.Null(pipeline.TranscriptionProgress());
        await pipeline.Finish();
        var progress = pipeline.TranscriptionProgress();
        Assert.NotNull(progress);
        Assert.True(progress.Value.Total > 1);
        Assert.Equal(progress.Value.Total, progress.Value.Done);
    }

    [Fact]
    public async Task PermanentFailureKeepsPartialText()
    {
        var audio = Speech(40);
        var reference = new Chunker();
        var cut = reference.Append(audio);
        var firstChunkSize = cut.First().Samples.Length;
        var chunkCount = cut.Count + (reference.Finish() == null ? 0 : 1);
        MockOpenRouter.Handler = (_, body) =>
        {
            var (_, samples) = Audio(body);
            if (samples.Length == firstChunkSize) return (200, MockOpenRouter.Utf8("""{"text":"第一段"}"""));
            return (500, MockOpenRouter.Utf8("""{"error":{"message":"down"}}"""));
        };
        var client = new ApiClient(ProviderEndpoint.OpenRouter("test"), MockOpenRouter.Client());
        // Recognises the first chunk by its length, so it's sent untrimmed.
        var pipeline = new TranscriptionPipeline(client, new TranscriptionOptions("m"), policy: new RetryPolicy(2, 0.01), trimSilence: false);
        pipeline.Append(audio);
        var failure = await Assert.ThrowsAsync<PipelineFailure>(() => pipeline.Finish());
        Assert.Equal("第一段", failure.PartialText);
        Assert.True(chunkCount >= 2);
        Assert.Equal(Enumerable.Range(1, chunkCount - 1), failure.FailedChunks);
        // What each of them failed with, for sending it again by itself (see AutoRetry).
        Assert.Equal(failure.FailedChunks.Count, failure.Errors.Count);
        Assert.Equal("server", AutoRetry.MarkFor(failure.Errors, null, DateTimeOffset.UnixEpoch)?.Cause);
        Assert.Equal(new Dictionary<int, string> { [0] = "第一段" }, pipeline.CompletedTranscripts());
    }

    [Fact]
    public async Task AuthErrorIsNotRetried()
    {
        var calls = 0;
        MockOpenRouter.Handler = (_, _) =>
        {
            Interlocked.Increment(ref calls);
            return (401, MockOpenRouter.Utf8("""{"error":{"message":"No auth credentials found"}}"""));
        };
        var client = new ApiClient(ProviderEndpoint.OpenRouter("bad"), MockOpenRouter.Client());
        var pipeline = new TranscriptionPipeline(client, new TranscriptionOptions("m"), policy: new RetryPolicy(4, 0.01));
        pipeline.Append(Speech(5));
        var failure = await Assert.ThrowsAsync<PipelineFailure>(() => pipeline.Finish());
        Assert.Null(AutoRetry.MarkFor(failure.Errors, null, DateTimeOffset.UnixEpoch));
        // Permanent errors are neither retried nor re-sent in the final round.
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task SilenceIsSkippedWithoutRequests()
    {
        var calls = 0;
        MockOpenRouter.Handler = (_, _) =>
        {
            Interlocked.Increment(ref calls);
            return (200, MockOpenRouter.Utf8("""{"text":"Thanks for watching!"}"""));
        };
        var client = new ApiClient(ProviderEndpoint.OpenRouter("k"), MockOpenRouter.Client());
        var pipeline = new TranscriptionPipeline(client, new TranscriptionOptions("m"));
        pipeline.Append(Enumerable.Repeat((short)3, AudioFormat.SampleCount(4)).ToArray());
        Assert.Equal("", await pipeline.Finish());
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task RetryReusesSucceededChunks()
    {
        // The history "Re-transcribe" path: chunk 0 already has a transcript and must not be re-sent.
        var audio = Speech(40);
        var sent = new List<int>();
        MockOpenRouter.Handler = (_, body) =>
        {
            var (_, samples) = Audio(body);
            lock (MockOpenRouter.Lock) sent.Add(samples.Length);
            return (200, MockOpenRouter.Utf8("""{"text":"第二段"}"""));
        };
        var client = new ApiClient(ProviderEndpoint.OpenRouter("k"), MockOpenRouter.Client());
        var pipeline = new TranscriptionPipeline(client, new TranscriptionOptions("m"), preset: new Dictionary<int, string> { [0] = "第一段" });
        pipeline.Append(audio);
        var text = await pipeline.Finish();
        // How the recording is cut (at pauses), so every chunk but the first is sent once.
        var chunker = new Chunker();
        var chunks = chunker.Append(audio).Count + (chunker.Finish() != null ? 1 : 0);
        Assert.True(chunks > 1);
        Assert.Equal(chunks - 1, sent.Count);
        Assert.Equal("第一段" + string.Concat(Enumerable.Repeat("第二段", chunks - 1)), text);
    }

    [Fact]
    public async Task PolishStreamsAndSanitizes()
    {
        MockOpenRouter.Handler = (request, body) =>
        {
            Assert.EndsWith("/chat/completions", request.RequestUri!.AbsolutePath);
            var json = JsonNode.Parse(body)!;
            Assert.True((bool)json["stream"]!);
            const string sse = """
                : OPENROUTER PROCESSING

                data: {"choices":[{"delta":{"content":"我想做一个"}}]}

                data: {"choices":[{"delta":{"content":"语音输入软件。"},"finish_reason":"stop"}]}

                data: [DONE]


                """;
            return (200, MockOpenRouter.Utf8(sse));
        };
        var client = new ApiClient(ProviderEndpoint.OpenRouter("k"), MockOpenRouter.Client());
        var result = await client.Polish("嗯我想做一个呃语音输入软件", new PolishOptions("m"));
        Assert.Equal("我想做一个语音输入软件。", result.Text);
        Assert.False(result.Truncated);
    }

    private static ProviderEndpoint Endpoint(ProviderId id, string key = "k") =>
        new(id, new Uri(id == ProviderId.Custom ? "http://localhost:9000/v1" : id.DefaultBaseUrl()), key);

    [Fact]
    public async Task MultipartTranscriptionForOpenAICompatible()
    {
        MockOpenRouter.Handler = (request, body) =>
        {
            Assert.Equal("https://api.groq.com/openai/v1/audio/transcriptions", request.RequestUri!.AbsoluteUri);
            Assert.StartsWith("multipart/form-data; boundary=", request.Content!.Headers.GetValues("Content-Type").Single());
            Assert.Equal("Bearer gsk_test", request.Headers.GetValues("Authorization").Single());
            var text = Encoding.UTF8.GetString(body);
            Assert.Contains("""name="file"; filename="audio.wav" """.TrimEnd(), text);
            Assert.Contains("name=\"model\"\r\n\r\nwhisper-large-v3-turbo\r\n", text);
            Assert.Contains("name=\"language\"\r\n\r\nzh\r\n", text);
            Assert.DoesNotContain("input_audio", text);
            return (200, MockOpenRouter.Utf8("""{"text":"你好"}"""));
        };
        var client = new ApiClient(Endpoint(ProviderId.Groq, "gsk_test"), MockOpenRouter.Client());
        var text = await client.Transcribe(Wav.Encode(new short[] { 1, 2, 3 }), new TranscriptionOptions("whisper-large-v3-turbo", "zh"), 5);
        Assert.Equal("你好", text);
    }

    [Fact]
    public async Task CustomEndpointWorksWithoutKey()
    {
        MockOpenRouter.Handler = (request, _) =>
        {
            Assert.False(request.Headers.Contains("Authorization"));
            return (200, MockOpenRouter.Utf8("""{"text":"local"}"""));
        };
        var client = new ApiClient(Endpoint(ProviderId.Custom, ""), MockOpenRouter.Client());
        Assert.Equal("local", await client.Transcribe(Wav.Encode(new short[] { 1 }), new TranscriptionOptions("w"), 5));
    }

    [Fact]
    public async Task MissingKeyIsReported()
    {
        var client = new ApiClient(Endpoint(ProviderId.OpenAI, " "), MockOpenRouter.Client());
        var error = await Assert.ThrowsAsync<ApiException>(() => client.Transcribe([], new TranscriptionOptions("m"), 5));
        Assert.Equal(ApiException.MissingApiKey("OpenAI"), error);
    }

    [Fact]
    public void PolishBodyAdaptsToProvider()
    {
        var options = new PolishOptions("m");
        var openRouter = new ApiClient(Endpoint(ProviderId.OpenRouter)).PolishBody("x", options, true);
        Assert.True(openRouter.ContainsKey("provider") && openRouter.ContainsKey("temperature") && openRouter.ContainsKey("max_tokens"));
        // Clean-up waits on the first token: lowest latency first, slow streamers (under 50 tok/s) last.
        Assert.Equal("latency", (string?)openRouter["provider"]!["sort"]);
        Assert.Equal(50, (int)openRouter["provider"]!["preferred_min_throughput"]!["p50"]!);
        var openAI = new ApiClient(Endpoint(ProviderId.OpenAI)).PolishBody("x", options, true);
        Assert.False(openAI.ContainsKey("temperature") || openAI.ContainsKey("provider") || openAI.ContainsKey("reasoning"));
        var deepSeek = new ApiClient(Endpoint(ProviderId.DeepSeek)).PolishBody("x", options, true);
        Assert.Equal(0.2, (double)deepSeek["temperature"]!);
        Assert.False(deepSeek.ContainsKey("provider"));
        var bare = new ApiClient(Endpoint(ProviderId.OpenRouter)).PolishBody("x", options, false);
        Assert.Equal(new[] { "messages", "model", "stream" }, bare.Select(p => p.Key).Order());
    }

    [Fact]
    public void PolishAsksTheChosenHostFirst()
    {
        var client = new ApiClient(Endpoint(ProviderId.OpenRouter));
        var automatic = client.PolishBody("x", new PolishOptions("m"), true)["provider"]!.AsObject();
        Assert.Equal("latency", (string?)automatic["sort"]);
        Assert.False(automatic.ContainsKey("order"));
        var pinned = client.PolishBody("x", new PolishOptions("m", Host: "groq"), true)["provider"]!.AsObject();
        // The chosen host goes first, and the others stay behind it in case it's down.
        Assert.Equal(new[] { "groq" }, pinned["order"]!.AsArray().Select(n => (string?)n));
        Assert.True((bool)pinned["allow_fallbacks"]!);
        Assert.Equal("latency", (string?)pinned["sort"]);
        Assert.False(client.PolishBody("x", new PolishOptions("m", Host: " "), true)["provider"]!.AsObject().ContainsKey("order"));
        // Only OpenRouter routes between hosts.
        Assert.False(new ApiClient(Endpoint(ProviderId.Groq)).PolishBody("x", new PolishOptions("m", Host: "groq"), true).ContainsKey("provider"));
    }

    [Fact]
    public void HostsAreParsedCheapestFirst()
    {
        var json = """
            {"data":{"id":"openai/gpt-oss-120b","endpoints":[
              {"provider_name":"Groq","tag":"groq","pricing":{"prompt":"0.00000015"},"uptime_last_30m":100},
              {"provider_name":"DeepInfra","tag":"deepinfra/bf16","pricing":{"prompt":"0.000000037"},"uptime_last_30m":96.5},
              {"provider_name":"DeepInfra","tag":"deepinfra/bf16","pricing":{"prompt":"0.000000037"}},
              {"provider_name":"Odd","pricing":{"prompt":"0"}},
              {"provider_name":"Cerebras","tag":"cerebras/fp16","pricing":{}}
            ]}}
            """;
        var hosts = ApiClient.ParseHosts(MockOpenRouter.Utf8(json));
        Assert.Equal(new[] { "deepinfra/bf16", "groq", "cerebras/fp16" }, hosts.Select(h => h.Tag));
        Assert.Equal(new ModelHost("deepinfra/bf16", "DeepInfra", 0.000000037, 96.5), hosts[0]);
        Assert.Null(hosts[2].InputPrice);
        Assert.Empty(ApiClient.ParseHosts(MockOpenRouter.Utf8("{}")));
        Assert.Empty(ApiClient.ParseHosts(MockOpenRouter.Utf8("not json")));
    }

    [Fact]
    public async Task ListHostsAsksForTheModelsEndpoints()
    {
        MockOpenRouter.Handler = (request, _) =>
        {
            Assert.EndsWith("/models/openai/gpt-oss-120b/endpoints", request.RequestUri!.AbsolutePath);
            return (200, MockOpenRouter.Utf8("""{"data":{"endpoints":[{"provider_name":"Groq","tag":"groq"}]}}"""));
        };
        var client = new ApiClient(Endpoint(ProviderId.OpenRouter), MockOpenRouter.Client());
        Assert.Equal(new[] { "groq" }, (await client.ListHosts("openai/gpt-oss-120b:nitro")).Select(h => h.Tag));
        Assert.Empty(await new ApiClient(Endpoint(ProviderId.Groq), MockOpenRouter.Client()).ListHosts("a/b"));
    }

    [Fact]
    public async Task PolishRetriesWithoutRejectedParameter()
    {
        var bodies = new List<JsonNode>();
        MockOpenRouter.Handler = (_, body) =>
        {
            var json = JsonNode.Parse(body)!;
            bodies.Add(json);
            if (json["temperature"] != null)
            {
                return (400, MockOpenRouter.Utf8("""{"error":{"message":"Unsupported value: 'temperature' does not support 0.2"}}"""));
            }
            return (200, MockOpenRouter.Utf8("data: {\"choices\":[{\"delta\":{\"content\":\"ok\"}}]}\n\ndata: [DONE]\n\n"));
        };
        var client = new ApiClient(Endpoint(ProviderId.DeepSeek), MockOpenRouter.Client());
        var result = await client.Polish("x", new PolishOptions("rejects-temperature"));
        Assert.Equal("ok", result.Text);
        Assert.Equal(2, bodies.Count);
        // The next clean-up with that model goes out bare at once, without paying for the refusal again.
        Assert.Equal("ok", (await client.Polish("y", new PolishOptions("rejects-temperature"))).Text);
        Assert.Equal(3, bodies.Count);
        Assert.Null(bodies[2]["temperature"]);
    }

    [Fact]
    public async Task PolishIdleTimeoutIsATimeout()
    {
        // A stream that goes silent must end with a timeout, not hang until the total cap.
        var client = new ApiClient(ProviderEndpoint.OpenRouter("k"), new HttpClient(new StallingHandler()));
        var error = await Assert.ThrowsAsync<ApiException>(() => client.Polish("x", new PolishOptions("m"), idleTimeout: 0.2, totalTimeout: 5));
        Assert.Equal(ApiException.TimedOut(0.2), error);
    }

    [Fact]
    [Trait("Category", "Timing")] // a wall-clock limit: run without coverage (WO-129)
    public async Task KeepAliveCommentsDontPostponeTheFirstTokenDeadline()
    {
        var client = new ApiClient(ProviderEndpoint.OpenRouter("k"), new HttpClient(new KeepAliveHandler()));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var error = await Assert.ThrowsAsync<ApiException>(() => client.Polish("x", new PolishOptions("m"), firstTokenTimeout: 0.3));
        Assert.Equal(ApiException.TimedOut(0.3), error);
        Assert.True(clock.Elapsed.TotalSeconds < 3);
    }

    [Fact]
    public async Task CutOffAnswersAreTruncated()
    {
        var client = new ApiClient(ProviderEndpoint.OpenRouter("k"), MockOpenRouter.Client());
        async Task<PolishResult> Polish(string sse)
        {
            MockOpenRouter.Handler = (_, _) => (200, MockOpenRouter.Utf8(sse));
            return await client.Polish("x", new PolishOptions("m"));
        }
        const string content = "data: {\"choices\":[{\"delta\":{\"content\":\"ok\"}}]}\n\n";
        Assert.True((await Polish(content + "data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"content_filter\"}]}\n\ndata: [DONE]\n\n")).Truncated);
        // The connection broke off: neither a finish reason nor [DONE].
        Assert.True((await Polish(content)).Truncated);
        Assert.False((await Polish(content + "data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"stop\"}]}\n\n")).Truncated);
        Assert.False((await Polish(content + "data: [DONE]\n\n")).Truncated);
    }

    [Fact]
    public async Task AConnectionLostMidAnswerIsANetworkError()
    {
        // The network goes away after the first token: a failure, not a hang nor a half answer taken for the whole one.
        // Its callers read it as every failure (ApiException.From): a lost connection, which asking again can help.
        var client = new ApiClient(ProviderEndpoint.OpenRouter("k"), new HttpClient(new DroppingHandler()));
        var thrown = await Assert.ThrowsAnyAsync<Exception>(() => client.Polish("x", new PolishOptions("m"), idleTimeout: 5, totalTimeout: 10));
        var error = ApiException.From(thrown);
        Assert.Equal(ApiErrorKind.Network, error.Kind);
        Assert.Equal(NetworkFailure.ConnectionLost, error.Offline);
        Assert.True(error.IsRetryable);
    }

    [Fact]
    public async Task ATranscriptionWhoseConnectionIsLostIsSentAgain()
    {
        // Each chunk's first request finds the connection gone, as after a sleep or a network change: sent again, and
        // the text is whole.
        var attempts = new Dictionary<string, int>();
        var client = new ApiClient(ProviderEndpoint.OpenRouter("test"), new HttpClient(new ResettingHandler(attempts))
        {
            Timeout = System.Threading.Timeout.InfiniteTimeSpan,
        });
        var pipeline = new TranscriptionPipeline(client, new TranscriptionOptions("m"), policy: new RetryPolicy(3, 0.01),
                                                 trimSilence: false, speculate: false);
        var audio = Speech(40);
        pipeline.Append(audio);
        var text = await pipeline.Finish();
        var counts = text.Split(']', StringSplitOptions.RemoveEmptyEntries).Select(s => int.Parse(s.TrimStart('[', ' '))).ToList();
        Assert.Equal(audio.Length, counts.Sum());
        Assert.True(attempts.Count >= 2);
        Assert.All(attempts.Values, count => Assert.Equal(2, count));
    }

    /// <summary>Answers every chunk with its sample count, after a connection reset on its first try.</summary>
    private sealed class ResettingHandler(Dictionary<string, int> attempts) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var (key, samples) = Audio(await request.Content!.ReadAsByteArrayAsync(cancellationToken));
            int attempt;
            lock (attempts) attempt = attempts[key] = attempts.GetValueOrDefault(key) + 1;
            if (attempt == 1)
                throw new HttpRequestException(HttpRequestError.ConnectionError, "reset",
                                               new IOException("reset", new SocketException((int)SocketError.ConnectionReset)));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(MockOpenRouter.Utf8(new JsonObject { ["text"] = $"[{samples.Length}]" }.ToJsonString())),
            };
        }
    }

    /// <summary>A clean-up stream whose connection is reset after its first token.</summary>
    private sealed class DroppingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new DroppingStream()) });

        private sealed class DroppingStream : Stream
        {
            private bool _sentFirst;
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => 0; set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count)).AsTask().Result;
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                if (_sentFirst) throw new IOException("reset", new SocketException((int)SocketError.ConnectionReset));
                _sentFirst = true;
                var first = Encoding.UTF8.GetBytes("data: {\"choices\":[{\"delta\":{\"content\":\"partial\"}}]}\n\n");
                first.CopyTo(buffer);
                return ValueTask.FromResult(first.Length);
            }
        }
    }

    [Fact]
    public async Task StreamErrorKeepsItsStatus()
    {
        var client = new ApiClient(ProviderEndpoint.OpenRouter("k"), MockOpenRouter.Client());
        MockOpenRouter.Handler = (_, _) => (200, MockOpenRouter.Utf8("data: {\"error\":{\"code\":402,\"message\":\"Insufficient credits\"}}\n\n"));
        var error = await Assert.ThrowsAsync<ApiException>(() => client.Polish("x", new PolishOptions("m")));
        Assert.Equal(ApiException.Http(402, "Insufficient credits"), error);
        MockOpenRouter.Handler = (_, _) => (200, MockOpenRouter.Utf8("data: {\"error\":{\"message\":\"boom\"}}\n\n"));
        error = await Assert.ThrowsAsync<ApiException>(() => client.Polish("x", new PolishOptions("m")));
        Assert.Equal(ApiException.Http(502, "boom"), error);
    }

    [Fact]
    public async Task TranscriptionErrorBodyKeepsItsStatus()
    {
        var calls = 0;
        MockOpenRouter.Handler = (_, _) =>
        {
            Interlocked.Increment(ref calls);
            return (200, MockOpenRouter.Utf8("""{"error":{"code":401,"message":"No auth credentials found"}}"""));
        };
        var client = new ApiClient(ProviderEndpoint.OpenRouter("k"), MockOpenRouter.Client());
        var error = await Assert.ThrowsAsync<ApiException>(() =>
            client.TranscribeWithRetry([1, 2, 3], new TranscriptionOptions("m"), new RetryPolicy(MaxAttempts: 3, BaseDelay: 0.01)));
        Assert.Equal(401, error.Status);
        // A 401 isn't retried, even inside a 200.
        Assert.Equal(1, calls);
    }

    /// <summary>Sends nothing but OpenRouter's keep-alive comments, every 50 ms: a model that never starts answering.</summary>
    private sealed class KeepAliveHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new KeepAliveStream()) });

        private sealed class KeepAliveStream : Stream
        {
            private static readonly byte[] Comment = Encoding.UTF8.GetBytes(": OPENROUTER PROCESSING\n\n");
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => 0; set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                await Task.Delay(50, cancellationToken);
                Comment.CopyTo(buffer);
                return Comment.Length;
            }
        }
    }

    private sealed class StallingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StallingStream()) });

        private sealed class StallingStream : Stream
        {
            private bool _sentFirst;
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => 0; set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                if (!_sentFirst)
                {
                    _sentFirst = true;
                    var first = Encoding.UTF8.GetBytes("data: {\"choices\":[{\"delta\":{\"content\":\"partial\"}}]}\n\n");
                    first.CopyTo(buffer);
                    return first.Length;
                }
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return 0;
            }
        }
    }

    [Fact]
    public void Localization()
    {
        var original = TypelessCore.Localization.Preference;
        try
        {
            TypelessCore.Localization.Preference = () => "en";
            Assert.Equal("English", L("中文", "English"));
            TypelessCore.Localization.Preference = () => "zh";
            Assert.Equal("中文", L("中文", "English"));
        }
        finally
        {
            TypelessCore.Localization.Preference = original;
        }
    }
}

/// <summary>
/// Requests ask for HTTP/2, as URLSession does on macOS, so hedged and retried requests share one connection; a plain
/// http:// server still gets HTTP/1.1.
/// </summary>
[Collection("MockServer")]
public class HttpVersionTests
{
    [Fact]
    public async Task EveryProviderRequestAsksForHttp2()
    {
        var versions = new List<(string Path, Version Version, HttpVersionPolicy Policy)>();
        MockOpenRouter.Delay = null;
        MockOpenRouter.Handler = (request, _) =>
        {
            lock (MockOpenRouter.Lock) versions.Add((request.RequestUri!.AbsolutePath, request.Version, request.VersionPolicy));
            return (200, MockOpenRouter.Utf8("""{"text":"ok","data":[{"id":"m","pricing":{"prompt":"0.000001","completion":"0.000002"}}]}"""));
        };
        var client = new ApiClient(ProviderEndpoint.OpenRouter("k"), MockOpenRouter.Client());
        await client.Transcribe([0], new TranscriptionOptions("m"), 10);
        await client.ListModels();
        await client.ListHosts("a/b");
        await client.VerifyCredentials();
        await client.Preconnect();
        await PriceCatalog.Fetch(http: MockOpenRouter.Client());
        Assert.Equal(7, versions.Count);
        Assert.All(versions, v =>
        {
            Assert.Equal(HttpVersion.Version20, v.Version);
            Assert.Equal(HttpVersionPolicy.RequestVersionOrLower, v.Policy);
        });
    }

    [Fact]
    public async Task APlainHttpServerIsAskedOverHttp11()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            await AnswerOnce(listener);
        }
        finally
        {
            listener.Stop();
        }
    }

    private static async Task AnswerOnce(TcpListener listener)
    {
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var served = Task.Run(async () =>
        {
            using var connection = await listener.AcceptTcpClientAsync();
            var stream = connection.GetStream();
            var received = new List<byte>();
            var buffer = new byte[65536];
            int headerEnd;
            while ((headerEnd = IndexOf(received, "\r\n\r\n"u8.ToArray())) < 0)
            {
                var n = await stream.ReadAsync(buffer);
                if (n == 0) throw new IOException("closed before the headers ended");
                received.AddRange(buffer.AsSpan(0, n).ToArray());
            }
            var headers = Encoding.ASCII.GetString(received.ToArray(), 0, headerEnd);
            var length = headers.Split("\r\n").Select(line => line.Split(':', 2))
                .Where(parts => parts.Length == 2 && parts[0].Trim().Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                .Select(parts => int.Parse(parts[1].Trim())).FirstOrDefault();
            // The whole body before answering, so the client isn't cut off mid-upload.
            while (received.Count < headerEnd + 4 + length)
            {
                var n = await stream.ReadAsync(buffer);
                if (n == 0) break;
                received.AddRange(buffer.AsSpan(0, n).ToArray());
            }
            const string body = """{"text":"local"}""";
            var response = $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(response));
            return headers.Split("\r\n")[0];
        });
        // The app's own HTTP stack, against a local server without TLS (e.g. a self-hosted Whisper).
        var client = new ApiClient(new ProviderEndpoint(ProviderId.Custom, new Uri($"http://127.0.0.1:{port}/v1"), ""));
        Assert.Equal("local", await client.Transcribe(Wav.Encode([1, 2, 3]), new TranscriptionOptions("w"), 10));
        Assert.Equal("POST /v1/audio/transcriptions HTTP/1.1", await served.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    private static int IndexOf(List<byte> data, byte[] pattern)
    {
        for (var i = 0; i + pattern.Length <= data.Count; i++)
        {
            var match = true;
            for (var j = 0; j < pattern.Length && match; j++) match = data[i + j] == pattern[j];
            if (match) return i;
        }
        return -1;
    }
}
