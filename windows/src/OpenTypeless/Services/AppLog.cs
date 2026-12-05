using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Channels;
using TypelessCore;

namespace OpenTypeless.Services;

/// <summary>
/// The app's logs (docs/DESIGN.md §Diagnostics).
/// <para>
/// <see cref="Info"/>: <c>app.log</c> in the data folder, always on, like the macOS app's: one line per event, written
/// off the UI thread, never throwing, moved to <c>app.1.log</c> at 1 MB. Only names, IDs, numbers, states and error
/// kinds go in, never anything dictated, typed, selected or copied, nor a key, a window title or a file name; every line
/// is redacted on top of that (see <see cref="Diagnostics.LogLine"/>).
/// </para>
/// <para>
/// <see cref="Debug"/>: hotkey and session detail, to the debugger output, and to <c>debug.log</c> in the data folder
/// when the <c>OPENTYPELESS_DEBUG</c> environment variable is set.
/// </para>
/// <para>
/// Also the unclean-exit marker: a <c>running</c> file written at launch and removed on a normal quit. Found at the
/// next launch, it means that run ended some other way: it is kept as <c>unclean-exit</c> for the Updates section's
/// footer and the report until diagnostics are copied or 7 days pass.
/// </para>
/// </summary>
public static class AppLog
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
            Append(Diagnostics.LogLine(entry.Milliseconds, entry.Category, entry.Message));
        }
    });

    public static string LogPath => Path.Combine(AppPaths.Support, "app.log");
    private static string OldLogPath => Path.Combine(AppPaths.Support, "app.1.log");
    private static string RunningPath => Path.Combine(AppPaths.Support, "running");
    private static string UncleanPath => Path.Combine(AppPaths.Support, "unclean-exit");

    /// <summary>Set by the app: shows the capsule's "Copied" after the report goes on the clipboard.</summary>
    public static Action? ShowCopied { get; set; }

    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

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

    /// <summary>One event in <c>app.log</c>. Only ever pass names, IDs, numbers, states and <see cref="Kind"/>, never text the user wrote or said.</summary>
    public static void Info(string category, string message)
    {
        _ = Drain;
        Pending.Writer.TryWrite(new Entry(Now, category, message));
    }

    /// <summary>What went wrong, without the error's message: <c>http 429</c>, <c>timeout</c>, <c>offline (NoConnection)</c>.</summary>
    public static string Kind(Exception error)
    {
        var api = ApiException.From(error);
        return api.Kind switch
        {
            ApiErrorKind.Http => $"http {api.Status}",
            ApiErrorKind.Network when api.Offline is { } offline => $"offline ({offline})",
            ApiErrorKind.Network => "network",
            ApiErrorKind.Timeout => "timeout",
            ApiErrorKind.BadResponse => "bad response",
            ApiErrorKind.Cancelled => "cancelled",
            ApiErrorKind.MissingApiKey => "no key",
            ApiErrorKind.UnsupportedLanguage => "unsupported language",
            ApiErrorKind.ModelMissing => "model missing",
            _ => "on-device recognition",
        };
    }

    private static void Append(string line)
    {
        lock (Lock)
        {
            try
            {
                var bytes = Encoding.UTF8.GetBytes(line + "\n");
                var path = LogPath;
                var file = new FileInfo(path);
                if (file.Exists && file.Length > 0 && file.Length + bytes.Length > Diagnostics.MaxLogBytes)
                {
                    File.Move(path, OldLogPath, overwrite: true);
                }
                using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                stream.Write(bytes);
            }
            catch (Exception)
            {
                // A full disk or a folder gone: the log is best effort.
            }
        }
    }

    /// <summary><c>app.1.log</c> and <c>app.log</c>'s lines, oldest first.</summary>
    public static List<string> Lines()
    {
        var lines = new List<string>();
        lock (Lock)
        {
            foreach (var path in new[] { OldLogPath, LogPath })
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var reader = new StreamReader(stream, Encoding.UTF8);
                    lines.AddRange(reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries));
                }
                catch (Exception) { }
            }
        }
        return lines;
    }

    // MARK: Launch and quit

    private static string Version =>
        AppVersion.FromSystemVersion(typeof(AppLog).Assembly.GetName().Version ?? new Version(0, 0, 0)).ToString();

    private static string Architecture => RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();

    /// <summary>At launch: a <c>running</c> marker left by the previous run means it didn't quit normally; then this run's marker.</summary>
    public static void Launched()
    {
        try
        {
            if (File.Exists(RunningPath) && Diagnostics.ParseMarker(File.ReadAllText(RunningPath)) is { } exit)
            {
                File.WriteAllText(UncleanPath, Diagnostics.MarkerText(exit));
                Info("app", "quit unexpectedly: " + Diagnostics.Timestamp(exit.EpochMilliseconds) + (exit.Detail is { } detail ? ", " + detail : ""));
            }
        }
        catch (Exception) { }
        WriteMarker(new Diagnostics.UncleanExit(Now));
        Info("app", $"launch {Version}, Windows {Environment.OSVersion.Version}, {Architecture}");
    }

    private static void WriteMarker(Diagnostics.UncleanExit marker)
    {
        try { File.WriteAllText(RunningPath, Diagnostics.MarkerText(marker)); } catch (Exception) { }
    }

    /// <summary>
    /// An unhandled exception: its type, HResult and stack (never its message, which can quote a file name) go in the
    /// log at once, and in the marker, so the next launch can say what it was if this one doesn't survive it.
    /// </summary>
    public static void Crash(string source, Exception error)
    {
        var what = $"{error.GetType().FullName} 0x{error.HResult:X8}";
        Append(Diagnostics.LogLine(Now, "crash", $"{source}: {what}\n{error.StackTrace}"));
        if (File.Exists(RunningPath)) WriteMarker(new Diagnostics.UncleanExit(Now, what));
    }

    /// <summary>A normal quit (or Windows ending the session): what's still queued and a last line are written, then the marker goes.</summary>
    public static void Quit(string how)
    {
        Pending.Writer.TryComplete();
        try { Drain.Wait(TimeSpan.FromSeconds(1)); } catch (Exception) { }
        Append(Diagnostics.LogLine(Now, "app", how));
        try { File.Delete(RunningPath); } catch (Exception) { }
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

    /// <summary>
    /// The Copy diagnostics report: settings by name, whether each key is set (never the key), permissions, the newest
    /// dictations' status and timings (never their text), and the end of <c>app.log</c>.
    /// </summary>
    public static string Report()
    {
        var settings = AppSettings.Shared;
        var input = new Diagnostics.Input
        {
            Generated = Diagnostics.Timestamp(Now),
            AppVersion = Version,
            Build = "",
            Os = $"Windows {Environment.OSVersion.Version}",
            Architecture = Architecture,
            UiLanguage = Localization.Resolved.RawValue(),
            SpeechEngine = settings.SpeechEngine.RawValue(),
            SttProvider = settings.SttProvider.RawValue(),
            SttModel = settings.SttModel,
            SttKeySet = settings.ApiKey(settings.SttProvider).Length > 0,
            CleanupEnabled = settings.PolishEnabled,
            CleanupProvider = settings.PolishProvider.RawValue(),
            CleanupModel = settings.PolishModel,
            CleanupKeySet = settings.ApiKey(settings.PolishProvider).Length > 0,
            Hotkey = settings.Hotkey.DisplayName,
            Permissions = [new Diagnostics.Permission("microphone", Permissions.MicrophoneGranted ? "granted" : "not granted")],
            UncleanExit = UncleanExit(),
            Log = Lines(),
            Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };
        foreach (var record in HistoryStore.Shared.Records.Take(Diagnostics.ReportDictations))
        {
            input.Dictations.Add(new Diagnostics.Dictation(record.Id, record.Status.RawValue(), record.Duration)
            {
                Transcription = record.Timing?.Transcription,
                TranscriptionBackupChunks = record.Timing?.TranscriptionBackupChunks,
                PolishFirstToken = record.Timing?.PolishFirstToken,
                Polish = record.Timing?.Polish,
                PolishModel = record.Timing?.PolishModel,
                UsedBackup = record.Timing?.UsedBackup == true,
                Delivered = record.Timing?.Delivered,
                Delivery = record.Timing?.Delivery,
                ErrorKind = Diagnostics.ErrorKind(record.Error),
            });
        }
        return Diagnostics.Report(input);
    }

    /// <summary>Puts the report on the clipboard; the capsule says "Copied", and the unclean exit has been reported.</summary>
    public static void CopyReport()
    {
        OpenTypeless.Input.TextInserter.CopyToClipboard(Report());
        Info("app", "diagnostics copied");
        ForgetUncleanExit();
        ShowCopied?.Invoke();
    }

    /// <summary>Shows <c>app.log</c> selected in Explorer.</summary>
    public static void ShowLog()
    {
        if (!File.Exists(LogPath)) Append(Diagnostics.LogLine(Now, "app", "log shown"));
        try { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{LogPath}\""); } catch (Exception) { }
    }
}
