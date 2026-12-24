using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-201: the sample at the top of a mode's page, the same on both platforms (testdata/mode-sample-cases.json).</summary>
public class ModeSampleTests
{
    private static JsonArray Cases(string section, [CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata",
                                                     "mode-sample-cases.json")))![section]!.AsArray();

    private static AppLanguage Language(JsonNode? raw) => TypelessCore.Localization.ParseLanguage((string)raw!);

    /// <summary>The sentence in <paramref name="language"/>, as a translation into it shows it.</summary>
    private static string Sentence(AppLanguage language) =>
        ModeSamples.Translation(language == AppLanguage.Zh ? "zh-Hans" : language.RawValue(),
                                language == AppLanguage.En ? AppLanguage.De : AppLanguage.En).Got;

    private static ModeExample? Pair(JsonNode? node) => node is null ? null : new ModeExample((string)node[0]!, (string)node[1]!);

    [Fact]
    public void TranslationsFollowSharedCases()
    {
        var languages = TypelessCore.Localization.Supported;
        Assert.Equal(languages.Count(), languages.Select(Sentence).Distinct().Count());
        foreach (var item in Cases("translations"))
        {
            var name = (string)item!["name"]!;
            var sample = ModeSamples.Translation((string)item["target"]!, Language(item["ui"]));
            Assert.True(Sentence(Language(item["said"])) == sample.Said, name);
            Assert.True(Sentence(Language(item["got"])) == sample.Got, name);
            Assert.True(sample.Said != sample.Got, name);
        }
    }

    [Fact]
    public void OwnModesFollowSharedCases()
    {
        foreach (var item in Cases("own"))
        {
            var starter = Pair(item!["starter"]) is { } pair ? new ModeSample(pair.Said, pair.Wanted) : null;
            var sample = ModeSamples.Own(item["examples"]!.AsArray().Select(node => Pair(node)!), Pair(item["trial"]), starter);
            var expected = Pair(item["expected"]) is { } wanted ? new ModeSample(wanted.Said, wanted.Wanted) : null;
            Assert.True(expected == sample, $"{item["name"]}: {sample?.Said} / {sample?.Got}");
        }
        Assert.Null(ModeSamples.Own(null, null, null));
    }

    /// <summary>4.0: whole, on the stage.</summary>
    [Fact]
    public void TriedModesFollowSharedCases()
    {
        foreach (var item in Cases("tried"))
        {
            var starter = Pair(item!["starter"]) is { } pair ? new ModeSample(pair.Said, pair.Wanted) : null;
            var expected = Pair(item["expected"]) is { } wanted ? new ModeSample(wanted.Said, wanted.Wanted) : null;
            Assert.True(expected == ModeSamples.Tried(item["examples"]!.AsArray().Select(node => Pair(node)!), starter), (string)item["name"]!);
        }
        Assert.Null(ModeSamples.Tried(null, null));
    }

    /// <summary>WO-223: a line of its own each, so the last one always has its place.</summary>
    [Fact]
    public void AResultsLinesFollowSharedCases()
    {
        foreach (var item in Cases("lines"))
            Assert.Equal(item!["lines"]!.AsArray().Select(line => new ModeSamples.Line((string)line![0]!, (int)line[1]!)), ModeSamples.Lines((string)item["got"]!));
    }

    /// <summary>WO-223: a mode made from a starter keeps its sample once its instruction is another, after it's read again too.</summary>
    [Fact]
    public void AModeKeepsItsStartersSample()
    {
        foreach (var item in Cases("starters"))
        {
            var mode = new CustomMode("x", "X", Asked((string)item!["instruction"]!), Starter: (string?)item["starter"]);
            var wanted = CustomModes.Starters.FirstOrDefault(starter => starter.Id == (string?)item["sample"]);
            Assert.True(ModeSamples.Starter(mode) == (wanted is null ? null : new ModeSample(wanted.Said, wanted.Wanted)), (string)item["name"]!);
        }
        foreach (var starter in CustomModes.Starters)
        {
            var made = new CustomMode("x", starter.Name, starter.Instruction);
            // Its name alone changes nothing; the first letter typed in the instruction notes it, the next ones leave it.
            Assert.Null(CustomModes.Edited(made, "Another", starter.Instruction, [made]).Mode.Starter);
            var edited = CustomModes.Edited(made, starter.Name, starter.Instruction + " B", [made]).Mode;
            edited = CustomModes.Edited(edited, starter.Name, "Do something else.", [edited]).Mode;
            Assert.Equal(starter.Id, edited.Starter);
            var read = Assert.Single(CustomModes.Decode(CustomModes.Encode([edited])).Modes);
            Assert.Equal(edited, read);
            Assert.Equal(new ModeSample(starter.Said, starter.Wanted), ModeSamples.Starter(read));
        }
        var own = new CustomMode("x", "X", "Do as I say.");
        Assert.Null(CustomModes.Edited(own, "X", CustomModes.Starters[0].Instruction, [own]).Mode.Starter);

        static string Asked(string text) => text.StartsWith('=') ? CustomModes.Starters.Single(starter => starter.Id == text[1..]).Instruction : text;
    }

    /// <summary>A mode made from a starter has its sample while its instruction is the starter's.</summary>
    [Fact]
    public void StartersHaveASample()
    {
        foreach (var starter in CustomModes.Starters)
        {
            var sample = ModeSamples.Starter($" {starter.Instruction}\n");
            Assert.Equal(new ModeSample(starter.Said, starter.Wanted), sample);
            // Whole on the page: said on a line, the result on three.
            var shown = ModeSamples.Own(null, null, sample)!;
            Assert.Equal(starter.Said, shown.Said);
            Assert.False(shown.Got.EndsWith('…'), starter.Name);
        }
        Assert.Null(ModeSamples.Starter(CustomModes.Starters[0].Instruction + " Be brief."));
        Assert.Null(ModeSamples.Starter(""));
        Assert.Equal(["email", "bullets", "meeting", "formal", "prompt", "commit"], CustomModes.Starters.Select(s => s.Id));
        Assert.NotNull(ModeSamples.Edit.Selected);
        Assert.Null(ModeSamples.Ask.Selected);
        Assert.Equal(nameof(ModeSample), ModeSamples.Ask.ToString());
    }
}
