using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-54: where the sections that close a two-column page go, the same on both platforms.</summary>
public class ColumnBalanceTests
{
    /// <summary>testdata/column-balance-cases.json, shared with the macOS tests.</summary>
    private static JsonArray Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "column-balance-cases.json")))!["cases"]!.AsArray();

    [Fact]
    public void SharedCases()
    {
        var cases = Cases();
        Assert.NotEmpty(cases);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var left = (double)item["left"]!;
            var right = (double)item["right"]!;
            var gap = (double)item["gap"]!;
            var closing = item["closing"]!.AsArray().Select(h => (double)h!).ToList();
            var lanes = item["lanes"]!.AsArray().Select(l => (int)l!).ToArray();
            var ends = item["ends"]!.AsArray().Select(e => (double)e!).ToArray();
            Assert.True(lanes.SequenceEqual(ColumnBalance.Lanes(left, right, closing, gap)), name);
            var (endLeft, endRight) = ColumnBalance.Ends(left, right, closing, gap);
            Assert.True(ends[0] == endLeft && ends[1] == endRight, $"{name}: {endLeft}, {endRight}");
        }
    }
}
