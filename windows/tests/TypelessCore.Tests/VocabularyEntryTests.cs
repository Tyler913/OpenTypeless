using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using TypelessCore;

namespace TypelessCore.Tests;

/// <summary>WO-60: vocabulary entries and their "heard → written" pairs, on testdata/vocabulary-entry-cases.json (shared with macOS).</summary>
public class VocabularyEntryTests
{
    internal static JsonObject Fixture([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "vocabulary-entry-cases.json")))!
            .AsObject();

    private static List<Correction> Pairs(JsonNode list) =>
        list.AsArray().Select(n => new Correction((string)n!["heard"]!, (string)n["written"]!)).ToList();

    [Fact]
    public void ParsesSharedCases()
    {
        foreach (var node in Fixture()["parse"]!.AsArray())
        {
            var entry = VocabularyEntry.Parse((string)node!["text"]!);
            Assert.Equal((string?)node["heard"], entry.Heard);
            Assert.Equal((string)node["term"]!, entry.Term);
            Assert.Equal((string)node["stored"]!, entry.Text);
            Assert.Equal((string)node["stored"]!, VocabularyEntry.Normalized((string)node["text"]!));
        }
    }

    [Fact]
    public void ReplacesSharedCases()
    {
        var file = Fixture();
        var shared = Pairs(file["pairs"]!);
        var cases = file["replace"]!.AsArray();
        Assert.True(cases.Count >= 20);
        foreach (var node in cases)
        {
            var pairs = node!["pairs"] is { } own ? Pairs(own) : shared;
            var (text, count) = VocabularyEntry.Replace((string)node["text"]!, pairs);
            var expected = (string)node["expected"]!;
            Assert.True(string.Equals(expected, text, StringComparison.Ordinal), $"{node["id"]}: expected “{expected}”, got “{text}”");
            Assert.True((int)node["count"]! == count, $"{node["id"]}: expected {node["count"]} changes, got {count}");
        }
    }

    /// <summary>WO-65: a pair applied to its own result changes nothing, so a clean-up that already followed the hint
    /// isn't doubled ("Jim Smith Smith"). Only a chain of pairs is exempt (searched once).</summary>
    [Fact]
    public void ReplacingTwiceIsReplacingOnce()
    {
        var file = Fixture();
        var shared = Pairs(file["pairs"]!);
        foreach (var node in file["replace"]!.AsArray())
        {
            if (node!["idempotent"] is { } flag && !(bool)flag!) continue;
            var pairs = node["pairs"] is { } own ? Pairs(own) : shared;
            var once = VocabularyEntry.Replace((string)node["text"]!, pairs).Text;
            var (twice, count) = VocabularyEntry.Replace(once, pairs);
            Assert.True(string.Equals(once, twice, StringComparison.Ordinal), $"{node["id"]}: “{once}” became “{twice}”");
            Assert.True(count == 0, $"{node["id"]}: {count} changes the second time");
        }
    }

    /// <summary>The hints get the written side; the pairs come out in order; a plain term is no pair.</summary>
    [Fact]
    public void TermsAndPairsOfAVocabulary()
    {
        List<string> entries = ["Claude", "TypeList → Typeless", "克劳德 -> Claude", "张三"];
        Assert.Equal(["Claude", "Typeless", "Claude", "张三"], VocabularyEntry.Terms(entries));
        Assert.Equal([new Correction("TypeList", "Typeless"), new Correction("克劳德", "Claude")], VocabularyEntry.Pairs(entries));
        Assert.Empty(VocabularyEntry.Pairs(["Claude", "OpenRouter"]));
    }

    /// <summary>Snippets still take the full stop after a trigger said alone; pairs don't (the shared engine's two modes).</summary>
    [Fact]
    public void SnippetsKeepTheirOwnPunctuationRules()
    {
        Assert.Equal("Typeless", SnippetExpander.Expand("TypeList.", [new Snippet { Trigger = "TypeList", Expansion = "Typeless" }]));
        Assert.Equal("Typeless.", VocabularyEntry.Replace("TypeList.", [new Correction("TypeList", "Typeless")]).Text);
    }
}

/// <summary>WO-60: which learned misheard forms Vocabulary offers to turn into a pair (shared cases).</summary>
public class PairProposalTests
{
    [Fact]
    public void ProposesSharedCases()
    {
        var proposals = VocabularyEntryTests.Fixture()["proposals"]!;
        var common = proposals["commonWords"]!.AsArray().Select(w => (string)w!).ToHashSet();
        foreach (var node in proposals["cases"]!.AsArray())
        {
            var heard = (string)node!["heard"]!;
            var term = (string)node["term"]!;
            var pair = CorrectionLearner.ProposedPair(heard, term, common.Contains);
            Assert.True((bool)node["pair"]! == (pair != null), $"{heard} → {term}");
            if (pair != null) Assert.Equal(new Correction(heard.Trim(), term.Trim()), pair);
        }
    }
}
