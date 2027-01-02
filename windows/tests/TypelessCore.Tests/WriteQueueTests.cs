namespace TypelessCore.Tests;

/// <summary>
/// History and the usage ledger are written off the UI thread by one queue: the newest bytes win, a deleted folder gets
/// no write after it, everything is written at quit, and one failing write doesn't stop the others. The macOS suite has
/// the same cases.
/// <para>
/// Every <see cref="WriteQueue.Flush"/> here has the app's own two seconds (<see cref="WriteQueue.DefaultWait"/>): Flush
/// writes what the worker hasn't taken itself (WO-129), so it doesn't wait on the thread pool. A wall-clock limit, so the
/// class is a Timing test, run without coverage (3.18.0's en-US leg, with Coverlet, timed out FlushWritesEverythingToDisk).
/// </para>
/// </summary>
[Trait("Category", "Timing")]
public class WriteQueueTests
{
    /// <summary>What the queue wrote, in order.</summary>
    private sealed class Recorder
    {
        private readonly object _lock = new();
        private readonly List<(string Name, string Text)> _writes = new();
        private readonly List<string> _failures = new();

        public void Wrote(string path, byte[] bytes)
        {
            lock (_lock) _writes.Add((Path.GetFileName(path), System.Text.Encoding.UTF8.GetString(bytes)));
        }

        public void Failed(string path)
        {
            lock (_lock) _failures.Add(Path.GetFileName(path));
        }

        public List<string> Texts(string name)
        {
            lock (_lock) return _writes.Where(w => w.Name == name).Select(w => w.Text).ToList();
        }

        public List<string> Names
        {
            get { lock (_lock) return _writes.Select(w => w.Name).ToList(); }
        }

        public List<string> Failures
        {
            get { lock (_lock) return _failures.ToList(); }
        }
    }

    /// <summary>A queue whose write of a file named "gate" waits until <paramref name="gate"/> is set, so writes asked for meanwhile wait too.</summary>
    private static WriteQueue GatedQueue(Recorder recorder, ManualResetEventSlim gate) =>
        new((path, bytes) =>
        {
            if (Path.GetFileName(path) == "gate") gate.Wait(TimeSpan.FromSeconds(10));
            if (Path.GetFileName(path).StartsWith("bad", StringComparison.Ordinal)) throw new IOException("refused");
            recorder.Wrote(path, bytes);
        }, (path, _) => recorder.Failed(path), retryDelays: []);

    private static byte[] Bytes(string text) => System.Text.Encoding.UTF8.GetBytes(text);

    private static string TemporaryFolder()
    {
        var path = Path.Combine(Path.GetTempPath(), "writequeue-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void TheNewestBytesForAFileWin()
    {
        var recorder = new Recorder();
        using var gate = new ManualResetEventSlim(false);
        var queue = GatedQueue(recorder, gate);
        var folder = Path.Combine(Path.GetTempPath(), "writequeue-" + Guid.NewGuid().ToString("N"));
        queue.Enqueue(Path.Combine(folder, "gate"), Bytes("g"));
        foreach (var text in new[] { "first", "second", "third" }) queue.Enqueue(Path.Combine(folder, "session.json"), Bytes(text));
        gate.Set();
        Assert.True(queue.Flush());
        Assert.Equal(new[] { "third" }, recorder.Texts("session.json"));
    }

    [Fact]
    public void CancelDropsWhatWaitsUnderAFolder()
    {
        var recorder = new Recorder();
        using var gate = new ManualResetEventSlim(false);
        var queue = GatedQueue(recorder, gate);
        var sessions = Path.Combine(Path.GetTempPath(), "writequeue-" + Guid.NewGuid().ToString("N"));
        var deleted = Path.Combine(sessions, "20261211-101500-AB12");
        var kept = Path.Combine(sessions, "20261211-101500-AB123");
        queue.Enqueue(Path.Combine(sessions, "gate"), Bytes("g"));
        queue.Enqueue(Path.Combine(deleted, "session.json"), Bytes("deleted"));
        queue.Enqueue(Path.Combine(kept, "record.json"), Bytes("kept"));
        queue.Cancel(deleted);
        gate.Set();
        Assert.True(queue.Flush());
        Assert.Empty(recorder.Texts("session.json"));
        // A folder whose name only starts the same isn't under it.
        Assert.Equal(new[] { "kept" }, recorder.Texts("record.json"));
    }

    [Fact]
    public void FlushWritesEverythingToDisk()
    {
        var folder = TemporaryFolder();
        try
        {
            var queue = new WriteQueue();
            var names = new[] { "usage.json", "a.json", "b.json" };
            foreach (var name in names) queue.Enqueue(Path.Combine(folder, name), Bytes(name));
            // A record's folder that isn't there yet is made, as History's saves always did.
            queue.Enqueue(Path.Combine(folder, "20261211-101500-AB12", "session.json"), Bytes("record"));
            Assert.True(queue.Flush());
            Assert.Equal(0, queue.PendingCount);
            foreach (var name in names) Assert.Equal(name, File.ReadAllText(Path.Combine(folder, name)));
            Assert.Equal("record", File.ReadAllText(Path.Combine(folder, "20261211-101500-AB12", "session.json")));
            // Written atomically: nothing but the files is left in the folder.
            var files = Directory.GetFiles(folder).Select(file => Path.GetFileName(file)).OrderBy(name => name, StringComparer.Ordinal).ToList();
            Assert.Equal(names.OrderBy(name => name, StringComparer.Ordinal).ToList(), files);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void AFailingWriteIsReportedAndTheQueueGoesOn()
    {
        var recorder = new Recorder();
        using var gate = new ManualResetEventSlim(false);
        var queue = GatedQueue(recorder, gate);
        var folder = Path.Combine(Path.GetTempPath(), "writequeue-" + Guid.NewGuid().ToString("N"));
        queue.Enqueue(Path.Combine(folder, "bad.json"), Bytes("x"));
        queue.Enqueue(Path.Combine(folder, "good.json"), Bytes("y"));
        Assert.True(queue.Flush());
        Assert.Equal(new[] { "bad.json" }, recorder.Failures);
        Assert.Equal(new[] { "good.json" }, recorder.Names);
        // And later writes still go through.
        queue.Enqueue(Path.Combine(folder, "good.json"), Bytes("z"));
        Assert.True(queue.Flush());
        Assert.Equal(new[] { "y", "z" }, recorder.Texts("good.json"));
    }

    [Fact]
    public void TheLedgerIsSavedThroughTheQueue()
    {
        var folder = TemporaryFolder();
        try
        {
            var file = Path.Combine(folder, "usage.json");
            var ledger = new UsageLedger();
            ledger.AddDictation(new DateOnly(2026, 12, 11), 12, 4);
            var queue = new WriteQueue();
            ledger.Save(file, queue);
            Assert.True(queue.Flush());
            Assert.Equal(ledger.ToJson(), File.ReadAllText(file));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}

/// <summary>
/// A write that fails (an antivirus holds the file, the disk is full) is tried again. The macOS suite has the same cases.
/// </summary>
[Trait("Category", "Timing")]
public class WriteQueueRetryTests
{
    /// <summary>A disk that refuses the first writes, and what it was asked to write.</summary>
    private sealed class Disk(int refusals)
    {
        private readonly object _lock = new();
        private readonly List<string> _tries = new();
        private readonly List<string> _written = new();
        private int _refusals = refusals;
        private int _givenUp;
        /// <summary>Released at each refusal the queue goes on from.</summary>
        public SemaphoreSlim Retried { get; } = new(0);

        public void Write(byte[] bytes)
        {
            lock (_lock)
            {
                var text = System.Text.Encoding.UTF8.GetString(bytes);
                _tries.Add(text);
                if (_refusals > 0)
                {
                    _refusals--;
                    throw new IOException("in use");
                }
                _written.Add(text);
            }
        }

        public void NoteGivenUp()
        {
            lock (_lock) _givenUp++;
        }

        public List<string> Tries
        {
            get { lock (_lock) return _tries.ToList(); }
        }

        public List<string> Written
        {
            get { lock (_lock) return _written.ToList(); }
        }

        public int GivenUp
        {
            get { lock (_lock) return _givenUp; }
        }
    }

    private static WriteQueue Queue(Disk disk, params double[] delays) =>
        new((_, bytes) => disk.Write(bytes), (_, _) => disk.NoteGivenUp(), delays.Select(seconds => TimeSpan.FromSeconds(seconds)).ToList(), (_, _) => disk.Retried.Release());

    private static byte[] Bytes(string text) => System.Text.Encoding.UTF8.GetBytes(text);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "writequeue-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_folder, "session.json");

    /// <summary>Waits for <paramref name="condition"/>, ten seconds at most.</summary>
    private static void WaitFor(Func<bool> condition) => SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(10));

    [Fact]
    public void AWriteThatFailsTwiceGoesInOnTheThirdTry()
    {
        var disk = new Disk(2);
        var queue = Queue(disk, 0.02, 0.02, 0.02);
        queue.Enqueue(FilePath, Bytes("done"));
        WaitFor(() => disk.Written.Count > 0);
        Assert.Equal(new[] { "done", "done", "done" }, disk.Tries);
        Assert.Equal(new[] { "done" }, disk.Written);
        Assert.Equal(0, disk.GivenUp);
        Assert.True(queue.Flush());
    }

    [Fact]
    public void FlushTriesAgainWithinItsTime()
    {
        var disk = new Disk(2);
        // Longer than Flush has: its last try is as its time ends.
        var queue = Queue(disk, 0.05, 30);
        queue.Enqueue(FilePath, Bytes("done"));
        Assert.True(queue.Flush(TimeSpan.FromSeconds(0.5)));
        Assert.Equal(new[] { "done" }, disk.Written);
    }

    [Fact]
    public void FlushEndsInTimeWhenNothingHelps()
    {
        var disk = new Disk(int.MaxValue);
        var queue = Queue(disk, 0.05, 30, 30, 30);
        queue.Enqueue(FilePath, Bytes("done"));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.False(queue.Flush(TimeSpan.FromSeconds(0.3)));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10));
        Assert.Equal(1, queue.PendingCount);
    }

    [Fact]
    public void OneThatNeverGoesInIsGivenUpOnce()
    {
        var disk = new Disk(int.MaxValue);
        var queue = Queue(disk, 0.01, 0.01);
        queue.Enqueue(FilePath, Bytes("done"));
        WaitFor(() => disk.GivenUp > 0);
        Assert.Equal(3, disk.Tries.Count);
        Assert.Equal(1, disk.GivenUp);
        Assert.Equal(0, queue.PendingCount);
        Assert.True(queue.Flush());
    }

    [Fact]
    public void CancelDropsAFailedWriteToo()
    {
        var disk = new Disk(1);
        var queue = Queue(disk, 30);
        queue.Enqueue(FilePath, Bytes("deleted"));
        Assert.True(disk.Retried.Wait(TimeSpan.FromSeconds(10)));
        queue.Cancel(_folder);
        Assert.Equal(0, queue.PendingCount);
        // Flush would try at once what's still there.
        Assert.True(queue.Flush());
        Assert.Equal(new[] { "deleted" }, disk.Tries);
    }

    [Fact]
    public void OneCancelledWhileBeingWrittenIsNotTriedAgain()
    {
        var disk = new Disk(1);
        using var started = new ManualResetEventSlim(false);
        using var gate = new ManualResetEventSlim(false);
        var queue = new WriteQueue((_, bytes) =>
        {
            started.Set();
            gate.Wait(TimeSpan.FromSeconds(10));
            disk.Write(bytes);
        }, (_, _) => disk.NoteGivenUp(), [TimeSpan.Zero]);
        queue.Enqueue(FilePath, Bytes("deleted"));
        Assert.True(started.Wait(TimeSpan.FromSeconds(10)));
        queue.Cancel(_folder, TimeSpan.Zero);
        gate.Set();
        Assert.True(queue.Flush());
        Assert.Equal(new[] { "deleted" }, disk.Tries);
        Assert.Equal(0, disk.GivenUp);
    }

    [Fact]
    public void NewerBytesTakeAFailedWritesPlace()
    {
        var disk = new Disk(1);
        var queue = Queue(disk, 30);
        queue.Enqueue(FilePath, Bytes("recording"));
        Assert.True(disk.Retried.Wait(TimeSpan.FromSeconds(10)));
        queue.Enqueue(FilePath, Bytes("done"));
        Assert.True(queue.Flush());
        Assert.Equal(new[] { "recording", "done" }, disk.Tries);
        Assert.Equal(new[] { "done" }, disk.Written);
    }
}

/// <summary>
/// WO-129: <see cref="WriteQueue.Flush"/> at quit with the thread pool busy. The worker the queue asked the pool for is
/// queued behind blocked work items, so it never starts in time; Flush writes what it hasn't taken on its own thread.
/// Before WO-129, Flush only waited for the worker, and returned false. Alone in its collection: it holds the whole pool.
/// </summary>
[Collection("ThreadPool")]
[Trait("Category", "Timing")]
public class WriteQueuePoolTests
{
    [Fact]
    public void FlushWritesEvenWhenThePoolIsBusy()
    {
        ThreadPool.GetMinThreads(out var minWorkers, out var minPorts);
        // More blocked items than the pool has threads and adds in the time the test takes (it adds about one or two a
        // second once it's starved).
        var blocked = ThreadPool.ThreadCount + Environment.ProcessorCount + 64;
        using var release = new ManualResetEventSlim(false);
        using var finished = new CountdownEvent(blocked);
        // Kept in memory: the two seconds are the app's own, and a runner whose disk is slow to flush three files can use them up.
        var written = new System.Collections.Concurrent.ConcurrentQueue<(string Name, string Text)>();
        try
        {
            ThreadPool.SetMinThreads(1, minPorts);
            for (var i = 0; i < blocked; i++)
            {
                ThreadPool.UnsafeQueueUserWorkItem(_ =>
                {
                    release.Wait(TimeSpan.FromSeconds(30));
                    finished.Signal();
                }, null);
            }
            var queue = new WriteQueue((path, bytes) => written.Enqueue((Path.GetFileName(path), System.Text.Encoding.UTF8.GetString(bytes))));
            var names = new[] { "usage.json", "a.json", "b.json" };
            foreach (var name in names) queue.Enqueue(Path.Combine(Path.GetTempPath(), name), System.Text.Encoding.UTF8.GetBytes(name));
            Assert.True(queue.Flush(WriteQueue.DefaultWait));
            Assert.Equal(0, queue.PendingCount);
            // Each written once, in order, with its own bytes.
            Assert.Equal(names.Select(name => (name, name)), written);
        }
        finally
        {
            release.Set();
            finished.Wait(TimeSpan.FromSeconds(30));
            ThreadPool.SetMinThreads(minWorkers, minPorts);
        }
    }
}

/// <summary>Tests that hold the whole thread pool run alone, with nothing beside them (WO-129).</summary>
[CollectionDefinition("ThreadPool", DisableParallelization = true)]
public class ThreadPoolCollection
{
}
