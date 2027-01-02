import Foundation

/// Writes the app's own small files (History's `session.json`, the usage ledger) off the main thread, one at a time, in
/// the order they were first asked for (docs/DESIGN.md §Persistence).
///
/// The caller encodes the bytes (a snapshot of the record, on its own thread), so the worker never touches app state.
/// Only the newest bytes waiting for a file are kept: three saves of one record in a row are one write, with the last
/// bytes. `cancel(under:)` drops what's waiting under a folder, and waits for a write already going there, before the
/// folder is removed, so a write can never bring a deleted dictation back. `flush` writes what's waiting and returns when
/// it's done, or after at most two seconds (at quit).
///
/// A write that fails is tried again after each of `retryDelays` (something else may hold the file for a moment, the disk
/// may be full until the user makes room) while the others go on, unless newer bytes are asked for meanwhile or
/// `cancel(under:)` covers it. Once it has failed after the last of them too it's given up and reported to `onFailure`.
/// `flush` doesn't wait for the worker's next try: it tries at once, then after the same delays, and a last time when its
/// own time is up.
///
/// WO-129: `flush` writes on its caller's thread whatever the worker hasn't taken yet, instead of waiting for `queue` to
/// start the worker, so at quit a busy system can't make the two seconds lose a write. The worker and `flush` take writes
/// from the same list under the lock, one at a time: each write happens once, in order, and the one in flight (whoever
/// writes it) is what `cancel(under:)` waits for.
///
/// Every write is atomic, as before (a temporary file next to it, then a rename).
public final class WriteQueue: @unchecked Sendable {
    /// Writes one file. Throws what the file system throws.
    public typealias Write = @Sendable (URL, Data) throws -> Void

    /// How long `flush` and `cancel(under:)` wait at most.
    public static let defaultWait: TimeInterval = 2

    /// How long a failed write waits before each further try: about six seconds in all.
    public static let defaultRetryDelays: [TimeInterval] = [0.1, 0.3, 0.8, 1.6, 3.2]

    /// A file's newest bytes, and how many tries at writing them have failed.
    private struct Item {
        let url: URL
        let data: Data
        var failures = 0
    }

    /// A write that failed, waiting to be tried again.
    private struct Retry {
        var item: Item
        /// When `flush` may try it; the worker goes by its own timer (`requeue`).
        let due: Date
        /// Tells this wait from a later one for the same file.
        let number: Int
    }

    private let queue: DispatchQueue
    private let write: Write
    private let retryDelays: [TimeInterval]
    private let onRetry: @Sendable (URL, Error) -> Void
    private let onFailure: @Sendable (URL, Error) -> Void

    /// Guards everything below; signalled whenever a write ends.
    private let condition = NSCondition()
    /// Paths waiting to be written, in the order they were first asked for.
    private var order: [String] = []
    /// The newest bytes waiting for each path in `order`.
    private var pending: [String: Item] = [:]
    /// Failed writes waiting to be tried again, by path. A path is here or in `pending`, never in both.
    private var retrying: [String: Retry] = [:]
    private var retryNumber = 0
    /// The path being written now, by the worker or by `flush`, if any. Only one at a time.
    private var inFlight: String?
    /// `cancel(under:)` covered the write in flight: should it fail, it isn't tried again.
    private var inFlightCancelled = false
    /// A drain is scheduled on `queue` or running there.
    private var draining = false

    public init(label: String = "OpenTypeless.WriteQueue",
                write: @escaping Write = { url, data in try data.write(to: url, options: .atomic) },
                retryDelays: [TimeInterval] = WriteQueue.defaultRetryDelays,
                onRetry: @escaping @Sendable (URL, Error) -> Void = { _, _ in },
                onFailure: @escaping @Sendable (URL, Error) -> Void = { _, _ in }) {
        queue = DispatchQueue(label: label, qos: .utility)
        self.write = write
        self.retryDelays = retryDelays
        self.onRetry = onRetry
        self.onFailure = onFailure
    }

    /// Writes `data` to `url` soon, off the calling thread. Bytes still waiting for the same file are replaced, also ones
    /// that failed and wait to be tried again.
    public func enqueue(_ data: Data, to url: URL) {
        let key = Self.key(url)
        condition.lock()
        if pending[key] == nil { order.append(key) }
        pending[key] = Item(url: url, data: data)
        retrying[key] = nil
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
        retrying = retrying.filter { !Self.isPath($0.key, under: prefix) }
        while let current = inFlight, Self.isPath(current, under: prefix) {
            inFlightCancelled = true
            if !condition.wait(until: deadline) { break }
        }
    }

    /// Writes everything waiting and returns once it's written (true), or after `timeout` (false). What the worker hasn't
    /// taken is written here, on the calling thread (WO-129); a write the worker has in flight is waited for. A write this
    /// thread has started is finished, even past the timeout. One that failed before is tried at once, then after its
    /// delays, and a last time as the timeout ends.
    @discardableResult
    public func flush(timeout: TimeInterval = WriteQueue.defaultWait) -> Bool {
        let deadline = Date(timeIntervalSinceNow: timeout)
        var triedLast = false
        condition.lock()
        requeue { _ in true }
        while true {
            while inFlight != nil || order.isEmpty {
                if inFlight == nil && retrying.isEmpty {
                    condition.unlock()
                    return true
                }
                if Date() >= deadline {
                    guard inFlight == nil, !triedLast else {
                        condition.unlock()
                        return false
                    }
                    triedLast = true
                    requeue { _ in true }
                    continue
                }
                // The worker is writing one: wait for it to end, then take the next if it hasn't. Or only failed ones are
                // left: wait for the first that's due.
                let due = inFlight == nil ? retrying.values.map(\.due).min() ?? deadline : deadline
                condition.wait(until: min(due, deadline))
                let now = Date()
                requeue { $0.due <= now }
            }
            if Date() >= deadline && !triedLast {
                condition.unlock()
                return false
            }
            let next = takeNext()
            condition.unlock()
            writeOne(next)
            condition.lock()
        }
    }

    /// Writes waiting for the worker, or to be tried again (for tests and diagnostics).
    public var pendingCount: Int {
        condition.lock()
        defer { condition.unlock() }
        return order.count + retrying.count
    }

    /// On `queue`: writes what's waiting, oldest first, until nothing is.
    private func drain() {
        while true {
            condition.lock()
            // `flush` is writing one on its caller's thread (WO-129): one write at a time, so wait for it to end.
            while inFlight != nil { condition.wait() }
            guard !order.isEmpty else {
                draining = false
                condition.broadcast()
                condition.unlock()
                return
            }
            let next = takeNext()
            condition.unlock()
            writeOne(next)
        }
    }

    /// Under the lock, with nothing in flight: takes the oldest waiting write and marks it in flight.
    private func takeNext() -> Item? {
        let key = order.removeFirst()
        let item = pending.removeValue(forKey: key)
        inFlight = item == nil ? nil : key
        inFlightCancelled = false
        return item
    }

    /// Outside the lock: writes one item taken by `takeNext`, and ends the write. One that failed waits to be tried again,
    /// or is given up and reported. Nothing for no item (`takeNext` then marked nothing in flight).
    private func writeOne(_ item: Item?) {
        guard var item else { return }
        do {
            try write(item.url, item.data)
        } catch {
            item.failures += 1
            condition.lock()
            let key = inFlight ?? Self.key(item.url)
            // Newer bytes are waiting, or its folder is going: nothing is lost with these.
            let moot = inFlightCancelled || pending[key] != nil
            let retries = !moot && item.failures <= retryDelays.count
            if retries { retryLater(item, key: key, after: retryDelays[item.failures - 1]) }
            condition.unlock()
            if retries { onRetry(item.url, error) } else if !moot { onFailure(item.url, error) }
        }
        condition.lock()
        inFlight = nil
        condition.broadcast()
        condition.unlock()
    }

    /// Under the lock: keeps a failed write for another try after `delay`.
    private func retryLater(_ item: Item, key: String, after delay: TimeInterval) {
        retryNumber += 1
        let number = retryNumber
        retrying[key] = Retry(item: item, due: Date(timeIntervalSinceNow: delay), number: number)
        queue.asyncAfter(deadline: .now() + delay) { [weak self] in
            guard let self else { return }
            self.condition.lock()
            self.requeue { $0.number == number }
            self.condition.unlock()
        }
    }

    /// Under the lock: the failed writes `isDue` picks wait for the worker again, like any other.
    private func requeue(_ isDue: (Retry) -> Bool) {
        let due = retrying.filter { isDue($0.value) }.sorted { $0.value.number < $1.value.number }
        guard !due.isEmpty else { return }
        for (key, retry) in due {
            retrying[key] = nil
            order.append(key)
            pending[key] = retry.item
        }
        if !draining {
            draining = true
            queue.async { self.drain() }
        }
        condition.broadcast()
    }

    private static func key(_ url: URL) -> String {
        url.standardizedFileURL.path
    }

    private static func isPath(_ path: String, under prefix: String) -> Bool {
        path == prefix || path.hasPrefix(prefix.hasSuffix("/") ? prefix : prefix + "/")
    }
}
