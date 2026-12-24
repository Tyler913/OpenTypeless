using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-216: what the Modes page shows beside the modes' own texts, the same on both platforms (testdata).</summary>
public class ModesPageTests
{
    private static JsonArray Cases(string file, string section, [CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", file)))![section]!.AsArray();

    [Fact]
    public void AModesIconIsItsStarters()
    {
        foreach (var item in Cases("mode-icon-cases.json", "icons"))
        {
            var text = (string)item!["instruction"]!;
            var instruction = CustomModes.Starters.FirstOrDefault(starter => starter.Id == text)?.Instruction ?? text;
            var mode = CustomMode.New("A", instruction) with { Starter = (string?)item["starter"] };
            Assert.True((string)item["icon"]! == ModeIcons.Of(mode).RawValue(), (string)item["name"]!);
        }
        // Every ready-made mode has one of its own.
        var icons = CustomModes.Starters.Select(starter => ModeIcons.Parse(starter.Id)).ToList();
        Assert.DoesNotContain(ModeIcon.Own, icons);
        Assert.Equal(icons.Count, icons.Distinct().Count());
    }

    [Fact]
    public void AskedLatelyFollowsSharedCases()
    {
        foreach (var item in Cases("asked-lately-cases.json", "lists"))
        {
            var records = item!["records"]!.AsArray().Select(record => new AskedLately.Candidate((string)record!["id"]!,
                Enum.Parse<HistoryPruning.Kind>((string)record["status"]!, ignoreCase: true),
                HistoryKinds.All.Single(kind => kind.RawValue() == (string)record["kind"]!),
                (string)record["question"]!, (string)record["answer"]!));
            var expected = item["expected"]!.AsArray().Select(entry => new AskedLately.Entry((string)entry![0]!, (string)entry[1]!, (string)entry[2]!));
            Assert.True(expected.SequenceEqual(AskedLately.Shown(records)), (string)item["name"]!);
        }
        Assert.Equal(3, AskedLately.Examples.Count);
    }
}
