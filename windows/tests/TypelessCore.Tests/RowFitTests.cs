using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-63: the words a row title never breaks inside, and when a row's control goes under its title; the same on both platforms.</summary>
public class RowFitTests
{
    /// <summary>testdata/row-fit-cases.json, shared with the macOS tests.</summary>
    private static JsonNode Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "row-fit-cases.json")))!;

    [Fact]
    public void Words()
    {
        var cases = Cases()["words"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (var item in cases)
        {
            var text = (string)item!["text"]!;
            var words = item["words"]!.AsArray().Select(w => (string)w!).ToList();
            Assert.Equal(words, RowFit.Words(text));
            Assert.Equal((string)item["widest"]!, RowFit.WidestWord(text));
        }
    }

    [Fact]
    public void NeedStacksAndBreaks()
    {
        var root = Cases();
        foreach (var item in root["need"]!.AsArray())
            Assert.True((double)item!["need"]! == RowFit.TitleNeed((double)item["title"]!, (double)item["word"]!), (string)item["name"]!);
        foreach (var item in root["stacks"]!.AsArray())
            Assert.True((bool)item!["stacks"]! == RowFit.Stacks((double)item["width"]!, (double)item["lead"]!, (double)item["trailing"]!, (double)item["need"]!),
                (string)item["name"]!);
        foreach (var item in root["lineStacks"]!.AsArray())
            Assert.True((bool)item!["stacks"]! == RowFit.Stacks((double)item["width"]!, (double)item["lead"]!, (double)item["trailing"]!,
                                                                (double)item["need"]!, (double)item["lineNeed"]!),
                (string)item["name"]!);
        Assert.Equal(240, RowFit.LineMin);
        var families = root["familyStacks"]!.AsArray();
        Assert.NotEmpty(families);
        foreach (var item in families)
        {
            var rows = item!["rows"]!.AsArray().Select(row => new RowFit.FamilyRow((double)row!["width"]!, (double)row["lead"]!,
                (double)row["trailing"]!, (double)row["need"]!, (double)row["lineNeed"]!)).ToList();
            Assert.True((bool)item["stacks"]! == RowFit.FamilyStacks(rows), (string)item["name"]!);
        }
        foreach (var item in root["columns"]!.AsArray())
            Assert.True((bool)item!["fits"]! == RowFit.ColumnsFit((double)item["width"]!, (int)item["count"]!, (double)item["inset"]!, (double)item["divider"]!),
                (string)item["name"]!);
        Assert.Equal(160, RowFit.ColumnMin);
        foreach (var item in root["breaks"]!.AsArray())
            Assert.True((bool)item!["breaks"]! == RowFit.BreaksWord((double)item["word"]!, (double)item["line"]!), (string)item["name"]!);
        Assert.False(RowFit.Stacks(double.PositiveInfinity, 0, 400, 120));
    }

    /// <summary>A row of the panel: the end gives way, then the name.</summary>
    [Fact]
    public void PanelRow()
    {
        foreach (var item in Cases()["panelRow"]!.AsArray())
        {
            var given = RowFit.PanelRow((double)item!["room"]!, (double)item["title"]!, (double)item["beside"]!, (double)item["end"]!, (double)item["gap"]!);
            Assert.Equal(((double)item["titleGiven"]!, (double)item["besideGiven"]!), given);
        }
    }

    /// <summary>WO-132: Home's tiles, at most 4 across, full rows first, each a column's share of the whole width.</summary>
    [Fact]
    public void TileColumns()
    {
        var cases = Cases()["tileColumns"]!.AsArray();
        Assert.NotEmpty(cases);
        Assert.Equal(4, RowFit.TileMostColumns);
        Assert.Equal(16, RowFit.TileGap);
        Assert.Equal(760, RowFit.TileNarrow);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var columns = RowFit.TileColumns((double)item["width"]!, (int)item["count"]!, (double)item["minTile"]!);
            Assert.True((int)item["columns"]! == columns, $"{name}: {columns}");
            Assert.True(Math.Abs(RowFit.TileWidth((double)item["width"]!, columns) - (double)item["tile"]!) < 0.01, name);
        }
    }

    /// <summary>4.0: sixteen weeks in the card beside Recent, as many as fit where the card has the page's width; never past it.</summary>
    [Fact]
    public void ActivityCard()
    {
        Assert.Equal(16, RowFit.ActivityCard(298).Weeks);
        for (var width = 200; width <= 860; width += 3)
        {
            var (weeks, cell) = RowFit.ActivityCard(width);
            Assert.InRange(cell, 10, 16);
            var total = RowFit.ActivityLabelWidth + weeks * cell + (weeks - 1) * RowFit.ActivityGap;
            Assert.True(Math.Abs(total - width) < 0.01, $"{width}: {total}");
        }
    }

    /// <summary>WO-139: Home's activity grid, its weeks from the width, its square from the width and the height, 11 to 16.</summary>
    [Fact]
    public void ActivityGrid()
    {
        var cases = Cases()["activityGrid"]!.AsArray();
        Assert.NotEmpty(cases);
        Assert.Equal(11, RowFit.ActivityMinCell);
        Assert.Equal(16, RowFit.ActivityMaxCell);
        Assert.Equal(18, RowFit.ActivityTallCell);
        Assert.Equal(3, RowFit.ActivityGap);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var (weeks, cell) = RowFit.ActivityGrid((double)item["width"]!, (double)item["height"]!, (double)item["monthRow"]!);
            Assert.True((int)item["weeks"]! == weeks, $"{name}: {weeks}");
            Assert.True(Math.Abs(cell - (double)item["cell"]!) < 0.01, $"{name}: {cell}");
            var ideal = RowFit.ActivityIdealHeight((double)item["width"]!, (double)item["monthRow"]!);
            Assert.True(Math.Abs(ideal - (double)item["idealHeight"]!) < 0.01, $"{name}: {ideal}");
        }
    }

    /// <summary>The grid's columns are whole pixels and together exactly as wide as the squares and gaps they stand for.</summary>
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void ActivityTracksEndWhereTheGridDoes(double scale)
    {
        for (var width = 300; width <= 1400; width += 7)
        {
            var (weeks, cell) = RowFit.ActivityGrid(width, 170, 20);
            var tracks = RowFit.ActivityTracks(weeks, cell, scale);
            Assert.Equal(weeks, tracks.Length);
            var total = tracks.Sum(t => t.Track);
            Assert.True(Math.Abs(total - (weeks * cell + (weeks - 1) * RowFit.ActivityGap)) <= 0.5 / scale + 1e-6, $"{width}: {total}");
            Assert.True(RowFit.ActivityLabelWidth + total <= width + 0.5 / scale + 1e-6, $"{width}: {total}");
            foreach (var (track, square) in tracks)
            {
                Assert.True(Math.Abs(track * scale - Math.Round(track * scale)) < 1e-6 && Math.Abs(square * scale - Math.Round(square * scale)) < 1e-6);
                Assert.True(Math.Abs(square - cell) <= 1 / scale + 1e-6);
            }
        }
    }
}
