using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>
/// WO-80: the Ask card goes once the user moves on (a key in another app, a click outside it, 120 s of nothing), and lets
/// go of Esc then. The same cases on macOS.
/// </summary>
public class AskCardDismissalTests
{
    /// <summary>testdata/ask-dismiss-cases.json, shared with the macOS tests.</summary>
    private static JsonNode Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "ask-dismiss-cases.json")))!;

    [Fact]
    public void ConstantsFollowSharedCases()
    {
        var file = Cases();
        Assert.Equal(AskCardDismissal.Grace, (double)file["grace"]!);
        Assert.Equal(AskCardDismissal.IdleLifetime, (double)file["idleLifetime"]!);
    }

    [Fact]
    public void SharedCases()
    {
        var cases = Cases()["cases"]!.AsArray();
        Assert.True(cases.Count >= 8);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var machine = new AskCardDismissal();
            var number = 0;
            foreach (var node in item["steps"]!.AsArray())
            {
                number++;
                var step = node!.AsObject();
                var where = $"{name}, step {number}";
                var at = (double)step["at"]!;
                AskCardDismissal.Outcome? outcome = null;
                switch ((string)step["event"]!)
                {
                    case "begin":
                        machine.Begin();
                        break;
                    case "answer":
                        machine.AnswerComplete(at);
                        break;
                    case "closed":
                        machine.Closed();
                        break;
                    case "scroll":
                        machine.Activity(at);
                        break;
                    case "key":
                        outcome = machine.KeyElsewhere(at, Flag(step, "escape"), Flag(step, "ask"));
                        break;
                    case "mouse":
                        outcome = machine.MouseDown(at, Flag(step, "inside"));
                        break;
                    case "tick":
                        outcome = machine.Tick(at);
                        break;
                    default:
                        Assert.Fail($"{where}: unknown event");
                        break;
                }
                if (outcome is { } got)
                {
                    Assert.True(got.Close == Flag(step, "close"), $"{where}: close {got.Close}");
                    Assert.True(got.Swallowed == Flag(step, "swallowed"), $"{where}: swallowed {got.Swallowed}");
                }
                if (step["swallowsEscape"] is { } swallows)
                {
                    Assert.True(machine.SwallowsEscape == (bool)swallows, $"{where}: swallowsEscape {machine.SwallowsEscape}");
                }
                if (step["deadline"] is { } deadline)
                {
                    Assert.True(machine.Deadline == (double)deadline, $"{where}: deadline {machine.Deadline}");
                }
            }
        }
    }

    private static bool Flag(JsonObject step, string key) => step[key] is { } value && (bool)value;
}
