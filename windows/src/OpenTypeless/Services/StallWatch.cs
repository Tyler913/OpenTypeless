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
/// snapshots; stopped at quit. Paused while the PC sleeps (<see cref="Pause"/>, <see cref="Resume"/>), and a reading over
/// <see cref="LongestReading"/> is dropped all the same: a ping sent just before sleep can run after it, and on some PCs
/// the clock counts the sleep too.
/// </para>
/// </summary>
public sealed class StallWatch
{
    public static StallWatch Shared { get; } = new();

    /// <summary>How often the UI thread is pinged.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(100);
    /// <summary>A ping that waited this long is a stall.</summary>
    private static readonly TimeSpan Threshold = TimeSpan.FromMilliseconds(250);
    /// <summary>
    /// A ping that waited longer than this wasn't a stall but a sleep, so it isn't logged. Equal to the mac app's
    /// <c>StallWatch.longestReading</c>.
    /// </summary>
    public static readonly TimeSpan LongestReading = TimeSpan.FromSeconds(60);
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
    /// <summary>Paused for sleep (see <see cref="Pause"/>): <see cref="Resume"/> starts it again.</summary>
    private bool _paused;
    /// <summary>Counts starts, so a ping sent before a pause that runs after the resume is ignored.</summary>
    private int _generation;

    private StallWatch() { }

    /// <summary>Starts pinging <paramref name="dispatcher"/>'s thread (the UI thread) after a few seconds.</summary>
    public void Start(DispatcherQueue dispatcher)
    {
        if (Program.SnapshotDirectory != null) return;
        lock (_lock)
        {
            if (_timer != null) return;
            _dispatcher = dispatcher;
            _paused = false;
            Begin();
        }
    }

    /// <summary>Under the lock: starts the timer, as a new generation, a few seconds from now.</summary>
    private void Begin()
    {
        _generation++;
        _waiting = false;
        _timer = new System.Threading.Timer(_ => Tick(), null, StartDelay, Interval);
    }

    /// <summary>The PC is going to sleep (<c>PBT_APMSUSPEND</c>): no pings until <see cref="Resume"/>.</summary>
    public void Pause()
    {
        lock (_lock)
        {
            if (_timer == null) return;
            _timer.Dispose();
            _timer = null;
            _paused = true;
        }
    }

    /// <summary>The PC woke (<c>PBT_APMRESUMEAUTOMATIC</c>): pings again after a few seconds, if it was paused for sleep.</summary>
    public void Resume()
    {
        lock (_lock)
        {
            if (!_paused || _timer != null || _dispatcher == null) return;
            _paused = false;
            Begin();
        }
    }

    /// <summary>Stops pinging (at quit, which takes the UI thread for a moment on purpose).</summary>
    public void Stop()
    {
        lock (_lock)
        {
            _timer?.Dispose();
            _timer = null;
            _paused = false;
        }
    }

    /// <summary>On the thread pool: pings the UI thread, unless the last ping hasn't run yet (it's still blocked: measured when it runs).</summary>
    private void Tick()
    {
        DispatcherQueue dispatcher;
        long sent;
        int generation;
        lock (_lock)
        {
            if (_timer == null || _waiting || _dispatcher == null) return;
            _waiting = true;
            dispatcher = _dispatcher;
            sent = Stopwatch.GetTimestamp();
            generation = _generation;
        }
        if (!dispatcher.TryEnqueue(() => Answered(Stopwatch.GetElapsedTime(sent), generation)))
        {
            // The UI thread is shutting down.
            lock (_lock) _waiting = false;
        }
    }

    /// <summary>On the UI thread: the ping ran <paramref name="blocked"/> after it was sent. Only queues a log line.</summary>
    private void Answered(TimeSpan blocked, int generation)
    {
        string line;
        lock (_lock)
        {
            // A ping from before a pause: the resume has already started a new round.
            if (generation != _generation) return;
            _waiting = false;
            if (_timer == null || blocked < Threshold || blocked > LongestReading) return;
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
