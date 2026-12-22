using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-153: subtitles from a transcribed file's chunks, byte for byte as macOS' (testdata/subtitle-cases.json).</summary>
public class SubtitleTests
{
    private static JsonObject Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "subtitle-cases.json")))!.AsObject();

    [Fact]
    public void Limits()
    {
        var cases = Cases();
        Assert.Equal(Subtitles.LineLimit, (int)cases["lineLimit"]!);
        Assert.Equal(Subtitles.CjkLineLimit, (int)cases["cjkLineLimit"]!);
        Assert.Equal(Subtitles.MaxLines, (int)cases["maxLines"]!);
        Assert.Equal(Subtitles.MaxMilliseconds, (long)cases["maxMilliseconds"]!);
        Assert.Equal(Subtitles.MinMilliseconds, (long)cases["minMilliseconds"]!);
        Assert.Equal(Subtitles.FloorMilliseconds, (long)cases["floorMilliseconds"]!);
    }

    [Fact]
    public void CuesAndFiles()
    {
        var items = Cases()["cues"]!.AsArray();
        Assert.True(items.Count >= 10);
        foreach (var item in items)
        {
            var name = (string)item!["name"]!;
            var chunks = item["chunks"]!.AsArray()
                .Select(c => new ChunkTime { Index = (int)c!["index"]!, Start = (double)c["start"]!, End = (double)c["end"]! }).ToList();
            var texts = item["texts"]!.AsObject().ToDictionary(p => int.Parse(p.Key, System.Globalization.CultureInfo.InvariantCulture), p => (string)p.Value!);
            var cues = Subtitles.Cues(chunks, texts);
            var expected = item["expected"]!.AsArray()
                .Select(c => new SubtitleCue((long)c!["start"]!, (long)c["end"]!, (string)c["text"]!)).ToList();
            Assert.True(expected.SequenceEqual(cues.Select(c => new SubtitleCue(c.Start, c.End, c.Text))), name);
            Assert.True((string)item["srt"]! == Subtitles.Srt(cues), name);
            Assert.True((string)item["vtt"]! == Subtitles.Vtt(cues), name);
            // WO-159: never overlapping, at least the floor and at most seven seconds, and never more than a second past
            // the chunk's end.
            var ends = chunks.ToDictionary(c => c.Index, c => (long)Math.Round(c.End * 1000, MidpointRounding.AwayFromZero));
            for (var i = 0; i < cues.Count; i++)
            {
                Assert.True(cues[i].End - cues[i].Start >= Subtitles.FloorMilliseconds, name);
                Assert.True(cues[i].End - cues[i].Start <= Subtitles.MaxMilliseconds, name);
                Assert.True(cues[i].End <= ends[cues[i].Chunk] + Subtitles.MinMilliseconds, name);
                if (i > 0) Assert.True(cues[i].Start >= cues[i - 1].End, name);
            }
            Assert.DoesNotContain('\r', Subtitles.Srt(cues));
            Assert.DoesNotContain('\r', Subtitles.Vtt(cues));
        }
    }

    [Fact]
    public void TimestampedText()
    {
        var cases = Cases();
        Assert.Equal(Subtitles.ParagraphSeconds, (int)cases["paragraphSeconds"]!);
        var items = cases["timestamped"]!.AsArray();
        Assert.True(items.Count >= 7);
        foreach (var item in items)
        {
            var name = (string)item!["name"]!;
            var chunks = item["chunks"]!.AsArray()
                .Select(c => new ChunkTime { Index = (int)c!["index"]!, Start = (double)c["start"]!, End = (double)c["end"]! }).ToList();
            var texts = item["texts"]!.AsObject().ToDictionary(p => int.Parse(p.Key, System.Globalization.CultureInfo.InvariantCulture), p => (string)p.Value!);
            var cues = Subtitles.Cues(chunks, texts);
            var title = (string)item["title"]!;
            var text = Subtitles.Timestamped(cues, Subtitles.TextFormat.Text, title);
            var markdown = Subtitles.Timestamped(cues, Subtitles.TextFormat.Markdown, title);
            Assert.True((string)item["text"]! == text, name);
            Assert.True((string)item["markdown"]! == markdown, name);
            Assert.DoesNotContain('\r', text);
            Assert.DoesNotContain('\r', markdown);
        }
        Assert.Equal("txt", Subtitles.Extension(Subtitles.TextFormat.Text));
        Assert.Equal("md", Subtitles.Extension(Subtitles.TextFormat.Markdown));
        Assert.Equal("01:02:03", Subtitles.Clock(3_723_999));
    }

    [Fact]
    public void GraphemesCountAsSwiftDoes()
    {
        foreach (var item in Cases()["graphemes"]!.AsArray())
        {
            Assert.True((int)item!["count"]! == Graphemes.Count((string)item["text"]!), (string)item["name"]!);
        }
        // Each character is the text's own, in order: nothing dropped or added.
        Assert.Equal("क्षत्रिय", string.Concat(Graphemes.Of("क्षत्रिय")));
        Assert.Equal(["क्ष", "त्रि", "य"], Graphemes.Of("क्षत्रिय"));
    }

    [Fact]
    public void Timestamps()
    {
        foreach (var item in Cases()["timestamps"]!.AsArray())
        {
            var milliseconds = (long)item!["milliseconds"]!;
            Assert.Equal((string)item["srt"]!, Subtitles.Timestamp(milliseconds, ','));
            Assert.Equal((string)item["vtt"]!, Subtitles.Timestamp(milliseconds, '.'));
        }
    }

    [Fact]
    public void FileStems()
    {
        foreach (var item in Cases()["stems"]!.AsArray())
        {
            var source = item!["sourceName"]?.GetValueKind() == JsonValueKind.String ? (string)item["sourceName"]! : null;
            Assert.True((string)item["expected"]! == Subtitles.FileStem(source), (string)item["name"]!);
        }
        Assert.Equal("srt", Subtitles.Extension(Subtitles.Format.Srt));
        Assert.Equal("vtt", Subtitles.Extension(Subtitles.Format.Vtt));
    }

    [Fact]
    public void ChunkTimesRoundTripThroughJson()
    {
        var times = new List<ChunkTime> { new() { Index = 0, Start = 0, End = 24.5 }, new() { Index = 1, Start = 24.5, End = 31.25 } };
        var json = JsonSerializer.Serialize(times);
        Assert.Equal("[{\"index\":0,\"start\":0,\"end\":24.5},{\"index\":1,\"start\":24.5,\"end\":31.25}]", json);
        Assert.True(times.SequenceEqual(JsonSerializer.Deserialize<List<ChunkTime>>(json)!));
    }

    [Fact]
    public async Task APipelineTimesTheChunksOfARecording()
    {
        // 40 s of steady sound, cut into two chunks (at most 28 s each), read from a WAV file as a file's recording is.
        var audio = Enumerable.Range(0, AudioFormat.SampleCount(40)).Select(i => (short)(6000 * Math.Sin(i * 0.2))).ToArray();
        var folder = Path.Combine(Path.GetTempPath(), "opentypeless-subtitles-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "audio.wav");
        try
        {
            using (var writer = new WavFileWriter(path))
            {
                writer.Append(audio);
                writer.Close();
            }
            var pipeline = new TranscriptionPipeline(new Answering(), new TranscriptionOptions("m"),
                                                     policy: new RetryPolicy(MaxAttempts: 1, BaseDelay: 0.01), speculate: false,
                                                     maxConcurrentRequests: FileTranscription.MaxConcurrentRequests);
            using var reader = new WavFileReader(path);
            await FileTranscription.Feed(reader, pipeline, () => false);
            var times = Subtitles.Times(pipeline.ChunkTimes());
            Assert.Equal(2, times.Count);
            Assert.Equal([0, 1], times.Select(t => t.Index));
            Assert.Equal(0, times[0].Start);
            // Each starts where the one before ends, and the last ends with the audio, within one block read.
            Assert.Equal(times[0].End, times[1].Start);
            Assert.True(times[0].End is > 0 and <= 28);
            Assert.True(Math.Abs(times[1].End - 40) <= FileTranscription.BlockSeconds);
            Assert.True(times[1].End <= 40);
            // Timed by them, the transcript's cues fall within the audio.
            var cues = Subtitles.Cues(times, pipeline.CompletedTranscripts());
            Assert.Equal(2, cues.Count);
            Assert.Equal(0, cues[0].Start);
            Assert.True(cues[1].End <= 40_000);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Answers every chunk with "Words." at once.</summary>
    private sealed class Answering : ISpeechTranscriber
    {
        public Task<TranscriptionResult> TranscribeDetailedWithRetry(short[] samples, TranscriptionOptions options, RetryPolicy? policy = null,
                                                                     Action<int, ApiException>? onRetry = null,
                                                                     CancellationToken cancellationToken = default) =>
            Task.FromResult(new TranscriptionResult("Words.", new RequestUsage(AudioSeconds: AudioFormat.Seconds(samples.Length))));
    }
}
