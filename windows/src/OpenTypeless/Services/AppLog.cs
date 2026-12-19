using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Channels;
using TypelessCore;

namespace OpenTypeless.Services;

/// <summary>
/// The app's logs (docs/DESIGN.md §Diagnostics).
/// <para>
/// <see cref="Info"/>: a file a day in the data folder's <c>logs</c> folder (<c>logs\app-2026-12-19.log</c>, named for
/// the local day), always on, kept 7 days, like the macOS app's: one line per event, written off the UI thread by a
/// single reader of a channel (so a hung UI thread can still be written about), never throwing. A day's file stops at
/// 5 MB with one line saying so, so a runaway loop can't fill the disk. Only names, IDs, numbers, states and error kinds
/// go in, never anything dictated, typed, selected or copied, nor a key, a window title or a file name; every line is
/// redacted on top of that (see <see cref="Diagnostics.LogLine"/>).
/// </para>
/// <para>
/// <see cref="Debug"/>: hotkey and session detail, to the debugger output, and to <c>debug.log</c> in the data folder
/// when the <c>OPENTYPELESS_DEBUG</c> environment variable is set.
/// </para>
/// <para>
/// Also the unclean-exit marker: a <c>running</c> file written at launch and removed on a normal quit, its "last
/// responsive" time refreshed while the UI thread answers <c>StallWatch</c>'s pings. Found at the next launch, it means
/// that run ended some other way: it is kept as <c>unclean-exit</c> for the Updates section's footer and the report until
/// diagnostics are copied or 7 days pass.
/// </para>
/// <para>
/// And the UI thread's breadcrumb (<see cref="Step"/>, <see cref="During"/>): what it is doing now, which the hang watch
/// names when the UI thread stops answering.
/// </para>
/// </summary>
public static partial class AppLog
{
    private static readonly object Lock = new();
    private static readonly string? FilePath =
        Environment.GetEnvironmentVariable("OPENTYPELESS_DEBUG") != null ? Path.Combine(AppPaths.Support, "debug.log") : null;

    private readonly record struct Entry(long Milliseconds, string Category, string Message);

    private static readonly Channel<Entry> Pending = Channel.CreateUnbounded<Entry>(new UnboundedChannelOptions { SingleReader = true });
    private static readonly Task Drain = Task.Run(async () =>
    {
        await foreach (var entry in Pending.Reader.ReadAllAsync())
        {
            Append(Diagnostics.LogLine(entry.Milliseconds, entry.Category, entry.Message), entry.Milliseconds);
        }
    });

    /// <summary>The folder of daily files.</summary>
    public static string LogFolder => Path.Combine(AppPaths.Support, Diagnostics.LogFolder);
    /// <summary>Today's file (by the local day), the one being written; Show log selects it in Explorer.</summary>
    public static string LogPath => Path.Combine(LogFolder, Diagnostics.LogFileName(Day(Now)));
    private static string RunningPath => Path.Combine(AppPaths.Support, "running");
    private static string UncleanPath => Path.Combine(AppPaths.Support, "unclean-exit");

    /// <summary>Set by the app: shows the capsule's "Copied" after the report goes on the clipboard.</summary>
    public static Action? ShowCopied { get; set; }

    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary>The local day of <paramref name="milliseconds"/>, with the offset (summer time included) of that moment.</summary>
    private static string Day(long milliseconds)
    {
        var offset = (int)TimeZoneInfo.Local.GetUtcOffset(DateTimeOffset.FromUnixTimeMilliseconds(milliseconds)).TotalSeconds;
        return Diagnostics.LogDay(milliseconds, offset);
    }

    public static void Debug(string category, string text)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff} [{category}] {text}";
        System.Diagnostics.Debug.WriteLine(line);
        if (FilePath == null) return;
        lock (Lock)
        {
            try { File.AppendAllText(FilePath, line + Environment.NewLine); } catch (IOException) { }
        }
    }

    /// <summary>
    /// One event in the log. Only ever pass names, IDs, numbers, states and <see cref="Kind"/>, never text the user wrote
    /// or said. Any thread; never waits for the UI thread.
    /// </summary>
    public static void Info(string category, string message)
    {
        _ = Drain;
        Pending.Writer.TryWrite(new Entry(Now, category, message));
    }

    /// <summary>What went wrong, without the error's message: <c>http 429</c>, <c>timeout</c>, <c>offline (NoConnection)</c>.</summary>
    public static string Kind(Exception error) => ApiException.From(error).LogKind;

    // MARK: Breadcrumbs

    private sealed record Crumb(string Name, long Since);
    /// <summary>What the UI thread is doing now, with when it started (a <see cref="System.Diagnostics.Stopwatch"/> timestamp); read by the hang watch.</summary>
    private static volatile Crumb? _step;

    /// <summary>
    /// Marks what the UI thread does from now on (<c>"audio.start"</c>, <c>"paste"</c>), or that it's done (null), so
    /// that if it stops answering, the hang watch's <c>[perf] UI thread not responding for 10 s (doing: audio.start for
    /// 12 s)</c> says where. A short dotted name, never text, a title or a file name. Cheap (one write): fine around
    /// anything that might block, not inside per-key loops. Meant for the UI thread; across an <c>await</c> the step stays
    /// set while the UI thread runs other work, so mark the synchronous stretch (or use <see cref="During"/>).
    /// </summary>
    public static void Step(string? name) => _step = name is null ? null : new Crumb(name, System.Diagnostics.Stopwatch.GetTimestamp());

    /// <summary>
    /// Marks <paramref name="name"/> as the UI thread's step until the returned scope is disposed, then puts back the
    /// step there was before (so they nest): <c>using (AppLog.During("history.load")) { … }</c>.
    /// </summary>
    public static IDisposable During(string name)
    {
        var previous = _step;
        _step = new Crumb(name, System.Diagnostics.Stopwatch.GetTimestamp());
        return new StepScope(previous);
    }

    private sealed class StepScope(Crumb? previous) : IDisposable
    {
        private bool _done;
        public void Dispose()
        {
            if (_done) return;
            _done = true;
            _step = previous;
        }
    }

    /// <summary>The UI thread's step now and for how long, for the hang watch; null when none is marked.</summary>
    public static (string Name, TimeSpan For)? CurrentStep =>
        _step is { } step ? (step.Name, System.Diagnostics.Stopwatch.GetElapsedTime(step.Since)) : null;

    // MARK: Writing (on the drain, or under the lock)

    /// <summary>The day <see cref="_currentSize"/> and <see cref="_fullNoted"/> are for; null before the first line.</summary>
    private static string? _currentDay;
    private static long _currentSize;
    /// <summary>The day's file reached the cap and said so: nothing more is written to it.</summary>
    private static bool _fullNoted;

    private static void Append(string line, long milliseconds)
    {
        lock (Lock)
        {
            try
            {
                var today = Day(milliseconds);
                if (today != _currentDay)
                {
                    // The first line of a day (or of this run): the files past the 7 days go.
                    PrepareFolder();
                    _currentDay = today;
                    var file = new FileInfo(Path.Combine(LogFolder, Diagnostics.LogFileName(today)));
                    _currentSize = file.Exists ? file.Length : 0;
                    _fullNoted = false;
                }
                var bytes = Encoding.UTF8.GetBytes(line + "\n");
                switch (Diagnostics.LogWriteFor(_currentSize, bytes.Length, _fullNoted))
                {
                    case Diagnostics.LogWrite.Nothing:
                        return;
                    case Diagnostics.LogWrite.FullNote:
                        _fullNoted = true;
                        bytes = Encoding.UTF8.GetBytes(Diagnostics.LogLine(milliseconds, "app", Diagnostics.LogFullMessage) + "\n");
                        break;
                }
                var path = Path.Combine(LogFolder, Diagnostics.LogFileName(today));
                Directory.CreateDirectory(LogFolder);
                using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                stream.Write(bytes);
                _currentSize += bytes.Length;
            }
            catch (Exception)
            {
                // A full disk or a folder gone: the log is best effort.
            }
        }
    }

    /// <summary>
    /// Under the lock: makes the <c>logs</c> folder; the first time, moves the single <c>app.log</c> (and
    /// <c>app.1.log</c>) of earlier versions into it as the file of the day it was last written, so their lines go into
    /// the report and age out with the rest. Then deletes the daily files older than 7 days.
    /// </summary>
    private static void PrepareFolder()
    {
        var folder = LogFolder;
        if (!Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder);
            var old = new[] { Path.Combine(AppPaths.Support, "app.1.log"), Path.Combine(AppPaths.Support, "app.log") }
                .Where(File.Exists).ToList();
            if (old.Count > 0)
            {
                var written = new DateTimeOffset(File.GetLastWriteTimeUtc(old[^1])).ToUnixTimeMilliseconds();
                var target = Path.Combine(folder, Diagnostics.LogFileName(Day(written)));
                using (var output = new FileStream(target, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                {
                    foreach (var path in old) output.Write(File.ReadAllBytes(path));
                }
                foreach (var path in old) File.Delete(path);
            }
        }
        var now = Now;
        var offset = (int)TimeZoneInfo.Local.GetUtcOffset(DateTimeOffset.FromUnixTimeMilliseconds(now)).TotalSeconds;
        var names = Directory.EnumerateFiles(folder).Select(Path.GetFileName).OfType<string>();
        foreach (var name in Diagnostics.ExpiredLogFiles(names, now, offset))
        {
            try { File.Delete(Path.Combine(folder, name)); } catch (Exception) { }
        }
    }

    /// <summary>
    /// The log's last <paramref name="count"/> lines across the daily files, oldest first. Reads from today's file back
    /// only as far as it needs.
    /// </summary>
    public static List<string> Lines(int count = Diagnostics.ReportLogLines)
    {
        var tail = new List<string>();
        lock (Lock)
        {
            try
            {
                if (!Directory.Exists(LogFolder)) return tail;
                var names = Directory.EnumerateFiles(LogFolder).Select(Path.GetFileName).OfType<string>()
                    .Where(name => Diagnostics.LogDayOfFile(name) != null)
                    .OrderByDescending(name => name, StringComparer.Ordinal);
                foreach (var name in names)
                {
                    if (tail.Count >= count) break;
                    try
                    {
                        using var stream = new FileStream(Path.Combine(LogFolder, name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        using var reader = new StreamReader(stream, Encoding.UTF8);
                        tail.InsertRange(0, reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries));
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
        }
        return tail.Count > count ? tail.GetRange(tail.Count - count, count) : tail;
    }

    // MARK: Launch and quit

    private static string Version =>
        AppVersion.FromSystemVersion(typeof(AppLog).Assembly.GetName().Version ?? new Version(0, 0, 0)).ToString();

    private static string Architecture => RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();

    /// <summary>The <c>running</c> marker as written last, so the heartbeat and a crash keep its launch time. Under <see cref="Lock"/>.</summary>
    private static Diagnostics.UncleanExit? _marker;

    /// <summary>At launch: a <c>running</c> marker left by the previous run means it didn't quit normally; then this run's marker.</summary>
    public static void Launched()
    {
        try
        {
            if (File.Exists(RunningPath) && Diagnostics.ParseMarker(File.ReadAllText(RunningPath)) is { } exit)
            {
                File.WriteAllText(UncleanPath, Diagnostics.MarkerText(exit));
                Info("app", "quit unexpectedly: " + Diagnostics.UncleanExitSummary(exit));
            }
        }
        catch (Exception) { }
        WriteMarker(new Diagnostics.UncleanExit(Now));
        Info("app", $"launch {Version}, Windows {Environment.OSVersion.Version}, {Architecture}");
    }

    private static void WriteMarker(Diagnostics.UncleanExit marker)
    {
        lock (Lock)
        {
            _marker = marker;
            try { File.WriteAllText(RunningPath, Diagnostics.MarkerText(marker)); } catch (Exception) { }
        }
    }

    /// <summary>
    /// The UI thread answered (from <c>StallWatch</c>, at most every 30 s, never on the UI thread): the marker's "last
    /// responsive" time moves on, so a force-quit after a hang says when the hang began rather than when the app was
    /// launched.
    /// </summary>
    public static void Responsive()
    {
        Diagnostics.UncleanExit? marker;
        lock (Lock) marker = _marker;
        if (marker != null) WriteMarker(marker with { LastResponsive = Now });
    }

    /// <summary>
    /// An unhandled exception: its type, HResult and stack (never its message, which can quote a file name) go in the
    /// log at once, and in the marker, so the next launch can say what it was if this one doesn't survive it.
    /// </summary>
    public static void Crash(string source, Exception error)
    {
        var what = $"{error.GetType().FullName} 0x{error.HResult:X8}";
        var now = Now;
        Append(Diagnostics.LogLine(now, "crash", $"{source}: {what}\n{error.StackTrace}"), now);
        Diagnostics.UncleanExit? marker;
        lock (Lock) marker = _marker;
        if (marker != null && File.Exists(RunningPath)) WriteMarker(marker with { Detail = what, LastResponsive = now });
    }

    /// <summary>A normal quit (or Windows ending the session): what's still queued and a last line are written, then the marker goes.</summary>
    public static void Quit(string how)
    {
        Pending.Writer.TryComplete();
        try { Drain.Wait(TimeSpan.FromSeconds(1)); } catch (Exception) { }
        var now = Now;
        Append(Diagnostics.LogLine(now, "app", how), now);
        lock (Lock)
        {
            _marker = null;
            try { File.Delete(RunningPath); } catch (Exception) { }
        }
    }

    // MARK: The unclean exit and the report

    private static Diagnostics.UncleanExit? _uncleanExit;
    private static bool _uncleanExitRead;

    /// <summary>The last unclean exit, while it is still shown (read once, then remembered).</summary>
    public static Diagnostics.UncleanExit? UncleanExit()
    {
        lock (Lock)
        {
            try
            {
                if (!_uncleanExitRead)
                {
                    _uncleanExitRead = true;
                    _uncleanExit = File.Exists(UncleanPath) ? Diagnostics.ParseMarker(File.ReadAllText(UncleanPath)) : null;
                }
                if (_uncleanExit is { } exit && !Diagnostics.UncleanExitVisible(exit, Now))
                {
                    _uncleanExit = null;
                    File.Delete(UncleanPath);
                }
            }
            catch (Exception) { }
            return _uncleanExit;
        }
    }

    private static void ForgetUncleanExit()
    {
        lock (Lock)
        {
            _uncleanExit = null;
            _uncleanExitRead = true;
            try { File.Delete(UncleanPath); } catch (Exception) { }
        }
    }
}
