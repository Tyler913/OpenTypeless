using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-178: what a trial starts with, the same on both platforms (testdata/try-sample-cases.json).</summary>
public class TrySampleTests
{
    private static JsonArray Cases(string name, [CallerFilePath] string source = "") =>
        JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "try-sample-cases.json")))![name]!
            .AsArray();

    private static string Text(JsonNode item, string key, string times) =>
        string.Concat(Enumerable.Repeat((string)item[key]!, (int?)item[times] ?? 1));

    [Fact]
    public void TheNewestDictationThatFits()
    {
        var cases = Cases("samples");
        Assert.NotEmpty(cases);
        foreach (var item in cases)
        {
            var records = item!["records"]!.AsArray().Select(r => new TrySample.Candidate(
                Enum.Parse<HistoryPruning.Kind>((string)r!["status"]!, ignoreCase: true),
                HistoryKinds.All.Single(k => k.RawValue() == (string)r["kind"]!), Text(r, "text", "times")));
            Assert.True(Text(item, "expected", "expectedTimes") == TrySample.Text(records, "SAMPLE"), (string)item["name"]!);
        }
    }

    [Fact]
    public void ALongTextIsCut()
    {
        var cases = Cases("cuts");
        Assert.NotEmpty(cases);
        foreach (var item in cases)
        {
            Assert.Equal(Text(item!, "expected", "expectedTimes"), TrySample.Cut(Text(item!, "text", "times")));
        }
    }

    /// <summary>WO-216: what Edit selection's trial has selected.</summary>
    [Fact]
    public void ASelectionIsAsItWouldBeRead()
    {
        foreach (var item in Cases("selections"))
        {
            var expected = item!["expected"] is null ? null : Text(item, "expected", "expectedTimes");
            Assert.Equal(expected, TrySample.Selection(Text(item, "text", "times")));
        }
    }
}
