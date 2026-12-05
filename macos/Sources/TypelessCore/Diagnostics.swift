import Foundation

/// The app's own log (`app.log`) and the plain-text report "Copy diagnostics" puts on the clipboard, written the same
/// way on both platforms (`windows/src/TypelessCore/Diagnostics.cs`; testdata/diagnostics-cases.json holds both to the
/// same output, byte for byte).
///
/// Nothing here can carry what was dictated: the report is built from `Input`, which has no field for any text the user
/// spoke, typed, selected or copied, and the whole report (and every log line) goes through `redact` on the way out,
/// which masks anything that looks like a key.
public enum Diagnostics {
    /// `app.log` moves to `app.1.log` (replacing the one before) once it would grow past this.
    public static let maxLogBytes = 1_000_000
    /// The report's tail of `app.log`.
    public static let reportLogLines = 200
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

    /// What a dictation's stored error was, without its words: `http 429` when it names an HTTP error status,
    /// otherwise `error`; nil when there was none.
    public static func errorKind(_ message: String?) -> String? {
        guard let message, !message.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return nil }
        let status = try! NSRegularExpression(pattern: "(?<![0-9])[45][0-9][0-9](?![0-9])")
        if let match = status.firstMatch(in: message, range: NSRange(message.startIndex..., in: message)),
           let range = Range(match.range, in: message) {
            return "http " + message[range]
        }
        return "error"
    }

    // MARK: - The unclean-exit marker

    /// What happened before the app last quit without being quit: when that run started, and what is known about it (on
    /// Windows the last unhandled exception's type and HResult, on macOS the crash report's file name).
    public struct UncleanExit: Equatable {
        public var epochMilliseconds: Int64
        public var detail: String?

        public init(epochMilliseconds: Int64, detail: String? = nil) {
            self.epochMilliseconds = epochMilliseconds
            self.detail = detail
        }
    }

    /// The `running` file's text: the launch time in milliseconds, then optionally the detail.
    public static func markerText(_ exit: UncleanExit) -> String {
        var text = String(exit.epochMilliseconds) + "\n"
        if let detail = exit.detail.map(oneLine), !detail.isEmpty { text += detail + "\n" }
        return text
    }

    /// Reads a `running` (or `unclean-exit`) file's text; nil when it isn't one.
    public static func parseMarker(_ text: String) -> UncleanExit? {
        let lines = text.replacingOccurrences(of: "\r\n", with: "\n").split(separator: "\n", omittingEmptySubsequences: false)
        guard let first = lines.first, let ms = Int64(first.trimmingCharacters(in: .whitespacesAndNewlines)) else { return nil }
        let detail = lines.count > 1 ? lines[1].trimmingCharacters(in: .whitespacesAndNewlines) : ""
        return UncleanExit(epochMilliseconds: ms, detail: detail.isEmpty ? nil : detail)
    }

    /// Whether the General page still says the app quit unexpectedly: for 7 days after the run that did.
    public static func uncleanExitVisible(_ exit: UncleanExit, nowMilliseconds now: Int64) -> Bool {
        let age = now - exit.epochMilliseconds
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
        public var hotkey: String = ""
        public var permissions: [Permission] = []
        public var uncleanExit: UncleanExit?
        /// Newest first; the report shows the first `reportDictations`.
        public var dictations: [Dictation] = []
        /// `app.log`'s lines, oldest first; the report shows the last `reportLogLines`.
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
        lines.append("Hotkey: " + input.hotkey)
        lines.append("Permissions: " + (input.permissions.isEmpty
                                        ? "none" : input.permissions.map { $0.name + " " + $0.state }.joined(separator: ", ")))
        if let exit = input.uncleanExit {
            lines.append("Quit unexpectedly: " + timestamp(epochMilliseconds: exit.epochMilliseconds)
                         + (exit.detail.map { ", " + $0 } ?? ""))
        } else {
            lines.append("Quit unexpectedly: no")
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
