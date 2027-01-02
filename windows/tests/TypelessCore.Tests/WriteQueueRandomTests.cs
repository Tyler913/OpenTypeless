using System.Text;

namespace TypelessCore.Tests;

/// <summary>
/// Random saves, deletions and quits through <see cref="WriteQueue"/>, to a disk that is slow and fails (docs/DESIGN.md
/// §Persistence). The same as macOS' <c>WriteQueueRandomTests.swift</c>.
/// </summary>
public class WriteQueueRandomTests
{
    // On threads of their own: each waits for its disk, and the queue's worker needs the pool's.
    [Fact]
    public Task NoFileIsOlderThanItsLastSaveAndNoneIsGivenUpSilently() => RandomRuns.Check(300, atOnce: 8, (random, steps) =>
        Task.Factory.StartNew(() => new Disk(random, steps).Run(), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default));

    /// <summary>The disk, and what was asked of it. Each save's bytes are its number.</summary>
    private sealed class Disk
    {
        private static readonly string Root = Path.Combine(Path.GetTempPath(), "opentypeless-random-disk"); // never written to
        private static readonly string[] Names = ["a/session.json", "a/other.json", "b/session.json", "ab/session.json", "usage.json"];
        private static readonly TimeSpan[] Delays = [TimeSpan.FromMilliseconds(0.3), TimeSpan.FromMilliseconds(1)];

        private readonly object _lock = new();
        private readonly SeededRandom _random;
        private readonly Steps _steps;
        private readonly int _trouble;
        private readonly Dictionary<string, int> _files = new();
        private readonly Dictionary<int, int> _tries = new();
        /// <summary>The saves of each file, and the newest one that still counts.</summary>
        private readonly Dictionary<string, List<int>> _saves = Names.ToDictionary(name => name, _ => new List<int>());
        private readonly Dictionary<string, int> _newest = new();
        /// <summary>What was the newest save of a file when one was reported as given up.</summary>
        private readonly Dictionary<string, int> _reported = new();
        /// <summary>The saves under a folder that was cancelled since: none of them may be written any more.</summary>
        private readonly HashSet<int> _cancelled = new();
        private string? _problem;

        public Disk(SeededRandom random, Steps steps)
        {
            _random = random;
            _steps = steps;
            _trouble = random.Pick([0, 30, 70, 100]);
        }

        private T Draw<T>(Func<SeededRandom, T> draw)
        {
            lock (_lock) return draw(_random);
        }

        private static string Full(string name) => Path.Combine(Root, name.Replace('/', Path.DirectorySeparatorChar));

        private static string NameOf(string path) => Path.GetRelativePath(Root, path).Replace(Path.DirectorySeparatorChar, '/');

        private void Write(string path, byte[] bytes)
        {
            var number = int.Parse(Encoding.UTF8.GetString(bytes));
            var name = NameOf(path);
            int wait;
            bool fails;
            lock (_lock)
            {
                var tries = _tries[number] = _tries.GetValueOrDefault(number) + 1;
                if (tries > 1 + Delays.Length) _problem = $"save {number} is tried {tries} times";
                if (_cancelled.Contains(number)) _problem = $"save {number} is written to {name} after its folder was cancelled";
                wait = _random.Pick([0, 0, 0, 1]);
                fails = _random.Chance(_trouble);
            }
            if (wait > 0) Thread.Sleep(wait);
            else Thread.Yield();
            if (fails) throw new IOException("the disk is full");
            lock (_lock)
            {
                if (_files.TryGetValue(name, out var now) && now > number) _problem = $"{name} goes back from save {now} to {number}";
                if (_cancelled.Contains(number)) _problem = $"save {number} lands in {name} after its folder was cancelled";
                _files[name] = number;
            }
        }

        private void GivenUp(string path)
        {
            lock (_lock)
            {
                if (_newest.TryGetValue(NameOf(path), out var number)) _reported[NameOf(path)] = number;
            }
        }

        public string? Run()
        {
            _steps.Note($"{_trouble}% of the writes fail");
            var queue = new WriteQueue(Write, (path, _) => GivenUp(path), Delays);
            var number = 0;
            for (var count = 3 + Draw(random => random.Below(25)); count > 0; count--)
            {
                switch (Draw(random => random.Below(10)))
                {
                    case < 6:
                        var name = Draw(random => random.Pick(Names));
                        number++;
                        _steps.Note($"save {number} to {name}");
                        lock (_lock)
                        {
                            _newest[name] = number;
                            _saves[name].Add(number);
                        }
                        queue.Enqueue(Full(name), Encoding.UTF8.GetBytes(number.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                        break;
                    case 6:
                        var folder = Draw(random => random.Pick(["a", "b"]));
                        _steps.Note($"{folder} is deleted");
                        queue.Cancel(Full(folder), TimeSpan.FromMinutes(1));
                        lock (_lock)
                        {
                            foreach (var file in Names.Where(one => one.StartsWith(folder + "/", StringComparison.Ordinal)))
                            {
                                _cancelled.UnionWith(_saves[file]);
                                _files.Remove(file);
                                _newest.Remove(file);
                            }
                        }
                        break;
                    case 7:
                        var timeout = Draw(random => random.Pick([0, 1, 60_000]));
                        _steps.Note($"flush for {timeout} ms");
                        if (queue.Flush(TimeSpan.FromMilliseconds(timeout)) && Unsaved() is { } unsaved) return "flushed, but " + unsaved;
                        break;
                    default:
                        Thread.Sleep(Draw(random => random.Pick([0, 0, 2])));
                        break;
                }
            }
            _steps.Note("quit");
            if (!queue.Flush(TimeSpan.FromMinutes(1))) return "the last flush gives up";
            if (queue.PendingCount != 0) return $"flushed, with {queue.PendingCount} waiting";
            lock (_lock)
            {
                if (_problem != null) return _problem;
            }
            return Unsaved();
        }

        /// <summary>A file that isn't what was last saved to it, with nothing said.</summary>
        private string? Unsaved()
        {
            lock (_lock)
            {
                foreach (var (name, number) in _newest)
                {
                    if (_files.GetValueOrDefault(name) == number || _reported.GetValueOrDefault(name) == number) continue;
                    return $"{name} is save {_files.GetValueOrDefault(name)}, not {number}, and nobody is told";
                }
                return null;
            }
        }
    }
}
