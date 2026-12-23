using System.Text;
using System.Text.Json.Nodes;

namespace TypelessCore;

/// <summary>
/// The speaker's own modes in the sync folder (WO-199). "modes" has an entry a mode, found by its ID, with all of it but its
/// key, which stays on each computer; "modeOrder" has one entry, the modes' IDs in the speaker's order. The order is apart
/// from the modes so that moving one on a computer and editing it on another aren't two versions of the same thing. A version
/// from before this keeps both as they are. The same on macOS (<c>SyncFolderModes.swift</c>), held by the shared cases.
/// </summary>
public static partial class SyncFolder
{
    private const string Modes = "modes";
    private const string ModeOrder = "modeOrder";
    /// <summary>The order's one entry.</summary>
    internal const string OrderKey = "order";
    /// <summary>On the tombstone of a mode that became one with another (<see cref="JoinModes"/>): that one's ID.</summary>
    internal const string IntoField = "into";

    // MARK: Values

    /// <summary>A mode as the file keeps it: as Settings saves it. Its key isn't part of it.</summary>
    public static JsonObject ModeValue(CustomMode mode) =>
        (JsonObject)CustomModes.Encode([CustomModes.Tidied(mode)])[0]!.DeepClone();

    /// <summary>The mode a value is; null for one that isn't a mode here (no name, an instruction past the limit), which stays in the file.</summary>
    public static CustomMode? Mode(JsonObject? value) =>
        value is null || StringOf(value["id"]) is not { } id || id.Trim().Length == 0 ? null
        : CustomModes.Decode(new JsonArray(value.DeepClone())).Modes.FirstOrDefault();

    /// <summary>The modes' order as the file keeps it.</summary>
    public static JsonObject ModeOrderValue(IEnumerable<string> ids) => new()
    {
        ["ids"] = new JsonArray(ids.Select(id => (JsonNode)JsonValue.Create(id)).ToArray()),
    };

    /// <summary>What a snapshot holds of <paramref name="modes"/>, in the speaker's order.</summary>
    public static Dictionary<string, List<Item>> ModeItems(IReadOnlyList<CustomMode> modes)
    {
        var items = Items(Modes, modes.Select(ModeValue));
        return new() { [Modes] = items, [ModeOrder] = OrderItems(items) };
    }

    private static List<Item> OrderItems(List<Item> modes) =>
        modes.Count == 0 ? [] : [new Item(OrderKey, ModeOrderValue(modes.Select(m => m.Key)))];

    /// <summary>The IDs an order holds, each once.</summary>
    private static List<string> OrderIds(JsonObject? value) =>
        (value?["ids"] as JsonArray ?? new JsonArray()).Select(StringOf).OfType<string>().Distinct().ToList();

    /// <summary>
    /// The modes of a snapshot's items, in their order: the ones that are modes here, one whose name is taken by one before
    /// it with a number ("Email reply 2"), so none is lost on its way into Settings.
    /// </summary>
    public static List<CustomMode> ModesFrom(IEnumerable<Item> items)
    {
        var modes = new List<CustomMode>();
        foreach (var item in items)
            if (Mode(item.Value) is { } mode && modes.All(m => m.Id != mode.Id))
                modes.Add(mode with { Name = ModeList.FreeName(mode.Name, modes) });
        return modes;
    }

    /// <summary>
    /// <paramref name="item"/>'s value over what the last sync held under its key: that one itself where nothing changed here.
    /// A field of a mode this version can't read (a context a later one has) isn't one taken away here.
    /// </summary>
    private static JsonObject ModeStamped(JsonObject value, JsonObject? previous, HashSet<string> known)
    {
        if (previous is null) return value;
        if (Mode(previous) is not { } before) return Overlay(value, previous, known);
        var read = ModeValue(before);
        return JsonNode.DeepEquals(read, value) ? previous : Overlay(value, previous, known.Where(read.ContainsKey).ToHashSet());
    }

    /// <summary>
    /// The order here over the one the last sync held. That one itself while the modes here stand in it as they do here: a mode
    /// deleted here, or one that's only on another computer (<paramref name="modes"/>, the entries; past the limit here), is no
    /// reason to write it again. Otherwise the modes here in their order, with the ones that are only elsewhere at their places.
    /// </summary>
    private static JsonObject OrderStamped(JsonObject value, JsonObject? previous, IReadOnlyDictionary<string, Entry>? modes)
    {
        if (previous is null) return value;
        var here = OrderIds(value);
        var held = here.ToHashSet();
        var before = OrderIds(previous);
        if (before.Where(held.Contains).SequenceEqual(here)) return previous;
        var ids = new List<string>();
        var next = 0;
        foreach (var id in before)
        {
            if (held.Contains(id)) ids.Add(here[next++]);
            else if (modes is null || !modes.TryGetValue(id, out var entry) || !entry.IsDeleted) ids.Add(id);
        }
        ids.AddRange(here.Skip(next));
        return Overlay(ModeOrderValue(ids), previous, ["ids"]);
    }

    /// <summary>The fields an entry goes on with: a mode's without <see cref="IntoField"/>, which only the tombstone it was put on has.</summary>
    private static JsonObject? ExtraAfter(string collection, JsonObject? extra)
    {
        if (collection != Modes || extra is null || !extra.ContainsKey(IntoField)) return extra;
        var result = (JsonObject)extra.DeepClone();
        result.Remove(IntoField);
        return result.Count > 0 ? result : null;
    }

    // MARK: Two computers that each made modes

    private static readonly Comparer<string> ByBytes = Comparer<string>.Create((a, b) => Precedes(a, b) ? -1 : Precedes(b, a) ? 1 : 0);

    /// <summary>
    /// Modes made apart, brought together. An ID is made up as a mode is made, so the same example added on two computers is
    /// two modes: two with the same name and instruction are one (the one whose ID sorts first, so every computer keeps the
    /// same one whatever it has seen). It takes the newer one's settings, and what only the other has (its examples, a model);
    /// where they differ, the other is kept as an older version. Two with the same name that ask for different things both
    /// stay, the one whose ID sorts later with a number ("Email reply 2"). An app's profile goes with its mode to the one it
    /// became. From the merged entries alone, so every computer comes to the same.
    /// </summary>
    private static void JoinModes(Dictionary<string, Dictionary<string, Entry>> entries)
    {
        if (!entries.TryGetValue(Modes, out var modes)) return;
        List<(string Key, CustomMode Mode)> Live() =>
            modes.OrderBy(e => e.Key, ByBytes).Select(e => (e.Key, Mode: Mode(e.Value.Value))).Where(e => e.Mode is not null)
                 .Select(e => (e.Key, e.Mode!)).ToList();

        foreach (var twins in Live().GroupBy(e => (Name: e.Mode.Name.ToLowerInvariant(), e.Mode.Instruction)).Where(g => g.Count() > 1).ToList())
        {
            var keeps = twins.First().Key;
            foreach (var (goes, _) in twins.Skip(1)) JoinMode(modes, keeps, goes);
        }

        var named = Live();
        var taken = new HashSet<string>();
        foreach (var (key, mode) in named.ToList())
        {
            if (taken.Add(mode.Name.ToLowerInvariant())) continue;
            // Beside all of them, itself too: so it's a name none has, and never its own again.
            var name = ModeList.FreeName(mode.Name, named.Select(e => e.Mode));
            named.Add((key, mode with { Name = name }));
            taken.Add(name.ToLowerInvariant());
            var entry = modes[key];
            var value = (JsonObject)entry.Value!.DeepClone();
            value["name"] = name;
            modes[key] = entry with { Value = value, UpdatedAt = entry.UpdatedAt + 1, Base = entry.UpdatedAt };
        }

        foreach (var collection in new[] { "profiles", Sites })
        {
            if (!entries.TryGetValue(collection, out var profiles)) continue;
            foreach (var (key, entry) in profiles.ToList())
            {
                if (entry.Value is null || StringOf(entry.Value["modeID"]) is not { } id || Successor(id, modes) is not { } became) continue;
                var gone = modes[id];
                var value = (JsonObject)entry.Value.DeepClone();
                value["modeID"] = became;
                profiles[key] = entry with
                {
                    Value = value, UpdatedAt = Math.Max(entry.UpdatedAt, gone.UpdatedAt) + 1, Device = gone.Device, Base = entry.UpdatedAt,
                };
            }
        }
    }

    /// <summary>The mode under <paramref name="goes"/> becomes one with the one under <paramref name="keeps"/>.</summary>
    private static void JoinMode(Dictionary<string, Entry> modes, string keeps, string goes)
    {
        Entry kept = modes[keeps], gone = modes[goes];
        var (newer, older) = IsNewer(gone, kept) ? (gone, kept) : (kept, gone);
        var value = (JsonObject)newer.Value!.DeepClone();
        foreach (var (field, node) in older.Value!)
            if (!value.ContainsKey(field) && !(field == "modelProvider" && newer.Value!.ContainsKey("model"))) value[field] = node?.DeepClone();
        value["id"] = keeps;
        var replaced = kept.Replaced ?? gone.Replaced;
        if (older.Value!.Any(p => p.Key is not ("id" or "isOn" or "name") && !JsonNode.DeepEquals(p.Value, value[p.Key])))
        {
            var other = (JsonObject)older.Value!.DeepClone();
            other["id"] = keeps;
            replaced = new JsonObject { ["device"] = older.Device, ["updatedAt"] = older.UpdatedAt, ["value"] = other };
        }
        var at = Math.Max(kept.UpdatedAt, gone.UpdatedAt) + 1;
        if (!JsonNode.DeepEquals(value, kept.Value) || !JsonNode.DeepEquals(replaced, kept.Replaced))
            modes[keeps] = new Entry(value, at, newer.Device, kept.UpdatedAt, replaced?.DeepClone(), kept.Extra);
        var extra = (JsonObject)gone.ExtraFields.DeepClone();
        extra[IntoField] = keeps;
        modes[goes] = new Entry(null, at, newer.Device, gone.UpdatedAt, null, extra);
    }

    /// <summary>The mode that the deleted one <paramref name="id"/> became, while it's there; null when it's a mode itself, or simply gone.</summary>
    private static string? Successor(string id, IReadOnlyDictionary<string, Entry>? modes)
    {
        if (modes is null) return null;
        var seen = new HashSet<string>();
        for (var at = id; seen.Add(at) && modes.TryGetValue(at, out var entry);)
        {
            if (!entry.IsDeleted) return at == id ? null : at;
            if (StringOf(entry.ExtraFields[IntoField]) is not { } into) return null;
            at = into;
        }
        return null;
    }

    // MARK: What the app holds afterwards

    /// <summary>
    /// The modes this computer holds after a sync, in the order all of them share, one that isn't in it yet after the rest:
    /// its own, updated, without the deleted ones, then the new ones while there's room (<paramref name="limit"/>), the newest
    /// first, as the vocabulary's.
    /// </summary>
    /// <param name="Joined">The modes from here that became one with another, by ID, with that one's.</param>
    /// <param name="Left">The ones there was no room for: they stay in the file, and out of this computer's state.</param>
    private sealed record ModesPlan(List<Item> Live, Dictionary<string, string> Joined, List<string> Left, int Added, int Updated, int Removed);

    private static ModesPlan PlanModes(List<Item> items, Dictionary<string, Entry> modes, JsonObject? order, HashSet<string> known, int limit)
    {
        var live = new List<Item>();
        var joined = new Dictionary<string, string>();
        var seen = new HashSet<string>();
        int added = 0, updated = 0, removed = 0;
        JsonObject Here(JsonObject value) => Mode(value) is { } mode ? ModeValue(mode) : LocalPart(value, known);
        var own = items.Select(item => item.Key).ToHashSet();
        foreach (var item in items)
        {
            var key = item.Key;
            if (modes.TryGetValue(key, out var entry) && entry.IsDeleted && Successor(key, modes) is { } became)
            {
                joined[key] = key = became;
                if (own.Contains(key) || seen.Contains(key))
                {
                    removed++;
                    continue;
                }
            }
            seen.Add(key);
            if (!modes.TryGetValue(key, out var now) || now.Value is null)
            {
                removed++;
                continue;
            }
            var mine = Here(now.Value);
            // Under the other ID and nothing else changed: nothing to tell.
            var before = (JsonObject)item.Value.DeepClone();
            before["id"] = key;
            if (!JsonNode.DeepEquals(mine, before)) updated++;
            live.Add(new Item(key, mine));
        }
        var newOnes = modes.Where(e => !seen.Contains(e.Key) && AppliesHere(Modes, e.Value.Value, ""))
            .OrderBy(e => e.Value.UpdatedAt).ThenBy(e => e.Key, ByBytes).ToList();
        var left = newOnes.Take(Math.Max(0, newOnes.Count - Math.Max(0, limit - live.Count))).Select(e => e.Key).ToList();
        foreach (var (key, entry) in newOnes.Skip(left.Count))
        {
            live.Add(new Item(key, Here(entry.Value!)));
            added++;
        }
        // One that became another gives it its place.
        var places = new Dictionary<string, int>();
        foreach (var id in OrderIds(order)) places.TryAdd(Successor(id, modes) ?? id, places.Count);
        var sorted = live.OrderBy(item => places.GetValueOrDefault(item.Key, int.MaxValue)).ToList();
        // Moved on another computer: one change, whatever came or went besides.
        var stayed = live.Take(live.Count - added).Select(item => item.Key).ToList();
        var staying = stayed.ToHashSet();
        if (!sorted.Select(item => item.Key).Where(staying.Contains).SequenceEqual(stayed)) updated++;
        return new ModesPlan(sorted, joined, left, added, updated, removed);
    }

    /// <summary>
    /// The key slots (1 to <see cref="CustomModes.Limit"/>) of the modes <paramref name="ids"/> after a sync: each keeps its
    /// own, one that became another (<paramref name="joined"/>) gives its slot, key and all, to that one unless that one has
    /// its own, and one that came gets the first free one. <c>Cleared</c>: the slots whose key isn't their mode's, since the
    /// mode is gone or new: an arriving mode has no key.
    /// </summary>
    public static (Dictionary<int, string> Slots, List<int> Cleared) ModeSlots(IReadOnlyDictionary<int, string> slots, IReadOnlyList<string> ids,
                                                                              IReadOnlyDictionary<string, string>? joined = null)
    {
        var result = new Dictionary<int, string>();
        foreach (var (slot, id) in slots.OrderBy(s => s.Key))
            if (slot >= 1 && slot <= CustomModes.Limit && ids.Contains(id) && !result.ContainsValue(id)) result[slot] = id;
        foreach (var (slot, id) in slots.OrderBy(s => s.Key))
            if (slot >= 1 && slot <= CustomModes.Limit && joined?.GetValueOrDefault(id) is { } became && ids.Contains(became)
                && !result.ContainsKey(slot) && !result.ContainsValue(became)) result[slot] = became;
        var cleared = slots.Keys.Where(slot => slot >= 1 && slot <= CustomModes.Limit && !result.ContainsKey(slot)).ToHashSet();
        foreach (var id in ids)
        {
            if (result.ContainsValue(id) || CustomModes.FreeSlot(result) is not { } free) continue;
            result[free] = id;
            cleared.Add(free);
        }
        return (result, cleared.Order().ToList());
    }

    // MARK: Older versions

    /// <summary>
    /// Whether Use this has room for <paramref name="version"/>: a mode that was deleted comes back only while there are fewer
    /// than <paramref name="limit"/>.
    /// </summary>
    public static bool HasRoom(KeptVersion version, IReadOnlyDictionary<string, List<Item>> snapshot, int limit = CustomModes.Limit) =>
        version.Collection != Modes || !snapshot.TryGetValue(Modes, out var modes)
        || modes.Count < limit || modes.Any(item => item.Key == version.Key);

    /// <summary>
    /// The two texts of a kept version (WO-86): the value here (null when it's a removal) and the one kept. A mode's two are
    /// often alike for longer than a line shows, so each says what differs, an instruction from shortly before that
    /// ("…a sign-off. Keep it short."); anything else is <see cref="KeptText"/>.
    /// </summary>
    public static (string? Here, string Kept) KeptTexts(KeptVersion version)
    {
        if (version.Current is null) return (null, KeptText(version.Collection, version.Kept));
        if (version.Collection != Modes || Mode(version.Current) is not { } here || Mode(version.Kept) is not { } kept)
            return (KeptText(version.Collection, version.Current), KeptText(version.Collection, version.Kept));
        List<string> mine = [], theirs = [];
        void Differ(string a, string b)
        {
            if (a == b) return;
            mine.Add(a);
            theirs.Add(b);
        }
        Differ(here.Name, kept.Name);
        var (hereText, keptText) = Excerpts(here.Instruction, kept.Instruction);
        Differ(hereText, keptText);
        Differ(OnText(here), OnText(kept));
        Differ(ContextText(here), ContextText(kept));
        Differ(ModelText(here), ModelText(kept));
        var (hereExamples, keptExamples) = Excerpts(ExamplesText(here), ExamplesText(kept));
        Differ(hereExamples, keptExamples);
        // All that differs is something this version can't read.
        if (mine.Count == 0) return (ModeText(here), ModeText(kept));
        return (string.Join(" · ", mine), string.Join(" · ", theirs));
    }

    /// <summary>A mode as the list shows it: its instruction, and what's set besides.</summary>
    private static string ModeText(CustomMode mode)
    {
        var parts = new List<string> { Shortened(mode.Instruction) };
        if (!mode.IsOn) parts.Add(OnText(mode));
        if (mode.Context is not null) parts.Add(ContextText(mode));
        if (mode.Model is not null) parts.Add(ModelText(mode));
        if (mode.Examples is { } examples) parts.Add(L("示例", "Examples") + $": {examples.Count}");
        return string.Join(" · ", parts);
    }

    private static string OnText(CustomMode mode) => mode.IsOn ? L("开", "On") : L("关", "Off");

    private static string ContextText(CustomMode mode) => L("上下文", "Context") + ": " + (mode.Context switch
    {
        ModeContext.Selection => L("选中的文字", "Selected text"),
        ModeContext.Clipboard => L("剪贴板", "Clipboard"),
        _ => L("无", "Nothing"),
    });

    private static string ModelText(CustomMode mode) => L("模型", "Model") + ": " + (mode.Model ?? L("与整理相同", "Same as clean-up"));

    private static string ExamplesText(CustomMode mode) =>
        L("示例", "Examples") + ": " + (mode.Examples is { } examples
            ? string.Join(" · ", examples.Select(pair => pair.Said + " → " + pair.Wanted))
            : L("无", "Nothing"));

    /// <summary>
    /// Two texts on one line each, cut to <see cref="KeptTextLimit"/> characters from where they differ: from the start while
    /// that's near it, otherwise from a word shortly before, after "…".
    /// </summary>
    internal static (string A, string B) Excerpts(string a, string b)
    {
        List<Rune> left = OneLine(a), right = OneLine(b);
        var same = 0;
        while (same < left.Count && same < right.Count && left[same] == right[same]) same++;
        var from = 0;
        if (same > KeptTextLimit / 2)
        {
            from = same - KeptTextLimit / 4;
            for (var i = from; i < same; i++)
            {
                if (left[i] != new Rune(' ')) continue;
                from = i + 1;
                break;
            }
        }
        string Cut(List<Rune> runes) => (from > 0 ? "…" : "") + Capped(runes.Skip(from).ToList());
        return (Cut(left), Cut(right));
    }
}
