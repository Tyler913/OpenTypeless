using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>
/// opentypeless:// links, "Redo last dictation", "Undo last insertion" and the settings file, against the cases the macOS
/// tests read too.
/// </summary>
public class AutomationTests
{
    private static JsonArray Cases(string file, [CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", file)))!["cases"]!.AsArray();

    private static AppLink? ExpectedLink(JsonNode? value)
    {
        if (value is null) return null;
        if (value is JsonValue word)
            return word.GetValue<string>() switch
            {
                "start" => new AppLink.Start(),
                "toggle" => new AppLink.Toggle(),
                "stop" => new AppLink.Stop(),
                "cancel" => new AppLink.Cancel(),
                "pasteLast" => new AppLink.PasteLast(),
                "undoLast" => new AppLink.UndoLast(),
                "scratchpad" => new AppLink.Scratchpad(),
                "settings" => new AppLink.Settings(),
                var other => throw new InvalidOperationException($"unknown expectation {other}"),
            };
        var redo = value["redo"]!;
        if (redo["cleanUp"]?.GetValue<string>() is { } level)
            return new AppLink.RedoLast(new RedoChoice.CleanUp(PolishStrengths.From(level) ?? throw new InvalidOperationException(level)));
        if (redo["mode"]?.GetValue<string>() is { } mode) return new AppLink.RedoLast(new RedoChoice.Mode(mode));
        var language = redo["translate"]!.GetValue<string>();
        return new AppLink.RedoLast(new RedoChoice.Translate(TranslationTarget.From(language)!));
    }

    /// <summary>WO-136: the mode a redo's choice runs, by ID or by name, only while it's on.</summary>
    [Fact]
    public void RedoModeLookupMatchesSharedCases()
    {
        var section = JsonNode.Parse(File.ReadAllText(Path.Combine(TestData(), "app-link-cases.json")))!["modeLookup"]!;
        var modes = section["modes"]!.AsArray().Select(m => new CustomMode((string)m!["id"]!, (string)m["name"]!,
            (string)m["instruction"]!, (bool)m["isOn"]!)).ToList();
        var cases = section["cases"]!.AsArray();
        Assert.True(cases.Count >= 6);
        foreach (var item in cases)
        {
            RedoChoice choice = new RedoChoice.Mode((string)item!["key"]!);
            Assert.True(choice.CustomModeIn(modes)?.Id == (string?)item["expected"], (string)item["name"]!);
            Assert.True(choice.UsesCleanUpModel);
            Assert.Null(choice.TranslatesInto);
        }
        Assert.Null(new RedoChoice.CleanUp(PolishStrength.Light).CustomModeIn(modes));
    }

    private static string TestData([CallerFilePath] string source = "") =>
        Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata");

    [Fact]
    public void LinksMatchSharedCases()
    {
        var cases = Cases("app-link-cases.json");
        Assert.True(cases.Count >= 20);
        foreach (var item in cases)
        {
            var link = item!["link"]!.GetValue<string>();
            var parsed = AppLink.Parse(link);
            Assert.True(Equals(ExpectedLink(item["expected"]), parsed), link);
            Assert.True((parsed?.OpensMicrophone ?? false) == item["opensMicrophone"]!.GetValue<bool>(), link);
            Assert.True((parsed?.NeedsPermission ?? false) == item["needsPermission"]!.GetValue<bool>(), link);
        }
    }

    [Fact]
    public void EveryExampleLinkIsRead()
    {
        foreach (var example in AppLink.Examples) Assert.True(AppLink.Parse(example) is not null, example);
    }

    [Fact]
    public void ALinkPastTheLimitIsNothing() =>
        Assert.Null(AppLink.Parse("opentypeless://start?" + new string('a', 2000)));

    [Fact]
    public void OnlyThePlainTranscriptNeedsNoRequest()
    {
        Assert.False(new RedoChoice.CleanUp(PolishStrength.Off).UsesCleanUpModel);
        Assert.True(new RedoChoice.CleanUp(PolishStrength.Light).UsesCleanUpModel);
        Assert.True(new RedoChoice.Translate(new TranslationTarget(TranslationLanguage.English)).UsesCleanUpModel);
    }

    [Fact]
    public void UndoMatchesSharedCases()
    {
        var cases = Cases("insertion-undo-cases.json");
        Assert.True(cases.Count >= 10);
        foreach (var item in cases)
        {
            var name = item!["name"]!.GetValue<string>();
            var last = item["last"] is JsonObject l
                ? new InsertionUndo.Insertion(l["text"]!.GetValue<string>(), l["app"]!.GetValue<string>(), l["at"]!.GetValue<double>())
                : null;
            var verdict = InsertionUndo.Check(last, item["frontApp"]?.GetValue<string>(), item["now"]!.GetValue<double>(),
                                              item["textBeforeCursor"]?.GetValue<string>());
            Assert.True(verdict.RawValue() == item["expected"]!.GetValue<string>(), $"{name}: {verdict.RawValue()}");
        }
    }

    [Fact]
    public void RedoTakesTheNewestFinishedDictation()
    {
        static LastDictation.Entry Entry(HistoryPruning.Kind kind, bool text = true, bool command = false, bool file = false) =>
            new(kind, text, true, command, file);
        Assert.Equal(0, LastDictation.Redoable([Entry(HistoryPruning.Kind.Finished), Entry(HistoryPruning.Kind.Finished)]));
        Assert.Equal(3, LastDictation.Redoable([Entry(HistoryPruning.Kind.InProgress), Entry(HistoryPruning.Kind.Failed),
                                                Entry(HistoryPruning.Kind.Cancelled), Entry(HistoryPruning.Kind.Finished)]));
        Assert.Equal(2, LastDictation.Redoable([Entry(HistoryPruning.Kind.Finished, command: true),
                                                Entry(HistoryPruning.Kind.Finished, file: true), Entry(HistoryPruning.Kind.Finished)]));
        Assert.Null(LastDictation.Redoable([Entry(HistoryPruning.Kind.Finished, text: false), Entry(HistoryPruning.Kind.Failed)]));
        Assert.Null(LastDictation.Redoable([]));
    }

    [Fact]
    public void SettingsFilesMatchSharedCases()
    {
        var cases = Cases("settings-transfer-cases.json");
        Assert.True(cases.Count >= 6);
        foreach (var item in cases)
        {
            var name = item!["name"]!.GetValue<string>();
            var plan = SettingsTransfer.Read(item["file"]!.ToJsonString(), item["platform"]!.GetValue<string>());
            var expected = item["expected"]!;
            if (expected["error"] is not null)
            {
                Assert.True(plan is null, name);
                continue;
            }
            Assert.True(plan is not null, name);
            Assert.Equal(expected["values"]!.AsArray().Select(v => v!.GetValue<string>()),
                         plan!.Values.Keys.Order(StringComparer.Ordinal));
            Assert.Equal(expected["skipped"]!.AsArray().Select(v => v!.GetValue<string>()), plan.Skipped);
            Assert.True(plan.OtherPlatform == expected["otherPlatform"]!.GetValue<bool>(), name);
            // WO-124: the custom modes taken, by name, and how many were left out.
            Assert.True((expected["droppedModes"]?.GetValue<int>() ?? 0) == plan.DroppedModes, name);
            if (expected["keptModes"] is JsonArray keptModes)
            {
                Assert.Equal(keptModes.Select(v => v!.GetValue<string>()), plan.Values["customModes"].AsArray().Select(m => m!["name"]!.GetValue<string>()));
            }
            // WO-166: the text the modes are saved as, and the same once more through a file.
            if (expected["savedModes"] is { } savedModes)
            {
                var provider = Enum.GetValues<ProviderId>().Single(id => id.RawValue() == (string)plan.Values["polishProvider"]!);
                var saved = CustomModes.Encode(CustomModes.WithModelProviders(CustomModes.Decode(plan.Values["customModes"]).Modes, provider));
                Assert.True(savedModes.GetValue<string>() == saved.ToJsonString(), name + ": " + saved.ToJsonString());
                var file = SettingsTransfer.Export(new Dictionary<string, JsonNode?>(plan.Values.ToDictionary(p => p.Key, p => (JsonNode?)p.Value?.DeepClone()))
                {
                    ["customModes"] = saved.DeepClone(),
                }, item["platform"]!.GetValue<string>(), "3.22.0", DateTimeOffset.UnixEpoch);
                var second = SettingsTransfer.Read(file, item["platform"]!.GetValue<string>())!;
                Assert.Equal(savedModes.GetValue<string>(), CustomModes.Encode(CustomModes.Decode(second.Values["customModes"]).Modes).ToJsonString());
            }
            // WO-196: the words to always get right.
            if (expected["starred"] is JsonArray starred)
            {
                Assert.Equal(starred.Select(v => v!.GetValue<string>()), plan.Values["starredVocabulary"].AsArray().Select(v => v!.GetValue<string>()));
            }
            // WO-135: what each imported profile's mode runs, given the modes the file brings.
            if (expected["profileModes"] is JsonArray profileModes)
            {
                var modes = CustomModes.Decode(plan.Values.GetValueOrDefault("customModes")).Modes;
                var profiles = AppProfile.ListFromJson(plan.Values.GetValueOrDefault("appProfiles"));
                Assert.Equal(profileModes.Select(v => v!.GetValue<string>()), profiles.Select(p => p.ModeChoiceIn(modes).CaseName));
            }
        }
    }

    [Fact]
    public void AnExportedFileReadsBack()
    {
        var values = new Dictionary<string, JsonNode?>
        {
            ["playSounds"] = false,
            ["maxRecordingMinutes"] = 30,
            ["polishModel"] = "m",
            ["apiKeys"] = new JsonObject { ["a"] = "b" },
            ["snippets"] = new JsonArray(new JsonObject { ["trigger"] = "sig", ["expansion"] = "Best, Ada" }),
            ["hotkey"] = new JsonObject { ["keyCode"] = 163 },
            ["spendLimit"] = "ten",
        };
        var text = SettingsTransfer.Export(values, "Windows", "2.11.0", DateTimeOffset.UnixEpoch);
        Assert.Equal("1970-01-01T00:00:00Z", JsonNode.Parse(text)!["exported"]!.GetValue<string>());
        var plan = SettingsTransfer.Read(text, "Windows")!;
        // Never an API key, and nothing of the wrong kind.
        Assert.Equal(["hotkey", "maxRecordingMinutes", "playSounds", "polishModel", "snippets"], plan.Values.Keys.Order(StringComparer.Ordinal));
        Assert.False(plan.Values["playSounds"].GetValue<bool>());
        Assert.Empty(plan.Skipped);
        Assert.False(plan.OtherPlatform);
        Assert.False(SettingsTransfer.Read(text, "macOS")!.Values.ContainsKey("hotkey"));
    }

    [Fact]
    public void NotJsonIsNotSettings() => Assert.Null(SettingsTransfer.Read("nope", "Windows"));

    [Fact]
    public void ALinkStartIsHandsFree()
    {
        var session = new DictationSession();
        Assert.Equal<SessionEffect>([new SessionEffect.StartRecording()], session.StartRequested());
        session.Began(10);
        Assert.True(session.HandsFree);
        // Another start while it records does nothing; the hotkey finishes it, as in any hands-free recording.
        Assert.Empty(session.StartRequested());
        Assert.Equal<SessionEffect>([new SessionEffect.FinishRecording()], session.HotkeyDown());
        session.Ended();
        // The hotkey's own recording isn't hands-free until it's tapped.
        session.HotkeyDown();
        session.Began(20);
        Assert.False(session.HandsFree);
    }

    [Fact]
    public void ALinkStartThatNeverBeganLeavesTheNextHotkeyAlone()
    {
        var session = new DictationSession();
        session.StartRequested();
        session.HotkeyDown();
        session.Began(5);
        Assert.False(session.HandsFree);
    }
}
