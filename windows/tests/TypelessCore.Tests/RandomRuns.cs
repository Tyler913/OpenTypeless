namespace TypelessCore.Tests;

/// <summary>
/// Random sequences of events over the state machines, as Dropbox tests its sync engine: each comes from a seed of its own,
/// so one that breaks a promise is run again with <c>OPENTYPELESS_RANDOM_SEED</c> set to it, which also gives its steps. The
/// seeds are always the same, so CI says the same of the same code; more of them with <c>OPENTYPELESS_RANDOM_TIMES=100</c>
/// (times the usual number). The same as macOS' <c>RandomRuns.swift</c>.
/// </summary>
internal static class RandomRuns
{
    private static readonly ulong? Seed = ulong.TryParse(Environment.GetEnvironmentVariable("OPENTYPELESS_RANDOM_SEED"), out var seed) ? seed : null;
    private static readonly int Times = int.TryParse(Environment.GetEnvironmentVariable("OPENTYPELESS_RANDOM_TIMES"), out var times) ? Math.Max(1, times) : 1;

    private sealed record Broken(ulong Seed, string Problem, IReadOnlyList<string> Steps);

    private static IEnumerable<ulong> Seeds(int usual) =>
        Seed is { } one ? new[] { one } : Enumerable.Range(1, usual * Times).Select(number => (ulong)number);

    /// <summary>
    /// Runs <paramref name="body"/> once per seed. It notes its steps and returns what went wrong, if anything. Of the
    /// sequences that break a promise the shortest is told, with its steps.
    /// </summary>
    public static void Check(int usual, Func<SeededRandom, Steps, string?> body)
    {
        var broken = new List<Broken>();
        foreach (var seed in Seeds(usual))
        {
            var steps = new Steps();
            if (body(new SeededRandom(seed), steps) is { } problem) broken.Add(new Broken(seed, problem, steps.Lines));
        }
        Report(broken);
    }

    /// <summary>
    /// The same for what runs on threads of its own, several at once. The seed brings back the events and the answers, not
    /// which thread comes first: one that breaks a promise only now and then is run many times over.
    /// </summary>
    public static async Task Check(int usual, int atOnce, Func<SeededRandom, Steps, Task<string?>> body)
    {
        var waiting = new System.Collections.Concurrent.ConcurrentQueue<ulong>(Seeds(usual).SelectMany(one => Enumerable.Repeat(one, Seed == null ? 1 : 200)));
        var broken = new System.Collections.Concurrent.ConcurrentBag<Broken>();
        await Task.WhenAll(Enumerable.Range(0, atOnce).Select(_ => Task.Run(async () =>
        {
            while (waiting.TryDequeue(out var seed))
            {
                var steps = new Steps();
                if (await body(new SeededRandom(seed), steps) is { } problem) broken.Add(new Broken(seed, problem, steps.Lines));
            }
        })));
        Report(broken);
    }

    private static void Report(IReadOnlyCollection<Broken> broken)
    {
        if (broken.MinBy(one => one.Steps.Count) is not { } shortest) return;
        Assert.Fail($"{broken.Count} sequences broke a promise. Seed {shortest.Seed}: {shortest.Problem}\n  {string.Join("\n  ", shortest.Steps)}");
    }
}

/// <summary>What a sequence did, for the one that is told.</summary>
internal sealed class Steps
{
    private readonly List<string> _lines = new();

    public IReadOnlyList<string> Lines
    {
        get { lock (_lines) return _lines.ToList(); }
    }

    public void Note(string line)
    {
        lock (_lines) _lines.Add(line);
    }
}

/// <summary>SplitMix64: the same numbers from the same seed, here and on macOS. Used on one thread.</summary>
internal sealed class SeededRandom(ulong seed)
{
    private ulong _state = unchecked(seed * 0x9E37_79B9_7F4A_7C15UL);

    public ulong Next()
    {
        unchecked
        {
            _state += 0x9E37_79B9_7F4A_7C15UL;
            var z = _state;
            z = (z ^ (z >> 30)) * 0xBF58_476D_1CE4_E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D0_49BB_1331_11EBUL;
            return z ^ (z >> 31);
        }
    }

    /// <summary>0 up to <paramref name="count"/>, without it.</summary>
    public int Below(int count) => (int)(Next() % (ulong)count);

    public bool Chance(int percent) => Below(100) < percent;

    public T Pick<T>(IReadOnlyList<T> items) => items[Below(items.Count)];
}
