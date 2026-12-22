using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-163: History's More menu, the same ids in the same order as macOS' (testdata/history-menu-cases.json).</summary>
public class HistoryMenuTests
{
    private static JsonObject Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "history-menu-cases.json")))!.AsObject();

    [Fact]
    public void MenusAsTheCasesSay()
    {
        var items = Cases()["cases"]!.AsArray();
        Assert.True(items.Count >= 6);
        foreach (var item in items)
        {
            var name = (string)item!["name"]!;
            var menu = HistoryMenus.More(isFile: (bool)item["isFile"]!, hasTranscript: (bool)item["hasTranscript"]!,
                                         modesOn: (bool)item["modesOn"]!, hasTimes: (bool)item["hasTimes"]!,
                                         hasAudio: (bool)item["hasAudio"]!);
            var expected = item["expected"]!.AsArray().Select(e => (string)e!).ToList();
            Assert.True(expected.SequenceEqual(HistoryMenus.Outline(menu)), name + ": " + string.Join(", ", HistoryMenus.Outline(menu)));
        }
    }

    [Fact]
    public void NeverAnEmptySubmenuOrADividerAtAnEnd()
    {
        foreach (var flags in Enumerable.Range(0, 32))
        {
            var menu = HistoryMenus.More((flags & 1) != 0, (flags & 2) != 0, (flags & 4) != 0, (flags & 8) != 0, (flags & 16) != 0);
            foreach (var list in new[] { menu }.Concat(menu.Select(m => m.Children)))
            {
                if (list.Count == 0) continue;
                Assert.NotEqual(HistoryMenus.Id.Divider, list[0].Id);
                Assert.NotEqual(HistoryMenus.Id.Divider, list[^1].Id);
                for (var i = 1; i < list.Count; i++) Assert.False(list[i].Id == HistoryMenus.Id.Divider && list[i - 1].Id == HistoryMenus.Id.Divider);
            }
            foreach (var item in menu.Where(m => m.Id == HistoryMenus.Id.Export))
            {
                Assert.Contains(item.Children, child => child.Enabled && child.Id != HistoryMenus.Id.Divider);
            }
        }
    }

    [Fact]
    public void EveryItemOfTheOldMenuIsStillThere()
    {
        // 3.20.0's items (and round 23's subtitles), each in some case: nothing went.
        var seen = Cases()["cases"]!.AsArray().SelectMany(c => c!["expected"]!.AsArray().Select(e => ((string)e!).Split(' ')[0])).ToHashSet();
        foreach (var id in new[] { "cleanUpAgain", "translateInto", "asMode", "export/saveRecording", "showRecording", "export/subtitlesSrt",
                                   "export/subtitlesVtt", "export/timestampedText", "export/timestampedMarkdown", "export/timedNote" })
        {
            Assert.Contains(id, seen);
        }
        Assert.Equal("subtitlesSrt", HistoryMenus.Name(HistoryMenus.Id.SubtitlesSrt));
    }
}
