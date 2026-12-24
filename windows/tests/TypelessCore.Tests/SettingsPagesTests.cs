using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>The settings window's places and pages (WO-100, WO-217): links, old names, and that no setting was lost.</summary>
public class SettingsPagesTests
{
    /// <summary>testdata/settings-page-cases.json, shared with the macOS tests.</summary>
    private static JsonNode Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "settings-page-cases.json")))!;

    [Fact]
    public void ThePagesAreTheSidebarsAndTheIndexHasEach()
    {
        var pages = Cases()["pages"]!.AsArray().Select(p => (string)p!).ToArray();
        Assert.Equal(pages, SettingsPages.All);
        var places = Cases()["places"]!.AsArray().Select(p => (string)p!).ToArray();
        Assert.Equal(places, SettingsPages.Places);
        Assert.Equal(pages, places.SelectMany(SettingsPages.TabsOf));
        var indexed = SettingsIndex.Entries.Where(e => e.Kind == SettingsIndex.Kind.Page).Select(e => e.Page).ToArray();
        Assert.Equal(pages, indexed);
    }

    [Fact]
    public void LinksOpenTheNewPages()
    {
        foreach (var node in Cases()["links"]!.AsArray())
        {
            var link = (string)node!["link"]!;
            Assert.True((string?)node["page"] == AppLink.SettingsPage(link), link);
        }
        // Every old name lands on a page there is.
        foreach (var (old, page) in SettingsPages.Renamed)
        {
            Assert.True(SettingsPages.All.Contains(page) || page == "modes/keys", old);
            Assert.Contains(SettingsPages.Page(old), SettingsPages.All);
        }
        Assert.Equal(("modes", "ask"), (SettingsPages.Page("modes/ask"), SettingsPages.ModePane("modes/ask")));
        Assert.Equal(("modes", "keys"), (SettingsPages.Page("keys"), SettingsPages.ModePane("keys")));
        Assert.Null(SettingsPages.ModePane("modes"));
        Assert.Null(SettingsPages.ModePane("words"));
    }

    /// <summary>Every row of 4.0's plan is somewhere: an entry of the index on its platform, on a page there is.</summary>
    [Fact]
    public void EveryRowOfThePlanHasAPlace()
    {
        var plan = Cases()["plan"]!.AsArray();
        Assert.True(plan.Count >= 60, $"{plan.Count} rows");
        foreach (var node in plan)
        {
            var now = (string)node!["now"]!;
            var platform = PlatformOf((string)node["platform"]!);
            Assert.True(SettingsIndex.Entries.Any(e => e.Key == now && (e.Platform == SettingsIndex.Platform.Both || e.Platform == platform)),
                        $"{(string)node["row"]!}: {now}");
        }
        Assert.Equal(plan.Count, plan.Select(n => (string)n!["row"]!).Distinct().Count());
    }

    private static SettingsIndex.Platform PlatformOf(string platform) => platform switch
    {
        "macOS" => SettingsIndex.Platform.MacOS,
        "windows" => SettingsIndex.Platform.Windows,
        _ => SettingsIndex.Platform.Both,
    };

    /// <summary>What a key names after its page: "Permissions/Microphone" of "settings/recording/Permissions/Microphone".</summary>
    private static string Tail(string key)
    {
        var page = SettingsPages.All.Where(p => key == p || key.StartsWith(p + "/", StringComparison.Ordinal)).MaxBy(p => p.Length) ?? key.Split('/')[0];
        return key.Length > page.Length ? key[(page.Length + 1)..] : "";
    }

    [Fact]
    public void EverySettingOfTheOldIndexHasAHome()
    {
        var moves = Cases()["moves"]!.AsArray();
        Assert.True(moves.Count >= 200, $"{moves.Count} moves");
        foreach (var node in moves)
        {
            var old = (string)node!["old"]!;
            var moved = (string)node["new"]!;
            var platform = PlatformOf((string)node["platform"]!);
            Assert.True(SettingsIndex.Entries.Any(e => e.Key == moved && e.Platform == platform), $"{old} → {moved}: not in the index");
            // The old page, if it's gone, is one of the renamed ones and leads where its settings went.
            var oldPage = old.Split('/')[0];
            Assert.True(SettingsPages.All.Contains(oldPage) || SettingsPages.Renamed.ContainsKey(oldPage), old);
            // Only the page changed, unless the case says the row is under another title now (WO-105: the modes' rows).
            if (old.Contains('/') && node["renamed"] is null)
            {
                Assert.Equal(Tail(old), Tail(moved).Replace("Live preview/", "While recording/"));
            }
        }
        // Each entry is listed once (the 3.14 index's, the 3.15 rows WO-105 moved, the 3.25 index's), and the places they went are
        // entries of the index, each counted once.
        Assert.Equal(moves.Count, moves.Select(n => (string)n!["old"]! + "|" + (string)n["platform"]!).Distinct().Count());
        Assert.True(SettingsIndex.Entries.Count >= moves.Select(n => (string)n!["new"]! + "|" + (string)n["platform"]!).Distinct().Count());
    }
}
