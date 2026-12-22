namespace TypelessCore;

/// <summary>
/// The settings window's pages by their raw values (WO-100, 3.15): Home and History, then the dictation group (Keys &amp;
/// modes, Recording &amp; text, Words, Style, Apps), AI providers, and General. Links and saved anchors from 3.14 and
/// earlier name pages that were renamed or merged (Shortcut, Providers, Models, Vocabulary &amp; Style): they open the page
/// that holds those settings now. macos/Sources/TypelessCore/SettingsPages.swift is the same; both test suites read
/// testdata/settings-page-cases.json, which also lists where every setting of the 3.14 settings index went.
/// </summary>
public static class SettingsPages
{
    /// <summary>Every page's raw value, in the sidebar's order.</summary>
    public static readonly IReadOnlyList<string> All = ["home", "history", "keys", "recording", "words", "style", "apps", "ai", "general"];

    /// <summary>The pages 3.14 and earlier had that are another page now (Vocabulary &amp; Style kept <c>style</c>).</summary>
    public static readonly IReadOnlyDictionary<string, string> Renamed = new Dictionary<string, string>
    {
        ["shortcut"] = "keys",
        ["providers"] = "ai",
        ["models"] = "ai",
        ["vocabulary"] = "words",
    };

    /// <summary>
    /// The page <paramref name="raw"/> names, today's raw value: a page's own (in any case, spaces round it ignored) or an
    /// old name mapped to its new page; null for a name no page has had.
    /// </summary>
    public static string? Page(string? raw)
    {
        var name = (raw ?? "").Trim().ToLowerInvariant();
        if (All.Contains(name)) return name;
        return Renamed.TryGetValue(name, out var page) ? page : null;
    }
}
