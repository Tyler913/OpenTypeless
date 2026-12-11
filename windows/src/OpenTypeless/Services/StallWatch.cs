using System.Diagnostics;
using System.Globalization;
using Microsoft.UI.Dispatching;

namespace OpenTypeless.Services;

/// <summary>
/// Notes in <c>app.log</c> when the UI thread was blocked (docs/DESIGN.md §Diagnostics), so a report of "typing lagged"
/// can be checked, as the macOS app does for its main thread.
/// <para>
/// A timer on the thread pool sends the UI thread a ping every 100 ms, one at a time. A ping that runs 250 ms or more
/// after it was sent means the thread was blocked that long: <c>[perf] UI thread blocked 612 ms</c>. At most one line per
/// 10 s; the stalls in between are counted into the next line (", 3 more since"). Only the time goes in, never text, a
/// window title or an app name. Started a few seconds after launch, so the launch itself isn't reported; never in the UI
/// snapshots; stopped at quit.
/// </para>
/// </summary>
public sealed class StallWatch
{
    public static StallWatch Shared { get; } = new();

    /// <summary>How often the UI thread is pinged.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(100);
    /// <summary>A ping that waited this long is a stall.</summary>
    private static readonly TimeSpan Threshold = TimeSpan.FromMilliseconds(250);
    /// <summary>At most one line this often.</summary>
    private static readonly TimeSpan MinimumGap = TimeSpan.FromSeconds(10);
    /// <summary>How long after <see cref="Start"/> the first ping goes.</summary>
    private static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(3);

    /// <summary>Guards everything below.</summary>
    private readonly object _lock = new();
    private System.Threading.Timer? _timer;
    private DispatcherQueue? _dispatcher;
    /// <summary>A ping was sent and hasn't run yet.</summary>
    private bool _waiting;
    /// <summary>When the last line was written (a <see cref="Stopwatch"/> timestamp); null before the first.</summary>
    private long? _lastLine;
    /// <summary>Stalls since the last line that got no line of their own.</summary>
    private int _unreported;

    private StallWatch() { }

    /// <summary>Starts pinging <paramref name="dispatcher"/>'s thread (the UI thread) after a few seconds.</summary>
    public void Start(DispatcherQueue dispatcher)
    {
        if (Program.SnapshotDirectory != null) return;
        lock (_lock)
        {
            if (_timer != null) return;
            _dispatcher = dispatcher;
            _timer = new System.Threading.Timer(_ => Tick(), null, StartDelay, Interval);
        }
    }

    /// <summary>Stops pinging (at quit, which takes the UI thread for a moment on purpose).</summary>
    public void Stop()
    {
        lock (_lock)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    /// <summary>On the thread pool: pings the UI thread, unless the last ping hasn't run yet (it's still blocked: measured when it runs).</summary>
    private void Tick()
    {
        DispatcherQueue dispatcher;
        long sent;
        lock (_lock)
        {
            if (_timer == null || _waiting || _dispatcher == null) return;
            _waiting = true;
            dispatcher = _dispatcher;
            sent = Stopwatch.GetTimestamp();
        }
        if (!dispatcher.TryEnqueue(() => Answered(Stopwatch.GetElapsedTime(sent))))
        {
            // The UI thread is shutting down.
            lock (_lock) _waiting = false;
        }
    }

    /// <summary>On the UI thread: the ping ran <paramref name="blocked"/> after it was sent. Only queues a log line.</summary>
    private void Answered(TimeSpan blocked)
    {
        string line;
        lock (_lock)
        {
            _waiting = false;
            if (_timer == null || blocked < Threshold) return;
            var now = Stopwatch.GetTimestamp();
            if (_lastLine is { } last && Stopwatch.GetElapsedTime(last, now) < MinimumGap)
            {
                _unreported++;
                return;
            }
            var milliseconds = (int)Math.Round(blocked.TotalMilliseconds, MidpointRounding.AwayFromZero);
            line = "UI thread blocked " + milliseconds.ToString(CultureInfo.InvariantCulture) + " ms"
                   + (_unreported > 0 ? ", " + _unreported.ToString(CultureInfo.InvariantCulture) + " more since" : "");
            _lastLine = now;
            _unreported = 0;
        }
        AppLog.Info("perf", line);
    }
}
