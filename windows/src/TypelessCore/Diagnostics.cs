using System.Globalization;
using System.Text.RegularExpressions;

namespace TypelessCore;

/// <summary>
/// The app's own log (<c>app.log</c>) and the plain-text report "Copy diagnostics" puts on the clipboard, written the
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
    /// <summary><c>app.log</c> moves to <c>app.1.log</c> (replacing the one before) once it would grow past this.</summary>
    public const int MaxLogBytes = 1_000_000;
    /// <summary>The report's tail of <c>app.log</c>.</summary>
    public const int ReportLogLines = 200;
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
    /// What happened before the app last quit without being quit: when that run started, and what is known about it (on
    /// Windows the last unhandled exception's type and HResult, on macOS the crash report's file name).
    /// </summary>
    public sealed record UncleanExit(long EpochMilliseconds, string? Detail = null);

    /// <summary>The <c>running</c> file's text: the launch time in milliseconds, then optionally the detail.</summary>
    public static string MarkerText(UncleanExit exit)
    {
        var text = exit.EpochMilliseconds.ToString(CultureInfo.InvariantCulture) + "\n";
        if (exit.Detail is { } raw && OneLine(raw) is { Length: > 0 } detail) text += detail + "\n";
        return text;
    }

    /// <summary>Reads a <c>running</c> (or <c>unclean-exit</c>) file's text; null when it isn't one.</summary>
    public static UncleanExit? ParseMarker(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        if (!long.TryParse(lines[0].Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var ms)) return null;
        var detail = lines.Length > 1 ? lines[1].Trim() : "";
        return new UncleanExit(ms, detail.Length == 0 ? null : detail);
    }

    /// <summary>Whether the General page still says the app quit unexpectedly: for 7 days after the run that did.</summary>
    public static bool UncleanExitVisible(UncleanExit exit, long nowMilliseconds)
    {
        var age = nowMilliseconds - exit.EpochMilliseconds;
        return age >= 0 && age < UncleanExitShownFor;
    }

    // MARK: The report

    public sealed record Permission(string Name, string State);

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
        public string Hotkey { get; set; } = "";
        public List<Permission> Permissions { get; set; } = [];
        public UncleanExit? UncleanExit { get; set; }
        /// <summary>Newest first; the report shows the first <see cref="ReportDictations"/>.</summary>
        public List<Dictation> Dictations { get; set; } = [];
        /// <summary><c>app.log</c>'s lines, oldest first; the report shows the last <see cref="ReportLogLines"/>.</summary>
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
        lines.Add("Hotkey: " + input.Hotkey);
        lines.Add("Permissions: " + (input.Permissions.Count == 0
                                     ? "none" : string.Join(", ", input.Permissions.Select(p => p.Name + " " + p.State))));
        if (input.UncleanExit is { } exit)
        {
            lines.Add("Quit unexpectedly: " + Timestamp(exit.EpochMilliseconds)
                      + (exit.Detail is { } detail ? ", " + detail : ""));
        }
        else
        {
            lines.Add("Quit unexpectedly: no");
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
