using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>Action shortcuts: which action a key fires, which shortcuts are refused, and what "Paste last dictation" pastes.</summary>
public class ShortcutsTests
{
    // Windows codes: V is 0x56, Esc 0x1B, Space 0x20, Right Alt 0xA5; Ctrl 1, Alt 2, Shift 4 (HotkeyModifiers).
    private const int Control = 1, Alt = 2, Shift = 4;
    private static readonly KeyChord PasteChord = new(0x56, Alt | Shift);
    private static readonly KeyChord RightAlt = new(0xA5, isModifierOnly: true);

    private static Dictionary<ShortcutAction, KeyChord> Paste(KeyChord chord) => new() { [ShortcutAction.PasteLastDictation] = chord };

    [Fact]
    public void AKeyFiresTheActionWithExactlyItsModifiers()
    {
        var map = new ShortcutMap(Paste(PasteChord));
        Assert.Equal(ShortcutAction.PasteLastDictation, map.ActionFor(0x56, Alt | Shift));
        Assert.Null(map.ActionFor(0x56, Alt));
        Assert.Null(map.ActionFor(0x56, Control | Alt | Shift));
        Assert.Null(map.ActionFor(0x57, Alt | Shift));
        Assert.Null(ShortcutMap.Empty.ActionFor(0x56, Alt | Shift));
    }

    [Fact]
    public void AFunctionKeyAloneCanBeAShortcut()
    {
        var map = new ShortcutMap(Paste(new KeyChord(0x78))); // F9
        Assert.Equal(ShortcutAction.PasteLastDictation, map.ActionFor(0x78, 0));
        Assert.Null(map.ActionFor(0x78, Control));
    }

    [Fact]
    public void AModifierOnItsOwnNeverFires()
    {
        var map = new ShortcutMap(Paste(new KeyChord(0xA3, isModifierOnly: true)));
        Assert.True(map.IsEmpty);
        Assert.Null(map.ActionFor(0xA3, 0));
        // A modifier on its own carries no modifiers to compare.
        Assert.Equal(0, new KeyChord(0xA3, Control, isModifierOnly: true).Modifiers);
    }

    [Fact]
    public void AsksKeyCanBeAModifierOnItsOwn()
    {
        var rightControl = new KeyChord(0xA3, isModifierOnly: true);
        var map = new ShortcutMap(new Dictionary<ShortcutAction, KeyChord>
        {
            [ShortcutAction.Ask] = rightControl,
            [ShortcutAction.PasteLastDictation] = new KeyChord(0xA1, isModifierOnly: true),
        });
        Assert.Equal([ShortcutAction.Ask], map.Chords.Keys);
        Assert.Equal(0xA3, map.AskModifierKey);
        // It never fires as an action's key going down: the monitor reads it as it reads a modifier-only dictation key.
        Assert.Null(map.ActionFor(0xA3, 0));
        Assert.Null(new ShortcutMap(new Dictionary<ShortcutAction, KeyChord> { [ShortcutAction.Ask] = PasteChord }).AskModifierKey);
        Assert.Null(ShortcutMap.Empty.Conflict(rightControl, ShortcutAction.Ask, RightAlt, 0x1B));
        Assert.Equal(new ShortcutConflict.Dictation(), ShortcutMap.Empty.Conflict(rightControl, ShortcutAction.Ask, rightControl, 0x1B));
        Assert.Equal(new ShortcutConflict.ModifierOnly(), ShortcutMap.Empty.Conflict(rightControl, ShortcutAction.OpenScratchpad, RightAlt, 0x1B));
    }

    [Fact]
    public void ShortcutsThatClashAreRefused()
    {
        var map = ShortcutMap.Empty;
        Assert.Null(map.Conflict(PasteChord, ShortcutAction.PasteLastDictation, RightAlt, 0x1B));
        Assert.Equal(new ShortcutConflict.ModifierOnly(),
                     map.Conflict(new KeyChord(0xA2, isModifierOnly: true), ShortcutAction.PasteLastDictation, RightAlt, 0x1B));
        Assert.Equal(new ShortcutConflict.Escape(), map.Conflict(new KeyChord(0x1B, Shift), ShortcutAction.PasteLastDictation, RightAlt, 0x1B));
        var altSpace = new KeyChord(0x20, Alt);
        Assert.Equal(new ShortcutConflict.Dictation(), map.Conflict(altSpace, ShortcutAction.PasteLastDictation, altSpace, 0x1B));
        // The same key with other modifiers is a different shortcut.
        Assert.Null(map.Conflict(new KeyChord(0x20, Alt | Shift), ShortcutAction.PasteLastDictation, altSpace, 0x1B));
        // Recording an action's own shortcut again is fine.
        var set = new ShortcutMap(Paste(PasteChord));
        Assert.Null(set.Conflict(PasteChord, ShortcutAction.PasteLastDictation, RightAlt, 0x1B));
    }

    [Fact]
    public void ActionsAreSavedUnderTheMacNames()
    {
        Assert.Equal("pasteLastDictation", ShortcutAction.PasteLastDictation.RawValue());
        Assert.Equal(ShortcutAction.PasteLastDictation, ShortcutActions.Parse("pasteLastDictation"));
        Assert.Null(ShortcutActions.Parse("somethingElse"));
    }

    private static LastDictation.Entry Entry(HistoryPruning.Kind kind, bool text = true, bool audio = true) => new(kind, text, audio);

    [Fact]
    public void PastesTheNewestFinishedDictation()
    {
        Assert.Equal(new LastDictation.Choice.Paste(0),
                     LastDictation.Choose([Entry(HistoryPruning.Kind.Finished), Entry(HistoryPruning.Kind.Finished)]));
        // Under way, cancelled with Esc, or no speech heard: passed over.
        Assert.Equal(new LastDictation.Choice.Paste(3),
                     LastDictation.Choose([Entry(HistoryPruning.Kind.InProgress), Entry(HistoryPruning.Kind.Cancelled),
                                           Entry(HistoryPruning.Kind.Finished, text: false), Entry(HistoryPruning.Kind.Finished)]));
        Assert.Equal(new LastDictation.Choice.Nothing(), LastDictation.Choose([]));
        Assert.Equal(new LastDictation.Choice.Nothing(),
                     LastDictation.Choose([Entry(HistoryPruning.Kind.Cancelled), Entry(HistoryPruning.Kind.Finished, text: false)]));
    }

    [Fact]
    public void AFailedNewestDictationIsRetriedInstead()
    {
        Assert.Equal(new LastDictation.Choice.Retry(0),
                     LastDictation.Choose([Entry(HistoryPruning.Kind.Failed), Entry(HistoryPruning.Kind.Finished)]));
        Assert.Equal(new LastDictation.Choice.Retry(1),
                     LastDictation.Choose([Entry(HistoryPruning.Kind.Cancelled), Entry(HistoryPruning.Kind.Failed, text: false)]));
        // Its recording is gone: the newest finished one instead.
        Assert.Equal(new LastDictation.Choice.Paste(1),
                     LastDictation.Choose([Entry(HistoryPruning.Kind.Failed, audio: false), Entry(HistoryPruning.Kind.Finished)]));
        // An older failure doesn't stand in the way of a newer dictation that worked.
        Assert.Equal(new LastDictation.Choice.Paste(0),
                     LastDictation.Choose([Entry(HistoryPruning.Kind.Finished), Entry(HistoryPruning.Kind.Failed)]));
    }

    /// <summary>testdata/last-dictation-cases.json, shared with the macOS tests so both apps paste the same entry.</summary>
    private static JsonObject LastDictationCases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "last-dictation-cases.json")))!.AsObject();

    private static HistoryPruning.Kind Kind(string raw) => raw switch
    {
        "inProgress" => HistoryPruning.Kind.InProgress,
        "finished" => HistoryPruning.Kind.Finished,
        "failed" => HistoryPruning.Kind.Failed,
        "cancelled" => HistoryPruning.Kind.Cancelled,
        _ => throw new ArgumentException("unknown kind " + raw),
    };

    private static LastDictation.Choice Expected(JsonNode expected)
    {
        if (expected is JsonValue value && (string)value! == "nothing") return new LastDictation.Choice.Nothing();
        var choice = expected.AsObject();
        if (choice["paste"] is { } paste) return new LastDictation.Choice.Paste((int)paste);
        if (choice["retry"] is { } retry) return new LastDictation.Choice.Retry((int)retry);
        throw new ArgumentException("unknown expectation " + expected.ToJsonString());
    }

    [Fact]
    public void LastDictationMatchesSharedCases()
    {
        var cases = LastDictationCases()["cases"]!.AsArray();
        Assert.True(cases.Count >= 10);
        foreach (var item in cases)
        {
            var entries = item!["entries"]!.AsArray()
                .Select(e => new LastDictation.Entry(Kind((string)e!["kind"]!), (bool)e["hasText"]!, (bool)e["hasAudio"]!,
                                                     IsCommand: (bool)e["isCommand"]!, IsFile: (bool)e["isFile"]!))
                .ToList();
            var expected = Expected(item["expected"]!);
            var chosen = LastDictation.Choose(entries);
            Assert.True(expected == chosen, $"{(string)item["name"]!}: expected {expected}, got {chosen}");
        }
    }

    [Fact]
    public void ATranscribedFileIsNeverPastedOrRetried()
    {
        LastDictation.Entry Transcribed(HistoryPruning.Kind kind) => new(kind, true, true, IsFile: true);
        Assert.Equal(new LastDictation.Choice.Nothing(),
                     LastDictation.Choose([Transcribed(HistoryPruning.Kind.Finished), Transcribed(HistoryPruning.Kind.Failed)]));
        Assert.Equal(new LastDictation.Choice.Paste(2),
                     LastDictation.Choose([Transcribed(HistoryPruning.Kind.Failed), Transcribed(HistoryPruning.Kind.Finished),
                                           Entry(HistoryPruning.Kind.Finished)]));
        // Files aren't dictations by default.
        Assert.False(Entry(HistoryPruning.Kind.Finished).IsFile);
    }
}
