namespace TypelessCore;

/// <summary>
/// Writes the app's own small files (History's <c>session.json</c>, the usage ledger) off the UI thread, one at a time,
/// in the order they were first asked for (docs/DESIGN.md §Persistence).
/// <para>
/// The caller encodes the bytes (a snapshot of the record, on its own thread), so the worker never touches app state.
/// Only the newest bytes waiting for a file are kept: three saves of one record in a row are one write, with the last
/// bytes. <see cref="Cancel"/> drops what's waiting under a folder, and waits for a write already going there, before the
/// folder is removed, so a write can never bring a deleted dictation back. <see cref="Flush"/> writes what's waiting and
/// returns when it's done, or after at most two seconds (at quit).
/// </para>
/// <para>
/// A write that fails is tried again after each of the retry delays (an antivirus or an indexer may hold the file for a
/// moment, the disk may be full until the user makes room) while the others go on, unless newer bytes are asked for
/// meanwhile or <see cref="Cancel"/> covers it. Once it has failed after the last of them too it's given up and reported
/// to the failure callback. <see cref="Flush"/> doesn't wait for the worker's next try: it tries at once, then after the
/// same delays, and a last time when its own time is up.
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

    /// <summary>How long a failed write waits before each further try: about six seconds in all.</summary>
    public static readonly IReadOnlyList<TimeSpan> DefaultRetryDelays =
    [
        TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(800),
        TimeSpan.FromMilliseconds(1600), TimeSpan.FromMilliseconds(3200),
    ];

    /// <summary>A file's newest bytes, and how many tries at writing them have failed.</summary>
    private sealed record Item(string Path, byte[] Bytes, int Failures);

    /// <summary>
    /// A write that failed, waiting to be tried again. <c>Due</c>: when <see cref="Flush"/> may try it; the worker goes by
    /// its own timer (<see cref="RetryLater"/>). <c>Number</c> tells this wait from a later one for the same file.
    /// </summary>
    private sealed record Retry(Item Item, DateTime Due, int Number);

    private readonly Action<string, byte[]> _write;
    private readonly IReadOnlyList<TimeSpan> _retryDelays;
    private readonly Action<string, Exception>? _onRetry;
    private readonly Action<string, Exception>? _onFailure;

    /// <summary>Guards everything below; pulsed whenever a write ends.</summary>
    private readonly object _lock = new();
    /// <summary>Paths waiting to be written, in the order they were first asked for.</summary>
    private readonly List<string> _order = new();
    /// <summary>The newest bytes waiting for each path in <see cref="_order"/>.</summary>
    private readonly Dictionary<string, Item> _pending = new(PathComparer);
    /// <summary>Failed writes waiting to be tried again, by path. A path is here or in <see cref="_pending"/>, never in both.</summary>
    private readonly Dictionary<string, Retry> _retrying = new(PathComparer);
    private int _retryNumber;
    /// <summary>The path being written now, by the worker or by <see cref="Flush"/>, if any. Only one at a time.</summary>
    private string? _inFlight;
    /// <summary><see cref="Cancel"/> covered the write in flight: should it fail, it isn't tried again.</summary>
    private bool _inFlightCancelled;
    /// <summary>A drain is scheduled on the thread pool or running there.</summary>
    private bool _draining;

    /// <param name="write">Writes one file; throws what the file system throws. Defaults to <see cref="WriteAtomically"/>.</param>
    /// <param name="onFailure">Told of a write that was given up (on the worker, or on <see cref="Flush"/>'s caller), with the path; the queue goes on.</param>
    /// <param name="retryDelays">How long a failed write waits before each further try (none: it's given up at once). Defaults to <see cref="DefaultRetryDelays"/>.</param>
    /// <param name="onRetry">Told of a write that threw and will be tried again.</param>
    public WriteQueue(Action<string, byte[]>? write = null, Action<string, Exception>? onFailure = null,
                      IReadOnlyList<TimeSpan>? retryDelays = null, Action<string, Exception>? onRetry = null)
    {
        _write = write ?? WriteAtomically;
        _retryDelays = retryDelays ?? DefaultRetryDelays;
        _onRetry = onRetry;
        _onFailure = onFailure;
    }

    /// <summary>Writes <paramref name="bytes"/> to <paramref name="path"/> soon, off the calling thread. Bytes still waiting for the same file are replaced, also ones that failed and wait to be tried again.</summary>
    public void Enqueue(string path, byte[] bytes)
    {
        var key = Key(path);
        bool start;
        lock (_lock)
        {
            if (!_pending.ContainsKey(key)) _order.Add(key);
            _pending[key] = new Item(key, bytes, 0);
            _retrying.Remove(key);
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
            foreach (var key in _retrying.Keys.Where(key => IsUnder(key, prefix)).ToList()) _retrying.Remove(key);
            while (_inFlight is { } current && IsUnder(current, prefix))
            {
                _inFlightCancelled = true;
                var left = deadline - DateTime.UtcNow;
                if (left <= TimeSpan.Zero || !Monitor.Wait(_lock, left)) break;
            }
        }
    }

    /// <summary>
    /// Writes everything waiting and returns once it's written (true), or after <paramref name="timeout"/>, two seconds by
    /// default (false). What the worker hasn't taken is written here, on the calling thread (WO-129); a write the worker
    /// has in flight is waited for. A write this thread has started is finished, even past the timeout. One that failed
    /// before is tried at once, then after its delays, and a last time as the timeout ends.
    /// </summary>
    public bool Flush(TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? DefaultWait);
        var triedLast = false;
        lock (_lock) Requeue(_ => true);
        while (true)
        {
            Item item;
            lock (_lock)
            {
                while (_inFlight != null || _order.Count == 0)
                {
                    if (_inFlight == null && _retrying.Count == 0) return true;
                    var now = DateTime.UtcNow;
                    if (now >= deadline)
                    {
                        if (_inFlight != null || triedLast) return false;
                        triedLast = true;
                        Requeue(_ => true);
                        continue;
                    }
                    // The worker is writing one: wait for it to end, then take the next if it hasn't. Or only failed ones
                    // are left: wait for the first that's due.
                    var until = _inFlight == null ? _retrying.Values.Min(retry => retry.Due) : deadline;
                    if (until > deadline) until = deadline;
                    // A millisecond at least: a shorter wait is cut down to none, and this would spin.
                    if (until > now) Monitor.Wait(_lock, until - now + TimeSpan.FromMilliseconds(1));
                    now = DateTime.UtcNow;
                    Requeue(retry => retry.Due <= now);
                }
                if (DateTime.UtcNow >= deadline && !triedLast) return false;
                item = TakeNext();
            }
            WriteOne(item);
        }
    }

    /// <summary>Writes waiting for the worker, or to be tried again (for tests and diagnostics).</summary>
    public int PendingCount
    {
        get { lock (_lock) return _order.Count + _retrying.Count; }
    }

    /// <summary>On the thread pool: writes what's waiting, oldest first, until nothing is.</summary>
    private void Drain()
    {
        while (true)
        {
            Item item;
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
                item = TakeNext();
            }
            WriteOne(item);
        }
    }

    /// <summary>Under the lock, with nothing in flight: takes the oldest waiting write and marks it in flight.</summary>
    private Item TakeNext()
    {
        var path = _order[0];
        _order.RemoveAt(0);
        var item = _pending[path];
        _pending.Remove(path);
        _inFlight = path;
        _inFlightCancelled = false;
        return item;
    }

    /// <summary>
    /// Outside the lock: writes one file taken by <see cref="TakeNext"/>, and ends the write. One that failed waits to be
    /// tried again, or is given up and reported.
    /// </summary>
    private void WriteOne(Item item)
    {
        try
        {
            _write(item.Path, item.Bytes);
        }
        catch (Exception e)
        {
            var failures = item.Failures + 1;
            bool moot, retries;
            lock (_lock)
            {
                // Newer bytes are waiting, or its folder is going: nothing is lost with these.
                moot = _inFlightCancelled || _pending.ContainsKey(item.Path);
                retries = !moot && failures <= _retryDelays.Count;
                if (retries) RetryLater(item with { Failures = failures }, _retryDelays[failures - 1]);
            }
            try
            {
                if (retries) _onRetry?.Invoke(item.Path, e);
                else if (!moot) _onFailure?.Invoke(item.Path, e);
            }
            catch (Exception) { }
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

    /// <summary>Under the lock: keeps a failed write for another try after <paramref name="delay"/>.</summary>
    private void RetryLater(Item item, TimeSpan delay)
    {
        var number = ++_retryNumber;
        _retrying[item.Path] = new Retry(item, DateTime.UtcNow + delay, number);
        _ = Task.Run(async () =>
        {
            await Task.Delay(delay).ConfigureAwait(false);
            lock (_lock) Requeue(retry => retry.Number == number);
        });
    }

    /// <summary>Under the lock: the failed writes <paramref name="isDue"/> picks wait for the worker again, like any other.</summary>
    private void Requeue(Func<Retry, bool> isDue)
    {
        var due = _retrying.Values.Where(isDue).OrderBy(retry => retry.Number).ToList();
        if (due.Count == 0) return;
        foreach (var retry in due)
        {
            _retrying.Remove(retry.Item.Path);
            _order.Add(retry.Item.Path);
            _pending[retry.Item.Path] = retry.Item;
        }
        if (!_draining)
        {
            _draining = true;
            _ = Task.Run(Drain);
        }
        Monitor.PulseAll(_lock);
    }

    /// <summary>
    /// Replaces the file's contents: the folder made if it's gone, a temporary file next to it flushed to disk, then moved
    /// over the old one, so a power cut can't leave half a file. Throws what the file system throws.
    /// </summary>
    public static void WriteAtomically(string path, byte[] bytes)
    {
        if (Path.GetDirectoryName(path) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
        var temporary = path + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            // Half a file on a full disk, or one the move couldn't put in place: it mustn't stay behind.
            try { File.Delete(temporary); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    private static string Key(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static bool IsUnder(string path, string prefix) =>
        string.Equals(path, prefix, PathComparison)
        || path.StartsWith(prefix + Path.DirectorySeparatorChar, PathComparison)
        || path.StartsWith(prefix + Path.AltDirectorySeparatorChar, PathComparison);
}
