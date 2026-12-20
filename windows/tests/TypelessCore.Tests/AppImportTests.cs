using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-62: other dictation apps' exports read the same way on both platforms (testdata/app-import-cases.json).</summary>
public class AppImportTests
{
    private static string TestData([CallerFilePath] string source = "") =>
        Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata");

    private static JsonObject Cases() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(TestData(), "app-import-cases.json")))!.AsObject();

    private static AppImport.Source Source(string name) => name switch
    {
        "wisprFlow" => AppImport.Source.WisprFlow,
        "voiceInk" => AppImport.Source.VoiceInk,
        "aquaVoice" => AppImport.Source.AquaVoice,
        _ => throw new ArgumentException(name),
    };

    private static List<string> Strings(JsonNode? array) => array!.AsArray().Select(t => (string)t!).ToList();

    private static List<Snippet> Snippets(JsonNode? array) =>
        array!.AsArray().Select(s => new Snippet { Trigger = (string)s!["trigger"]!, Expansion = (string)s["expansion"]! }).ToList();

    [Fact]
    public void ReadsMatchSharedCases()
    {
        foreach (var item in Cases()["reads"]!.AsArray())
        {
            string text, extension;
            if (item!["file"] is { } file)
            {
                // The file's bytes, decoded the way the import decodes a picked file.
                text = VocabularyTransfer.Decode(File.ReadAllBytes(Path.Combine(TestData(), "app-import", (string)file!)))!;
                extension = Path.GetExtension((string)file!).TrimStart('.');
            }
            else
            {
                text = (string)item["input"]!;
                extension = (string)item["extension"]!;
            }
            var read = AppImport.Read(text, extension, Source((string)item["source"]!));
            var label = item.ToJsonString();
            if (item["expected"] is not JsonObject expected)
            {
                Assert.True(read == null, label);
                continue;
            }
            Assert.True(read != null, label);
            Assert.Equal(Strings(expected["entries"]), read!.Entries);
            Assert.Equal(Snippets(expected["snippets"]).Select(s => (s.Trigger, s.Expansion)), read.Snippets.Select(s => (s.Trigger, s.Expansion)));
            Assert.Equal((int)expected["unusable"]!, read.Unusable);
            Assert.Equal((int)expected["unreadable"]!, read.Unreadable);
        }
    }

    [Fact]
    public void SnippetPlansMatchSharedCases()
    {
        foreach (var item in Cases()["snippetPlans"]!.AsArray())
        {
            var plan = AppImport.PlanSnippets(Snippets(item!["imported"]), Snippets(item["existing"]));
            Assert.Equal(Strings(item["added"]), plan.Added.Select(s => s.Trigger));
            Assert.Equal((int)item["known"]!, plan.Known);
            Assert.Equal((int)item["conflicting"]!, plan.Conflicting);
            Assert.Equal((int)item["tooLong"]!, plan.TooLong);
        }
    }

    [Fact]
    public void ImportedPairsPlanLikeTheVocabulary()
    {
        // A Wispr Flow dictionary into a vocabulary that already has one of its pairs, typed with another arrow.
        var read = AppImport.Read("Whisper Flow,Wispr Flow\nTypeList,Typeless\n", "csv", AppImport.Source.WisprFlow)!;
        var plan = VocabularyTransfer.Plan(read.Entries, ["typelist -> typeless"]);
        Assert.Equal(["Whisper Flow → Wispr Flow"], plan.Added);
        Assert.Equal(1, plan.Known);
    }

    [Fact]
    public void JsonWithARepeatedKeyIsNotRead()
    {
        Assert.Null(AppImport.Read("[{\"name\": \"a\", \"name\": \"b\", \"text\": \"c\"}]", "json", AppImport.Source.WisprFlow));
    }
}
