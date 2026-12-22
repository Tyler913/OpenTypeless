using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-99: History's filter chips and Ask conversations, the same on both platforms (HistoryKindsTests.swift).</summary>
public class HistoryKindsTests
{
    /// <summary>testdata/history-kind-cases.json, shared with the macOS tests.</summary>
    private static JsonNode Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "history-kind-cases.json")))!;

    private static HistoryKind Kind(string name) => HistoryKinds.All.Single(k => k.RawValue() == name);

    private static List<HistoryKind> Kinds(JsonNode? names) => names!.AsArray().Select(n => Kind((string)n!)).ToList();

    [Fact]
    public void EachRecordIsOneKind()
    {
        var cases = Cases()["kinds"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (var item in cases)
        {
            var mode = (string?)item!["mode"];
            var file = (bool)item["file"]!;
            Assert.True((string)item["kind"]! == HistoryKinds.Of(mode, file).RawValue(), $"{mode ?? "null"} {file}");
        }
    }

    [Fact]
    public void TheChipsAreTheKindsThereAre()
    {
        foreach (var item in Cases()["chips"]!.AsArray())
        {
            var counts = HistoryKinds.Counts(Kinds(item!["kinds"]));
            Assert.Equal(item["chips"]!.AsArray().Select(n => (string)n!), HistoryKinds.Chips(counts).Select(k => k.RawValue()));
        }
    }

    [Fact]
    public void AChipWhoseKindHasGoneFallsBackToAll()
    {
        foreach (var item in Cases()["effective"]!.AsArray())
        {
            var counts = HistoryKinds.Counts(Kinds(item!["kinds"]));
            HistoryKind? chosen = (string?)item["chosen"] is { } name ? Kind(name) : null;
            Assert.Equal((string?)item["effective"], HistoryKinds.Effective(chosen, counts)?.RawValue());
        }
    }

    private sealed record Turn(string Id, double Date, string? Thread);

    [Fact]
    public void ConversationsAreOldestFirst()
    {
        var cases = Cases()["conversations"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (var item in cases)
        {
            var records = item!["records"]!.AsArray()
                .Select(r => new Turn((string)r!["id"]!, (double)r["date"]!, (string?)r["thread"])).ToList();
            var record = records.Single(r => r.Id == (string)item["of"]!);
            var turns = AskThreads.Conversation(record.Id, record.Thread, records, r => r.Id, r => r.Thread,
                                                r => DateTimeOffset.FromUnixTimeMilliseconds((long)(r.Date * 1000)));
            Assert.True(item["turns"]!.AsArray().Select(n => (string)n!).SequenceEqual(turns.Select(t => t.Id)), (string)item["about"]!);
        }
    }

    /// <summary>10,000 records, counted and searched for a conversation on every change of the page: both stay far under a frame.</summary>
    [Fact]
    public void TenThousandRecordsStayFast()
    {
        var records = Enumerable.Range(0, 10_000).Select(i => new Turn($"r{i}", 10_000 - i, i % 50 == 1 ? "r9999" : null)).ToList();
        var modes = Enumerable.Range(0, 10_000).Select(i => i % 7 == 0 ? AskCommand.RecordMode : i % 11 == 0 ? "translate" : null).ToList();
        var clock = Stopwatch.StartNew();
        var counts = HistoryKinds.Counts(modes.Select(m => HistoryKinds.Of(m, false)));
        var turns = AskThreads.Conversation("r1", "r9999", records, r => r.Id, r => r.Thread,
                                            r => DateTimeOffset.FromUnixTimeSeconds((long)r.Date));
        clock.Stop();
        Assert.Equal(10_000, counts.Values.Sum());
        Assert.Equal("r9999", turns[0].Id);
        Assert.Equal(201, turns.Count);
        Assert.True(clock.ElapsedMilliseconds < 250, $"{clock.ElapsedMilliseconds} ms");
    }
}
