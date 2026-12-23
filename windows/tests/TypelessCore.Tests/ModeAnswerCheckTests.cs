using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-205: a mode's answer looked at before it goes in, the same on both platforms (testdata/mode-answer-cases.json).</summary>
public class ModeAnswerCheckTests : EnglishUi
{
    private static JsonObject Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "mode-answer-cases.json")))!.AsObject();

    private static string Text(JsonNode node, string key) => (string)node[key]!;

    private static List<string>? Strings(JsonNode node, string key) => node[key]?.AsArray().Select(item => (string)item!).ToList();

    [Fact]
    public void OnlyWhatCertainlyIsntTheTextComesOff()
    {
        foreach (var item in Cases()["unwrap"]!.AsArray())
        {
            var examples = Strings(item!, "wanted")?.Select(wanted => new ModeExample("said", wanted));
            var text = ModeAnswerCheck.Unwrapped(Text(item!, "answer"), Text(item!, "said"), Text(item!, "instruction"), examples);
            Assert.True(text == Text(item!, "text"), $"{Text(item!, "name")}: {text}");
            // Taking it off again changes nothing.
            Assert.Equal(text, ModeAnswerCheck.Unwrapped(text, Text(item!, "said"), Text(item!, "instruction"), examples));
        }
    }

    [Fact]
    public void ALikelyFaultIsToldAndARightAnswerPassesUntouched()
    {
        var wrong = new List<string>();
        var cases = Cases()["cases"]!.AsArray();
        foreach (var item in cases)
        {
            var (answer, said, instruction) = (Text(item!, "answer"), Text(item!, "said"), Text(item!, "instruction"));
            if (ModeAnswerCheck.Unwrapped(answer, said, instruction) != answer) wrong.Add(Text(item!, "name") + ": changed");
            var found = ModeAnswerCheck.Find(answer, said, instruction, Strings(item!, "starred"), Strings(item!, "given"));
            if (found?.Fault.RawValue() != (string?)item!["fault"]) wrong.Add($"{Text(item, "name")}: {found?.Fault.RawValue() ?? "nothing"} {found?.Missing}");
            // What's missing is named as it was said or starred (WO-219).
            else if (item["missing"] is { } missing && found?.Missing != (string)missing!) wrong.Add($"{Text(item, "name")}: names {found?.Missing}");
            else if ((found?.Fault is ModeFault.Number or ModeFault.Word) != (found?.Missing != null)) wrong.Add($"{Text(item, "name")}: a name for nothing");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        var four = cases.Where(item => Text(item!, "lang") is "en" or "zh" or "de" or "fr").ToList();
        Assert.True(four.Count >= 60);
        Assert.True(four.Count(item => item!["fault"] is null) * 2 >= four.Count);
    }

    /// <summary>WO-219: the note names the number or the word, a long one cut in its middle.</summary>
    [Fact]
    public void TheNoteNamesWhatsMissing()
    {
        foreach (var item in Cases()["notes"]!.AsArray())
        {
            Assert.Equal(Text(item!, "short"), ModeAnswerCheck.Short(Text(item!, "missing")));
            Assert.Equal($"Check: {Text(item!, "short")} is missing", ModeFault.Number.Note(Text(item!, "missing")));
        }
        Assert.Equal("Check: Mira is missing", new ModeFinding(ModeFault.Word, "Mira").Note);
        // An entry from before has no name, and the other faults have none.
        Assert.Equal("Check: a number is missing", ModeFault.Number.Note());
        Assert.Equal(ModeFault.Refusal.Note(), ModeFault.Refusal.Note("45"));
    }

    [Fact]
    public void AnInstructionThatSumsUpOrTranslatesKeepsItSilent()
    {
        var wrong = Cases()["instructions"]!.AsArray()
            .Where(item => ModeAnswerCheck.KeepsWhatWasSaid(Text(item!, "instruction")) != (bool)item!["keeps"]!)
            .Select(item => Text(item!, "instruction")).ToList();
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void EveryFaultHasItsNameAndItsLine()
    {
        foreach (var fault in Enum.GetValues<ModeFault>())
        {
            Assert.Equal(fault, ModeAnswerCheck.Parse(fault.RawValue()));
            Assert.StartsWith("Check: ", fault.Note());
        }
        Assert.Null(ModeAnswerCheck.Parse("else"));
        Assert.Null(ModeAnswerCheck.Parse(null));
    }
}
