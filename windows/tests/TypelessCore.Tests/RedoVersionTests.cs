using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-142: the earlier versions a Redo keeps, the same on both platforms (testdata/redo-version-cases.json).</summary>
public class RedoVersionTests : EnglishUi
{
    private static JsonObject File(string name, [CallerFilePath] string source = "") =>
        JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", name)))!.AsObject();

    private static EarlierVersion Version(JsonNode? node) => new() { Text = (string)node!["text"]!, Label = (string)node["label"]! };

    private static List<EarlierVersion>? Versions(JsonNode? node) =>
        node?.GetValueKind() == JsonValueKind.Array ? node.AsArray().Select(Version).ToList() : null;

    private static string? Text(JsonNode? node) => node?.GetValueKind() == JsonValueKind.String ? (string)node! : null;

    /// <summary>Text and label, as the cases compare them.</summary>
    private static List<(string, string)> Shown(IEnumerable<EarlierVersion> versions) => versions.Select(v => (v.Text, v.Label)).ToList();

    [Fact]
    public void Push()
    {
        var cases = File("redo-version-cases.json");
        Assert.Equal(RedoVersions.Limit, (int)cases["limit"]!);
        var push = cases["push"]!.AsArray();
        Assert.True(push.Count >= 6);
        foreach (var item in push)
        {
            var name = (string)item!["name"]!;
            var result = RedoVersions.Push(Version(item["earlier"]), Versions(item["versions"])!, Text(item["current"]));
            Assert.True(Shown(Versions(item["expected"])!).SequenceEqual(Shown(result)), name);
        }
    }

    [Fact]
    public void LoadedFromAnOlderVersion()
    {
        foreach (var item in File("redo-version-cases.json")["loaded"]!.AsArray())
        {
            var name = (string)item!["name"]!;
            var result = RedoVersions.Loaded(Versions(item["versions"]), Text(item["redoneFrom"]), (string)item["label"]!);
            Assert.True(Shown(Versions(item["expected"])!).SequenceEqual(Shown(result)), name);
        }
    }

    [Fact]
    public void UseThisVersion()
    {
        foreach (var item in File("redo-version-cases.json")["use"]!.AsArray())
        {
            var name = (string)item!["name"]!;
            var result = RedoVersions.Use((int)item["index"]!, Versions(item["versions"])!, Version(item["current"]));
            if (item["chosen"] is null)
            {
                Assert.True(result is null, name);
                continue;
            }
            Assert.NotNull(result);
            Assert.True(Version(item["chosen"]) == result!.Value.Chosen, name);
            Assert.True(Shown(Versions(item["expected"])!).SequenceEqual(Shown(result.Value.Versions)), name);
        }
    }

    [Fact]
    public void FoldedAtSixLines()
    {
        var cases = File("redo-version-cases.json");
        Assert.Equal(RedoVersions.FoldedLines, (int)cases["foldedLines"]!);
        Assert.Equal(RedoVersions.CharactersPerLine, (int)cases["charactersPerLine"]!);
        foreach (var item in cases["folds"]!.AsArray())
        {
            Assert.True((bool)item!["folds"]! == RedoVersions.Folds((string)item["text"]!), (string)item["name"]!);
        }
    }

    [Fact]
    public void Labels()
    {
        var german = new TranslationTarget(TranslationLanguage.German);
        Assert.Equal("Email reply", RedoVersions.Label(" Email reply ", german, false, PolishStrength.Standard));
        Assert.Equal("Translated · " + german.LocalizedName(), RedoVersions.Label(null, german, false, PolishStrength.Standard));
        Assert.Equal("As said", RedoVersions.Label(null, null, true, PolishStrength.Standard));
        Assert.Equal("As said", RedoVersions.Label("  ", null, false, PolishStrength.Off));
        Assert.Equal("Clean-up · Standard", RedoVersions.Label(null, null, false, PolishStrength.Standard));
        Assert.Equal("Clean-up · Polished", RedoVersions.Label(null, null, false, PolishStrength.Polished));
    }

    [Fact]
    public void AVersionRoundTripsThroughJson()
    {
        var version = new EarlierVersion
        {
            Text = "Hi Sam,", Label = "Email reply", At = new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero), PolishedText = "Hi Sam,",
            Mode = CustomModes.RecordMode, CustomModeName = "Email reply", CustomModeId = "snapshot-mode-email",
        };
        var json = JsonSerializer.Serialize(version);
        Assert.Contains("\"customModeID\"", json);
        Assert.DoesNotContain("insertedText", json);
        Assert.Equal(version, JsonSerializer.Deserialize<EarlierVersion>(json));
        // As macOS writes one: the keys it has, a date in ISO 8601.
        var mac = JsonSerializer.Deserialize<EarlierVersion>("{\"text\":\"A\",\"label\":\"As said\",\"at\":\"2026-12-22T10:00:00Z\"}")!;
        Assert.Equal("A", mac.Text);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero), mac.At);
    }
}
