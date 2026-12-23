using System.Text.Json.Serialization;

namespace TypelessCore;

/// <summary>A vocabulary term learned from the user fixing a dictation, with what recognition heard instead.</summary>
public sealed class LearnedTerm
{
    [JsonPropertyName("term")] public string Term { get; set; } = "";
    [JsonPropertyName("heardAs")] public List<string> HeardAs { get; set; } = [];
    [JsonPropertyName("date")] public DateTimeOffset Date { get; set; }
}

/// <summary>What Words' segments show.</summary>
public enum WordFilter { All, Learned, Replacements }

/// <summary>
/// Words' one list (WO-179): the vocabulary and the words learned from corrections, which are stored apart (as they were,
/// and as the sync files hold them) but are the same words, so the page shows each once. Also what ✕ on a row takes out
/// and what Undo puts back. The same on macOS (<c>WordList.swift</c>); both test suites read
/// <c>testdata/word-list-cases.json</c>.
/// </summary>
public static class WordList
{
    /// <summary>From this many words on the page offers the segments All, Learned and Replacements over the list.</summary>
    public const int SegmentsFrom = 12;

    /// <summary>
    /// At most this many words are always to come out right (WO-196): speech models take about a hundred hints, and the rest
    /// of the vocabulary wants some of them too.
    /// </summary>
    public const int StarLimit = 20;

    /// <summary>A word on the page: an entry of the vocabulary, a learned word that isn't in it, or both.</summary>
    /// <param name="Term">The word, as it's written.</param>
    /// <param name="Replaces">What it replaces, for a correction pair ("TypeList → Typeless").</param>
    /// <param name="Learned">How and when it was learned; null for a word the user added.</param>
    /// <param name="IsMissing">
    /// A learned word the vocabulary doesn't hold (✕ took it out of there only, before WO-179): it does nothing until it's
    /// added back.
    /// </param>
    /// <param name="IsStarred">One to always get right (WO-196): it stands first here and in what the models are told.</param>
    public sealed record Row(string Term, string? Replaces, LearnedTerm? Learned, bool IsMissing, bool IsStarred = false)
    {
        private string EntryText { get; } = new VocabularyEntry(Replaces, Term).Text;

        /// <summary>The entry as the vocabulary holds it, ignoring case: one row each.</summary>
        public string Id => EntryText.ToLowerInvariant();

        /// <summary>What the search finds the row by, the entry as it's typed and how it was misheard: folded once, as the row is made (WO-190).</summary>
        internal ListFilter.Folded Folded { get; } =
            new(string.Join(" ", [new VocabularyEntry(Replaces, Term).Text, .. Learned?.HeardAs ?? []]));
    }

    /// <summary>Whether a segment shows the row.</summary>
    public static bool Keeps(this WordFilter filter, Row row) => filter switch
    {
        WordFilter.Learned => row.Learned != null,
        WordFilter.Replacements => row.Replaces != null,
        _ => true,
    };

    /// <summary>
    /// The rows, newest first: the vocabulary's entries from the last to the first, one per entry ignoring case, each
    /// learned word joined to its own entry, or to a pair that writes it when it has no entry of its own. A learned word
    /// the vocabulary doesn't hold stands over the next older learned word there is, or last. The words in
    /// <paramref name="starred"/> (WO-196) stand before all of them, in its order.
    /// </summary>
    public static List<Row> Rows(IEnumerable<string> vocabulary, IReadOnlyList<LearnedTerm> learned, IReadOnlyList<string>? starred = null)
    {
        var held = vocabulary as IReadOnlyCollection<string> ?? vocabulary.ToList();
        var order = Stars(starred ?? [], held).Select((key, index) => (key, index)).ToDictionary(star => star.key, star => star.index);
        var rows = NewestFirst(held, learned, order);
        return order.Count == 0
            ? rows
            : [.. rows.Where(row => row.IsStarred).OrderBy(row => order[row.Id]), .. rows.Where(row => !row.IsStarred)];
    }

    private static List<Row> NewestFirst(IEnumerable<string> vocabulary, IReadOnlyList<LearnedTerm> learned, Dictionary<string, int> starred)
    {
        var entries = vocabulary.Select(VocabularyEntry.Parse).Where(entry => entry.Term.Length > 0).ToList();
        var plain = new HashSet<string>();
        var written = new HashSet<string>();
        foreach (var entry in entries)
        {
            var key = entry.Term.ToLowerInvariant();
            written.Add(key);
            if (entry.Heard == null) plain.Add(key);
        }
        var learnedByKey = new Dictionary<string, LearnedTerm>();
        foreach (var term in learned) learnedByKey[term.Term.ToLowerInvariant()] = term;

        var rows = new List<Row>();
        var seen = new HashSet<string>();
        // The learned words already on a row, by the row's identity.
        var shownOn = new Dictionary<string, string>();
        for (var i = entries.Count - 1; i >= 0; i--)
        {
            var entry = entries[i];
            var key = entry.Term.ToLowerInvariant();
            var id = entry.Text.ToLowerInvariant();
            if (!seen.Add(id)) continue;
            LearnedTerm? match = null;
            if (entry.Heard == null || (!plain.Contains(key) && !shownOn.ContainsKey(key))) learnedByKey.TryGetValue(key, out match);
            var row = new Row(entry.Term, entry.Heard, match, IsMissing: false, IsStarred: starred.ContainsKey(id));
            if (match != null) shownOn[key] = row.Id;
            rows.Add(row);
        }

        // The learned words that aren't in the vocabulary, each over the row of the learned word before it.
        var over = new Dictionary<string, List<Row>>();
        var last = new List<Row>();
        string? older = null;
        var placed = new HashSet<string>();
        foreach (var term in learned)
        {
            var key = term.Term.ToLowerInvariant();
            if (shownOn.TryGetValue(key, out var shown))
            {
                older = shown;
            }
            else if (!written.Contains(key) && key.Length > 0 && placed.Add(key))
            {
                var row = new Row(term.Term, null, learnedByKey[key], IsMissing: true);
                var group = last;
                if (older != null && !over.TryGetValue(older, out group)) over[older] = group = [];
                group!.Insert(0, row);
            }
        }
        if (placed.Count == 0) return rows;
        return rows.SelectMany(row => over.TryGetValue(row.Id, out var group) ? group.Append(row) : [row]).Concat(last).ToList();
    }

    /// <summary>The query as the list compares it: a pair typed with any arrow finds the pair.</summary>
    public static string Query(string typed) => VocabularyEntry.Normalized(typed);

    /// <summary>The rows a segment and the text in the field leave, in their order.</summary>
    public static List<Row> Shown(IEnumerable<Row> rows, WordFilter filter, string query) =>
        ListFilter.Filter(rows.Where(row => filter.Keeps(row)), Query(query), row => row.Folded);

    /// <summary>
    /// How many words the page lists, which the segment All and the line under the list both say (WO-190), and how many of
    /// them are learned words the vocabulary doesn't hold, so nothing uses them.
    /// </summary>
    public static (int Words, int NotInUse) Count(IReadOnlyCollection<Row> rows) => (rows.Count, rows.Count(row => row.IsMissing));

    // MARK: Always right (WO-196)

    /// <summary>An entry as the starred words name it: as the vocabulary holds it, in lower case, the same as <see cref="Row.Id"/>.</summary>
    internal static string StarKey(string entry) => VocabularyEntry.Normalized(entry).ToLowerInvariant();

    /// <summary><paramref name="stored"/> as the starred words are kept: each once, nothing blank, at most <see cref="StarLimit"/>.</summary>
    public static List<string> Stars(IEnumerable<string> stored) =>
        stored.Select(StarKey).Where(key => key.Length > 0).Distinct(StringComparer.Ordinal).Take(StarLimit).ToList();

    /// <summary>The ones of <paramref name="stored"/> that <paramref name="vocabulary"/> holds, in their order: a word that's gone has no star.</summary>
    public static List<string> Stars(IReadOnlyCollection<string> stored, IEnumerable<string> vocabulary)
    {
        if (stored.Count == 0) return [];
        var held = vocabulary.Select(StarKey).ToHashSet(StringComparer.Ordinal);
        return Stars(stored.Where(entry => held.Contains(StarKey(entry))));
    }

    /// <summary>
    /// Whether a row's star does anything (WO-200): one that's on goes off, one that's off goes on while there's room for it,
    /// and a word the vocabulary doesn't hold, which the models aren't told, has none.
    /// </summary>
    public static bool CanStar(Row row, bool hasRoom) => row.IsStarred || (hasRoom && !row.IsMissing);

    /// <summary>
    /// The row whose star takes the keyboard after a star at <paramref name="place"/> was put on or taken off (WO-200): the
    /// word goes to its new place and the list stays where it is, so it's the row now at that place, or the nearest whose
    /// star does something, those over it first. Null when there's none.
    /// </summary>
    public static Row? StarAt(int place, IReadOnlyList<Row> rows, bool hasRoom)
    {
        var start = Math.Clamp(place, 0, rows.Count);
        return rows.Take(start + 1).LastOrDefault(row => CanStar(row, hasRoom)) ?? rows.Skip(start + 1).FirstOrDefault(row => CanStar(row, hasRoom));
    }

    /// <summary>
    /// <paramref name="stars"/> with the row's star put on, after the others, or taken off. Null when nothing changes:
    /// there's no room for one more, or the vocabulary doesn't hold the word.
    /// </summary>
    public static List<string>? Starring(Row row, bool on, IReadOnlyList<string> stars)
    {
        var id = row.Id;
        if (!on) return stars.Contains(id) ? stars.Where(key => key != id).ToList() : null;
        return row.IsMissing || stars.Count >= StarLimit || stars.Contains(id) ? null : [.. stars, id];
    }

    // MARK: Learning

    /// <summary>
    /// What the user's corrections teach: each word joins the learned words, or its misheard form the word already there,
    /// and the vocabulary when it doesn't hold it. That goes for a learned word something but the user took out of the
    /// vocabulary, too: corrected again, it's back in it (WO-190). One the user removed (<c>Forgotten</c>) stays forgotten
    /// until they add it. Changes the lists of <paramref name="words"/> in place and returns the words the vocabulary got.
    /// </summary>
    public static List<string> Learn(IEnumerable<Correction> corrections, Words words, DateTimeOffset now)
    {
        var held = VocabularyEntry.Terms(words.Vocabulary).Select(term => term.ToLowerInvariant()).ToHashSet();
        var added = new List<string>();
        foreach (var correction in corrections)
        {
            var term = correction.Corrected.Trim();
            var key = term.ToLowerInvariant();
            if (key.Length == 0 || words.Forgotten.Contains(key)) continue;
            if (words.Learned.FirstOrDefault(t => t.Term.ToLowerInvariant() == key) is { } known)
            {
                if (!known.HeardAs.Contains(correction.Heard)) known.HeardAs.Add(correction.Heard);
            }
            else
            {
                words.Learned.Add(new LearnedTerm { Term = term, HeardAs = [correction.Heard], Date = now });
            }
            if (!held.Add(key)) continue;
            words.Vocabulary.Add(term);
            added.Add(term);
        }
        return added;
    }

    // MARK: Removing

    /// <summary>
    /// What the page's list is made of: the vocabulary's entries, the learned words, the ones never to learn again (in lower
    /// case) and the ones to always get right (WO-196, <see cref="Stars(IEnumerable{string})"/>). <see cref="Remove"/> and
    /// <see cref="Restore"/> change the lists in place.
    /// </summary>
    public sealed record Words(List<string> Vocabulary, List<LearnedTerm> Learned, List<string> Forgotten)
    {
        public List<string> Starred { get; init; } = [];
    }

    /// <summary>What <see cref="Remove"/> took out, for Undo.</summary>
    /// <param name="Star">Its star (WO-196), which goes with it.</param>
    /// <param name="Forgot">The word is one not to learn again because of this removal.</param>
    public sealed record Removal(string Term, UndoableRemoval<string>? Entry, UndoableRemoval<LearnedTerm>? Learned,
                                 UndoableRemoval<string>? Star, bool Forgot, DateTimeOffset RemovedAt);

    /// <summary>
    /// ✕ on a row: the word is gone from the vocabulary and, if it was learned, from the learned words, and isn't learned
    /// again. Null when neither held it any more.
    /// </summary>
    public static Removal? Remove(Row row, Words words, DateTimeOffset now)
    {
        var id = row.Id;
        bool IsEntry(string text) => VocabularyEntry.Normalized(text).ToLowerInvariant() == id;
        UndoableRemoval<string>? entry = null;
        if (words.Vocabulary.FindLastIndex(IsEntry) is >= 0 and var index)
        {
            entry = UndoableRemoval<string>.Remove(words.Vocabulary, index, now);
            // The same word twice (typed before imports kept them out): both go, one comes back.
            words.Vocabulary.RemoveAll(IsEntry);
        }
        var star = words.Starred.IndexOf(id) is >= 0 and var place ? UndoableRemoval<string>.Remove(words.Starred, place, now) : null;
        UndoableRemoval<LearnedTerm>? learned = null;
        var forgot = false;
        if (row.Learned != null)
        {
            var key = row.Term.ToLowerInvariant();
            if (words.Learned.FindLastIndex(term => term.Term.ToLowerInvariant() == key) is >= 0 and var at)
            {
                learned = UndoableRemoval<LearnedTerm>.Remove(words.Learned, at, now);
                words.Learned.RemoveAll(term => term.Term.ToLowerInvariant() == key);
            }
            if (!words.Forgotten.Contains(key))
            {
                words.Forgotten.Add(key);
                forgot = true;
            }
        }
        return entry == null && learned == null ? null : new Removal(row.Term, entry, learned, star, forgot, now);
    }

    /// <summary>
    /// Undo for <see cref="Remove"/>: the word back at its place in both lists, with its star while there's room for it, and
    /// learnable again. Returns whether anything went back (nothing does once it has run out).
    /// </summary>
    public static bool Restore(Removal removal, Words words, DateTimeOffset now)
    {
        if (now - removal.RemovedAt >= UndoableRemovals.Lifetime) return false;
        var changed = removal.Entry?.Restore(words.Vocabulary, now, (a, b) =>
            VocabularyEntry.Normalized(a).ToLowerInvariant() == VocabularyEntry.Normalized(b).ToLowerInvariant()) != null;
        changed |= removal.Learned?.Restore(words.Learned, now, (a, b) => a.Term.ToLowerInvariant() == b.Term.ToLowerInvariant()) != null;
        if (words.Starred.Count < StarLimit) changed |= removal.Star?.Restore(words.Starred, now, (a, b) => a == b) != null;
        if (removal.Forgot) changed |= words.Forgotten.RemoveAll(key => key == removal.Term.ToLowerInvariant()) > 0;
        return changed;
    }
}
