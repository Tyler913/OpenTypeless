using System.Text.Json;
using System.Text.Json.Nodes;

namespace TypelessCore;

/// <summary>
/// Copies of the settings, words, snippets and modes the app keeps on this computer by itself: the file Export writes
/// (<see cref="SettingsTransfer"/>: never an API key), in <c>backups</c> in the data folder, read back by Import. The sync
/// folder is no such copy: what's deleted by mistake is deleted there too. When one is made and which ones go are the
/// functions here, the same on both platforms (testdata/settings-backup-cases.json); <see cref="Copy"/> carries them out.
/// </summary>
public static class SettingsBackup
{
    /// <summary>How many copies are kept.</summary>
    public const int Limit = 7;

    /// <summary>One of the folder's copies.</summary>
    /// <param name="Name">Its file name.</param>
    /// <param name="Entries">How much of the user's own is in it (<see cref="SettingsBackup.Entries"/>); null when it can't be read just now.</param>
    public sealed record Kept(string Name, int? Entries);

    // MARK: Names

    private const string Prefix = "settings-";
    private const string Suffix = ".json";

    /// <summary>A copy's file name, by the local time it's made: "settings-2027-01-02-143005.json".</summary>
    public static string Name(string stamp) => Prefix + stamp + Suffix;

    /// <summary>The time in a copy's name, "2027-01-02-143005"; null for any other file, which is never read or deleted.</summary>
    public static string? Stamp(string name)
    {
        if (name.Length != Prefix.Length + "0000-00-00-000000".Length + Suffix.Length
            || !name.StartsWith(Prefix, StringComparison.Ordinal) || !name.EndsWith(Suffix, StringComparison.Ordinal)) return null;
        var stamp = name[Prefix.Length..^Suffix.Length];
        var shape = new string(stamp.Select(c => char.IsAsciiDigit(c) ? '0' : c).ToArray());
        return shape == "0000-00-00-000000" && Day(stamp) != null ? stamp : null;
    }

    private static DateOnly? Day(string stamp) => UsageLedger.ParseKey(stamp.Length > 10 ? stamp[..10] : stamp);

    /// <summary>
    /// The copies' names, newest first. One from later than tomorrow was made while the clock was wrong (a day ahead may be
    /// another time zone's): it counts as the oldest, or it would be the newest for years.
    /// </summary>
    private static (List<string> Real, List<string> Ahead) NewestFirst(IEnumerable<string> names, string now)
    {
        var tomorrow = Day(now)?.AddDays(1);
        var sorted = names.Where(name => Stamp(name) != null).OrderByDescending(name => name, StringComparer.Ordinal).ToList();
        bool IsAhead(string name) => tomorrow is { } limit && Stamp(name) is { } stamp && Day(stamp) is { } made && made > limit;
        return (sorted.Where(name => !IsAhead(name)).ToList(), sorted.Where(IsAhead).ToList());
    }

    // MARK: When

    /// <summary>The copy the settings are compared with: the newest.</summary>
    public static string? Last(IEnumerable<string> names, string now) => NewestFirst(names, now).Real.FirstOrDefault();

    /// <summary>Whether it's time for another: on a later day than the last one's, or before an update installs.</summary>
    public static bool IsDue(IEnumerable<string> names, string now, bool beforeUpdate)
    {
        if (beforeUpdate || Last(names, now) is not { } last || Stamp(last) is not { } stamp
            || Day(stamp) is not { } made || Day(now) is not { } today) return true;
        return made < today;
    }

    private static readonly string[] Lists = ["learnedVocabulary", "snippets", "customModes", "appProfiles"];
    private static readonly string[] Texts = ["extraInstructions", "styleNote", "styleLearnedNote", "aboutMeName", "aboutMeSignOff", "aboutMeWork"];

    /// <summary>
    /// How much of the user's own <paramref name="settings"/> (by name, as in the file) hold: words, learned ones, snippets,
    /// modes, apps with settings, and what's written on the Style page. None after a fresh start, however the switches are set.
    /// </summary>
    public static int Entries(JsonObject settings)
    {
        string Text(string name) => ApiClient.TryString(settings[name], out var text) ? text : "";
        var words = Text("vocabulary").Split(',', '，', '\n').Count(word => !string.IsNullOrWhiteSpace(word));
        var lists = Lists.Sum(name => (settings[name] as JsonArray)?.Count ?? 0);
        var texts = Texts.Count(name => !string.IsNullOrWhiteSpace(Text(name)));
        return words + lists + texts;
    }

    /// <summary>
    /// Whether settings with <paramref name="entries"/> are worth a copy beside <paramref name="others"/>: ones with nothing in
    /// them (a fresh start, or settings that were lost) aren't while there's a copy that has something, or may have.
    /// </summary>
    public static bool IsWorthIt(int entries, IEnumerable<int?> others) => entries > 0 || others.All(other => other == 0);

    // MARK: Which go

    /// <summary>
    /// The copies to delete: all but the newest <see cref="Limit"/>. When the fullest of those past it holds more than twice
    /// what the newest does, it keeps the last place: starting over from nothing, a week of small changes would otherwise push
    /// out the one copy worth having. None go while one can't be read: it may be that one.
    /// </summary>
    public static List<string> Dropped(IReadOnlyList<Kept> copies, string now)
    {
        var (real, ahead) = NewestFirst(copies.Select(copy => copy.Name), now);
        var order = real.Concat(ahead).ToList();
        if (order.Count <= Limit || copies.Any(copy => copy.Entries == null)) return [];
        int CountOf(string name) => copies.First(copy => copy.Name == name).Entries ?? 0;
        var kept = order.Take(Limit).ToList();
        var past = order.Skip(Limit).ToList();
        var most = past.Max(name => CountOf(name));
        if (most > 2 * CountOf(order[0]) && !kept.Any(name => CountOf(name) >= most))
        {
            past.RemoveAt(past.FindIndex(name => CountOf(name) == most));
            past.Insert(0, kept[^1]);
        }
        return past;
    }

    // MARK: Carrying it out

    public enum Result
    {
        /// <summary>The last one is from today.</summary>
        NotDue,
        /// <summary>Nothing changed since the last one.</summary>
        Unchanged,
        /// <summary>Nothing worth a copy, or nothing that can be trusted: see <see cref="IsWorthIt"/>, and settings that couldn't be read.</summary>
        Nothing,
        Copied,
    }

    /// <summary>
    /// Makes a copy in <paramref name="folder"/> if it's time for one, and deletes what's past <see cref="Limit"/>. Not on the
    /// UI thread. <paramref name="settings"/> gives the file as Export writes it, asked for only when it's needed; null when
    /// what runs isn't what's saved. Throws what the file system throws.
    /// </summary>
    /// <returns>What became of it, and the new copy's name when there is one.</returns>
    public static (Result Result, string? Name) Copy(string folder, string now, bool beforeUpdate, Func<string?> settings)
    {
        var names = Directory.Exists(folder)
            ? Directory.GetFiles(folder).Select(path => Path.GetFileName(path)).Where(name => Stamp(name) != null).ToList()
            : new List<string>();
        if (!IsDue(names, now, beforeUpdate)) return (Result.NotDue, null);
        if (settings() is not { } text || Contents(text) is not { } current) return (Result.Nothing, null);
        if (Last(names, now) is { } last && ReadText(Path.Combine(folder, last)) is { } saved && IsSame(Contents(saved), current))
        {
            return (Result.Unchanged, null);
        }
        var copies = names.Select(name => new Kept(name, EntriesOf(Path.Combine(folder, name)))).ToList();
        if (!IsWorthIt(Entries(current), copies.Select(copy => copy.Entries))) return (Result.Nothing, null);
        Directory.CreateDirectory(folder);
        var made = Name(now);
        SafeFile.WriteAllBytes(Path.Combine(folder, made), System.Text.Encoding.UTF8.GetBytes(text));
        copies.RemoveAll(copy => copy.Name == made);
        copies.Add(new Kept(made, Entries(current)));
        foreach (var old in Dropped(copies, now))
        {
            try { File.Delete(Path.Combine(folder, old)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return (Result.Copied, made);
    }

    private static bool IsSame(JsonObject? saved, JsonObject current)
    {
        try { return JsonNode.DeepEquals(saved, current); }
        // The same name twice, somewhere in a file changed by hand.
        catch (ArgumentException) { return false; }
    }

    private static int? EntriesOf(string path)
    {
        if (ReadText(path) is not { } text) return null;
        // One that was read and makes no sense has nothing in it.
        return Contents(text) is { } settings ? Entries(settings) : 0;
    }

    private static string? ReadText(string path)
    {
        try { return File.ReadAllText(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The settings in a file Export wrote, by name; null when it isn't one.</summary>
    private static JsonObject? Contents(string text)
    {
        try
        {
            if (JsonNode.Parse(text) is not JsonObject file || !ApiClient.TryString(file["format"], out var format)
                || format != SettingsTransfer.Format || file["settings"] is not JsonObject settings) return null;
            // Its names are only looked at once it's used: a name that's there twice throws here rather than later.
            return settings.Count >= 0 ? settings : null;
        }
        catch (Exception e) when (e is JsonException or ArgumentException)
        {
            // Not JSON, or JSON that holds the same name twice.
            return null;
        }
    }
}
