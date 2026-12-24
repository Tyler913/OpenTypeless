using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>The shared frames of 4.0's pages (WO-218a); the same cases on macOS.</summary>
public class PageFramesTests
{
    /// <summary>testdata/page-frame-cases.json, shared with the macOS tests.</summary>
    private static JsonArray Cases(string key, [CallerFilePath] string source = "")
    {
        var path = Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "page-frame-cases.json");
        var cases = JsonNode.Parse(File.ReadAllText(path))![key]!.AsArray();
        Assert.NotEmpty(cases);
        return cases;
    }

    [Fact]
    public void ModesFoldAsHistoryDoes()
    {
        foreach (var item in Cases("modes"))
        {
            var panes = ListDetailLayout.For((double)item!["width"]!, (bool)item["wide"]!, ListDetailLayout.Modes);
            Assert.Equal(new ListDetailLayout.Panes((double)item["list"]!, (bool)item["oneAtATime"]!, (bool)item["compact"]!), panes);
        }
    }

    [Fact]
    public void TheStageStacksWhereItIsNarrow()
    {
        foreach (var item in Cases("stage"))
        {
            var sides = StageLayout.For((double)item!["content"]!);
            Assert.Equal(new StageLayout.Sides((double)item["said"]!, (double)item["got"]!, (bool)item["sideBySide"]!), sides);
        }
    }

    [Fact]
    public void RowsShareALineTwoAndTwo()
    {
        foreach (var item in Cases("runs"))
        {
            var wide = item!["wide"]!.AsArray().Select(w => (bool)w!).ToList();
            var lines = item["lines"]!.AsArray().Select(line => line!.AsArray().Select(i => (int)i!).ToArray()).ToList();
            Assert.Equal(lines, RunsLayout.Lines(wide, (double)item["content"]!));
        }
    }
}
