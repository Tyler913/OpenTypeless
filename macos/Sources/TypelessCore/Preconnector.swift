import Foundation

extension APIClient {
    /// Opens a connection to the provider ahead of the first real request, so that request doesn't wait for DNS, TCP
    /// and TLS. A HEAD request for the base URL, with no key: any answer, even an error status, leaves a warm
    /// connection in the shared session. Never throws: returns whether there was one.
    @discardableResult
    public func preconnect() async -> Bool {
        var request = URLRequest(url: endpoint.baseURL)
        request.httpMethod = "HEAD"
        request.timeoutInterval = 10
        // Only a head start: the real request connects by itself.
        return (try? await session.data(for: request)) != nil
    }
}

/// Warms the connections a dictation is about to use: called when the key goes down (and every so often while
/// recording), so the first speech-to-text and clean-up requests don't pay for setting up a connection. Each host is
/// warmed once however many routes use it, and not again within `minimumInterval` seconds, unless that failed or the
/// connections may be gone (see `forget`).
public final class Preconnector: @unchecked Sendable {
    private let minimumInterval: Double
    private let clock: @Sendable () -> Double
    private let lock = NSLock()
    private var warmedAt: [String: Double] = [:]

    public init(minimumInterval: Double = 20,
                clock: @escaping @Sendable () -> Double = { ProcessInfo.processInfo.systemUptime }) {
        self.minimumInterval = minimumInterval
        self.clock = clock
    }

    /// Starts a `preconnect` for each host not warmed recently; returns them (for tests).
    @discardableResult
    public func warm(_ clients: [APIClient?]) -> [Task<Void, Never>] {
        let now = clock()
        var started: [Task<Void, Never>] = []
        for case let client? in clients {
            let url = client.endpoint.baseURL
            let host = "\(url.scheme ?? "")://\(url.host ?? "")" + (url.port.map { ":\($0)" } ?? "")
            let due = lock.withLock { () -> Bool in
                if let at = warmedAt[host], now - at < minimumInterval { return false }
                warmedAt[host] = now
                return true
            }
            guard due else { continue }
            started.append(Task {
                if await client.preconnect() { return }
                // No connection came of it, so the next key down tries again.
                lock.withLock { if warmedAt[host] == now { warmedAt[host] = nil } }
            })
        }
        return started
    }

    /// The network changed or the computer woke: the connections opened so far may be gone, so the next dictation warms
    /// every host again.
    public func forget() { lock.withLock { warmedAt = [:] } }
}
