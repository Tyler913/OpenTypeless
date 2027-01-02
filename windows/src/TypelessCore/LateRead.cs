using System.Text.Json.Nodes;

namespace TypelessCore;

/// <summary>
/// Settings and API keys that couldn't be read at launch (an antivirus, an indexer or OneDrive held the file, Credential
/// Manager wasn't up yet): the app runs on stand-ins, saves nothing over what it couldn't read, and reads again after each
/// of <see cref="Delay"/>'s waits. What was changed meanwhile goes on top of what was saved. On macOS only the keys
/// (<c>LateRead</c>): its settings are the system's to keep.
/// </summary>
public static class LateRead
{
    private static readonly int[] Seconds = [2, 5, 10, 30];

    /// <summary>How long to wait before the next try, after <paramref name="tries"/> that failed: soon at first, then once a minute.</summary>
    public static TimeSpan Delay(int tries) => TimeSpan.FromSeconds(tries >= 0 && tries < Seconds.Length ? Seconds[tries] : 60);

    /// <summary>The saved keys with the changes made while they couldn't be read: each one's new key, "" for one cleared.</summary>
    public static Dictionary<string, string> Keys(IReadOnlyDictionary<string, string> saved, IReadOnlyDictionary<string, string> changes)
    {
        var keys = new Dictionary<string, string>(saved);
        foreach (var (name, key) in changes)
        {
            if (key.Length == 0) keys.Remove(name); else keys[name] = key;
        }
        return keys;
    }

    /// <summary>Settings that are lists by name, added to one entry at a time.</summary>
    private static readonly string[] Maps = ["baseURLs", "modelPrices", "openRouterHosts", "shortcuts"];
    /// <summary>What the app makes for itself when it finds none: the saved one is the one it always had.</summary>
    private static readonly string[] SavedWins = ["syncDevice", "customModeSlots"];

    /// <summary>
    /// The saved settings with what was changed while they couldn't be read: <paramref name="atLaunch"/> is the stand-in the
    /// app started with, <paramref name="now"/> what became of it. A switch or a choice is as it was set last; what was
    /// added to a list (a word, a snippet, a key's shortcut) joins the saved one, which the speaker never saw as empty.
    /// </summary>
    /// <param name="defaultVocabulary">The vocabulary a new install has, which the stand-in had too without storing it.</param>
    public static JsonObject Settings(JsonObject saved, JsonObject atLaunch, JsonObject now, string defaultVocabulary)
    {
        var result = (JsonObject)saved.DeepClone();
        foreach (var (name, value) in now)
        {
            if (JsonNode.DeepEquals(value, atLaunch[name])) continue;
            if (saved[name] is not { } old)
            {
                result[name] = value?.DeepClone();
                continue;
            }
            if (SavedWins.Contains(name)) continue;
            if (name == "vocabulary" && Text(old) is { } words && Text(value) is { } typed)
            {
                var known = VocabularyTransfer.TermsFromText(Text(atLaunch[name]) ?? defaultVocabulary);
                var added = VocabularyTransfer.TermsFromText(typed).Except(known, StringComparer.OrdinalIgnoreCase);
                result[name] = VocabularyTransfer.Merged(words, VocabularyTransfer.Plan(added, VocabularyTransfer.TermsFromText(words)).Added);
            }
            else if (old is JsonArray list && value is JsonArray longer)
            {
                var joined = (JsonArray)list.DeepClone();
                foreach (var item in longer)
                {
                    if (!Holds(list, item) && !Holds(atLaunch[name] as JsonArray, item)) joined.Add(item?.DeepClone());
                }
                result[name] = joined;
            }
            else if (Maps.Contains(name) && old is JsonObject map && value is JsonObject changed)
            {
                var joined = (JsonObject)map.DeepClone();
                foreach (var (key, entry) in changed) joined[key] = entry?.DeepClone();
                result[name] = joined;
            }
            else
            {
                result[name] = value?.DeepClone();
            }
        }
        return result;
    }

    private static bool Holds(JsonArray? list, JsonNode? item) => list is not null && list.Any(other => JsonNode.DeepEquals(other, item));

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
