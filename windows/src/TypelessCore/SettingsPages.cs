namespace TypelessCore;

/// <summary>
/// The settings window's places and pages by their raw values (WO-217, 4.0): six places in the sidebar, Home, History, Modes,
/// Words, Apps and Settings. Settings has three tabs (General, Recording &amp; text, AI providers) and Words a second half,
/// You; each of them is a page, <c>place/tab</c>. A mode, or the keys, is a pane of Modes: <c>modes/&lt;pane&gt;</c>. Links and
/// saved anchors from 3.25 and earlier name pages that moved (Keys &amp; modes, Recording &amp; text, Style, AI providers,
/// General; before 3.15 Shortcut, Providers, Models, Vocabulary &amp; Style): they open where those settings are now.
/// macos/Sources/TypelessCore/SettingsPages.swift is the same; both test suites read testdata/settings-page-cases.json, which
/// also lists where every setting of the older settings indexes went, and every row of 4.0's plan.
/// </summary>
public static class SettingsPages
{
    /// <summary>The sidebar's places, top to bottom.</summary>
    public static readonly IReadOnlyList<string> Places = ["home", "history", "modes", "words", "apps", "settings"];

    /// <summary>Every page's raw value, in the sidebar's order, a place's tabs in theirs.</summary>
    public static readonly IReadOnlyList<string> All =
        ["home", "history", "modes", "words", "words/you", "apps", "settings/general", "settings/recording", "settings/ai"];

    /// <summary>
    /// The names 3.25 and earlier had, or a place's own, and what they open now. <c>keys</c> and <c>shortcut</c> were asked
    /// for to set a key, so they open Modes on its keys; Vocabulary &amp; Style's <c>style</c> stayed with the half that is You now.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> Renamed = new Dictionary<string, string>
    {
        ["keys"] = "modes/keys",
        ["shortcut"] = "modes/keys",
        ["recording"] = "settings/recording",
        ["style"] = "words/you",
        ["you"] = "words/you",
        ["vocabulary"] = "words",
        ["ai"] = "settings/ai",
        ["providers"] = "settings/ai",
        ["models"] = "settings/ai",
        ["general"] = "settings/general",
        ["settings"] = "settings/general",
    };

    /// <summary>The panes of Modes with a name of their own; any other is one of the speaker's modes by its ID.</summary>
    public static readonly IReadOnlyList<string> ModePanes = ["dictate", "ask", "edit", "translate", "keys"];

    /// <summary>The place a page is in: <c>settings</c> for <c>settings/ai</c>.</summary>
    public static string PlaceOf(string page) => page.Split('/')[0];

    /// <summary>The pages of a place, in its tabs' order; one for a place without tabs.</summary>
    public static IReadOnlyList<string> TabsOf(string place) => All.Where(page => PlaceOf(page) == place).ToList();

    /// <summary>
    /// Where <paramref name="raw"/> leads: a page's raw value, or <c>modes/&lt;pane&gt;</c>. Any case, spaces round it ignored;
    /// an old name is mapped (<see cref="Renamed"/>), a tab or pane its place doesn't have opens the place, and a mode's ID
    /// keeps its own case. Null for a name no page has had.
    /// </summary>
    public static string? Target(string? raw)
    {
        var written = (raw ?? "").Trim().Trim('/').Trim();
        var name = written.ToLowerInvariant();
        if (All.Contains(name)) return name;
        if (Renamed.TryGetValue(name, out var moved)) return moved;
        var slash = written.IndexOf('/');
        if (slash < 0) return null;
        var place = written[..slash].ToLowerInvariant();
        if (place == "modes")
        {
            var pane = written[(slash + 1)..];
            return "modes/" + (ModePanes.Contains(pane.ToLowerInvariant()) ? pane.ToLowerInvariant() : pane);
        }
        return All.Contains(place) ? place : Renamed.GetValueOrDefault(place);
    }

    /// <summary>The page <paramref name="raw"/> opens (<see cref="Target"/> without a mode's pane), today's raw value; null for a name no page has had.</summary>
    public static string? Page(string? raw) => Target(raw) is { } target ? All.Contains(target) ? target : PlaceOf(target) : null;

    /// <summary>The pane of Modes <paramref name="raw"/> names, one of <see cref="ModePanes"/> or a mode's ID; null when it names none.</summary>
    public static string? ModePane(string? raw) =>
        Target(raw) is { } target && target.StartsWith("modes/", StringComparison.Ordinal) ? target["modes/".Length..] : null;
}
