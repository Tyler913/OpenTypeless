using System.Globalization;
using System.Text.RegularExpressions;

namespace TypelessCore;

/// <summary>
/// The app's own log (a file a day, <c>logs\app-2026-12-19.log</c>, kept 7 days) and the plain-text report "Copy diagnostics" puts on the clipboard, written the
/// same way on both platforms (<c>macos/Sources/TypelessCore/Diagnostics.swift</c>; testdata/diagnostics-cases.json
/// holds both to the same output, byte for byte).
/// <para>
/// Nothing here can carry what was dictated: the report is built from <see cref="Input"/>, which has no field for any
/// text the user spoke, typed, selected or copied, and the whole report (and every log line) goes through
/// <see cref="Redact"/> on the way out, which masks anything that looks like a key.
/// </para>
/// </summary>
public static class Diagnostics
{
    /// <summary>The folder in the data folder that holds the log's daily files.</summary>
    public const string LogFolder = "logs";
    /// <summary>How many days of the log are kept, today included: a hang reported days later can still be looked up.</summary>
    public const int LogRetentionDays = 7;
    /// <summary>
    /// A day's file stops growing here (one note says so), so a runaway loop can't fill the disk: 7 days of it are 35 MB
    /// at most, where a normal day is well under 1 MB.
    /// </summary>
    public const int MaxDailyLogBytes = 5_000_000;
    /// <summary>The report's tail of the log, across days.</summary>
    public const int ReportLogLines = 400;
    /// <summary>The report's newest dictations.</summary>
    public const int ReportDictations = 20;
    /// <summary>How long the General page says the app quit unexpectedly, unless diagnostics are copied first.</summary>
    public const long UncleanExitShownFor = 7L * 24 * 3600 * 1000;

    // MARK: Log lines

    /// <summary><c>2026-12-05T16:42:07.123Z</c>, always UTC.</summary>
    public static string Timestamp(long epochMilliseconds) =>
        DateTimeOffset.FromUnixTimeMilliseconds(epochMilliseconds).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    /// <summary>
    /// One line of <c>app.log</c>: <c>2026-12-05T16:42:07.123Z [session] message</c>. Line breaks in the message become
    /// " | " so an event is always one line, and the message is redacted.
    /// </summary>
    public static string LogLine(long epochMilliseconds, string category, string message) =>
        Timestamp(epochMilliseconds) + " [" + OneLine(category) + "] " + Redact(OneLine(message));

    // MARK: Daily files

    /// <summary>
    /// <c>2026-12-19</c>: the local day <paramref name="epochMilliseconds"/> falls on, for a clock
    /// <paramref name="utcOffsetSeconds"/> east of UTC. A day's file is named for the user's own day (a hang "this
    /// morning" is in this morning's file), while its lines keep UTC times.
    /// </summary>
    public static string LogDay(long epochMilliseconds, int utcOffsetSeconds) =>
        Timestamp(epochMilliseconds + utcOffsetSeconds * 1000L)[..10];

    /// <summary><c>app-2026-12-19.log</c>.</summary>
    public static string LogFileName(string day) => "app-" + day + ".log";

    /// <summary>The day of a daily file's name (<c>app-2026-12-19.log</c> → <c>2026-12-19</c>); null for any other file.</summary>
    public static string? LogDayOfFile(string name)
    {
        if (name.Length != 18 || !name.StartsWith("app-", StringComparison.Ordinal) || !name.EndsWith(".log", StringComparison.Ordinal)) return null;
        var day = name.Substring(4, 10);
        for (var i = 0; i < day.Length; i++)
        {
            var fits = i is 4 or 7 ? day[i] == '-' : day[i] is >= '0' and <= '9';
            if (!fits) return null;
        }
        return day;
    }

    /// <summary>
    /// The daily files among <paramref name="names"/> that are older than the last <see cref="LogRetentionDays"/> days
    /// (today included), to be deleted; other files are never named.
    /// </summary>
    public static List<string> ExpiredLogFiles(IEnumerable<string> names, long nowMilliseconds, int utcOffsetSeconds)
    {
        var oldestKept = LogDay(nowMilliseconds - (LogRetentionDays - 1) * 86_400_000L, utcOffsetSeconds);
        return names.Where(name => LogDayOfFile(name) is { } day && string.CompareOrdinal(day, oldestKept) < 0).ToList();
    }

    /// <summary>What to do with a line for a day's file: write it, write the note that the day is full instead (once), or nothing.</summary>
    public enum LogWrite { Line, FullNote, Nothing }

    /// <summary>For a day's file that holds <paramref name="fileBytes"/> already; <paramref name="noted"/>: its full note is written.</summary>
    public static LogWrite LogWriteFor(long fileBytes, int lineBytes, bool noted)
    {
        if (noted) return LogWrite.Nothing;
        return fileBytes + lineBytes <= MaxDailyLogBytes ? LogWrite.Line : LogWrite.FullNote;
    }

    /// <summary>The last line of a day that reached <see cref="MaxDailyLogBytes"/>.</summary>
    public const string LogFullMessage = "log full for today (5 MB): nothing more is written until tomorrow";

    // MARK: Hangs

    /// <summary>
    /// When the UI thread hasn't answered a ping for <paramref name="outstandingSeconds"/>, with
    /// <paramref name="linesSoFar"/> lines already written about it: whether the next "not responding" line is due, at
    /// 2 s, 10 s, 30 s, then every 60 s.
    /// </summary>
    public static bool HangLineDue(double outstandingSeconds, int linesSoFar)
    {
        var due = linesSoFar switch
        {
            0 => 2.0,
            1 => 10.0,
            2 => 30.0,
            _ => 30.0 + 60.0 * (linesSoFar - 2),
        };
        return outstandingSeconds >= due;
    }

    /// <summary>
    /// <c>UI thread not responding for 10 s (doing: audio.start for 12 s)</c>: <paramref name="thread"/> names it,
    /// <paramref name="step"/> is the breadcrumb set on it then, and how long it has been set.
    /// </summary>
    public static string HangMessage(string thread, double seconds, string? step, double? stepSeconds)
    {
        var doing = string.IsNullOrEmpty(step)
            ? "nothing marked"
            : step + (stepSeconds is { } s ? " for " + ((long)Math.Max(0, s)).ToString(CultureInfo.InvariantCulture) + " s" : "");
        return thread + " not responding for " + ((long)Math.Max(0, seconds)).ToString(CultureInfo.InvariantCulture) + " s (doing: " + doing + ")";
    }

    private static string OneLine(string text) =>
        text.Replace("\r\n", " | ").Replace("\r", " | ").Replace("\n", " | ");

    // MARK: Redaction

    /// <summary>Patterns and replacements, in order; the same strings as on macOS.</summary>
    internal static readonly (string Pattern, string Replacement)[] Rules =
    [
        // Authorization: Bearer <token>
        (@"(?i)(?<![A-Za-z])(bearer)[ \t]+[A-Za-z0-9._~+/=-]{8,}", "$1 [redacted]"),
        // api_key=…, "x-api-key": "…", password: …
        (@"(?i)((?:api[_-]?key|x-api-key|access[_-]?token|auth[_-]?token|secret|password|authorization)[""']?[ \t]*[:=][ \t]*[""']?)(?!bearer[ \t])(?!\[redacted\])[^ \t\r\n""',;}&]+",
         "$1[redacted]"),
        // sk-…, sk-ant-…, sk-or-v1-…, gsk_…, xai-…, csk-…, fw_…, pk_/rk_…, nvapi-…
        (@"(?<![A-Za-z0-9])(?:sk|gsk|xai|csk|fw|pk|rk|nvapi)[-_][A-Za-z0-9_-]{8,}", "[redacted]"),
        // Google: AIza…
        (@"(?<![A-Za-z0-9])AIza[A-Za-z0-9_-]{30,}", "[redacted]"),
        // A long hex run.
        (@"(?<![A-Za-z0-9])[0-9A-Fa-f]{32,}(?![A-Za-z0-9])", "[redacted]"),
        // A long base64 run with both letters and digits.
        (@"(?<![A-Za-z0-9+/_])(?=[A-Za-z0-9+/_]*[0-9])(?=[A-Za-z0-9+/_]*[A-Za-z])[A-Za-z0-9+/_]{32,}={0,2}", "[redacted]"),
    ];

    private static readonly (Regex Expression, string Replacement)[] Expressions =
        Rules.Select(r => (new Regex(r.Pattern, RegexOptions.CultureInvariant), r.Replacement)).ToArray();

    /// <summary>
    /// Masks anything that looks like a key or a token: <c>sk-…</c>, <c>gsk_…</c>, <c>Bearer …</c>, <c>api_key=…</c>,
    /// long hex or base64 runs.
    /// </summary>
    public static string Redact(string text)
    {
        var result = text;
        foreach (var (expression, replacement) in Expressions) result = expression.Replace(result, replacement);
        return result;
    }

    // MARK: Error kinds

    private static readonly Regex HttpStatus = new("(?<![0-9])[45][0-9][0-9](?![0-9])", RegexOptions.CultureInvariant);

    /// <summary>
    /// What a dictation's stored error was, without its words: <c>http 429</c> when it names an HTTP error status,
    /// otherwise <c>error</c>; null when there was none.
    /// </summary>
    public static string? ErrorKind(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return null;
        var match = HttpStatus.Match(message);
        if (match.Success) return "http " + match.Value;
        return "error";
    }

    // MARK: The unclean-exit marker

    /// <summary>
    /// What happened before the app last quit without being quit: when that run started, when its UI thread last
    /// answered (refreshed every 30 s while it does, so a hang that ended in a force-quit shows when it began), and what
    /// is known about it (on Windows the last unhandled exception's type and HResult, on macOS the crash report's file
    /// name).
    /// </summary>
    public sealed record UncleanExit(long EpochMilliseconds, string? Detail = null, long? LastResponsive = null)
    {
        /// <summary>About when that run ended: its last sign of life, or its launch when there was none.</summary>
        public long EndedAround => Math.Max(EpochMilliseconds, LastResponsive ?? EpochMilliseconds);
    }

    /// <summary>How often the UI thread's answer refreshes the marker's <see cref="UncleanExit.LastResponsive"/>.</summary>
    public static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The <c>running</c> file's text: the launch time in milliseconds, then optionally the detail, then optionally
    /// <c>responsive &lt;ms&gt;</c>. A marker written before the heartbeat existed has the first two lines only.
    /// </summary>
    public static string MarkerText(UncleanExit exit)
    {
        var text = exit.EpochMilliseconds.ToString(CultureInfo.InvariantCulture) + "\n";
        if (exit.Detail is { } raw && OneLine(raw) is { Length: > 0 } detail) text += detail + "\n";
        if (exit.LastResponsive is { } responsive) text += "responsive " + responsive.ToString(CultureInfo.InvariantCulture) + "\n";
        return text;
    }

    /// <summary>Reads a <c>running</c> (or <c>unclean-exit</c>) file's text; null when it isn't one.</summary>
    public static UncleanExit? ParseMarker(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        if (!long.TryParse(lines[0].Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var ms)) return null;
        string? detail = null;
        long? responsive = null;
        foreach (var line in lines.Skip(1))
        {
            var item = line.Trim();
            if (item.StartsWith("responsive ", StringComparison.Ordinal)
                && long.TryParse(item["responsive ".Length..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
            {
                responsive = value;
            }
            else if (detail == null && item.Length > 0)
            {
                detail = item;
            }
        }
        return new UncleanExit(ms, detail, responsive);
    }

    /// <summary>
    /// <c>last responsive 2026-12-17T05:48:02.000Z, launched 2026-12-16T23:26:10.000Z, &lt;detail&gt;</c>, as the log
    /// line and the report give it.
    /// </summary>
    public static string UncleanExitSummary(UncleanExit exit) =>
        (exit.LastResponsive is { } responsive ? "last responsive " + Timestamp(responsive) + ", " : "")
        + "launched " + Timestamp(exit.EpochMilliseconds)
        + (exit.Detail is { } detail ? ", " + detail : "");

    /// <summary>Whether the General page still says the app quit unexpectedly: for 7 days after the run that did.</summary>
    public static bool UncleanExitVisible(UncleanExit exit, long nowMilliseconds)
    {
        var age = nowMilliseconds - exit.EndedAround;
        return age >= 0 && age < UncleanExitShownFor;
    }

    // MARK: The report

    public sealed record Permission(string Name, string State);

    /// <summary>
    /// The app's last crash by the system's own report of it (the event log's, <see cref="CrashEvent"/>; on macOS the crash
    /// report): what stopped it and where, in the system's words and the modules' names, never the app's messages.
    /// </summary>
    public sealed record Crash
    {
        public long? EpochMilliseconds { get; init; }
        public string? Version { get; init; }
        public string? Exception { get; init; }
        public string? Termination { get; init; }
        /// <summary>What <see cref="Frames"/> is the top of: "main thread", "thread 4", "module".</summary>
        public string? Stack { get; init; }
        public IReadOnlyList<string> Frames { get; init; } = [];
    }

    private static List<string> CrashLines(Crash? crash)
    {
        if (crash == null) return ["Last crash: none found"];
        var about = new List<string>();
        if (crash.EpochMilliseconds is { } at) about.Add(Timestamp(at));
        if (crash.Version is { } version) about.Add("version " + version);
        List<string> lines = ["Last crash: " + (about.Count == 0 ? "unknown when" : string.Join(", ", about))];
        if (crash.Exception is { } exception) lines.Add("  exception: " + exception);
        if (crash.Termination is { } termination) lines.Add("  termination: " + termination);
        if (crash.Frames.Count > 0)
        {
            lines.Add("  " + (crash.Stack ?? "stack") + ":");
            lines.AddRange(crash.Frames.Select(frame => "    " + frame));
        }
        return lines;
    }

    /// <summary>One dictation as the report shows it: its status and timings, never its text.</summary>
    public sealed record Dictation(string Id, string Status, double Duration)
    {
        public double? Transcription { get; init; }
        public int? TranscriptionBackupChunks { get; init; }
        public double? PolishFirstToken { get; init; }
        public double? Polish { get; init; }
        public string? PolishModel { get; init; }
        public bool UsedBackup { get; init; }
        public double? Delivered { get; init; }
        public string? Delivery { get; init; }
        /// <summary><see cref="Diagnostics.ErrorKind(string?)"/> of its error, never the message.</summary>
        public string? ErrorKind { get; init; }
    }

    /// <summary>What the app fills in for the report. Names and states only: whether a key is set, never the key.</summary>
    public sealed class Input
    {
        public string Generated { get; set; } = "";
        public string AppVersion { get; set; } = "";
        public string Build { get; set; } = "";
        public string Os { get; set; } = "";
        public string Architecture { get; set; } = "";
        public string UiLanguage { get; set; } = "";
        public string SpeechEngine { get; set; } = "";
        public string SttProvider { get; set; } = "";
        public string SttModel { get; set; } = "";
        public bool SttKeySet { get; set; }
        public bool CleanupEnabled { get; set; } = true;
        public string CleanupProvider { get; set; } = "";
        public string CleanupModel { get; set; } = "";
        public bool CleanupKeySet { get; set; }
        /// <summary>Models in use that their maker shuts down soon.</summary>
        public IReadOnlyList<ModelRetirement.Notice> RetiringModels { get; set; } = [];
        public string Hotkey { get; set; } = "";
        public List<Permission> Permissions { get; set; } = [];
        public UncleanExit? UncleanExit { get; set; }
        /// <summary>The last one the system has a record of, copied before or not.</summary>
        public Crash? Crash { get; set; }
        /// <summary>How dictations went lately (<see cref="TypelessCore.Reliability"/>); empty while History is still being read.</summary>
        public List<Reliability.Figures> Reliability { get; set; } = [];
        /// <summary>How long History keeps its dictations ("month"), which the figures can't see past.</summary>
        public string HistoryKept { get; set; } = "";
        /// <summary>Newest first; the report shows the first <see cref="ReportDictations"/>.</summary>
        public List<Dictation> Dictations { get; set; } = [];
        /// <summary>The log's lines, oldest first, across days; the report shows the last <see cref="ReportLogLines"/>.</summary>
        public List<string> Log { get; set; } = [];
        /// <summary>The user's home folder, shown as <c>~</c>.</summary>
        public string Home { get; set; } = "";
    }

    /// <summary>The plain-text report, redacted.</summary>
    public static string Report(Input input)
    {
        var lines = new List<string>();
        lines.Add("OpenTypeless diagnostics");
        lines.Add("Generated: " + input.Generated);
        lines.Add("App: " + input.AppVersion + (input.Build.Length == 0 ? "" : " (" + input.Build + ")"));
        lines.Add("System: " + input.Os + ", " + input.Architecture);
        lines.Add("Language: " + input.UiLanguage);
        lines.Add("Speech engine: " + input.SpeechEngine);
        lines.Add("Speech-to-text: " + input.SttProvider + " / " + input.SttModel + ", key set: " + YesNo(input.SttKeySet));
        lines.Add(input.CleanupEnabled
                  ? "Clean-up: " + input.CleanupProvider + " / " + input.CleanupModel + ", key set: " + YesNo(input.CleanupKeySet)
                  : "Clean-up: off");
        if (input.RetiringModels.Count > 0)
        {
            lines.Add("Models going soon: " + string.Join(", ", input.RetiringModels.Select(n => n.Text)));
        }
        lines.Add("Hotkey: " + input.Hotkey);
        lines.Add("Permissions: " + (input.Permissions.Count == 0
                                     ? "none" : string.Join(", ", input.Permissions.Select(p => p.Name + " " + p.State))));
        if (input.UncleanExit is { } exit)
        {
            lines.Add("Quit unexpectedly: " + UncleanExitSummary(exit));
        }
        else
        {
            lines.Add("Quit unexpectedly: no");
        }
        lines.AddRange(CrashLines(input.Crash));
        lines.Add("");
        if (input.Reliability.Count == 0)
        {
            lines.Add("Reliability: unknown, History isn't read yet");
        }
        else
        {
            lines.Add("Reliability (from History, kept: " + input.HistoryKept + "):");
            lines.AddRange(input.Reliability.Select(figures => "  " + Reliability.Line(figures)));
        }
        lines.Add("");
        var dictations = input.Dictations.Take(ReportDictations).ToList();
        if (dictations.Count == 0)
        {
            lines.Add("Recent dictations: none");
        }
        else
        {
            lines.Add("Recent dictations (" + dictations.Count.ToString(CultureInfo.InvariantCulture) + ", newest first):");
            lines.AddRange(dictations.Select(DictationLine));
        }
        lines.Add("");
        var log = input.Log.Skip(Math.Max(0, input.Log.Count - ReportLogLines)).ToList();
        if (log.Count == 0)
        {
            lines.Add("Log: empty");
        }
        else
        {
            lines.Add("Log (last " + log.Count.ToString(CultureInfo.InvariantCulture) + " lines):");
            lines.AddRange(log);
        }
        var text = string.Join("\n", lines) + "\n";
        if (input.Home.Length > 0) text = text.Replace(input.Home, "~", StringComparison.Ordinal);
        return Redact(text);
    }

    private static string DictationLine(Dictation d)
    {
        var line = "  " + d.Id + "  " + d.Status + "  " + Seconds(d.Duration);
        if (d.Transcription is { } transcription)
        {
            line += "  speech-to-text " + Seconds(transcription);
            if (d.TranscriptionBackupChunks is { } chunks && chunks > 0)
                line += " (backup for " + chunks.ToString(CultureInfo.InvariantCulture) + ")";
        }
        if (d.Polish is { } polish)
        {
            line += "  clean-up " + Seconds(polish);
            if (d.PolishFirstToken is { } first) line += " (first token " + Seconds(first) + ")";
            if (d.PolishModel is { Length: > 0 } model) line += " " + model;
            if (d.UsedBackup) line += " backup";
        }
        if (d.Delivered is { } delivered) line += "  ready " + Seconds(delivered);
        if (d.Delivery is { Length: > 0 } delivery) line += "  " + delivery;
        if (d.ErrorKind is { } kind) line += "  error: " + kind;
        return line;
    }

    /// <summary><c>1.3s</c>, rounded half away from zero (as on macOS, whatever the culture).</summary>
    internal static string Seconds(double value)
    {
        var tenths = (long)Math.Round(Math.Max(0, value) * 10, MidpointRounding.AwayFromZero);
        return (tenths / 10).ToString(CultureInfo.InvariantCulture) + "." + (tenths % 10).ToString(CultureInfo.InvariantCulture) + "s";
    }

    private static string YesNo(bool value) => value ? "yes" : "no";
}
