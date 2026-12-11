using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>The settings window's search: what a query finds, in which order, in every UI language.</summary>
public class SettingsIndexTests
{
    /// <summary>testdata/settings-search-cases.json, shared with the macOS tests so both apps find the same settings.</summary>
    private static JsonArray Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "settings-search-cases.json")))!["cases"]!.AsArray();

    private static SettingsIndex.Platform PlatformOf(string raw) => raw switch
    {
        "macOS" => SettingsIndex.Platform.MacOS,
        "windows" => SettingsIndex.Platform.Windows,
        _ => SettingsIndex.Platform.Both,
    };

    [Fact]
    public void SearchFollowsSharedCases()
    {
        var cases = Cases();
        Assert.True(cases.Count >= 24);
        foreach (var node in cases)
        {
            var name = (string)node!["name"]!;
            var language = ParseLanguage((string)node["language"]!);
            // A case that names no platform holds on both.
            var platforms = node["platform"] is { } platform
                ? new[] { PlatformOf((string)platform!) }
                : new[] { SettingsIndex.Platform.MacOS, SettingsIndex.Platform.Windows };
            foreach (var on in platforms)
            {
                var results = SettingsIndex.Search((string)node["query"]!, language, on);
                var keys = string.Join(", ", results.Select(r => r.Entry.Key));
                Assert.True(results.FirstOrDefault()?.Entry.Key == (string?)node["first"], $"{name} on {on}: {keys}");
                if (node["count"] is { } count) Assert.True(results.Count == (int)count, $"{name} on {on}: {keys}");
                if (node["minCount"] is { } least) Assert.True(results.Count >= (int)least, $"{name} on {on}: {keys}");
            }
        }
    }

    [Fact]
    public void ResultsAreInTheUILanguageWithTheirPlace()
    {
        var english = SettingsIndex.Search("mic", AppLanguage.En)[0];
        Assert.Equal("Microphone", english.Title);
        Assert.Equal("General › Permissions", english.Path);
        var chinese = SettingsIndex.Search("mic", AppLanguage.Zh)[0];
        Assert.Equal("麦克风", chinese.Title);
        Assert.Equal("通用 › 权限", chinese.Path);
        var section = SettingsIndex.Search("snippets", AppLanguage.En)[0];
        Assert.Equal("Snippets", section.Title);
        Assert.Equal("Vocabulary & Style", section.Path);
        Assert.Equal("", SettingsIndex.Search("history", AppLanguage.En)[0].Path);
    }

    [Fact]
    public void EveryEntryHasAPageAndTheRightTitles()
    {
        var pages = SettingsIndex.Entries.Where(e => e.Kind == SettingsIndex.Kind.Page).Select(e => e.Page).ToHashSet();
        Assert.Equal(new[] { "apps", "general", "history", "home", "models", "providers", "shortcut", "style" }, pages.Order().ToArray());
        foreach (var entry in SettingsIndex.Entries)
        {
            Assert.Contains(entry.Page, pages);
            var shaped = entry.Kind switch
            {
                SettingsIndex.Kind.Page => entry.PageTitle != null && entry.SectionTitle == null && entry.RowTitle == null,
                SettingsIndex.Kind.Section => entry.SectionTitle != null && entry.RowTitle == null,
                _ => entry.SectionTitle != null && entry.RowTitle != null,
            };
            Assert.True(shaped, entry.Key);
        }
    }

    [Fact]
    public void NormalisingFoldsCaseAccentsAndWidth()
    {
        Assert.Equal("peripherique", SettingsIndex.Normalized("Périphérique"));
        Assert.Equal("mic", SettingsIndex.Normalized("ＭＩＣ"));
    }
}
