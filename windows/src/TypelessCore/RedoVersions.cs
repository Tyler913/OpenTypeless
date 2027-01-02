using System.Text.Json.Serialization;

namespace TypelessCore;

/// <summary>
/// A text a dictation had before a Redo (or "Use this version") replaced it (WO-142): what it was, what made it, and
/// enough of the record as it was to put it back. Kept on the History entry, newest first, at most
/// <see cref="RedoVersions.Limit"/>. The same as the macOS app's, checked by <c>testdata/redo-version-cases.json</c>.
/// </summary>
public sealed record EarlierVersion
{
    /// <summary>What went in (or was copied) with this version: what Copy takes and History shows.</summary>
    [JsonPropertyName("text")] public string Text { get; init; } = "";
    /// <summary>
    /// What made it, in the app's language when it was kept: "Clean-up · Standard", "Email reply", "Translated · German",
    /// "As said" (see <see cref="RedoVersions.Label"/>); "Before the redo" for one an older version kept as <c>redoneFrom</c>.
    /// </summary>
    [JsonPropertyName("label")] public string Label { get; init; } = "";
    /// <summary>When it was replaced; null for one an older version kept, which didn't say.</summary>
    [JsonPropertyName("at")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? At { get; init; }
    // The record's fields as they were, so "Use this version" puts the version back as it was made. All null for one an
    // older version kept (only its text is known).
    [JsonPropertyName("polishedText")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? PolishedText { get; init; }
    [JsonPropertyName("insertedText")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? InsertedText { get; init; }
    [JsonPropertyName("mode")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Mode { get; init; }
    [JsonPropertyName("targetLanguage")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? TargetLanguage { get; init; }
    [JsonPropertyName("customModeName")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? CustomModeName { get; init; }
    [JsonPropertyName("customModeID")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? CustomModeId { get; init; }
}

/// <summary>
/// The earlier versions a Redo keeps (WO-142): newest first, at most <see cref="Limit"/>, the oldest dropped, never the
/// same text twice and never the text the entry has now. As macOS'.
/// </summary>
public static class RedoVersions
{
    /// <summary>At most this many earlier versions per entry.</summary>
    public const int Limit = 3;
    /// <summary>History shows a version's text in at most this many lines, then "Show all" (<see cref="Folds"/>).</summary>
    public const int FoldedLines = 6;
    /// <summary>About how many characters a line of a version's text holds in History's detail column, for <see cref="Folds"/>.</summary>
    public const int CharactersPerLine = 70;

    /// <summary>
    /// Whether History folds a version's <paramref name="text"/> at <see cref="FoldedLines"/> behind "Show all": its lines,
    /// each counted as the lines it wraps to at <see cref="CharactersPerLine"/>, are more than <see cref="FoldedLines"/>.
    /// An estimate on the long side; a text it leaves whole is never cut.
    /// </summary>
    public static bool Folds(string text) => Lines(text, FoldedLines);

    /// <summary>
    /// History shows a version's whole text ("Show all") in a box this many lines high at most, which then scrolls inside
    /// (<see cref="Scrolls"/>, WO-150): a file's version can be 60,000 characters.
    /// </summary>
    public const int ScrollLines = 16;

    /// <summary>
    /// Whether History shows <paramref name="text"/>, unfolded, in a box of <see cref="ScrollLines"/> that scrolls
    /// (WO-150): it's estimated at more lines than that, as <see cref="Folds"/> counts them. Below that, "Show all" just
    /// unfolds it.
    /// </summary>
    public static bool Scrolls(string text) => Lines(text, ScrollLines);

    /// <summary>
    /// Whether <paramref name="text"/> is estimated at more than <paramref name="limit"/> lines, each paragraph counted as
    /// the lines it wraps to at <see cref="CharactersPerLine"/>.
    /// </summary>
    private static bool Lines(string text, int limit)
    {
        var lines = 0;
        foreach (var paragraph in text.Split('\n'))
        {
            lines += Math.Max(1, (TextMetrics.CharacterCount(paragraph) + CharactersPerLine - 1) / CharactersPerLine);
            if (lines > limit) return true;
        }
        return false;
    }

    /// <summary>
    /// What History keys an unfolded version by (WO-150): when it was replaced and its text, so a redo, which moves every
    /// version down one, never unfolds another one. The same text kept at two times gives two keys.
    /// </summary>
    public static string UnfoldKey(EarlierVersion version) =>
        (version.At is { } at ? at.ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture) : "-") + "\n" + version.Text;

    /// <summary>
    /// How History draws a version (WO-164), from one walk of its text that stops early: a long version is 60,000
    /// characters, and there are 3.
    /// </summary>
    /// <param name="Key">
    /// What History keys an unfolded version by: when it was replaced (in ms, "-" when unknown), its UTF-8 length and a 64-bit
    /// FNV-1a hash of its UTF-8, as "1766397600000:42:9f3a…". The same text at two times gives two keys.
    /// </param>
    /// <param name="Folds">As <see cref="Folds(string)"/>.</param>
    /// <param name="Scrolls">As <see cref="Scrolls(string)"/>.</param>
    /// <param name="Preview">
    /// What a folded version draws: the shortest prefix that covers <see cref="FoldedLines"/> + 1 whole estimated lines, at
    /// most (<see cref="FoldedLines"/> + 1) × <see cref="CharactersPerLine"/> characters, cut at a character; the whole text
    /// when that's shorter. The line limit still cuts it, with "…".
    /// </param>
    public sealed record VersionDisplay(string Key, bool Folds, bool Scrolls, string Preview);

    /// <summary>
    /// How History draws <paramref name="version"/> (WO-164): its key, whether it folds and scrolls (as <see cref="Folds"/>
    /// and <see cref="Scrolls"/> count, but stopping once past <see cref="ScrollLines"/>), and its folded preview.
    /// Characters are <see cref="Graphemes"/> (macOS' <c>Character</c>s); "\n" or "\r\n" ends a line. As macOS', checked by
    /// <c>testdata/redo-version-cases.json</c>.
    /// </summary>
    public static VersionDisplay Display(EarlierVersion version)
    {
        var text = version.Text;
        var at = version.At is { } time ? time.ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture) : "-";
        var (hash, length) = Fnv1a(text);
        var key = at + ":" + length.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":"
                  + hash.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
        var previewLines = FoldedLines + 1;
        var previewLimit = previewLines * CharactersPerLine;
        var completed = 0;
        var characters = 0;
        var count = 0;
        var offset = 0;
        var previewEnd = -1;
        var past = false;
        foreach (var character in Graphemes.Of(text))
        {
            var start = offset;
            offset += character.Length;
            var newline = character is "\n" or "\r\n";
            if (newline)
            {
                completed += Math.Max(1, (characters + CharactersPerLine - 1) / CharactersPerLine);
                characters = 0;
            }
            else
            {
                characters++;
            }
            count++;
            if (previewEnd < 0)
            {
                if (newline)
                {
                    if (completed >= previewLines || count >= previewLimit) previewEnd = start;
                }
                else if (completed + characters / CharactersPerLine >= previewLines || count >= previewLimit)
                {
                    previewEnd = offset;
                }
            }
            if (completed + (characters + CharactersPerLine - 1) / CharactersPerLine > ScrollLines)
            {
                past = true;
                break;
            }
        }
        var lines = past ? ScrollLines + 1 : completed + Math.Max(1, (characters + CharactersPerLine - 1) / CharactersPerLine);
        var preview = previewEnd >= 0 ? text[..previewEnd] : text;
        return new VersionDisplay(key, lines > FoldedLines, lines > ScrollLines, preview);
    }

    /// <summary>
    /// The 64-bit FNV-1a hash of <paramref name="text"/>'s UTF-8 and its length in bytes, encoded on the way (a lone
    /// surrogate as U+FFFD, as <see cref="System.Text.Encoding.UTF8"/> and Swift write it), with no copy of the text.
    /// </summary>
    // Optimised from the first call: History draws its first detail with it, before tiered JIT would get to it.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
    private static (ulong Hash, int Length) Fnv1a(string text)
    {
        const ulong prime = 0x100000001b3UL;
        var hash = 0xcbf29ce484222325UL;
        var length = 0;
        for (var i = 0; i < text.Length; i++)
        {
            int value = text[i];
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                value = char.ConvertToUtf32(text[i], text[i + 1]);
                i++;
            }
            else if (char.IsSurrogate(text[i]))
            {
                value = 0xFFFD;
            }
            if (value < 0x80)
            {
                hash = (hash ^ (ulong)value) * prime;
                length += 1;
            }
            else if (value < 0x800)
            {
                hash = (hash ^ (ulong)(0xC0 | value >> 6)) * prime;
                hash = (hash ^ (ulong)(0x80 | value & 0x3F)) * prime;
                length += 2;
            }
            else if (value < 0x10000)
            {
                hash = (hash ^ (ulong)(0xE0 | value >> 12)) * prime;
                hash = (hash ^ (ulong)(0x80 | value >> 6 & 0x3F)) * prime;
                hash = (hash ^ (ulong)(0x80 | value & 0x3F)) * prime;
                length += 3;
            }
            else
            {
                hash = (hash ^ (ulong)(0xF0 | value >> 18)) * prime;
                hash = (hash ^ (ulong)(0x80 | value >> 12 & 0x3F)) * prime;
                hash = (hash ^ (ulong)(0x80 | value >> 6 & 0x3F)) * prime;
                hash = (hash ^ (ulong)(0x80 | value & 0x3F)) * prime;
                length += 4;
            }
        }
        return (hash, length);
    }

    /// <summary>
    /// Whether re-transcribing a file keeps the text it has, <paramref name="current"/>, as its newest earlier version
    /// before the new transcript replaces it (WO-147): when it isn't blank and isn't the new transcript itself (ordinal). A
    /// mode's notes from an hour of audio are kept so; a plain transcript the same as the new one isn't.
    /// </summary>
    public static bool KeptBeforeRetranscribe(string current, string newTranscript) =>
        !string.IsNullOrWhiteSpace(current) && !Same(current, newTranscript);

    /// <summary>
    /// Whether a retry of a dictation that comes to nothing (stopped with Esc, failed, nothing heard) leaves the entry as it
    /// was: when it was finished and has its text, <paramref name="current"/>. Saved as cancelled it would go within a day,
    /// and a failed run's half a transcript or an empty one would take the text's place.
    /// </summary>
    public static bool KeptThroughRetry(bool finished, string current) => finished && !string.IsNullOrWhiteSpace(current);

    /// <summary>
    /// <paramref name="versions"/> without the one that reads as <paramref name="current"/>, the text the entry has now; null
    /// when none is left. A retry keeps the text it replaces before the new one is ready, which may then turn out the same.
    /// </summary>
    public static List<EarlierVersion>? Without(string current, IReadOnlyList<EarlierVersion>? versions)
    {
        var kept = versions?.Where(v => !Same(v.Text, current)).ToList();
        return kept is { Count: > 0 } ? kept : null;
    }

    /// <summary>
    /// <paramref name="versions"/> with <paramref name="earlier"/> put first: a version with the same text (ordinal) goes,
    /// so it's kept once, as the newest; so does one whose text is <paramref name="current"/>, the text the entry has now.
    /// A blank <paramref name="earlier"/> isn't kept. At most <see cref="Limit"/>, the oldest dropped.
    /// </summary>
    public static List<EarlierVersion> Push(EarlierVersion earlier, IReadOnlyList<EarlierVersion> versions, string? current = null)
    {
        var kept = versions.Where(v => !Same(v.Text, earlier.Text) && !(current != null && Same(v.Text, current))).ToList();
        if (!string.IsNullOrWhiteSpace(earlier.Text) && !(current != null && Same(earlier.Text, current))) kept.Insert(0, earlier);
        return kept.Take(Limit).ToList();
    }

    /// <summary>
    /// An entry's earlier versions as it was read: <paramref name="versions"/> when it has them; otherwise the one text an
    /// older version kept as <c>redoneFrom</c> (WO-136), labelled <paramref name="label"/> ("Before the redo") with no
    /// time; otherwise none. At most <see cref="Limit"/>.
    /// </summary>
    public static List<EarlierVersion> Loaded(IReadOnlyList<EarlierVersion>? versions, string? redoneFrom, string label)
    {
        if (versions is { Count: > 0 }) return versions.Take(Limit).ToList();
        if (string.IsNullOrWhiteSpace(redoneFrom)) return [];
        return [new EarlierVersion { Text = redoneFrom, Label = label }];
    }

    /// <summary>
    /// "Use this version": the version at <paramref name="index"/> comes out of <paramref name="versions"/> to be the
    /// entry's text, and <paramref name="current"/>, the entry's text as it is now, goes in as the newest. Null when
    /// there's no such version.
    /// </summary>
    public static (EarlierVersion Chosen, List<EarlierVersion> Versions)? Use(int index, IReadOnlyList<EarlierVersion> versions, EarlierVersion current)
    {
        if (index < 0 || index >= versions.Count) return null;
        var chosen = versions[index];
        var rest = versions.Where((_, i) => i != index).ToList();
        return (chosen, Push(current, rest, chosen.Text));
    }

    /// <summary>
    /// What made a text, for its label: the mode's name for a mode's (<paramref name="modeName"/>), "Translated · German"
    /// for a translation, "As said" for the transcript as it was said (<paramref name="asSaid"/>, or
    /// <paramref name="strength"/> off), and "Clean-up · Standard" otherwise.
    /// </summary>
    public static string Label(string? modeName, TranslationTarget? translation, bool asSaid, PolishStrength strength)
    {
        if (modeName != null && CustomModes.TrimmedName(modeName) is { Length: > 0 } name) return name;
        if (translation != null)
        {
            var language = translation.LocalizedName();
            return L($"翻译 · {language}", $"Translated · {language}");
        }
        if (asSaid || strength == PolishStrength.Off) return L("原话", "As said");
        var strengthName = strength.DisplayName();
        return L($"整理 · {strengthName}", $"Clean-up · {strengthName}");
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.Ordinal);
}
