using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

public class ActivitySummaryTests
{
    /// <summary>testdata/activity-summary-cases.json, shared with the macOS tests so both apps say the same.</summary>
    private static JsonArray Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "activity-summary-cases.json")))!
            ["cases"]!.AsArray();

    [Fact]
    public void SharedCases()
    {
        var cases = Cases();
        Assert.True(cases.Count >= 6);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var start = DateOnly.ParseExact((string)item["start"]!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var dictations = item["dictations"]!.AsArray().Select(n => (int)n!).ToArray();
            var futureFrom = dictations.Length - (int)item["future"]!;
            var columns = new List<HeatmapCell[]>();
            for (var week = 0; week < dictations.Length; week += 7)
            {
                columns.Add(Enumerable.Range(week, 7)
                    .Select(i => new HeatmapCell(start.AddDays(i), dictations[i] * 10, dictations[i], 0, i >= futureFrom))
                    .ToArray());
            }
            var summary = ActivitySummary.Of(columns);
            var expected = new ActivitySummary((int)item["weeks"]!, (int)item["total"]!, (int)item["days"]!, (int?)item["busiest"]);
            Assert.True(expected == summary, $"{name}: got {summary}");
        }
    }
}
