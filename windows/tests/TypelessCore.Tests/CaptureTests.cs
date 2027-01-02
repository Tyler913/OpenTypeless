using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>
/// The recorder's decisions, by the cases shared with the macOS tests: whether the microphone delivers what it should,
/// which outputs are still to be put back, and which microphone stands in for the chosen one.
/// </summary>
public class CaptureTests
{
    private static JsonObject Cases(string name, [CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", name)))!.AsObject();

    private static List<string> Strings(JsonNode? node) => node!.AsArray().Select(item => (string)item!).ToList();

    [Fact]
    public void CaptureWatchMatchesSharedCases()
    {
        var file = Cases("capture-watch-cases.json");
        foreach (var item in file["cases"]!.AsArray())
        {
            var name = (string)item!["name"]!;
            var watch = new CaptureWatch(0);
            var tick = 0;
            var samples = 0L;
            double? lastBlock = null;
            var events = new List<(double, string)>();
            foreach (var part in item["parts"]!.AsArray())
            {
                var share = (double)part!["share"]!;
                var checks = (bool?)part["checks"] ?? true;
                if ((bool?)part["restart"] == true) watch.Restart(tick / 10.0);
                var ticks = (int)Math.Round((double)part["seconds"]! * 10);
                for (var i = 0; i < ticks; i++)
                {
                    tick++;
                    var now = tick / 10.0;
                    if (share > 0)
                    {
                        samples += (long)Math.Round(1600 * share);
                        lastBlock = now;
                    }
                    if (tick % 5 != 0 || !checks) continue;
                    var verdict = watch.Check(now, samples, lastBlock);
                    if (verdict != CaptureWatch.Verdict.Fine) events.Add((now, verdict.ToString().ToLowerInvariant()));
                }
            }
            var expected = item["events"]!.AsArray().Select(e => ((double)e![0]!, (string)e[1]!)).ToList();
            Assert.True(expected.SequenceEqual(events), $"{name}: {string.Join(", ", events)}");
            var incomplete = expected.Any(e => e.Item2 == "incomplete");
            Assert.True(watch.IsIncomplete == incomplete, name);
            Assert.True(watch.MissesSome(lastBlock) == ((bool?)item["misses"] ?? incomplete), name);
        }
        foreach (var item in file["summaries"]!.AsArray())
        {
            Assert.Equal((string)item!["expected"]!, CaptureWatch.Summary((long)item["samples"]!, (double)item["elapsed"]!));
        }
    }

    [Fact]
    public void OutputChangesMatchSharedCases()
    {
        foreach (var item in Cases("output-changes-cases.json")["cases"]!.AsArray())
        {
            var name = (string)item!["name"]!;
            IReadOnlyList<OutputChange> list = new List<OutputChange>();
            foreach (var step in item["steps"]!.AsArray())
            {
                var lowered = (float?)(double?)step!["lowered"];
                if ((string?)step["change"] is { } device)
                {
                    list = OutputChanges.Adding(new OutputChange(device, lowered == null ? null : 1f, lowered), list);
                    continue;
                }
                var there = Strings(step["undo"]);
                var undone = new List<string>();
                list = OutputChanges.Undoing(list, (string?)step["running"], change =>
                {
                    if (!there.Contains(change.DeviceId)) return false;
                    undone.Add(change.DeviceId);
                    return true;
                });
                Assert.True(Strings(step["undone"]).SequenceEqual(undone), name);
                Assert.True(Strings(step["left"]).SequenceEqual(list.Select(change => change.DeviceId)), name);
                if (lowered != null) Assert.Equal(lowered, list[^1].Lowered);
                // And as the marker file keeps it.
                Assert.Equal(list, OutputChanges.Parse(OutputChanges.Format(list)));
            }
        }
    }

    [Fact]
    public void OutputChangesReadWhatOlderVersionsWrote()
    {
        Assert.Empty(OutputChanges.Parse(""));
        Assert.Equal(new[] { new OutputChange("{0.0.0.00000000}.{a}") }, OutputChanges.Parse("{0.0.0.00000000}.{a}"));
        Assert.Equal(new[] { new OutputChange("{a}", 0.8f, 0.24f) }, OutputChanges.Parse("lower\r\n{a}\r\n0.8\r\n0.24\r\n"));
        Assert.Empty(OutputChanges.Parse("lower\r\n{a}\r\nloud\r\n0.24\r\n"));
        // And one change is written as they read it.
        Assert.Equal("{a}", OutputChanges.Format(new[] { new OutputChange("{a}") }));
        Assert.Equal("lower\n{a}\n0.8\n0.24", OutputChanges.Format(new[] { new OutputChange("{a}", 0.8f, 0.24f) }));
    }

    [Fact]
    public void MicrophoneChoiceMatchesSharedCases()
    {
        var file = Cases("microphone-choice-cases.json");
        foreach (var item in file["remember"]!.AsArray())
        {
            Assert.Equal(Strings(item!["expected"]), MicrophoneChoice.Remembering((string)item["chosen"]!, Strings(item["recent"])));
        }
        foreach (var item in file["pick"]!.AsArray())
        {
            var connected = Strings(item!["connected"]);
            Assert.Equal((string?)item["expected"],
                         MicrophoneChoice.Pick((string?)item["chosen"], Strings(item["recent"]), connected.Contains));
        }
    }

    [Fact]
    public void AStoppingMicrophoneLeavesNoPreRoll()
    {
        var sink = new AudioSink();
        sink.End(keepsPreRoll: false);
        sink.Deliver([1, 2, 3]);
        Assert.Equal(0, sink.Begin(_ => { }));
        sink.End();
        sink.Deliver([4, 5]);
        Assert.Equal(2, sink.Begin(_ => { }));
    }

    [Fact]
    public async Task ARecordingWrittenLaterIsTheSameFile()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
        try
        {
            var writer = new WavFileWriter(path, appendsLater: true);
            var samples = new List<short>();
            for (var block = 0; block < 200; block++)
            {
                var next = Enumerable.Range(block * 640, 640).Select(i => unchecked((short)i)).ToArray();
                samples.AddRange(next);
                writer.Append(next);
            }
            await writer.CloseLater();
            Assert.Null(writer.Failure);
            Assert.Equal(samples, Wav.DecodeSamples(File.ReadAllBytes(path))!);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
