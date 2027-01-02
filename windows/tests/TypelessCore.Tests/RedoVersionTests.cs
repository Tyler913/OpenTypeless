using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-142: the earlier versions a Redo keeps, the same on both platforms (testdata/redo-version-cases.json).</summary>
public class RedoVersionTests : EnglishUi
{
    private static JsonObject File(string name, [CallerFilePath] string source = "") =>
        JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", name)))!.AsObject();

    private static EarlierVersion Version(JsonNode? node) => new() { Text = (string)node!["text"]!, Label = (string)node["label"]! };

    private static List<EarlierVersion>? Versions(JsonNode? node) =>
        node?.GetValueKind() == JsonValueKind.Array ? node.AsArray().Select(Version).ToList() : null;

    private static string? Text(JsonNode? node) => node?.GetValueKind() == JsonValueKind.String ? (string)node! : null;

    /// <summary>Text and label, as the cases compare them.</summary>
    private static List<(string, string)> Shown(IEnumerable<EarlierVersion> versions) => versions.Select(v => (v.Text, v.Label)).ToList();

    [Fact]
    public void Push()
    {
        var cases = File("redo-version-cases.json");
        Assert.Equal(RedoVersions.Limit, (int)cases["limit"]!);
        var push = cases["push"]!.AsArray();
        Assert.True(push.Count >= 6);
        foreach (var item in push)
        {
            var name = (string)item!["name"]!;
            var result = RedoVersions.Push(Version(item["earlier"]), Versions(item["versions"])!, Text(item["current"]));
            Assert.True(Shown(Versions(item["expected"])!).SequenceEqual(Shown(result)), name);
        }
    }

    [Fact]
    public void LoadedFromAnOlderVersion()
    {
        foreach (var item in File("redo-version-cases.json")["loaded"]!.AsArray())
        {
            var name = (string)item!["name"]!;
            var result = RedoVersions.Loaded(Versions(item["versions"]), Text(item["redoneFrom"]), (string)item["label"]!);
            Assert.True(Shown(Versions(item["expected"])!).SequenceEqual(Shown(result)), name);
        }
    }

    [Fact]
    public void UseThisVersion()
    {
        foreach (var item in File("redo-version-cases.json")["use"]!.AsArray())
        {
            var name = (string)item!["name"]!;
            var result = RedoVersions.Use((int)item["index"]!, Versions(item["versions"])!, Version(item["current"]));
            if (item["chosen"] is null)
            {
                Assert.True(result is null, name);
                continue;
            }
            Assert.NotNull(result);
            Assert.True(Version(item["chosen"]) == result!.Value.Chosen, name);
            Assert.True(Shown(Versions(item["expected"])!).SequenceEqual(Shown(result.Value.Versions)), name);
        }
    }

    [Fact]
    public void FoldedAtSixLines()
    {
        var cases = File("redo-version-cases.json");
        Assert.Equal(RedoVersions.FoldedLines, (int)cases["foldedLines"]!);
        Assert.Equal(RedoVersions.CharactersPerLine, (int)cases["charactersPerLine"]!);
        foreach (var item in cases["folds"]!.AsArray())
        {
            Assert.True((bool)item!["folds"]! == RedoVersions.Folds((string)item["text"]!), (string)item["name"]!);
        }
    }

    [Fact]
    public void KeptBeforeARetranscribe()
    {
        var cases = File("redo-version-cases.json")["retranscribe"]!.AsArray();
        Assert.True(cases.Count >= 4);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var current = Version(item["current"]);
            var transcript = (string)item["newTranscript"]!;
            var kept = RedoVersions.KeptBeforeRetranscribe(current.Text, transcript);
            Assert.True((bool)item["kept"]! == kept, name);
            var versions = Versions(item["versions"])!;
            // As FileTranscriber does it: kept with the new transcript as the entry's text.
            var result = kept ? RedoVersions.Push(current, versions, transcript) : versions;
            Assert.True(Shown(Versions(item["expected"])!).SequenceEqual(Shown(result)), name);
        }
    }

    /// <summary>A retry that comes to nothing leaves a finished entry as it was, and one that comes to the same text keeps no copy.</summary>
    [Fact]
    public void RetryKeepsTheText()
    {
        var file = File("redo-version-cases.json");
        foreach (var item in file["throughRetry"]!.AsArray())
        {
            var kept = RedoVersions.KeptThroughRetry((bool)item!["finished"]!, (string)item["current"]!);
            Assert.True((bool)item["kept"]! == kept, (string)item["name"]!);
        }
        foreach (var item in file["without"]!.AsArray())
        {
            var result = RedoVersions.Without((string)item!["current"]!, Versions(item["versions"]));
            Assert.True(result is null or { Count: > 0 });
            Assert.True(Shown(Versions(item["expected"])!).SequenceEqual(Shown(result ?? [])), (string)item["name"]!);
        }
    }

    [Fact]
    public void AModesTextIsVersionOneAfterARetranscribe()
    {
        // A file run as a mode, then transcribed again: the mode's text is version 1, and Use this version puts it back
        // with the mode's fields, so its chip shows again.
        var notes = new EarlierVersion
        {
            Text = "Meeting notes\n- Budget approved", Label = "Meeting notes", At = new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero),
            PolishedText = "Meeting notes\n- Budget approved", Mode = CustomModes.RecordMode, CustomModeName = "Meeting notes", CustomModeId = "mode-notes",
        };
        const string transcript = "so the budget is approved";
        Assert.True(RedoVersions.KeptBeforeRetranscribe(notes.Text, transcript));
        var versions = RedoVersions.Push(notes, [], transcript);
        Assert.Equal(notes, Assert.Single(versions));
        var asSaid = new EarlierVersion { Text = transcript, Label = "As said", At = new DateTimeOffset(2026, 12, 22, 11, 0, 0, TimeSpan.Zero) };
        var used = RedoVersions.Use(0, versions, asSaid);
        Assert.NotNull(used);
        Assert.Equal(notes, used!.Value.Chosen);
        Assert.Equal(CustomModes.RecordMode, used.Value.Chosen.Mode);
        Assert.Equal("Meeting notes", used.Value.Chosen.CustomModeName);
        Assert.Equal(asSaid, Assert.Single(used.Value.Versions));
    }

    [Fact]
    public void UnfoldedByTimeAndText()
    {
        static EarlierVersion Dated(JsonNode? node) => new()
        {
            Text = (string)node!["text"]!,
            At = node["at"]?.GetValueKind() == JsonValueKind.String
                ? DateTimeOffset.Parse((string)node["at"]!, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal)
                : null,
        };
        foreach (var item in File("redo-version-cases.json")["unfold"]!.AsArray())
        {
            var same = RedoVersions.UnfoldKey(Dated(item!["a"])) == RedoVersions.UnfoldKey(Dated(item["b"]));
            Assert.True((bool)item["same"]! == same, (string)item["name"]!);
        }
    }

    /// <summary>One of the <c>display</c> cases' versions: its unit repeated, at its time (WO-164).</summary>
    private static EarlierVersion Displayed(JsonNode item) => new()
    {
        Text = string.Concat(Enumerable.Repeat((string)item["unit"]!, (int)item["times"]!)),
        Label = "",
        At = item["at"]?.GetValueKind() == JsonValueKind.String
            ? DateTimeOffset.Parse((string)item["at"]!, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal)
            : null,
    };

    [Fact]
    public void DisplayedFromOneWalk()
    {
        var items = File("redo-version-cases.json")["display"]!.AsArray();
        Assert.True(items.Count >= 8);
        var keys = new HashSet<string>();
        foreach (var item in items)
        {
            var name = (string)item!["name"]!;
            var version = Displayed(item);
            var display = RedoVersions.Display(version);
            Assert.True((string)item["key"]! == display.Key, name + ": " + display.Key);
            Assert.True((bool)item["folds"]! == display.Folds, name);
            Assert.True((bool)item["scrolls"]! == display.Scrolls, name);
            Assert.True((int)item["previewLength"]! == Graphemes.Count(display.Preview), name);
            // The same as the walks it replaces, and a prefix of the text.
            Assert.True(RedoVersions.Folds(version.Text) == display.Folds, name);
            Assert.True(RedoVersions.Scrolls(version.Text) == display.Scrolls, name);
            Assert.StartsWith(display.Preview, version.Text, StringComparison.Ordinal);
            keys.Add(display.Key);
        }
        // Every case's key is its own: the same text at two times, and the same time with another text, are two.
        Assert.Equal(items.Count, keys.Count);
    }

    [Fact]
    public void APreviewIsBounded()
    {
        var bound = (RedoVersions.FoldedLines + 1) * RedoVersions.CharactersPerLine;
        foreach (var text in new[] { new string('x', 60_000), string.Concat(Enumerable.Repeat("line\n", 10_000)),
                                     string.Concat(Enumerable.Repeat(new string('y', 71) + "\n", 900)),
                                     string.Concat(Enumerable.Repeat("会议", 30_000)), "", "\n\n\n" })
        {
            var display = RedoVersions.Display(new EarlierVersion { Text = text, Label = "" });
            Assert.True(Graphemes.Count(display.Preview) <= bound);
            Assert.StartsWith(display.Preview, text, StringComparison.Ordinal);
            // A folded version's preview reaches past its folded lines, so the line limit still ends it with "…".
            if (display.Folds) Assert.True(RedoVersions.Folds(display.Preview + "\n") || Graphemes.Count(display.Preview) == bound);
        }
    }

    [Fact]
    public void ScrollsPastSixteenLines()
    {
        var cases = File("redo-version-cases.json");
        Assert.Equal(RedoVersions.ScrollLines, (int)cases["scrollLines"]!);
        foreach (var item in cases["scrolls"]!.AsArray())
        {
            Assert.True((bool)item!["scrolls"]! == RedoVersions.Scrolls((string)item["text"]!), (string)item["name"]!);
        }
    }

    [Fact]
    public void Labels()
    {
        var german = new TranslationTarget(TranslationLanguage.German);
        Assert.Equal("Email reply", RedoVersions.Label(" Email reply ", german, false, PolishStrength.Standard));
        Assert.Equal("Translated · " + german.LocalizedName(), RedoVersions.Label(null, german, false, PolishStrength.Standard));
        Assert.Equal("As said", RedoVersions.Label(null, null, true, PolishStrength.Standard));
        Assert.Equal("As said", RedoVersions.Label("  ", null, false, PolishStrength.Off));
        Assert.Equal("Clean-up · Standard", RedoVersions.Label(null, null, false, PolishStrength.Standard));
        Assert.Equal("Clean-up · Polished", RedoVersions.Label(null, null, false, PolishStrength.Polished));
    }

    [Fact]
    public void AVersionRoundTripsThroughJson()
    {
        var version = new EarlierVersion
        {
            Text = "Hi Sam,", Label = "Email reply", At = new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero), PolishedText = "Hi Sam,",
            Mode = CustomModes.RecordMode, CustomModeName = "Email reply", CustomModeId = "snapshot-mode-email",
        };
        var json = JsonSerializer.Serialize(version);
        Assert.Contains("\"customModeID\"", json);
        Assert.DoesNotContain("insertedText", json);
        Assert.Equal(version, JsonSerializer.Deserialize<EarlierVersion>(json));
        // As macOS writes one: the keys it has, a date in ISO 8601.
        var mac = JsonSerializer.Deserialize<EarlierVersion>("{\"text\":\"A\",\"label\":\"As said\",\"at\":\"2026-12-22T10:00:00Z\"}")!;
        Assert.Equal("A", mac.Text);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero), mac.At);
    }
}
