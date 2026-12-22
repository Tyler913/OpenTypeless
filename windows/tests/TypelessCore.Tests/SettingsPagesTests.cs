using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>The settings window's pages since 3.15 (WO-100): links, old names, and that no setting was lost.</summary>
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
        foreach (var (_, page) in SettingsPages.Renamed) Assert.Contains(page, SettingsPages.All);
    }

    [Fact]
    public void EverySettingOfTheOldIndexHasAHome()
    {
        var moves = Cases()["moves"]!.AsArray();
        Assert.True(moves.Count >= 90, $"{moves.Count} moves");
        foreach (var node in moves)
        {
            var old = (string)node!["old"]!;
            var moved = (string)node["new"]!;
            var platform = (string)node["platform"]! switch
            {
                "macOS" => SettingsIndex.Platform.MacOS,
                "windows" => SettingsIndex.Platform.Windows,
                _ => SettingsIndex.Platform.Both,
            };
            Assert.True(SettingsIndex.Entries.Any(e => e.Key == moved && e.Platform == platform), $"{old} → {moved}: not in the index");
            // The old page, if it's gone, is one of the renamed ones and leads where its settings went.
            var oldPage = old.Split('/')[0];
            var newPage = moved.Split('/')[0];
            Assert.True(SettingsPages.All.Contains(oldPage) || SettingsPages.Renamed.ContainsKey(oldPage), old);
            if (old.Contains('/')) Assert.Equal(old[(oldPage.Length + 1)..], moved[(newPage.Length + 1)..].Replace("Live preview/", "While recording/"));
        }
        // Each entry is listed once, and every 3.14 entry is accounted for (the new index only adds).
        Assert.Equal(moves.Count, moves.Select(n => (string)n!["old"]! + "|" + (string)n["platform"]!).Distinct().Count());
        Assert.True(SettingsIndex.Entries.Count >= moves.Count);
    }
}
