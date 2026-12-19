using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-51: what a long settings list keeps while its search field holds text, the same on both platforms.</summary>
public class ListFilterTests
{
    /// <summary>testdata/list-filter-cases.json, shared with the macOS tests.</summary>
    private static JsonArray Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "list-filter-cases.json")))!["cases"]!.AsArray();

    [Fact]
    public void SharedCases()
    {
        var cases = Cases();
        Assert.NotEmpty(cases);
        foreach (var item in cases)
        {
            var text = (string)item!["text"]!;
            var query = (string)item["query"]!;
            Assert.True((bool)item["matches"]! == ListFilter.Matches(text, query), $"“{text}” / “{query}”");
        }
    }

    [Fact]
    public void FilterKeepsTheOrderAndAnEmptyQueryKeepsAll()
    {
        string[] names = ["OpenAI", "Groq", "Open WebUI", "DeepSeek"];
        Assert.Equal(names, ListFilter.Filter(names, "  ", n => n));
        Assert.Equal(["OpenAI", "Open WebUI"], ListFilter.Filter(names, "open", n => n));
        Assert.Empty(ListFilter.Filter(names, "zzz", n => n));
    }
}
