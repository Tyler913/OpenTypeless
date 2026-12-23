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
            var fault = ModeAnswerCheck.Fault(answer, said, instruction, Strings(item!, "starred"), Strings(item!, "given"))?.RawValue();
            if (fault != (string?)item!["fault"]) wrong.Add($"{Text(item, "name")}: {fault ?? "nothing"}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        var four = cases.Where(item => Text(item!, "lang") is "en" or "zh" or "de" or "fr").ToList();
        Assert.True(four.Count >= 60);
        Assert.True(four.Count(item => item!["fault"] is null) * 2 >= four.Count);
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
