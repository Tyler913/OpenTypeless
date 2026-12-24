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
            var starters = Strings(item!["starters"]).Select(name => new CustomModes.Starter(name, name, "Do " + name)).ToList();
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

    [Fact]
    public void DragsFollowSharedCases()
    {
        foreach (var item in Cases("drags"))
        {
            var after = ModeList.MovedTo((string)item!["move"]!, (int)item["to"]!, Named(item["modes"])).Select(mode => mode.Id).ToList();
            Assert.True(Strings(item["expected"]).SequenceEqual(after), $"{item["name"]}: {string.Join(", ", after)}");
        }
    }

    /// <summary>"=email": the starter's own instruction, in the language of the run.</summary>
    private static string Instruction(string text) =>
        text.StartsWith('=') ? CustomModes.Starters.Single(starter => starter.Id == text[1..]).Instruction : text;

    [Fact]
    public void IconsFollowSharedCases()
    {
        foreach (var item in Cases("icons"))
        {
            var mode = new CustomMode("A", "Mine", Instruction((string)item!["instruction"]!)) { Starter = (string?)item["starter"] };
            Assert.True((string)item["icon"]! == ModeIcons.Of(mode).ToString().ToLowerInvariant(), (string)item["name"]!);
        }
        // Every starter has one, and a different one.
        var icons = CustomModes.Starters.Select(starter => ModeIcons.OfStarter(starter.Id)).ToList();
        Assert.DoesNotContain(null, icons);
        Assert.Equal(icons.Count, icons.Distinct().Count());
    }

    [Fact]
    public void LinesFollowSharedCases()
    {
        foreach (var item in Cases("lines"))
        {
            var mode = new CustomMode("A", "Mine", Instruction((string)item!["instruction"]!));
            var line = (string?)item["line"] ?? CustomModes.Starters.Single(starter => starter.Id == (string)item["starter"]!).Line;
            Assert.True(line == ModeList.LineOf(mode), (string)item["name"]!);
        }
    }

    /// <summary>WO-202: a copy's name and place, and that it has everything the mode has but its ID.</summary>
    [Fact]
    public void CopiesFollowSharedCases()
    {
        foreach (var item in Cases("copies"))
        {
            var name = (string)item!["name"]!;
            var modes = Strings(item["modes"]).Select(mode => new CustomMode(mode, mode, $"Do {mode}.", false, ModeContext.Clipboard,
                "a-model", "gemini", ModeExamples.KeptList([new ModeExample("a", "b")]))).ToList();
            var id = (string)item["copy"]!;
            var after = ModeList.Duplicating(id, "NEW", modes);
            if (item["expected"] is null)
            {
                Assert.True(after is null, name);
                continue;
            }
            Assert.NotNull(after);
            Assert.True(Strings(item["expected"]).SequenceEqual(after.Select(mode => mode.Name)), $"{name}: {string.Join(", ", after.Select(mode => mode.Name))}");
            var original = modes.Single(mode => mode.Id == id);
            var copy = after.Single(mode => mode.Id == "NEW");
            Assert.Null(CustomModes.Validate(copy.Name, copy.Instruction, modes));
            Assert.Equal(original, copy with { Id = original.Id, Name = original.Name });
        }
    }

    /// <summary>WO-202: each starter's own line, short enough for one line at the chooser's width in every language.</summary>
    [Fact]
    public void StartersHaveALineOfTheirOwn()
    {
        var starters = CustomModes.Starters;
        foreach (var starter in starters)
        {
            Assert.False(string.IsNullOrEmpty(starter.Line) || starter.Line.Contains('\n'), starter.Name);
            Assert.True(starter.Line.Length <= 40, starter.Line);
        }
        Assert.Equal(starters.Count, starters.Select(starter => starter.Line).Distinct().Count());
        Assert.Equal(starters.Select(starter => starter.Line), ModeList.Examples(starters, []).Select(example => example.Line));
    }
}
