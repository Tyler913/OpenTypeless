using System.Buffers.Binary;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

public class WavTests
{

    [Fact]
    public void UnfinalizedDataAfterAnOddSizedMetadataChunk()
    {
        foreach (var size in new uint[] { 0, uint.MaxValue, 1000 })
        {
            var data = Wav.Encode([7, -8, short.MinValue, short.MaxValue]);
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(40), size);
            // Three metadata bytes and a pad byte move the data header away from offset 36.
            byte[] metadata = [(byte)'J', (byte)'U', (byte)'N', (byte)'K', 3, 0, 0, 0, 1, 2, 3, 0];
            data = [.. data[..36], .. metadata, .. data[36..], 0x12];
            Assert.Equal(new short[] { 7, -8, short.MinValue, short.MaxValue }, Wav.DecodeSamples(data));
        }
        Assert.Empty(Wav.DecodeSamples(Wav.Header(0))!);
    }

    // Test-only I/O injection, without filling a real disk or adding a production hook.
    private sealed class FailingFileStream(string path) : FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read, 1)
    {
        public bool FailWrites;
        public int WriteAttempts;
        public IOException Error = new("injected disk write failure");
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            WriteAttempts++;
            if (FailWrites) throw Error;
            base.Write(buffer);
        }
    }

    private static FailingFileStream ReplaceStream(WavFileWriter writer, string path)
    {
        var field = typeof(WavFileWriter).GetField("_stream", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        ((FileStream)field.GetValue(writer)!).Dispose();
        var stream = new FailingFileStream(path);
        stream.Seek(0, SeekOrigin.End);
        field.SetValue(writer, stream);
        return stream;
    }

    [Fact]
    public void WriteAndFinalizeFailuresKeepTheFirstErrorAndSavedAudio()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
        try
        {
            using var writer = new WavFileWriter(path);
            writer.Append([7, -8]);
            var stream = ReplaceStream(writer, path);
            stream.FailWrites = true;
            writer.Append([]);
            Assert.Null(writer.Failure);
            writer.Append([9]);
            var firstError = stream.Error;
            Assert.Same(firstError, writer.Failure);
            Assert.Equal(1, stream.WriteAttempts);
            writer.Append([10]);
            Assert.Equal(1, stream.WriteAttempts); // a failed append disables later appends
            stream.Error = new IOException("a later header failure");
            writer.FinalizeHeader();
            Assert.Same(firstError, writer.Failure);
            writer.Close();
            var data = File.ReadAllBytes(path);
            Assert.Equal(0u, Wav.ReadLE32(data, 40));
            Assert.Equal(new short[] { 7, -8 }, Wav.DecodeSamples(data));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void FinalizeFailureIsReportedEvenWithoutAnAppendFailure()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
        try
        {
            using var writer = new WavFileWriter(path);
            writer.Append([1, 2]);
            var stream = ReplaceStream(writer, path);
            stream.FailWrites = true;
            writer.FinalizeHeader();
            Assert.Same(stream.Error, writer.Failure);
            writer.Close();
            Assert.Equal(new short[] { 1, 2 }, Wav.DecodeSamples(File.ReadAllBytes(path)));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RoundTrip()
    {
        short[] samples = [0, 1, -1, 32767, -32768, 1234];
        var wav = Wav.Encode(samples);
        Assert.Equal(44 + samples.Length * 2, wav.Length);
        Assert.Equal(16_000u, Wav.ReadLE32(wav, 24));
        Assert.Equal((uint)(samples.Length * 2), Wav.ReadLE32(wav, 40));
        Assert.Equal(samples, Wav.DecodeSamples(wav));
    }

    [Fact]
    public void FileWriterProducesValidFile()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
        try
        {
            var writer = new WavFileWriter(path);
            writer.Append(new short[] { 1, 2, 3 });
            writer.FinalizeHeader();
            writer.Append(new short[] { 4, 5 });
            writer.Close();
            var data = File.ReadAllBytes(path);
            Assert.Equal(new short[] { 1, 2, 3, 4, 5 }, Wav.DecodeSamples(data));
            Assert.Equal((uint)(36 + 10), Wav.ReadLE32(data, 4));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>WO-208: the header is right at once; only the wait for the disk is left to another thread.</summary>
    [Fact]
    public async Task ClosingLaterLeavesAFinishedFileBehindAtOnce()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
        try
        {
            var writer = new WavFileWriter(path);
            writer.Append(new short[] { 1, 2, 3 });
            var closed = writer.CloseLater();
            using (var reader = new WavFileReader(path)) Assert.Equal(3, reader.SampleCount);
            writer.Append(new short[] { 4 }); // after the end: dropped
            await closed.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.True(writer.CloseLater().IsCompleted);
            writer.Close();
            Assert.Null(writer.Failure);
            // Let go of: a reader that shares nothing with a writer opens it.
            Assert.Equal(new short[] { 1, 2, 3 }, Wav.DecodeSamples(File.ReadAllBytes(path)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task AFailureWhileClosingLaterIsReported()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
        try
        {
            var writer = new WavFileWriter(path);
            writer.Append([1, 2]);
            var stream = ReplaceStream(writer, path);
            stream.FailWrites = true;
            await writer.CloseLater().WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Same(stream.Error, writer.Failure);
            Assert.Equal(new short[] { 1, 2 }, Wav.DecodeSamples(File.ReadAllBytes(path)));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void UnfinalizedFileStillDecodes()
    {
        // The app quit or crashed mid-recording: the header still says 0 bytes, but the samples are all there.
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
        var writer = new WavFileWriter(path);
        try
        {
            writer.Append(new short[] { 1, 2, 3 });
            writer.Append(new short[] { -4, 5 });
            byte[] data;
            using (var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var copy = new MemoryStream())
            {
                reader.CopyTo(copy);
                data = copy.ToArray();
            }
            Assert.Equal(0u, Wav.ReadLE32(data, 40));
            Assert.Equal(new short[] { 1, 2, 3, -4, 5 }, Wav.DecodeSamples(data));
            Assert.Null(writer.Failure);
        }
        finally
        {
            writer.Close();
            File.Delete(path);
        }
    }

    [Fact]
    public void UnknownOrOversizedDataSizeReadsToTheEnd()
    {
        short[] samples = [7, -8, 9];
        byte[] Patched(uint size, params byte[] extra)
        {
            var wav = Wav.Encode(samples).Concat(extra).ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(wav.AsSpan(40), size);
            return wav;
        }
        Assert.Equal(samples, Wav.DecodeSamples(Patched(0xFFFF_FFFF)));
        Assert.Equal(samples, Wav.DecodeSamples(Patched(1000)));
        // Whole samples only: half a sample at the end of a cut-off file is dropped.
        Assert.Equal(samples, Wav.DecodeSamples(Patched(0, 0x01)));
        // A size that fits is still trusted (whatever follows the chunk isn't audio).
        Assert.Equal(new short[] { 7, -8 }, Wav.DecodeSamples(Patched(4, 0x01, 0x02)));
    }
}

public class ChunkerTests
{

    [Fact]
    public void PauseRequiresItsLastSampleAndLayoutIsVersioned()
    {
        Assert.Equal(2, Chunker.Layout); // saved chunkTexts from layout 1 must not be reused
        var chunker = new Chunker();
        var speech = Enumerable.Repeat((short)6000, 144_000).ToArray();
        Assert.Empty(chunker.Append(speech));
        Assert.Empty(chunker.Append(new short[4_799]));
        var first = Assert.Single(chunker.Append(new short[] { 0 })); // exactly ten quiet frames
        Assert.Equal(0, first.Index);
        Assert.Equal(0, first.StartSample);
        Assert.Equal(146_400, first.Samples.Length);
        var tail = Assert.IsType<AudioChunk>(chunker.Finish());
        Assert.Equal(1, tail.Index);
        Assert.Equal(146_400, tail.StartSample);
        Assert.Equal(2_400, tail.Samples.Length);
        Assert.Equal(speech.Concat(new short[4_800]), first.Samples.Concat(tail.Samples));
        Assert.Null(chunker.Finish());
    }

    /// <summary>Loud "speech" with quiet gaps at the given seconds.</summary>
    internal static short[] Signal(double seconds, double[] gaps)
    {
        var n = AudioFormat.SampleCount(seconds);
        var output = new short[n];
        for (var i = 0; i < n; i++)
        {
            var t = AudioFormat.Seconds(i);
            var inGap = gaps.Any(g => Math.Abs(t - g) < 0.25);
            output[i] = inGap ? (short)0 : (short)(8000 * Math.Sin(i * 0.3));
        }
        return output;
    }

    [Fact]
    public void CutsAtQuietestPoint()
    {
        var chunker = new Chunker();
        var audio = Signal(70, [23.0, 47.5]);
        var chunks = new List<AudioChunk>();
        // Feed in 100 ms blocks like the audio engine does.
        var block = AudioFormat.SampleCount(0.1);
        for (var i = 0; i < audio.Length; i += block)
        {
            chunks.AddRange(chunker.Append(audio.AsSpan(i, Math.Min(block, audio.Length - i))));
        }
        if (chunker.Finish() is { } tail) chunks.Add(tail);

        Assert.Equal(3, chunks.Count);
        Assert.True(Math.Abs(chunks[0].Duration - 23.0) < 0.1);
        Assert.True(Math.Abs(chunks[1].StartTime - 23.0) < 0.1);
        Assert.True(Math.Abs(chunks[1].StartTime + chunks[1].Duration - 47.5) < 0.1);
        Assert.Equal([0, 1, 2], chunks.Select(c => c.Index));
        // No audio lost or duplicated.
        Assert.Equal(audio.Length, chunks.Sum(c => c.Samples.Length));
        Assert.Equal(audio, chunks.SelectMany(c => c.Samples));
    }

    [Fact]
    public void NoChunkExceedsMax()
    {
        var chunker = new Chunker();
        var audio = Signal(125, []);
        var chunks = chunker.Append(audio);
        if (chunker.Finish() is { } tail) chunks.Add(tail);
        foreach (var chunk in chunks) Assert.True(chunk.Duration <= 28.0 + 0.001);
        Assert.Equal(audio.Length, chunks.Sum(c => c.Samples.Length));
    }

    [Fact]
    public void ShortRecordingIsSingleChunk()
    {
        var chunker = new Chunker();
        Assert.Empty(chunker.Append(Signal(5, [])));
        Assert.True(Math.Abs((chunker.Finish()?.Duration ?? 0) - 5) < 0.01);
        Assert.Null(chunker.Finish());
    }

    [Fact]
    public void SilenceDetection()
    {
        Assert.True(AudioLevel.IsSilent(Enumerable.Repeat((short)20, 16000).ToArray()));
        Assert.False(AudioLevel.IsSilent(Signal(1, [])));
    }
}

public class JoinerTests
{

    [Fact]
    public void KoreanSpacingSurvivesEmptyChunksAndPunctuation()
    {
        Assert.Equal("오늘은 좋아요, 정말! Next 한국어 123", TranscriptJoiner.Join([" 오늘은 ", "\n", "좋아요", ",", "정말", "!", "Next", "한국어", "123"]));
        // Decomposed and compatibility Jamo still need word spacing.
        Assert.Equal("한 글", TranscriptJoiner.Join(["한", "글"]));
        Assert.Equal("ㄱㄴ ㄷㄹ", TranscriptJoiner.Join(["ㄱㄴ", "ㄷㄹ"]));
    }

    [Fact]
    public void Join()
    {
        Assert.Equal("我想做一个语音输入软件。", TranscriptJoiner.Join(["我想做一个", "语音输入软件。"]));
        Assert.Equal("Hello there general Kenobi.", TranscriptJoiner.Join(["Hello there", "general Kenobi."]));
        Assert.Equal("Está listo. ¿Lo mandamos? (sí), hoy", TranscriptJoiner.Join(["Está listo.", "¿Lo mandamos?", "(sí)", ", hoy"]));
        Assert.Equal("done. Next", TranscriptJoiner.Join(["done.", " Next"]));
        Assert.Equal("a", TranscriptJoiner.Join(["", "  a ", ""]));
    }

    /// <summary>WO-214: the same on both platforms (testdata/joining-cases.json).</summary>
    [Fact]
    public void SharedJoiningCases()
    {
        var cases = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(TestData(), "joining-cases.json")))!;
        foreach (var item in cases["cases"]!.AsArray())
        {
            var parts = item!["parts"]!.AsArray().Select(part => (string)part!).ToList();
            Assert.Equal((string)item["text"]!, TranscriptJoiner.Join(parts));
            // A part at a time, as a clean-up's parts are joined.
            Assert.Equal((string)item["text"]!, SegmentedPolish.Join(parts));
        }
        foreach (var item in cases["japanese"]!.AsArray())
        {
            Assert.True(TranscriptJoiner.IsJapanese((string)item!["text"]!) == (bool)item["japanese"]!, (string)item["text"]!);
        }
    }

    private static string TestData([System.Runtime.CompilerServices.CallerFilePath] string source = "") =>
        Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata");

    [Fact]
    public void KoreanChunksGetASpace()
    {
        // Korean puts spaces between words, so chunks don't run together like Chinese or Japanese ones do.
        Assert.Equal("안녕하세요 반갑습니다", TranscriptJoiner.Join(["안녕하세요", "반갑습니다"]));
        Assert.Equal("오늘은 OpenTypeless", TranscriptJoiner.Join(["오늘은", "OpenTypeless"]));
        Assert.Equal("今日はいい天気", TranscriptJoiner.Join(["今日は", "いい天気"]));
        Assert.Equal("안녕하세요。", TranscriptJoiner.Join(["안녕하세요", "。"]));
        // Counting still treats Hangul as CJK.
        Assert.True(TranscriptJoiner.IsCJK(new System.Text.Rune('한')));
        Assert.False(TranscriptJoiner.JoinsWithoutSpace(new System.Text.Rune('한')));
    }
}

public class SseParserTests
{
    [Fact]
    public void ParsesContentAndDone()
    {
        var p = new SseParser();
        Assert.Empty(p.Parse(": OPENROUTER PROCESSING"));
        Assert.Empty(p.Parse(""));
        Assert.Equal([new SseEvent.Content("你好")], p.Parse("""data: {"choices":[{"delta":{"content":"你好"}}]}"""));
        Assert.Equal([new SseEvent.Finished("length")], p.Parse("""data: {"choices":[{"delta":{},"finish_reason":"length"}]}"""));
        Assert.Equal([new SseEvent.Done()], p.Parse("data: [DONE]"));
        Assert.IsType<SseEvent.Error>(p.Parse("""data: {"error":{"message":"boom"}}""").First());
        // An integer code is the status to classify the error by; a string code isn't one.
        Assert.Equal([new SseEvent.Error("boom", 402)], p.Parse("""data: {"error":{"code":402,"message":"boom"}}"""));
        Assert.Equal([new SseEvent.Error("boom")], p.Parse("""data: {"error":{"code":"server_error","message":"boom"}}"""));
    }

    [Fact]
    public void Truncation()
    {
        Assert.True(ApiClient.IsTruncated("length", receivedDone: true));
        Assert.True(ApiClient.IsTruncated("content_filter", receivedDone: true));
        Assert.True(ApiClient.IsTruncated(null, receivedDone: false));
        Assert.False(ApiClient.IsTruncated(null, receivedDone: true));
        Assert.False(ApiClient.IsTruncated("stop", receivedDone: false));
    }
}

public class RetryTests
{
    [Fact]
    public void Classification()
    {
        Assert.True(ApiException.Http(429, "").IsRetryable);
        Assert.True(ApiException.Http(503, "").IsRetryable);
        Assert.True(ApiException.TimedOut(1).IsRetryable);
        Assert.False(ApiException.Http(401, "").IsRetryable);
        Assert.False(ApiException.Http(402, "").IsRetryable);
        Assert.False(ApiException.MissingApiKey("x").IsRetryable);
    }

    [Fact]
    public async Task RetriesThenSucceeds()
    {
        var policy = new RetryPolicy(MaxAttempts: 3, BaseDelay: 0.01);
        var calls = 0;
        var value = await policy.Run<int>((_, _) =>
        {
            calls += 1;
            if (calls < 3) throw ApiException.Http(502, "bad gateway");
            return Task.FromResult(42);
        });
        Assert.Equal(42, value);
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task DoesNotRetryAuthErrors()
    {
        var policy = new RetryPolicy(MaxAttempts: 3, BaseDelay: 0.01);
        var calls = 0;
        await Assert.ThrowsAsync<ApiException>(() => policy.Run<int>((_, _) =>
        {
            calls += 1;
            throw ApiException.Http(401, "");
        }));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task TimeoutsCanBeLeftUnretried()
    {
        var policy = new RetryPolicy(MaxAttempts: 3, BaseDelay: 0.01, RetriesTimeouts: false);
        var calls = 0;
        await Assert.ThrowsAsync<ApiException>(() => policy.Run<int>((_, _) =>
        {
            calls += 1;
            throw ApiException.TimedOut(10);
        }));
        Assert.Equal(1, calls);
        calls = 0;
        var value = await policy.Run<int>((_, _) =>
        {
            calls += 1;
            if (calls < 2) throw ApiException.Http(503, "");
            return Task.FromResult(7);
        });
        Assert.Equal(7, value);
        Assert.Equal(2, calls);
    }

    [Fact]
    public void PolishTimeoutScalesWithLength()
    {
        Assert.Equal(20.2, ApiClient.PolishTimeout("好的收到"), 3);
        Assert.Equal(50, ApiClient.PolishTimeout(new string('字', 600)), 3);
        Assert.Equal(120.0, ApiClient.PolishTimeout(new string('字', 5000)));
    }

    [Fact]
    public async Task Timeout()
    {
        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Timeouts.WithTimeout(0.05, async _ => { await Task.Delay(2000, CancellationToken.None); return 1; }));
        Assert.Equal(ApiException.TimedOut(0.05), error);
    }
}

public class PromptTests
{
    [Fact]
    public void Sanitize()
    {
        Assert.Equal("hello", Prompts.SanitizePolishOutput("```\nhello\n```"));
        Assert.Equal("hi", Prompts.SanitizePolishOutput("<transcript>\nhi\n</transcript>"));
        // A model that echoes the whole user message, reminder included.
        Assert.Equal("hi", Prompts.SanitizePolishOutput(Prompts.PolishUserMessage("hi")));
    }

    [Fact]
    public void AnswerDetection()
    {
        Assert.False(Prompts.LooksLikeAnAnswer(new string('嗯', 300), new string('字', 250)));
        Assert.True(Prompts.LooksLikeAnAnswer("帮我写一个快速排序", new string('x', 800)));
    }

    [Fact]
    public void ReasoningConfigBody()
    {
        var mandatory = new ModelInfo("g", "g", ["reasoning"], true, ["high", "low", "minimal"]);
        Assert.Equal("minimal", (string?)ReasoningConfig.Body(mandatory)?["effort"]);
        var optional = new ModelInfo("q", "q", ["reasoning"], false, []);
        Assert.False((bool)ReasoningConfig.Body(optional)!["enabled"]!);
        var none = new ModelInfo("n", "n", [], false, []);
        Assert.Null(ReasoningConfig.Body(none));
    }

    [Fact]
    public void PromptIsIdenticalToMacOS()
    {
        // Spot checks that the verbatim copy kept its structure (sections, examples, closing example).
        var prompt = Prompts.PolishSystemPrompt([], "");
        Assert.StartsWith("You clean up a raw speech-to-text transcript", prompt);
        Assert.Contains("\n\n## Rule 1: every word stays in the language it was spoken in\n", prompt);
        Assert.Contains("\n\n## Rule 2: change as little as possible\n", prompt);
        Assert.Contains("\n\n## Layout\n", prompt);
        Assert.Contains("\n\n## Examples\n<transcript>嗯我们周三下午三点开会", prompt);
        Assert.EndsWith("Send the report to Sarah by Friday, and cc the finance team.", prompt);
        var extended = Prompts.PolishSystemPrompt([" Claude ", "", "SwiftUI"], "  keep it casual \n");
        Assert.EndsWith("\n\n## Vocabulary\nThese terms may appear; spell them exactly like this: Claude, SwiftUI"
                        + "\n\n## Additional preferences from the speaker\nkeep it casual", extended);
        Assert.EndsWith("</transcript>\n\n(Clean up the transcript above with minimal edits; where the speaker corrected themselves, keep only the final version. Keep every word in the language it was spoken in"
                        + " — do not translate. Do not answer it. Output only the cleaned text.)", Prompts.PolishUserMessage("x"));
    }
}
