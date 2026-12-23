using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-52: a dictation on one line for a list, and a caption that wraps only between its items, the same on both platforms.</summary>
public class ListLineTests
{
    /// <summary>testdata/list-line-cases.json, shared with the macOS tests.</summary>
    private static JsonNode Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "list-line-cases.json")))!;

    [Fact]
    public void SharedLines()
    {
        var lines = Cases()["lines"]!.AsArray();
        Assert.NotEmpty(lines);
        foreach (var item in lines)
        {
            Assert.Equal((string)item!["line"]!, ListLine.Of((string)item["text"]!));
        }
    }

    [Fact]
    public void SharedCaptions()
    {
        var captions = Cases()["captions"]!.AsArray();
        Assert.NotEmpty(captions);
        foreach (var item in captions)
        {
            Assert.Equal((string)item!["caption"]!, ListLine.WrappingBetweenItems((string)item["text"]!));
        }
    }

    /// <summary>WO-197: a list's entry is made of the start of a long dictation; a short one is whole.</summary>
    [Fact]
    public void AnEntryTakesTheStart()
    {
        Assert.Equal(ListLine.Of("For the release:\n- Update the changelog"), ListLine.StartOf("For the release:\n- Update the changelog"));
        var whole = new string('a', ListLine.StartLength);
        Assert.Equal(whole, ListLine.StartOf(whole));
        Assert.Equal(whole, ListLine.StartOf(whole + "b"));
        // Counted in code points, and never cut inside one.
        var faces = string.Concat(Enumerable.Repeat("\U0001F600", ListLine.StartLength));
        Assert.Equal(faces, ListLine.StartOf(faces));
        Assert.Equal(faces, ListLine.StartOf(faces + "b"));
    }

    /// <summary>WO-182: the panel's hint breaks only after its "·".</summary>
    [Fact]
    public void SharedHints()
    {
        var hints = Cases()["hints"]!.AsArray();
        Assert.NotEmpty(hints);
        foreach (var item in hints)
        {
            Assert.Equal((string)item!["hint"]!, ListLine.OnTwoLines((string)item["text"]!));
        }
    }

    [Fact]
    public void ABulletedListLosesItsBullets()
    {
        var line = ListLine.Of("A few things for the release:\n- Update the changelog\n- Tag the build");
        Assert.DoesNotContain("- ", line);
        Assert.Equal("A few things for the release: Update the changelog · Tag the build", line);
    }

    [Fact]
    public void SharedBreaks()
    {
        var breaks = Cases()["breaks"]!.AsArray();
        Assert.NotEmpty(breaks);
        foreach (var item in breaks)
        {
            var caption = ListLine.WrappingBetweenItems((string)item!["text"]!);
            var pieces = caption.Split(' ')
                .Select(piece => piece.Replace("\u2060", "", StringComparison.Ordinal).Replace('\u00A0', ' ').Replace('\u202F', ' '))
                .ToArray();
            Assert.Equal(item["pieces"]!.AsArray().Select(piece => (string)piece!).ToArray(), pieces);
        }
    }

    [Fact]
    public void ACaptionBreaksOnlyAfterItsSeparatorsOrBeforeAnAmount()
    {
        var caption = ListLine.WrappingBetweenItems("Speech $0.19 · Clean-up $0.10");
        // The ordinary spaces left: before each amount and after the "·".
        Assert.Equal(3, caption.Count(c => c == ' '));
        Assert.Equal("Speech $0.19 · Clean-up $0.10", caption.Replace("\u2060", "").Replace('\u00A0', ' '));
    }

    [Fact]
    public void AFrenchAmountStaysWhole()
    {
        // WO-67: "Nettoyage 0,14 $US" was one unbreakable run and broke as "$U / S".
        var caption = ListLine.WrappingBetweenItems("Nettoyage 0,14\u00A0$US");
        Assert.Equal("Nettoyage 0,14\u00A0$US", caption);
    }
}
