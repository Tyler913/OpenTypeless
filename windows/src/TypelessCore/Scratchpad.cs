using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TypelessCore;

/// <summary>A note in the Scratchpad: plain text, when it was made and when it was last changed.</summary>
public sealed record ScratchpadNote
{
    public required string Id { get; init; }
    public string Text { get; init; } = "";
    public DateTimeOffset Created { get; init; }
    public DateTimeOffset Modified { get; init; }
    /// <summary>
    /// The local day ("2026-11-07") whose dictations that had nowhere to go are added to this note (see
    /// <see cref="Scratchpad.Capture"/>); null for a note the user started.
    /// </summary>
    public string? CaptureDay { get; init; }
    /// <summary>
    /// When it was deleted. A deleted note is never listed; it's kept a while (see <see cref="Scratchpad.KeepDeleted"/>)
    /// so Undo can bring it back.
    /// </summary>
    public DateTimeOffset? Deleted { get; init; }

    /// <summary>Its first line with text (see <see cref="Scratchpad.Title"/>); "" for an empty note.</summary>
    public string Title => Scratchpad.Title(Text);
    /// <summary>Nothing but spaces and line breaks in it.</summary>
    public bool IsBlank => Scratchpad.Title(Text).Length == 0;
    /// <summary>"128 words", counted as Home counts words; null when there are none.</summary>
    public string? Length
    {
        get
        {
            var words = WordCount.Count(Text);
            if (words == 0) return null;
            var count = UsageFormat.Count(words);
            return words == 1 ? L("1 字", "1 word") : L($"{count} 字", $"{count} words");
        }
    }
}

/// <summary>
/// The Scratchpad's notes, as <c>scratchpad.json</c> in the data folder keeps them: plain text, listed by when they were
/// last edited. Times are whole seconds (as the file stores them), so a note is listed in the same place after a
/// relaunch. Ported line by line from the macOS app; <c>testdata/scratchpad-cases.json</c> holds cases both test suites read.
/// </summary>
public sealed class Scratchpad
{
    private readonly List<ScratchpadNote> _entries;

    /// <summary>How long a deleted note is kept for Undo.</summary>
    public static readonly TimeSpan KeepDeleted = TimeSpan.FromDays(30);
    /// <summary>The most characters a title shows; the list cuts it shorter to fit.</summary>
    public const int TitleLength = 80;

    public Scratchpad(IEnumerable<ScratchpadNote>? entries = null)
    {
        _entries = entries?.ToList() ?? [];
    }

    /// <summary>Every note, deleted ones included, in the order the file keeps them (a new note last).</summary>
    public IReadOnlyList<ScratchpadNote> Entries => _entries;

    /// <summary>
    /// The file is there but couldn't be read (or a damaged one couldn't be moved aside): the notes standing in for it
    /// are never saved over it (see <see cref="JoinSaved"/>).
    /// </summary>
    public bool IsUnreadable { get; set; }

    /// <summary>The notes to list: not deleted, the last edited first (then the last made, then the one further down the file).</summary>
    public List<ScratchpadNote> Notes =>
        _entries.Select((note, index) => (Note: note, Index: index))
            .Where(item => item.Note.Deleted == null)
            .OrderByDescending(item => item.Note.Modified)
            .ThenByDescending(item => item.Note.Created)
            .ThenByDescending(item => item.Index)
            .Select(item => item.Note)
            .ToList();

    public ScratchpadNote? Note(string id) => _entries.FirstOrDefault(note => note.Id == id);

    /// <summary>A new, empty note, made <paramref name="now"/>.</summary>
    public ScratchpadNote Add(DateTimeOffset? now = null, string? id = null)
    {
        var stamp = Stamp(now ?? DateTimeOffset.UtcNow);
        var note = new ScratchpadNote { Id = id ?? NewId(), Text = "", Created = stamp, Modified = stamp };
        _entries.Add(note);
        return note;
    }

    /// <summary>The note's text as the user edited it; it counts as edited <paramref name="now"/> only when the text changed.</summary>
    public void SetText(string text, string id, DateTimeOffset? now = null)
    {
        var index = _entries.FindIndex(note => note.Id == id);
        if (index < 0 || _entries[index].Text == text) return;
        _entries[index] = _entries[index] with { Text = text, Modified = Stamp(now ?? DateTimeOffset.UtcNow) };
    }

    /// <summary>Takes the note off the list; <see cref="Restore"/> brings it back.</summary>
    public void Delete(string id, DateTimeOffset? now = null)
    {
        var index = _entries.FindIndex(note => note.Id == id);
        if (index < 0) return;
        _entries[index] = _entries[index] with { Deleted = Stamp(now ?? DateTimeOffset.UtcNow) };
    }

    public void Restore(string id)
    {
        var index = _entries.FindIndex(note => note.Id == id);
        if (index < 0) return;
        _entries[index] = _entries[index] with { Deleted = null };
    }

    /// <summary>Drops the notes left empty (a new note never typed in), but <paramref name="id"/>'s, the one being edited.</summary>
    public void RemoveBlank(string? id = null) => _entries.RemoveAll(note => note.IsBlank && note.Id != id);

    /// <summary>
    /// A dictation that had nowhere to go: added to the end of the note for <paramref name="day"/> (the local date,
    /// "2026-11-07"), or a new note for that day when there's none (or it was deleted). Returns the note's ID.
    /// </summary>
    public string Capture(string text, string day, DateTimeOffset? now = null, string? newId = null)
    {
        var stamp = Stamp(now ?? DateTimeOffset.UtcNow);
        var index = _entries.FindLastIndex(note => note.CaptureDay == day && note.Deleted == null);
        if (index >= 0)
        {
            _entries[index] = _entries[index] with { Text = Appending(text, _entries[index].Text), Modified = stamp };
            return _entries[index].Id;
        }
        var id = newId ?? NewId();
        _entries.Add(new ScratchpadNote { Id = id, Text = text, Created = stamp, Modified = stamp, CaptureDay = day });
        return id;
    }

    /// <summary>Forgets the notes deleted longer ago than <see cref="KeepDeleted"/>.</summary>
    public void Purge(DateTimeOffset? now = null)
    {
        var current = now ?? DateTimeOffset.UtcNow;
        _entries.RemoveAll(note => note.Deleted is { } deleted && current - deleted > KeepDeleted);
    }

    /// <summary>The line breaks a title is cut at: those Swift's <c>Character.isNewline</c> knows.</summary>
    internal static readonly char[] NewLines = ['\n', '\v', '\f', '\r', '\u0085', '\u2028', '\u2029'];

    /// <summary>
    /// The first line that has text, without the spaces around it, cut to <see cref="TitleLength"/> characters (whole
    /// ones, as a reader counts them); "" when there's none.
    /// </summary>
    public static string Title(string text)
    {
        foreach (var line in text.Split(NewLines))
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0) continue;
            var info = new StringInfo(trimmed);
            return info.LengthInTextElements <= TitleLength ? trimmed : info.SubstringByTextElements(0, TitleLength);
        }
        return "";
    }

    /// <summary>
    /// <paramref name="addition"/> after <paramref name="existing"/>, a blank line between them; the spaces and line
    /// breaks <paramref name="existing"/> ends with give way to it. An empty note just gets <paramref name="addition"/>.
    /// </summary>
    public static string Appending(string addition, string existing)
    {
        var head = existing.TrimEnd(' ', '\t', '\n', '\r');
        return head.Length == 0 ? addition : head + "\n\n" + addition;
    }

    /// <summary><paramref name="date"/> cut to whole seconds, in UTC, as the file keeps it.</summary>
    internal static DateTimeOffset Stamp(DateTimeOffset date) => DateTimeOffset.FromUnixTimeSeconds(date.ToUnixTimeSeconds());

    private static string NewId() => Guid.NewGuid().ToString().ToUpperInvariant();

    // MARK: - Storage

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// The notes in a saved file. Each one is read on its own: an entry without text is skipped, one without an ID (or
    /// with one already taken) gets a new one, a time that can't be read falls back to the note's other time or
    /// <paramref name="now"/>, and fields this version doesn't know are ignored. Null when the text isn't a notes file at all.
    /// </summary>
    public static Scratchpad? Decode(string json, DateTimeOffset? now = null)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
        if (root is not JsonObject obj || obj["notes"] is not JsonArray items) return null;
        var fallback = Stamp(now ?? DateTimeOffset.UtcNow);
        var notes = new List<ScratchpadNote>();
        var ids = new HashSet<string>();
        foreach (var node in items)
        {
            if (node is not JsonObject item || Text(item["text"]) is not { } text) continue;
            var id = Text(item["id"]) ?? "";
            if (id.Length == 0 || ids.Contains(id)) id = NewId();
            ids.Add(id);
            var created = ParseDate(Text(item["created"]));
            var modified = ParseDate(Text(item["modified"]));
            var captureDay = Text(item["captureDay"]);
            notes.Add(new ScratchpadNote
            {
                Id = id,
                Text = text,
                Created = created ?? modified ?? fallback,
                Modified = modified ?? created ?? fallback,
                CaptureDay = string.IsNullOrEmpty(captureDay) ? null : captureDay,
                Deleted = ParseDate(Text(item["deleted"])),
            });
        }
        return new Scratchpad(notes);

        static string? Text(JsonNode? value) =>
            value is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;
    }

    /// <summary>The file's contents. Empty notes aren't kept.</summary>
    public string ToJson()
    {
        var notes = new JsonArray();
        foreach (var note in _entries.Where(note => !note.IsBlank))
        {
            var item = new JsonObject
            {
                ["id"] = note.Id,
                ["text"] = note.Text,
                ["created"] = FormatDate(note.Created),
                ["modified"] = FormatDate(note.Modified),
            };
            if (note.CaptureDay is { } day) item["captureDay"] = day;
            if (note.Deleted is { } deleted) item["deleted"] = FormatDate(deleted);
            notes.Add(item);
        }
        return new JsonObject { ["version"] = 1, ["notes"] = notes }.ToJsonString(Json);
    }

    /// <summary>
    /// The saved notes, without those deleted too long ago; none when there's no file yet. A file that isn't a notes file
    /// is moved aside (see <see cref="SafeFile"/>) before an empty Scratchpad takes its place, so the next save doesn't
    /// overwrite it. One that still can't be read after a few tries is held by another program, not damaged: it stays,
    /// and the notes standing in for it are never saved over it (see <see cref="JoinSaved"/>).
    /// </summary>
    public static Scratchpad Load(string path, DateTimeOffset? now = null, int attempts = 3)
    {
        if (!File.Exists(path)) return new Scratchpad();
        string text;
        try
        {
            text = SafeFile.ReadAllText(path, attempts);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new Scratchpad { IsUnreadable = true };
        }
        if (Decode(text, now) is { } notes)
        {
            notes.Purge(now);
            return notes;
        }
        // Not moved aside (the folder is read-only, say): then it's the only copy, and isn't saved over either.
        return new Scratchpad { IsUnreadable = SafeFile.MoveAside(path) == null };
    }

    /// <summary>
    /// Reads the saved notes again when they couldn't be read: they go before the ones made meanwhile, which can then be
    /// saved with them. False while they still can't be read.
    /// </summary>
    public bool JoinSaved(string path, DateTimeOffset? now = null)
    {
        if (!IsUnreadable) return true;
        var saved = Load(path, now, attempts: 1);
        if (saved.IsUnreadable) return false;
        _entries.InsertRange(0, saved._entries);
        IsUnreadable = false;
        return true;
    }

    /// <summary>Writes the file whole (see <see cref="SafeFile.WriteAllText"/>). False when it wasn't written.</summary>
    public bool Save(string path)
    {
        if (IsUnreadable) return false;
        try
        {
            SafeFile.WriteAllText(path, ToJson());
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>"2026-11-07T09:30:00Z", as History's files write their dates.</summary>
    internal static string FormatDate(DateTimeOffset date) =>
        date.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static readonly string[] DateFormats = ["yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"];

    /// <summary>ISO 8601, with or without fractions of a second (kept to whole seconds).</summary>
    internal static DateTimeOffset? ParseDate(string? text) =>
        text != null && DateTimeOffset.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)
            ? Stamp(date)
            : null;
}

/// <summary>
/// "Save to Scratchpad when there's nowhere to type": whether a dictation's text, once delivered, is also added to the
/// Scratchpad (see <see cref="Scratchpad.Capture"/>).
/// </summary>
public static class ScratchpadCapture
{
    /// <summary>Where a dictation's text ended up.</summary>
    public enum Outcome
    {
        /// <summary>Pasted at the cursor.</summary>
        Pasted,
        /// <summary>Typed into the Scratchpad's own editor.</summary>
        Scratchpad,
        /// <summary>Focus was on something that takes no text: the clipboard.</summary>
        NotEditable,
        /// <summary>Another window came to the front, or an app with other settings: the clipboard.</summary>
        MovedAway,
        /// <summary>The paste was sent but nothing took it: the clipboard.</summary>
        NotPasted,
        /// <summary>No permission to paste: the clipboard.</summary>
        NoPermission,
        /// <summary>The screen locked while it was processed: the clipboard.</summary>
        Locked,
        /// <summary>Re-transcribed from History, which copies it and keeps it: the clipboard.</summary>
        FromHistory,
        /// <summary>Esc, or another dictation took over: nowhere.</summary>
        Cancelled,
    }

    public static readonly Outcome[] AllOutcomes = Enum.GetValues<Outcome>();

    /// <summary>Its name, the same as on macOS.</summary>
    public static string RawValue(this Outcome outcome) => outcome switch
    {
        Outcome.Pasted => "pasted",
        Outcome.Scratchpad => "scratchpad",
        Outcome.NotEditable => "notEditable",
        Outcome.MovedAway => "movedAway",
        Outcome.NotPasted => "notPasted",
        Outcome.NoPermission => "noPermission",
        Outcome.Locked => "locked",
        Outcome.FromHistory => "fromHistory",
        _ => "cancelled",
    };

    /// <summary>Only text that went to the clipboard because there was nowhere to put it, while the setting is on.</summary>
    public static bool Saves(string text, Outcome outcome, bool enabled) =>
        enabled && TypelessCore.Scratchpad.Title(text).Length > 0
        && outcome is Outcome.NotEditable or Outcome.MovedAway or Outcome.NotPasted or Outcome.NoPermission or Outcome.Locked;
}

/// <summary>
/// The day group a note is listed under, by its last edit: Today, Yesterday, Previous 7 days, Earlier. The same on
/// macOS; <c>testdata/scratchpad-cases.json</c> holds the cases.
/// </summary>
public enum ScratchpadDay { Today, Yesterday, Week, Earlier }

public static class ScratchpadDays
{
    /// <summary>The notes of one day group, in their order.</summary>
    public sealed record Group(ScratchpadDay Day, IReadOnlyList<ScratchpadNote> Notes);

    /// <summary>Its name, the same as on macOS.</summary>
    public static string RawValue(this ScratchpadDay day) => day.ToString().ToLowerInvariant();

    public static string Title(this ScratchpadDay day) => day switch
    {
        ScratchpadDay.Today => L("今天", "Today"),
        ScratchpadDay.Yesterday => L("昨天", "Yesterday"),
        ScratchpadDay.Week => L("前 7 天", "Previous 7 days"),
        _ => L("更早", "Earlier"),
    };

    /// <summary>
    /// By calendar days in <paramref name="zone"/>, not by hours: a note edited at 23:59 is Yesterday's a minute later.
    /// One a clock set ahead put in the future is Today's.
    /// </summary>
    public static ScratchpadDay Of(DateTimeOffset modified, DateTimeOffset now, TimeZoneInfo zone)
    {
        var days = (TimeZoneInfo.ConvertTime(now, zone).Date - TimeZoneInfo.ConvertTime(modified, zone).Date).Days;
        return days switch
        {
            <= 0 => ScratchpadDay.Today,
            1 => ScratchpadDay.Yesterday,
            <= 7 => ScratchpadDay.Week,
            _ => ScratchpadDay.Earlier,
        };
    }

    /// <summary><paramref name="notes"/> in their day groups, the newest group first; one with no notes isn't there.</summary>
    public static List<Group> Groups(IEnumerable<ScratchpadNote> notes, DateTimeOffset? now = null, TimeZoneInfo? zone = null)
    {
        var current = now ?? DateTimeOffset.UtcNow;
        var local = zone ?? TimeZoneInfo.Local;
        return notes.GroupBy(note => Of(note.Modified, current, local))
            .OrderBy(group => group.Key)
            .Select(group => new Group(group.Key, group.ToList()))
            .ToList();
    }
}

/// <summary>
/// The Scratchpad's search: the notes whose text holds what's typed, compared as History's search compares (no case, no
/// accents, full width as half width), each with the line it's in. A note is folded once, and again only when its text
/// changes, so a keystroke is one scan. The same on macOS; <c>testdata/scratchpad-cases.json</c> holds the cases.
/// </summary>
public sealed class ScratchpadSearch
{
    /// <summary>
    /// A note the search found. <paramref name="Line"/> is the line to show under its title: the first one that holds
    /// what's typed; null when the title itself shows it (or when it runs over a line break).
    /// </summary>
    public sealed record Hit(ScratchpadNote Note, string? Line);

    /// <summary>The list has a search field from this many notes on; with fewer, Ctrl+F (⌘F) brings it up.</summary>
    public const int FieldFrom = 8;
    /// <summary>The most characters of a line shown under a title; the list cuts it shorter to fit.</summary>
    internal const int LineLength = 80;
    /// <summary>A match that starts further into its line than this is shown from <see cref="Lead"/> characters before it.</summary>
    internal const int FarIn = 24;
    internal const int Lead = 12;
    /// <summary>How much of the title is sure to be on screen: a match that ends within it needs no line of its own.</summary>
    internal const int TitleShown = 30;
    private const int BlockLength = 32;

    private HistorySearchIndex _index = HistorySearchIndex.Empty;
    /// <summary>
    /// Each note's lines as <see cref="Line(string, string)"/> reads them, by ID, while its text stays the same: a keystroke
    /// then searches folded text and places the match in the one line that holds it, instead of splitting, trimming and
    /// folding every hit's text again (most of a keystroke's time, WO-185). Only the notes of the last search are kept,
    /// and a note's only once it was a hit.
    /// </summary>
    private Dictionary<string, NoteLines> _noteLines = [];

    /// <summary>A note's non-empty lines, trimmed, with their folded text.</summary>
    private sealed class NoteLines
    {
        public string Text { get; }
        public (string Text, string Folded)[] Lines { get; }

        public NoteLines(string text)
        {
            Text = text;
            Lines = WellFormed(text).Split(Scratchpad.NewLines).Select(part => part.Trim()).Where(line => line.Length > 0)
                .Select(line => (line, HistorySearchIndex.Fold(line))).ToArray();
        }
    }

    /// <summary>The notes of <paramref name="notes"/> that hold <paramref name="query"/>, in their order; null when it's blank (everything is listed).</summary>
    public List<Hit>? Hits(string query, IReadOnlyList<ScratchpadNote> notes)
    {
        _index = _index.Updated(notes.Select(note => new HistorySearchIndex.Document(note.Id, [WellFormed(note.Text)])).ToList());
        if (_index.Matches(WellFormed(query)) is not { } found) return null;
        var ids = found.ToHashSet();
        var needle = Needle(query);
        var kept = new Dictionary<string, NoteLines>();
        var hits = new List<Hit>();
        foreach (var note in notes)
        {
            var lines = _noteLines.GetValueOrDefault(note.Id);
            if (lines != null && lines.Text != note.Text) lines = null;
            if (ids.Contains(note.Id))
            {
                lines ??= new NoteLines(note.Text);
                kept[note.Id] = lines;
                hits.Add(new Hit(note, Line(needle, lines.Lines)));
            }
            else if (lines != null)
            {
                kept[note.Id] = lines;
            }
        }
        _noteLines = kept;
        return hits;
    }

    /// <summary>See <see cref="Hit"/>.</summary>
    internal static string? Line(string query, string text) => Line(Needle(query), new NoteLines(text).Lines);

    /// <summary>What's typed, as it's searched for in the folded lines.</summary>
    private static string Needle(string query) => HistorySearchIndex.Fold(WellFormed(query).Trim());

    /// <summary>See <see cref="Hit"/>: <paramref name="needle"/> in a note's <paramref name="lines"/>, the first of them its title.</summary>
    private static string? Line(string needle, (string Text, string Folded)[] lines)
    {
        if (needle.Length == 0) return null;
        for (var number = 0; number < lines.Length; number++)
        {
            var (line, folded) = lines[number];
            var offset = folded.IndexOf(needle, StringComparison.Ordinal);
            if (offset < 0) continue;
            var characters = new Characters(line);
            var (first, end) = FoldsOneToOne(line, offset + needle.Length)
                ? (offset, offset + needle.Length)
                : Place(needle, offset, characters);
            if (number == 0 && end <= TitleShown) return null;
            if (first <= FarIn) return characters.Text(0, characters.Clamp(LineLength));
            // From a word's start where there's one in the characters before the match.
            characters.Clamp(end);
            var start = first - Lead;
            for (var i = start; i + 1 < first; i++)
            {
                if (!characters.IsWhiteSpace(i)) continue;
                start = i + 1;
                break;
            }
            return "…" + characters.Text(start, characters.Clamp(start + LineLength - 1));
        }
        return null;
    }

    /// <summary>
    /// Whether each of the first <paramref name="length"/> characters of <paramref name="line"/> is one character, and folds
    /// to one: ASCII, full-width ASCII, CJK ideographs, "、" and "。", with no two spaces in a row. Then a match is where it
    /// is in the folded text, and placing it, most of a search's time, isn't needed.
    /// </summary>
    private static bool FoldsOneToOne(string line, int length)
    {
        if (length > line.Length) return false;
        for (var i = 0; i < length; i++)
        {
            if (!Stands(line[i]) || line[i] == ' ' && i > 0 && line[i - 1] == ' ') return false;
        }
        // A mark after the last one would belong to it.
        return length == line.Length || Stands(line[length]);
    }

    /// <summary>A character by itself, whatever such character is next to it.</summary>
    private static bool Stands(char c) => c is (>= ' ' and <= '~') or (>= '\u4E00' and <= '\u9FFF') or (>= '\uFF01' and <= '\uFF5E')
                                              or '\u3001' or '\u3002';

    /// <summary>
    /// Which of <paramref name="characters"/> the match is (its first, and the one after its last), given where it starts
    /// in their folded text (folding can add and drop characters, so the two don't count alike).
    /// </summary>
    private static (int First, int End) Place(string needle, int offset, Characters characters)
    {
        bool Holds(int from, int to) => HistorySearchIndex.Fold(characters.Text(from, to)).Contains(needle, StringComparison.Ordinal);
        // The block it starts in, counting folded characters a block at a time...
        int block = 0, count = 0;
        var afterSpace = false;
        while (characters.Clamp(block + BlockLength) == block + BlockLength)
        {
            var piece = HistorySearchIndex.Fold(characters.Text(block, block + BlockLength));
            // White space over a block's end is one space.
            var length = piece.Length - (afterSpace && piece.StartsWith(' ') ? 1 : 0);
            if (count + length > offset) break;
            count += length;
            if (piece.Length > 0) afterSpace = piece.EndsWith(' ');
            block += BlockLength;
        }
        // ...then enough of the line from there, the shortest beginning of that, and the shortest end of that again.
        var high = characters.Clamp(block + BlockLength);
        while (characters.Clamp(high + 1) > high && !Holds(block, high)) high = characters.Clamp(block + 2 * (high - block));
        var low = block + 1;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (Holds(block, middle)) high = middle; else low = middle + 1;
        }
        var end = low;
        low = block;
        high = end - 1;
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (Holds(middle, end)) low = middle; else high = middle - 1;
        }
        return (low, end);
    }

    /// <summary>
    /// <paramref name="text"/> with half a surrogate pair (what a text box can hold for a moment while an emoji is typed)
    /// as U+FFFD: folding decomposes it, and .NET throws on one.
    /// </summary>
    private static string WellFormed(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (!char.IsSurrogate(text[i])) continue;
            if (i + 1 < text.Length && char.IsSurrogatePair(text[i], text[i + 1])) i++;
            else return string.Concat(text.EnumerateRunes());
        }
        return text;
    }

    /// <summary>
    /// A line as a reader counts its characters (Swift's <c>Character</c>), counted only as far as they're asked for: a
    /// note can be one long line, and counting takes longer than the search.
    /// </summary>
    private sealed class Characters(string line)
    {
        /// <summary>Where each character counted so far starts, and where the next one does.</summary>
        private readonly List<int> _starts = [0];

        /// <summary><paramref name="count"/>, or how many characters there are when that's fewer.</summary>
        public int Clamp(int count)
        {
            while (_starts.Count <= count && _starts[^1] < line.Length)
            {
                var at = _starts[^1];
                var alone = Stands(line[at]) && (at + 1 == line.Length || Stands(line[at + 1]));
                _starts.Add(at + (alone ? 1 : StringInfo.GetNextTextElementLength(line, at)));
            }
            return Math.Min(count, _starts.Count - 1);
        }

        public string Text(int from, int to) => line[_starts[from].._starts[to]];
        public bool IsWhiteSpace(int at) => char.IsWhiteSpace(line[_starts[at]]);
    }
}
