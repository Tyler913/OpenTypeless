import Foundation

/// How long a provider asked to be left alone: its answer's `Retry-After`, in either of the forms HTTP gives it. The
/// cases are in `testdata/network-cases.json`, read by both test suites.
public enum RetryAfter {
    /// Seconds from `now`: a number ("7", "1.5"), or a date ("Wed, 21 Oct 2026 07:28:00 GMT"; one that has passed is 0).
    /// Nil without one, and for anything else.
    public static func seconds(_ header: String?, now: Date = Date()) -> Double? {
        guard let value = header?.trimmingCharacters(in: .whitespaces), !value.isEmpty else { return nil }
        if value.allSatisfy({ ("0"..."9").contains($0) || $0 == "." }) { return Double(value) }
        let format = DateFormatter()
        format.locale = Locale(identifier: "en_US_POSIX")
        format.timeZone = TimeZone(secondsFromGMT: 0)
        format.dateFormat = "EEE, dd MMM yyyy HH:mm:ss 'GMT'"
        return format.date(from: value).map { max(0, $0.timeIntervalSince(now)) }
    }

    static func seconds(_ response: HTTPURLResponse) -> Double? {
        seconds(response.value(forHTTPHeaderField: "Retry-After"))
    }
}

/// The models a provider has just turned a request down for because of its rate limit (or asked to wait for with
/// `Retry-After`), and until when: a dictation's other chunks wait it out instead of spending an upload and an attempt
/// each to be told the same, and no audio is sent ahead of time meanwhile. By address, model and key, since limits are
/// counted per model and account: a limit on speech-to-text says nothing about the clean-up on the same host.
///
/// Thread-safety: every member may be called from any thread; the state is behind a lock.
public final class RateLimitCooldown: @unchecked Sendable {
    public static let shared = RateLimitCooldown()

    /// A longer wait is kept for this long only, then the provider is asked again: the user may have raised the limit.
    public static let longestKept = 60.0
    /// How long a limit that doesn't say when it ends holds back everything else, at most: a file's backoff grows to half a
    /// minute, and a dictation started meanwhile would be turned down without having been sent.
    static let longestGuess = 8.0

    private let clock: @Sendable () -> Double
    private let lock = NSLock()
    private var held: [String: (until: Double, error: APIError)] = [:]

    public init(clock: @escaping @Sendable () -> Double = { ProcessInfo.processInfo.systemUptime }) {
        self.clock = clock
    }

    static func key(_ endpoint: ProviderEndpoint, _ model: String) -> String {
        endpoint.baseURL.absoluteString + "\n" + model + "\n" + endpoint.apiKey
    }

    /// How long `error` holds other requests back: what the provider asked for, or for a 429 that doesn't say, as long as
    /// the attempt itself waits (`backoff`). Nil for an error that says nothing about the next request.
    public static func seconds(after error: APIError, backoff: Double) -> Double? {
        guard error.isRetryable, case let .http(status, _, retryAfter) = error else { return nil }
        let seconds = retryAfter ?? (status == 429 ? backoff : 0)
        return seconds > 0 ? min(seconds, longestKept) : nil
    }

    func note(_ key: String, after error: APIError, backoff: Double) {
        guard let seconds = Self.seconds(after: error, backoff: min(backoff, Self.longestGuess)) else { return }
        let until = clock() + seconds
        lock.withLock { if until > (held[key]?.until ?? 0) { held[key] = (until, error) } }
    }

    /// How much longer requests are held back, and the error that said so; nil when they aren't.
    func remaining(_ key: String) -> (seconds: Double, error: APIError)? {
        let now = clock()
        return lock.withLock { () -> (seconds: Double, error: APIError)? in
            guard let entry = held[key] else { return nil }
            guard entry.until > now else { held[key] = nil; return nil }
            return (entry.until - now, entry.error)
        }
    }

    /// Returns once nothing is held back any more. Throws the error that said to wait, without waiting, when that would
    /// take more than `longest` seconds.
    func waitOut(_ key: String, longest: Double) async throws {
        var waited = 0.0
        while let (seconds, error) = remaining(key) {
            guard waited + seconds <= longest else {
                // Asks for more than `longest`, so the retries stop here too.
                if case let .http(status, message, _) = error {
                    throw APIError.http(status: status, message: message, retryAfter: waited + seconds)
                }
                throw error
            }
            try await Task.sleep(nanoseconds: UInt64(seconds * 1_000_000_000))
            waited += seconds
        }
    }
}
