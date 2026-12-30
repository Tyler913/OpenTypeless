using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>Home's layout (WO-218); the same cases on macOS.</summary>
public class HomeLayoutTests
{
    /// <summary>testdata/home-page-cases.json, shared with the macOS tests.</summary>
    private static JsonNode Cases([CallerFilePath] string source = "")
    {
        var path = Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "home-page-cases.json");
        return JsonNode.Parse(File.ReadAllText(path))!;
    }

    [Fact]
    public void RecentStandsBesideActivityWhereThereIsRoom()
    {
        foreach (var item in Cases()["columns"]!.AsArray())
        {
            Assert.Equal(new HomeLayout.Columns((double)item!["recent"]!, (double)item["activity"]!, (bool)item["sideBySide"]!),
                HomeLayout.ColumnsFor((double)item["width"]!));
        }
    }

    [Fact]
    public void TheBarsAndTheTimeSavedCountTheSameDays()
    {
        Assert.Equal((int)Cases()["trend"]!["days"]!, HomeLayout.TrendDays);
    }

    [Fact]
    public void TheHoldLineHasOneSpaceBesideTheKey()
    {
        foreach (var item in Cases()["holdLine"]!.AsArray())
        {
            var keys = item!["keys"]!.AsArray().Select(k => (string)k!).ToList();
            var (lead, key, tail) = HoldLine.Parts((string)item["lead"]!, keys, (string)item["tail"]!);
            Assert.Equal(item["parts"]!.AsArray().Select(p => (string)p!).ToArray(), new[] { lead, key, tail });
        }
    }

    [Fact]
    public void EachPeriodCountsItsDays()
    {
        var spend = Cases()["spend"]!;
        var ledger = new UsageLedger();
        foreach (var item in spend["days"]!.AsArray())
        {
            ledger.AddCost(UsageLedger.ParseKey((string)item!["day"]!)!.Value, (double)item["speech"]!, (double)item["cleanup"]!, 0);
        }
        var today = UsageLedger.ParseKey((string)spend["today"]!)!.Value;
        foreach (var (period, key) in new[] { (SpendPeriod.Today, "today_cost"), (SpendPeriod.Month, "month_cost"), (SpendPeriod.All, "all_cost") })
        {
            Assert.Equal((double)spend[key]!, period.Totals(ledger, today).Cost, 4);
        }
    }
}
