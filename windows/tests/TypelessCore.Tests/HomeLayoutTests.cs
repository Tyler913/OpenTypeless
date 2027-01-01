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
    public void TheFiguresAndTheChartStandAbreastWhereThereIsRoom()
    {
        foreach (var item in Cases()["abreast"]!.AsArray())
        {
            Assert.Equal((bool)item!["abreast"]!, HomeLayout.IsAbreast((double)item["width"]!));
        }
        foreach (var item in Cases()["saved"]!.AsArray())
        {
            Assert.Equal((double)item!["saved"]!, HomeLayout.SavedColumn((double)item["width"]!, (double)item["inset"]!), 2);
        }
    }

    [Fact]
    public void ADaysBarIsItsWords()
    {
        foreach (var item in Cases()["bars"]!.AsArray())
        {
            Assert.Equal((double)item!["height"]!, HomeLayout.Bar((int)item["words"]!, (int)item["busiest"]!), 2);
        }
        foreach (var item in Cases()["steps"]!.AsArray())
        {
            Assert.InRange(HomeLayout.BarStep((double)item!["width"]!, 30), (double)item["step"]! - 0.01, (double)item["step"]! + 0.01);
        }
    }

    [Fact]
    public void TheBarsGrowToTheirHeightAndStayThere()
    {
        foreach (var item in Cases()["growth"]!.AsArray())
        {
            Assert.Equal((double)item!["grown"]!, HomeLayout.Grown((double)item["elapsed"]!, (int)item["place"]!), 4);
        }
        Assert.Equal(633, HomeLayout.GrowthLength(31));
        Assert.Equal(1, HomeLayout.Grown(HomeLayout.GrowthLength(31), 30));
    }

    [Fact]
    public void TheGridShowsSixteenWeeksOrMore()
    {
        foreach (var item in Cases()["activity"]!.AsArray())
        {
            var (weeks, square) = HomeLayout.Activity((double)item!["width"]!);
            Assert.Equal((int)item["weeks"]!, weeks);
            Assert.InRange(square, (double)item["square"]! - 0.01, (double)item["square"]! + 0.01);
            Assert.True(HomeLayout.MonthRow + 7 * square + 6 * HomeLayout.SquareGap <= HomeLayout.ChartHeight);
        }
    }

    /// <summary>The grid's columns are whole pixels and together exactly as wide as the squares and gaps they stand for.</summary>
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void TracksEndWhereTheGridDoes(double scale)
    {
        for (var width = 300; width <= 900; width += 7)
        {
            var (weeks, square) = HomeLayout.Activity(width);
            var tracks = HomeLayout.Tracks(weeks, square, scale);
            Assert.Equal(weeks, tracks.Length);
            var total = tracks.Sum(t => t.Track);
            Assert.True(Math.Abs(total - (weeks * square + (weeks - 1) * HomeLayout.SquareGap)) <= 0.5 / scale + 1e-6, $"{width}: {total}");
            Assert.True(HomeLayout.LabelWidth + total <= width + 0.5 / scale + 1e-6, $"{width}: {total}");
            foreach (var (track, drawn) in tracks)
            {
                Assert.True(Math.Abs(track * scale - Math.Round(track * scale)) < 1e-6 && Math.Abs(drawn * scale - Math.Round(drawn * scale)) < 1e-6);
                Assert.True(Math.Abs(drawn - square) <= 1 / scale + 1e-6);
            }
        }
    }

    [Fact]
    public void TheLogNamesEachDayOnce()
    {
        foreach (var item in Cases()["log"]!.AsArray())
        {
            var days = item!["daysAgo"]!.AsArray().Select(day => (int)day!).ToArray();
            var lines = HomeLayout.Log(days).Select(line => (line.IsDay ? "day " : "") + line.Index).ToArray();
            Assert.Equal(item["lines"]!.AsArray().Select(line => (string)line!).ToArray(), lines);
        }
    }

    [Fact]
    public void TheChartIsKeptByName()
    {
        foreach (var chart in Enum.GetValues<HomeChart>()) Assert.Equal(chart, HomeCharts.Parse(chart.Stored()));
        Assert.Equal(HomeChart.Days, HomeCharts.Parse(""));
    }

    [Fact]
    public void TheStripShowsEveryMode()
    {
        foreach (var item in Cases()["strip"]!.AsArray())
        {
            var strip = HomeLayout.Strip((double)item!["width"]!, (int)item["modes"]!, (double)item["need"]!);
            Assert.Equal((int)item["perRow"]!, strip.PerRow);
            Assert.InRange(strip.Cell, (double)item["cell"]! - 0.01, (double)item["cell"]! + 0.01);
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
