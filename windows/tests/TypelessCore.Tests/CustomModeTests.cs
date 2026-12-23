using System.Globalization;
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

    /// <summary>
    /// WO-177: an editor's fields, each kept by itself (custom-mode-cases.json "editing"), what waits as a draft, and what
    /// the page says as the editor is left.
    /// </summary>
    [Fact]
    public void AnEditorsFieldsAreKeptEachByItself()
    {
        var mode = new CustomMode("mail", "Email reply", "Reply as an email.", Model: "own", ModelProvider: "groq");
        CustomMode[] existing = [mode, new("notes", "Notes", "Take notes.")];
        static string Of(JsonNode node) => node.GetValueKind() == JsonValueKind.Number ? new string('a', (int)node) : (string)node!;
        var ui = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            foreach (var item in File("custom-mode-cases.json")["editing"]!.AsArray())
            {
                var label = (string)item!["name"]!;
                var (name, instruction) = ((string)item["modeName"]!, Of(item["instruction"]!));
                var edit = CustomModes.Edited(mode, name, instruction, existing);
                Assert.True(mode with { Name = (string)item["keptName"]!, Instruction = Of(item["keptInstruction"]!) } == edit.Mode, label);
                Assert.True(Text(item["nameProblem"]) == edit.NameProblem?.RawValue(), label);
                Assert.True(Text(item["instructionProblem"]) == edit.InstructionProblem?.RawValue(), label);
                // What's kept is always a mode Settings takes.
                Assert.Null(CustomModes.Validate(edit.Mode.Name, edit.Mode.Instruction, existing, mode.Id));
                var drafts = new ModeDrafts();
                drafts.Note(edit, name, instruction);
                Assert.True((edit.NameProblem is null ? null : name) == drafts.Of(mode.Id)?.Name, label);
                Assert.True((edit.InstructionProblem is null ? null : instruction) == drafts.Of(mode.Id)?.Instruction, label);
                Assert.True(Text(item["line"]) == drafts.KeptLine(mode), label + ": " + drafts.KeptLine(mode));
                // Made valid, nothing waits any more.
                drafts.Note(CustomModes.Edited(mode, "Mail", "Write.", existing), "Mail", "Write.");
                Assert.Null(drafts.Of(mode.Id));
                Assert.Null(drafts.KeptLine(mode));
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = ui;
        }
        // The editor's counters count as macOS does.
        foreach (var item in File("custom-mode-cases.json")["characterCounts"]!.AsArray())
        {
            Assert.Equal((int)item!["count"]!, TextMetrics.CharacterCount((string)item["text"]!));
        }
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
                Text(node["context"]) ?? "", Text(node["model"]) ?? "");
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
            // WO-157: absent, the context is in (a mode with none).
            var ready = item["contextReady"] is not { } readyNode || (bool)readyNode;
            Assert.True((bool)item["speculates"]! == CustomModes.Speculates(spend, started, ready), (string)item["name"]!);
        }
        Assert.Contains(cases["speculationSpend"]!.AsArray(), item => item!["contextReady"] is { } r && !(bool)r);
    }

    /// <summary>WO-158: a mode's request's first-token deadline follows its prompt (custom-mode-cases.json "modeFirstToken").</summary>
    [Fact]
    public void AModesFirstTokenDeadline()
    {
        var cases = File("custom-mode-cases.json")["modeFirstToken"]!.AsArray();
        Assert.True(cases.Count >= 4);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var text = string.Concat(Enumerable.Repeat((string)item["unit"]!, (int)item["count"]!));
            Assert.True((int)item["tokenEstimate"]! == CustomModes.TokenEstimate(text), name + ": " + CustomModes.TokenEstimate(text));
            var seconds = CustomModes.FirstTokenTimeout(text, ownModel: item["ownModel"] is { } own && (bool)own);
            Assert.True((double)item["seconds"]! == seconds, name + ": " + seconds);
        }
        Assert.Contains(cases, item => item!["ownModel"] is { } own && (bool)own);
        // Never under the clean-up's own, never over 45.
        foreach (var count in new[] { 0, 1, 3_999, 4_000, 200_000, 1_000_000 })
        {
            var seconds = CustomModes.FirstTokenTimeout(new string('a', count));
            Assert.InRange(seconds, ApiClient.PolishFirstTokenTimeout, 45);
        }
    }

    /// <summary>WO-165: how long a mode's request runs before the backup joins it (custom-mode-cases.json "hedgeDelay").</summary>
    [Fact]
    public void AModesHedgeDelay()
    {
        var cases = File("custom-mode-cases.json")["hedgeDelay"]!.AsArray();
        Assert.Equal([0, 1_000, 3_000, 24_000], cases.Select(item => (int)item!["tokenEstimate"]!));
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var text = string.Concat(Enumerable.Repeat((string)item["unit"]!, (int)item["count"]!));
            Assert.True((int)item["tokenEstimate"]! == CustomModes.TokenEstimate(text), name + ": " + CustomModes.TokenEstimate(text));
            Assert.True(Math.Abs((double)item["seconds"]! - CustomModes.HedgeDelay(text)) < 1e-9, name + ": " + CustomModes.HedgeDelay(text));
            Assert.Equal(CustomModes.HedgeDelay(text), CustomModes.HedgeDelay((int)item["tokenEstimate"]!));
        }
        // Never before the clean-up's own backup, never after 5 s.
        foreach (var tokens in new[] { 0, 1, 999, 1_001, 18_800, 1_000_000 })
        {
            Assert.InRange(CustomModes.HedgeDelay(tokens), HedgedPolish.DefaultHedgeDelay, 5);
        }
    }

    /// <summary>WO-158: which message a redo as a mode gives (custom-mode-cases.json "redoFailure").</summary>
    [Fact]
    public void ARedosFailureSaysWhy()
    {
        const string name = "Meeting notes";
        var says = new Dictionary<string, string>
        {
            ["couldntRun"] = CustomModes.RedoFailure(name, false, null),
            ["tooLong"] = CustomModes.RedoFailure(name, true, PolishFallback.Truncated),
            ["tookTooLong"] = CustomModes.RedoFailure(name, true, null, timedOut: true),
            ["tookTooLongOwn"] = CustomModes.RedoFailure(name, true, null, timedOut: true, ownModel: true),
        };
        Assert.Equal(4, says.Values.Distinct().Count());
        Assert.All(says.Values, message => Assert.Contains(name, message));
        foreach (var item in File("custom-mode-cases.json")["redoFailure"]!.AsArray())
        {
            var fallback = Text(item!["fallback"]) switch
            {
                "truncated" => PolishFallback.Truncated,
                "failed" => PolishFallback.Failed,
                _ => (PolishFallback?)null,
            };
            var message = CustomModes.RedoFailure(name, (bool)item["isFile"]!, fallback, (bool)item["timedOut"]!,
                                                  ownModel: item["ownModel"] is { } own && (bool)own);
            Assert.True(says[(string)item["says"]!] == message, (string)item["name"]! + ": " + message);
        }
        // In English, as the order words them (WO-168).
        var ui = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            Assert.Equal("“Meeting notes” took too long to answer — try again, or choose a faster clean-up model",
                         CustomModes.RedoFailure(name, true, null, timedOut: true));
            Assert.Equal("“Meeting notes” took too long to answer — try again, or choose a faster model for it",
                         CustomModes.RedoFailure(name, true, null, timedOut: true, ownModel: true));
        }
        finally
        {
            CultureInfo.CurrentUICulture = ui;
        }
    }

    /// <summary>
    /// WO-166: the provider a mode's model was chosen from: where the model applies, what a list read is given, and what
    /// Settings keeps of an edit (custom-mode-cases.json "modelProvider").
    /// </summary>
    [Fact]
    public void AModesModelBelongsToItsProvider()
    {
        var section = File("custom-mode-cases.json")["modelProvider"]!;
        static ProviderId Provider(JsonNode? node) => Enum.GetValues<ProviderId>().Single(id => id.RawValue() == (string)node!);
        static CustomMode With(JsonNode? node) => new("x", "X", "Do it.", Model: Text(node!["model"]), ModelProvider: Text(node["modelProvider"]));
        foreach (var item in section["applies"]!.AsArray())
        {
            var name = (string)item!["name"]!;
            var mode = With(item);
            var model = CustomModes.Model(mode, Provider(item["provider"]));
            Assert.True(Text(item["applies"]) == model, name + ": " + model);
            // And the request to that provider asks for it, or for the clean-up's.
            var client = new ApiClient(new ProviderEndpoint(Provider(item["provider"]), new Uri("https://example.invalid/v1"), "k"));
            var (primary, _) = CustomModes.Routes(new PolishRoute(client, new PolishOptions("clean")), null, mode);
            Assert.True((model ?? "clean") == primary.Options.Model, name + ": " + primary.Options.Model);
            Assert.True((model != null) == primary.Options.CustomOwnModel, name);
        }
        var loaded = section["loaded"]!;
        var (modes, dropped) = CustomModes.Decode(JsonNode.Parse(loaded["saved"]!.ToJsonString()));
        Assert.Equal(0, dropped);
        var named = CustomModes.WithModelProviders(modes, Provider(loaded["provider"]));
        Assert.Equal(loaded["modes"]!.AsArray().Select(m => (Text(m!["model"]), Text(m["modelProvider"]))),
                     named.Select(m => (m.Model, m.ModelProvider)));
        // Read again, with another provider by then: as they were, and an unknown provider is written back as it is.
        var again = CustomModes.Decode(JsonNode.Parse(CustomModes.Encode(named).ToJsonString())).Modes;
        Assert.Equal(named, again);
        Assert.Equal(named, CustomModes.WithModelProviders(again, ProviderId.Groq));
        foreach (var item in section["updated"]!.AsArray())
        {
            var kept = CustomModes.Updated(With(item!["mode"]), With(item["was"]), Provider(item["provider"]));
            Assert.True(With(item["kept"]) == kept, (string)item["name"]! + ": " + kept.Model + ", " + kept.ModelProvider);
        }
        // Chosen in the editor, and back to the clean-up's.
        var chosen = CustomModes.Choosing(" big ", ProviderId.OpenAI, new CustomMode("x", "X", "Do it."));
        Assert.Equal(("big", "openai"), (chosen.Model, chosen.ModelProvider));
        Assert.Equal(new CustomMode("x", "X", "Do it."), CustomModes.Choosing(null, ProviderId.OpenAI, chosen));
    }

    /// <summary>WO-161: a mode's own model, saved and read back as macOS does, and the model each route asks for (custom-mode-cases.json "modeModel").</summary>
    [Fact]
    public void AModesModel()
    {
        var section = File("custom-mode-cases.json")["modeModel"]!;
        var (modes, dropped) = CustomModes.Decode(JsonNode.Parse(section["saved"]!.ToJsonString()));
        Assert.Equal((int)section["dropped"]!, dropped);
        Assert.Equal(section["models"]!.AsArray().Select(Text).ToList(), modes.Select(m => m.Model).ToList());
        // Saved again: the same, and a mode without one has no "model" key.
        var encoded = CustomModes.Encode(modes);
        Assert.Equal(modes, CustomModes.Decode(JsonNode.Parse(encoded.ToJsonString())).Modes);
        var keys = section["encodedKeys"]!.AsArray();
        Assert.Equal(keys.Count, encoded.Count);
        for (var i = 0; i < keys.Count; i++)
        {
            Assert.Equal(keys[i]!.AsArray().Select(k => (string)k!), encoded[i]!.AsObject().Select(pair => pair.Key));
        }
        // Kept, and kept by an edit, trimmed; a blank one is none.
        Assert.Equal("big", CustomModes.Kept([new CustomMode("x", "X", "x", Model: " big ")]).Modes[0].Model);
        Assert.Null(CustomModes.Kept([new CustomMode("x", "X", "x", Model: " ")]).Modes[0].Model);
        var client = new ApiClient(ProviderEndpoint.OpenRouter("k"));
        foreach (var item in section["routes"]!.AsArray())
        {
            var name = (string)item!["name"]!;
            var mode = new CustomMode("x", "X", "Do it.", Model: Text(item["model"]));
            var primary = new PolishRoute(client, new PolishOptions((string)item["primaryModel"]!));
            var backup = Text(item["backupModel"]) is { } backupModel ? new PolishRoute(client, new PolishOptions(backupModel)) : null;
            var (first, second) = CustomModes.Routes(primary, backup, mode);
            Assert.True((string)item["sentPrimary"]! == first.Options.Model, name + ": " + first.Options.Model);
            Assert.True(Text(item["sentBackup"]) == second?.Options.Model, name + ": " + second?.Options.Model);
            Assert.Equal("Do it.", first.Options.CustomInstruction);
            if (second != null) Assert.Equal("Do it.", second.Options.CustomInstruction);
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
