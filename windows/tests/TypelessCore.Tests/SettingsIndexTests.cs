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
        var failures = new List<string>();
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
                var modes = node["modes"]?.AsArray().Select(n => (string)n!).ToList();
                var results = SettingsIndex.Search((string)node["query"]!, language, on, modes);
                var keys = string.Join(", ", results.Select(r => r.Entry.Key));
                // Every case that fails is listed, not only the first.
                if (results.FirstOrDefault()?.Entry.Key != (string?)node["first"]
                    || node["count"] is { } count && results.Count != (int)count
                    || node["minCount"] is { } least && results.Count < (int)least
                    || node["title"] is { } title && results.FirstOrDefault()?.Title != (string?)title)
                {
                    failures.Add($"{name} on {on} ({results.Count}): {keys}");
                }
            }
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    [Fact]
    public void ResultsAreInTheUILanguageWithTheirPlace()
    {
        var english = SettingsIndex.Search("mic", AppLanguage.En)[0];
        // The permission row shows as what it is (WO-104), beside the Microphone section; it lands by its own title.
        Assert.Equal("Microphone permission", english.Title);
        Assert.Equal("Microphone", english.RowTitle);
        Assert.Equal("Recording & text › Permissions", english.Path);
        var chinese = SettingsIndex.Search("mic", AppLanguage.Zh)[0];
        Assert.Equal("麦克风权限", chinese.Title);
        Assert.Equal("录音与文字 › 权限", chinese.Path);
        var section = SettingsIndex.Search("snippets", AppLanguage.En)[0];
        Assert.Equal("Snippets", section.Title);
        Assert.Equal("Words", section.Path);
        Assert.Equal("", SettingsIndex.Search("history", AppLanguage.En)[0].Path);
    }

    [Fact]
    public void EveryEntryHasAPageAndTheRightTitles()
    {
        var pages = SettingsIndex.Entries.Where(e => e.Kind == SettingsIndex.Kind.Page).Select(e => e.Page).ToHashSet();
        Assert.Equal(new[] { "ai", "apps", "general", "history", "home", "keys", "recording", "style", "words" }, pages.Order().ToArray());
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
