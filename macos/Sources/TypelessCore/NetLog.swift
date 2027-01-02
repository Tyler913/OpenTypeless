import Foundation

/// One log line per request to a provider (docs/DESIGN.md §Diagnostics): what kind it was, the provider and model, how it
/// ended and how long it took, `[net] stt openai gpt-4o-mini-transcribe: ok in 812 ms`. Never the URL, a header, the
/// body or the answer. TypelessCore has no log of its own: the app sets `sink` at launch (to `AppLog.info("net", …)`),
/// and with none set (the tests, the command line) nothing is written. The same lines as the Windows app's `NetLog`.
public enum NetLog {
    private static let lock = NSLock()
    nonisolated(unsafe) private static var _sink: (@Sendable (String) -> Void)?

    /// Where the lines go; any thread may call it.
    public static var sink: (@Sendable (String) -> Void)? {
        get { lock.withLock { _sink } }
        set { lock.withLock { _sink = newValue } }
    }

    /// `stt openai whisper-1: ok in 812 ms` or `chat deepseek deepseek-chat: http 429 in 230 ms`; `attempt` 2 and on
    /// marks a retry (`, attempt 2`).
    public static func line(kind: String, provider: String, model: String, outcome: String, milliseconds: Int,
                            attempt: Int? = nil) -> String {
        kind + " " + provider + " " + model + ": " + outcome + " in " + String(max(0, milliseconds)) + " ms"
            + (attempt.map { $0 > 1 ? ", attempt " + String($0) : "" } ?? "")
    }

    /// `stt openai whisper-1: retry 2 after http 503`.
    public static func retryLine(kind: String, provider: String, model: String, attempt: Int, after error: APIError) -> String {
        kind + " " + provider + " " + model + ": retry " + String(attempt) + " after " + error.logKind
    }

    /// Times `operation` and writes its line: `ok` when it returns, the error's kind when it throws (and rethrows it).
    public static func timed<T>(kind: String, provider: String, model: String, attempt: Int? = nil,
                                _ operation: () async throws -> T) async throws -> T {
        guard let sink else { return try await operation() }
        let started = ProcessInfo.processInfo.systemUptime
        func milliseconds() -> Int { Int(((ProcessInfo.processInfo.systemUptime - started) * 1000).rounded()) }
        do {
            let result = try await operation()
            sink(line(kind: kind, provider: provider, model: model, outcome: "ok", milliseconds: milliseconds(), attempt: attempt))
            return result
        } catch {
            sink(line(kind: kind, provider: provider, model: model, outcome: APIError.from(error).logKind,
                      milliseconds: milliseconds(), attempt: attempt))
            throw error
        }
    }

    /// Writes `text` to the sink, if there is one.
    public static func write(_ text: String) {
        sink?(text)
    }
}

extension APIError {
    /// What went wrong, without the error's message, for the log: `http 429`, `timeout`, `offline (noConnection)`.
    public var logKind: String {
        switch self {
        case let .http(status, _, _): return "http \(status)"
        case .network: return "network"
        case let .offline(failure, _): return "offline (\(failure.rawValue))"
        case .timeout: return "timeout"
        case .badResponse: return "bad response"
        case .cancelled: return "cancelled"
        case .missingAPIKey: return "no key"
        case .unavailable: return "unavailable on this Mac"
        case .recognition: return "on-device recognition"
        }
    }
}
