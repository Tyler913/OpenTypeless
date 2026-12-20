using System.Text.Json;
using System.Text.Json.Nodes;

namespace TypelessCore;

/// <summary>
/// WO-62: the vocabulary and snippets another dictation app exported, read from a file the user picks, so switching to
/// OpenTypeless doesn't mean typing them in again. Only formats each app documents (or, for an open-source app, defines
/// in its code) are read; nothing is read from another app's own folders. Correction pairs become the vocabulary's
/// "heard → written" entries (<see cref="VocabularyEntry"/>), snippets become snippets. What the file holds is then
/// planned like any vocabulary import (<see cref="VocabularyTransfer.Plan"/>, <see cref="PlanSnippets"/>), so the user
/// sees what's new, what's already there and what's left out before anything is saved. Same as macOS' <c>AppImport</c>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Wispr Flow (docs.wisprflow.ai, "How Do I Bulk Import Dictionary Items and Snippets?"): the dictionary as a CSV
/// without a header, a word per row or <c>misspelling,correction</c>, surrounding spaces trimmed, quoted fields allowed;
/// snippets as a JSON array of objects with string <c>name</c> and <c>text</c> (other fields ignored).</item>
/// <item>VoiceInk (Dictionary › Dictionary Data › Export; <c>DictionaryArchive.swift</c> in its source): a JSON object
/// with <c>"format": "voiceink.dictionary"</c>, <c>"schemaVersion": 1</c>, <c>vocabulary</c> [{<c>term</c>}] and
/// <c>replacements</c> [{<c>sources</c>: [string], <c>replacement</c>}].</item>
/// <item>Aqua Voice (aquavoice.com/docs/cli, "Import and export"): <c>.txt</c> a word per line (<c>#</c> starts a comment)
/// or <c>from&lt;tab&gt;to</c>; <c>.csv</c>/<c>.tsv</c> words in the first column or <c>from,to</c> rows, a <c>from,to</c>
/// header skipped; <c>.json</c> a list of words or of <c>{"from", "to"}</c> objects.</item>
/// </list>
/// </remarks>
public static class AppImport
{
    /// <summary>The app a file comes from: the user says which, so a file is never read the wrong way.</summary>
    public enum Source { WisprFlow, VoiceInk, AquaVoice }

    /// <summary>The name shown in the menu and the preview.</summary>
    public static string Name(Source source) => source switch
    {
        Source.WisprFlow => "Wispr Flow",
        Source.VoiceInk => "VoiceInk",
        _ => "Aqua Voice",
    };

    /// <summary>The files its exports come as.</summary>
    public static string[] Extensions(Source source) => source switch
    {
        Source.WisprFlow => ["csv", "json"],
        Source.VoiceInk => ["json"],
        _ => ["txt", "csv", "tsv", "json"],
    };

    /// <summary>What a file holds.</summary>
    /// <param name="Entries">Vocabulary entries in the file's order: terms, and pairs as "heard → written".</param>
    /// <param name="Snippets">Snippets in the file's order.</param>
    /// <param name="Unusable">Entries that hold a comma or a line break (the vocabulary is a comma-separated list, so it can't keep them), or an arrow (it would be read back as another pair).</param>
    /// <param name="Unreadable">Entries that couldn't be read (a correction without what it corrects, a snippet without its name or text).</param>
    public sealed record File(List<string> Entries, List<Snippet> Snippets, int Unusable, int Unreadable)
    {
        public bool IsEmpty => Entries.Count == 0 && Snippets.Count == 0 && Unusable == 0 && Unreadable == 0;
    }

    /// <summary>What importing snippets does.</summary>
    /// <param name="Added">The new snippets, each trigger once, in the file's order.</param>
    /// <param name="Known">Snippets already there, the same trigger with the same text.</param>
    /// <param name="Conflicting">Snippets left out because one with the same trigger and other text is already there: that one is kept.</param>
    /// <param name="TooLong">
    /// Snippets left out for a trigger longer than <see cref="SnippetExpander.MaxTriggerLength"/> or a text longer than
    /// <see cref="SnippetExpander.MaxExpansionLength"/>.
    /// </param>
    public sealed record SnippetPlan(List<Snippet> Added, int Known, int Conflicting, int TooLong);

    /// <summary>
    /// The file's entries and snippets, read as <paramref name="source"/> exports them (<paramref name="extension"/>
    /// without the dot). Null when the file isn't in a format that app writes, such as a JSON file of another shape.
    /// </summary>
    public static File? Read(string text, string extension, Source source)
    {
        try
        {
            return ReadAs(text, extension.ToLowerInvariant(), source);
        }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException)
        {
            // A JSON object with a key twice is refused when it's read, not when it's parsed.
            return null;
        }
    }

    private static File? ReadAs(string text, string kind, Source source)
    {
        return source switch
        {
            Source.WisprFlow => kind == "json" ? WisprSnippets(text) : kind == "csv" ? Table(Csv.Rows(text, ','), skipsFromTo: false) : null,
            Source.VoiceInk => kind == "json" ? VoiceInk(text) : null,
            _ => kind switch
            {
                "json" => AquaJson(text),
                "csv" => Table(Csv.Rows(text, ','), skipsFromTo: true),
                "tsv" => Table(Csv.Rows(text, '\t'), skipsFromTo: true),
                "txt" => AquaText(text),
                _ => null,
            },
        };
    }

    /// <summary>
    /// What importing <paramref name="imported"/> next to <paramref name="existing"/> does. Triggers are compared the way
    /// they're found in a dictation (<see cref="SnippetExpander.Key"/>: any case, full- or half-width).
    /// </summary>
    public static SnippetPlan PlanSnippets(IEnumerable<Snippet> imported, IEnumerable<Snippet> existing)
    {
        var have = new Dictionary<string, string>();
        foreach (var snippet in existing)
        {
            var key = SnippetExpander.Key(snippet.Trigger);
            if (key.Length > 0) have.TryAdd(key, snippet.Expansion);
        }
        var seen = new HashSet<string>();
        var added = new List<Snippet>();
        int known = 0, conflicting = 0, tooLong = 0;
        foreach (var snippet in imported)
        {
            var key = SnippetExpander.Key(snippet.Trigger);
            if (key.Length == 0 || !seen.Add(key)) continue;
            if (have.TryGetValue(key, out var expansion))
            {
                if (expansion == snippet.Expansion) known++; else conflicting++;
            }
            else if (snippet.Trigger.Length > SnippetExpander.MaxTriggerLength || snippet.Expansion.Length > SnippetExpander.MaxExpansionLength)
            {
                tooLong++;
            }
            else
            {
                added.Add(snippet);
            }
        }
        return new SnippetPlan(added, known, conflicting, tooLong);
    }

    // MARK: Formats

    /// <summary>A file being read: what it holds so far.</summary>
    private sealed class Reader
    {
        public readonly List<string> Entries = [];
        public readonly List<Snippet> Snippets = [];
        public int Unusable;
        public int Unreadable;

        public File ToFile() => new(Entries, Snippets, Unusable, Unreadable);

        /// <summary>
        /// A row: a term (<paramref name="rawWritten"/> empty), or a pair; a blank row is nothing, and a correction
        /// without what it corrects can't be read. A pair whose sides are the same is that word; one that only fixes the
        /// case (github → GitHub) stays a pair (round 13c SF-6). One holding an arrow would be read back as another pair
        /// ("C->D" as C → D), so it's left out like one holding a comma (SF-5).
        /// </summary>
        public void Add(string rawHeard, string rawWritten)
        {
            var heard = rawHeard.Trim();
            var written = rawWritten.Trim();
            if (heard.Length == 0)
            {
                if (written.Length > 0) Unreadable++;
                return;
            }
            if (HoldsSeparator(heard) || HoldsSeparator(written) || HoldsArrow(heard) || HoldsArrow(written)) Unusable++;
            else if (written.Length == 0 || string.Equals(heard, written, StringComparison.Ordinal)) Entries.Add(written.Length == 0 ? heard : written);
            else Entries.Add(new VocabularyEntry(heard, written).Text);
        }
    }

    /// <summary>
    /// Rows of a word, or of what was heard and what's written (Wispr Flow's dictionary, Aqua Voice's tables). Columns
    /// past the second are ignored, as Wispr ignores a trailing comma.
    /// </summary>
    private static File Table(List<List<string>> rows, bool skipsFromTo)
    {
        if (skipsFromTo && rows.Count > 0 && rows[0].Count >= 2
            && rows[0][0].Trim().ToLowerInvariant() == "from" && rows[0][1].Trim().ToLowerInvariant() == "to")
        {
            rows.RemoveAt(0);
        }
        var reader = new Reader();
        foreach (var row in rows) reader.Add(row.Count > 0 ? row[0] : "", row.Count > 1 ? row[1] : "");
        return reader.ToFile();
    }

    /// <summary>Aqua Voice's text files: a word or phrase per line, <c>#</c> starting a comment, or <c>from&lt;tab&gt;to</c>.</summary>
    private static File AquaText(string text)
    {
        var reader = new Reader();
        foreach (var line in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            if (line.Trim().StartsWith('#')) continue;
            var columns = line.Split('\t');
            reader.Add(columns[0], columns.Length > 1 ? columns[1] : "");
        }
        return reader.ToFile();
    }

    /// <summary>Wispr Flow's snippets: <c>[{"name": …, "text": …}]</c>.</summary>
    private static File? WisprSnippets(string text)
    {
        if (Json(text) is not JsonArray items) return null;
        var reader = new Reader();
        foreach (var item in items)
        {
            if (item is not JsonObject entry || Text(entry["name"]) is not { } name || Text(entry["text"]) is not { } body
                || name.Trim().Length == 0 || body.Trim().Length == 0)
            {
                reader.Unreadable++;
                continue;
            }
            reader.Snippets.Add(new Snippet { Trigger = name.Trim(), Expansion = body });
        }
        return reader.ToFile();
    }

    /// <summary>VoiceInk's dictionary archive, schema version 1.</summary>
    private static File? VoiceInk(string text)
    {
        if (Json(text) is not JsonObject root || Text(root["format"]) != "voiceink.dictionary"
            || root["schemaVersion"] is not JsonValue version || version.GetValueKind() != JsonValueKind.Number
            || !version.TryGetValue<double>(out var number) || number != 1)
        {
            return null;
        }
        var reader = new Reader();
        foreach (var item in root["vocabulary"] as JsonArray ?? [])
        {
            if (item is not JsonObject entry || Text(entry["term"]) is not { } term || term.Trim().Length == 0)
            {
                reader.Unreadable++;
                continue;
            }
            reader.Add(term, "");
        }
        foreach (var item in root["replacements"] as JsonArray ?? [])
        {
            if (item is not JsonObject rule || Text(rule["replacement"]) is not { } replacement || replacement.Trim().Length == 0
                || rule["sources"] is not JsonArray sources)
            {
                reader.Unreadable++;
                continue;
            }
            foreach (var source in sources)
            {
                if (Text(source) is not { } heard || heard.Trim().Length == 0)
                {
                    reader.Unreadable++;
                    continue;
                }
                reader.Add(heard, replacement);
            }
        }
        return reader.ToFile();
    }

    /// <summary>What Aqua Voice's import takes as JSON: a list of words, or of <c>{"from": …, "to": …}</c>.</summary>
    private static File? AquaJson(string text)
    {
        if (Json(text) is not JsonArray items) return null;
        var reader = new Reader();
        foreach (var item in items)
        {
            if (Text(item) is { } word && word.Trim().Length > 0)
            {
                reader.Add(word, "");
            }
            else if (item is JsonObject pair && Text(pair["from"]) is { } from && Text(pair["to"]) is { } to
                     && from.Trim().Length > 0 && to.Trim().Length > 0)
            {
                reader.Add(from, to);
            }
            else
            {
                reader.Unreadable++;
            }
        }
        return reader.ToFile();
    }

    // MARK: Helpers

    /// <summary>Where the vocabulary field splits (see <see cref="VocabularyTransfer"/>).</summary>
    private static bool HoldsSeparator(string text) => text.IndexOfAny([',', '，', '\n', '\r']) >= 0;

    /// <summary>Where a vocabulary entry splits into a pair (<see cref="VocabularyEntry.Arrows"/>).</summary>
    private static bool HoldsArrow(string text) => VocabularyEntry.Arrows.Any(arrow => text.Contains(arrow, StringComparison.Ordinal));

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.String && value.TryGetValue<string>(out var text) ? text : null;

    private static JsonNode? Json(string text)
    {
        try
        {
            return JsonNode.Parse(text);
        }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }
}
