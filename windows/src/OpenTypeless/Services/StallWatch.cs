using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using TypelessCore;

namespace OpenTypeless.Services;

/// <summary>
/// Notes in the log when the UI thread was blocked (docs/DESIGN.md §Diagnostics), so a report of "typing lagged" or "it
/// froze" can be checked, as the macOS app does for its main thread.
/// <para>
/// A timer on the thread pool sends the UI thread a ping every 100 ms, one at a time, when the UI thread has run since the
/// last look: a thread that hasn't used a cycle (<c>QueryThreadCycleTime</c>) since was waiting for messages, not blocked,
/// and waking it for nothing ten times a second was most of the idle app's work. After a second of that the looks are
/// every 500 ms, and the first ping after a quiet look counts from at most 100 ms back, as the ping a 100 ms timer would
/// have sent. A ping that runs 250 ms or more after it was sent means the thread was blocked that long:
/// <c>[perf] UI thread blocked 612 ms</c>. At most one line per
/// 10 s; the stalls in between are counted into the next line (", 3 more since"). Only the time goes in, never text, a
/// window title or an app name.
/// </para>
/// <para>
/// A ping that doesn't come back is written about while it's still out, from the thread pool, which needs nothing from
/// the UI thread: <c>[perf] UI thread not responding for 2 s (doing: audio.start for 2 s)</c> at 2 s, 10 s, 30 s and
/// every 60 s after (<see cref="Diagnostics.HangLineDue"/>), with the UI thread's breadcrumb (<see cref="AppLog.Step"/>),
/// so a hang that ends in a force-quit still leaves where it was stuck. Its "blocked" line follows if it ever comes back,
/// however long that took. Each answer also refreshes the unclean-exit marker's "last responsive" time, at most every
/// 30 s (<see cref="AppLog.Responsive"/>).
/// </para>
/// <para>
/// Started a few seconds after launch, so the launch itself isn't reported; never in the UI snapshots; stopped at quit.
/// Paused while the PC sleeps (<see cref="Pause"/>, <see cref="Resume"/>). A sleep that wasn't announced shows as the
/// timer itself having stopped (<see cref="SleepGap"/> between two ticks): the ping then out is forgotten rather than
/// reported. And a reading over <see cref="LongestReading"/> that no "not responding" line was written for is dropped
/// all the same: a ping sent just before sleep can run after it, and on some PCs the clock counts the sleep too.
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
    /// <summary>
    /// Two ticks this far apart mean the timer itself was stopped (the PC slept without saying so, or the process was
    /// suspended), not the UI thread: what's out then isn't a hang.
    /// </summary>
    private static readonly TimeSpan SleepGap = TimeSpan.FromSeconds(5);
    /// <summary>How often the UI thread is looked at once it has been quiet for <see cref="QuietTicksBeforeSlow"/> looks.</summary>
    private static readonly TimeSpan QuietInterval = TimeSpan.FromMilliseconds(500);
    private const int QuietTicksBeforeSlow = 10;
    /// <summary>
    /// The cycles the dispatcher may still spend after a ping's answer has read the count (about half a millisecond):
    /// within them, the next look takes the thread for quiet, else every ping would bring on the next.
    /// </summary>
    private const ulong AnswerSlack = 2_000_000;

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint OpenThread(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint threadId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryThreadCycleTime(nint thread, out ulong cycles);

    private const uint ThreadQueryLimitedInformation = 0x0800;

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
    /// <summary>When the ping out was sent (a <see cref="Stopwatch"/> timestamp).</summary>
    private long _sentAt;
    /// <summary>"Not responding" lines written about the ping out.</summary>
    private int _hangLines;
    /// <summary>The last tick (a <see cref="Stopwatch"/> timestamp), to tell the timer itself having stopped.</summary>
    private long? _lastTick;
    /// <summary>The last "last responsive" refresh of the marker (a <see cref="Stopwatch"/> timestamp).</summary>
    private long? _lastHeartbeat;
    /// <summary>The UI thread, to read its cycle count from the thread pool; 0 when it couldn't be opened (then every look pings).</summary>
    private nint _uiThread;
    /// <summary>The UI thread's cycle count at the last look, or at the last answer (<see cref="_afterAnswer"/>).</summary>
    private ulong _cycles;
    private bool _afterAnswer;
    /// <summary>Looks in a row that found the UI thread quiet; from <see cref="QuietTicksBeforeSlow"/> on, they're slower.</summary>
    private int _quietTicks;
    private bool _slow;

    private StallWatch() { }

    /// <summary>Starts pinging <paramref name="dispatcher"/>'s thread (the UI thread) after a few seconds.</summary>
    public void Start(DispatcherQueue dispatcher)
    {
        if (Program.SnapshotDirectory != null) return;
        lock (_lock)
        {
            if (_timer != null) return;
            _dispatcher = dispatcher;
            // On the UI thread (App.OnLaunched): its own ID.
            if (_uiThread == 0) _uiThread = OpenThread(ThreadQueryLimitedInformation, false, GetCurrentThreadId());
            _paused = false;
            Begin();
        }
    }

    /// <summary>Under the lock: starts the timer, as a new generation, a few seconds from now.</summary>
    private void Begin()
    {
        _generation++;
        _waiting = false;
        _hangLines = 0;
        _lastTick = null;
        _quietTicks = 0;
        _slow = false;
        _afterAnswer = false;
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
            _hangLines = 0;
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

    /// <summary>
    /// On the thread pool: pings the UI thread, unless the last ping hasn't run yet: then it's still blocked, measured
    /// when the ping runs, and written about now if it's been out long enough.
    /// </summary>
    private void Tick()
    {
        DispatcherQueue dispatcher;
        long sent;
        int generation;
        string? hang = null;
        lock (_lock)
        {
            if (_timer == null || _dispatcher == null) return;
            var now = Stopwatch.GetTimestamp();
            var previous = _lastTick;
            if (_lastTick is { } last && Stopwatch.GetElapsedTime(last, now) > SleepGap)
            {
                // The timer itself stopped: whatever ping is out was waiting through that, not on a busy UI thread.
                _generation++;
                _waiting = false;
                _hangLines = 0;
            }
            _lastTick = now;
            if (_waiting)
            {
                var outstanding = Stopwatch.GetElapsedTime(_sentAt, now).TotalSeconds;
                if (!Diagnostics.HangLineDue(outstanding, _hangLines)) return;
                _hangLines++;
                var step = AppLog.CurrentStep;
                hang = Diagnostics.HangMessage("UI thread", outstanding, step?.Name, step?.For.TotalSeconds);
            }
            else
            {
                if (UiCycles() is { } cycles)
                {
                    var ran = cycles - _cycles > (_afterAnswer ? AnswerSlack : 0);
                    _cycles = cycles;
                    _afterAnswer = false;
                    if (!ran)
                    {
                        // Waiting for messages since the last look: nothing to ping.
                        if (++_quietTicks >= QuietTicksBeforeSlow && !_slow)
                        {
                            _slow = true;
                            _timer.Change(QuietInterval, QuietInterval);
                        }
                        return;
                    }
                }
                // From a quiet look, the ping a 100 ms timer would have sent: at most 100 ms back, never before that look.
                var from = now;
                if (_slow && previous is { } before)
                    from = Math.Max(before, now - (long)(Interval.TotalSeconds * Stopwatch.Frequency));
                if (_slow)
                {
                    _slow = false;
                    _timer.Change(Interval, Interval);
                }
                _quietTicks = 0;
                _waiting = true;
                _sentAt = from;
                _hangLines = 0;
            }
            dispatcher = _dispatcher;
            sent = _sentAt;
            generation = _generation;
        }
        if (hang != null)
        {
            AppLog.Info("perf", hang);
            return;
        }
        if (!dispatcher.TryEnqueue(() => Answered(Stopwatch.GetElapsedTime(sent), generation)))
        {
            // The UI thread is shutting down.
            lock (_lock) _waiting = false;
        }
    }

    /// <summary>The UI thread's cycle count so far; null when it can't be read.</summary>
    private ulong? UiCycles() => _uiThread != 0 && QueryThreadCycleTime(_uiThread, out var cycles) ? cycles : null;

    /// <summary>On the UI thread: the ping ran <paramref name="blocked"/> after it was sent. Only queues a log line.</summary>
    private void Answered(TimeSpan blocked, int generation)
    {
        string line;
        var heartbeat = false;
        lock (_lock)
        {
            // A ping from before a pause: the resume has already started a new round.
            if (generation != _generation) return;
            _waiting = false;
            // What the thread has run so far, this ping included: the next look sees whether it ran again.
            if (UiCycles() is { } cycles)
            {
                _cycles = cycles;
                _afterAnswer = true;
            }
            var now = Stopwatch.GetTimestamp();
            if (_lastHeartbeat is not { } beat || Stopwatch.GetElapsedTime(beat, now) >= Diagnostics.HeartbeatInterval)
            {
                _lastHeartbeat = now;
                heartbeat = true;
            }
            // Written about while it was out: it was a hang, not a sleep, however long it took.
            var wasHang = _hangLines > 0;
            _hangLines = 0;
            if (_timer == null || blocked < Threshold || (blocked > LongestReading && !wasHang))
            {
                line = "";
            }
            else if (!wasHang && _lastLine is { } last && Stopwatch.GetElapsedTime(last, now) < MinimumGap)
            {
                _unreported++;
                line = "";
            }
            else
            {
                var milliseconds = (long)Math.Round(blocked.TotalMilliseconds, MidpointRounding.AwayFromZero);
                line = "UI thread blocked " + milliseconds.ToString(CultureInfo.InvariantCulture) + " ms"
                       + (_unreported > 0 ? ", " + _unreported.ToString(CultureInfo.InvariantCulture) + " more since" : "");
                _lastLine = now;
                _unreported = 0;
            }
        }
        // The marker is a file: written off the UI thread.
        if (heartbeat) ThreadPool.QueueUserWorkItem(_ => AppLog.Responsive());
        if (line.Length > 0) AppLog.Info("perf", line);
    }
}
