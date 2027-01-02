using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>How dictations went lately, for the copied diagnostics; the same on both platforms (ReliabilityTests.swift).</summary>
public class ReliabilityTests
{
    private const long Now = 1_796_488_927_123;

    private static JsonArray Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "reliability-cases.json")))!["cases"]!.AsArray();

    [Fact]
    public void SharedCases()
    {
        var cases = Cases();
        Assert.True(cases.Count >= 7);
        foreach (var item in cases)
        {
            var entries = new List<Reliability.Entry>();
            foreach (var wait in item!["waits"]?.AsArray() ?? new JsonArray())
            {
                entries.Add(new Reliability.Entry(Now - 1000, HistoryKind.Dictation, "done", true) { Delivery = "pasted", Wait = (double)wait! });
            }
            foreach (var entry in item["entries"]!.AsArray())
            {
                var name = (string?)entry!["kind"] ?? "dictation";
                var made = new Reliability.Entry(Now - (long)((double)entry["ago"]! * 1000), HistoryKinds.All.Single(k => k.RawValue() == name),
                                                 (string)entry["status"]!, (bool?)entry["hasText"] ?? true)
                {
                    Cause = (string?)entry["cause"],
                    ErrorKind = (string?)entry["errorKind"],
                    Delivery = (string?)entry["delivery"],
                    Wait = (double?)entry["wait"],
                    Rerun = (string?)entry["rerun"],
                };
                entries.AddRange(Enumerable.Repeat(made, (int?)entry["count"] ?? 1));
            }
            var lines = Reliability.FiguresOf(entries, Now).Select(Reliability.Line).ToArray();
            Assert.Equal(item["expected"]!.AsArray().Select(line => (string)line!).ToArray(), lines);
        }
    }

    /// <summary>Worked out on the UI thread when the report is copied.</summary>
    [Fact]
    public void TenThousandAreCheap()
    {
        var entries = Enumerable.Range(0, 10_000).Select(i =>
            new Reliability.Entry(Now - i * 250_000L, HistoryKind.Dictation, i % 50 == 0 ? "failed" : "done", true)
            {
                ErrorKind = i % 50 == 0 ? "error" : null,
                Delivery = "pasted",
                Wait = i * 7919L % 10_000 / 1000.0,
            }).ToList();
        var clock = Stopwatch.StartNew();
        var figures = Reliability.FiguresOf(entries, Now);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(2), $"{clock.Elapsed.TotalMilliseconds} ms");
        Assert.Equal(9800, figures[^1].Finished);
    }
}
