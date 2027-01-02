import Foundation

/// Where microphone samples go. While the microphone is kept warm between dictations, the last moments are held
/// in a short pre-roll; when a dictation starts, that pre-roll is handed over first and everything after it
/// follows in order, so the first syllable is there even when speaking starts right as the key goes down.
///
/// Thread-safe: `deliver` runs on the audio thread, `begin` / `end` on the main thread.
public final class AudioSink: @unchecked Sendable {
    public typealias Handler = ([Int16]) -> Void

    private let lock = NSLock()
    private let capacity: Int
    private var preRoll: [Int16] = []
    private var handler: Handler?
    /// Between dictations: whether samples go into the pre-roll (a warm microphone's) or are dropped (see `end`).
    private var keepsPreRoll = true

    /// `preRollSeconds` of audio are kept while no dictation is running.
    public init(preRollSeconds: Double = 0.4) {
        capacity = AudioFormat.sampleCount(forSeconds: preRollSeconds)
    }

    public var isRecording: Bool { lock.withLock { handler != nil } }

    /// Samples from the microphone, in order.
    public func deliver(_ samples: [Int16]) {
        lock.lock()
        defer { lock.unlock() }
        if let handler {
            handler(samples)
            return
        }
        guard keepsPreRoll else { return }
        preRoll.append(contentsOf: samples)
        if preRoll.count > capacity { preRoll.removeFirst(preRoll.count - capacity) }
    }

    /// Starts sending samples to `handler`, beginning with the pre-roll. Returns how many pre-roll samples it got.
    @discardableResult
    public func begin(_ handler: @escaping Handler) -> Int {
        lock.lock()
        defer { lock.unlock() }
        let held = preRoll
        preRoll.removeAll(keepingCapacity: true)
        if !held.isEmpty { handler(held) }
        self.handler = handler
        return held.count
    }

    /// Stops sending samples on; the pre-roll starts filling again. `keepsPreRoll`: false when the microphone is being
    /// stopped too, which may go on while the last request is already out: what it still delivers isn't the next
    /// dictation's.
    public func end(keepsPreRoll: Bool = true) {
        lock.withLock {
            handler = nil
            self.keepsPreRoll = keepsPreRoll
            preRoll.removeAll(keepingCapacity: true)
        }
    }
}
