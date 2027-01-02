import Foundation

/// The app's own log (a file a day, `logs/app-2026-12-19.log`, kept 7 days) and the plain-text report "Copy diagnostics" puts on the clipboard, written the same
/// way on both platforms (`windows/src/TypelessCore/Diagnostics.cs`; testdata/diagnostics-cases.json holds both to the
/// same output, byte for byte).
///
/// Nothing here can carry what was dictated: the report is built from `Input`, which has no field for any text the user
/// spoke, typed, selected or copied, and the whole report (and every log line) goes through `redact` on the way out,
/// which masks anything that looks like a key.
public enum Diagnostics {
    /// The folder in the data folder that holds the log's daily files.
    public static let logFolder = "logs"
    /// How many days of the log are kept, today included: a hang reported days later can still be looked up.
    public static let logRetentionDays = 7
    /// A day's file stops growing here (one note says so), so a runaway loop can't fill the disk: 7 days of it are 35 MB
    /// at most, where a normal day is well under 1 MB.
    public static let maxDailyLogBytes = 5_000_000
    /// The report's tail of the log, across days.
    public static let reportLogLines = 400
    /// The report's newest dictations.
    public static let reportDictations = 20
    /// How long the General page says the app quit unexpectedly, unless diagnostics are copied first.
    public static let uncleanExitShownFor: Int64 = 7 * 24 * 3600 * 1000

    // MARK: - Log lines

    /// `2026-12-05T16:42:07.123Z`, always UTC.
    public static func timestamp(epochMilliseconds ms: Int64) -> String {
        let seconds = ms >= 0 ? ms / 1000 : (ms - 999) / 1000
        let millis = Int(ms - seconds * 1000)
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "UTC")!
        let c = calendar.dateComponents([.year, .month, .day, .hour, .minute, .second],
                                        from: Date(timeIntervalSince1970: TimeInterval(seconds)))
        return pad(c.year ?? 0, 4) + "-" + pad(c.month ?? 0, 2) + "-" + pad(c.day ?? 0, 2) + "T" + pad(c.hour ?? 0, 2) + ":"
            + pad(c.minute ?? 0, 2) + ":" + pad(c.second ?? 0, 2) + "." + pad(millis, 3) + "Z"
    }

    /// One line of `app.log`: `2026-12-05T16:42:07.123Z [session] message`. Line breaks in the message become " | " so
    /// an event is always one line, and the message is redacted.
    public static func logLine(epochMilliseconds ms: Int64, category: String, message: String) -> String {
        timestamp(epochMilliseconds: ms) + " [" + oneLine(category) + "] " + redact(oneLine(message))
    }

    // MARK: - Daily files

    /// `2026-12-19`: the local day `ms` falls on, for a clock `utcOffsetSeconds` east of UTC. A day's file is named for
    /// the user's own day (a hang "this morning" is in this morning's file), while its lines keep UTC times.
    public static func logDay(epochMilliseconds ms: Int64, utcOffsetSeconds: Int) -> String {
        String(timestamp(epochMilliseconds: ms + Int64(utcOffsetSeconds) * 1000).prefix(10))
    }

    /// `app-2026-12-19.log`.
    public static func logFileName(day: String) -> String { "app-" + day + ".log" }

    /// The day of a daily file's name (`app-2026-12-19.log` → `2026-12-19`); nil for any other file.
    public static func logDay(fileName name: String) -> String? {
        guard name.hasPrefix("app-"), name.hasSuffix(".log") else { return nil }
        let day = name.dropFirst(4).dropLast(4)
        guard day.count == 10 else { return nil }
        for (index, character) in day.enumerated() {
            let fits = index == 4 || index == 7 ? character == "-" : character.isASCII && character.isNumber
            if !fits { return nil }
        }
        return String(day)
    }

    /// The daily files among `names` that are older than the last `logRetentionDays` days (today included), to be
    /// deleted; other files are never named.
    public static func expiredLogFiles(_ names: [String], nowMilliseconds now: Int64, utcOffsetSeconds: Int) -> [String] {
        let oldestKept = logDay(epochMilliseconds: now - Int64(logRetentionDays - 1) * 86_400_000, utcOffsetSeconds: utcOffsetSeconds)
        return names.filter { name in logDay(fileName: name).map { $0 < oldestKept } ?? false }
    }

    /// What to do with a line for a day's file that holds `fileBytes` already: write it, write the note that the day is
    /// full instead (once: `noted`), or nothing.
    public enum LogWrite: Equatable {
        case line, fullNote, nothing
    }

    public static func logWrite(fileBytes: Int, lineBytes: Int, noted: Bool) -> LogWrite {
        if noted { return .nothing }
        return fileBytes + lineBytes <= maxDailyLogBytes ? .line : .fullNote
    }

    /// The last line of a day that reached `maxDailyLogBytes`.
    public static let logFullMessage = "log full for today (5 MB): nothing more is written until tomorrow"

    // MARK: - Hangs

    /// When the main thread hasn't answered a ping for this long, with `linesSoFar` lines already written about it, the
    /// next "not responding" line is due: at 2 s, 10 s, 30 s, then every 60 s.
    public static func hangLineDue(outstandingSeconds: Double, linesSoFar: Int) -> Bool {
        let due: Double
        switch linesSoFar {
        case 0: due = 2
        case 1: due = 10
        case 2: due = 30
        default: due = 30 + 60 * Double(linesSoFar - 2)
        }
        return outstandingSeconds >= due
    }

    /// `main thread not responding for 10 s (doing: audio.start for 12 s)`: `thread` names it ("main thread", "UI
    /// thread"), `step` is the breadcrumb set on it then, and how long it has been set.
    public static func hangMessage(thread: String, seconds: Double, step: String?, stepSeconds: Double?) -> String {
        let doing: String
        if let step, !step.isEmpty {
            doing = step + (stepSeconds.map { " for " + String(Int(max(0, $0))) + " s" } ?? "")
        } else {
            doing = "nothing marked"
        }
        return thread + " not responding for " + String(Int(max(0, seconds))) + " s (doing: " + doing + ")"
    }

    private static func oneLine(_ text: String) -> String {
        text.replacingOccurrences(of: "\r\n", with: " | ")
            .replacingOccurrences(of: "\r", with: " | ")
            .replacingOccurrences(of: "\n", with: " | ")
    }

    // MARK: - Redaction

    /// Patterns and replacements, in order; the same strings as on Windows.
    static let rules: [(pattern: String, replacement: String)] = [
        // Authorization: Bearer <token>
        ("(?i)(?<![A-Za-z])(bearer)[ \\t]+[A-Za-z0-9._~+/=-]{8,}", "$1 [redacted]"),
        // api_key=…, "x-api-key": "…", password: …
        ("(?i)((?:api[_-]?key|x-api-key|access[_-]?token|auth[_-]?token|secret|password|authorization)[\"']?[ \\t]*[:=][ \\t]*[\"']?)(?!bearer[ \\t])(?!\\[redacted\\])[^ \\t\\r\\n\"',;}&]+",
         "$1[redacted]"),
        // sk-…, sk-ant-…, sk-or-v1-…, gsk_…, xai-…, csk-…, fw_…, pk_/rk_…, nvapi-…
        ("(?<![A-Za-z0-9])(?:sk|gsk|xai|csk|fw|pk|rk|nvapi)[-_][A-Za-z0-9_-]{8,}", "[redacted]"),
        // Google: AIza…
        ("(?<![A-Za-z0-9])AIza[A-Za-z0-9_-]{30,}", "[redacted]"),
        // A long hex run.
        ("(?<![A-Za-z0-9])[0-9A-Fa-f]{32,}(?![A-Za-z0-9])", "[redacted]"),
        // A long base64 run with both letters and digits.
        ("(?<![A-Za-z0-9+/_])(?=[A-Za-z0-9+/_]*[0-9])(?=[A-Za-z0-9+/_]*[A-Za-z])[A-Za-z0-9+/_]{32,}={0,2}", "[redacted]"),
    ]

    private static let expressions: [(NSRegularExpression, String)] = rules.map {
        // The patterns are constants that are tested: they compile.
        (try! NSRegularExpression(pattern: $0.pattern), $0.replacement)
    }

    /// Masks anything that looks like a key or a token: `sk-…`, `gsk_…`, `Bearer …`, `api_key=…`, long hex or base64
    /// runs.
    public static func redact(_ text: String) -> String {
        var result = text
        for (expression, replacement) in expressions {
            result = expression.stringByReplacingMatches(in: result, range: NSRange(result.startIndex..., in: result),
                                                         withTemplate: replacement)
        }
        return result
    }

    // MARK: - Error kinds

    private static let httpStatus = try! NSRegularExpression(pattern: "(?<![0-9])[45][0-9][0-9](?![0-9])")

    /// What a dictation's stored error was, without its words: `http 429` when it names an HTTP error status,
    /// otherwise `error`; nil when there was none.
    public static func errorKind(_ message: String?) -> String? {
        guard let message, !message.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return nil }
        if let match = httpStatus.firstMatch(in: message, range: NSRange(message.startIndex..., in: message)),
           let range = Range(match.range, in: message) {
            return "http " + message[range]
        }
        return "error"
    }

    // MARK: - The unclean-exit marker

    /// What happened before the app last quit without being quit: when that run started, when its main thread last
    /// answered (refreshed every 30 s while it does, so a hang that ended in a force-quit shows when it began), and what
    /// is known about it (on Windows the last unhandled exception's type and HResult, on macOS the crash report's file
    /// name).
    public struct UncleanExit: Equatable {
        public var epochMilliseconds: Int64
        public var detail: String?
        public var lastResponsive: Int64?

        public init(epochMilliseconds: Int64, detail: String? = nil, lastResponsive: Int64? = nil) {
            self.epochMilliseconds = epochMilliseconds
            self.detail = detail
            self.lastResponsive = lastResponsive
        }

        /// About when that run ended: its last sign of life, or its launch when there was none.
        public var endedAround: Int64 { max(epochMilliseconds, lastResponsive ?? epochMilliseconds) }
    }

    /// How often the main thread's answer refreshes the marker's `lastResponsive`.
    public static let heartbeatInterval: Double = 30

    /// The `running` file's text: the launch time in milliseconds, then optionally the detail, then optionally
    /// `responsive <ms>`. A marker written before the heartbeat existed has the first two lines only.
    public static func markerText(_ exit: UncleanExit) -> String {
        var text = String(exit.epochMilliseconds) + "\n"
        if let detail = exit.detail.map(oneLine), !detail.isEmpty { text += detail + "\n" }
        if let responsive = exit.lastResponsive { text += "responsive " + String(responsive) + "\n" }
        return text
    }

    /// Reads a `running` (or `unclean-exit`) file's text; nil when it isn't one.
    public static func parseMarker(_ text: String) -> UncleanExit? {
        let lines = text.replacingOccurrences(of: "\r\n", with: "\n").split(separator: "\n", omittingEmptySubsequences: false)
        guard let first = lines.first, let ms = Int64(first.trimmingCharacters(in: .whitespacesAndNewlines)) else { return nil }
        var exit = UncleanExit(epochMilliseconds: ms)
        for line in lines.dropFirst() {
            let item = line.trimmingCharacters(in: .whitespacesAndNewlines)
            if item.hasPrefix("responsive "), let responsive = Int64(item.dropFirst("responsive ".count)) {
                exit.lastResponsive = responsive
            } else if exit.detail == nil, !item.isEmpty {
                exit.detail = item
            }
        }
        return exit
    }

    /// `last responsive 2026-12-17T05:48:02.000Z, launched 2026-12-16T23:26:10.000Z, <detail>`, as the log line and the
    /// report give it.
    public static func uncleanExitSummary(_ exit: UncleanExit) -> String {
        (exit.lastResponsive.map { "last responsive " + timestamp(epochMilliseconds: $0) + ", " } ?? "")
            + "launched " + timestamp(epochMilliseconds: exit.epochMilliseconds)
            + (exit.detail.map { ", " + $0 } ?? "")
    }

    /// Whether the General page still says the app quit unexpectedly: for 7 days after the run that did.
    public static func uncleanExitVisible(_ exit: UncleanExit, nowMilliseconds now: Int64) -> Bool {
        let age = now - exit.endedAround
        return age >= 0 && age < uncleanExitShownFor
    }

    // MARK: - The report

    public struct Permission: Equatable {
        public var name: String
        public var state: String

        public init(name: String, state: String) {
            self.name = name
            self.state = state
        }
    }

    /// The app's last crash by the system's own report of it (`CrashReport`; on Windows the event log's): what stopped it
    /// and where, in the system's words and the modules' names, never the app's messages.
    public struct Crash: Equatable {
        public var epochMilliseconds: Int64?
        public var version: String?
        public var exception: String?
        public var termination: String?
        /// What `frames` is the top of: "main thread", "thread 4", "thrown at".
        public var stack: String?
        public var frames: [String]

        public init(epochMilliseconds: Int64? = nil, version: String? = nil, exception: String? = nil, termination: String? = nil,
                    stack: String? = nil, frames: [String] = []) {
            self.epochMilliseconds = epochMilliseconds
            self.version = version
            self.exception = exception
            self.termination = termination
            self.stack = stack
            self.frames = frames
        }
    }

    private static func crashLines(_ crash: Crash?) -> [String] {
        guard let crash else { return ["Last crash: none found"] }
        let about = [crash.epochMilliseconds.map { timestamp(epochMilliseconds: $0) }, crash.version.map { "version " + $0 }].compactMap { $0 }
        var lines = ["Last crash: " + (about.isEmpty ? "unknown when" : about.joined(separator: ", "))]
        if let exception = crash.exception { lines.append("  exception: " + exception) }
        if let termination = crash.termination { lines.append("  termination: " + termination) }
        if !crash.frames.isEmpty {
            lines.append("  " + (crash.stack ?? "stack") + ":")
            lines.append(contentsOf: crash.frames.map { "    " + $0 })
        }
        return lines
    }

    /// One dictation as the report shows it: its status and timings, never its text.
    public struct Dictation: Equatable {
        public var id: String
        public var status: String
        public var duration: Double
        public var transcription: Double?
        public var transcriptionBackupChunks: Int?
        public var polishFirstToken: Double?
        public var polish: Double?
        public var polishModel: String?
        public var usedBackup: Bool
        public var delivered: Double?
        public var delivery: String?
        /// `errorKind` of its error, never the message.
        public var errorKind: String?

        public init(id: String, status: String, duration: Double, transcription: Double? = nil,
                    transcriptionBackupChunks: Int? = nil, polishFirstToken: Double? = nil, polish: Double? = nil,
                    polishModel: String? = nil, usedBackup: Bool = false, delivered: Double? = nil,
                    delivery: String? = nil, errorKind: String? = nil) {
            self.id = id
            self.status = status
            self.duration = duration
            self.transcription = transcription
            self.transcriptionBackupChunks = transcriptionBackupChunks
            self.polishFirstToken = polishFirstToken
            self.polish = polish
            self.polishModel = polishModel
            self.usedBackup = usedBackup
            self.delivered = delivered
            self.delivery = delivery
            self.errorKind = errorKind
        }
    }

    /// What the app fills in for the report. Names and states only: whether a key is set, never the key.
    public struct Input: Equatable {
        public var generated: String = ""
        public var appVersion: String = ""
        public var build: String = ""
        public var os: String = ""
        public var architecture: String = ""
        public var uiLanguage: String = ""
        public var speechEngine: String = ""
        public var sttProvider: String = ""
        public var sttModel: String = ""
        public var sttKeySet = false
        public var cleanupEnabled = true
        public var cleanupProvider: String = ""
        public var cleanupModel: String = ""
        public var cleanupKeySet = false
        /// Models in use that their maker shuts down soon.
        public var retiringModels: [ModelRetirement.Notice] = []
        public var hotkey: String = ""
        public var permissions: [Permission] = []
        /// `SecureInputWatch.summary`: times and counts. nil where there's no such thing (Windows, whose report has no line).
        public var secureInput: String?
        public var uncleanExit: UncleanExit?
        /// The last one the system has a report of, copied before or not.
        public var crash: Crash?
        /// How dictations went lately (`Reliability`); empty while History is still being read.
        public var reliability: [Reliability.Figures] = []
        /// How long History keeps its dictations ("month"), which the figures can't see past.
        public var historyKept: String = ""
        /// Newest first; the report shows the first `reportDictations`.
        public var dictations: [Dictation] = []
        /// The log's lines, oldest first, across days; the report shows the last `reportLogLines`.
        public var log: [String] = []
        /// The user's home folder, shown as `~`.
        public var home: String = ""

        public init() {}
    }

    /// The plain-text report, redacted.
    public static func report(_ input: Input) -> String {
        var lines: [String] = []
        lines.append("OpenTypeless diagnostics")
        lines.append("Generated: " + input.generated)
        lines.append("App: " + input.appVersion + (input.build.isEmpty ? "" : " (" + input.build + ")"))
        lines.append("System: " + input.os + ", " + input.architecture)
        lines.append("Language: " + input.uiLanguage)
        lines.append("Speech engine: " + input.speechEngine)
        lines.append("Speech-to-text: " + input.sttProvider + " / " + input.sttModel + ", key set: " + yesNo(input.sttKeySet))
        lines.append(input.cleanupEnabled
                     ? "Clean-up: " + input.cleanupProvider + " / " + input.cleanupModel + ", key set: " + yesNo(input.cleanupKeySet)
                     : "Clean-up: off")
        if !input.retiringModels.isEmpty {
            lines.append("Models going soon: " + input.retiringModels.map(\.text).joined(separator: ", "))
        }
        lines.append("Hotkey: " + input.hotkey)
        lines.append("Permissions: " + (input.permissions.isEmpty
                                        ? "none" : input.permissions.map { $0.name + " " + $0.state }.joined(separator: ", ")))
        if let secureInput = input.secureInput { lines.append("Secure Input: " + secureInput) }
        if let exit = input.uncleanExit {
            lines.append("Quit unexpectedly: " + uncleanExitSummary(exit))
        } else {
            lines.append("Quit unexpectedly: no")
        }
        lines.append(contentsOf: crashLines(input.crash))
        lines.append("")
        if input.reliability.isEmpty {
            lines.append("Reliability: unknown, History isn't read yet")
        } else {
            lines.append("Reliability (from History, kept: " + input.historyKept + "):")
            lines.append(contentsOf: input.reliability.map { "  " + Reliability.line($0) })
        }
        lines.append("")
        let dictations = input.dictations.prefix(reportDictations)
        if dictations.isEmpty {
            lines.append("Recent dictations: none")
        } else {
            lines.append("Recent dictations (" + String(dictations.count) + ", newest first):")
            lines.append(contentsOf: dictations.map(dictationLine))
        }
        lines.append("")
        let log = input.log.suffix(reportLogLines)
        if log.isEmpty {
            lines.append("Log: empty")
        } else {
            lines.append("Log (last " + String(log.count) + " lines):")
            lines.append(contentsOf: log)
        }
        var text = lines.joined(separator: "\n") + "\n"
        if !input.home.isEmpty { text = text.replacingOccurrences(of: input.home, with: "~") }
        return redact(text)
    }

    private static func dictationLine(_ d: Dictation) -> String {
        var line = "  " + d.id + "  " + d.status + "  " + seconds(d.duration)
        if let transcription = d.transcription {
            line += "  speech-to-text " + seconds(transcription)
            if let chunks = d.transcriptionBackupChunks, chunks > 0 { line += " (backup for " + String(chunks) + ")" }
        }
        if let polish = d.polish {
            line += "  clean-up " + seconds(polish)
            if let first = d.polishFirstToken { line += " (first token " + seconds(first) + ")" }
            if let model = d.polishModel, !model.isEmpty { line += " " + model }
            if d.usedBackup { line += " backup" }
        }
        if let delivered = d.delivered { line += "  ready " + seconds(delivered) }
        if let delivery = d.delivery, !delivery.isEmpty { line += "  " + delivery }
        if let kind = d.errorKind { line += "  error: " + kind }
        return line
    }

    /// `1.3s`, rounded half away from zero (as on Windows, whatever the locale).
    static func seconds(_ value: Double) -> String {
        let tenths = Int64((max(0, value) * 10).rounded())
        return String(tenths / 10) + "." + String(tenths % 10) + "s"
    }

    private static func yesNo(_ value: Bool) -> String { value ? "yes" : "no" }

    private static func pad(_ value: Int, _ width: Int) -> String {
        let text = String(value)
        return text.count >= width ? text : String(repeating: "0", count: width - text.count) + text
    }
}
