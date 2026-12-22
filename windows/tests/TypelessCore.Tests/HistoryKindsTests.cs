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

    [Fact]
    public void TheListGivesWayWhereTheDetailWouldBeTooNarrow()
    {
        // WO-114: under 360 for the detail, the list narrows to 220; under that still, the two go one at a time.
        var cases = Cases()["panes"]!["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (var item in cases)
        {
            var width = (double)item!["width"]!;
            var panes = HistoryPaneLayout.For(width, (bool)item["wide"]!);
            Assert.True((double)item["list"]! == panes.List, $"{width}: list {panes.List}");
            Assert.True((bool)item["oneAtATime"]! == panes.OneAtATime, $"{width}: one at a time {panes.OneAtATime}");
            Assert.True((bool)item["compact"]! == panes.Compact, $"{width}: compact {panes.Compact}");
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
    [Trait("Category", "Timing")] // a wall-clock limit: run without coverage (WO-129)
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
    private sealed record Item(string Id, HistoryKind Kind);

    /// <summary>
    /// WO-109: History's list is worked out once per change. 60 refreshes with nothing changed count no kinds and filter
    /// nothing, over 10,000 records. A new chip filters again without counting; a change to the records counts again; a
    /// search's new finds filter again. As macOS (aResizeDoesNoCounting).
    /// </summary>
    [Fact]
    public void ARefreshWithNothingChangedDoesNoCounting()
    {
        var records = Enumerable.Range(0, 10_000)
            .Select(i => new Item($"r{i}", i % 7 == 0 ? HistoryKind.Question : i % 11 == 0 ? HistoryKind.Translation : HistoryKind.Dictation))
            .ToList();
        var memo = new HistoryListMemo<Item>(r => r.Id, r => r.Kind);
        var shown = memo.Update(records, 1, null, null);
        Assert.Equal((1, 1), (memo.Countings, memo.Filterings));
        Assert.Equal(10_000, shown.Records.Count);
        for (var i = 0; i < 60; i++) shown = memo.Update(records, 1, null, null);
        Assert.Equal((1, 1), (memo.Countings, memo.Filterings));
        Assert.True(shown.Contains("r9999"));
        Assert.Equal(42, shown.PositionOf("r42"));

        // A chip: filtered again, not counted again; then 60 refreshes of it.
        for (var i = 0; i < 60; i++) shown = memo.Update(records, 1, null, HistoryKind.Question);
        Assert.Equal((1, 2), (memo.Countings, memo.Filterings));
        Assert.Equal(HistoryKind.Question, shown.Kind);
        Assert.Equal(shown.Counts[HistoryKind.Question], shown.Records.Count);
        Assert.Equal("r7", shown.Record("r7")?.Id);
        Assert.False(shown.Contains("r1"));

        // A search's finds, under the chip.
        var found = new HashSet<string> { "r7", "r1" };
        shown = memo.Update(records, 1, found, HistoryKind.Question);
        shown = memo.Update(records, 1, found, HistoryKind.Question);
        Assert.Equal((1, 3), (memo.Countings, memo.Filterings));
        Assert.Equal(["r7"], shown.Records.Select(r => r.Id));

        // A new record: counted and filtered again.
        records.Insert(0, new Item("new", HistoryKind.Question));
        shown = memo.Update(records, 2, null, HistoryKind.Question);
        Assert.Equal((2, 4), (memo.Countings, memo.Filterings));
        Assert.Equal("new", shown.Records[0].Id);

        // The chip's last record gone: All, as HistoryKinds.Effective.
        shown = memo.Update(records.Where(r => r.Kind != HistoryKind.Question).ToList(), 3, null, HistoryKind.Question);
        Assert.Null(shown.Kind);
        Assert.False(shown.Counts.ContainsKey(HistoryKind.Question));
    }
}
