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
    /// Whether re-transcribing a file keeps the text it has, <paramref name="current"/>, as its newest earlier version
    /// before the new transcript replaces it (WO-147): when it isn't blank and isn't the new transcript itself (ordinal). A
    /// mode's notes from an hour of audio are kept so; a plain transcript the same as the new one isn't.
    /// </summary>
    public static bool KeptBeforeRetranscribe(string current, string newTranscript) =>
        !string.IsNullOrWhiteSpace(current) && !Same(current, newTranscript);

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
