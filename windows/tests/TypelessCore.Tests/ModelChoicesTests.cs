using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-189: what a model picker lists, the same on both platforms (testdata/model-choice-cases.json).</summary>
public class ModelChoicesTests
{
    private static JsonArray Cases(string section, [CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata",
                                                     "model-choice-cases.json")))![section]!.AsArray();

    [Fact]
    public void SectionsFollowSharedCases()
    {
        foreach (var item in Cases("cases"))
        {
            var name = (string)item!["name"]!;
            var models = item["models"]!.AsArray().Select(m => new ModelInfo((string)m![0]!, (string)m[1]!)).ToList();
            var recent = ModelChoices.Recent(item["used"]!.AsArray().Select(m => (string?)m), models);
            var sections = ModelChoices.Of(models, recent, (string)item["query"]!);
            Assert.True(item["recent"]!.AsArray().Select(m => (string)m!).SequenceEqual(sections.Recent), $"{name}: {string.Join(", ", sections.Recent)}");
            Assert.True(item["others"]!.AsArray().Select(m => (string)m!).SequenceEqual(sections.Others), $"{name}: {string.Join(", ", sections.Others)}");
        }
    }

    [Fact]
    public void ShortNamesFollowSharedCases()
    {
        foreach (var item in Cases("shortNames")) Assert.Equal((string)item!["short"]!, ModelChoices.ShortName((string)item["id"]!));
    }

    [Fact]
    public void RowNamesFollowSharedCases()
    {
        foreach (var item in Cases("rowNames"))
        {
            var ids = item!["models"]!.AsArray().Select(m => (string)m!).ToList();
            var shared = ModelChoices.SharedNames(ids.Select(id => new ModelInfo(id, id)).ToList());
            Assert.Equal(item["names"]!.AsArray().Select(m => (string)m!), ids.Select(id => ModelChoices.RowName(id, shared)));
        }
    }

    [Fact]
    public void EnterTakesTheModelMeant()
    {
        foreach (var item in Cases("entered"))
        {
            var models = item!["models"]!.AsArray().Select(m => new ModelInfo((string)m!, (string)m!)).ToList();
            var recent = item["recent"]?.AsArray().Select(m => (string)m!).ToList() ?? [];
            var entered = ModelChoices.Entered((string)item["typed"]!, (string?)item["current"] ?? "", models, recent);
            Assert.True((string)item["becomes"]! == entered, $"{(string)item["name"]!}: {entered}");
        }
    }

    [Fact]
    public void PricesFollowSharedCases()
    {
        foreach (var item in Cases("prices"))
        {
            var price = new ModelPrice((double?)item!["input"], (double?)item["output"]);
            var shown = (bool)item["shown"]!;
            Assert.Equal(shown, ModelChoices.Price(price) is not null);
            Assert.Equal(shown, ModelChoices.PriceLine(price) is not null);
            if (!shown) continue;
            Assert.Equal($"{UsageFormat.Rate(price.InputPerMillion!.Value)} · {UsageFormat.Rate(price.OutputPerMillion!.Value)}", ModelChoices.Price(price));
        }
        Assert.Null(ModelChoices.Price(null));
    }
}
