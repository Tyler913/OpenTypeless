using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-68: Undo for a removal puts the item back at its old index, for 8 s; the same on both platforms.</summary>
public class UndoableRemovalTests
{
    /// <summary>testdata/undoable-removal-cases.json, shared with the macOS tests.</summary>
    private static JsonNode Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "undoable-removal-cases.json")))!;

    private static List<string>? Strings(JsonNode? node) => node?.AsArray().Select(n => (string)n!).ToList();

    [Fact]
    public void RemoveAndUndo()
    {
        var file = Cases();
        Assert.Equal((double)file["lifetime"]!, UndoableRemovals.Lifetime.TotalSeconds);
        var cases = file["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        var start = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var original = Strings(item["list"])!;
            var list = original.ToList();
            var removal = UndoableRemoval<string>.Remove(list, (int)item["remove"]!, start);
            Assert.True(removal?.Item == (string?)item["removed"], name);
            if (removal is null)
            {
                Assert.Equal(original, list);
                continue;
            }
            Assert.Equal((int)item["remove"]!, removal.Index);
            var current = Strings(item["after"]) ?? list;
            var before = current.ToList();
            var elapsed = item["elapsed"] is { } seconds ? (double)seconds : 0;
            var index = removal.Restore(current, start.AddSeconds(elapsed));
            if (Strings(item["restored"]) is { } restored)
            {
                Assert.True(restored.SequenceEqual(current), $"{name}: {string.Join(", ", current)}");
                Assert.Equal((int)item["index"]!, index);
            }
            else
            {
                Assert.True(index is null, name);
                Assert.Equal(before, current);
            }
        }
    }

    [Fact]
    public void RemoveFirstMatching()
    {
        var list = new List<string> { "Figma", "Neovim", "Slack" };
        var removal = UndoableRemoval<string>.RemoveFirst(list, t => t.ToLowerInvariant() == "neovim", DateTimeOffset.Now);
        Assert.Equal(["Figma", "Slack"], list);
        Assert.Equal(1, removal?.Index);
        Assert.Null(UndoableRemoval<string>.RemoveFirst(list, t => t == "Zig", DateTimeOffset.Now));
        // The same item, by another test of sameness: a term differing in case is the term.
        var back = new List<string> { "Figma", "NEOVIM", "Slack" };
        Assert.Null(removal!.Restore(back, DateTimeOffset.Now, (a, b) => a.ToLowerInvariant() == b.ToLowerInvariant()));
        Assert.Equal(["Figma", "NEOVIM", "Slack"], back);
    }
}
