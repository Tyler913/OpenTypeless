using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>The mark beside a provider and a model: the same on both platforms (testdata/logo-cases.json).</summary>
public class ModelLogoTests
{
    private static JsonNode Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "logo-cases.json")))!;

    [Fact]
    public void ModelsTakeTheMarkTheirNameSays()
    {
        foreach (var item in Cases()["models"]!.AsArray())
        {
            var model = (string)item!["model"]!;
            var expected = (string?)item["logo"];
            Assert.True(ModelLogo.ForModel(model) == expected, $"{model}: {ModelLogo.ForModel(model) ?? "null"}, not {expected ?? "null"}");
        }
    }

    [Fact]
    public void ProvidersTakeTheirOwnMark()
    {
        var providers = Cases()["providers"]!.AsObject();
        Assert.Equal(ProviderIdExtensions.All.Length, providers.Count);
        foreach (var id in ProviderIdExtensions.All)
            Assert.Equal((string?)providers[id.RawValue()], ModelLogo.ForProvider(id));
    }

    [Fact]
    public void MonochromeMarksAreTheSharedOnes()
    {
        var expected = Cases()["monochrome"]!.AsArray().Select(n => (string)n!).Order(StringComparer.Ordinal);
        Assert.Equal(expected, ModelLogo.Monochrome.Order(StringComparer.Ordinal));
    }

    private static string Root([CallerFilePath] string source = "") => Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..");

    [Fact]
    public void EveryMarkHasItsFiles()
    {
        var root = Root();
        var cases = Cases();
        var logos = cases["models"]!.AsArray().Select(n => (string?)n!["logo"])
            .Concat(cases["providers"]!.AsObject().Select(p => (string?)p.Value))
            .Concat(ModelLogo.Monochrome).OfType<string>().Distinct();
        foreach (var logo in logos)
        {
            Assert.True(File.Exists(Path.Combine(root, "windows", "src", "OpenTypeless", "Assets", "Logos", logo + ".png")), logo);
            Assert.True(File.Exists(Path.Combine(root, "macos", "Resources", "Logos", logo + ".pdf")), logo);
            if (ModelLogo.Monochrome.Contains(logo))
                Assert.True(File.Exists(Path.Combine(root, "windows", "src", "OpenTypeless", "Assets", "Logos", logo + "-dark.png")), logo);
        }
    }
}
