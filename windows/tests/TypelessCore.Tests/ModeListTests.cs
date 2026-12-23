using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-188: the speaker's modes as a list, the same on both platforms (testdata/mode-list-cases.json).</summary>
public class ModeListTests
{
    private static JsonArray Cases(string section, [CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata",
                                                     "mode-list-cases.json")))![section]!.AsArray();

    private static List<string> Strings(JsonNode? node) => node!.AsArray().Select(n => (string)n!).ToList();

    private static List<CustomMode> Named(JsonNode? names) =>
        Strings(names).Select(name => new CustomMode(name, name, "Do it.")).ToList();

    [Fact]
    public void ExamplesFollowSharedCases()
    {
        foreach (var item in Cases("examples"))
        {
            var starters = Strings(item!["starters"]).Select(name => new CustomModes.Starter(name, "Do " + name)).ToList();
            var examples = ModeList.Examples(starters, Named(item["modes"]));
            Assert.Equal(starters.Select(s => (s.Name, s.Instruction)), examples.Select(e => (e.Name, e.Instruction)));
            Assert.True(Strings(item["added"]).SequenceEqual(examples.Where(e => e.IsAdded).Select(e => e.Name)), (string)item["name"]!);
        }
    }

    [Fact]
    public void FreeNamesFollowSharedCases()
    {
        foreach (var item in Cases("freeNames"))
        {
            var modes = Named(item!["modes"]);
            var name = ModeList.FreeName((string)item["wanted"]!, modes);
            Assert.True((string)item["expected"]! == name, $"{item["name"]}: {name}");
            Assert.Null(CustomModes.Validate(name, "Do it.", modes));
        }
        // Every example's name, twice over, in the language of the run.
        foreach (var starter in CustomModes.Starters)
        {
            var taken = new List<CustomMode> { new("A", starter.Name, starter.Instruction) };
            Assert.Null(CustomModes.Validate(ModeList.FreeName(starter.Name, taken), starter.Instruction, taken));
        }
    }

    [Fact]
    public void BlankModesFollowSharedCases()
    {
        foreach (var item in Cases("blank"))
        {
            var instruction = (string)item!["instruction"]! == "LONG" ? new string('x', CustomModes.InstructionLimit + 1) : (string)item["instruction"]!;
            Assert.True((bool)item["kept"]! == ModeList.KeepsBlank(instruction), (string)item["name"]!);
        }
    }

    [Fact]
    public void MovesFollowSharedCases()
    {
        foreach (var item in Cases("moves"))
        {
            var name = (string)item!["name"]!;
            var modes = Named(item["modes"]);
            var id = (string)item["move"]!;
            var steps = (int)item["by"]!;
            Assert.True((bool)item["moved"]! == ModeList.CanMove(id, steps, modes), name);
            var after = ModeList.Moved(id, steps, modes).Select(mode => mode.Id).ToList();
            Assert.True(Strings(item["expected"]).SequenceEqual(after), $"{name}: {string.Join(", ", after)}");
        }
    }
}
