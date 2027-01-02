using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>Mouse buttons as shortcut keys (testdata/mouse-button-cases.json, shared with macOS).</summary>
public class MouseButtonTests
{
    private static JsonObject Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "mouse-button-cases.json")))!.AsObject();

    [Fact]
    public void CodesFollowSharedCases()
    {
        var cases = Cases();
        foreach (var item in cases["codes"]!.AsArray())
        {
            var name = (string)item!["name"]!;
            var expected = (int?)item["code"];
            if (item["number"] is { } number)
            {
                Assert.True(MouseButtons.Code((int)number) == expected, name);
                if (expected is { } code) Assert.True(MouseButtons.Number(code) == (int)number && MouseButtons.IsMouse(code), name);
            }
            else
            {
                var id = (int)item["logitech"]!;
                Assert.True(MouseButtons.LogitechCode(id) == expected, name);
                if (expected is { } code && MouseButtons.Number(code) == null)
                {
                    Assert.True(MouseButtons.LogitechControl(code) == id && MouseButtons.IsMouse(code), name);
                }
            }
        }
        foreach (var code in cases["notMouse"]!.AsArray())
        {
            Assert.True(MouseButtons.Number((int)code!) == null && MouseButtons.LogitechControl((int)code!) == null, code!.ToString());
        }
    }

    [Fact]
    public void OneClickSeenTwiceIsOne()
    {
        static MouseButtonTracker.Source From(JsonNode? name) => Enum.Parse<MouseButtonTracker.Source>((string)name!, ignoreCase: true);
        foreach (var item in Cases()["tracker"]!.AsArray())
        {
            var tracker = new MouseButtonTracker();
            var index = 0;
            foreach (var step in item!["steps"]!.AsArray())
            {
                var name = $"{item["name"]}, step {++index}";
                if (step!["lost"] is { } lost)
                {
                    Assert.True(tracker.Lost(From(lost)).SequenceEqual(step["codes"]!.AsArray().Select(code => (int)code!)), name);
                    continue;
                }
                var outcome = tracker.Note((int)step["code"]!, (bool)step["down"]!, From(step["from"]), (double)step["at"]!);
                Assert.True(outcome.ToString().Equals((string)step["is"]!, StringComparison.OrdinalIgnoreCase), name);
            }
        }
    }

    /// <summary>A pretend HID++ device: it answers what the session asks, as a mouse does.</summary>
    private sealed class Pretend
    {
        public sealed class Device(JsonNode item)
        {
            public byte Feature { get; } = (byte)(int)item["feature"]!;
            public int[][] Controls { get; } = item["controls"]!.AsArray().Select(pair => pair!.AsArray().Select(n => (int)n!).ToArray()).ToArray();
            public bool Asleep { get; set; } = (bool?)item["asleep"] ?? false;
        }

        public Dictionary<byte, Device> Devices { get; } = new();
        public Queue<byte[]> Answers { get; } = new();
        public bool IsLong { get; }

        public Pretend(JsonNode item)
        {
            IsLong = (bool)item["long"]!;
            foreach (var (place, device) in item["devices"]!.AsObject()) Devices[byte.Parse(place, CultureInfo.InvariantCulture)] = new Device(device!);
        }

        public bool Hear(byte[] report)
        {
            Assert.True(report.Length == (IsLong ? 20 : 7) && report[0] == (IsLong ? 0x11 : 0x10));
            if (!Devices.TryGetValue(report[1], out var device))
            {
                // A receiver turns down a question to an empty place.
                Answers.Enqueue([0x10, report[1], 0x8F, report[2], report[3], 0x08, 0]);
                return true;
            }
            if (device.Asleep) return true;
            var answer = new byte[20];
            report.AsSpan(0, 4).CopyTo(answer);
            answer[0] = 0x11;
            var function = report[3] >> 4;
            if (report[2] == 0 && function == 0)
            {
                Assert.Equal(new byte[] { 0x1B, 0x04 }, report[4..6]);
                answer[4] = device.Feature;
            }
            else if (report[2] == device.Feature && function == 0)
            {
                answer[4] = (byte)device.Controls.Length;
            }
            else if (report[2] == device.Feature && function == 1)
            {
                var control = device.Controls[report[4]];
                answer[4] = (byte)(control[0] >> 8);
                answer[5] = (byte)control[0];
                answer[8] = (byte)control[1];
            }
            else
            {
                Assert.Fail("Only questions may be asked, not " + Convert.ToHexString(report));
            }
            Answers.Enqueue(answer);
            return true;
        }
    }

    private static byte[] Bytes(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(part => Convert.ToByte(part, 16)).ToArray();

    [Fact]
    public void LogitechButtonsFollowSharedCases()
    {
        foreach (var item in Cases()["logitech"]!.AsArray())
        {
            var pretend = new Pretend(item!);
            var session = new LogitechButtonSession((bool)item!["receiver"]!, pretend.IsLong, pretend.Hear);
            var events = new List<string>();
            var known = new SortedDictionary<string, int>();
            session.OnButton = (control, down, _) => events.Add($"{control} {(down ? "true" : "false")}");
            session.OnReady = (device, count) => known[device.ToString(CultureInfo.InvariantCulture)] = count;
            var index = 0;
            foreach (var step in item["steps"]!.AsArray())
            {
                var name = $"{item["name"]}, step {++index}";
                events.Clear();
                var now = 0.0;
                if (step!["discover"] is { } discover) session.Discover(now = (double)discover);
                if (step["tick"] is { } tick) session.Tick(now = (double)tick);
                if (step["stop"] is { } stop) session.Stop(now = (double)stop);
                if (step["wake"] is { } wake) pretend.Devices[byte.Parse((string)wake!, CultureInfo.InvariantCulture)].Asleep = false;
                if (step["sleep"] is { } sleep) pretend.Devices[byte.Parse((string)sleep!, CultureInfo.InvariantCulture)].Asleep = true;
                if (step["replace"] is { } replace)
                {
                    pretend.Devices[byte.Parse((string)replace!, CultureInfo.InvariantCulture)] = new Pretend.Device(step["with"]!);
                }
                if (step["receive"] is { } received)
                {
                    now = (double)step["at"]!;
                    // Padded past the message's end, as Windows does.
                    var report = new byte[64];
                    Bytes((string)received!).CopyTo(report, 0);
                    session.Receive(report, now);
                }
                if (step["raw"] is { } raw) session.Receive(Bytes((string)raw!), (double)step["at"]!);
                while (pretend.Answers.TryDequeue(out var answer)) session.Receive(answer, now);
                if (step["events"] is { } expected)
                {
                    Assert.True(events.SequenceEqual(expected.AsArray().Select(e => $"{e![0]} {e[1]!.ToJsonString()}")), $"{name}: {string.Join(", ", events)}");
                }
                if (step["known"] is { } ready)
                {
                    Assert.True(known.SequenceEqual(new SortedDictionary<string, int>(ready.AsObject().ToDictionary(p => p.Key, p => (int)p.Value!))), name);
                }
            }
        }
    }

    /// <summary>A button is a shortcut like any: with modifiers or not, one action's at a time.</summary>
    [Fact]
    public void AButtonIsAShortcutLikeAnyOther()
    {
        var back = new KeyChord(MouseButtons.Back);
        var map = new ShortcutMap(new Dictionary<ShortcutAction, KeyChord>
        {
            [ShortcutAction.Dictate] = back,
            [ShortcutAction.Ask] = new(MouseButtons.Back, 4),
        });
        Assert.True(map.UsesMouse);
        Assert.False(new ShortcutMap(new Dictionary<ShortcutAction, KeyChord> { [ShortcutAction.Ask] = new(0x7C) }).UsesMouse);
        Assert.Equal(ShortcutAction.Dictate, map.ActionFor(MouseButtons.Back, 0));
        Assert.Equal(ShortcutAction.Ask, map.ActionFor(MouseButtons.Back, 4));
        Assert.Null(map.ActionFor(MouseButtons.Back, 1));
        var rightAlt = new KeyChord(0xA5, 0, true);
        Assert.Equal(new ShortcutConflict.Action(ShortcutAction.Dictate), map.Conflict(back, ShortcutAction.OpenScratchpad, rightAlt, 0x1B));
        Assert.Null(map.Conflict(back, ShortcutAction.Dictate, rightAlt, 0x1B));
        Assert.Equal(new ShortcutConflict.ModifierOnly(), ShortcutMap.Empty.Conflict(rightAlt, ShortcutAction.Dictate, rightAlt, 0x1B));
        Assert.True(ShortcutAction.Dictate.IsHeld());
        Assert.DoesNotContain(ShortcutAction.Dictate, ShortcutActions.OneShot);
    }
}
