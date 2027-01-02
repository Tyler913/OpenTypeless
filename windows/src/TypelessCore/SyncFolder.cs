using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TypelessCore;

/// <summary>
/// Sync through a folder (WO-76): the vocabulary (with its "heard → written" pairs), snippets, learned and forgotten
/// terms, app settings, the speaker's modes and the Style page, kept the same on every PC and Mac that points at one folder the user
/// picks (OneDrive, iCloud Drive, Dropbox, Syncthing). Never an API key: only what the snapshot is given goes in.
///
/// The folder holds one file, <c>OpenTypeless-sync.json</c>: for each kind of thing ("collection"), its entries by key,
/// each with its value, when it last changed (<c>updatedAt</c>, milliseconds since 1970), which device changed it, and a
/// tombstone (<c>deleted</c>) once it's removed, so a removal reaches the other computers instead of the entry coming
/// back. Merging is entry by entry, the newest change winning; a change made without having seen another (<c>base</c>
/// older than it) keeps the value it beat in <c>replaced</c>, so a conflict never drops an edit silently. Each device also
/// keeps the merged entries as its own state: what changed since the last sync is what differs from it. A change is
/// stamped later than the version it replaces, even when that one's clock was ahead (clock skew). Copies a cloud service
/// makes in a conflict ("OpenTypeless-sync-DESKTOP.json", "OpenTypeless-sync (1).json") are merged in too. Fields and
/// collections this version doesn't know are kept as they are. The same on macOS (<c>SyncFolder</c>);
/// <c>testdata/sync-cases.json</c> keeps the two the same.
/// </summary>
public static partial class SyncFolder
{
    public const string FileName = "OpenTypeless-sync.json";
    public const string Format = "OpenTypeless sync";
    public const long Version = 1;
    /// <summary>
    /// What is synced, in the order the file lists it. "aboutMe" (WO-186) is a collection of its own and not more of
    /// "settings": a version from before it keeps a collection it doesn't know as it is, but would take a setting it doesn't
    /// know for one removed there. "starred" (WO-196), the words to always get right, stands after "vocabulary", whose words
    /// they are: <see cref="MakePlan"/> goes by this order. "modes" and "modeOrder" (WO-199) are the speaker's own modes.
    /// "sites" (WO-209), the websites with settings, are a collection of their own for the reason "aboutMe" is one, and not
    /// more of "profiles": a version from before them would keep one there as an app's, and has nothing that runs it.
    /// </summary>
    public static readonly string[] Collections = ["vocabulary", "learned", "forgotten", "snippets", "profiles", "settings", "aboutMe", "starred", Modes, ModeOrder, Sites];
    /// <summary>The websites with settings of their own (WO-209), by their host.</summary>
    public const string Sites = "sites";
    /// <summary>The clean-up preferences that are synced.</summary>
    public static readonly string[] SettingNames = ["extraInstructions", "styleNote"];
    /// <summary>How long a tombstone is kept: a computer that hasn't synced for longer may bring a removed entry back.</summary>
    public const long TombstoneLifetime = 180L * 24 * 3_600_000;
    /// <summary>A change is synced this long after the last one.</summary>
    public static readonly TimeSpan Debounce = TimeSpan.FromSeconds(2);
    /// <summary>How often the folder is read even when nothing says it changed.</summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(5);
    /// <summary>
    /// How long a sync file that can't be read is left alone (it may still be downloading) before it's moved aside and
    /// written again.
    /// </summary>
    public static readonly TimeSpan UnreadableGrace = TimeSpan.FromMinutes(10);
    /// <summary>Time stamps are held to this (the year 33658), so one from a broken clock can't overflow.</summary>
    internal const long MaxStamp = 1_000_000_000_000_000;

    private static readonly string[] AppFields = ["macApp", "windowsApp"];

    // MARK: Entries

    /// <param name="Value">The entry's value; null once it's removed (a tombstone).</param>
    /// <param name="UpdatedAt">When it last changed, in milliseconds since 1970.</param>
    /// <param name="Device">The device that changed it.</param>
    /// <param name="Base"><c>UpdatedAt</c> of the version this change replaced; 0 for a new entry.</param>
    /// <param name="Replaced">The value a conflicting change had, kept when this one won.</param>
    /// <param name="Extra">Fields this version doesn't know.</param>
    public sealed record Entry(JsonObject? Value, long UpdatedAt, string Device, long Base = 0, JsonNode? Replaced = null,
                               JsonObject? Extra = null)
    {
        public bool IsDeleted => Value is null;
        public JsonObject ExtraFields => Extra ?? new JsonObject();
    }

    /// <summary>One thing the app holds, in the form the file keeps it.</summary>
    public sealed record Item(string Key, JsonObject Value);

    // MARK: Values

    /// <summary>The field of a profile that names its app on <paramref name="platform"/>: a bundle ID on macOS, an executable on Windows.</summary>
    public static string AppField(string platform) => platform == "Windows" ? "windowsApp" : "macApp";

    /// <summary>
    /// The fields of a collection's values this app writes; any other field (a newer version's, or the other platform's
    /// app) is kept as it is when the entry changes here.
    /// </summary>
    internal static HashSet<string> KnownFields(string collection, string platform) => collection switch
    {
        "vocabulary" or "starred" => ["text"],
        "learned" => ["term", "heardAs", "learnedAt"],
        "forgotten" => ["term"],
        "snippets" => ["trigger", "expansion"],
        "profiles" => ["name", "instructions", "polish", "strength", "pressEnter", "language", "layout", "modeID", AppField(platform)],
        Sites => ["site", "instructions", "polish", "strength", "pressEnter", "language", "layout", "modeID"],
        "settings" or "aboutMe" => ["name", "value"],
        Modes => ["id", "name", "instruction", "isOn", "context", "model", "modelProvider", "examples", "starter"],
        ModeOrder => ["ids"],
        _ => [],
    };

    /// <summary>
    /// The key a value is found by in its collection: the same thing on every computer, whatever its ID there. Null for a
    /// value that can't be synced (no text).
    /// </summary>
    public static string? Key(string collection, JsonObject value)
    {
        string? Text(string field)
        {
            var trimmed = StringOf(value[field])?.Trim() ?? "";
            return trimmed.Length == 0 ? null : trimmed;
        }
        switch (collection)
        {
            case "vocabulary":
            case "starred":
            {
                if (Text("text") is not { } entry) return null;
                var normalized = VocabularyEntry.Normalized(entry);
                return normalized.Length == 0 ? null : KeyFold.Lower(normalized);
            }
            case "learned":
            case "forgotten":
                return Text("term") is { } term ? KeyFold.Lower(term) : null;
            case "snippets":
            {
                if (Text("trigger") is not { } trigger) return null;
                var key = SnippetExpander.Key(trigger);
                return key.Length == 0 ? null : key;
            }
            case "profiles":
            {
                if (Text("name") is { } name) return KeyFold.Lower(name);
                foreach (var field in AppFields)
                    if (Text(field) is { } app) return AppProfile.MatchKey(app);
                return null;
            }
            case "settings":
                return Text("name") is { } setting && SettingNames.Contains(setting) ? setting : null;
            case "aboutMe":
                return Text("name") is { } about && Enum.GetValues<AboutMeField>().Any(f => AboutMe.RawValue(f) == about) ? about : null;
            case Modes:
                return Text("id");
            case Sites:
                return Text("site") is { } site ? WebSite.HostOf(WebSite.Prefix + site) : null;
            case ModeOrder:
                return OrderKey;
            default:
                return null;
        }
    }

    /// <summary>
    /// The items for a collection's values, in order. A value with no key is left out; a second profile with a name
    /// already taken gets its own key ("slack#2"), and a second of anything else is the same entry, so it's left out.
    /// </summary>
    public static List<Item> Items(string collection, IEnumerable<JsonObject> values)
    {
        var list = values.ToList();
        return list.Zip(Keys(collection, list)).Where(p => p.Second is not null).Select(p => new Item(p.Second!, p.First)).ToList();
    }

    /// <summary>The key of each value, in order, as <see cref="Items"/> gives them; null for one it leaves out.</summary>
    public static List<string?> Keys(string collection, IEnumerable<JsonObject> values)
    {
        var seen = new HashSet<string>();
        var result = new List<string?>();
        foreach (var value in values)
        {
            var key = Key(collection, value);
            if (key is not null && seen.Contains(key))
            {
                if (collection != "profiles")
                {
                    key = null;
                }
                else
                {
                    var number = 2;
                    while (seen.Contains($"{key}#{number}")) number++;
                    key = $"{key}#{number}";
                }
            }
            if (key is not null) seen.Add(key);
            result.Add(key);
        }
        return result;
    }

    public static JsonObject VocabularyValue(string entry) => new() { ["text"] = VocabularyEntry.Normalized(entry) };

    /// <summary>A word to always get right (WO-196), by its entry in the vocabulary.</summary>
    public static JsonObject StarredValue(string entry) => new() { ["text"] = WordList.StarKey(entry) };

    public static JsonObject LearnedValue(string term, IEnumerable<string> heardAs, DateTimeOffset learnedAt) => new()
    {
        ["term"] = term,
        ["heardAs"] = new JsonArray(heardAs.Select(h => (JsonNode)JsonValue.Create(h)).ToArray()),
        ["learnedAt"] = Math.Clamp(learnedAt.ToUnixTimeMilliseconds(), 0, MaxStamp),
    };

    public static JsonObject ForgottenValue(string term) => new() { ["term"] = term };

    public static JsonObject SnippetValue(string trigger, string expansion) => new() { ["trigger"] = trigger, ["expansion"] = expansion };

    public static JsonObject SettingValue(string name, string value) => new() { ["name"] = name, ["value"] = value };

    /// <summary>A field of About me (WO-186).</summary>
    public static JsonObject AboutMeValue(AboutMeField field, string value) => SettingValue(AboutMe.RawValue(field), value);

    /// <summary>A profile as the file keeps it: by name, with this platform's app, and its overrides as the profile saves them.</summary>
    public static JsonObject ProfileValue(AppProfile profile, string platform)
    {
        var json = profile.ToJson();
        json.Remove("id");
        json.Remove("app");
        json[AppField(platform)] = profile.App;
        if (json["instructions"] is null) json["instructions"] = "";
        return json;
    }

    /// <summary>A website's profile (WO-209) as the file keeps it: by its host, the same on every platform, with its overrides.</summary>
    public static JsonObject SiteValue(AppProfile profile)
    {
        var json = profile.ToJson();
        foreach (var field in new[] { "id", "app", "name" }) json.Remove(field);
        json["site"] = profile.Site ?? "";
        return json;
    }

    /// <summary>What the file holds of the app profiles: "profiles", the apps', and "sites", the websites'.</summary>
    public static Dictionary<string, List<Item>> ProfileItems(IEnumerable<AppProfile> profiles, string platform)
    {
        var all = profiles.ToList();
        return new()
        {
            ["profiles"] = Items("profiles", all.Where(p => !WebSite.IsSite(p.App)).Select(p => ProfileValue(p, platform))),
            [Sites] = Items(Sites, all.Where(p => WebSite.IsSite(p.App)).Select(SiteValue)),
        };
    }

    /// <summary>
    /// The profiles with what a sync brought in place of theirs: each keeps its place and its ID, one that's gone goes, a
    /// new one comes last. Null for a collection that didn't change, whose profiles stay as they are, as does one that
    /// can't be synced (no name and no app).
    /// </summary>
    public static List<AppProfile> MergedProfiles(IReadOnlyList<AppProfile> current, IReadOnlyList<Item>? apps, IReadOnlyList<Item>? sites, string platform)
    {
        var result = current.Select(p => (AppProfile?)p).ToList();
        var added = new List<AppProfile>();
        void Merge(IReadOnlyList<Item>? items, string collection, bool ofSites)
        {
            if (items is null) return;
            var places = Enumerable.Range(0, current.Count).Where(i => WebSite.IsSite(current[i].App) == ofSites).ToList();
            var keys = Keys(collection, places.Select(i => ofSites ? SiteValue(current[i]) : ProfileValue(current[i], platform)));
            var place = new Dictionary<string, int>();
            foreach (var (index, key) in places.Zip(keys))
            {
                if (key is null) continue;
                place[key] = index;
                result[index] = null;
            }
            foreach (var item in items)
            {
                var known = place.TryGetValue(item.Key, out var index);
                var id = known ? current[index].Id : Guid.NewGuid().ToString().ToUpperInvariant();
                if ((ofSites ? SiteProfile(item.Value, id) : Profile(item.Value, platform, id)) is not { } profile) continue;
                if (known) result[index] = profile;
                else added.Add(profile);
            }
        }
        Merge(apps, "profiles", false);
        Merge(sites, Sites, true);
        return AppProfile.WithUniqueIds([.. result.OfType<AppProfile>(), .. added]);
    }

    /// <summary>
    /// <paramref name="snapshot"/> with the modes its app profiles lost: until 3.23.0 a sync left out a profile's
    /// <c>modeID</c> and so took it off this computer, while <paramref name="state"/>, what the last sync held, kept it. A
    /// profile without one takes that one back. For the first sync after the update only: later, a profile without a mode is
    /// one the speaker took it off.
    /// </summary>
    public static Dictionary<string, List<Item>> RestoringModes(IReadOnlyDictionary<string, List<Item>> snapshot,
                                                                IReadOnlyDictionary<string, Dictionary<string, Entry>> state)
    {
        var result = snapshot.ToDictionary(c => c.Key, c => c.Value);
        if (!result.TryGetValue("profiles", out var items) || !state.TryGetValue("profiles", out var saved)) return result;
        result["profiles"] = items.Select(item =>
        {
            if (item.Value["modeID"] is not null || !saved.TryGetValue(item.Key, out var entry)
                || StringOf(entry.Value?["modeID"]) is not { Length: > 0 } mode) return item;
            var value = (JsonObject)item.Value.DeepClone();
            value["modeID"] = mode;
            return item with { Value = value };
        }).ToList();
        return result;
    }

    /// <summary>The profile a value is on <paramref name="platform"/>, with <paramref name="id"/>; null when it has no app here.</summary>
    public static AppProfile? Profile(JsonObject value, string platform, string id)
    {
        if (StringOf(value[AppField(platform)]) is not { } app || app.Trim().Length == 0) return null;
        var json = (JsonObject)value.DeepClone();
        foreach (var field in AppFields) json.Remove(field);
        json["id"] = id;
        json["app"] = app;
        return AppProfile.FromJson(json);
    }

    /// <summary>The website's profile a value is (WO-209), with <paramref name="id"/>; null when its host can't be read.</summary>
    public static AppProfile? SiteProfile(JsonObject value, string id)
    {
        if (Key(Sites, value) is not { } host) return null;
        var json = (JsonObject)value.DeepClone();
        var site = WebSite.NewProfile(host);
        json["id"] = id;
        json["app"] = site.App;
        json["name"] = site.Name;
        return AppProfile.FromJson(json);
    }

    /// <summary>
    /// Whether an entry is one this platform holds: a profile only with an app here (one made on the other platform for an
    /// app this one hasn't seen stays in the file, untouched, and so does a website an older version wrote there), a
    /// website only with a host this version can read, a mode only when it can be one here. The modes' order is
    /// never one more or one less.
    /// </summary>
    internal static bool AppliesHere(string collection, JsonObject? value, string platform) => collection switch
    {
        "profiles" => (StringOf(value?[AppField(platform)])?.Trim() ?? "") is { Length: > 0 } app && !WebSite.IsSite(app),
        Sites => value is not null && Key(Sites, value) is not null,
        Modes => Mode(value) is not null,
        ModeOrder => false,
        _ => true,
    };

    /// <summary>The value as this app holds it: its own fields only.</summary>
    internal static JsonObject LocalPart(JsonObject value, HashSet<string> known)
    {
        var result = new JsonObject();
        foreach (var (field, node) in value)
            if (known.Contains(field)) result[field] = node?.DeepClone();
        return result;
    }

    /// <summary><paramref name="local"/> over the fields of <paramref name="previous"/> this app doesn't write.</summary>
    internal static JsonObject Overlay(JsonObject local, JsonObject? previous, HashSet<string> known)
    {
        var result = (JsonObject)local.DeepClone();
        if (previous is null) return result;
        foreach (var (field, node) in previous)
            if (!known.Contains(field) && !result.ContainsKey(field)) result[field] = node?.DeepClone();
        return result;
    }

    /// <summary>
    /// A value that is only the default (an empty clean-up preference): seen for the first time, it's stamped as old as can
    /// be, so a computer that joins doesn't blank what the others have.
    /// </summary>
    internal static bool IsDefault(string collection, JsonObject value) =>
        collection is "settings" or "aboutMe" && (StringOf(value["value"]) ?? "").Trim().Length == 0;

    // MARK: Stamping and merging

    /// <summary>The collections whose keys are text in lower case (<see cref="KeyFold"/>). A snippet's is made its own way.</summary>
    private static readonly string[] FoldedCollections = ["vocabulary", "starred", "learned", "forgotten", "profiles"];

    /// <summary>
    /// <paramref name="entries"/> with the keys an older version here wrote with İ in them under the key they have now. Only
    /// what such an entry holds comes along: a removal under the old key was mostly an app that didn't find its own word
    /// under it, and would take the word off every computer. Once every app that syncs is this version, none is left in the
    /// file.
    /// </summary>
    internal static IReadOnlyDictionary<string, Dictionary<string, Entry>> Refolded(IReadOnlyDictionary<string, Dictionary<string, Entry>> entries)
    {
        if (!FoldedCollections.Any(c => entries.TryGetValue(c, out var keys) && keys.Keys.Any(k => k.Contains(KeyFold.DottedI)))) return entries;
        var result = entries.ToDictionary(c => c.Key, c => new Dictionary<string, Entry>(c.Value));
        foreach (var collection in FoldedCollections)
        {
            if (!result.TryGetValue(collection, out var keys)) continue;
            foreach (var (key, entry) in keys.Where(e => e.Key.Contains(KeyFold.DottedI)).ToList())
            {
                keys.Remove(key);
                if (entry.IsDeleted) continue;
                var folded = KeyFold.Lower(key);
                if (!keys.TryGetValue(folded, out var other) || IsNewer(entry, other)) keys[folded] = entry;
            }
        }
        return result;
    }

    /// <summary>
    /// The state with this computer's changes since: an entry new or changed here is stamped <paramref name="now"/> (or
    /// just after the version it replaces, if that one is later), and one gone from here becomes a tombstone. An entry seen
    /// here for the first time that the folder already holds ("collection/key" in <paramref name="yielding"/>: a computer
    /// joining) is stamped as old as can be, so what the folder has wins, and <see cref="MakePlan"/> keeps this one's value
    /// beside it.
    /// </summary>
    public static Dictionary<string, Dictionary<string, Entry>> Stamp(IReadOnlyDictionary<string, List<Item>> snapshot,
                                                                      IReadOnlyDictionary<string, Dictionary<string, Entry>> state,
                                                                      string device, string platform, long now,
                                                                      IReadOnlySet<string>? yielding = null)
    {
        var result = state.ToDictionary(c => c.Key, c => new Dictionary<string, Entry>(c.Value));
        foreach (var collection in Collections)
        {
            if (!snapshot.TryGetValue(collection, out var items)) continue;
            var known = KnownFields(collection, platform);
            var entries = result.TryGetValue(collection, out var existing) ? existing : [];
            var present = new HashSet<string>();
            foreach (var item in items)
            {
                present.Add(item.Key);
                entries.TryGetValue(item.Key, out var previous);
                var value = collection switch
                {
                    Modes => ModeStamped(item.Value, previous?.Value, known),
                    ModeOrder => OrderStamped(item.Value, previous?.Value, result.GetValueOrDefault(Modes)),
                    _ => Overlay(item.Value, previous?.Value, known),
                };
                if (previous is not null && previous.Value is not null && JsonNode.DeepEquals(previous.Value, value)) continue;
                var at = Math.Max(now, (previous?.UpdatedAt ?? -1) + 1);
                if (previous is null && (IsDefault(collection, value) || yielding?.Contains($"{collection}/{item.Key}") == true)) at = 0;
                entries[item.Key] = new Entry(value, at, device, previous?.UpdatedAt ?? 0, null, ExtraAfter(collection, previous?.Extra));
            }
            foreach (var (key, entry) in entries.ToList())
            {
                if (present.Contains(key) || entry.IsDeleted || !AppliesHere(collection, entry.Value, platform)) continue;
                entries[key] = new Entry(null, Math.Max(now, entry.UpdatedAt + 1), device, entry.UpdatedAt, null, ExtraAfter(collection, entry.Extra));
            }
            result[collection] = entries;
        }
        return result;
    }

    /// <summary>
    /// Which of two versions of an entry wins: the later; at the same time, the device that sorts first, then a removal.
    /// At the same time and device (two copies of one change, one filled in by a merge), the value that sorts last, as
    /// <see cref="Canonical"/> text, so every computer picks the same one.
    /// </summary>
    internal static bool IsNewer(Entry a, Entry b)
    {
        if (a.UpdatedAt != b.UpdatedAt) return a.UpdatedAt > b.UpdatedAt;
        if (a.Device != b.Device) return Precedes(a.Device, b.Device);
        if (a.IsDeleted != b.IsDeleted) return a.IsDeleted;
        if (a.Value is null || b.Value is null) return false;
        return Precedes(Canonical(b.Value), Canonical(a.Value));
    }

    /// <summary>Ordinal order of the UTF-8 bytes, the same as macOS's for these strings.</summary>
    internal static bool Precedes(string a, string b)
    {
        var left = Encoding.UTF8.GetBytes(a);
        var right = Encoding.UTF8.GetBytes(b);
        return left.AsSpan().SequenceCompareTo(right) < 0;
    }

    private static int Order(Entry a, Entry b) => IsNewer(a, b) ? -1 : IsNewer(b, a) ? 1 : 0;

    /// <summary>Compact JSON with sorted keys, written the same way on both platforms, to compare values by.</summary>
    internal static string Canonical(JsonNode? node)
    {
        switch (node)
        {
            case null:
                return "null";
            case JsonObject obj:
            {
                var keys = obj.Select(p => p.Key).ToList();
                keys.Sort((x, y) => Precedes(x, y) ? -1 : Precedes(y, x) ? 1 : 0);
                return "{" + string.Join(",", keys.Select(k => Quoted(k) + ":" + Canonical(obj[k]))) + "}";
            }
            case JsonArray array:
                return "[" + string.Join(",", array.Select(Canonical)) + "]";
            default:
            {
                var value = (JsonValue)node;
                switch (value.GetValueKind())
                {
                    case JsonValueKind.True: return "true";
                    case JsonValueKind.False: return "false";
                    case JsonValueKind.String: return Quoted(value.GetValue<string>());
                    case JsonValueKind.Number:
                        if (LongOf(value) is { } whole) return whole.ToString(CultureInfo.InvariantCulture);
                        return double.TryParse(value.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d)
                            ? d.ToString("R", CultureInfo.InvariantCulture) : "null";
                    default: return "null";
                }
            }
        }
    }

    private static string Quoted(string text)
    {
        var result = new StringBuilder("\"");
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value == '"') result.Append("\\\"");
            else if (rune.Value == '\\') result.Append("\\\\");
            else if (rune.Value < 0x20) result.Append("\\u").Append(rune.Value.ToString("x4", CultureInfo.InvariantCulture));
            else result.Append(rune.ToString());
        }
        return result.Append('"').ToString();
    }

    /// <summary>
    /// Every version of every entry merged: the newest of each wins. A version that lost without the winner having seen it
    /// (it's later than the winner's <c>Base</c>) is kept in <c>Replaced</c>. A profile keeps the other platform's app from
    /// any version; of the modes' order the newest is all there is. Tombstones older than <see cref="TombstoneLifetime"/> are dropped.
    /// </summary>
    public static Dictionary<string, Dictionary<string, Entry>> Merge(IEnumerable<IReadOnlyDictionary<string, Dictionary<string, Entry>>> sources, long now)
    {
        var versions = new Dictionary<string, Dictionary<string, List<Entry>>>();
        foreach (var source in sources)
            foreach (var (collection, entries) in source)
            {
                if (!versions.TryGetValue(collection, out var keys)) versions[collection] = keys = [];
                foreach (var (key, entry) in entries)
                {
                    if (!keys.TryGetValue(key, out var list)) keys[key] = list = [];
                    list.Add(entry);
                }
            }
        var result = new Dictionary<string, Dictionary<string, Entry>>();
        foreach (var (collection, keys) in versions)
        {
            var merged = new Dictionary<string, Entry>();
            foreach (var (key, candidates) in keys)
            {
                var ordered = candidates.ToList();
                ordered.Sort(Order);
                var winner = ordered[0];
                if (winner.IsDeleted && winner.UpdatedAt < now - TombstoneLifetime) continue;
                // Every version kept beside this change, on whichever computer: the newest is, so all of them keep the same one.
                var beside = new List<JsonNode>();
                if (winner.Replaced is not null) beside.Add(winner.Replaced);
                var extra = (JsonObject)winner.ExtraFields.DeepClone();
                // Other copies of the same change: what a merge kept on one of them is kept.
                foreach (var copy in ordered.Skip(1).Where(c => c.UpdatedAt == winner.UpdatedAt && c.Device == winner.Device))
                {
                    if (copy.Replaced is not null) beside.Add(copy.Replaced);
                    foreach (var (field, node) in copy.ExtraFields)
                        if (!extra.ContainsKey(field)) extra[field] = node?.DeepClone();
                }
                var loser = ordered.Skip(1).FirstOrDefault(c =>
                    !c.IsDeleted && c.UpdatedAt > winner.Base && !JsonNode.DeepEquals(c.Value, winner.Value)
                    && !(c.UpdatedAt == winner.UpdatedAt && c.Device == winner.Device));
                if (loser is not null && collection != ModeOrder)
                {
                    beside.Add(new JsonObject
                    {
                        ["device"] = loser.Device,
                        ["updatedAt"] = loser.UpdatedAt,
                        ["value"] = loser.Value!.DeepClone(),
                    });
                }
                var replaced = beside.OrderByDescending(kept => kept is JsonObject ? LongOf(kept["updatedAt"]) ?? 0 : 0)
                                     .ThenBy(Canonical, ByBytes).FirstOrDefault()?.DeepClone();
                var value = (JsonObject?)winner.Value?.DeepClone();
                if (collection == "profiles" && value is not null)
                {
                    foreach (var field in AppFields)
                    {
                        if ((StringOf(value[field]) ?? "").Length > 0) continue;
                        var app = ordered.Select(c => c.Value?[field]).FirstOrDefault(n => (StringOf(n) ?? "").Length > 0);
                        if (app is not null) value[field] = app.DeepClone();
                    }
                }
                merged[key] = new Entry(value, winner.UpdatedAt, winner.Device, winner.Base, replaced, extra.Count > 0 ? extra : null);
            }
            result[collection] = merged;
        }
        return result;
    }

    /// <summary>What a sync does here.</summary>
    /// <param name="OverLimit">
    /// Vocabulary terms the folder holds that weren't added here, because the vocabulary would hold more than its limit
    /// (<see cref="VocabularyTransfer.MaxTerms"/>, WO-82). They stay in the file, for the computers that have room.
    /// </param>
    /// <param name="ModesOverLimit">Likewise the modes that weren't added, because there are <see cref="CustomModes.Limit"/> here (WO-199).</param>
    public sealed record Changes(int Added = 0, int Updated = 0, int Removed = 0, int OverLimit = 0, int ModesOverLimit = 0)
    {
        public bool IsEmpty => Added == 0 && Updated == 0 && Removed == 0 && OverLimit == 0 && ModesOverLimit == 0;
    }

    /// <summary>
    /// A word that's gone takes its star along (WO-196), also when an older version, which doesn't know the stars, or a
    /// computer that hadn't seen the star removed it. From the merged entries alone, so every computer comes to the same.
    /// </summary>
    private static void DropStars(Dictionary<string, Dictionary<string, Entry>> entries)
    {
        if (!entries.TryGetValue("vocabulary", out var words) || !entries.TryGetValue("starred", out var stars)) return;
        foreach (var (key, star) in stars.ToList())
        {
            if (star.IsDeleted || !words.TryGetValue(key, out var word) || !word.IsDeleted) continue;
            stars[key] = new Entry(null, Math.Max(word.UpdatedAt, star.UpdatedAt + 1), word.Device, star.UpdatedAt, null, star.Extra);
        }
    }

    /// <param name="Entries">The merged entries: what the file holds.</param>
    /// <param name="Live">
    /// What the app holds afterwards, by collection: its own items in its order, updated, without the removed ones, then
    /// the new ones, oldest first; the modes in the order every computer has them in (WO-199).
    /// </param>
    /// <param name="State">
    /// This computer's new state: <paramref name="Entries"/> without the vocabulary terms (and stars, and modes) left out for
    /// the limit, so the next sync doesn't take them for terms removed here (and tombstone them on every computer).
    /// </param>
    /// <param name="Joined">The modes here that became one with another computer's (<see cref="JoinModes"/>): that one's ID by their own, for their keys.</param>
    public sealed record Plan(Dictionary<string, Dictionary<string, Entry>> Entries, Dictionary<string, List<Item>> Live, Changes Changes,
                              Dictionary<string, Dictionary<string, Entry>> State, IReadOnlyDictionary<string, string> Joined);

    /// <summary>
    /// One sync: this computer's changes since <paramref name="state"/>, merged with what the folder holds
    /// (<paramref name="remotes"/>, the file and any conflicted copies). The vocabulary takes new terms only up to
    /// <paramref name="vocabularyLimit"/>, the newest first; the rest stay in the file, neither added here nor removed there
    /// (<see cref="Changes.OverLimit"/>). So do stars past <see cref="WordList.StarLimit"/>, and those of words left out here
    /// (WO-196), and modes past <paramref name="modeLimit"/> (WO-199, <see cref="Changes.ModesOverLimit"/>).
    /// <para>
    /// <paramref name="dismissals"/> are the kept versions dismissed here (WO-86, WO-92): "collection/key" with the
    /// <c>UpdatedAt</c> of the version listed. Each is stamped again as a change made here, with the same value and nothing
    /// kept beside it, only when the merged entry is still that version. When another computer has changed the entry since
    /// (its change is in the folder) or it was changed here, the dismissal is dropped: the newer change wins as it would
    /// have, and what it keeps, if anything, is listed again.
    /// </para>
    /// </summary>
    public static Plan MakePlan(IReadOnlyDictionary<string, List<Item>> snapshot, IReadOnlyDictionary<string, Dictionary<string, Entry>> state,
                                IEnumerable<IReadOnlyDictionary<string, Dictionary<string, Entry>>> remotes, string device, string platform, long now,
                                int vocabularyLimit = VocabularyTransfer.MaxTerms, IReadOnlyDictionary<string, long>? dismissals = null,
                                int modeLimit = CustomModes.Limit)
    {
        state = Refolded(state);
        var remoteList = remotes.Select(Refolded).ToList();
        var held = new HashSet<string>();
        foreach (var remote in remoteList)
            foreach (var (collection, entries) in remote)
                foreach (var (key, entry) in entries)
                    if (!entry.IsDeleted && !(state.TryGetValue(collection, out var stateKeys) && stateKeys.ContainsKey(key))) held.Add($"{collection}/{key}");
        var local = Stamp(snapshot, state, device, platform, now, held);
        var merged = Merge(new[] { (IReadOnlyDictionary<string, Dictionary<string, Entry>>)local }.Concat(remoteList), now);
        // What a joining computer had under a key the folder already holds is kept beside the folder's value.
        foreach (var name in held)
        {
            var slash = name.IndexOf('/');
            string collection = name[..slash], key = name[(slash + 1)..];
            if (collection == ModeOrder) continue;
            if (!local.TryGetValue(collection, out var mineByKey) || !mineByKey.TryGetValue(key, out var yielded)
                || (state.TryGetValue(collection, out var before) && before.ContainsKey(key))
                || yielded.UpdatedAt != 0 || yielded.Value is null || IsDefault(collection, yielded.Value)
                || !merged.TryGetValue(collection, out var mergedByKey) || !mergedByKey.TryGetValue(key, out var winner)
                || JsonNode.DeepEquals(winner.Value, yielded.Value) || winner.Replaced is not null) continue;
            mergedByKey[key] = winner with
            {
                Replaced = new JsonObject { ["device"] = yielded.Device, ["updatedAt"] = 0L, ["value"] = yielded.Value.DeepClone() },
            };
        }
        // A Dismiss re-stamps only the version it was made on (WO-92): the newest of all, so no other one is kept beside it.
        foreach (var (dismissedId, dismissedAt) in dismissals ?? new Dictionary<string, long>())
        {
            var dismissedSlash = dismissedId.IndexOf('/');
            if (dismissedSlash < 0) continue;
            string dismissedCollection = dismissedId[..dismissedSlash], dismissedKey = dismissedId[(dismissedSlash + 1)..];
            if (!merged.TryGetValue(dismissedCollection, out var dismissedEntries) || !dismissedEntries.TryGetValue(dismissedKey, out var dismissedEntry)
                || dismissedEntry.UpdatedAt != dismissedAt || dismissedEntry.Replaced is null) continue;
            dismissedEntries[dismissedKey] = new Entry((JsonObject?)dismissedEntry.Value?.DeepClone(), Math.Max(now, dismissedEntry.UpdatedAt + 1),
                                                       device, dismissedEntry.UpdatedAt, null, dismissedEntry.Extra);
        }
        DropStars(merged);
        JoinModes(merged);
        var live = new Dictionary<string, List<Item>>();
        int added = 0, updated = 0, removed = 0, overLimit = 0, modesOverLimit = 0;
        IReadOnlyDictionary<string, string> joined = new Dictionary<string, string>();
        var newState = merged.ToDictionary(c => c.Key, c => new Dictionary<string, Entry>(c.Value));
        foreach (var collection in Collections)
        {
            if (!snapshot.TryGetValue(collection, out var items)) continue;
            var known = KnownFields(collection, platform);
            var entries = merged.TryGetValue(collection, out var found) ? found : [];
            if (collection == Modes)
            {
                var modes = PlanModes(items, entries, merged.GetValueOrDefault(ModeOrder)?.GetValueOrDefault(OrderKey)?.Value, known, modeLimit);
                foreach (var id in modes.Left) newState[Modes].Remove(id);
                (added, updated, removed) = (added + modes.Added, updated + modes.Updated, removed + modes.Removed);
                modesOverLimit = modes.Left.Count;
                joined = modes.Joined;
                live[Modes] = modes.Live;
                continue;
            }
            if (collection == ModeOrder)
            {
                live[ModeOrder] = live.TryGetValue(Modes, out var ordered) ? OrderItems(ordered) : items;
                continue;
            }
            var result = new List<Item>();
            var seen = new HashSet<string>();
            foreach (var item in items)
            {
                seen.Add(item.Key);
                if (!entries.TryGetValue(item.Key, out var entry) || entry.Value is null)
                {
                    removed++;
                    continue;
                }
                var mine = LocalPart(entry.Value, known);
                if (!JsonNode.DeepEquals(mine, item.Value)) updated++;
                result.Add(new Item(item.Key, mine));
            }
            var newOnes = entries
                .Where(e => !seen.Contains(e.Key) && !e.Value.IsDeleted && AppliesHere(collection, e.Value.Value, platform))
                .OrderBy(e => e.Value.UpdatedAt)
                .ThenBy(e => e.Key, Comparer<string>.Create((x, y) => Precedes(x, y) ? -1 : Precedes(y, x) ? 1 : 0))
                .ToList();
            if (collection == "vocabulary")
            {
                // Only as many new terms as there's room for, the newest kept (they're oldest first).
                var room = Math.Max(0, vocabularyLimit - result.Count);
                if (newOnes.Count > room)
                {
                    var left = newOnes.Count - room;
                    foreach (var (leftKey, _) in newOnes.Take(left)) newState[collection].Remove(leftKey);
                    newOnes.RemoveRange(0, left);
                    overLimit += left;
                }
            }
            if (collection == "starred")
            {
                var words = live.TryGetValue("vocabulary", out var here) ? here.Select(item => item.Key).ToHashSet() : null;
                var kept = newOnes.Where(e => words is null || words.Contains(e.Key)).TakeLast(Math.Max(0, WordList.StarLimit - result.Count)).ToList();
                var keptKeys = kept.Select(e => e.Key).ToHashSet();
                foreach (var (leftKey, _) in newOnes.Where(e => !keptKeys.Contains(e.Key))) newState[collection].Remove(leftKey);
                newOnes = kept;
            }
            foreach (var (key, entry) in newOnes)
            {
                result.Add(new Item(key, LocalPart(entry.Value!, known)));
                added++;
            }
            live[collection] = result;
        }
        return new Plan(merged, live, new Changes(added, updated, removed, overLimit, modesOverLimit), newState, joined);
    }

    /// <summary>
    /// The entries the user removed here since the last sync, as "collection/key": the sync waits until their Undo has run
    /// out (<see cref="DeletionHold"/>), so a removal that's undone never reaches the other computers.
    /// </summary>
    public static List<string> LocalDeletions(IReadOnlyDictionary<string, List<Item>> snapshot,
                                              IReadOnlyDictionary<string, Dictionary<string, Entry>> state, string platform)
    {
        var deletions = new List<string>();
        state = Refolded(state);
        foreach (var collection in Collections)
        {
            if (!snapshot.TryGetValue(collection, out var items)) continue;
            var present = items.Select(i => i.Key).ToHashSet();
            if (!state.TryGetValue(collection, out var entries)) continue;
            foreach (var (key, entry) in entries)
                if (!present.Contains(key) && !entry.IsDeleted && AppliesHere(collection, entry.Value, platform))
                    deletions.Add($"{collection}/{key}");
        }
        deletions.Sort(StringComparer.Ordinal);
        return deletions;
    }

    /// <summary>
    /// Which folder a sync run read (WO-82). Choosing another folder, or none, starts a new generation, so a run still
    /// reading the old one when it ends is dropped: it saves nothing as this computer's state (its entries, tombstones
    /// included, belong to the old folder and would reach the new one), and the new folder is synced again.
    /// </summary>
    public sealed class Runs
    {
        public sealed record Ticket(string Folder, int Generation);

        public int Generation { get; private set; }

        /// <summary>The folder changed, or syncing stopped or started again.</summary>
        public void Restart() => Generation++;

        /// <summary>The tag for a run that starts now, through <paramref name="folder"/>.</summary>
        public Ticket Begin(string folder) => new(folder, Generation);

        /// <summary>Whether a run that ended may be applied: it read the folder synced now, since the last restart.</summary>
        public bool Accepts(Ticket ticket, string? folder) => ticket.Generation == Generation && ticket.Folder == folder;
    }

    // MARK: Versions kept in a conflict (WO-86)

    /// <summary>
    /// A value a conflict kept beside the one that won (an entry's <c>replaced</c>), as General › Sync folder lists it: "Snippet
    /// “addr” — this Mac: “12 Oak St”; kept from Office-PC: “12 Oak Street”", with Use this and Dismiss.
    /// </summary>
    /// <param name="Name">What the entry is called: the term, the snippet's trigger, the app's name or the setting's name.</param>
    /// <param name="Current">The value that won, as the file holds it; null when it's a removal.</param>
    /// <param name="Kept">The value kept.</param>
    /// <param name="Device">The device whose value was kept ("" when the file doesn't say).</param>
    /// <param name="KeptAt">When the kept value was made (0 for what a computer had when it joined the folder).</param>
    /// <param name="UpdatedAt">When the entry last changed: the list is newest first by this, and a choice names the version by it.</param>
    public sealed record KeptVersion(string Collection, string Key, string Name, JsonObject? Current, JsonObject Kept, string Device,
                                     long KeptAt, long UpdatedAt)
    {
        /// <summary>"collection/key".</summary>
        public string Id => $"{Collection}/{Key}";
    }

    /// <summary>At most this many kept versions are listed; the rest are counted ("and 12 more").</summary>
    public const int KeptListLimit = 50;

    /// <summary>A shown value is cut to this many characters (Unicode scalars), then "…".</summary>
    public const int KeptTextLimit = 80;

    /// <summary>The profile fields after its instructions that a kept version's text names, in this order.</summary>
    private static readonly string[] ProfileSummaryFields = ["polish", "strength", "pressEnter", "language", "layout"];

    /// <summary>
    /// The versions <paramref name="entries"/> keep that this computer can use, newest change first: each entry whose
    /// <c>replaced</c> holds a value that differs, in the fields this app holds, from the one that won (or the one that won
    /// is a removal). A profile only with an app here.
    /// </summary>
    public static List<KeptVersion> KeptVersions(IReadOnlyDictionary<string, Dictionary<string, Entry>> entries, string platform)
    {
        var result = new List<KeptVersion>();
        foreach (var collection in Collections)
        {
            if (!entries.TryGetValue(collection, out var keys)) continue;
            var known = KnownFields(collection, platform);
            foreach (var (key, entry) in keys)
            {
                if (entry.Replaced is not JsonObject replaced || replaced["value"] is not JsonObject kept) continue;
                if (!AppliesHere(collection, entry.Value ?? kept, platform)) continue;
                if (entry.Value is { } current && JsonNode.DeepEquals(LocalPart(Filled(collection, kept, current), known), LocalPart(current, known)))
                    continue;
                result.Add(new KeptVersion(collection, key, KeptName(collection, entry.Value ?? kept, key), entry.Value,
                                           (JsonObject)kept.DeepClone(), StringOf(replaced["device"]) ?? "",
                                           LongOf(replaced["updatedAt"]) ?? 0, entry.UpdatedAt));
            }
        }
        result.Sort((a, b) =>
        {
            if (a.UpdatedAt != b.UpdatedAt) return a.UpdatedAt > b.UpdatedAt ? -1 : 1;
            if (a.KeptAt != b.KeptAt) return a.KeptAt > b.KeptAt ? -1 : 1;
            var order = Array.IndexOf(Collections, a.Collection).CompareTo(Array.IndexOf(Collections, b.Collection));
            if (order != 0) return order;
            return Precedes(a.Key, b.Key) ? -1 : Precedes(b.Key, a.Key) ? 1 : 0;
        });
        return result;
    }

    /// <summary>The first <see cref="KeptListLimit"/> versions, and how many more there are.</summary>
    public static (List<KeptVersion> Listed, int More) ListedKept(IReadOnlyList<KeptVersion> versions) =>
        (versions.Take(KeptListLimit).ToList(), Math.Max(0, versions.Count - KeptListLimit));

    /// <summary>What an entry is called in the list: the term, the snippet's trigger, the app's name, the website's host, the setting's name.</summary>
    public static string KeptName(string collection, JsonObject value, string key)
    {
        if (collection == Sites) return Shortened(WebSite.Shown(key));
        var field = collection switch
        {
            "vocabulary" or "starred" => "text",
            "learned" or "forgotten" => "term",
            "snippets" => "trigger",
            _ => "name",
        };
        var name = Shortened(StringOf(value[field]) ?? "");
        if (name.Length == 0 && collection == "profiles")
            foreach (var app in AppFields)
                if (Shortened(StringOf(value[app]) ?? "") is { Length: > 0 } found) return found;
        return name.Length > 0 ? name : key;
    }

    /// <summary>
    /// A value as the list shows it, on one line and at most <see cref="KeptTextLimit"/> characters: a term, a learned term
    /// with its heard-as forms ("Ada (aida, ada)"), a snippet's expansion, a setting's text, a profile's instructions with its
    /// other settings ("Casual. · polish: true · strength: light"), a mode's instruction with what's set besides. "" for none.
    /// </summary>
    public static string KeptText(string collection, JsonObject? value)
    {
        if (value is null) return "";
        switch (collection)
        {
            case "vocabulary":
            case "starred":
                return Shortened(StringOf(value["text"]) ?? "");
            case "forgotten":
                return Shortened(StringOf(value["term"]) ?? "");
            case "learned":
            {
                var term = StringOf(value["term"]) ?? "";
                var heard = (value["heardAs"] as JsonArray ?? new JsonArray()).Select(StringOf).OfType<string>().Where(h => h.Length > 0).ToList();
                return Shortened(heard.Count == 0 ? term : $"{term} ({string.Join(", ", heard)})");
            }
            case "snippets":
                return Shortened(StringOf(value["expansion"]) ?? "");
            case "settings":
            case "aboutMe":
                return Shortened(StringOf(value["value"]) ?? "");
            case "profiles":
            case Sites:
            {
                var parts = new List<string>();
                if ((StringOf(value["instructions"]) ?? "").Trim() is { Length: > 0 } instructions) parts.Add(instructions);
                foreach (var field in ProfileSummaryFields)
                {
                    if (value[field] is not JsonValue scalar) continue;
                    var text = scalar.GetValueKind() == JsonValueKind.String ? scalar.GetValue<string>() : Canonical(scalar);
                    if (text.Length > 0) parts.Add($"{field}: {text}");
                }
                return Shortened(string.Join(" · ", parts));
            }
            case Modes:
                return Mode(value) is { } mode ? ModeText(mode) : Shortened(StringOf(value["instruction"]) ?? "");
            default:
                return Shortened(Canonical(value));
        }
    }

    /// <summary>On one line (each run of white space one space, none at the ends), cut to <see cref="KeptTextLimit"/> characters.</summary>
    internal static string Shortened(string text) => Capped(OneLine(text));

    private static List<Rune> OneLine(string text)
    {
        var runes = new List<Rune>();
        var space = false;
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune))
            {
                space = runes.Count > 0;
                continue;
            }
            if (space) runes.Add(new Rune(' '));
            space = false;
            runes.Add(rune);
        }
        return runes;
    }

    private static string Capped(List<Rune> runes)
    {
        var result = new StringBuilder();
        foreach (var rune in runes.Take(KeptTextLimit)) result.Append(rune.ToString());
        if (runes.Count > KeptTextLimit) result.Append('…');
        return result.ToString();
    }

    /// <summary>A kept profile with the apps it doesn't name taken from the one that won, so using it keeps them.</summary>
    private static JsonObject Filled(string collection, JsonObject kept, JsonObject? current)
    {
        var result = (JsonObject)kept.DeepClone();
        if (collection != "profiles" || current is null) return result;
        foreach (var field in AppFields)
            if ((StringOf(result[field]) ?? "").Trim().Length == 0 && (StringOf(current[field]) ?? "").Trim().Length > 0)
                result[field] = current[field]!.DeepClone();
        return result;
    }

    /// <summary>
    /// Use this: what the app holds with <paramref name="version"/>'s value in place of the one there (or added back, when it
    /// was removed). Saved, it's a change made here, newer than any, so it wins on every computer at the next sync; the
    /// version it replaces isn't kept (it's the one the user chose against).
    /// </summary>
    public static Dictionary<string, List<Item>> UseKept(KeptVersion version, IReadOnlyDictionary<string, List<Item>> snapshot, string platform)
    {
        var result = snapshot.ToDictionary(c => c.Key, c => c.Value.ToList());
        if (!result.TryGetValue(version.Collection, out var items)) return result;
        var value = Filled(version.Collection, version.Kept, version.Current);
        if (!AppliesHere(version.Collection, value, platform)) return result;
        // One kept from a mode that became this one has its own ID (WO-199).
        if (version.Collection == Modes) value["id"] = version.Key;
        var item = new Item(version.Key, LocalPart(value, KnownFields(version.Collection, platform)));
        var index = items.FindIndex(i => i.Key == version.Key);
        if (index >= 0) items[index] = item;
        else items.Add(item);
        return result;
    }

    // MARK: Device names (WO-86)

    /// <summary>
    /// The top-level field of the file that names each device, so a kept version can say where it came from: <c>"devices":
    /// {"&lt;id&gt;": {"name": "Office-PC"}}</c>. A version that doesn't know it keeps it as it is.
    /// </summary>
    public const string DevicesField = "devices";

    /// <summary>A device's name is cut to this many characters.</summary>
    public const int DeviceNameLimit = 64;

    /// <summary>Each device's name, by its ID, from the file's top-level fields.</summary>
    public static Dictionary<string, string> DeviceNames(JsonObject extra)
    {
        var result = new Dictionary<string, string>();
        if (extra[DevicesField] is not JsonObject devices) return result;
        foreach (var (id, node) in devices)
            if (node is JsonObject device && DeviceName(StringOf(device["name"]) ?? "") is { Length: > 0 } name) result[id] = name;
        return result;
    }

    /// <summary>The top-level fields with <paramref name="device"/> named <paramref name="name"/> (unchanged for an empty name).</summary>
    public static JsonObject NamingDevice(JsonObject extra, string device, string name)
    {
        var result = (JsonObject)extra.DeepClone();
        var cleaned = DeviceName(name);
        if (cleaned.Length == 0 || device.Length == 0) return result;
        // Copies: a node that already has a parent can't be set again.
        var devices = result[DevicesField] is JsonObject known ? (JsonObject)known.DeepClone() : new JsonObject();
        var entry = devices[device] is JsonObject named ? (JsonObject)named.DeepClone() : new JsonObject();
        entry["name"] = cleaned;
        devices[device] = entry;
        result[DevicesField] = devices;
        return result;
    }

    private static string DeviceName(string name)
    {
        var shortened = Shortened(name);
        var runes = shortened.EnumerateRunes().ToList();
        return runes.Count <= DeviceNameLimit ? shortened : string.Concat(runes.Take(DeviceNameLimit).Select(r => r.ToString()));
    }

    /// <summary>Holds a sync back while a removal can still be undone (WO-78).</summary>
    public sealed class DeletionHold
    {
        /// <summary>When each pending removal was first seen, in seconds.</summary>
        public Dictionary<string, double> FirstSeen { get; private set; } = [];

        /// <summary>
        /// Notes the removals pending at <paramref name="now"/>. Returns when the sync may run (the youngest removal's Undo
        /// running out), or null when it may run now. One undone since is forgotten; a clock set back counts from now.
        /// </summary>
        public double? Update(IEnumerable<string> deletions, double now, double lifetime)
        {
            var current = deletions.ToHashSet();
            FirstSeen = FirstSeen.Where(p => current.Contains(p.Key)).ToDictionary(p => p.Key, p => Math.Min(p.Value, now));
            foreach (var deletion in current) FirstSeen.TryAdd(deletion, now);
            if (FirstSeen.Count == 0) return null;
            var youngest = FirstSeen.Values.Max();
            return now - youngest < lifetime ? youngest + lifetime : null;
        }
    }

    // MARK: The file

    /// <param name="Extra">Top-level fields this version doesn't know (a newer version's collections).</param>
    public sealed record SyncFile(Dictionary<string, Dictionary<string, Entry>> Entries, JsonObject Extra);

    /// <summary>Why a file can't be merged.</summary>
    public enum ReadError
    {
        /// <summary>Not a sync file, half written, or damaged.</summary>
        Unreadable,
        /// <summary>Written by a newer version, in a form this one may not merge correctly: it's left alone.</summary>
        Newer,
    }

    /// <summary>How a sync found the folder's file.</summary>
    public enum FileState
    {
        Missing,
        Readable,
        /// <summary>
        /// Its name is there but what it holds is only in the cloud (OneDrive or iCloud Drive freed the space), and couldn't
        /// be fetched now.
        /// </summary>
        Away,
        /// <summary>The system wouldn't give it: in use, no permission, a network folder that went away. It may be fine.</summary>
        Unavailable,
        /// <summary>Read, and not a sync file: half downloaded, or damaged.</summary>
        Unreadable,
        Newer,
    }

    public enum Step
    {
        /// <summary>Merge what there is, and write the file.</summary>
        Merge,
        WaitForDownload,
        WaitToRead,
        /// <summary>Keep the file under another name and write it again from what this computer has.</summary>
        MoveAside,
        /// <summary>It's for a newer version of the app.</summary>
        Update,
    }

    /// <summary>
    /// What a sync does about the folder's file, <paramref name="unreadableFor"/> after it was first read and bad (null when
    /// it wasn't before). Only one that was read is ever moved aside: one that can't be got at is waited for, however long
    /// that takes, and never written over.
    /// </summary>
    public static Step StepFor(FileState state, TimeSpan? unreadableFor) => state switch
    {
        FileState.Away => Step.WaitForDownload,
        FileState.Unavailable => Step.WaitToRead,
        FileState.Unreadable => (unreadableFor ?? TimeSpan.Zero) >= UnreadableGrace ? Step.MoveAside : Step.WaitToRead,
        FileState.Newer => Step.Update,
        _ => Step.Merge,
    };

    /// <summary>
    /// The file <paramref name="text"/>, or why it can't be merged. An entry that isn't one (no time stamp, a value that
    /// isn't an object) is left out; anything else wrong makes the whole file unreadable, so it's never written over with
    /// less than it had.
    /// </summary>
    public static (SyncFile? File, ReadError? Error) Read(string text)
    {
        JsonObject top;
        try
        {
            if (JsonNode.Parse(text) is not JsonObject parsed) return (null, ReadError.Unreadable);
            top = parsed;
        }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException)
        {
            return (null, ReadError.Unreadable);
        }
        if (StringOf(top["format"]) != Format || LongOf(top["version"]) is not { } fileVersion || fileVersion < 1)
            return (null, ReadError.Unreadable);
        if (fileVersion > Version) return (null, ReadError.Newer);
        var extra = new JsonObject();
        foreach (var (field, node) in top)
            if (field is not ("format" or "version") && !Collections.Contains(field)) extra[field] = node?.DeepClone();
        var all = new Dictionary<string, Dictionary<string, Entry>>();
        foreach (var collection in Collections)
        {
            if (!top.ContainsKey(collection)) continue;
            if (top[collection] is not JsonObject obj) return (null, ReadError.Unreadable);
            var entries = new Dictionary<string, Entry>();
            foreach (var (key, raw) in obj)
                if (EntryFrom(raw) is { } entry) entries[key] = entry;
            all[collection] = entries;
        }
        return (new SyncFile(all, extra), null);
    }

    internal static Entry? EntryFrom(JsonNode? raw)
    {
        if (raw is not JsonObject obj || LongOf(obj["updatedAt"]) is not { } stamp) return null;
        var deleted = obj["deleted"] is JsonValue flag && flag.GetValueKind() == JsonValueKind.True;
        var value = obj["value"] as JsonObject;
        if (!deleted && value is null) return null;
        var extra = new JsonObject();
        foreach (var (field, node) in obj)
            if (field is not ("value" or "deleted" or "updatedAt" or "device" or "base" or "replaced")) extra[field] = node?.DeepClone();
        return new Entry(deleted ? null : (JsonObject)value!.DeepClone(), Math.Clamp(stamp, 0, MaxStamp), StringOf(obj["device"]) ?? "",
                         Math.Clamp(LongOf(obj["base"]) ?? 0, 0, MaxStamp), obj["replaced"]?.DeepClone(), extra.Count > 0 ? extra : null);
    }

    internal static JsonObject Json(Entry entry)
    {
        var obj = (JsonObject)entry.ExtraFields.DeepClone();
        obj["updatedAt"] = entry.UpdatedAt;
        obj["device"] = entry.Device;
        if (entry.Value is { } value) obj["value"] = value.DeepClone();
        else obj["deleted"] = true;
        if (entry.Base > 0) obj["base"] = entry.Base;
        if (entry.Replaced is { } replaced) obj["replaced"] = replaced.DeepClone();
        return obj;
    }

    private static readonly JsonSerializerOptions FileJson = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>The file's JSON, keys sorted.</summary>
    public static string Encode(SyncFile file)
    {
        var top = (JsonObject)file.Extra.DeepClone();
        top["format"] = Format;
        top["version"] = Version;
        foreach (var collection in Collections)
        {
            var obj = new JsonObject();
            if (file.Entries.TryGetValue(collection, out var entries))
                foreach (var (key, entry) in entries) obj[key] = Json(entry);
            top[collection] = obj;
        }
        return Sorted(top)!.ToJsonString(FileJson);
    }

    private static JsonNode? Sorted(JsonNode? node) => node switch
    {
        JsonObject obj => new JsonObject(obj.OrderBy(p => p.Key, StringComparer.Ordinal)
                                            .Select(p => KeyValuePair.Create(p.Key, Sorted(p.Value)))),
        JsonArray array => new JsonArray(array.Select(Sorted).ToArray()),
        _ => node?.DeepClone(),
    };

    /// <summary>Whether two sets of entries hold the same, so a file that already does isn't written again.</summary>
    public static bool SameEntries(IReadOnlyDictionary<string, Dictionary<string, Entry>> a, IReadOnlyDictionary<string, Dictionary<string, Entry>> b)
    {
        foreach (var collection in a.Keys.Union(b.Keys))
        {
            var left = a.TryGetValue(collection, out var l) ? l : [];
            var right = b.TryGetValue(collection, out var r) ? r : [];
            if (left.Count != right.Count) return false;
            foreach (var (key, entry) in left)
                if (!right.TryGetValue(key, out var other) || !JsonNode.DeepEquals(Json(entry), Json(other))) return false;
        }
        return true;
    }

    /// <summary>Whether two snapshots hold the same items in the same order.</summary>
    public static bool SameSnapshot(IReadOnlyDictionary<string, List<Item>> a, IReadOnlyDictionary<string, List<Item>> b) =>
        a.Count == b.Count && a.All(c => b.TryGetValue(c.Key, out var others) && SameItems(c.Value, others));

    /// <summary>Whether two lists hold the same items in the same order.</summary>
    public static bool SameItems(IReadOnlyList<Item> a, IReadOnlyList<Item> b)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
            if (a[i].Key != b[i].Key || !JsonNode.DeepEquals(a[i].Value, b[i].Value)) return false;
        return true;
    }

    // MARK: Names in the folder

    public enum NameKind
    {
        /// <summary><c>OpenTypeless-sync.json</c>.</summary>
        Main,
        /// <summary>
        /// A copy a cloud service made in a conflict: "OpenTypeless-sync-DESKTOP.json", "OpenTypeless-sync (1).json",
        /// "OpenTypeless-sync 2.json", "OpenTypeless-sync.sync-conflict-20261220-101500-ABC.json".
        /// </summary>
        Conflict,
        /// <summary>iCloud Drive's stand-in for a file it hasn't downloaded: ".OpenTypeless-sync.json.icloud".</summary>
        Placeholder,
        /// <summary>
        /// A file moved aside because it couldn't be read: "OpenTypeless-sync.json.unreadable-20261220-101500". One that was
        /// only half downloaded then reads once the rest is there, and is merged in like a copy.
        /// </summary>
        Aside,
        Other,
    }

    /// <summary>What a file moved aside is called after its own name, before the time.</summary>
    public const string AsideSuffix = ".unreadable-";

    public static NameKind KindOfFileNamed(string name)
    {
        var lower = name.ToLowerInvariant();
        var main = FileName.ToLowerInvariant();
        if (lower == main) return NameKind.Main;
        if (lower.StartsWith('.') && lower.EndsWith(".icloud", StringComparison.Ordinal))
        {
            var inner = lower[1..^".icloud".Length];
            return inner == main || IsCopy(inner) || inner.StartsWith(main + AsideSuffix, StringComparison.Ordinal) ? NameKind.Placeholder : NameKind.Other;
        }
        if (lower.StartsWith(main + AsideSuffix, StringComparison.Ordinal)) return NameKind.Aside;
        return IsCopy(lower) ? NameKind.Conflict : NameKind.Other;
    }

    private static bool IsCopy(string lower)
    {
        const string stem = "opentypeless-sync";
        if (!lower.StartsWith(stem, StringComparison.Ordinal) || !lower.EndsWith(".json", StringComparison.Ordinal)
            || lower.Length <= stem.Length + ".json".Length || lower.EndsWith(".tmp.json", StringComparison.Ordinal)) return false;
        return " (-_.".Contains(lower[stem.Length]);
    }

    // MARK: JSON helpers

    /// <summary>The text a JSON string holds; null for anything else.</summary>
    public static string? StringOf(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;

    /// <summary>A whole number, written as one (<c>1</c>) or not (<c>1.0</c>).</summary>
    public static long? LongOf(JsonNode? node)
    {
        if (node is not JsonValue value || value.GetValueKind() != JsonValueKind.Number) return null;
        if (value.TryGetValue<long>(out var whole)) return whole;
        // A value made from an int (or a decimal) says it's a number but won't be read as a long.
        var text = value.ToJsonString();
        if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out whole)) return whole;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d)
            && d == Math.Round(d) && Math.Abs(d) < 9e15) return (long)d;
        return null;
    }
}
