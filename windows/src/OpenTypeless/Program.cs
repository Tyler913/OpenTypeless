using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace OpenTypeless;

public static class Program
{
    private const string MutexName = @"Local\OpenTypeless.SingleInstance";
    private const string ActivateEventName = @"Local\OpenTypeless.Activate";

    /// <summary><c>OpenTypeless.exe --snapshot-ui &lt;dir&gt;</c> renders every settings page, the popover and the HUD states to PNGs.</summary>
    public static string? SnapshotDirectory { get; private set; }

    /// <summary><c>OpenTypeless.exe --measure-ui &lt;file.json&gt;</c> times the settings window and its pages (WO-208, see <c>UIMeasure</c>).</summary>
    public static string? MeasureFile { get; private set; }

    /// <summary>
    /// <c>OpenTypeless.exe --measure-idle &lt;file.json&gt;</c> launches as usual and measures the launch and the idle app
    /// (see <c>IdleMeasure</c>).
    /// </summary>
    public static string? IdleMeasureFile { get; private set; }

    /// <summary>
    /// <c>OpenTypeless.exe --measure-soak &lt;file.json&gt; [--soak-runs 100] [--recording-audio &lt;long.wav&gt;]</c> launches as
    /// usual and dictates through the app's own session, recorder, history and capsule, the microphone replaced by
    /// OPENTYPELESS_TEST_AUDIO (see <c>SoakMeasure</c>).
    /// </summary>
    public static string? SoakMeasureFile { get; private set; }
    public static int SoakRuns { get; private set; } = 100;
    public static string? SoakRecordingAudio { get; private set; }

    /// <summary>
    /// <c>OpenTypeless.exe --check-paste &lt;file.json&gt; &lt;window title&gt;</c> pastes into that window a few times and
    /// tells how each ended (see <c>PasteCheck</c>).
    /// </summary>
    public static (string File, string Target)? PasteCheck { get; private set; }

    /// <summary>
    /// <c>OpenTypeless.exe --mouse-probe &lt;file.txt&gt; [seconds | --simulate]</c> writes what each mouse button pressed sends, or
    /// presses some itself and checks what comes of them (see <c>MouseProbe</c>).
    /// </summary>
    public static (string File, double Seconds, bool Simulate)? MouseProbe { get; private set; }

    /// <summary>Launched as usual to be measured on CI's runner: no login entry, no update check there.</summary>
    public static bool MeasuresLaunch => IdleMeasureFile != null || SoakMeasureFile != null;

    /// <summary>The exit code of either.</summary>
    internal static int SnapshotExitCode { get; set; }

    /// <summary>Started by the login Run entry rather than by the user.</summary>
    public static bool LaunchedAtLogin { get; private set; }

    /// <summary>Opened again by Windows after a crash or a hang (see <see cref="Services.CrashRestarter"/>): nobody asked for a window.</summary>
    public static bool RestartedAfterCrash { get; private set; }

    /// <summary>Raised (on a background thread) when a second copy of the app is launched.</summary>
    public static event Action? ActivationRequested;

    /// <summary>Raised (on a background thread) with an opentypeless:// link that a later launch handed over (see <see cref="Services.LinkProtocol"/>).</summary>
    public static event Action<string>? LinkRequested;

    /// <summary>The opentypeless:// link this copy was launched with, for the app to follow once it's up.</summary>
    public static string? LaunchLink { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        // Started by the updater from a freshly downloaded copy: install it over the running one, no UI.
        if (args.Contains(Services.UpdateInstaller.Argument)) return Services.UpdateInstaller.Run(args);

        LogExceptionsWhenDebugging();

        var snapshot = Array.IndexOf(args, "--snapshot-ui");
        if (snapshot >= 0 && snapshot + 1 < args.Length) SnapshotDirectory = Path.GetFullPath(args[snapshot + 1]);
        var measure = Array.IndexOf(args, "--measure-ui");
        if (measure >= 0 && measure + 1 < args.Length) MeasureFile = Path.GetFullPath(args[measure + 1]);
        var idle = Array.IndexOf(args, "--measure-idle");
        if (idle >= 0 && idle + 1 < args.Length) IdleMeasureFile = Path.GetFullPath(args[idle + 1]);
        var soak = Array.IndexOf(args, "--measure-soak");
        if (soak >= 0 && soak + 1 < args.Length) SoakMeasureFile = Path.GetFullPath(args[soak + 1]);
        var soakRuns = Array.IndexOf(args, "--soak-runs");
        if (soakRuns >= 0 && soakRuns + 1 < args.Length && int.TryParse(args[soakRuns + 1], out var runs) && runs > 0) SoakRuns = runs;
        var recording = Array.IndexOf(args, "--recording-audio");
        if (recording >= 0 && recording + 1 < args.Length) SoakRecordingAudio = Path.GetFullPath(args[recording + 1]);
        var paste = Array.IndexOf(args, "--check-paste");
        if (paste >= 0 && paste + 2 < args.Length) PasteCheck = (Path.GetFullPath(args[paste + 1]), args[paste + 2]);
        var mouse = Array.IndexOf(args, "--mouse-probe");
        if (mouse >= 0 && mouse + 1 < args.Length)
        {
            var seconds = mouse + 2 < args.Length && double.TryParse(args[mouse + 2], System.Globalization.CultureInfo.InvariantCulture, out var given) ? given : 20;
            MouseProbe = (Path.GetFullPath(args[mouse + 1]), Math.Max(1, seconds), args.Contains("--simulate"));
        }
        LaunchedAtLogin = args.Contains("--autostart");
        RestartedAfterCrash = args.Contains(TypelessCore.CrashRestart.Argument);
        LaunchLink = Services.LinkProtocol.LinkIn(args);

        Mutex? mutex = null;
        if (SnapshotDirectory == null && MeasureFile == null && PasteCheck == null && MouseProbe == null)
        {
            // One copy per user session: launching again just brings up the settings of the running one.
            mutex = new Mutex(true, MutexName, out var created);
            // The copy that crashed may not be quite gone yet.
            if (!created && RestartedAfterCrash) created = TakesOver(mutex);
            if (!created)
            {
                // The user was quicker and has the app open: it stays as it is.
                if (RestartedAfterCrash) return 0;
                // A link goes to the running copy, which follows it without coming to the front.
                if (LaunchLink is { } link && Services.LinkProtocol.Forward(link)) return 0;
                try
                {
                    using var activate = EventWaitHandle.OpenExisting(ActivateEventName);
                    activate.Set();
                }
                catch (WaitHandleCannotBeOpenedException) { }
                return 0;
            }
            var signal = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
            new Thread(() =>
            {
                while (signal.WaitOne()) ActivationRequested?.Invoke();
            }) { IsBackground = true, Name = "OpenTypeless activation" }.Start();
            Services.LinkProtocol.Listen(link => LinkRequested?.Invoke(link));
            // app.log's launch line, and the previous run's marker if it didn't quit normally (see AppLog). Only the copy
            // that runs: a second launch that just activates this one mustn't touch the marker.
            Services.AppLog.Launched();
            // A line per provider request (TypelessCore has no log of its own).
            TypelessCore.NetLog.Sink = line => Services.AppLog.Info("net", line);
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                if (e.ExceptionObject is Exception error) Services.AppLog.Crash("domain", error);
            };
        }

        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(p =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            _ = new App();
        });
        GC.KeepAlive(mutex);
        return SnapshotExitCode;
    }

    /// <summary>Waits for the copy that holds <paramref name="mutex"/> to end; false when it's there to stay.</summary>
    private static bool TakesOver(Mutex mutex)
    {
        try
        {
            return mutex.WaitOne(TimeSpan.FromSeconds(10));
        }
        catch (AbandonedMutexException)
        {
            return true; // it ended without letting go, and this copy has it now
        }
    }

    [ThreadStatic] private static bool _loggingException;

    /// <summary>
    /// With OPENTYPELESS_DEBUG set, every exception goes to debug.log with where it was thrown, even one that's caught.
    /// An exception thrown in a DispatcherQueue callback never reaches Application.UnhandledException: WinUI ends the
    /// process with 0xC000027B from CoreMessagingXP.dll, and this is the only trace of what was thrown.
    /// </summary>
    private static void LogExceptionsWhenDebugging()
    {
        if (Environment.GetEnvironmentVariable("OPENTYPELESS_DEBUG") == null) return;
        AppDomain.CurrentDomain.FirstChanceException += (_, e) =>
        {
            if (_loggingException) return; // writing the log can throw too
            _loggingException = true;
            try
            {
                Services.AppLog.Debug("exception", $"{e.Exception.GetType().FullName} (0x{e.Exception.HResult:X8}): {e.Exception.Message}\n{Environment.StackTrace}");
            }
            finally
            {
                _loggingException = false;
            }
        };
    }
}
