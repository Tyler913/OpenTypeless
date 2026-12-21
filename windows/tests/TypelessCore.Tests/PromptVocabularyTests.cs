using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>
/// WO-87: a long vocabulary is cut to the terms a transcript needs before it goes in the clean-up's prompt
/// (testdata/vocabulary-prompt-cases.json, shared with the macOS tests).
/// </summary>
public class PromptVocabularyTests
{
    private static JsonObject Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata",
            "vocabulary-prompt-cases.json")))!.AsObject();

    private static List<string> Fillers(int from, int to) =>
        Enumerable.Range(from, Math.Max(0, to - from + 1)).Select(n => $"Filler{n:0000}").ToList();

    private static List<string> Strings(JsonNode? array) => array?.AsArray().Select(t => (string)t!).ToList() ?? [];

    [Fact]
    public void PicksFollowSharedCases()
    {
        var file = Cases();
        Assert.Equal((int)file["max"]!, VocabularyHints.MaxPromptVocabulary);
        var cases = file["cases"]!.AsArray();
        Assert.True(cases.Count >= 10);
        foreach (var c in cases)
        {
            var id = (string)c!["id"]!;
            var before = (int)c["before"]!;
            var after = (int)c["after"]!;
            var vocabulary = Fillers(1, before).Concat(Strings(c["terms"])).Concat(Fillers(before + 1, before + after)).ToList();
            var misheard = c["misheard"]?.AsArray().Select(m => new Correction((string)m!["heard"]!, (string)m["corrected"]!)).ToList();
            var picked = VocabularyHints.ForPrompt(vocabulary, (string)c["transcript"]!, misheard);
            if (c["unchanged"] is { } unchanged && (bool)unchanged)
            {
                Assert.True(vocabulary.SequenceEqual(picked), id);
                continue;
            }
            Assert.True((int)c["count"]! == picked.Count, $"{id}: {picked.Count}");
            foreach (var term in Strings(c["includes"])) Assert.True(picked.Contains(term), $"{id}: {term}");
            foreach (var term in Strings(c["excludes"])) Assert.False(picked.Contains(term), $"{id}: {term}");
            var first = Strings(c["first"]);
            Assert.True(first.SequenceEqual(picked.Take(first.Count)), id);
            // Kept in the list's own order.
            var positions = picked.Select(t => vocabulary.IndexOf(t)).ToList();
            Assert.True(positions.SequenceEqual(positions.Order()), id);
        }
    }

    /// <summary>
    /// The prompt itself: a short list goes in whole, byte for byte as before, and a long one only as picked, unless the
    /// eval asks for all of it.
    /// </summary>
    [Fact]
    public void ThePromptListsThePickedTerms()
    {
        var options = new PolishOptions("m", Vocabulary: Fillers(1, 400).Append("OpenRouter").ToList());
        var picked = ApiClient.PolishMessages("send it through open router", options)[0];
        Assert.Contains("OpenRouter", picked);
        Assert.DoesNotContain("Filler0001", picked);
        Assert.Contains("Filler0400", picked);
        Assert.Contains("Filler0001", ApiClient.PolishMessages("send it through open router", options with { FullVocabulary = true })[0]);
        var cap = new PolishOptions("m", Vocabulary: Fillers(1, 150));
        Assert.Equal(ApiClient.PolishMessages("hi", cap with { FullVocabulary = true }), ApiClient.PolishMessages("hi", cap));
    }

    /// <summary>A question's selection counts as what was said.</summary>
    [Fact]
    public void AQuestionsSelectionCounts()
    {
        var options = new PolishOptions("m", Vocabulary: Fillers(1, 400).Prepend("Zettelkasten").ToList(), Ask: true,
                                        Selection: "My Zettelkasten has 300 notes.");
        Assert.Contains("Zettelkasten", ApiClient.PolishMessages("what is this?", options)[0]);
    }
}
