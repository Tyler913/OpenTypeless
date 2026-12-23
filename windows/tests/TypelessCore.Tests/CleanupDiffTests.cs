using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using static TypelessCore.CleanupDiff;

namespace TypelessCore.Tests;

public class CleanupDiffTests
{
    /// <summary>testdata/cleanup-diff-cases.json, shared with the macOS tests so both apps show the same changes.</summary>
    private static JsonArray Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "cleanup-diff-cases.json")))!
            ["cases"]!.AsArray();

    private static JsonArray SpokenCases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "cleanup-diff-cases.json")))!
            ["spoken"]!.AsArray();

    private static JsonArray StruckCases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "cleanup-diff-cases.json")))!
            ["struck"]!.AsArray();

    private static string Alphabet([CallerFilePath] string source = "") =>
        (string)JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "cleanup-diff-cases.json")))!
            ["alphabet"]!;

    private static string Repeated(JsonNode item, string key) =>
        string.Concat(Enumerable.Repeat((string)item[key]!, item["repeat"] is { } repeat ? (int)repeat : 1));

    /// <summary>The texts of a case: given (and repeated), or built from its "generate" (the fixture's _generateComment).</summary>
    private static (string Raw, string Cleaned) Texts(JsonNode item, string alphabet)
    {
        if (item["generate"] is not JsonObject spec) return (Repeated(item, "raw"), Repeated(item, "cleaned"));
        return Generate((uint)spec["seed"]!, (int)spec["length"]!, (int)spec["delete"]!, (int)spec["replace"]!,
                        (int)spec["insert"]!, alphabet);
    }

    /// <summary>A transcript of <paramref name="length"/> picked characters and its clean-up, as the macOS tests build it.</summary>
    internal static (string Raw, string Cleaned) Generate(uint seed, int length, int delete, int replace, int insert, string alphabet)
    {
        var letters = alphabet.EnumerateRunes().ToArray();
        var state = seed;
        uint Next()
        {
            state = unchecked(state * 1664525u + 1013904223u);
            return state >> 8;
        }
        Rune Pick() => letters[(int)(Next() % (uint)letters.Length)];
        var raw = new List<Rune>(length);
        for (var i = 0; i < length; i++) raw.Add(Pick());
        var cleaned = new StringBuilder();
        foreach (var letter in raw)
        {
            // Left out below delete, replaced below delete + replace, kept otherwise.
            var draw = Next() % 100;
            if (draw >= delete) cleaned.Append((draw < delete + replace ? Pick() : letter).ToString());
            if (Next() % 100 < insert) cleaned.Append(Pick().ToString());
        }
        return (string.Concat(raw.Select(r => r.ToString())), cleaned.ToString());
    }

    /// <summary>FNV-1a 64 of the segments, one step per 32-bit value: the kind, each scalar, then 0xFFFFFFFF.</summary>
    internal static string Checksum(IEnumerable<Segment> segments)
    {
        var hash = 0xcbf29ce484222325UL;
        void Step(uint value) => hash = unchecked((hash ^ value) * 0x100000001b3UL);
        foreach (var segment in segments)
        {
            Step(segment.Kind switch { Kind.Same => 0u, Kind.Removed => 1u, _ => 2u });
            foreach (var scalar in segment.Text.EnumerateRunes()) Step((uint)scalar.Value);
            Step(0xFFFFFFFFu);
        }
        return hash.ToString("x16");
    }

    private static string Name(Kind kind) => kind switch
    {
        Kind.Same => "same",
        Kind.Removed => "removed",
        _ => "added",
    };

    [Fact]
    public void SharedCases()
    {
        var cases = Cases();
        var alphabet = Alphabet();
        Assert.True(cases.Count >= 16);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var (raw, cleaned) = Texts(item, alphabet);
            var segments = Diff(raw, cleaned);
            if (item["checksum"] is { } checksum)
            {
                // A long case: how many segments and their checksum, as the macOS suite finds them.
                Assert.True(segments != null, $"{name}: expected a comparison");
                Assert.True((int)item["segmentCount"]! == segments.Count, $"{name}: {segments.Count} segments");
                Assert.True((string)checksum! == Checksum(segments), $"{name}: checksum {Checksum(segments)}");
            }
            else if (item["segments"] is not JsonArray expected)
            {
                Assert.True(segments == null, $"{name}: expected too long to compare");
                continue;
            }
            else
            {
                Assert.True(segments != null, $"{name}: expected a comparison");
                var actual = segments.Select(s => $"{Name(s.Kind)}:{s.Text}").ToArray();
                var wanted = expected.Select(n => $"{(string)n![0]!}:{(string)n[1]!}").ToArray();
                Assert.True(wanted.SequenceEqual(actual, StringComparer.Ordinal),
                            $"{name}: expected [{string.Join(" | ", wanted)}], got [{string.Join(" | ", actual)}]");
            }
            var (removed, added) = Summary(segments);
            Assert.True((int)item["removedWords"]! == removed, $"{name}: removed {removed} words");
            Assert.True((int)item["addedWords"]! == added, $"{name}: added {added} words");
            AssertProperties(name, raw, cleaned, segments);
        }
    }

    /// <summary>
    /// What isn't removed is the cleaned-up text exactly, what isn't added is the transcript but for whitespace, and the
    /// segments are tidy: none empty, no two neighbours of one kind, no change that is only whitespace.
    /// </summary>
    private static void AssertProperties(string name, string raw, string cleaned, List<Segment> segments)
    {
        var shown = string.Concat(segments.Where(s => s.Kind != Kind.Removed).Select(s => s.Text));
        Assert.True(string.Equals(cleaned, shown, StringComparison.Ordinal), $"{name}: the cleaned-up text isn't kept: “{shown}”");
        var spoken = string.Concat(segments.Where(s => s.Kind != Kind.Added).Select(s => s.Text));
        Assert.True(string.Equals(WithoutWhitespace(raw), WithoutWhitespace(spoken), StringComparison.Ordinal),
                    $"{name}: the transcript isn't kept: “{spoken}”");
        for (var i = 0; i < segments.Count; i++)
        {
            Assert.True(segments[i].Text.Length > 0, $"{name}: an empty segment");
            if (i > 0) Assert.True(segments[i - 1].Kind != segments[i].Kind, $"{name}: two {segments[i].Kind} segments in a row");
            if (segments[i].Kind != Kind.Same)
            {
                Assert.False(segments[i].Text.EnumerateRunes().All(Rune.IsWhiteSpace), $"{name}: a change of whitespace alone");
            }
        }
    }

    private static string WithoutWhitespace(string text) =>
        string.Concat(text.EnumerateRunes().Where(r => !Rune.IsWhiteSpace(r)).Select(r => r.ToString()));

    /// <summary>testdata/cleanup-diff-cases.json "spoken": the Changes view's accessible name, compared ordinally.</summary>
    [Fact]
    public void SpokenSummaries()
    {
        var cases = SpokenCases();
        Assert.True(cases.Count >= 8);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var labels = item["labels"] is JsonArray given
                ? given.Select(n => (string)n!).ToArray()
                : new[] { "Removed: {0}.", "Added: {0}.", ", " };
            var segments = Diff((string)item["raw"]!, (string)item["cleaned"]!);
            Assert.True(segments != null, $"{name}: expected a comparison");
            var spoken = SpokenSummary(segments, list => labels[0].Replace("{0}", list), list => labels[1].Replace("{0}", list), labels[2]);
            Assert.True(string.Equals((string)item["spoken"]!, spoken, StringComparison.Ordinal), $"{name}: got “{spoken}”");
        }
    }

    [Fact]
    public void SpokenWordsJoinChineseRuns()
    {
        Assert.Equal(["Um", "那个嗯", "so", "就是"], CleanupDiff.SpokenWords("Um, 那个嗯 so，就是"));
        Assert.Equal(3, CleanupDiff.SpokenWords("我们 toggle 吧").Count);
        Assert.Empty(CleanupDiff.SpokenWords(" ,. "));
    }

    [Fact]
    public void TokensFollowWordsCharactersAndSpaces()
    {
        Assert.Equal(["don't", " ", "e-mail", " ", "it’s", " ", "-", "x", "-", "\n\n"], CleanupDiff.Tokens("don't e-mail it’s -x-\n\n"));
        // Chinese characters and kana one by one; Latin words inside Chinese stay whole.
        Assert.Equal(["我", "想", "加", " ", "toggle", "，", "ふ", "ー", "ん"], CleanupDiff.Tokens("我想加 toggle，ふーん"));
        // A decomposed accent stays in its word; an emoji is a token of its own, scalar by scalar.
        Assert.Equal(["café", " ", "\U0001F44D", "\U0001F3FD"], CleanupDiff.Tokens("café \U0001F44D\U0001F3FD"));
        Assert.Equal(["3", ".", "5", "%"], CleanupDiff.Tokens("3.5%"));
        Assert.Empty(CleanupDiff.Tokens(""));
    }

    [Fact]
    public void LongDictationsAreComparedUpToTheCap()
    {
        // 1,400 tokens a side, all different but the spaces: 1,399 × 1,399 cells, just under the whole table.
        var under = Diff(string.Concat(Enumerable.Repeat("one two ", 350)), string.Concat(Enumerable.Repeat("uno dos ", 350)));
        Assert.NotNull(under);
        Assert.Equal((700, 700), Summary(under));
        // Past the whole table it's compared in parts; past the cap (23,999 × 23,999 cells) it's too long.
        var parts = Diff(string.Concat(Enumerable.Repeat("one two ", 400)), string.Concat(Enumerable.Repeat("uno dos ", 400)));
        Assert.NotNull(parts);
        Assert.Equal((800, 800), Summary(parts));
        Assert.Null(Diff(string.Concat(Enumerable.Repeat("one two ", 6000)), string.Concat(Enumerable.Repeat("uno dos ", 6000))));
        // A fix in the middle of a very long dictation: the shared start and end aren't in the table.
        var words = LongText(3000);
        var fixedWords = (string[])words.Clone();
        fixedWords[1500] = "Typeless";
        var fix = Diff(string.Join(" ", words), string.Join(" ", fixedWords));
        Assert.NotNull(fix);
        Assert.Equal([new Segment(Kind.Removed, words[1500]), new Segment(Kind.Added, "Typeless")],
                     fix.Where(s => s.Kind != Kind.Same).ToArray());
        Assert.Equal((1, 1), Summary(fix));
    }

    /// <summary>
    /// Compared in parts (split down to tables of a few cells), the changes are still a longest common subsequence: as
    /// many unchanged tokens as the whole table finds, and the texts kept, for words, spaces, Chinese and punctuation.
    /// </summary>
    [Fact]
    public void PartsKeepAsMuchAsTheWholeTable()
    {
        string[] pieces = ["we", "so", "um", "ship", " ", "  ", "\n", "的", "那", "个", "，", "。", ",", ".", "So", "it"];
        var state = 12345u;
        int Next(int below)
        {
            state = unchecked(state * 1664525u + 1013904223u);
            return (int)((state >> 8) % (uint)below);
        }
        string Text(int count) => string.Concat(Enumerable.Range(0, count).Select(_ => pieces[Next(pieces.Length)]));
        for (var round = 0; round < 300; round++)
        {
            var raw = Text(Next(60));
            var cleaned = Next(3) == 0 ? Text(Next(60)) : string.Concat(raw.Select(c => Next(5) == 0 ? pieces[Next(pieces.Length)] : c.ToString()));
            var whole = Diff(raw, cleaned, false, long.MaxValue)!;
            foreach (var tableCells in new long[] { 0, 1, 7, 40 })
            {
                var split = Diff(raw, cleaned, false, tableCells);
                Assert.NotNull(split);
                Assert.Equal(Kept(whole), Kept(split));
                AssertProperties($"round {round}, tables of {tableCells}", raw, cleaned, split);
            }
            // Within the whole table the comparison is the whole table's, as it always was.
            Assert.Equal(whole, Diff(raw, cleaned));
        }
    }

    /// <summary>How many tokens a comparison keeps unchanged (whitespace runs count as one each).</summary>
    private static int Kept(List<Segment> segments) =>
        segments.Where(s => s.Kind == Kind.Same).Sum(s => CleanupDiff.Tokens(s.Text).Count);

    /// <summary>
    /// The owner dictates thousands of characters: two 10,000-character Chinese texts that differ throughout
    /// (100,000,000 cells, compared in parts) still compare, in a few seconds at most even in a debug build. Lenient:
    /// the real budget is in the performance suite.
    /// </summary>
    [Fact]
    [Trait("Category", "Timing")] // a wall-clock limit: run without coverage (WO-129)
    public void LongTextsPastTheTableCompare()
    {
        // 4,000 × 4,000 cells, past the table: a Debug build on a busy CI runner, so the limit is generous. The 10,000
        // character budget is an opt-in performance test (OPENTYPELESS_PERF).
        var (raw, cleaned) = Generate(10, 4_000, 0, 100, 0, Alphabet());
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var segments = Diff(raw, cleaned);
        watch.Stop();
        Assert.NotNull(segments);
        AssertProperties("4,000 characters", raw, cleaned, segments);
        // 10 s: it catches a diff that blows up (the full table would take minutes). 0.24 s here; 3.18.0's en-US run took
        // 10.6 s only because Coverlet had instrumented every line, so this runs without coverage (WO-129, Timing).
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"took {watch.Elapsed.TotalMilliseconds:F0} ms");
    }

    [Fact]
    public void SummaryLeavesOutCapitalsAndAccentEncoding()
    {
        Assert.Equal((0, 0), Summary([new Segment(Kind.Removed, "hello"), new Segment(Kind.Added, "Hello")]));
        Assert.Equal((0, 0), Summary([new Segment(Kind.Removed, "Café"), new Segment(Kind.Added, "café")]));
        // Only within one change: a word removed here and added further on is two changes.
        Assert.Equal((1, 1), Summary([new Segment(Kind.Removed, "so"), new Segment(Kind.Same, " we "), new Segment(Kind.Added, "So")]));
        Assert.Equal((1, 1), Summary([new Segment(Kind.Removed, "um see"), new Segment(Kind.Added, "See you")]));
        Assert.Equal((3, 0), Summary([new Segment(Kind.Removed, "那个嗯")]));
        Assert.Equal((0, 0), Summary([]));
        Assert.False(HasChanges(Diff("red , green", "red, green")!));
        Assert.True(HasChanges(Diff("hello", "Hello")!));
    }

    /// <summary>A strike covers the words, not the spaces round them (round 13a: "~~um so ~~I").</summary>
    [Fact]
    public void StrikePartsLeaveTheEdgeSpacesUnstruck()
    {
        Assert.Equal(("", "um so", " "), StrikeParts("um so "));
        Assert.Equal((" ", ", uh,", ""), StrikeParts(" , uh,"));
        Assert.Equal(("\n", "嗯", "  "), StrikeParts("\n嗯  "));
        Assert.Equal(("", "like", ""), StrikeParts("like"));
        Assert.Equal((" ", "", ""), StrikeParts(" "));
        Assert.Equal(("", "", ""), StrikeParts(""));
        // The pieces put back together are the run, and the diff's own segments don't change.
        var segments = Diff("um so I think we should, uh, ship it Friday", "So I think we should ship it Friday.", ignoringCase: true)!;
        foreach (var segment in segments)
        {
            var (lead, body, trail) = StrikeParts(segment.Text);
            Assert.Equal(segment.Text, lead + body + trail);
        }
    }

    /// <summary>The strength samples: "so" → "So" is the same word, shown with the cleaned-up capital, not a strike and a re-add.</summary>
    [Fact]
    public void IgnoringCaseKeepsACapitalisedWord()
    {
        var segments = Diff("um so I think we should, uh, ship it Friday", "So I think we should ship it Friday.", ignoringCase: true)!;
        Assert.Equal(["Removed:um ", "Same:So I think we should", "Removed:,", "Same: ", "Removed:uh, ", "Same:ship it Friday", "Added:."],
            segments.Select(s => $"{s.Kind}:{s.Text}").ToList());
        var german = Diff("ähm, also ich denke, wir sollten, äh, Freitag releasen", "Ich denke, wir sollten Freitag releasen.", ignoringCase: true)!;
        Assert.Equal("Removed:ähm, also ", $"{german[0].Kind}:{german[0].Text}");
        Assert.StartsWith("Ich denke", german[1].Text, StringComparison.Ordinal);
        // Without it a capital is a change, as History shows it.
        Assert.Equal(Kind.Removed, Diff("so we", "So we")![0].Kind);
    }

    /// <summary>WO-180: what was said with the dropped words struck, for Style's Before line (shared with the macOS tests).</summary>
    [Fact]
    public void StruckRunsFollowSharedCases()
    {
        var cases = StruckCases();
        Assert.True(cases.Count >= 5);
        foreach (var node in cases)
        {
            var raw = (string)node!["raw"]!;
            var expected = node["runs"]!.AsArray().Select(run => ((string)run![0]!, (bool)run[1]!)).ToList();
            var actual = StruckRuns(raw, (string)node["cleaned"]!);
            Assert.Equal(expected, actual);
            Assert.Equal(raw, string.Concat(actual.Select(run => run.Text)));
        }
    }

    /// <summary>The same words in a different order each time, like dictation, not a repeating pattern.</summary>
    private static string[] LongText(int count)
    {
        string[] words = ["the", "quick", "brown", "fox", "jumps", "over", "a", "lazy", "dog", "while", "we", "talk",
                          "about", "shipping", "the", "next", "release", "on", "time"];
        return Enumerable.Range(0, count).Select(i => words[(i * 7 + i / 3) % words.Length]).ToArray();
    }

    /// <summary>
    /// History compares a dictation off the UI thread when it's selected. Two 1,500-word texts with 10 % of the words
    /// changed: in one passage, and spread through the whole text (past the whole table, so compared in parts); the
    /// most the whole table takes, two 700-word texts with every tenth word changed (about 1,960,000 cells); and two
    /// 10,000-character Chinese texts that differ throughout (100,000,000 cells, in parts).
    /// </summary>
    [PerformanceFact]
    public void ComparingLongDictations()
    {
        var words = LongText(1500);
        var passage = (string[])words.Clone();
        for (var i = 700; i < 850; i++) passage[i] = "changed" + i;
        List<Segment>? result = null;
        Performance.Measure("What clean-up changed: 1,500 words, 10 % changed in one passage", budget: 150,
            () => result = Diff(string.Join(" ", words), string.Join(" ", passage)));
        Assert.NotNull(result);

        var spread = (string[])words.Clone();
        for (var i = 0; i < spread.Length; i += 10) spread[i] = "changed" + i;
        result = null;
        Performance.Measure("What clean-up changed: 1,500 words, 10 % changed throughout", budget: 150,
            () => result = Diff(string.Join(" ", words), string.Join(" ", spread)));
        Assert.NotNull(result);
        Assert.Equal((150, 150), Summary(result));

        var short1 = LongText(700);
        var short2 = (string[])short1.Clone();
        for (var i = 0; i < short2.Length; i += 10) short2[i] = "changed" + i;
        Performance.Measure("What clean-up changed: 700 words, 10 % changed throughout (the whole table)", budget: 150,
            () => result = Diff(string.Join(" ", short1), string.Join(" ", short2)));
        Assert.NotNull(result);
        Assert.Equal((70, 70), Summary(result));

        var (raw, cleaned) = Generate(10, 10_000, 0, 100, 0, Alphabet());
        Performance.Measure("What clean-up changed: 10,000 Chinese characters, different throughout", budget: 1000,
            () => result = Diff(raw, cleaned));
        Assert.NotNull(result);
    }
}
