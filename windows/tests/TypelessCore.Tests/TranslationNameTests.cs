using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>
/// WO-111: one name for a translation target. A listed language in the UI language's name wherever a sentence, a chord or
/// the panel says it; the panel's target as one unbreakable run with its arrow. The same on both platforms.
/// </summary>
public class TranslationNameTests
{
    /// <summary>testdata/translation-name-cases.json, shared with the macOS tests.</summary>
    private static JsonNode Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "translation-name-cases.json")))!;

    private static AppLanguage Ui(string raw)
    {
        var ui = Localization.ParseLanguage(raw);
        Assert.True(raw == "system" || ui != AppLanguage.System, raw);
        return ui;
    }

    [Fact]
    public void Names()
    {
        var cases = Cases()["names"]!.AsArray();
        // Every listed language in every UI language.
        Assert.Equal(TranslationLanguages.All.Length * Localization.Supported.Length, cases.Count);
        foreach (var item in cases)
        {
            var ui = Ui((string)item!["ui"]!);
            var code = (string)item["target"]!;
            var language = TranslationLanguages.All.Single(l => l.Code() == code);
            Assert.Equal((string)item["name"]!, language.LocalizedName(ui));
        }
    }

    [Fact]
    public void Targets()
    {
        foreach (var item in Cases()["targets"]!.AsArray())
        {
            var ui = Ui((string)item!["ui"]!);
            var target = TranslationTarget.From((string)item["id"]!);
            Assert.NotNull(target);
            Assert.True((string)item["localized"]! == target!.LocalizedName(ui), (string)item["name"]!);
            Assert.True((string)item["display"]! == target.DisplayName, (string)item["name"]!);
        }
    }

    [Fact]
    public void UnbreakableAndCaptions()
    {
        var root = Cases();
        foreach (var item in root["unbreakable"]!.AsArray())
            Assert.Equal((string)item!["run"]!, TranslationTarget.Unbreakable((string)item["text"]!));
        foreach (var item in root["captions"]!.AsArray())
            Assert.Equal((string)item!["caption"]!, TranslationTarget.ChordCaption((string)item["keys"]!, (string)item["name"]!));
    }

    /// <summary>Translate's row in the panel says what has room there (WO-204).</summary>
    [Fact]
    public void ThePanelsWordsFit()
    {
        foreach (var item in Cases()["panel"]!.AsArray())
        {
            var room = (int)item!["room"]!;
            var target = TranslationTarget.From((string)item["id"]!)!;
            var ends = item["ends"]!.AsArray().Select(end => (string)end!).ToList();
            var words = target.PanelWords(ends, Ui((string)item["ui"]!),
                                          (name, end) => (name + end).Count(character => character != '\u2060') <= room);
            Assert.Equal(((string)item["target"]!, (string)item["end"]!), words);
        }
    }
}
