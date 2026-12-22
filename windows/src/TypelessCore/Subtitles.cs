using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace TypelessCore;

/// <summary>
/// Where one chunk of a transcribed file is in its recording, in seconds (WO-153): kept on the History entry so its
/// transcript can be timed as subtitles. The same as the macOS app's.
/// </summary>
public sealed record ChunkTime
{
    /// <summary>The chunk's index, as its transcript is keyed in the entry's chunk texts.</summary>
    [JsonPropertyName("index")] public int Index { get; init; }
    [JsonPropertyName("start")] public double Start { get; init; }
    [JsonPropertyName("end")] public double End { get; init; }
}

/// <summary>One subtitle: from <paramref name="Start"/> to <paramref name="End"/> in milliseconds, its lines joined by "\n".</summary>
public sealed record SubtitleCue(long Start, long End, string Text);

/// <summary>
/// Subtitles (SRT and WebVTT) from a transcribed file's chunks (WO-153): each chunk's transcript is split at sentence ends
/// into cues of at most <see cref="MaxLines"/> lines of <see cref="LineLimit"/> characters (<see cref="CjkLineLimit"/> for
/// Chinese and Japanese, split by characters), each timed by its share of its chunk's time, by characters, at most
/// <see cref="MaxMilliseconds"/> and at least <see cref="MinMilliseconds"/> long, never overlapping. Byte for byte the
/// same as macOS', checked by <c>testdata/subtitle-cases.json</c>.
/// </summary>
public static class Subtitles
{
    /// <summary>Characters a line holds at most (a word longer than this has a line of its own).</summary>
    public const int LineLimit = 42;
    /// <summary>Characters a line holds at most in Chinese, Japanese or Korean text.</summary>
    public const int CjkLineLimit = 16;
    /// <summary>Lines a cue holds at most.</summary>
    public const int MaxLines = 2;
    /// <summary>The longest a cue shows, in milliseconds.</summary>
    public const long MaxMilliseconds = 7000;
    /// <summary>The shortest a cue shows, in milliseconds: a later one starts no earlier than its end.</summary>
    public const long MinMilliseconds = 1000;

    public enum Format { Srt, Vtt }

    /// <summary>"srt" or "vtt".</summary>
    public static string Extension(Format format) => format == Format.Srt ? "srt" : "vtt";

    /// <summary>A pipeline's chunk positions (<see cref="TranscriptionPipeline.ChunkTimes"/>) as the entry keeps them, by index.</summary>
    public static List<ChunkTime> Times(IReadOnlyDictionary<int, (double Start, double End)> positions) =>
        positions.OrderBy(p => p.Key).Select(p => new ChunkTime { Index = p.Key, Start = p.Value.Start, End = p.Value.End }).ToList();

    /// <summary>
    /// The name a file's subtitles are saved under, without its extension: the source file's name without its own
    /// ("Interview.m4a" → "Interview"); "OpenTypeless" when it has none.
    /// </summary>
    public static string FileStem(string? sourceName)
    {
        var name = (sourceName ?? "").Trim();
        var dot = name.LastIndexOf('.');
        var stem = dot > 0 ? name[..dot].Trim() : name;
        return stem.Length > 0 ? stem : "OpenTypeless";
    }

    /// <summary>
    /// The cues of the chunks whose transcript is in <paramref name="texts"/> (by chunk index), in the chunks' order. A
    /// chunk with no text, or only spaces, has none.
    /// </summary>
    public static List<SubtitleCue> Cues(IReadOnlyList<ChunkTime> chunks, IReadOnlyDictionary<int, string> texts)
    {
        var cues = new List<SubtitleCue>();
        long previousEnd = 0;
        foreach (var chunk in chunks.OrderBy(c => c.Index))
        {
            if (!texts.TryGetValue(chunk.Index, out var text)) continue;
            var units = Units(text);
            if (units.Count == 0) continue;
            var limit = IsCjk(text) ? CjkLineLimit : LineLimit;
            var blocks = new List<List<(string Text, int Width)>>();
            foreach (var sentence in Sentences(units)) blocks.AddRange(Blocks(sentence, limit));
            var weights = blocks.Select(block => (long)block.Sum(line => line.Width)).ToList();
            var total = weights.Sum();
            var start = Milliseconds(chunk.Start);
            var span = Math.Max(0, Milliseconds(chunk.End) - start);
            long before = 0;
            for (var i = 0; i < blocks.Count; i++)
            {
                var cueStart = start + span * before / total;
                before += weights[i];
                var cueEnd = start + span * before / total;
                cueStart = Math.Max(cueStart, previousEnd);
                cueEnd = Math.Min(cueEnd, cueStart + MaxMilliseconds);
                cueEnd = Math.Max(cueEnd, cueStart + MinMilliseconds);
                cues.Add(new SubtitleCue(cueStart, cueEnd, string.Join("\n", blocks[i].Select(line => line.Text))));
                previousEnd = cueEnd;
            }
        }
        return cues;
    }

    /// <summary>SubRip: numbered cues, "00:01:02,500 --> 00:01:04,000", a blank line between; "\n" line ends, no BOM.</summary>
    public static string Srt(IReadOnlyList<SubtitleCue> cues)
    {
        var text = new StringBuilder();
        for (var i = 0; i < cues.Count; i++)
        {
            if (i > 0) text.Append('\n');
            text.Append((i + 1).ToString(CultureInfo.InvariantCulture)).Append('\n')
                .Append(Timestamp(cues[i].Start, ',')).Append(" --> ").Append(Timestamp(cues[i].End, ',')).Append('\n')
                // An arrow in the text would read as a timing line.
                .Append(cues[i].Text.Replace("-->", "->", StringComparison.Ordinal)).Append('\n');
        }
        return text.ToString();
    }

    /// <summary>WebVTT: the "WEBVTT" header, then cues "00:01:02.500 --> 00:01:04.000", a blank line before each; "\n" line ends.</summary>
    public static string Vtt(IReadOnlyList<SubtitleCue> cues)
    {
        var text = new StringBuilder("WEBVTT\n");
        foreach (var cue in cues)
        {
            text.Append('\n')
                .Append(Timestamp(cue.Start, '.')).Append(" --> ").Append(Timestamp(cue.End, '.')).Append('\n')
                // WebVTT reads "&", "<" and ">" as markup.
                .Append(cue.Text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
                            .Replace(">", "&gt;", StringComparison.Ordinal))
                .Append('\n');
        }
        return text.ToString();
    }

    /// <summary>"01:02:03,456": hours (two digits at least), minutes, seconds, then <paramref name="separator"/> and milliseconds.</summary>
    public static string Timestamp(long milliseconds, char separator)
    {
        var value = Math.Max(0, milliseconds);
        return Pad(value / 3_600_000, 2) + ":" + Pad(value / 60_000 % 60, 2) + ":" + Pad(value / 1000 % 60, 2) + separator + Pad(value % 1000, 3);
    }

    private static string Pad(long value, int width) => value.ToString(CultureInfo.InvariantCulture).PadLeft(width, '0');

    /// <summary>Seconds as whole milliseconds, halves away from zero, as macOS rounds them; 0 for a negative or non-finite one.</summary>
    private static long Milliseconds(double seconds) =>
        double.IsFinite(seconds) && seconds > 0 ? (long)Math.Round(seconds * 1000, MidpointRounding.AwayFromZero) : 0;

    /// <summary>A word, or one Chinese or Japanese character, with whether a space came before it.</summary>
    private readonly record struct Unit(string Text, int Width, bool SpaceBefore);

    /// <summary>
    /// <paramref name="text"/> cut into what a line may break between: words at spaces, and each Chinese or Japanese
    /// character (and CJK punctuation) on its own. Characters are user-perceived characters (text elements).
    /// </summary>
    private static List<Unit> Units(string text)
    {
        var units = new List<Unit>();
        var word = new StringBuilder();
        var width = 0;
        var wordSpace = false;
        var space = false;
        void Flush()
        {
            if (width > 0) units.Add(new Unit(word.ToString(), width, wordSpace));
            word.Clear();
            width = 0;
        }
        foreach (var character in Characters(text))
        {
            if (IsSpace(character))
            {
                Flush();
                space = true;
            }
            else if (BreaksAnywhere(character))
            {
                Flush();
                units.Add(new Unit(character, 1, space));
                space = false;
            }
            else
            {
                if (width == 0)
                {
                    wordSpace = space;
                    space = false;
                }
                word.Append(character);
                width++;
            }
        }
        Flush();
        return units;
    }

    /// <summary>The units in sentences: one ends after a unit that ends in . ! ? … 。！？ (closing quotes and brackets aside), which go with it.</summary>
    private static List<List<Unit>> Sentences(List<Unit> units)
    {
        var sentences = new List<List<Unit>>();
        var current = new List<Unit>();
        foreach (var unit in units)
        {
            // A closing quote or bracket after a sentence's end belongs to that sentence.
            if (current.Count == 0 && sentences.Count > 0 && AllIn(unit.Text, Closers))
            {
                sentences[^1].Add(unit);
                continue;
            }
            current.Add(unit);
            if (EndsSentence(unit.Text))
            {
                sentences.Add(current);
                current = new List<Unit>();
            }
        }
        if (current.Count > 0) sentences.Add(current);
        return sentences;
    }

    /// <summary>
    /// A sentence's lines of at most <paramref name="limit"/> characters, filled in turn, in cues of <see cref="MaxLines"/>.
    /// Punctuation on its own never starts a line: it stays at the end of the line before, past the limit.
    /// </summary>
    private static List<List<(string Text, int Width)>> Blocks(List<Unit> sentence, int limit)
    {
        var lines = new List<(string Text, int Width)>();
        var line = new StringBuilder();
        var width = 0;
        foreach (var unit in sentence)
        {
            var gap = width > 0 && unit.SpaceBefore ? 1 : 0;
            if (width > 0 && width + gap + unit.Width > limit && !AllIn(unit.Text, Hanging))
            {
                lines.Add((line.ToString(), width));
                line.Clear();
                width = 0;
                gap = 0;
            }
            if (gap > 0) line.Append(' ');
            line.Append(unit.Text);
            width += gap + unit.Width;
        }
        if (width > 0) lines.Add((line.ToString(), width));
        var blocks = new List<List<(string Text, int Width)>>();
        for (var i = 0; i < lines.Count; i += MaxLines) blocks.Add(lines.GetRange(i, Math.Min(MaxLines, lines.Count - i)));
        return blocks;
    }

    private const string Closers = "\"'”’)]}」』）》〉】";
    private const string Terminators = ".!?…。！？";
    /// <summary>What never starts a line on its own: closers, sentence ends and commas.</summary>
    private const string Hanging = Closers + Terminators + ",;:，、；：";

    private static bool EndsSentence(string unit)
    {
        var trimmed = unit.TrimEnd(Closers.ToCharArray());
        return trimmed.Length > 0 && Terminators.Contains(trimmed[^1]);
    }

    private static bool AllIn(string text, string set) => text.Length > 0 && text.All(c => set.Contains(c));

    /// <summary>More than half the text's characters (spaces aside) are Chinese, Japanese or Korean.</summary>
    private static bool IsCjk(string text)
    {
        var wide = 0;
        var all = 0;
        foreach (var character in Characters(text))
        {
            if (IsSpace(character)) continue;
            all++;
            if (IsWide(Scalar(character))) wide++;
        }
        return wide * 2 > all;
    }

    private static IEnumerable<string> Characters(string text)
    {
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext()) yield return elements.GetTextElement();
    }

    private static bool IsSpace(string character) => character.All(c => char.IsWhiteSpace(c));

    private static int Scalar(string character) => Rune.TryGetRuneAt(character, 0, out var rune) ? rune.Value : character[0];

    /// <summary>A line may break before and after it: a Chinese or Japanese character or CJK punctuation (Korean breaks at spaces).</summary>
    private static bool BreaksAnywhere(string character)
    {
        var scalar = Scalar(character);
        return IsWide(scalar) && !IsHangul(scalar);
    }

    /// <summary>A CJK ideograph, kana, hangul, CJK punctuation or a full-width form.</summary>
    private static bool IsWide(int scalar) =>
        scalar is >= 0x1100 and <= 0x11FF or >= 0x2E80 and <= 0x2FDF or >= 0x3000 and <= 0x31FF or >= 0x3400 and <= 0x4DBF
            or >= 0x4E00 and <= 0x9FFF or >= 0xAC00 and <= 0xD7AF or >= 0xF900 and <= 0xFAFF or >= 0xFF00 and <= 0xFFEF
            or >= 0x20000 and <= 0x3FFFF;

    private static bool IsHangul(int scalar) => scalar is >= 0x1100 and <= 0x11FF or >= 0x3130 and <= 0x318F or >= 0xAC00 and <= 0xD7AF;
}
