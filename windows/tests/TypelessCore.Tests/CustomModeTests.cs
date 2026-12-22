using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>
/// WO-124: the speaker's own modes and their request, the same on both platforms (testdata/custom-mode-cases.json and
/// testdata/custom-mode-prompt-cases.json).
/// </summary>
public class CustomModeTests
{
    private static JsonObject File(string name, [CallerFilePath] string source = "") =>
        JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", name)))!.AsObject();

    /// <summary>A mode as the cases write it.</summary>
    private static CustomMode Mode(JsonNode? node) =>
        new((string)node!["id"]!, (string)node["name"]!, (string)node["instruction"]!, (bool)node["isOn"]!);

    private static string? Text(JsonNode? node) => node?.GetValueKind() == JsonValueKind.String ? (string)node! : null;

    [Fact]
    public void Limits()
    {
        var cases = File("custom-mode-cases.json");
        Assert.Equal(CustomModes.Limit, (int)cases["limit"]!);
        Assert.Equal(CustomModes.NameLimit, (int)cases["nameLimit"]!);
        Assert.Equal(CustomModes.InstructionLimit, (int)cases["instructionLimit"]!);
        Assert.Equal(CustomModes.BadgeLimit, (int)cases["badgeLimit"]!);
        Assert.Equal(CustomModes.BadgeWordMinimum, (int)cases["badgeWordMinimum"]!);
        Assert.Equal(CustomModes.RecordMode, (string)cases["recordMode"]!);
        Assert.True(CustomModes.IsCustom("custom"));
        Assert.False(CustomModes.IsCustom(null) || CustomModes.IsCustom("ask"));
        Assert.Equal(HistoryKind.Dictation, HistoryKinds.Of(CustomModes.RecordMode, false));
    }

    [Fact]
    public void Validation()
    {
        var cases = File("custom-mode-cases.json")["validate"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var existing = item["existing"]!.AsArray().Select(Mode).ToList();
            var problem = CustomModes.Validate((string)item["modeName"]!, (string)item["instruction"]!, existing, Text(item["editing"]));
            Assert.True(problem?.RawValue() == Text(item["problem"]), name + ": " + problem?.RawValue());
            if (Text(item["trimmedName"]) is { } trimmedName) Assert.Equal(trimmedName, CustomModes.TrimmedName((string)item["modeName"]!));
            if (Text(item["trimmedInstruction"]) is { } trimmed) Assert.Equal(trimmed, CustomModes.TrimmedInstruction((string)item["instruction"]!));
        }
        foreach (var problem in Enum.GetValues<CustomModeProblem>()) Assert.NotEmpty(problem.Message());
    }

    [Fact]
    public void BadgesSlotsAndKept()
    {
        var cases = File("custom-mode-cases.json");
        foreach (var item in cases["badges"]!.AsArray()) Assert.Equal((string)item!["badge"]!, CustomModes.Badge((string)item["name"]!));
        foreach (var item in cases["freeSlots"]!.AsArray())
        {
            var slots = item!["taken"]!.AsArray().ToDictionary(slot => (int)slot!, slot => "id" + (int)slot!);
            var free = item["free"];
            Assert.Equal(free == null ? null : (int?)(int)free, CustomModes.FreeSlot(slots));
        }
        foreach (var item in cases["kept"]!.AsArray())
        {
            var name = (string)item!["name"]!;
            var modes = item["modes"]!.AsArray().Select(Mode).ToList();
            var (kept, dropped) = CustomModes.Kept(modes);
            Assert.Equal(item["kept"]!.AsArray().Select(n => (string)n!).ToList(), kept.Select(m => m.Name).ToList());
            Assert.True((int)item["dropped"]! == dropped, name);
            // Saved and read back, the same.
            var (decoded, decodedDropped) = CustomModes.Decode(JsonNode.Parse(CustomModes.Encode(modes).ToJsonString()));
            Assert.Equal(kept, decoded);
            Assert.Equal(dropped, decodedDropped);
        }
        Assert.Equal(2, CustomModes.Decode(JsonNode.Parse("[1, {\"id\": \"a\"}]")).Dropped);
        Assert.Empty(CustomModes.Decode(null).Modes);
        Assert.Equal(6, CustomModes.Starters.Count);
        foreach (var starter in CustomModes.Starters) Assert.Null(CustomModes.Validate(starter.Name, starter.Instruction, []));
    }

    [Fact]
    public void AModeOnAFile()
    {
        var cases = File("custom-mode-cases.json");
        Assert.Equal(CustomModes.FileTranscriptLimit, (int)cases["fileTranscriptLimit"]!);
        Assert.Equal(CustomModes.FileTokenLimit, (int)cases["fileTokenLimit"]!);
        foreach (var item in cases["fileTranscripts"]!.AsArray())
        {
            var name = (string)item!["name"]!;
            var text = (string)item["before"]! + string.Concat(Enumerable.Repeat((string)item["unit"]!, (int)item["count"]!)) + (string)item["after"]!;
            Assert.True((int)item["tokenEstimate"]! == CustomModes.TokenEstimate(text), name + ": " + CustomModes.TokenEstimate(text));
            Assert.True((bool)item["fits"]! == CustomModes.FitsFile(text), name);
        }
        // Its answer is capped as any mode's is.
        Assert.Equal(8_192, CustomModePrompt.MaxTokens(new string('a', CustomModes.FileTranscriptLimit)));
        // WO-149: a mode's request's whole cap follows the answer it may write.
        foreach (var item in cases["modeTimeout"]!.AsArray())
        {
            var name = (string)item!["name"]!;
            var text = string.Concat(Enumerable.Repeat((string)item["unit"]!, (int)item["count"]!));
            Assert.True((int)item["maxTokens"]! == CustomModePrompt.MaxTokens(text), name);
            Assert.True(Math.Abs((double)item["seconds"]! - CustomModes.TotalTimeout(text)) < 1e-9, name + ": " + CustomModes.TotalTimeout(text));
        }
        // Never less than the clean-up's own cap.
        foreach (var count in new[] { 1, 20, 400, 700, 1_000, 2_000, 5_000, 60_000, 200_000 })
        {
            var text = new string('a', count);
            Assert.True(CustomModes.TotalTimeout(text) >= ApiClient.PolishTimeout(text), count.ToString());
            Assert.True(CustomModes.TotalTimeout(text) <= 300);
        }
    }

    [Fact]
    public void AModeStartedAheadOfTime()
    {
        var cases = File("custom-mode-cases.json");
        static ModeSpeculation Speculation(JsonNode? node) =>
            new((string)node!["transcript"]!, Text(node["modeID"]), (string)node["instruction"]!, Text(node["translation"]),
                Text(node["context"]) ?? "");
        var speculation = cases["speculation"]!.AsArray();
        Assert.True(speculation.Count >= 6);
        foreach (var item in speculation)
        {
            var name = (string)item!["name"]!;
            Assert.True((bool)item["reuses"]! == ModeSpeculation.Reuses(Speculation(item["speculated"]), Speculation(item["released"])), name);
            // WO-148: with the state release finds it in, whether it's taken over.
            if (Text(item["state"]) is { } stateName)
            {
                var state = Enum.GetValues<SpeculationState>().Single(s => ModeSpeculation.RawValue(s) == stateName);
                Assert.True((bool)item["adopts"]! == ModeSpeculation.Adopts(Speculation(item["speculated"]), Speculation(item["released"]), state), name);
            }
        }
        Assert.Equal(4, speculation.Count(item => item!["state"] != null && (bool)item["reuses"]!));
        Assert.Equal(CustomModes.SpeculationLimit, (int)cases["speculationLimit"]!);
        foreach (var item in cases["speculationSpend"]!.AsArray())
        {
            var spend = item!["spend"] is { } month ? ((double)month["spent"]!, (double)month["limit"]!) : ((double, double)?)null;
            var started = item["started"] is { } count ? (int)count : 0;
            Assert.True((bool)item["speculates"]! == CustomModes.Speculates(spend, started), (string)item["name"]!);
        }
    }

    /// <summary>WO-152: a mode's context, saved and read back as macOS does (custom-mode-cases.json "modeContext").</summary>
    [Fact]
    public void AModesContextIsSaved()
    {
        var section = File("custom-mode-cases.json")["modeContext"]!;
        Assert.Equal(CustomModes.ContextLimit, (int)section["contextLimit"]!);
        var (modes, dropped) = CustomModes.Decode(JsonNode.Parse(section["saved"]!.ToJsonString()));
        Assert.Equal((int)section["dropped"]!, dropped);
        Assert.Equal(section["contexts"]!.AsArray().Select(Text).ToList(), modes.Select(m => m.Context?.RawValue()).ToList());
        // Saved again: the same, and a mode without one has no "context" key.
        var encoded = CustomModes.Encode(modes);
        Assert.Equal(modes, CustomModes.Decode(JsonNode.Parse(encoded.ToJsonString())).Modes);
        Assert.Equal(modes.Count(m => m.Context != null), encoded.Count(node => node!.AsObject().ContainsKey("context")));
        Assert.Equal(["context", "id", "instruction", "isOn", "name"], encoded[0]!.AsObject().Select(pair => pair.Key));
        // A mode with "none" is kept as one without.
        Assert.Null(CustomModes.Kept([new CustomMode("x", "X", "x", true, ModeContext.None)]).Modes[0].Context);
    }

    [Fact]
    public void PromptGoldens()
    {
        var cases = File("custom-mode-prompt-cases.json")["cases"]!.AsArray();
        Assert.True(cases.Count >= 6);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var vocabulary = item["vocabulary"]!.AsArray().Select(n => (string)n!).ToList();
            var misheard = item["misheard"]!.AsArray().Select(n => new Correction((string)n!["heard"]!, (string)n["corrected"]!)).ToList();
            var instruction = (string)item["instruction"]!;
            var transcript = (string)item["transcript"]!;
            Assert.Equal((string)item["system"]!, CustomModePrompt.SystemPrompt(instruction, vocabulary, misheard));
            Assert.Equal((string)item["user"]!, CustomModePrompt.UserMessage(transcript));
            // Through the clean-up's request: the instruction comes first, before Ask, an edit and a translation.
            var options = new PolishOptions("m", vocabulary, Misheard: misheard, Translation: new TranslationTarget(TranslationLanguage.English),
                                            Selection: "A selection.", Ask: true, CustomInstruction: instruction);
            var messages = ApiClient.PolishMessages(transcript, options);
            Assert.Equal([(string)item["system"]!, (string)item["user"]!], messages);
            Assert.True((int)item["maxTokens"]! == ApiClient.MaxTokens(transcript, options), name);
        }
        // Without one, the clean-up's own prompt, as before.
        Assert.DoesNotContain("<instruction>", ApiClient.PolishMessages("x", new PolishOptions("m"))[0]);
    }
}
