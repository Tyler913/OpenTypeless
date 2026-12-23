using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-196: the words to always get right, the same on both platforms (testdata/starred-words-cases.json).</summary>
public class StarredWordsTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    private static JsonObject Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata",
                                                     "starred-words-cases.json")))!.AsObject();

    private static List<string> Strings(JsonNode? node) => node!.AsArray().Select(n => (string)n!).ToList();

    private static List<LearnedTerm> Learned(JsonNode? node) =>
        Strings(node).Select((term, index) => new LearnedTerm { Term = term, HeardAs = ["x"], Date = Start.AddDays(index) }).ToList();

    [Fact]
    public void KeepsTheOnesTheVocabularyHolds()
    {
        var cases = Cases();
        Assert.Equal((int)cases["limit"]!, WordList.StarLimit);
        foreach (var item in cases["kept"]!.AsArray())
        {
            var stars = WordList.Stars(Strings(item!["stored"]), Strings(item["vocabulary"]));
            Assert.True(Strings(item["stars"]).SequenceEqual(stars), $"{item["name"]}: {string.Join(", ", stars)}");
        }
    }

    [Fact]
    public void StandFirstInTheList()
    {
        foreach (var item in Cases()["rows"]!.AsArray())
        {
            var rows = WordList.Rows(Strings(item!["vocabulary"]), Learned(item["learned"]), Strings(item["starred"]));
            Assert.True(Strings(item["rows"]).SequenceEqual(rows.Select(row => row.Id)), $"{item["name"]}: {string.Join(", ", rows.Select(row => row.Id))}");
            Assert.True((int)item["starredRows"]! == rows.TakeWhile(row => row.IsStarred).Count(), (string)item["name"]!);
            Assert.True((int)item["starredRows"]! == rows.Count(row => row.IsStarred), (string)item["name"]!);
        }
    }

    [Fact]
    public void ComeFirstInTheHints()
    {
        foreach (var item in Cases()["hints"]!.AsArray())
        {
            var hints = VocabularyHints.StarredFirst(Strings(item!["starred"]), Strings(item["vocabulary"]), Strings(item["terms"]));
            Assert.True(Strings(item["hints"]).SequenceEqual(hints), $"{item["name"]}: {string.Join(", ", hints)}");
        }
        // The last of a long vocabulary is among the hundred a model takes.
        var words = Enumerable.Range(1, 300).Select(number => $"Word{number}").ToList();
        Assert.DoesNotContain("Word300", VocabularyHints.Terms(words));
        Assert.Equal(["Word300", "Word1"], VocabularyHints.Terms(VocabularyHints.StarredFirst(["word300"], words, words)).Take(2));
    }

    [Fact]
    public void AStarIsPutOnAndTakenOff()
    {
        foreach (var item in Cases()["toggles"]!.AsArray())
        {
            var starred = Strings(item!["starred"]);
            var row = WordList.Rows(Strings(item["vocabulary"]), Learned(item["learned"]), starred).Single(r => r.Id == (string)item["row"]!);
            var after = WordList.Starring(row, (bool)item["on"]!, starred);
            if (item["after"] is null) Assert.True(after is null, (string)item["name"]!);
            else Assert.True(after is not null && Strings(item["after"]).SequenceEqual(after), (string)item["name"]!);
        }
    }

    [Fact]
    public void AWordMovesAndTheListStaysAsItIs()
    {
        var cases = Cases()["places"]!.AsArray();
        Assert.True(cases.Count >= 6);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var starred = Strings(item["starred"]);
            List<WordList.Row> Rows(List<string> stars) => WordList.Rows(Strings(item["vocabulary"]), Learned(item["learned"]), stars);
            var before = Rows(starred);
            var place = before.FindIndex(row => row.Id == (string)item["row"]!);
            Assert.True(WordList.CanStar(before[place], starred.Count < WordList.StarLimit), name);
            var stars = WordList.Starring(before[place], (bool)item["on"]!, starred);
            Assert.NotNull(stars);
            var after = Rows(stars);
            Assert.True(Strings(item["rows"]).SequenceEqual(after.Select(row => row.Id)), $"{name}: {string.Join(", ", after.Select(row => row.Id))}");
            Assert.True((string?)item["star"] == WordList.StarAt(place, after, stars.Count < WordList.StarLimit)?.Id, name);
            // One word goes elsewhere, and the others keep their order.
            Assert.True(before.Where(row => row.Id != before[place].Id).Select(row => row.Id)
                .SequenceEqual(after.Where(row => row.Id != before[place].Id).Select(row => row.Id)), name);
        }
        Assert.Null(WordList.StarAt(3, [], true));
    }

    [Fact]
    public void GoesWithItsWordAndComesBackWithUndo()
    {
        foreach (var item in Cases()["removals"]!.AsArray())
        {
            var name = (string)item!["name"]!;
            var words = new WordList.Words(Strings(item["vocabulary"]), Learned(item["learned"]), []) { Starred = Strings(item["starred"]) };
            var row = WordList.Rows(words.Vocabulary, words.Learned, words.Starred).Single(r => r.Id == (string)item["remove"]!);
            var removal = WordList.Remove(row, words, Start);
            Assert.NotNull(removal);
            Assert.True(Strings(item["after"]).SequenceEqual(words.Starred), name);
            words.Starred.AddRange(Strings(item["starredMeanwhile"]));
            WordList.Restore(removal, words, Start.AddSeconds((double)item["elapsed"]!));
            Assert.True(Strings(item["restored"]).SequenceEqual(words.Starred), $"{name}: {string.Join(", ", words.Starred)}");
        }
    }
}
