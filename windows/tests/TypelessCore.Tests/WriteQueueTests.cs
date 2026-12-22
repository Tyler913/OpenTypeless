namespace TypelessCore.Tests;

/// <summary>
/// History and the usage ledger are written off the UI thread by one queue: the newest bytes win, a deleted folder gets
/// no write after it, everything is written at quit, and one failing write doesn't stop the others. The macOS suite has
/// the same four cases.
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
        }, (path, _) => recorder.Failed(path));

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
        var folder = Path.Combine(Path.GetTempPath(), "writequeue-" + Guid.NewGuid().ToString("N"));
        ThreadPool.GetMinThreads(out var minWorkers, out var minPorts);
        // More blocked items than the pool has threads and adds in the time the test takes (it adds about one or two a
        // second once it's starved).
        var blocked = ThreadPool.ThreadCount + Environment.ProcessorCount + 64;
        using var release = new ManualResetEventSlim(false);
        using var finished = new CountdownEvent(blocked);
        var writers = new System.Collections.Concurrent.ConcurrentBag<int>();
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
            var queue = new WriteQueue((path, bytes) =>
            {
                writers.Add(Environment.CurrentManagedThreadId);
                WriteQueue.WriteAtomically(path, bytes);
            });
            var names = new[] { "usage.json", "a.json", "b.json" };
            foreach (var name in names) queue.Enqueue(Path.Combine(folder, name), System.Text.Encoding.UTF8.GetBytes(name));
            Assert.True(queue.Flush(WriteQueue.DefaultWait));
            Assert.Equal(0, queue.PendingCount);
            foreach (var name in names) Assert.Equal(name, File.ReadAllText(Path.Combine(folder, name)));
            // Each written once.
            Assert.Equal(names.Length, writers.Count);
        }
        finally
        {
            release.Set();
            finished.Wait(TimeSpan.FromSeconds(30));
            ThreadPool.SetMinThreads(minWorkers, minPorts);
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }
}

/// <summary>Tests that hold the whole thread pool run alone, with nothing beside them (WO-129).</summary>
[CollectionDefinition("ThreadPool", DisableParallelization = true)]
public class ThreadPoolCollection
{
}
