using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using static TypelessCore.CleanupDiff;

namespace TypelessCore.Tests;

/// <summary>History's long dictations (WO-85): a comparison's segments as changed, context and collapsed blocks.</summary>
public class DiffBlocksTests
{
    /// <summary>testdata/diff-blocks-cases.json, shared with the macOS tests so both apps show the same blocks.</summary>
    private static JsonArray Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "diff-blocks-cases.json")))!
            ["cases"]!.AsArray();

    private static Kind KindOf(string name) => name switch
    {
        "same" => Kind.Same,
        "removed" => Kind.Removed,
        "added" => Kind.Added,
        _ => throw new ArgumentException(name),
    };

    private static string Name(Kind kind) => kind switch
    {
        Kind.Same => "same",
        Kind.Removed => "removed",
        _ => "added",
    };

    private static string Name(BlockKind kind) => kind switch
    {
        BlockKind.Changed => "changed",
        BlockKind.Context => "context",
        _ => "collapsed",
    };

    /// <summary>A case's segments, the one "repeat" names repeated.</summary>
    private static List<Segment> Segments(JsonNode item)
    {
        var segments = item["segments"]!.AsArray()
            .Select(node => new Segment(KindOf((string)node![0]!), (string)node[1]!)).ToList();
        if (item["repeat"] is JsonArray repeat)
        {
            var index = (int)repeat[0]!;
            segments[index] = segments[index] with { Text = string.Concat(Enumerable.Repeat(segments[index].Text, (int)repeat[1]!)) };
        }
        return segments;
    }

    /// <summary>A block as one line, for comparing and for a readable failure.</summary>
    private static string Describe(Block block) => block.Kind switch
    {
        BlockKind.Changed => $"changed@{block.FirstChange}×{block.Changes}[{string.Join(" | ", block.Segments.Select(s => $"{Name(s.Kind)}:{s.Text}"))}]",
        BlockKind.Context => $"context[{string.Concat(block.Segments.Select(s => s.Text))}]",
        _ => $"collapsed {block.Count} {(block.Sentences ? "sentences" : "paragraphs")}[{string.Join(" | ", block.Texts)}]",
    };

    private static string Describe(JsonNode node)
    {
        switch ((string)node["kind"]!)
        {
            case "changed":
                var parts = node["segments"]!.AsArray().Select(s => $"{(string)s![0]!}:{(string)s[1]!}");
                return $"changed@{(int)node["firstChange"]!}×{(int)node["changes"]!}[{string.Join(" | ", parts)}]";
            case "context":
                return $"context[{(string)node["text"]!}]";
            default:
                var texts = node["texts"]!.AsArray().Select(t => (string)t!);
                return $"collapsed {(int)node["count"]!} {(string)node["unit"]!}[{string.Join(" | ", texts)}]";
        }
    }

    [Fact]
    public void SharedCases()
    {
        var cases = Cases();
        Assert.True(cases.Count >= 12);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var segments = Segments(item);
            var result = Blocks(segments);
            Assert.True((bool)item["long"]! == result.IsLong, $"{name}: long {result.IsLong}");
            Assert.True((int)item["changes"]! == result.Changes, $"{name}: {result.Changes} changes");
            Assert.True((int)item["changedParagraphs"]! == result.ChangedParagraphs, $"{name}: {result.ChangedParagraphs} changed paragraphs");
            Assert.True((int)item["paragraphs"]! == result.Paragraphs, $"{name}: {result.Paragraphs} paragraphs");
            if (item["blocks"] is JsonArray blocks)
            {
                var wanted = blocks.Select(node => Describe(node!)).ToArray();
                var actual = result.Items.Select(Describe).ToArray();
                Assert.True(wanted.SequenceEqual(actual, StringComparer.Ordinal),
                            $"{name}: expected\n{string.Join("\n", wanted)}\ngot\n{string.Join("\n", actual)}");
            }
            else
            {
                var kinds = item["kinds"]!.AsArray().Select(node => (string)node!).ToArray();
                Assert.Equal(kinds, result.Items.Select(block => Name(block.Kind)).ToArray());
            }
            AssertWhole(name, segments, result);
        }
    }

    /// <summary>
    /// No change is lost: the changed blocks hold every removed and added segment, in order, and number their changes in
    /// turn.
    /// </summary>
    private static void AssertWhole(string name, List<Segment> segments, BlockList result)
    {
        var next = 0;
        foreach (var block in result.Items.Where(block => block.Kind == BlockKind.Changed))
        {
            Assert.True(block.FirstChange == next, $"{name}: a block's first change is {block.FirstChange}, not {next}");
            next += block.Changes;
        }
        Assert.Equal(result.Changes, next);
        var wanted = segments.Where(s => s.Kind != Kind.Same).Select(s => $"{Name(s.Kind)}:{s.Text}");
        var shown = result.Items.Where(block => block.Kind == BlockKind.Changed)
            .SelectMany(block => block.Segments).Where(s => s.Kind != Kind.Same).Select(s => $"{Name(s.Kind)}:{s.Text}");
        Assert.True(wanted.SequenceEqual(shown, StringComparer.Ordinal), $"{name}: a change isn't in the changed blocks");
    }

    [Fact]
    public void FirstSentences()
    {
        Assert.Equal("One.", FirstSentence("One. Two."));
        Assert.Equal("One.  ", FirstSentence("One.  "));
        Assert.Equal("No end at all", FirstSentence("No end at all"));
        Assert.Equal("第一句。", FirstSentence("第一句。第二句。"));
        Assert.Equal("Is it?", FirstSentence("Is it? Yes."));
        Assert.Equal("Pi is 3.14 today.", FirstSentence("Pi is 3.14 today. More."));
    }

    [Fact]
    public void ChangesAreCountedAsRuns()
    {
        Assert.Equal(0, ChangeCount([new Segment(Kind.Same, "a")]));
        Assert.Equal(1, ChangeCount([new Segment(Kind.Removed, "a"), new Segment(Kind.Added, "b")]));
        Assert.Equal(2, ChangeCount([new Segment(Kind.Removed, "a"), new Segment(Kind.Same, " "), new Segment(Kind.Added, "b")]));
    }

    /// <summary>
    /// The sample of the snapshots' size and more: 3,000 words in 60 paragraphs with a filler in every fifth, compared
    /// and cut into blocks well inside the diff's own budget.
    /// </summary>
    [Fact]
    [Trait("Category", "Timing")] // a wall-clock limit: run without coverage (WO-129)
    public void LongDictationsAreCutQuickly()
    {
        var raw = new List<string>();
        var cleaned = new List<string>();
        for (var p = 0; p < 60; p++)
        {
            var words = string.Join(" ", Enumerable.Range(0, 50).Select(w => $"w{p}x{w}"));
            cleaned.Add($"Paragraph {p}. {words}.");
            raw.Add(p % 5 == 0 ? $"Um, paragraph {p}. {words}." : $"Paragraph {p}. {words}.");
        }
        var segments = Diff(string.Join("\n\n", raw), string.Join("\n\n", cleaned));
        Assert.NotNull(segments);
        var clock = Stopwatch.StartNew();
        var result = Blocks(segments);
        clock.Stop();
        Assert.True(result.IsLong);
        Assert.Equal(60, result.Paragraphs);
        Assert.Equal(12, result.ChangedParagraphs);
        Assert.Equal(12, result.Changes);
        // Every changed paragraph, its context and its collapse line: 36 blocks, not 60 paragraphs again.
        Assert.Equal(36, result.Items.Count);
        Assert.True(clock.ElapsedMilliseconds < 200, $"{clock.ElapsedMilliseconds} ms");
    }

    /// <summary>
    /// A comparison that changed in many places shows its first changed blocks and grows only on request, and a change is
    /// found by its number (Previous / Next).
    /// </summary>
    [Fact]
    public void ShownBlocksAreBoundedAndChangesAreFound()
    {
        var raw = new List<string>();
        var cleaned = new List<string>();
        for (var p = 0; p < 60; p++)
        {
            var words = string.Join(" ", Enumerable.Range(0, 50).Select(w => $"w{p}x{w}"));
            cleaned.Add($"Paragraph {p}. {words}.");
            raw.Add(p % 5 == 0 ? $"Um, paragraph {p}. {words}." : $"Paragraph {p}. {words}.");
        }
        var items = Blocks(Diff(string.Join("\n\n", raw), string.Join("\n\n", cleaned))!).Items;
        Assert.Equal(0, ShownCount(items, 0));
        Assert.Equal(3, ShownCount(items, 1));
        Assert.Equal(36, ShownCount(items, 12));
        Assert.Equal(36, ShownCount(items, ChangedBlocksShown));
        Assert.Equal(0, BlockIndex(items, 0));
        Assert.Equal(15, BlockIndex(items, 5));
        Assert.Equal(-1, BlockIndex(items, 12));
        Assert.Equal(6, ChangedBlocks(items, 15));
        Assert.Equal(5, ChangedBlocks(items, 14));
        Assert.Equal(12, ChangedBlocks(items, 99));
        Assert.Equal(0, ChangedBlocks([], 3));
    }
}
