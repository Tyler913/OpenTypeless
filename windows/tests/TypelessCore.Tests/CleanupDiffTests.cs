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

    private static string Repeated(JsonNode item, string key) =>
        string.Concat(Enumerable.Repeat((string)item[key]!, item["repeat"] is { } repeat ? (int)repeat : 1));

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
        Assert.True(cases.Count >= 16);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var raw = Repeated(item, "raw");
            var cleaned = Repeated(item, "cleaned");
            var segments = Diff(raw, cleaned);
            if (item["segments"] is not JsonArray expected)
            {
                Assert.True(segments == null, $"{name}: expected too long to compare");
                continue;
            }
            Assert.True(segments != null, $"{name}: expected a comparison");
            var actual = segments.Select(s => $"{Name(s.Kind)}:{s.Text}").ToArray();
            var wanted = expected.Select(n => $"{(string)n![0]!}:{(string)n[1]!}").ToArray();
            Assert.True(wanted.SequenceEqual(actual, StringComparer.Ordinal),
                        $"{name}: expected [{string.Join(" | ", wanted)}], got [{string.Join(" | ", actual)}]");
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
        // 1,400 tokens a side, all different but the spaces: 1,399 × 1,399 cells, just under the cap.
        var under = Diff(string.Concat(Enumerable.Repeat("one two ", 350)), string.Concat(Enumerable.Repeat("uno dos ", 350)));
        Assert.NotNull(under);
        Assert.Equal((700, 700), Summary(under));
        Assert.Null(Diff(string.Concat(Enumerable.Repeat("one two ", 400)), string.Concat(Enumerable.Repeat("uno dos ", 400))));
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

    /// <summary>The same words in a different order each time, like dictation, not a repeating pattern.</summary>
    private static string[] LongText(int count)
    {
        string[] words = ["the", "quick", "brown", "fox", "jumps", "over", "a", "lazy", "dog", "while", "we", "talk",
                          "about", "shipping", "the", "next", "release", "on", "time"];
        return Enumerable.Range(0, count).Select(i => words[(i * 7 + i / 3) % words.Length]).ToArray();
    }

    /// <summary>
    /// History compares a dictation off the UI thread when it's selected. Two 1,500-word texts with 10 % of the words
    /// changed: in one passage (compared), and spread through the whole text (over the cap, so the answer is "too long",
    /// found without building the table); and the most the cap lets through, two 700-word texts with every tenth word
    /// changed (about 1,960,000 cells).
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
        result = [];
        Performance.Measure("What clean-up changed: 1,500 words, 10 % changed throughout", budget: 150,
            () => result = Diff(string.Join(" ", words), string.Join(" ", spread)));
        Assert.Null(result);

        var short1 = LongText(700);
        var short2 = (string[])short1.Clone();
        for (var i = 0; i < short2.Length; i += 10) short2[i] = "changed" + i;
        Performance.Measure("What clean-up changed: 700 words, 10 % changed throughout (the cap)", budget: 150,
            () => result = Diff(string.Join(" ", short1), string.Join(" ", short2)));
        Assert.NotNull(result);
        Assert.Equal((70, 70), Summary(result));
    }
}
