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
public sealed record SubtitleCue(long Start, long End, string Text)
{
    /// <summary>The index of the chunk it's from (WO-162: a paragraph of the timed text starts at a new chunk).</summary>
    public int Chunk { get; init; }
    /// <summary>Whether it ends a sentence (WO-162: where a long paragraph may end).</summary>
    public bool EndsSentence { get; init; }
}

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
    /// <summary>
    /// The shortest a cue shows, in milliseconds: a later one starts no earlier than its end. A cue isn't drawn out past
    /// its chunk's end by more than this (WO-159).
    /// </summary>
    public const long MinMilliseconds = 1000;
    /// <summary>The shortest a cue shows where the drift bound leaves less than <see cref="MinMilliseconds"/> (WO-159).</summary>
    public const long FloorMilliseconds = 500;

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
    /// chunk with no text, or only spaces, has none. Each chunk's cues are made in this order (WO-159):
    /// <list type="number">
    /// <item>its sentences, each cut into cues of at most <see cref="MaxLines"/> lines;</item>
    /// <item>each cue's share of the chunk's time, by characters;</item>
    /// <item>a cue whose share is under <see cref="MinMilliseconds"/> joins the next cue of the chunk (the last one, the
    /// cue before it) when their words re-flowed fit in <see cref="MaxLines"/> lines, and the shares are taken again,
    /// until no short cue can join;</item>
    /// <item>each cue starts at its share's start or the end of the cue before, whichever is later (cues never overlap),
    /// and ends at its share's end, or <see cref="MinMilliseconds"/> after it starts if that's later, but at most
    /// <see cref="MaxMilliseconds"/> after it starts;</item>
    /// <item>the drift bound: no cue ends more than <see cref="MinMilliseconds"/> after its chunk's end, less
    /// <see cref="FloorMilliseconds"/> for each cue of the chunk after it, so each of those still has its floor;</item>
    /// <item>the floor: a cue is never shorter than <see cref="FloorMilliseconds"/>. Where the bound and the floor can't
    /// both hold (a tiny chunk with long text after a full one), the floor wins.</item>
    /// </list>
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
            var blocks = new List<Block>();
            foreach (var sentence in Sentences(units)) blocks.AddRange(Blocks(sentence, limit));
            var start = Milliseconds(chunk.Start);
            var span = Math.Max(0, Milliseconds(chunk.End) - start);
            Join(blocks, start, span, limit);
            var bound = start + span + MinMilliseconds;
            var total = blocks.Sum(block => block.Weight);
            long before = 0;
            for (var i = 0; i < blocks.Count; i++)
            {
                var block = blocks[i];
                var cueStart = start + span * before / total;
                before += block.Weight;
                var shareEnd = start + span * before / total;
                cueStart = Math.Max(cueStart, previousEnd);
                var latest = bound - FloorMilliseconds * (blocks.Count - 1 - i);
                var cueEnd = Math.Max(shareEnd, cueStart + MinMilliseconds);
                cueEnd = Math.Min(Math.Min(cueEnd, cueStart + MaxMilliseconds), latest);
                cueEnd = Math.Max(cueEnd, cueStart + FloorMilliseconds);
                cues.Add(new SubtitleCue(cueStart, cueEnd, string.Join("\n", block.Lines.Select(line => line.Text)))
                {
                    Chunk = chunk.Index,
                    EndsSentence = block.EndsSentence,
                });
                previousEnd = cueEnd;
            }
        }
        return cues;
    }

    /// <summary>
    /// Joins a chunk's short cues (step 3 of <see cref="Cues"/>): the first cue whose share of <paramref name="span"/> is
    /// under <see cref="MinMilliseconds"/> and can join, joins, and the shares are taken again, until none can.
    /// </summary>
    private static void Join(List<Block> blocks, long start, long span, int limit)
    {
        var joined = true;
        while (joined)
        {
            joined = false;
            var total = blocks.Sum(block => block.Weight);
            long before = 0;
            for (var i = 0; i < blocks.Count; i++)
            {
                var shareStart = start + span * before / total;
                before += blocks[i].Weight;
                var shareEnd = start + span * before / total;
                if (shareEnd - shareStart >= MinMilliseconds) continue;
                // The next cue; the last cue joins the one before it.
                var first = i + 1 < blocks.Count ? i : i - 1;
                if (first < 0) continue;
                var units = blocks[first].Units.Concat(blocks[first + 1].Units).ToList();
                var lines = Layout(units, limit);
                if (lines.Count > MaxLines) continue;
                blocks[first] = new Block(units, lines, blocks[first + 1].EndsSentence);
                blocks.RemoveAt(first + 1);
                joined = true;
                break;
            }
        }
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

    /// <summary>The text exports with timestamps (WO-162): plain text, or Markdown.</summary>
    public enum TextFormat { Text, Markdown }

    /// <summary>"txt" or "md".</summary>
    public static string Extension(TextFormat format) => format == TextFormat.Text ? "txt" : "md";

    /// <summary>A paragraph of the timed text ends at a sentence end once it spans this many seconds (WO-162).</summary>
    public const int ParagraphSeconds = 30;

    /// <summary>
    /// The transcript as text with a timestamp before each paragraph (WO-162), from <see cref="Cues"/>. A paragraph starts
    /// at a new chunk, or after a cue that ends a sentence once the paragraph spans <see cref="ParagraphSeconds"/> or more
    /// (from its first cue's start to that cue's end). Each is "[hh:mm:ss] " (its first cue's start, cut down to the
    /// second) and its cues' text, lines and cues joined by a space (none next to a Chinese or Japanese character).
    /// <see cref="TextFormat.Text"/>: the paragraphs with a blank line between, "" with none.
    /// <see cref="TextFormat.Markdown"/>: "# <paramref name="title"/>", then each paragraph as "**[hh:mm:ss]** text" after
    /// a blank line, with <c>\ ` * _ [ ] #</c> escaped by "\". "\n" line ends, no BOM. Byte for byte as macOS'.
    /// </summary>
    public static string Timestamped(IReadOnlyList<SubtitleCue> cues, TextFormat format, string title)
    {
        var paragraphs = new List<(long Start, string Text)>();
        long start = 0;
        var text = new StringBuilder();
        var previous = "";
        var chunk = 0;
        void Close()
        {
            if (text.Length > 0) paragraphs.Add((start, text.ToString()));
            text.Clear();
        }
        foreach (var cue in cues)
        {
            if (text.Length > 0 && cue.Chunk != chunk) Close();
            if (text.Length == 0) start = cue.Start;
            foreach (var line in cue.Text.Split('\n'))
            {
                if (line.Length == 0) continue;
                if (text.Length > 0 && Spaced(previous, line)) text.Append(' ');
                text.Append(line);
                previous = line;
            }
            chunk = cue.Chunk;
            if (cue.EndsSentence && cue.End - start >= ParagraphSeconds * 1000L) Close();
        }
        Close();
        var result = new StringBuilder();
        if (format == TextFormat.Text)
        {
            for (var i = 0; i < paragraphs.Count; i++)
            {
                if (i > 0) result.Append('\n');
                result.Append('[').Append(Clock(paragraphs[i].Start)).Append("] ").Append(paragraphs[i].Text).Append('\n');
            }
            return result.ToString();
        }
        result.Append("# ").Append(EscapeMarkdown(title)).Append('\n');
        foreach (var paragraph in paragraphs)
        {
            result.Append('\n').Append("**[").Append(Clock(paragraph.Start)).Append("]** ").Append(EscapeMarkdown(paragraph.Text)).Append('\n');
        }
        return result.ToString();
    }

    /// <summary>"01:02:03": hours (two digits at least), minutes and seconds, cut down to the second.</summary>
    public static string Clock(long milliseconds)
    {
        var value = Math.Max(0, milliseconds);
        return Pad(value / 3_600_000, 2) + ":" + Pad(value / 60_000 % 60, 2) + ":" + Pad(value / 1000 % 60, 2);
    }

    /// <summary>Whether a space goes between <paramref name="before"/> and <paramref name="after"/>: not next to a Chinese or Japanese character.</summary>
    private static bool Spaced(string before, string after)
    {
        if (before.Length == 0 || after.Length == 0) return false;
        return !BreaksAnywhere(Characters(before).Last()) && !BreaksAnywhere(Characters(after).First());
    }

    /// <summary><paramref name="text"/> with Markdown's <c>\ ` * _ [ ] #</c> escaped by "\".</summary>
    public static string EscapeMarkdown(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c is '\\' or '`' or '*' or '_' or '[' or ']' or '#') result.Append('\\');
            result.Append(c);
        }
        return result.ToString();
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
    /// character (and CJK punctuation) on its own. Characters are user-perceived characters (<see cref="Graphemes"/>, as Swift counts them).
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

    /// <summary>A cue being made: its units, their lines, and whether it ends its sentence.</summary>
    private sealed record Block(List<Unit> Units, List<(string Text, int Width, int Units)> Lines, bool EndsSentence)
    {
        /// <summary>Its characters, spaces between words counted: what its share of the chunk's time goes by.</summary>
        public long Weight { get; } = Lines.Sum(line => (long)line.Width);
    }

    /// <summary>
    /// A sentence in cues of at most <see cref="MaxLines"/> of its lines (<see cref="Layout"/>); the last ends the sentence.
    /// </summary>
    private static List<Block> Blocks(List<Unit> sentence, int limit)
    {
        var lines = Layout(sentence, limit);
        var blocks = new List<Block>();
        var used = 0;
        for (var i = 0; i < lines.Count; i += MaxLines)
        {
            var count = Math.Min(MaxLines, lines.Count - i);
            var take = 0;
            for (var j = i; j < i + count; j++) take += lines[j].Units;
            blocks.Add(new Block(sentence.GetRange(used, take), lines.GetRange(i, count),
                                 i + count >= lines.Count));
            used += take;
        }
        return blocks;
    }

    /// <summary>
    /// <paramref name="units"/> in lines of at most <paramref name="limit"/> characters, filled in turn, with how many units
    /// each holds. Punctuation on its own never starts a line: it stays at the end of the line before, past the limit.
    /// </summary>
    private static List<(string Text, int Width, int Units)> Layout(List<Unit> units, int limit)
    {
        var lines = new List<(string Text, int Width, int Units)>();
        var line = new StringBuilder();
        var width = 0;
        var count = 0;
        foreach (var unit in units)
        {
            var gap = width > 0 && unit.SpaceBefore ? 1 : 0;
            if (width > 0 && width + gap + unit.Width > limit && !AllIn(unit.Text, Hanging))
            {
                lines.Add((line.ToString(), width, count));
                line.Clear();
                width = 0;
                count = 0;
                gap = 0;
            }
            if (gap > 0) line.Append(' ');
            line.Append(unit.Text);
            width += gap + unit.Width;
            count++;
        }
        if (width > 0) lines.Add((line.ToString(), width, count));
        return lines;
    }

    // Tested on a character's first scalar, so "?" with a variation selector after it (?︎) ends a sentence as "?" does,
    // the same as macOS (WO-159).
    private static readonly HashSet<int> Closers = Scalars("\"'”’)]}」』）》〉】");
    private static readonly HashSet<int> Terminators = Scalars(".!?…。！？");
    /// <summary>What never starts a line on its own: closers, sentence ends and commas.</summary>
    private static readonly HashSet<int> Hanging = [.. Closers, .. Terminators, .. Scalars(",;:，、；：")];

    private static HashSet<int> Scalars(string text) => text.EnumerateRunes().Select(rune => rune.Value).ToHashSet();

    private static bool EndsSentence(string unit)
    {
        var characters = Characters(unit).ToList();
        while (characters.Count > 0 && Closers.Contains(Scalar(characters[^1]))) characters.RemoveAt(characters.Count - 1);
        return characters.Count > 0 && Terminators.Contains(Scalar(characters[^1]));
    }

    private static bool AllIn(string text, HashSet<int> set) => text.Length > 0 && Characters(text).All(c => set.Contains(Scalar(c)));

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

    /// <summary>The text's characters as macOS counts them (<see cref="Graphemes"/>).</summary>
    private static IEnumerable<string> Characters(string text) => Graphemes.Of(text);

    private static bool IsSpace(string character) => character.All(c => char.IsWhiteSpace(c));

    private static int Scalar(string character) => Graphemes.First(character);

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
