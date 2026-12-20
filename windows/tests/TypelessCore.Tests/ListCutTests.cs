using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-64: a bounded list's edge cuts a row, so it says there is more; the same on both platforms.</summary>
public class ListCutTests
{
    /// <summary>testdata/list-cut-cases.json, shared with the macOS tests.</summary>
    private static JsonNode Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "list-cut-cases.json")))!;

    [Fact]
    public void Heights()
    {
        var cases = Cases()["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (var item in cases)
        {
            var rows = item!["rows"]!.AsArray().Select(r => (double)r!).ToList();
            var height = ListCut.Height(rows, (double)item["max"]!);
            Assert.True(Math.Abs(height - (double)item["height"]!) < 0.01, $"{(string)item["name"]!}: {height}");
            Assert.True(height <= (double)item["max"]! + 0.01);
        }
    }
}
