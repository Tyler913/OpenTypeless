using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using static TypelessCore.CleanupDiff;

namespace TypelessCore.Tests;

/// <summary>
/// History's long comparison navigation (WO-93): where Previous / Next and <c>[</c> / <c>]</c> go, how many changed blocks
/// show then, the bar's "2 of 5", and which changed block the scrolled detail is at.
/// </summary>
public class DiffNavigationTests
{
    /// <summary>testdata/diff-navigation-cases.json, shared with the macOS tests so both apps step alike.</summary>
    private static JsonArray Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "diff-navigation-cases.json")))!
            ["cases"]!.AsArray();

    private static BlockKind KindOf(string name) => name switch
    {
        "changed" => BlockKind.Changed,
        "context" => BlockKind.Context,
        "collapsed" => BlockKind.Collapsed,
        _ => throw new ArgumentException(name),
    };

    private static List<Block> Items(JsonNode item)
    {
        var kinds = item["kinds"]!.AsArray().Select(node => KindOf((string)node!)).ToList();
        var times = item["repeat"] is JsonNode repeat ? (int)repeat : 1;
        var items = new List<Block>();
        for (var t = 0; t < times; t++)
        {
            foreach (var kind in kinds)
            {
                items.Add(new Block(kind, [], [], 1, false, 0, kind == BlockKind.Changed ? 1 : 0));
            }
        }
        return items;
    }

    /// <summary>A case's index, null as -1, as the Windows helpers take and give it.</summary>
    private static int Index(JsonNode? node) => node is null ? -1 : (int)node;

    [Fact]
    public void SharedCases()
    {
        var cases = Cases();
        Assert.True(cases.Count >= 3);
        var checks = 0;
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var items = Items(item);
            foreach (var step in item["steps"]!.AsArray())
            {
                var got = StepTarget(items, Index(step!["current"]), (int)step["delta"]!, (int)step["shown"]!);
                Assert.True(Index(step["target"]) == got, $"{name}: {step.ToJsonString()} went to {got}");
                checks++;
            }
            foreach (var after in item["shownAfter"]!.AsArray())
            {
                var got = ChangedShown(items, (int)after!["target"]!, (int)after["from"]!);
                Assert.True((int)after["result"]! == got, $"{name}: {after.ToJsonString()} shows {got}");
                checks++;
            }
            foreach (var position in item["positions"]!.AsArray())
            {
                var got = ChangedPosition(items, Index(position!["index"]));
                Assert.True(Index(position["result"]) == got, $"{name}: {position.ToJsonString()} is {got}");
                checks++;
            }
            foreach (var nearest in item["nearest"]!.AsArray())
            {
                var frames = nearest!["frames"]!.AsArray()
                    .Select(f => new BlockFrame((int)f![0]!, (double)f[1]!, (double)f[2]!)).ToList();
                var got = NearestChanged(items, frames, (double)nearest["viewport"]!, (bool)nearest["atEnd"]!);
                Assert.True(Index(nearest["result"]) == got, $"{name}: {nearest.ToJsonString()} is at {got}");
                checks++;
            }
        }
        Assert.True(checks >= 30, $"{checks} checks");
    }
}
