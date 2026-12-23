using System.Text.Json.Nodes;

namespace TypelessCore;

/// <summary>
/// Settings for one app. When a dictation starts with that app in front, its overrides apply to the whole dictation:
/// the speech-to-text language, whether and how it's cleaned up, and whether Enter is pressed after the paste. What a
/// profile leaves unset follows the global settings. Like VoiceInk's modes and Superwhisper's auto-switching, but matched
/// by app only: reading a browser's address needs Automation permission and can hang. Nothing about the app (its name,
/// its window title) goes to the model; only the instructions the user wrote do.
/// </summary>
public sealed record AppProfile
{
    public string Id { get; init; } = Guid.NewGuid().ToString().ToUpperInvariant();
    /// <summary>
    /// The app it's for: a bundle ID on macOS ("com.tinyspeck.slackmacgap"), an executable name on Windows ("slack.exe").
    /// Compared as <see cref="MatchKey"/> does.
    /// </summary>
    public string App { get; init; } = "";
    /// <summary>The app's name, shown in Settings and History.</summary>
    public string Name { get; init; } = "";
    /// <summary>Clean-up preferences for this app, added after the global ones; "" adds none.</summary>
    public string Instructions { get; init; } = "";
    /// <summary>
    /// How heavily the text is cleaned up, <c>Off</c> for not at all; null follows the recommended settings for the app, if
    /// any, else the global setting (see <see cref="DictationSettings.Applying"/>).
    /// </summary>
    public PolishStrength? Strength { get; init; }
    /// <summary>Press Enter (Return on macOS) after the paste; null follows the global setting.</summary>
    public bool? PressEnter { get; init; }
    /// <summary>Spoken-language hint for speech-to-text, "" to auto-detect; null follows the global setting.</summary>
    public string? Language { get; init; }
    /// <summary>How much structure the cleaned-up text gets; null follows the app's built-in layout (see <see cref="TextLayouts.BuiltIn"/>).</summary>
    public TextLayout? Layout { get; init; }
    /// <summary>
    /// The speaker's own mode the dictation key runs in this app (WO-135): a <see cref="CustomMode"/>'s Id. Null runs the
    /// clean-up, as before. One that's gone or off runs the clean-up too (see <see cref="ModeChoiceIn"/>), so deleting a mode
    /// never breaks the app.
    /// </summary>
    public string? ModeId { get; init; }

    /// <summary>
    /// How app identifiers compare: case-insensitively (bundle IDs are, and so are Windows file names), ignoring the
    /// whitespace around them and a trailing ".exe", so "Slack.exe", "slack.EXE" and "slack" are the same app.
    /// </summary>
    public static string MatchKey(string app)
    {
        var key = app.Trim().ToLowerInvariant();
        return key.EndsWith(".exe", StringComparison.Ordinal) ? key[..^4] : key;
    }

    /// <summary>Whether this profile is for <paramref name="app"/>. A profile with no app matches nothing.</summary>
    public bool Matches(string? app)
    {
        if (app is null) return false;
        var key = MatchKey(App);
        return key.Length > 0 && key == MatchKey(app);
    }

    /// <summary>The profile for <paramref name="app"/>: the first one that matches, null when none does or the app isn't known.</summary>
    public static AppProfile? Matching(string? app, IEnumerable<AppProfile> profiles) => profiles.FirstOrDefault(p => p.Matches(app));

    /// <summary>Whether every setting follows the global one.</summary>
    public bool IsEmpty => Strength is null && PressEnter is null && Language is null && Layout is null && ModeId is null
                           && Instructions.Trim().Length == 0;

    /// <summary>What the dictation key runs in this app (WO-135), given the speaker's modes now.</summary>
    public abstract record ModeChoice
    {
        /// <summary>No mode chosen: the clean-up.</summary>
        public sealed record CleanUp : ModeChoice;
        /// <summary>The mode, which is on: it runs.</summary>
        public sealed record Runs(CustomMode Mode) : ModeChoice;
        /// <summary>The mode is there but off: the clean-up runs until it's on again.</summary>
        public sealed record Off(CustomMode Mode) : ModeChoice;
        /// <summary>The mode was deleted: the clean-up runs, and the summary says so.</summary>
        public sealed record Deleted : ModeChoice;

        /// <summary>The mode that runs; null when the clean-up does.</summary>
        public CustomMode? Running => this is Runs runs ? runs.Mode : null;

        /// <summary>Its name in the shared cases: "cleanUp", "mode", "off" or "deleted".</summary>
        public string CaseName => this switch
        {
            Runs => "mode",
            Off => "off",
            Deleted => "deleted",
            _ => "cleanUp",
        };
    }

    /// <summary>What the dictation key runs in this app: its mode while it's there and on, else the clean-up.</summary>
    public ModeChoice ModeChoiceIn(IEnumerable<CustomMode> modes) => ModeChoiceOf(ModeId, modes);

    /// <summary>What a profile naming the mode <paramref name="id"/> runs, given <paramref name="modes"/>.</summary>
    public static ModeChoice ModeChoiceOf(string? id, IEnumerable<CustomMode> modes)
    {
        if (StoredModeId(id) is not { } wanted) return new ModeChoice.CleanUp();
        if (modes.FirstOrDefault(m => m.Id == wanted) is not { } mode) return new ModeChoice.Deleted();
        return mode.IsOn ? new ModeChoice.Runs(mode) : new ModeChoice.Off(mode);
    }

    /// <summary>
    /// What the menu-bar panel says the app in front runs (WO-154): "In Outlook: Email reply". The app's name as its
    /// profile names it (its identifier when the name is blank), and the mode that runs there. As macOS'.
    /// </summary>
    public sealed record FrontModeLine(string AppName, CustomMode Mode);

    /// <summary>
    /// The line for <paramref name="app"/>, the app in front: its profile's mode while it's there and on
    /// (<see cref="ModeChoiceIn"/>); null with no app, no profile for it, or a profile whose mode doesn't run (none, off or
    /// deleted), so the panel shows no empty line.
    /// </summary>
    public static FrontModeLine? FrontMode(IEnumerable<AppProfile> profiles, IEnumerable<CustomMode> modes, string? app)
    {
        if (Matching(app, profiles) is not { } profile || profile.ModeChoiceIn(modes).Running is not { } mode) return null;
        var name = profile.Name.Trim();
        return new FrontModeLine(name.Length == 0 ? profile.App.Trim() : name, mode);
    }

    /// <summary>A saved mode ID as it's kept: null when it's missing or blank.</summary>
    internal static string? StoredModeId(string? id) => id is null || id.Trim().Length == 0 ? null : id;

    /// <summary>
    /// The same JSON as the macOS app's: unset overrides aren't written, so they stay "follow the global setting". The
    /// strength goes with the on/off switch older versions read, so they still clean up, or don't, as it says.
    /// </summary>
    public JsonObject ToJson()
    {
        var json = new JsonObject { ["id"] = Id, ["app"] = App, ["name"] = Name, ["instructions"] = Instructions };
        if (Strength is { } strength)
        {
            json["polish"] = strength != PolishStrength.Off;
            json["strength"] = strength.Id();
        }
        if (PressEnter is { } pressEnter) json["pressEnter"] = pressEnter;
        if (Language is { } language) json["language"] = language;
        if (Layout is { } layout) json["layout"] = layout.Id();
        if (ModeId is { } modeId) json["modeID"] = modeId;
        return json;
    }

    /// <summary>
    /// Lenient, so a profile saved by another version still loads: a field that's missing or of the wrong type counts as
    /// unset rather than losing every profile. Null only when it isn't an object at all. A missing ID is left empty for
    /// <see cref="WithUniqueIds"/> to fill in once.
    /// </summary>
    public static AppProfile? FromJson(JsonNode? node)
    {
        if (node is not JsonObject json) return null;
        var app = Text(json["app"]) ?? "";
        return new AppProfile
        {
            Id = Text(json["id"]) ?? "",
            App = app,
            Name = Text(json["name"]) ?? app,
            Instructions = Text(json["instructions"]) ?? "",
            // Saved by an older version as on or off, which "strength" refines (see PolishStrengths.Stored).
            Strength = PolishStrengths.Stored(Flag(json["polish"]), Text(json["strength"])),
            PressEnter = Flag(json["pressEnter"]),
            Language = Text(json["language"]),
            Layout = TextLayouts.From(Text(json["layout"])),
            // Saved before modes went by app: none. An empty one counts as none too.
            ModeId = StoredModeId(Text(json["modeID"])),
        };

        static string? Text(JsonNode? value) =>
            value is JsonValue v && v.GetValueKind() == System.Text.Json.JsonValueKind.String ? v.GetValue<string>() : null;

        static bool? Flag(JsonNode? value) =>
            value is JsonValue v && v.GetValueKind() is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False
                ? v.GetValue<bool>()
                : null;
    }

    /// <summary>A saved list; whatever isn't a profile in it is skipped.</summary>
    public static List<AppProfile> ListFromJson(JsonNode? node) =>
        node is JsonArray array ? array.Select(FromJson).OfType<AppProfile>().ToList() : [];

    public static JsonArray ListToJson(IEnumerable<AppProfile> profiles) => new(profiles.Select(p => (JsonNode)p.ToJson()).ToArray());

    /// <summary>
    /// The profiles with an ID each can be found by again (by an edit, Remove, or a retry from History): one saved without
    /// an ID, or with another's, gets a new one. Done once when they're loaded, and saved, so the IDs stay put.
    /// </summary>
    public static List<AppProfile> WithUniqueIds(IEnumerable<AppProfile> profiles)
    {
        var seen = new HashSet<string>();
        var result = new List<AppProfile>();
        foreach (var profile in profiles)
        {
            var unique = profile.Id.Trim().Length == 0 || seen.Contains(profile.Id)
                ? profile with { Id = Guid.NewGuid().ToString().ToUpperInvariant() }
                : profile;
            seen.Add(unique.Id);
            result.Add(unique);
        }
        return result;
    }
}

/// <summary>
/// What one dictation runs with: the global settings, with the overrides of the profile for the app it was spoken in.
/// Taken once, when the recording starts, and used for everything that dictation does (its speech-to-text, a clean-up
/// started ahead of time, the backup model, the Enter after the paste, a retry from History), so another app coming to
/// the front before the key is released doesn't change what the text was spoken for.
/// </summary>
/// <param name="Language">Spoken-language hint for speech-to-text; "" auto-detects.</param>
/// <param name="ExtraInstructions">The clean-up preferences: the global ones, then the app's.</param>
public sealed record DictationSettings(bool PolishEnabled, bool PressEnter, string Language, string ExtraInstructions)
{
    /// <summary>The profile applied; null when none was (the global settings as they are).</summary>
    public string? ProfileId { get; init; }
    public string? ProfileName { get; init; }
    /// <summary>How much structure the cleaned-up text gets (see <see cref="TextLayout"/>).</summary>
    public TextLayout Layout { get; init; } = TextLayout.Natural;
    /// <summary>How heavily the text is cleaned up while <see cref="PolishEnabled"/>: never <c>Off</c>, which <see cref="PolishEnabled"/> says.</summary>
    public PolishStrength Strength { get; init; } = PolishStrength.Standard;
    /// <summary>The kind of app whose recommended strength applied (see <see cref="RecommendedApps"/>); null when none did.</summary>
    public AppCategory? Recommendation { get; init; }
    /// <summary>
    /// The custom mode the profile applied names (WO-135, <see cref="AppProfile.ModeId"/>), whether or not it's still there
    /// and on: <see cref="CustomModeIn"/> says what runs. Null without one.
    /// </summary>
    public string? ModeId { get; init; }
    /// <summary>
    /// The profile's own preferences alone (<see cref="AppProfile.Instructions"/>, trimmed; "" without), which a mode gets as
    /// data (WO-141, <see cref="PolishOptions.CustomAppPreferences"/>): the clean-up gets them in
    /// <see cref="ExtraInstructions"/>, after the global ones.
    /// </summary>
    public string AppPreferences { get; init; } = "";

    /// <summary>
    /// The custom mode the dictation key runs with these settings (WO-135): the profile's, while it's there and on; null runs
    /// the clean-up.
    /// </summary>
    public CustomMode? CustomModeIn(IEnumerable<CustomMode> modes) => AppProfile.ModeChoiceOf(ModeId, modes).Running;

    /// <summary>The clean-up as it runs at <paramref name="strength"/>: on at that strength, or off.</summary>
    public DictationSettings WithStrength(PolishStrength strength) =>
        strength == PolishStrength.Off ? this with { PolishEnabled = false } : this with { PolishEnabled = true, Strength = strength };

    /// <summary>How heavily the text is cleaned up: <see cref="Strength"/>, or <c>Off</c>.</summary>
    public PolishStrength EffectiveStrength => PolishEnabled ? Strength : PolishStrength.Off;

    /// <summary>
    /// These settings with <paramref name="profile"/>'s overrides on top; unchanged without one. The layout is the
    /// profile's, else the built-in one of the app (<paramref name="app"/>, or the profile's own), else as it was.
    /// <paramref name="recommendation"/>: the kind of app it is, when the recommended settings are on (see
    /// <see cref="RecommendedApps"/>), whose strength applies unless the profile sets one; it only picks how heavily, never
    /// whether, so with clean-up off it changes nothing.
    /// </summary>
    public DictationSettings Applying(AppProfile? profile, string? app = null, AppCategory? recommendation = null)
    {
        var layout = profile?.Layout ?? TextLayouts.BuiltIn(app ?? profile?.App) ?? Layout;
        var settings = this with { Layout = layout };
        if (recommendation is { } kind && PolishEnabled && profile?.Strength is null)
        {
            settings = settings with { Strength = kind.Strength(), Recommendation = kind };
        }
        if (profile is null) return settings;
        if (profile.Strength is { } strength) settings = settings.WithStrength(strength);
        return settings with
        {
            PressEnter = profile.PressEnter ?? PressEnter,
            Language = profile.Language ?? Language,
            ExtraInstructions = Combine(ExtraInstructions, profile.Instructions),
            ProfileId = profile.Id,
            ProfileName = profile.Name,
            Layout = layout,
            ModeId = profile.ModeId,
            AppPreferences = profile.Instructions.Trim(),
        };
    }

    /// <summary>
    /// Whether these are the settings <paramref name="app"/> (the one in front when the key is released, or when the text
    /// goes in) gets: it has the same profile as the app the dictation was started in, or, like that one, none. Otherwise
    /// the text goes to the clipboard, and Enter isn't pressed: one app's profile never sends the text in another (a
    /// terminal, say), and an app's own profile isn't skipped. Without profiles on either side, the text goes where it
    /// always has.
    /// </summary>
    public bool Suit(string? app, IEnumerable<AppProfile> profiles) => AppProfile.Matching(app, profiles)?.Id == ProfileId;

    /// <summary>
    /// Whether transcripts saved with a recording can stand in for this run's: only when it's cut into the same chunks
    /// (<see cref="Chunker.Layout"/>) and transcribed with the same language hint, which a profile or the global setting
    /// may have changed since. A record from before the hint was saved (null) is taken to have auto-detected, the default,
    /// so only a run that auto-detects reuses its transcripts; any other sends its chunks again.
    /// </summary>
    public bool ReusesTranscripts(int? layout, string? savedLanguage) => layout == Chunker.Layout && (savedLanguage ?? "") == Language;

    /// <summary>
    /// The global preferences, then the app's on a line of their own; the prompt shows both as the speaker's own
    /// preferences, after the tuned instructions, never in their place.
    /// </summary>
    internal static string Combine(string global, string app) =>
        string.Join("\n", new[] { global, app }.Select(s => s.Trim()).Where(s => s.Length > 0));
}

/// <summary>
/// What an app's row on the Apps page names under its name (WO-141), shared so both apps name the same things: each app
/// words the parts itself. Under a mode that runs, what runs: the mode, Enter, the spoken language and the app's own
/// preferences, which go with the mode; the strength and the layout are left out, since they only apply when the mode
/// can't run. With no mode, a deleted one or one that's off, the clean-up's settings as before (WO-135). As macOS'
/// <c>AppProfileSummary</c>.
/// </summary>
public static class AppProfileSummary
{
    public abstract record Part
    {
        private Part() { }

        /// <summary>The mode that runs.</summary>
        public sealed record Mode(CustomMode Running) : Part;
        /// <summary>The mode chosen, but off: the clean-up runs.</summary>
        public sealed record ModeOff(CustomMode Chosen) : Part;
        /// <summary>The mode chosen was deleted: the clean-up runs.</summary>
        public sealed record ModeDeleted : Part;
        public sealed record Strength(PolishStrength Value) : Part;
        public sealed record PressEnter(bool Value) : Part;
        public sealed record Language(string Code) : Part;
        public sealed record Layout(TextLayout Value) : Part;
        /// <summary>The app's own clean-up preferences (no mode runs).</summary>
        public sealed record CleanUpPreferences : Part;
        /// <summary>The app's own preferences, which go with the mode that runs (and with the clean-up when it can't).</summary>
        public sealed record Preferences : Part;

        /// <summary>Its name in the shared cases.</summary>
        public string Key => this switch
        {
            Mode => "mode",
            ModeOff => "modeOff",
            ModeDeleted => "modeDeleted",
            Strength => "strength",
            PressEnter => "pressEnter",
            Language => "language",
            Layout => "layout",
            CleanUpPreferences => "cleanUpPreferences",
            _ => "preferences",
        };
    }

    /// <summary>
    /// The parts of <paramref name="profile"/>'s summary, in order, given the speaker's <paramref name="modes"/> now; empty
    /// when it follows the usual settings in everything.
    /// </summary>
    public static List<Part> Parts(AppProfile profile, IEnumerable<CustomMode> modes)
    {
        var choice = profile.ModeChoiceIn(modes);
        var hasPreferences = profile.Instructions.Trim().Length > 0;
        var parts = new List<Part>();
        if (choice is AppProfile.ModeChoice.Runs runs)
        {
            parts.Add(new Part.Mode(runs.Mode));
            if (profile.PressEnter is { } enter) parts.Add(new Part.PressEnter(enter));
            if (profile.Language is { } language) parts.Add(new Part.Language(language));
            if (hasPreferences) parts.Add(new Part.Preferences());
            return parts;
        }
        if (choice is AppProfile.ModeChoice.Off off) parts.Add(new Part.ModeOff(off.Mode));
        if (choice is AppProfile.ModeChoice.Deleted) parts.Add(new Part.ModeDeleted());
        if (profile.Strength is { } strength) parts.Add(new Part.Strength(strength));
        if (profile.PressEnter is { } pressEnter) parts.Add(new Part.PressEnter(pressEnter));
        if (profile.Language is { } code) parts.Add(new Part.Language(code));
        if (profile.Layout is { } layout) parts.Add(new Part.Layout(layout));
        if (hasPreferences) parts.Add(new Part.CleanUpPreferences());
        return parts;
    }

    /// <summary>
    /// "Clean-up and layout ›" (WO-173): the line an open app's strength and layout are folded under. What it says while
    /// it's closed, and whether it starts open.
    /// </summary>
    /// <param name="Mode">
    /// The mode that runs here: the strength and the layout are only for when it can't ("If “Email reply” can't run:
    /// Standard"). Null when the clean-up runs.
    /// </param>
    /// <param name="Strength">The strength the app gets: its own, else the usual one for it.</param>
    /// <param name="Layout">The layout the app was given. Null: its own by default ("as the app does").</param>
    /// <param name="NamesLayout">
    /// Whether the line names the layout: not while clean-up is off, which uses none, nor under a mode that runs unless
    /// the app was given one.
    /// </param>
    /// <param name="StartsOpen">
    /// Open from the start when one of its rows differs from the default and no mode runs, so a choice is never hidden.
    /// </param>
    public sealed record CleanUpLine(CustomMode? Mode, PolishStrength Strength, TextLayout? Layout, bool NamesLayout, bool StartsOpen);

    /// <summary>
    /// The line for <paramref name="profile"/>, given the speaker's <paramref name="modes"/> and the strength the app gets
    /// without one of its own.
    /// </summary>
    public static CleanUpLine CleanUpLineOf(AppProfile profile, IEnumerable<CustomMode> modes, PolishStrength defaultStrength)
    {
        var mode = profile.ModeChoiceIn(modes) is AppProfile.ModeChoice.Runs runs ? runs.Mode : null;
        var strength = profile.Strength ?? defaultStrength;
        return new CleanUpLine(mode, strength, profile.Layout,
                               NamesLayout: strength != PolishStrength.Off && (mode == null || profile.Layout != null),
                               StartsOpen: mode == null && (profile.Strength != null || profile.Layout != null));
    }
}

/// <summary>
/// The modes the menu-bar panel's Your modes tile lists (WO-154): those that are on, in the order of their keys' slots
/// (1 to <see cref="CustomModes.Limit"/>), a mode without a slot after them in the order it was made, and at most
/// <see cref="CustomModes.Limit"/>, so the tile is bounded however many modes there are. As macOS'.
/// </summary>
public static class PanelModeList
{
    public static List<CustomMode> Rows(IEnumerable<CustomMode> modes, IReadOnlyDictionary<int, string> slots)
    {
        var slotOf = new Dictionary<string, int>();
        foreach (var (slot, id) in slots)
        {
            if (slot < 1 || slot > CustomModes.Limit) continue;
            if (slotOf.TryGetValue(id, out var taken) && taken <= slot) continue;
            slotOf[id] = slot;
        }
        return modes.Select((mode, index) => (mode, index))
            .Where(entry => entry.mode.IsOn)
            .OrderBy(entry => slotOf.TryGetValue(entry.mode.Id, out var slot) ? slot : int.MaxValue)
            .ThenBy(entry => entry.index)
            .Select(entry => entry.mode)
            .Take(CustomModes.Limit)
            .ToList();
    }

    /// <summary>The screen height (DIPs; points on macOS) from which the tile lists every row (WO-160).</summary>
    public const double FullHeight = 900;
    /// <summary>The screen height from which it lists <see cref="MiddleRows"/>; below it, <see cref="FewestRows"/>.</summary>
    public const double MiddleHeight = 800;
    public const int MiddleRows = 4;
    public const int FewestRows = 3;

    /// <summary>
    /// How many of <paramref name="count"/> listed modes the tile shows on a screen whose visible height is
    /// <paramref name="screenHeight"/> (WO-160), and how many it leaves to its "+ N more" row (which lands on Keys &amp;
    /// modes › Modes): all of them from <see cref="FullHeight"/>, <see cref="MiddleRows"/> from <see cref="MiddleHeight"/>,
    /// <see cref="FewestRows"/> below it, and never more than <paramref name="count"/>. <c>More</c> is 0 when all show.
    /// As macOS'.
    /// </summary>
    public static (int Rows, int More) Shown(int count, double screenHeight)
    {
        var listed = Math.Max(0, count);
        var limit = screenHeight >= FullHeight ? listed : screenHeight >= MiddleHeight ? MiddleRows : FewestRows;
        var rows = Math.Min(listed, limit);
        return (rows, listed - rows);
    }
}
