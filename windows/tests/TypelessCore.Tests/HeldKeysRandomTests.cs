namespace TypelessCore.Tests;

/// <summary>
/// Random keys and clicks over what the hooks keep: <see cref="HeldKeys"/>, with key-ups that go by unseen and a tick count that
/// wraps, and <see cref="MouseButtonTracker"/>, with clicks that come twice. Windows only, but for the buttons, which macOS'
/// <c>KeysRandomTests</c> has.
/// </summary>
public class HeldKeysRandomTests
{
    /// <summary>A key that's down never counts as let go of, or a recording would end under the finger; one that's up is never held.</summary>
    [Fact]
    public void AHeldKeyIsNeverTakenToBeLetGoOf() => RandomRuns.Check(4000, (random, steps) =>
    {
        const int keyCount = 5;
        var held = new HeldKeys();
        long now = random.Pick<long>([1_000, uint.MaxValue - 3_000L, uint.MaxValue - 20_000L]);
        uint Tick() => unchecked((uint)now);
        var down = new List<int>();
        // The last key pressed is the one that repeats, where repeats are on.
        int? last = null;
        long nextRepeat = 0;
        var repeats = random.Chance(80);
        var delay = random.Pick([250, 500, 1_000]);
        // Keys whose key-up went by unseen, and those of them whose next press came so soon that it looks like a repeat.
        var missed = new HashSet<int>();
        var misread = new HashSet<int>();
        steps.Note($"repeats {repeats}, after {delay} ms");

        for (var count = 5 + random.Below(35); count > 0; count--)
        {
            var until = now + random.Pick([10, 40, 200, 700, 1_600, 5_000]);
            while (last is { } repeating && repeats && nextRepeat <= until)
            {
                now = nextRepeat;
                nextRepeat += 33;
                if (!held.Note(repeating, down: true, Tick())) return $"a repeat of key {repeating} is taken for a press";
            }
            now = until;
            var what = random.Below(5);
            if (what < 2)
            {
                var key = random.Below(keyCount);
                if (down.Contains(key)) continue;
                down.Add(key);
                last = key;
                nextRepeat = now + delay;
                steps.Note($"{now}: press {key}");
                if (held.Note(key, down: true, Tick()))
                {
                    if (!missed.Contains(key)) return $"the press of key {key} is taken for a repeat";
                    misread.Add(key);
                }
                missed.Remove(key);
            }
            else if (what < 4 && down.Count > 0)
            {
                var key = random.Pick(down);
                down.Remove(key);
                misread.Remove(key);
                if (last == key) last = null;
                if (random.Chance(20))
                {
                    missed.Add(key);
                    steps.Note($"{now}: release {key}, unseen");
                }
                else
                {
                    held.Note(key, down: false, Tick());
                    steps.Note($"{now}: release {key}");
                }
            }
            for (var key = 0; key < keyCount; key++)
            {
                if (down.Contains(key))
                {
                    if (held.StoppedRepeating(key, Tick()) && !misread.Contains(key)) return $"{now}: key {key} is down, and taken to have been let go of";
                    if (repeats && !held.MayBeHeld(key, Tick())) return $"{now}: key {key} is down, and can't be";
                }
                else if (!missed.Contains(key) && (held.IsHeld(key, Tick()) || held.MayBeHeld(key, Tick()) || held.StoppedRepeating(key, Tick())))
                {
                    return $"{now}: key {key} is up, and held";
                }
            }
        }
        return null;
    });

    /// <summary>However a click comes, by the system, by Logitech's reports or by both, it's one press and one release.</summary>
    [Fact]
    public void AClickSeenTwiceIsOneClick() => RandomRuns.Check(4000, (random, steps) =>
    {
        var tracker = new MouseButtonTracker();
        var time = 100.0;
        for (var count = 1 + random.Below(12); count > 0; count--)
        {
            var code = random.Pick([MouseButtons.Middle, MouseButtons.Back]);
            var sources = random.Pick<MouseButtonTracker.Source[]>([
                [MouseButtonTracker.Source.System], [MouseButtonTracker.Source.Logitech],
                [MouseButtonTracker.Source.System, MouseButtonTracker.Source.Logitech],
                [MouseButtonTracker.Source.Logitech, MouseButtonTracker.Source.System],
            ]);
            var echo = random.Pick([0.001, 0.02, 0.09]);
            var held = random.Pick([0.1, 0.25, 0.8, 5.0]);
            steps.Note($"{time:0.000}: button {code} by {string.Join(", ", sources)}, {echo} s apart, for {held} s");
            var presses = 0;
            var releases = 0;
            foreach (var down in new[] { true, false })
            {
                for (var index = 0; index < sources.Length; index++)
                {
                    var outcome = tracker.Note(code, down, sources[index], time + (down ? 0 : held) + index * echo);
                    if (outcome == MouseButtonTracker.Outcome.Press) presses++;
                    if (outcome == MouseButtonTracker.Outcome.Release) releases++;
                }
                if (down && releases > 0) return "let go of as it's pressed";
            }
            if (presses != 1 || releases != 1) return $"one click is {presses} presses and {releases} releases";
            time += held + echo + random.Pick([0.01, 0.1, 0.5, 4.0]);
            // The next one comes the same way, unless the mouse had time to change it.
            if (random.Chance(50)) time += 1;
            else break;
        }
        foreach (var source in Enum.GetValues<MouseButtonTracker.Source>())
        {
            if (tracker.Held(source).Count > 0) return "a button is still held";
        }
        return null;
    });
}
