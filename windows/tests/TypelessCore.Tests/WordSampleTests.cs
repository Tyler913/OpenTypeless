using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>Words' stage (WO-218); the same cases on macOS.</summary>
public class WordSampleTests : EnglishUi
{
    /// <summary>testdata/word-sample-cases.json, shared with the macOS tests.</summary>
    private static JsonNode Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "word-sample-cases.json")))!;

    private static List<string> Strings(JsonNode? node) => node!.AsArray().Select(n => (string)n!).ToList();

    private static string Written(IEnumerable<WordSample.Run> runs) => string.Concat(runs.Select(run => run.IsWord ? $"[{run.Text}]" : run.Text));

    [Fact]
    public void TheStageShowsWhatTheListPutsRight()
    {
        foreach (var item in Cases()["samples"]!.AsArray())
        {
            var name = (string)item!["name"]!;
            var learned = item["learned"]!.AsArray().Select(n => new LearnedTerm
            {
                Term = (string)n!["term"]!, HeardAs = Strings(n["heardAs"]), Date = DateTimeOffset.UnixEpoch,
            }).ToList();
            var sample = WordSample.Of(WordList.Rows(Strings(item["vocabulary"]), learned));
            if (item["said"] is { } said)
            {
                Assert.True((string)said! == sample.Said, $"{name}: {sample.Said}");
                Assert.True((string)item["got"]! == Written(sample.Got), $"{name}: {Written(sample.Got)}");
                if (item["line"] is { } line) Assert.True((string)line! == sample.Line, $"{name}: {sample.Line}");
            }
            else
            {
                Assert.True(WordSample.Example.Said == sample.Said, name);
                Assert.True(new[] { "Claude", "GitHub" }.SequenceEqual(sample.Got.Where(run => run.IsWord).Select(run => run.Text)), name);
            }
        }
    }

    [Fact]
    public void ATextIsCutIntoItsRuns()
    {
        foreach (var item in Cases()["marked"]!.AsArray())
        {
            Assert.Equal((string)item!["got"]!, Written(WordSample.Marked((string)item["text"]!, Strings(item["words"]))));
        }
    }
}
