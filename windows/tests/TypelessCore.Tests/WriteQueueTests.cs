namespace TypelessCore.Tests;

/// <summary>
/// History and the usage ledger are written off the UI thread by one queue: the newest bytes win, a deleted folder gets
/// no write after it, everything is written at quit, and one failing write doesn't stop the others. The macOS suite has
/// the same four cases.
/// </summary>
public class WriteQueueTests
{
    /// <summary>
    /// How long a test lets <see cref="WriteQueue.Flush"/> wait: the app's 2 s is for quitting, and a busy CI runner's
    /// thread pool took longer to start the worker (3.18.0's en-US run: FlushWritesEverythingToDisk). It returns as soon
    /// as the writes are done.
    /// </summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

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
        Assert.True(queue.Flush(Patience));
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
        Assert.True(queue.Flush(Patience));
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
            Assert.True(queue.Flush(Patience));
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
        Assert.True(queue.Flush(Patience));
        Assert.Equal(new[] { "bad.json" }, recorder.Failures);
        Assert.Equal(new[] { "good.json" }, recorder.Names);
        // And later writes still go through.
        queue.Enqueue(Path.Combine(folder, "good.json"), Bytes("z"));
        Assert.True(queue.Flush(Patience));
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
            Assert.True(queue.Flush(Patience));
            Assert.Equal(ledger.ToJson(), File.ReadAllText(file));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
