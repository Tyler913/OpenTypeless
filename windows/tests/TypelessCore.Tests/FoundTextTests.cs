using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>Where a search's rows hold what was typed, the same on both platforms.</summary>
public class FoundTextTests
{
    /// <summary>testdata/found-text-cases.json, shared with the macOS tests.</summary>
    private static JsonArray Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "found-text-cases.json")))!["cases"]!.AsArray();

    [Fact]
    public void SharedCases()
    {
        var cases = Cases();
        Assert.NotEmpty(cases);
        foreach (var item in cases)
        {
            var text = (string)item!["text"]!;
            var found = FoundText.In(text, (string)item["query"]!, (bool)item["wordStarts"]!);
            Assert.Equal((string?)item["found"], found is var (start, length) ? text.Substring(start, length) : null);
        }
    }

    /// <summary>Half an emoji, as a text box holds it for a moment, is no character typed and doesn't throw.</summary>
    [Fact]
    public void HalfASurrogatePairIsPassedOver()
    {
        Assert.Equal((1, 2), FoundText.In("\uD83Dab", "ab"));
        Assert.Null(FoundText.In("ab", "\uD83D"));
    }
}
