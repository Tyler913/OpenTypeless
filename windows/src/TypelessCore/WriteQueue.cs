namespace TypelessCore;

/// <summary>
/// Writes the app's own small files (History's <c>session.json</c>, the usage ledger) off the UI thread, one at a time,
/// in the order they were first asked for (docs/DESIGN.md §Persistence).
/// <para>
/// The caller encodes the bytes (a snapshot of the record, on its own thread), so the worker never touches app state.
/// Only the newest bytes waiting for a file are kept: three saves of one record in a row are one write, with the last
/// bytes. <see cref="Cancel"/> drops what's waiting under a folder, and waits for a write already going there, before the
/// folder is removed, so a write can never bring a deleted dictation back. <see cref="Flush"/> writes what's waiting and
/// returns when it's done, or after at most two seconds (at quit). A write that fails is reported to the failure callback
/// and the queue goes on.
/// </para>
/// <para>
/// WO-129: <see cref="Flush"/> writes on its caller's thread whatever the worker hasn't taken yet, instead of waiting for
/// the thread pool to start the worker, so at quit a busy pool can't make the two seconds lose a write. The worker and
/// Flush take writes from the same list under the lock, one at a time: each write happens once, in order, and the one in
/// flight (whoever writes it) is what <see cref="Cancel"/> waits for.
/// </para>
/// <para>Every write is atomic, as before: a temporary file flushed to disk, then moved over the old one.</para>
/// </summary>
public sealed class WriteQueue
{
    /// <summary>How long <see cref="Flush"/> and <see cref="Cancel"/> wait at most.</summary>
    public static readonly TimeSpan DefaultWait = TimeSpan.FromSeconds(2);

    private static readonly StringComparer PathComparer =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly Action<string, byte[]> _write;
    private readonly Action<string, Exception>? _onFailure;

    /// <summary>Guards everything below; pulsed whenever a write ends.</summary>
    private readonly object _lock = new();
    /// <summary>Paths waiting to be written, in the order they were first asked for.</summary>
    private readonly List<string> _order = new();
    /// <summary>The newest bytes waiting for each path in <see cref="_order"/>.</summary>
    private readonly Dictionary<string, byte[]> _pending = new(PathComparer);
    /// <summary>The path being written now, by the worker or by <see cref="Flush"/>, if any. Only one at a time.</summary>
    private string? _inFlight;
    /// <summary>A drain is scheduled on the thread pool or running there.</summary>
    private bool _draining;

    /// <param name="write">Writes one file; throws what the file system throws. Defaults to <see cref="WriteAtomically"/>.</param>
    /// <param name="onFailure">Told of a write that threw (on the worker, or on <see cref="Flush"/>'s caller), with the path; the queue goes on.</param>
    public WriteQueue(Action<string, byte[]>? write = null, Action<string, Exception>? onFailure = null)
    {
        _write = write ?? WriteAtomically;
        _onFailure = onFailure;
    }

    /// <summary>Writes <paramref name="bytes"/> to <paramref name="path"/> soon, off the calling thread. Bytes still waiting for the same file are replaced.</summary>
    public void Enqueue(string path, byte[] bytes)
    {
        var key = Key(path);
        bool start;
        lock (_lock)
        {
            if (!_pending.ContainsKey(key)) _order.Add(key);
            _pending[key] = bytes;
            start = !_draining;
            _draining = true;
        }
        if (start) _ = Task.Run(Drain);
    }

    /// <summary>
    /// Drops every write waiting under <paramref name="folder"/> (or for the folder itself), and waits (at most
    /// <paramref name="timeout"/>, two seconds by default) for one already being written there to end, so the folder can
    /// be removed without a write coming after it.
    /// </summary>
    public void Cancel(string folder, TimeSpan? timeout = null)
    {
        var prefix = Key(folder);
        var deadline = DateTime.UtcNow + (timeout ?? DefaultWait);
        lock (_lock)
        {
            foreach (var key in _order.Where(key => IsUnder(key, prefix)).ToList())
            {
                _order.Remove(key);
                _pending.Remove(key);
            }
            while (_inFlight is { } current && IsUnder(current, prefix))
            {
                var left = deadline - DateTime.UtcNow;
                if (left <= TimeSpan.Zero || !Monitor.Wait(_lock, left)) break;
            }
        }
    }

    /// <summary>
    /// Writes everything waiting and returns once it's written (true), or after <paramref name="timeout"/>, two seconds by
    /// default (false). What the worker hasn't taken is written here, on the calling thread (WO-129); a write the worker
    /// has in flight is waited for. A write this thread has started is finished, even past the timeout.
    /// </summary>
    public bool Flush(TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? DefaultWait);
        while (true)
        {
            string path;
            byte[] bytes;
            lock (_lock)
            {
                while (true)
                {
                    if (_order.Count == 0 && _inFlight == null) return true;
                    var left = deadline - DateTime.UtcNow;
                    if (left <= TimeSpan.Zero) return false;
                    if (_inFlight == null) break;
                    // The worker is writing one: wait for it to end, then take the next if it hasn't.
                    if (!Monitor.Wait(_lock, left)) return _order.Count == 0 && _inFlight == null;
                }
                (path, bytes) = TakeNext();
            }
            WriteOne(path, bytes);
        }
    }

    /// <summary>Writes waiting for the worker (for tests and diagnostics).</summary>
    public int PendingCount
    {
        get { lock (_lock) return _order.Count; }
    }

    /// <summary>On the thread pool: writes what's waiting, oldest first, until nothing is.</summary>
    private void Drain()
    {
        while (true)
        {
            string path;
            byte[] bytes;
            lock (_lock)
            {
                // Flush is writing one on its caller's thread (WO-129): one write at a time, so wait for it to end.
                while (_inFlight != null) Monitor.Wait(_lock);
                if (_order.Count == 0)
                {
                    _draining = false;
                    Monitor.PulseAll(_lock);
                    return;
                }
                (path, bytes) = TakeNext();
            }
            WriteOne(path, bytes);
        }
    }

    /// <summary>Under the lock, with nothing in flight: takes the oldest waiting write and marks it in flight.</summary>
    private (string Path, byte[] Bytes) TakeNext()
    {
        var path = _order[0];
        _order.RemoveAt(0);
        var bytes = _pending[path];
        _pending.Remove(path);
        _inFlight = path;
        return (path, bytes);
    }

    /// <summary>Outside the lock: writes one file taken by <see cref="TakeNext"/>, reports a failure, and ends the write.</summary>
    private void WriteOne(string path, byte[] bytes)
    {
        try
        {
            _write(path, bytes);
        }
        catch (Exception e)
        {
            try { _onFailure?.Invoke(path, e); } catch (Exception) { }
        }
        finally
        {
            lock (_lock)
            {
                _inFlight = null;
                Monitor.PulseAll(_lock);
            }
        }
    }

    /// <summary>
    /// Replaces the file's contents: the folder made if it's gone, a temporary file next to it flushed to disk, then moved
    /// over the old one, so a power cut can't leave half a file. Throws what the file system throws.
    /// </summary>
    public static void WriteAtomically(string path, byte[] bytes)
    {
        if (Path.GetDirectoryName(path) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
        var temporary = path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temporary, path, overwrite: true);
    }

    private static string Key(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static bool IsUnder(string path, string prefix) =>
        string.Equals(path, prefix, PathComparison)
        || path.StartsWith(prefix + Path.DirectorySeparatorChar, PathComparison)
        || path.StartsWith(prefix + Path.AltDirectorySeparatorChar, PathComparison);
}
