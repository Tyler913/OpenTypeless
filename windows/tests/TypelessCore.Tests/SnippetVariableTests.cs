using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

public class SnippetVariableTests
{
    /// <summary>testdata/snippet-variable-cases.json, shared with the macOS tests so both apps write the same text.</summary>
    private static JsonObject Fixture([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "snippet-variable-cases.json")))!
            .AsObject();

    private static SnippetVariables.Moment Moment(JsonNode node) =>
        SnippetVariables.Moment.Of(DateTime.ParseExact((string)node!, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture));

    [Fact]
    public void SharedCases()
    {
        var cases = Fixture()["cases"]!.AsArray();
        Assert.True(cases.Count >= 15);
        foreach (var node in cases)
        {
            var (text, caret) = SnippetVariables.Expand((string)node!["expansion"]!, Moment(node["now"]!), (string)node["language"]!,
                (string?)node["clipboard"]);
            var expected = (string)node["expected"]!;
            Assert.True(string.Equals(expected, text, StringComparison.Ordinal), $"{node["id"]}: expected “{expected}”, got “{text}”");
            Assert.True((int)node["caretFromEnd"]! == caret, $"{node["id"]}: caret {caret}");
        }
    }

    [Fact]
    public void SharedTexts()
    {
        foreach (var node in Fixture()["texts"]!.AsArray())
        {
            var snippets = node!["snippets"]!.AsArray()
                .Select(n => new Snippet { Trigger = (string)n!["trigger"]!, Expansion = (string)n["expansion"]! }).ToList();
            var reads = 0;
            var clipboard = (string?)node["clipboard"];
            var context = new SnippetVariables.Context(Moment(node["now"]!), (string)node["language"]!, () => { reads++; return clipboard; });
            var (text, caret) = SnippetExpander.Expand((string)node["text"]!, snippets, context);
            var expected = (string)node["expected"]!;
            Assert.True(string.Equals(expected, text, StringComparison.Ordinal), $"{node["id"]}: expected “{expected}”, got “{text}”");
            Assert.True((int)node["caretFromEnd"]! == caret, $"{node["id"]}: caret {caret}");
            Assert.True((bool)node["readsClipboard"]! == (reads > 0), $"{node["id"]}: clipboard read {reads} times");
            Assert.True(reads <= 1, $"{node["id"]}: clipboard read {reads} times");
        }
    }

    [Fact]
    public void SharedCarets()
    {
        foreach (var node in Fixture()["caret"]!.AsArray())
        {
            var actual = SnippetVariables.CaretInInserted((string)node!["inserted"]!, (string)node["expanded"]!, (int)node["caretFromEnd"]!);
            Assert.True((int?)node["expected"] == actual, $"{node["id"]}: got {actual}");
        }
    }

    [Fact]
    public void SharedSegments()
    {
        foreach (var node in Fixture()["segments"]!.AsArray())
        {
            var expected = node!["segments"]!.AsArray().Select(s => ((string)s![0]!, (bool)s[1]!)).ToList();
            Assert.Equal(expected, SnippetVariables.Segments((string)node["expansion"]!));
        }
        Assert.True(SnippetVariables.HasVariables("At {time}"));
        Assert.False(SnippetVariables.HasVariables("{{time} {name}"));
    }

    /// <summary>WO-97: a preview's cut falls before a token, never inside it (shared with the macOS tests).</summary>
    [Fact]
    public void PreviewCutsFollowSharedCases()
    {
        var cases = Fixture()["previewCuts"]!.AsArray();
        Assert.True(cases.Count >= 6);
        foreach (var node in cases)
        {
            var expected = node!["segments"]!.AsArray().Select(s => ((string)s![0]!, (bool)s[1]!)).ToList();
            var actual = SnippetVariables.PreviewSegments((string)node["line"]!, (int)node["limit"]!);
            Assert.True(expected.SequenceEqual(actual), (string)node["id"]!);
        }
        Assert.Equal(60, SnippetVariables.PreviewLimit);
    }

    /// <summary>
    /// WO-180: the editor's live line, with a word where the clipboard would go (shared with the macOS tests). It takes no
    /// way to read the clipboard, so its text can't come from there; the same expansion in a dictation does read it.
    /// </summary>
    [Fact]
    public void PreviewsNeverReadTheClipboard()
    {
        var cases = Fixture()["previews"]!.AsArray();
        Assert.True(cases.Count >= 6);
        foreach (var node in cases)
        {
            var actual = SnippetVariables.Preview((string)node!["expansion"]!, Moment(node["now"]!), (string)node["language"]!, (string)node["clipboardWord"]!);
            Assert.True((string)node["expected"]! == actual, $"{node["id"]}: {actual}");
        }
        var parameters = typeof(SnippetVariables).GetMethod(nameof(SnippetVariables.Preview))!.GetParameters();
        Assert.DoesNotContain(parameters, p => typeof(Delegate).IsAssignableFrom(p.ParameterType) || p.ParameterType == typeof(SnippetVariables.Context));
        Assert.Contains("clipboard", SnippetVariables.Preview("Meeting with {clipboard}", new SnippetVariables.Moment(2026, 12, 23, 9, 0), "en", "clipboard"), StringComparison.Ordinal);
    }

    /// <summary>Without variables the text is what the plain expansion gives, and the marker never reaches it.</summary>
    [Fact]
    public void PlainSnippetsAreUnchanged()
    {
        List<Snippet> snippets = [new() { Trigger = "my email", Expansion = "tyler@example.com" }, new() { Trigger = "sign off", Expansion = "Best,\nTyler" }];
        var context = new SnippetVariables.Context(SnippetVariables.Moment.Of(new DateTime(2026, 12, 20, 15, 7, 0)), "en", () => throw new InvalidOperationException());
        foreach (var text in new[] { "Send it to my email, please.", "sign off.", "nothing", "" })
        {
            Assert.Equal((SnippetExpander.Expand(text, snippets), 0), SnippetExpander.Expand(text, snippets, context));
        }
        Assert.DoesNotContain('\uFDD0', SnippetVariables.Expand("a{cursor}\uFDD0b{clipboard}", new SnippetVariables.Moment(2026, 1, 1, 0, 0), "en", "\uFDD0").Text);
    }

    [Fact]
    public void WeekdaysAreGregorian()
    {
        for (var day = new DateTime(1999, 12, 25); day < new DateTime(2031, 1, 10); day = day.AddDays(3))
        {
            Assert.Equal((int)day.DayOfWeek, SnippetVariables.Moment.Of(day).Weekday);
        }
    }
}
