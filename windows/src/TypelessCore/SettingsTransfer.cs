using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TypelessCore;

/// <summary>
/// Settings in and out of a file, to take them to another computer: everything the user chose, the vocabulary (learned and
/// forgotten terms), snippets, providers and prices, but never an API key, nor what the app keeps for itself (update
/// state, counters, what it has already shown). Both apps write and read the same file: a setting both keep goes across,
/// under the same name; one that only means something where it was saved (the hotkey and shortcuts, in the platform's
/// own key codes; app settings, by program name or bundle ID) only goes to the same platform.
/// testdata/settings-transfer-cases.json keeps both apps reading it the same way.
/// </summary>
public static class SettingsTransfer
{
    /// <summary>What the file says it is.</summary>
    public const string Format = "OpenTypeless settings";
    public const int Version = 1;
    /// <summary>The file's extension.</summary>
    public const string FileExtension = "json";

    /// <summary>The form a setting's value takes in the file.</summary>
    public enum Kind
    {
        Bool,
        Integer,
        Number,
        Text,
        /// <summary>A JSON array.</summary>
        List,
        /// <summary>A JSON object.</summary>
        Table,
    }

    /// <summary>Settings both apps keep under the same name, in the same form.</summary>
    public static readonly IReadOnlyDictionary<string, Kind> Shared = new Dictionary<string, Kind>
    {
        // WO-186: Style's About me.
        ["aboutMeName"] = Kind.Text, ["aboutMeSignOff"] = Kind.Text, ["aboutMeWork"] = Kind.Text,
        ["appLanguage"] = Kind.Text, ["autoCheckUpdates"] = Kind.Bool, ["autoInstallUpdates"] = Kind.Bool, ["commandChord"] = Kind.Text,
        ["commandModeEnabled"] = Kind.Bool, ["extraInstructions"] = Kind.Text, ["fileCleanUp"] = Kind.Bool,
        ["fitToSurroundingText"] = Kind.Bool, ["handsFreePause"] = Kind.Integer, ["historyRetention"] = Kind.Text, ["hudPosition"] = Kind.Text,
        ["keepMicrophoneWarm"] = Kind.Bool, ["language"] = Kind.Text, ["learnFromEdits"] = Kind.Bool,
        ["learnStyle"] = Kind.Bool, ["livePreview"] = Kind.Bool, ["maxRecordingMinutes"] = Kind.Integer, ["modeDigits"] = Kind.Bool,
        ["muteWhileRecording"] = Kind.Bool, ["onDeviceWhenOffline"] = Kind.Bool, ["otherAudio"] = Kind.Text,
        ["playSounds"] = Kind.Bool,
        ["polishBackupEnabled"] = Kind.Bool, ["polishBackupModel"] = Kind.Text, ["polishBackupProvider"] = Kind.Text,
        ["polishEnabled"] = Kind.Bool, ["polishModel"] = Kind.Text, ["polishProvider"] = Kind.Text,
        ["polishStrength"] = Kind.Text, ["pressEnterAfterInsert"] = Kind.Bool, ["recommendedAppSettings"] = Kind.Bool,
        ["restoreClipboard"] = Kind.Bool, ["saveToScratchpad"] = Kind.Bool, ["sendKey"] = Kind.Text,
        ["showHomeAtLogin"] = Kind.Bool, ["speechEngine"] = Kind.Text, ["spendLimit"] = Kind.Number,
        ["spendLimitEnabled"] = Kind.Bool, ["spokenLayoutCommands"] = Kind.Bool, ["sttBackupEnabled"] = Kind.Bool,
        ["sttBackupModel"] = Kind.Text, ["sttBackupProvider"] = Kind.Text, ["sttModel"] = Kind.Text,
        ["sttProvider"] = Kind.Text, ["styleLearnedNote"] = Kind.Text, ["styleNote"] = Kind.Text,
        ["translationChord"] = Kind.Text, ["translationEnabled"] = Kind.Bool, ["translationLanguage"] = Kind.Text,
        ["translationOtherLanguage"] = Kind.Text, ["typingWordsPerMinute"] = Kind.Integer,
        ["useCursorContext"] = Kind.Bool, ["linksStartDictation"] = Kind.Bool, ["vocabulary"] = Kind.Text,
        ["learnedVocabulary"] = Kind.List, ["forgottenVocabulary"] = Kind.List,
        // WO-196: the words to always get right.
        ["starredVocabulary"] = Kind.List, ["snippets"] = Kind.List,
        ["addedProviders"] = Kind.List, ["baseURLs"] = Kind.Table, ["modelPrices"] = Kind.Table,
        ["openRouterHosts"] = Kind.Table,
        // WO-124: the speaker's own modes, and which key slot each is bound to (the keys are in shortcuts).
        ["customModes"] = Kind.List, ["customModeSlots"] = Kind.Table,
    };

    /// <summary>Settings that only go to the platform that saved them: Windows keeps its hotkey as <c>hotkey</c>, macOS as <c>hotkeyV2</c>.</summary>
    public static readonly IReadOnlyDictionary<string, Kind> SamePlatform = new Dictionary<string, Kind>
    {
        ["hotkeyV2"] = Kind.Table, ["hotkey"] = Kind.Table, ["shortcuts"] = Kind.Table, ["appProfiles"] = Kind.List,
    };

    /// <summary>What a file holds for this app, and what it leaves out.</summary>
    /// <param name="Values">The settings to take, by name, each of its kind.</param>
    /// <param name="Skipped">Names in the file that aren't taken: unknown to this version, of the wrong kind, or another platform's own.</param>
    /// <param name="Platform">The platform the file was written on.</param>
    /// <param name="OtherPlatform">It was written on another platform, so the hotkey, shortcuts and app settings stay as they are.</param>
    /// <param name="DroppedModes">
    /// How many of the file's custom modes were left out (WO-124): past <see cref="CustomModes.Limit"/>, or not a mode. The
    /// ones taken are in <c>Values["customModes"]</c>, as <see cref="CustomModes.Kept"/> keeps them.
    /// </param>
    public sealed record Plan(IReadOnlyDictionary<string, JsonNode> Values, IReadOnlyList<string> Skipped, string Platform,
                              bool OtherPlatform, int DroppedModes = 0);

    private static readonly JsonSerializerOptions FileJson = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// The file for <paramref name="values"/> (each setting's name and value), written on <paramref name="platform"/>
    /// ("Windows" or "macOS"). Values that aren't one of the settings, or not of their kind, are left out.
    /// </summary>
    public static string Export(IReadOnlyDictionary<string, JsonNode?> values, string platform, string appVersion, DateTimeOffset date)
    {
        var settings = new JsonObject();
        foreach (var (name, value) in values.OrderBy(v => v.Key, StringComparer.Ordinal))
        {
            if (value is null || !(Shared.TryGetValue(name, out var kind) || SamePlatform.TryGetValue(name, out kind)) || !Fits(value, kind)) continue;
            settings[name] = value.DeepClone();
        }
        var file = new JsonObject
        {
            ["appVersion"] = appVersion,
            ["exported"] = date.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            ["format"] = Format,
            ["platform"] = platform,
            ["settings"] = settings,
            ["version"] = Version,
        };
        return file.ToJsonString(FileJson);
    }

    /// <summary>What the file <paramref name="text"/> holds for this app, running on <paramref name="platform"/>; null when it isn't a settings file.</summary>
    public static Plan? Read(string text, string platform)
    {
        try
        {
            if (JsonNode.Parse(text) is not JsonObject file || StringValue(file["format"]) != Format
                || file["settings"] is not JsonObject settings) return null;
            var from = StringValue(file["platform"]) ?? "";
            var otherPlatform = from != platform;
            var values = new Dictionary<string, JsonNode>();
            var skipped = new List<string>();
            foreach (var (name, value) in settings)
            {
                Kind? kind = Shared.TryGetValue(name, out var shared) ? shared
                    : !otherPlatform && SamePlatform.TryGetValue(name, out var own) ? own : null;
                if (kind is { } k && value is not null && Fits(value, k)) values[name] = value.DeepClone();
                else skipped.Add(name);
            }
            skipped.Sort(StringComparer.Ordinal);
            var droppedModes = 0;
            if (values.TryGetValue("customModes", out var list))
            {
                var (modes, dropped) = CustomModes.Decode(list);
                droppedModes = dropped;
                values["customModes"] = CustomModes.Encode(modes);
            }
            // WO-196: anything that isn't a word is left out.
            if (values.TryGetValue("starredVocabulary", out var stars) && stars is JsonArray starred)
            {
                var words = starred.Where(star => star?.GetValueKind() == JsonValueKind.String).Select(star => (string)star!);
                values["starredVocabulary"] = new JsonArray(WordList.Stars(words).Select(star => (JsonNode)star).ToArray());
            }
            return new Plan(values, skipped, from, otherPlatform, droppedModes);
        }
        catch (Exception error) when (error is JsonException or ArgumentException or InvalidOperationException)
        {
            // Not JSON, or JSON that holds the same name twice.
            return null;
        }
    }

    /// <summary>Whether <paramref name="value"/> is of <paramref name="kind"/>.</summary>
    internal static bool Fits(JsonNode value, Kind kind)
    {
        var valueKind = value.GetValueKind();
        return kind switch
        {
            Kind.Bool => valueKind is JsonValueKind.True or JsonValueKind.False,
            Kind.Integer => valueKind == JsonValueKind.Number
                            && double.TryParse(value.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d)
                            && double.IsFinite(d) && d == Math.Round(d) && Math.Abs(d) < 1e15,
            Kind.Number => valueKind == JsonValueKind.Number
                           && double.TryParse(value.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var n)
                           && double.IsFinite(n),
            Kind.Text => valueKind == JsonValueKind.String,
            Kind.List => value is JsonArray,
            _ => value is JsonObject,
        };
    }

    private static string? StringValue(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;
}
