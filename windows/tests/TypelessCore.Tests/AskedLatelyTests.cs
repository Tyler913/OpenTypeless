using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>4.0: the questions on Ask's page, the same on both platforms (testdata/asked-lately-cases.json).</summary>
public class AskedLatelyTests
{
    private static JsonArray Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata",
                                                     "asked-lately-cases.json")))!["cases"]!.AsArray();

    [Fact]
    public void QuestionsFollowSharedCases()
    {
        var cases = Cases();
        Assert.NotEmpty(cases);
        foreach (var item in cases)
        {
            var records = item!["records"]!.AsArray().Select(record => new AskedLately.Candidate(
                (string)record!["id"]!, Enum.Parse<HistoryPruning.Kind>((string)record["status"]!, ignoreCase: true),
                HistoryKinds.All.Single(kind => kind.RawValue() == (string)record["kind"]!), (string)record["question"]!,
                (string?)record["answer"], DateTimeOffset.UnixEpoch));
            var shown = AskedLately.Questions(records, (bool)item["kept"]!).Select(asked => $"{asked.Id}|{asked.Question}|{asked.Answer}");
            var expected = item["expected"]!.AsArray().Select(row => string.Join("|", row!.AsArray().Select(text => (string)text!)));
            Assert.True(expected.SequenceEqual(shown), $"{item["name"]}: {string.Join(" / ", shown)}");
        }
    }

    [Fact]
    public void ThreeExamples() => Assert.Equal(3, AskedLately.Examples.Distinct().Count());
}
