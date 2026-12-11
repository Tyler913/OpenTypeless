import Foundation

/// Writes the app's own small files (History's `session.json`, the usage ledger) off the main thread, one at a time, in
/// the order they were first asked for (docs/DESIGN.md §Persistence).
///
/// The caller encodes the bytes (a snapshot of the record, on its own thread), so the worker never touches app state.
/// Only the newest bytes waiting for a file are kept: three saves of one record in a row are one write, with the last
/// bytes. `cancel(under:)` drops what's waiting under a folder, and waits for a write already going there, before the
/// folder is removed, so a write can never bring a deleted dictation back. `flush` writes what's waiting and returns when
/// it's done, or after at most two seconds (at quit). A write that fails is reported to `onFailure` and the queue goes on.
///
/// Every write is atomic, as before (a temporary file next to it, then a rename).
public final class WriteQueue: @unchecked Sendable {
    /// Writes one file. Throws what the file system throws.
    public typealias Write = @Sendable (URL, Data) throws -> Void

    /// How long `flush` and `cancel(under:)` wait at most.
    public static let defaultWait: TimeInterval = 2

    private let queue: DispatchQueue
    private let write: Write
    private let onFailure: @Sendable (URL, Error) -> Void

    /// Guards everything below; signalled whenever a write ends.
    private let condition = NSCondition()
    /// Paths waiting to be written, in the order they were first asked for.
    private var order: [String] = []
    /// The newest bytes waiting for each path in `order`.
    private var pending: [String: (url: URL, data: Data)] = [:]
    /// The path being written now, if any.
    private var inFlight: String?
    /// A drain is scheduled on `queue` or running there.
    private var draining = false

    public init(label: String = "OpenTypeless.WriteQueue",
                write: @escaping Write = { url, data in try data.write(to: url, options: .atomic) },
                onFailure: @escaping @Sendable (URL, Error) -> Void = { _, _ in }) {
        queue = DispatchQueue(label: label, qos: .utility)
        self.write = write
        self.onFailure = onFailure
    }

    /// Writes `data` to `url` soon, off the calling thread. Bytes still waiting for the same file are replaced.
    public func enqueue(_ data: Data, to url: URL) {
        let key = Self.key(url)
        condition.lock()
        if pending[key] == nil { order.append(key) }
        pending[key] = (url, data)
        let start = !draining
        draining = true
        condition.unlock()
        if start { queue.async { self.drain() } }
    }

    /// Drops every write waiting under `folder` (or for `folder` itself), and waits (at most `timeout`) for one already
    /// being written there to end, so the folder can be removed without a write coming after it.
    public func cancel(under folder: URL, timeout: TimeInterval = WriteQueue.defaultWait) {
        let prefix = Self.key(folder)
        let deadline = Date(timeIntervalSinceNow: timeout)
        condition.lock()
        defer { condition.unlock() }
        order.removeAll { Self.isPath($0, under: prefix) }
        pending = pending.filter { !Self.isPath($0.key, under: prefix) }
        while let current = inFlight, Self.isPath(current, under: prefix) {
            if !condition.wait(until: deadline) { break }
        }
    }

    /// Writes everything waiting and returns once it's written (true), or after `timeout` (false).
    @discardableResult
    public func flush(timeout: TimeInterval = WriteQueue.defaultWait) -> Bool {
        let deadline = Date(timeIntervalSinceNow: timeout)
        condition.lock()
        defer { condition.unlock() }
        while !order.isEmpty || inFlight != nil {
            if !condition.wait(until: deadline) { return order.isEmpty && inFlight == nil }
        }
        return true
    }

    /// Writes waiting for the worker (for tests and diagnostics).
    public var pendingCount: Int {
        condition.lock()
        defer { condition.unlock() }
        return order.count
    }

    /// On `queue`: writes what's waiting, oldest first, until nothing is.
    private func drain() {
        while true {
            condition.lock()
            guard !order.isEmpty else {
                draining = false
                condition.broadcast()
                condition.unlock()
                return
            }
            let key = order.removeFirst()
            let item = pending.removeValue(forKey: key)
            inFlight = item == nil ? nil : key
            condition.unlock()

            if let item {
                do {
                    try write(item.url, item.data)
                } catch {
                    onFailure(item.url, error)
                }
            }

            condition.lock()
            inFlight = nil
            condition.broadcast()
            condition.unlock()
        }
    }

    private static func key(_ url: URL) -> String {
        url.standardizedFileURL.path
    }

    private static func isPath(_ path: String, under prefix: String) -> Bool {
        path == prefix || path.hasPrefix(prefix.hasSuffix("/") ? prefix : prefix + "/")
    }
}
