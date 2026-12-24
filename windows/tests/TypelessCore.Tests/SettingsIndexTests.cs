using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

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
                    || node["title"] is { } title && results.FirstOrDefault()?.Title != (string?)title
                    || node["path"] is { } path && results.FirstOrDefault()?.Path != (string?)path)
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
        Assert.Equal("Settings › Recording & text", english.Path);
        var chinese = SettingsIndex.Search("mic", AppLanguage.Zh)[0];
        Assert.Equal("麦克风权限", chinese.Title);
        Assert.Equal("设置 › 录音与文字", chinese.Path);
        var section = SettingsIndex.Search("snippets", AppLanguage.En)[0];
        Assert.Equal("Snippets", section.Title);
        Assert.Equal("Words", section.Path);
        Assert.Equal("", SettingsIndex.Search("history", AppLanguage.En)[0].Path);
    }

    [Fact]
    public void EveryEntryHasAPageAndTheRightTitles()
    {
        var pages = SettingsIndex.Entries.Where(e => e.Kind == SettingsIndex.Kind.Page).Select(e => e.Page).ToHashSet();
        Assert.Equal(SettingsPages.All.Order(), pages.Order());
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

    /// <summary>
    /// WO-168: a message that sends people to "Settings → a page" names one that exists, by its own name in every language;
    /// the two about links name the page their switch is on. (Links moved to General, and both still said "Keys &amp; modes".)
    /// </summary>
    [Fact]
    public void MessagesNamePagesThatExist()
    {
        const string sends = "in Settings → ";
        var pages = SettingsIndex.Entries.Where(e => e.Kind == SettingsIndex.Kind.Page).ToList();
        SettingsIndex.Entry? Named(string english) => pages
            .Where(p => english[(english.IndexOf(sends, StringComparison.Ordinal) + sends.Length)..].StartsWith(p.PageTitle!.En, StringComparison.Ordinal))
            .MaxBy(p => p.PageTitle!.En.Length);
        // As the app's code writes them: L("中文", "English").
        var links = new List<string>();
        var found = 0;
        foreach (var file in Directory.EnumerateFiles(AppSources(), "*.cs", SearchOption.AllDirectories))
        {
            foreach (Match match in Regex.Matches(File.ReadAllText(file), "L\\(\\$?\"([^\"]*)\",\\s*\\$?\"([^\"]*in Settings → [^\"]*)\"\\)"))
            {
                var (chinese, english) = (match.Groups[1].Value, match.Groups[2].Value);
                found++;
                var page = Named(english);
                Assert.True(page != null, english + ": no such page");
                Assert.True(chinese.Contains(page!.PageTitle!.Zh, StringComparison.Ordinal), chinese);
                if (english.StartsWith("Links ", StringComparison.Ordinal)) links.Add(page.Page);
            }
        }
        Assert.True(found >= 4);
        var row = SettingsIndex.Entries.Single(e => e.RowTitle?.En == "Let links start dictation");
        Assert.Equal([row.Page, row.Page], links);
        // And in the other languages.
        var keys = Translations.Table.Keys.Where(key => key.Contains(sends, StringComparison.Ordinal)).ToList();
        Assert.True(keys.Count >= 4);
        foreach (var key in keys)
        {
            var page = Named(key);
            Assert.True(page != null, key + ": no such page");
            foreach (var (language, text) in Translations.Table[key])
            {
                var title = page!.PageTitle!.Text(ParseLanguage(language));
                Assert.True(text.Contains(title, StringComparison.Ordinal), $"{language}: “{text}” doesn't say “{title}”");
            }
        }
    }

    private static string AppSources([CallerFilePath] string source = "") =>
        Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "src", "OpenTypeless");

    [Fact]
    public void NormalisingFoldsCaseAccentsAndWidth()
    {
        Assert.Equal("peripherique", SettingsIndex.Normalized("Périphérique"));
        Assert.Equal("mic", SettingsIndex.Normalized("ＭＩＣ"));
    }
}
