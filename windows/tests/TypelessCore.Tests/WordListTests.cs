using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-179: Words' one list, its search and its ✕, the same on both platforms (testdata/word-list-cases.json).</summary>
public class WordListTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    private static JsonObject Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata",
                                                     "word-list-cases.json")))!.AsObject();

    private static List<string> Strings(JsonNode? node) => node!.AsArray().Select(n => (string)n!).ToList();

    /// <summary>The learned words, a day apart, oldest first.</summary>
    private static List<LearnedTerm> Learned(JsonNode? node) => node!.AsArray().Select((n, index) => new LearnedTerm
    {
        Term = (string)n!["term"]!, HeardAs = Strings(n["heardAs"]), Date = Start.AddDays(index),
    }).ToList();

    [Fact]
    public void RowsAndCounts()
    {
        var cases = Cases();
        Assert.Equal(WordList.SegmentsFrom, (int)cases["segmentsFrom"]!);
        foreach (var item in cases["lists"]!.AsArray())
        {
            var name = (string)item!["name"]!;
            var rows = WordList.Rows(Strings(item["vocabulary"]), Learned(item["learned"]));
            var expected = item["rows"]!.AsArray().Select(row =>
                ((string)row!["term"]!, (string?)row["replaces"], (bool?)row["learned"] ?? false, (bool?)row["missing"] ?? false)).ToList();
            Assert.True(expected.SequenceEqual(rows.Select(row => (row.Term, row.Replaces, row.Learned != null, row.IsMissing))),
                        $"{name}: {string.Join(", ", rows)}");
            Assert.True(rows.Select(row => row.Id).Distinct().Count() == rows.Count, name);
            var counts = item["counts"]!;
            Assert.True((int)counts["all"]! == rows.Count(row => WordFilter.All.Keeps(row)), name);
            Assert.True((int)counts["learned"]! == rows.Count(row => WordFilter.Learned.Keeps(row)), name);
            Assert.True((int)counts["replacements"]! == rows.Count(row => WordFilter.Replacements.Keeps(row)), name);
            // The line under the list says the same number as All, and how many aren't in use.
            Assert.True(((int)counts["all"]!, (int)counts["notInUse"]!) == WordList.Count(rows), name);
        }
    }

    [Fact]
    public void Searches()
    {
        var cases = Cases();
        var rows = WordList.Rows(Strings(cases["searchList"]!["vocabulary"]), Learned(cases["searchList"]!["learned"]));
        foreach (var item in cases["searches"]!.AsArray())
        {
            var filter = Enum.Parse<WordFilter>((string)item!["filter"]!, ignoreCase: true);
            var shown = WordList.Shown(rows, filter, (string)item["query"]!);
            Assert.Equal(Strings(item["terms"]).Order(StringComparer.Ordinal), shown.Select(row => row.Term).Order(StringComparer.Ordinal));
            // In the list's order.
            Assert.Equal(rows.Where(shown.Contains), shown);
        }
    }

    [Fact]
    public void RemoveClearsBothPlacesAndUndoRestoresBoth()
    {
        foreach (var item in Cases()["removals"]!.AsArray())
        {
            var name = (string)item!["name"]!;
            WordList.Words Before() => new(Strings(item["vocabulary"]),
                Strings(item["learned"]).Select(term => new LearnedTerm { Term = term, HeardAs = ["x"], Date = Start }).ToList(),
                Strings(item["forgotten"]));
            var words = Before();
            var row = WordList.Rows(words.Vocabulary, words.Learned).Single(r => r.Id == (string)item["remove"]!);
            var removal = WordList.Remove(row, words, Start);
            Assert.NotNull(removal);
            var after = item["after"]!;
            void IsAfter(WordList.Words actual)
            {
                Assert.True(Strings(after["vocabulary"]).SequenceEqual(actual.Vocabulary), name);
                Assert.True(Strings(after["learned"]).SequenceEqual(actual.Learned.Select(term => term.Term)), name);
                Assert.True(Strings(after["forgotten"]).SequenceEqual(actual.Forgotten.Order(StringComparer.Ordinal)), name);
            }
            IsAfter(words);
            // Pressed again, there is nothing left to remove.
            Assert.Null(WordList.Remove(row, new WordList.Words([.. words.Vocabulary], [.. words.Learned], [.. words.Forgotten]), Start));

            var restored = WordList.Restore(removal, words, Start.AddSeconds((double)item["elapsed"]!));
            if ((bool?)item["runOut"] ?? false)
            {
                Assert.False(restored, name);
                IsAfter(words);
                continue;
            }
            Assert.True(restored, name);
            var before = Before();
            Assert.True(before.Vocabulary.SequenceEqual(words.Vocabulary), name);
            Assert.True(before.Learned.Select(term => term.Term).SequenceEqual(words.Learned.Select(term => term.Term)), name);
            Assert.True(before.Forgotten.SequenceEqual(words.Forgotten.Order(StringComparer.Ordinal)), name);
            // A second Undo has nothing to bring back.
            Assert.False(WordList.Restore(removal, words, Start), name);
        }
    }

    [Fact]
    public void Learns()
    {
        foreach (var item in Cases()["learning"]!.AsArray())
        {
            var name = (string)item!["name"]!;
            var words = new WordList.Words(Strings(item["vocabulary"]),
                Strings(item["learned"]).Select(term => new LearnedTerm { Term = term, HeardAs = ["x"], Date = Start }).ToList(),
                Strings(item["forgotten"]));
            var corrections = item["corrections"]!.AsArray().Select(pair => new Correction((string)pair![0]!, (string)pair[1]!)).ToList();
            var added = WordList.Learn(corrections, words, Start);
            var after = item["after"]!;
            Assert.True(Strings(after["vocabulary"]).SequenceEqual(words.Vocabulary), name);
            Assert.True(Strings(after["learned"]).SequenceEqual(words.Learned.Select(term => term.Term)), name);
            Assert.True(Strings(after["forgotten"]).SequenceEqual(words.Forgotten), name);
            Assert.True(Strings(item["added"]).SequenceEqual(added), name);
            // Every misheard form is kept, but not one of a word that stays forgotten.
            var heard = words.Learned.SelectMany(term => term.HeardAs).ToList();
            foreach (var correction in corrections)
                Assert.True(heard.Contains(correction.Heard) != words.Forgotten.Contains(correction.Corrected.Trim().ToLowerInvariant()), name);
        }
    }

    /// <summary>A stored learned word reads as before the type moved here.</summary>
    [Fact]
    public void LearnedTermsAreStoredAsBefore()
    {
        var stored = """[{"term":"Bun","heardAs":["bum"],"date":"2026-12-10T09:00:00+00:00"}]""";
        var terms = System.Text.Json.JsonSerializer.Deserialize<List<LearnedTerm>>(stored)!;
        Assert.Equal("Bun", terms.Single().Term);
        Assert.Equal(["bum"], terms.Single().HeardAs);
        Assert.Equal(Start, terms.Single().Date);
        Assert.Equal(stored, System.Text.Json.JsonSerializer.Serialize(terms, new System.Text.Json.JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }));
    }
}
