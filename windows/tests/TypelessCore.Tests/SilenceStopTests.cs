using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-115: a hands-free dictation ends itself after a pause; the same rule on both platforms.</summary>
public class SilenceStopTests
{
    /// <summary>testdata/silence-stop-cases.json, shared with the macOS tests.</summary>
    private static JsonNode Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "silence-stop-cases.json")))!;

    private static List<float> Levels(JsonNode item)
    {
        var levels = new List<float>();
        foreach (var run in item["runs"]!.AsArray())
        {
            var repeat = run!["repeat"] is { } count ? (int)count : 1;
            var pattern = run["levels"]!.AsArray().Select(level => (float)(double)level!).ToArray();
            for (var i = 0; i < repeat; i++) levels.AddRange(pattern);
        }
        return levels;
    }

    [Fact]
    public void ChoicesAndStopFrames()
    {
        var root = Cases();
        Assert.Equal([0, 2, 3, 5], SilenceStop.Choices);
        foreach (var item in root["choices"]!.AsArray())
            Assert.Equal((int)item!["choice"]!, SilenceStop.Choice((int)item["stored"]!));
        foreach (var item in root["stopFrames"]!.AsArray())
            Assert.Equal((int)item!["frames"]!, SilenceStop.StopFrames((double)item["seconds"]!));
        Assert.Equal(0.03, SilenceStop.FrameSeconds, 9);
    }

    [Fact]
    public void StopsAfterThePauseOnly()
    {
        var cases = Cases()["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var after = (double)item["after"]!;
            var levels = Levels(item);
            int? stopsAt = null, finishingAt = null;
            var watch = new SilenceWatch(after);
            for (var frame = 0; frame < levels.Count; frame++)
            {
                var stops = SilenceStop.ShouldStop(levels, frame, after);
                var ring = SilenceStop.Finishing(levels, frame, after);
                SilenceWatch.Status expected = stops ? new SilenceWatch.Status.Stop()
                    : ring is { } progress ? new SilenceWatch.Status.Finishing(progress) : new SilenceWatch.Status.Listening();
                Assert.True(expected == watch.AppendLevel(levels[frame]), $"{name}: frame {frame}");
                if (ring != null) finishingAt ??= frame;
                if (stops)
                {
                    Assert.Equal(1.0, ring);
                    stopsAt = frame;
                    break;
                }
            }
            Assert.True(item["stopsAt"]?.GetValue<int>() == stopsAt, $"{name}: stops at {stopsAt?.ToString() ?? "never"}");
            Assert.True(item["finishingAt"]?.GetValue<int>() == finishingAt, $"{name}: finishing at {finishingAt?.ToString() ?? "never"}");
        }
    }

    [Fact]
    public void WatchFramesTheAudio()
    {
        // 1.2 s of a loud tone, then silence, in 640-sample blocks (40 ms, as the capture delivers them): the stop comes
        // 2 s (67 frames) after the tone's last frame, whatever the blocks' size.
        var samples = new short[AudioFormat.SampleRate * 5];
        var tone = 40 * VoiceActivity.FrameSamples;
        for (var i = 0; i < tone; i++) samples[i] = (short)(6000 * Math.Sin(0.2 * i));
        var watch = new SilenceWatch(2);
        int? stoppedAfter = null;
        for (var start = 0; start < samples.Length && stoppedAfter == null; start += 640)
        {
            var block = samples.AsSpan(start, Math.Min(640, samples.Length - start));
            if (watch.Append(block) is SilenceWatch.Status.Stop) stoppedAfter = start + block.Length;
        }
        Assert.NotNull(stoppedAfter);
        var stopSample = (40 + 67) * VoiceActivity.FrameSamples;
        Assert.InRange(stoppedAfter!.Value, stopSample, stopSample + 640);
        Assert.Null(SilenceStop.FramesLeft([0.05f, 0.001f], 1, 0));
        Assert.Null(SilenceStop.FramesLeft([], 0, 2));
    }
}
