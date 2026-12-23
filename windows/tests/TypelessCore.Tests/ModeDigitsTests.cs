using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-207: another mode while the speaker talks (testdata/mode-switch-cases.json, shared with macOS).</summary>
public class ModeDigitsTests
{
    private static JsonObject Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "mode-switch-cases.json")))!.AsObject();

    /// <summary>The modifiers' bits, as HotkeyModifiers has them.</summary>
    private static int Bits(JsonNode? names) => names?.AsArray().Aggregate(0, (bits, name) => bits | (string)name! switch
    {
        "control" => 1,
        "alt" => 2,
        "shift" => 4,
        "command" => 8,
        _ => throw new InvalidDataException((string)name!),
    }) ?? 0;

    private static List<CustomMode> Modes(JsonObject cases) => cases["modes"]!.AsArray()
        .Select(m => new CustomMode((string)m!["id"]!, (string)m["id"]!, (string?)m["instruction"] ?? "Rewrite it", (bool)m["on"]!)).ToList();

    [Fact]
    public void WhatIsKeptFromTheAppFollowsSharedCases()
    {
        var cases = Cases();
        Assert.Equal(ModeDigits.CombinationWindow, (double)cases["combinationWindow"]!);
        var takes = cases["takes"]!.AsArray();
        Assert.True(takes.Count >= 40);
        foreach (var item in takes)
        {
            var key = cases["keys"]![(string)item!["key"]!]!;
            var run = Enum.Parse<ModeDigits.Run>((string)item["run"]!, ignoreCase: true);
            var heldFor = (double?)item["heldFor"];
            var press = new ModeDigits.Press(run, (bool?)item["starting"] ?? false, heldFor != null, heldFor ?? 0, (bool)key["free"]!,
                Bits(item["modifiers"]), Bits(key["brings"]),
                ModeDigits.HandsFreeModifiers(Bits(key["modifiers"]), (bool)key["modifierOnly"]!, Bits(new JsonArray("shift"))));
            Assert.True(ModeDigits.Takes(press, (bool?)item["offered"] ?? true) == (bool)item["takes"]!, (string)item["name"]!);
        }
    }

    /// <summary>Whatever is held, and however long: nothing is kept from the app between dictations or while a text is on its way.</summary>
    [Fact]
    public void NothingIsKeptWhileNoDictationRuns()
    {
        for (var modifiers = 0; modifiers < 16; modifiers++)
        {
            foreach (var run in new[] { ModeDigits.Run.Idle, ModeDigits.Run.Other })
            foreach (var held in new[] { false, true })
            foreach (var free in new[] { false, true })
            foreach (int? handsFree in new int?[] { null, 1, 2, 5 })
            {
                var press = new ModeDigits.Press(run, false, held, 10, free, modifiers, 15, handsFree);
                Assert.False(ModeDigits.Takes(press, offered: true), press.ToString());
            }
        }
    }

    /// <summary>A digit with nothing held is the app's, in any state: only a held key that isn't the dictation's own would change that.</summary>
    [Fact]
    public void ADigitOnItsOwnIsTheApps()
    {
        foreach (var run in Enum.GetValues<ModeDigits.Run>())
        foreach (var modifiers in new[] { 0, 1, 2, 4, 5, 8 })
        foreach (var only in new[] { false, true })
        {
            var press = new ModeDigits.Press(run, true, false, 0, false, 0, modifiers, ModeDigits.HandsFreeModifiers(modifiers, only, 4));
            Assert.False(ModeDigits.Takes(press, offered: true), press.ToString());
        }
    }

    [Fact]
    public void DigitsPickByPlaceInTheList()
    {
        var cases = Cases();
        var modes = Modes(cases);
        foreach (var item in cases["picks"]!.AsArray())
        {
            var pick = ModeDigits.Picked((int)item!["digit"]!, modes);
            Assert.True((string?)item["picks"] == (pick == null ? null : pick.Id ?? "dictation"), $"{item}");
        }
        Assert.Equal(1, ModeDigits.DigitFor("mail", modes));
        Assert.Equal(5, ModeDigits.DigitFor("commit", modes));
        Assert.Null(ModeDigits.DigitFor("gone", modes));
        Assert.True(ModeDigits.Offered(true, modes));
        Assert.False(ModeDigits.Offered(false, modes));
        Assert.False(ModeDigits.Offered(true, []));
        // Neither a mode that's off nor one without an instruction yet makes digits mean anything.
        Assert.False(ModeDigits.Offered(true, modes.Where(m => m.Id is "off" or "blank").ToList()));
    }

    [Fact]
    public void TheDigitKeysAreTheTopRowsAndTheKeypads()
    {
        Assert.Equal(Enumerable.Range(0, 7), Enumerable.Range(0x30, 7).Select(vk => ModeDigits.DigitOf(vk)!.Value));
        Assert.Equal(Enumerable.Range(0, 7), Enumerable.Range(0x60, 7).Select(vk => ModeDigits.DigitOf(vk)!.Value));
        Assert.Equal(14, Enumerable.Range(0, 256).Count(vk => ModeDigits.DigitOf(vk) != null));
        // The keypad's all count for Alt + a code, 7 to 9 too.
        Assert.Equal(Enumerable.Range(0x60, 10), Enumerable.Range(0, 256).Where(ModeDigits.IsKeypad));
    }

    [Fact]
    public void TheModeThatStandsFollowsSharedCases()
    {
        var cases = Cases();
        var list = cases["cases"]!.AsArray();
        Assert.True(list.Count >= 25);
        foreach (var item in list)
        {
            var name = (string)item!["name"]!;
            var modes = Modes(cases);
            var session = new DictationSession { DigitsHoldStop = (bool?)item["digitsHoldStop"] ?? false };
            foreach (var chord in item["chords"]?.AsObject() ?? [])
            {
                session.Chords.Register(int.Parse(chord.Key), RecordingModes.All.Single(m => m.RawValue() == (string)chord.Value!));
            }
            var index = 0;
            foreach (var node in item["steps"]!.AsArray())
            {
                var step = node!.AsObject();
                var at = $"{name}, step {++index} ({step["do"]})";
                IReadOnlyList<SessionEffect>? effects = null;
                switch ((string)step["do"]!)
                {
                    case "hotkeyDown": effects = session.HotkeyDown(); break;
                    case "hotkeyUp": effects = session.HotkeyUp((double)step["at"]!); break;
                    case "stopHeld": effects = session.StopHeld((int)step["press"]!); break;
                    case "otherKey": effects = session.OtherKey((int)step["key"]!, (double)step["at"]!); break;
                    case "digit": effects = session.DigitDown((int)step["digit"]!, modes); break;
                    case "escape": effects = session.Escape((double)step["seconds"]!); break;
                    case "finishRequested": effects = session.FinishRequested(); break;
                    case "startRequested": effects = session.StartRequested(); break;
                    case "askDown": effects = session.AskDown(); break;
                    case "askUp": effects = session.AskUp((double)step["at"]!); break;
                    case "askRequested": effects = session.AskRequested(); break;
                    case "modeDown": effects = session.ModeDown((int)step["slot"]!); break;
                    case "modeUp": effects = session.ModeUp((int)step["slot"]!); break;
                    case "began":
                        session.Began((double)step["at"]!);
                        if ((string?)step["profile"] is { } profile) session.Switched(RecordingMode.Dictation, profile);
                        break;
                    case "delete": modes.RemoveAll(m => m.Id == (string)step["id"]!); break;
                    case "off": modes = modes.Select(m => m.Id == (string)step["id"]! ? m with { IsOn = false } : m).ToList(); break;
                    case "processing":
                        var used = session.Mode != RecordingMode.Dictation ? session.Mode.RawValue()
                            : session.OwnMode is not { } own ? "dictation"
                            : modes.Any(m => m.Id == own) ? own : "gone";
                        Assert.True(used == (string)step["used"]!, $"{at}: {used}");
                        session.Processing();
                        break;
                    case "ended": session.Ended(); break;
                    default: Assert.Fail("unknown step in " + at); break;
                }
                var names = effects?.Select(e => e.Name).ToList();
                Assert.True((names == null) == (step["effects"] == null), at);
                if (names != null) Assert.True(names.SequenceEqual(step["effects"]!.AsArray().Select(e => (string)e!)), $"{at}: {string.Join(", ", names)}");
                foreach (var effect in effects ?? [])
                {
                    if (effect is SessionEffect.RunMode picked) session.Switched(RecordingMode.Dictation, picked.Id);
                    if (effect is SessionEffect.SwitchMode chord) session.Switched(chord.Mode);
                }
                if ((string?)step["run"] is { } run) Assert.True(string.Equals(run, session.DigitRun.ToString(), StringComparison.OrdinalIgnoreCase), $"{at}: {session.DigitRun}");
                // A digit is the keyboard's to keep only while the session records on the dictation key.
                Assert.Equal(session.Phase == SessionPhase.Recording && !session.Mode.IsHeldMode(),
                             session.DigitRun is ModeDigits.Run.Held or ModeDigits.Run.HandsFree);
            }
        }
    }
}
