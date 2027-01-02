import Foundation

/// Limits how many STT requests run at once.
actor AsyncSemaphore {
    private var available: Int
    private var waiters: [CheckedContinuation<Void, Never>] = []

    init(_ count: Int) { available = count }

    func wait() async {
        if available > 0 { available -= 1; return }
        await withCheckedContinuation { waiters.append($0) }
    }

    func signal() {
        if waiters.isEmpty { available += 1 } else { waiters.removeFirst().resume() }
    }
}

/// Opens once, for good, and lets tasks wait for that (here: for the recording to end). A waiting task that is
/// cancelled stops waiting at once, so a task group waiting on it can finish.
final class AsyncLatch: @unchecked Sendable {
    private let lock = NSLock()
    private var isOpen = false
    private var nextID = 0
    private var waiters: [Int: CheckedContinuation<Void, Never>] = [:]

    func open() {
        let waiting = lock.withLock { () -> [CheckedContinuation<Void, Never>] in
            isOpen = true
            defer { waiters = [:] }
            return Array(waiters.values)
        }
        waiting.forEach { $0.resume() }
    }

    /// Returns once `open` has been called (at once if it already was), or the task is cancelled.
    func wait() async {
        let id = lock.withLock { () -> Int in
            nextID += 1
            return nextID
        }
        await withTaskCancellationHandler {
            await withCheckedContinuation { (continuation: CheckedContinuation<Void, Never>) in
                let now = lock.withLock { () -> Bool in
                    // Cancelled before getting here: the handler below found nothing to resume.
                    if isOpen || Task.isCancelled { return true }
                    waiters[id] = continuation
                    return false
                }
                if now { continuation.resume() }
            }
        } onCancel: {
            lock.withLock { waiters.removeValue(forKey: id) }?.resume()
        }
    }
}

public enum ChunkState: Sendable, Equatable {
    case queued
    case transcribing(attempt: Int)
    case done(String)
    case skippedSilence
    case failed(String)

    public var isFinished: Bool {
        switch self {
        case .done, .skippedSilence, .failed: return true
        default: return false
        }
    }
}

/// Where the chunks handed to a pipeline stand (see `TranscriptionPipeline.chunkCounts`).
public struct ChunkCounts: Equatable, Sendable {
    /// Transcribed, reused from `preset`, or with nothing to send (silence).
    public var answered: Int
    /// Failed after their retries (sent once more by `finish`, unless the failure is permanent).
    public var failed: Int
    /// Handed out and still waiting for an answer.
    public var outstanding: Int
    /// Of the failed ones, those the provider turned down the way it turns down every request (see
    /// `APIError.refusesEveryRequest`).
    public var refused: Int
    /// How many chunks failed since the last one that was transcribed, in the order their answers came.
    public var failureStreak: Int
    /// Of the failed ones, those the provider's rate limit kept out for longer than the policy waits.
    public var limited: Int

    public init(answered: Int, failed: Int, outstanding: Int, refused: Int = 0, failureStreak: Int = 0, limited: Int = 0) {
        self.answered = answered
        self.failed = failed
        self.outstanding = outstanding
        self.refused = refused
        self.failureStreak = failureStreak
        self.limited = limited
    }
}

public struct PipelineFailure: Error, LocalizedError, Sendable {
    public let partialText: String
    public let failedChunks: [Int]
    public let underlying: String
    /// What each of them failed with, for whether time can mend it (see `AutoRetry`).
    public var errors: [APIError] = []

    public var errorDescription: String? {
        L("有 \(failedChunks.count) 段转写失败：\(underlying)", "\(failedChunks.count) segment(s) failed: \(underlying)")
    }
}

/// Streams live audio into chunks and transcribes each chunk in the background while the user is
/// still talking. When the user stops, only the last chunk is left to transcribe, and often not even that: when the
/// speaker pauses, the audio so far is transcribed ahead of time (a speculative tail), and if they then let go of the
/// key without saying anything more, that answer is the last chunk's.
///
/// Thread-safety: `append` is called from the audio thread; all mutable state is behind `lock`.
public final class TranscriptionPipeline: @unchecked Sendable {
    public typealias ChunkObserver = @Sendable (_ index: Int, _ state: ChunkState) -> Void

    private let client: any SpeechToTextRoute
    // What holds the dictation's language is set again only by `useLanguage`, before the first chunk is asked.
    private var options: APIClient.TranscriptionOptions
    /// Another provider/model, asked too when the primary is late for a chunk or fails (see `transcribe`).
    private var backup: (client: APIClient, options: APIClient.TranscriptionOptions)?
    private let latency: TranscriptionLatency
    private let policy: RetryPolicy
    private let observer: ChunkObserver?
    private let semaphore: AsyncSemaphore
    private let trimSilence: Bool
    private let speculate: Bool
    private let onSpeculation: (@Sendable (String?) -> Void)?
    /// The recognizer on this computer, for the chunks the provider can't be reached for (see `OfflineFallback`).
    private var offline: OfflineFallbackRoute?
    /// Whether `offline` can recognise this dictation's language without the network, asked once as the pipeline starts.
    private var offlineReady: Task<Bool, Never>?
    /// Recognitions on this computer run one at a time (two at once are slower than one after the other).
    private let offlineGate = AsyncSemaphore(1)

    private let lock = NSLock()
    /// `offlineReady`'s answer once it's in (nil until then), for the retry policy, which can't wait for it.
    private var offlineReadyNow: Bool?
    /// A chunk, or the audio of a pause, was handed out with the language as it was. Under the lock.
    private var asked = false
    /// The dictation has gone over to the recognizer on this computer, for every chunk still to be transcribed.
    private var switchedOffline = false
    /// Chunks the recognizer on this computer transcribed in the provider's place.
    private var answeredOffline: Set<Int> = []
    private let chunker: Chunker
    private var chunks: [Int: AudioChunk] = [:]
    private var results: [Int: ChunkState] = [:]
    /// Chunks whose last failure was permanent (bad key, no credit…): not worth another round.
    private var permanentFailures: Set<Int> = []
    /// Chunks that failed since the last one transcribed (see `ChunkCounts.failureStreak`).
    private var failureStreak = 0
    /// Failed chunks the provider turned down as it would any request (see `ChunkCounts.refused`).
    private var refusals: Set<Int> = []
    /// Chunks whose last failure was the provider's rate limit: `finish`'s last round sends each just once more.
    private var rateLimited: Set<Int> = []
    /// What a chunk last failed with (one transcribed since may still be in here).
    private var lastErrors: [Int: APIError] = [:]
    /// Chunks that waited for the provider's rate limit: how long they took says nothing about how fast it answers.
    private var heldBack: Set<Int> = []
    private var tasks: [Int: Task<Void, Never>] = [:]
    /// Usage of every successful request, retries of the same chunk included (each one was billed).
    private var usages: [RequestUsage] = []
    private var backupUsages: [RequestUsage] = []
    private var finished = false
    /// Opened by `finish`: the recording has ended, so every chunk still out is holding up the text.
    private let recordingEnded = AsyncLatch()
    /// Every chunk has been handed out: `finish` has scheduled the tail.
    private var flushed = false
    private var cancelled = false
    /// The last chunk, once `finish` has cut it.
    private var tailIndex: Int?
    /// Which route answered each chunk that was transcribed (true: the backup).
    private var answeredByBackup: [Int: Bool] = [:]
    /// Where each chunk cut so far is in the recording, in seconds, by its index (WO-153).
    private var positions: [Int: (start: Double, end: Double)] = [:]

    /// How long the speaker has to be quiet before the audio so far is transcribed ahead of time.
    public static let pauseSeconds = 0.3
    /// The end of a recording this close to the release isn't taken for speech: letting go of the key clicks, and
    /// people breathe out. Otherwise a click after the pause voided the speculative tail (it applied in 4 of 571 timed
    /// dictations), and after a chunk cut at a pause a tail of silence and a click was sent on its own.
    public static let releaseSeconds = 0.15
    /// A chunk sent once the recording has ended is what the user waits for: when it holds at most this much audio, the
    /// backup route is asked at once alongside the main one, rather than once the main one is late (the backup won in
    /// 13% of 789 timed dictations, and then the text still took 1.79 s at the median, mostly the wait before asking it).
    /// A longer chunk keeps the delay, so two uploads of it don't share a slow uplink; so does a chunk sent while the
    /// user is still talking, which nothing waits on yet.
    public static let raceSeconds = 10.0
    /// As much quiet as the microphone otherwise stays open for after the key is let go (see `endsQuietAfterStopPress`).
    static let quietSeconds = 0.1
    private let pauses = PauseTracker()
    /// The audio not yet cut into a chunk, being transcribed ahead of time since the speaker paused.
    private var speculation: Speculation?
    /// The speculation's request once it's the last chunk's (see `adopt`), for `cancel`: the chunk's own task would stop it
    /// too, but only once it runs.
    private var adoptedRequest: Task<Outcome, Never>?
    /// How much had been appended when the dictation key was pressed to stop, while it hasn't been taken back (see
    /// `stopPressed`). Under the lock.
    private var stopPressedAt: Int?
    /// The last transcript passed to `onSpeculation`, and how many changes were worked out so far.
    private var announced: String?
    private var announcements = 0
    /// Calls `onSpeculation` one at a time, and how many changes it was told of (the newest one's number).
    private let announceLock = NSLock()
    private var announcedUpTo = 0
    private var tailSpeculative = false

    private final class Speculation: @unchecked Sendable {
        /// The pending audio when the pause was noticed; it ends where the speculation's audio ends.
        let chunk: AudioChunk
        var task: Task<Outcome, Never>?
        /// Set (under the pipeline's lock) once the request is answered.
        var outcome: Outcome?
        var end: Int { chunk.startSample + chunk.samples.count }

        init(chunk: AudioChunk) { self.chunk = chunk }
    }

    /// Whether the last chunk's transcript came from a speculative tail, so nothing was left to send when the recording
    /// ended.
    public var tailWasSpeculative: Bool { lock.withLock { tailSpeculative } }

    /// The audio so far ends in a pause a speculative tail is already transcribing: if the recording ended now, that
    /// answer would be the last chunk's (as `finish` decides it, the key's click aside). A moment more of (quiet) audio
    /// after the key is released changes nothing then.
    public var endsInCoveredPause: Bool {
        lock.withLock { speculation.map { !speechSince($0) } ?? false }
    }

    /// The dictation key was pressed to stop, and what has come in since ends in `quietSeconds` of quiet, longer than the
    /// quiet inside a word (before a "t"): nothing is being said that a moment more of audio would complete. Then the moment the microphone stays open for what was said before the key is counted from
    /// the press, not from the release (WO-221).
    public var endsQuietAfterStopPress: Bool {
        lock.withLock { () -> Bool in
            guard let stopPressedAt, pauses.sampleCount > stopPressedAt else { return false }
            // The key's own click is waited out here: it could as well be a word that starts.
            return pauses.lastSpeechEnd().map { pauses.sampleCount - $0 >= AudioFormat.sampleCount(forSeconds: Self.quietSeconds) } ?? true
        }
    }

    /// Whether the backup route answered the last chunk that was transcribed (nil when none was): the request the text
    /// waited on at the end.
    public var lastChunkUsedBackup: Bool? {
        lock.withLock { answeredByBackup.max { $0.key < $1.key }?.value }
    }

    /// Whether speech-to-text runs on this Mac (`OnDeviceRoute`): nothing to pay for, see `transcriptionCost`.
    public var isOnDevice: Bool { client is OnDeviceRoute }

    /// The chunks the recognizer on this computer transcribed because the provider couldn't be reached (see
    /// `OfflineFallback`), in order. They cost nothing: their usage isn't in `requestUsages`.
    public func offlineChunks() -> [Int] {
        lock.withLock { answeredOffline.sorted() }
    }

    /// `client`: where each chunk's transcript comes from, a provider's API or the recognizer on this Mac.
    /// `offline`: with a provider, the recognizer on this computer, which takes over while the network is down.
    /// `preset` lets a retry reuse transcripts that already succeeded (keyed by chunk index).
    /// `maxConcurrentRequests`: how many chunks are transcribed at once (a file being transcribed asks for fewer than a
    /// dictation, see `FileTranscription`).
    /// `trimSilence` sends each chunk without the silence before and after its speech (see `AudioChunk.trimmed`).
    /// `speculate` transcribes the pending audio ahead of time whenever the speaker pauses (see above).
    /// `onSpeculation` is called, on a background thread, with the whole transcript the recording would give if it ended
    /// now, once a speculative tail and every chunk before it are transcribed; with nil when that stops being true
    /// because the speaker went on. Lets the caller start cleaning the text up before the key is released. It is called
    /// one call at a time and never with a stale transcript after a newer one, so it mustn't call back into the pipeline.
    public init(
        client: any SpeechToTextRoute,
        options: APIClient.TranscriptionOptions,
        chunkConfig: Chunker.Config = Chunker.Config(),
        policy: RetryPolicy = RetryPolicy(),
        preset: [Int: String] = [:],
        backup: (client: APIClient, options: APIClient.TranscriptionOptions)? = nil,
        latency: TranscriptionLatency = TranscriptionLatency(),
        offline: OfflineFallbackRoute? = nil,
        maxConcurrentRequests: Int = 3,
        trimSilence: Bool = true,
        speculate: Bool = true,
        onSpeculation: (@Sendable (String?) -> Void)? = nil,
        observer: ChunkObserver? = nil
    ) {
        self.trimSilence = trimSilence
        self.speculate = speculate
        self.onSpeculation = onSpeculation
        self.client = client
        self.options = options
        self.backup = backup
        self.latency = latency
        self.policy = policy
        self.observer = observer
        self.offline = offline
        self.offlineReady = offline.map { route in Task { await route.isReady() } }
        self.semaphore = AsyncSemaphore(max(1, maxConcurrentRequests))
        self.chunker = Chunker(config: chunkConfig)
        for (index, text) in preset { results[index] = .done(text) }
        if let offlineReady { noteReadiness(offlineReady) }
    }

    /// Keeps the answer of `ready` for the retry policy, unless the route has been replaced since.
    private func noteReadiness(_ ready: Task<Bool, Never>) {
        Task { [weak self] in
            let answer = await ready.value
            guard let self else { return }
            self.lock.withLock { if self.offlineReady == ready { self.offlineReadyNow = answer } }
        }
    }

    /// The dictation is in `language` ("" to auto-detect) after all: a website's setting (WO-209), read while the recording
    /// was already running. Only while nothing has been asked yet, so that one recording is never heard in two languages:
    /// returns whether it holds. `offline`: the recognizer on this computer, for that language.
    public func useLanguage(_ language: String, offline: OfflineFallbackRoute?) -> Bool {
        let ready = offline.map { route in Task { await route.isReady() } }
        let holds = lock.withLock { () -> Bool in
            guard !asked, !finished, !cancelled else { return false }
            let hint = language.isEmpty ? nil : language
            self.options.language = hint
            if var changed = self.backup {
                changed.options.language = hint
                self.backup = changed
            }
            self.offline = offline
            self.offlineReady = ready
            self.offlineReadyNow = nil
            return true
        }
        if holds, let ready { noteReadiness(ready) }
        return holds
    }

    public func append(_ samples: [Int16]) {
        lock.lock()
        guard !finished, !cancelled else { lock.unlock(); return }
        let ready = chunker.append(samples)
        for chunk in ready { notePosition(chunk) }
        var speculationChanged = false
        if speculate {
            let before = speculation
            pauses.append(samples)
            if !ready.isEmpty {
                // A chunk was cut off the pending audio the speculation covers: it no longer matches the tail.
                dropSpeculation()
                pauses.forget(before: chunker.pendingStart)
            }
            updateSpeculation()
            speculationChanged = speculation !== before
        }
        lock.unlock()
        ready.forEach(schedule)
        if speculationChanged { announce() }
    }

    /// The dictation key went down to stop a hands-free recording, which ends as it comes up, unless a digit comes with it
    /// (WO-221, `SessionEffect.stopPressed`). Nothing is cut and nothing stops: from here on the key's own click isn't taken
    /// for speech. So the audio of a pause before the press, sent ahead of time, stands however long the key is held, and a
    /// pause that began just before it is sent ahead while it's held.
    public func stopPressed() {
        lock.withLock { if speculate, !finished, !cancelled { stopPressedAt = pauses.sampleCount } }
    }

    /// A digit came with that press: the recording goes on as if it hadn't been. The click counts as any sound again, so what
    /// was sent ahead before it is dropped with the next audio, and all of the audio is sent once more.
    public func stopTakenBack() {
        lock.withLock { stopPressedAt = nil }
    }

    /// The recording has ended and all of its audio is in: cuts the last chunk and sends it, without waiting for anything
    /// (WO-208). The app calls it the moment the microphone has stopped, before it closes the recording's file, saves the
    /// record and draws, none of which the request has to wait for. `finish`, which waits for the text, does it when it
    /// hasn't been done; a second call does nothing.
    public func endRecording() {
        let ended = lock.withLock { () -> (tail: AudioChunk?, adopted: Bool)? in
            guard !finished else { return nil }
            finished = true
            let tail = chunker.finish()
            tailIndex = tail?.index
            if let tail { notePosition(tail) }
            guard let speculation else { return (tail: tail, adopted: false) }
            self.speculation = nil
            // Only silence since the pause (the key's click aside): the speculative answer is the tail's.
            if let tail, tail.index == speculation.chunk.index, tail.startSample == speculation.chunk.startSample,
               !speechSince(speculation) {
                adopt(tail, speculation)
                return (tail: tail, adopted: true)
            }
            speculation.task?.cancel()
            return (tail: tail, adopted: false)
        }
        guard let ended else { return }
        recordingEnded.open()
        if let tail = ended.tail {
            if ended.adopted { observer?(tail.index, .queued) } else { schedule(tail) }
        }
        lock.withLock { flushed = true }
    }

    /// Flushes the remaining audio (`endRecording`) and waits for every chunk. Failed chunks get one more full retry
    /// round before giving up, so a brief network blip during a long dictation doesn't lose it; one that failed on the
    /// provider's rate limit gets one more attempt, once that has passed, rather than four more uploads into it.
    public func finish() async throws -> String {
        endRecording()

        await waitForAll()

        let failed = failedIndices().filter { index in lock.withLock { !permanentFailures.contains(index) } }
        if !failed.isEmpty, !isCancelled {
            for index in failed { restart(index, lastRound: true) }
            await waitForAll()
        }
        if isCancelled { throw APIError.cancelled }

        let (text, stillFailed, lastError) = snapshot()
        if !stillFailed.isEmpty {
            throw PipelineFailure(partialText: text, failedChunks: stillFailed, underlying: lastError ?? "unknown",
                                  errors: errors(of: stillFailed))
        }
        return text
    }

    public func cancel() {
        lock.lock()
        cancelled = true
        let running = Array(tasks.values)
        let speculative = [speculation?.task, adoptedRequest]
        lock.unlock()
        running.forEach { $0.cancel() }
        speculative.forEach { $0?.cancel() }
    }

    /// Where each chunk cut so far is in the recording: its start and end in seconds, by its index, as the chunker cut it
    /// (before any silence is trimmed off what's sent). A file's subtitles are timed by them (WO-153). Positions only:
    /// nothing about the audio changes.
    public func chunkTimes() -> [Int: (start: Double, end: Double)] {
        lock.withLock { positions }
    }

    /// Notes where `chunk` is in the recording. Under the lock.
    private func notePosition(_ chunk: AudioChunk) {
        positions[chunk.index] = (start: chunk.startTime,
                                  end: AudioFormat.seconds(forSampleCount: chunk.startSample + chunk.samples.count))
    }

    /// Per-chunk transcripts so far (for saving progress / history).
    public func completedTranscripts() -> [Int: String] {
        lock.lock(); defer { lock.unlock() }
        return results.compactMapValues { if case let .done(text) = $0 { return text } else { return nil } }
    }

    /// How many chunks have their answer (or needed none), of how many in all; nil until `finish` has handed out
    /// the last one, since the total isn't known before.
    public func transcriptionProgress() -> (done: Int, total: Int)? {
        lock.withLock { () -> (done: Int, total: Int)? in
            guard flushed else { return nil }
            return (results.values.filter(\.isFinished).count, results.count)
        }
    }

    /// Where the chunks so far stand: answered (or needing none, or reused from `preset`), failed, and handed out and
    /// still waiting. Unlike `transcriptionProgress` it's there before `finish`: a long recording read from a file is
    /// handed over a block at a time, held back while enough chunks are out, and stopped once they keep failing (see
    /// FileTranscription).
    public func chunkCounts() -> ChunkCounts {
        lock.withLock {
            var counts = ChunkCounts(answered: 0, failed: 0, outstanding: 0, refused: refusals.count, failureStreak: failureStreak)
            for (index, state) in results {
                switch state {
                case .done, .skippedSilence: counts.answered += 1
                case .failed:
                    counts.failed += 1
                    if rateLimited.contains(index) { counts.limited += 1 }
                case .queued, .transcribing: counts.outstanding += 1
                }
            }
            return counts
        }
    }

    /// Stops a recording handed over a block at a time (a file) whose chunks keep failing, rather than reading the rest
    /// of it only to send requests that fail too: what's still out is cancelled, and the failure `finish` would have
    /// thrown comes back, with the text so far. A dictation never stops this way.
    public func giveUp() -> PipelineFailure {
        cancel()
        let (text, failed, lastError) = snapshot()
        return PipelineFailure(partialText: text, failedChunks: failed, underlying: lastError ?? "unknown",
                               errors: errors(of: failed))
    }

    /// How many chunks' audio is still held (to be sent, or sent again in `finish`'s last round).
    var heldChunkCount: Int { lock.withLock { chunks.count } }

    /// What the requests so far used, one entry per successful request.
    public func requestUsages() -> [RequestUsage] {
        lock.withLock { usages }
    }

    /// What the main route's requests cost, and how many of them had no price: priced by `price` (USD per minute or per
    /// token of the main route's model; `preferReported` lets a cost the server reported win, as OpenRouter's does),
    /// except on this Mac, where nothing is billed.
    public func transcriptionCost(price: ModelPrice?, preferReported: Bool) -> (cost: Double, unpriced: Int) {
        if isOnDevice { return CostEstimator.transcriptions(requestUsages(), price: nil, preferReported: true) }
        return CostEstimator.transcriptions(requestUsages(), price: price, preferReported: preferReported)
    }

    /// Usage of the requests the backup route answered (priced with the backup's model).
    public func backupRequestUsages() -> [RequestUsage] {
        lock.withLock { backupUsages }
    }

    // MARK: - Private

    private var isCancelled: Bool {
        lock.lock(); defer { lock.unlock() }
        return cancelled
    }

    /// The recording has ended (`finish` was called), so every chunk still out is holding up the text, or does as soon as the
    /// key comes up (`stopPressed`).
    private var isEnding: Bool {
        lock.withLock { finished || stopPressedAt != nil }
    }

    private func schedule(_ chunk: AudioChunk) {
        lock.lock()
        // The preset's answer read under the lock: other chunks' tasks write `results` as they finish (as Windows does).
        if let preset = results[chunk.index], case .done = preset {
            lock.unlock()
            observer?(chunk.index, preset)
            return
        }
        chunks[chunk.index] = chunk
        lock.unlock()
        restart(chunk.index)
    }

    private func restart(_ index: Int, lastRound: Bool = false) {
        lock.lock()
        guard let chunk = chunks[index] else { lock.unlock(); return }
        // Cancelled since the chunk was cut (on the audio's thread): `cancel` has stopped the requests there were, and would
        // never hear of this one. Nothing said is uploaded after Esc.
        if cancelled {
            let state = ChunkState.failed(APIError.cancelled.localizedDescription)
            results[index] = state
            permanentFailures.insert(index)
            lock.unlock()
            observer?(index, state)
            return
        }
        if AudioLevel.isSilent(chunk.samples) || chunk.duration < 0.3 || isOnlyThePauseBeforeRelease(chunk) || isOnlyNoise(chunk) {
            results[index] = .skippedSilence
            chunks[index] = nil
            lock.unlock()
            observer?(index, .skippedSilence)
            return
        }
        results[index] = .queued
        asked = true
        let once = lastRound && rateLimited.contains(index)
        let task = Task { [weak self] in
            guard let self else { return }
            await self.semaphore.wait()
            let outcome = await self.run(chunk, once: once)
            await self.semaphore.signal()
            self.record(index, outcome)
        }
        tasks[index] = task
        lock.unlock()
        observer?(index, .queued)
    }

    private func record(_ index: Int, _ outcome: Outcome) {
        lock.withLock {
            results[index] = outcome.state
            // Only a failed chunk is sent again (in `finish`'s last round): the audio of the others can go, which keeps an
            // hour-long file from being held in memory as it's transcribed.
            if case .failed = outcome.state {} else { chunks[index] = nil }
            if outcome.permanent { permanentFailures.insert(index) } else { permanentFailures.remove(index) }
            if case .done = outcome.state { answeredByBackup[index] = outcome.route == .backup } else { answeredByBackup[index] = nil }
            if case .done = outcome.state, outcome.route == .offline { answeredOffline.insert(index) } else { answeredOffline.remove(index) }
            switch outcome.state {
            case .done:
                failureStreak = 0
                refusals.remove(index)
            case .failed: failureStreak += 1
            default: break
            }
        }
        observer?(index, outcome.state)
        announce()
        announceSettled()
    }

    /// Called, on a background thread, with the transcript of the chunks that are final so far, from the first one up to
    /// the first still out, whenever it grows while recording (see EarlyPolish). Called one call at a time, never with an
    /// older transcript after a newer one; it mustn't call back into the pipeline. Set it before the first audio is
    /// appended.
    public func onSettled(_ handler: (@Sendable (String) -> Void)?) {
        lock.withLock { self.settledHandler = handler }
    }

    private var settledHandler: (@Sendable (String) -> Void)?
    /// The transcript last passed to the settled handler, and its number, as for `announce`.
    private var settled = ""
    private var settledChanges = 0
    private var settledUpTo = 0
    private let settledLock = NSLock()

    private func announceSettled() {
        let change = lock.withLock { () -> (number: Int, text: String, handler: @Sendable (String) -> Void)? in
            guard let handler = self.settledHandler, !self.finished, !self.cancelled else { return nil }
            var parts: [String] = []
            var index = 0
            loop: while let state = self.results[index] {
                switch state {
                case let .done(text): parts.append(text)
                case .skippedSilence: break
                default: break loop
                }
                index += 1
            }
            let text = TranscriptJoiner.join(parts)
            guard text != self.settled else { return nil }
            self.settled = text
            self.settledChanges += 1
            return (self.settledChanges, text, handler)
        }
        guard let change else { return }
        settledLock.withLock {
            guard change.number > self.settledUpTo else { return }
            self.settledUpTo = change.number
            change.handler(change.text)
        }
    }

    /// Where the audio stops counting as speech: `releaseSeconds` before the end of what has been appended. Under the lock.
    private var releaseStart: Int {
        pauses.sampleCount - AudioFormat.sampleCount(forSeconds: Self.releaseSeconds)
    }

    /// The last chunk of a recording that was cut at a pause, holding nothing but the rest of that pause and the key's
    /// click: nothing to send (models make text up from noise). Called under the lock.
    private func isOnlyThePauseBeforeRelease(_ chunk: AudioChunk) -> Bool {
        chunk.index > 0 && chunk.index == tailIndex
            && !VoiceActivity.containsSpeech(chunk.samples, ignoringLast: AudioFormat.sampleCount(forSeconds: Self.releaseSeconds),
                                             pressedAt: stopPressedAt.map { $0 - chunk.startSample })
    }

    /// A chunk of a long silence in the middle of a dictation, holding nothing but the room's even noise: nothing to send
    /// either. Not while nothing before it was sent: then it may be all there is, and the model decides. Called under the
    /// lock.
    private func isOnlyNoise(_ chunk: AudioChunk) -> Bool {
        let follows = results.contains { index, state in
            guard index < chunk.index else { return false }
            if case .skippedSilence = state { return false }
            return true
        }
        return follows && VoiceActivity.isSteadyNoise(chunk.samples)
    }

    // MARK: - Speculative tail

    /// Whether anything was said since `speculation`'s audio, the key's clicks aside. Under the lock.
    private func speechSince(_ speculation: Speculation) -> Bool {
        pauses.speechAfter(speculation.end, before: releaseStart, pressedAt: stopPressedAt)
    }

    /// After new audio: drops the speculation if the speaker has spoken since it started, and starts one when they have
    /// been quiet for `pauseSeconds` after speaking. Called under the lock. Sound in the last `releaseSeconds` doesn't
    /// drop it yet: it may be the key's click, which `finish` leaves out too.
    private func updateSpeculation() {
        if let current = speculation {
            guard speechSince(current) else { return }
            dropSpeculation()
        }
        guard let lastSpeech = pauses.lastSpeechEnd(pressedAt: stopPressedAt),
              pauses.sampleCount - lastSpeech >= AudioFormat.sampleCount(forSeconds: Self.pauseSeconds),
              // It would only wait, and add to what the provider counts; once that has passed, the pause may still be on.
              !client.isHeldBack(options),
              let chunk = chunker.peek(), chunk.duration >= 0.3, !AudioLevel.isSilent(chunk.samples) else { return }
        if case .done = results[chunk.index] { return }

        let speculation = Speculation(chunk: chunk)
        asked = true
        speculation.task = Task { [weak self] in
            guard let self else { return (.failed(APIError.cancelled.localizedDescription), true, .primary) }
            await self.semaphore.wait()
            let outcome = await self.run(chunk, report: false)
            await self.semaphore.signal()
            self.lock.withLock { speculation.outcome = outcome }
            self.announce()
            return outcome
        }
        self.speculation = speculation
    }

    /// Cancels the speculation (the speaker went on). Called under the lock.
    private func dropSpeculation() {
        speculation?.task?.cancel()
        speculation = nil
    }

    /// Makes the speculation's request the tail's, as if the tail had been sent when the pause began. Called under the
    /// lock.
    private func adopt(_ tail: AudioChunk, _ speculation: Speculation) {
        tailSpeculative = true
        adoptedRequest = speculation.task
        // Retries (the final round) send the tail itself.
        chunks[tail.index] = tail
        results[tail.index] = .queued
        tasks[tail.index] = Task { [weak self] in
            let request = speculation.task
            let outcome = await withTaskCancellationHandler {
                await request?.value ?? (.failed(APIError.cancelled.localizedDescription), true, .primary)
            } onCancel: {
                request?.cancel()
            }
            self?.record(tail.index, outcome)
        }
    }

    /// Tells `onSpeculation` when the transcript the recording would give if it ended now changes.
    private func announce() {
        guard let onSpeculation else { return }
        let change = lock.withLock { () -> (number: Int, text: String?)? in
            guard !finished, !cancelled else { return nil }
            let text = speculativeTranscript()
            guard text != announced else { return nil }
            announced = text
            announcements += 1
            return (announcements, text)
        }
        guard let change else { return }
        // Changes are numbered in order under the lock, but two threads can get from there to here the other way round:
        // a change a newer one overtook is stale, and passing it on would leave the caller cleaning up the wrong text.
        announceLock.withLock {
            guard change.number > announcedUpTo else { return }
            announcedUpTo = change.number
            onSpeculation(change.text)
        }
    }

    /// The whole transcript with the speculation as the tail, once it and every chunk before it are done. Under the lock.
    private func speculativeTranscript() -> String? {
        guard let speculation, case let .done(tail)? = speculation.outcome?.state else { return nil }
        var parts: [String] = []
        for index in 0..<speculation.chunk.index {
            switch results[index] {
            case let .done(text)?: parts.append(text)
            case .skippedSilence?: break
            default: return nil
            }
        }
        parts.append(tail)
        return TranscriptJoiner.join(parts)
    }

    // MARK: - Requests

    /// Which route answered a chunk: the main one, the backup, or the recognizer on this computer in their place.
    private enum Answerer { case primary, backup, offline }

    /// A chunk's request: its state, whether a failure is permanent, and which route answered.
    private typealias Outcome = (state: ChunkState, permanent: Bool, route: Answerer)

    /// `report` is false for a speculative tail: nothing is waiting on it yet, so the observer isn't told.
    /// `once`: a single attempt, with no retries.
    private func run(_ chunk: AudioChunk, report: Bool = true, once: Bool = false) async -> Outcome {
        if Task.isCancelled { return (.failed(APIError.cancelled.localizedDescription), true, .primary) }
        if report { observer?(chunk.index, .transcribing(attempt: 1)) }
        let whole = chunk
        let chunk = trimSilence ? chunk.trimmed() : chunk
        do {
            let (result, route) = try await transcribe(chunk, report: report, once: once)
            noteUsage(result, route)
            let answer = try await checked(result.text, from: route, whole: whole, sent: chunk, report: report)
            return (.done(answer.text), false, answer.route)
        } catch {
            let apiError = APIError.from(error)
            lock.withLock {
                if apiError.refusesEveryRequest { refusals.insert(chunk.index) }
                if apiError.isRateLimit { rateLimited.insert(chunk.index) } else { rateLimited.remove(chunk.index) }
                if apiError != .cancelled { lastErrors[chunk.index] = apiError }
            }
            return (.failed(apiError.localizedDescription), !apiError.isRetryable, .primary)
        }
    }

    /// The recognizer on this computer bills nothing: its chunks cost nothing at the provider's price.
    private func noteUsage(_ result: APIClient.TranscriptionResult, _ route: Answerer) {
        guard let usage = result.usage, route != .offline else { return }
        lock.withLock { if route == .backup { backupUsages.append(usage) } else { usages.append(usage) } }
    }

    /// How long a second answer may take, besides half the audio's length: the first one is there, and the text waits.
    private static let secondAnswerSeconds = 8.0
    /// Blank answers a second request confirmed, after which the others are believed (a recording of music, say). Under the
    /// lock.
    private var confirmedBlanks = 0
    private static let maxConfirmedBlanks = 2

    /// A provider's answer to a chunk, if it's believable for its audio (see `AnswerCheck`). One that isn't is asked for once
    /// more: a blank one on the other route where there is one, the vocabulary read back on the same one without it.
    /// `whole`: the chunk as recorded, where `sent` is without the silence around it. What goes wrong with the second
    /// request leaves the first answer.
    private func checked(_ answer: String, from route: Answerer, whole: AudioChunk, sent chunk: AudioChunk,
                         report: Bool) async throws -> (text: String, route: Answerer) {
        guard route != .offline, !isOnDevice else { return (answer, route) }
        let asked = requestRoute(route)
        let hints = (asked.client as? APIClient)?.promptedTerms(asked.options) ?? []
        guard AnswerCheck.isBlank(answer) || AnswerCheck.isKnownInvention(answer) || AnswerCheck.isHintEcho(answer, hints: hints) else {
            return (answer, route)
        }
        let evidence = AnswerCheck.evidence(whole.samples)
        let first = AnswerCheck.withoutInvention(answer, evidence: evidence)
        guard let doubt = AnswerCheck.doubt(first, hints: hints, evidence: evidence) else { return (first, route) }
        if doubt == .blank, lock.withLock({ confirmedBlanks >= Self.maxConfirmedBlanks }) { return (first, route) }
        // Nothing waits on a speculative tail, and most are dropped as the speaker goes on: only once it's the last chunk.
        if !report { await recordingEnded.wait() }
        try Task.checkCancellation()

        let again: Answerer = doubt == .hintEcho || backup == nil ? route : route == .backup ? .primary : .backup
        var (client, options) = requestRoute(again)
        // A prompt can be what silenced the model, too.
        if let api = client as? APIClient, !api.promptedTerms(options).isEmpty { options.vocabulary = [] }
        let result: APIClient.TranscriptionResult
        do {
            result = try await withTimeout(Self.secondAnswerSeconds + chunk.duration / 2) { [client, options] in
                try await self.attempt(client, options, chunk, policy: RetryPolicy(maxAttempts: 1), report: false)
            }
        } catch {
            try Task.checkCancellation()
            return (first, route)
        }
        noteUsage(result, again)
        let second = AnswerCheck.withoutInvention(result.text, evidence: evidence)
        let takes = AnswerCheck.takesSecond(second, over: first, doubt: doubt, evidence: evidence)
        NetLog.write("stt chunk \(chunk.index): asked again (\(doubt.rawValue)), " + (takes ? "second answer used" : "first answer kept"))
        if takes { return (second, again) }
        if doubt == .blank { lock.withLock { confirmedBlanks += 1 } }
        return (first, route)
    }

    private func requestRoute(_ route: Answerer) -> (client: any SpeechToTextRoute, options: APIClient.TranscriptionOptions) {
        if route == .backup, let backup { return (backup.client, backup.options) }
        return (client, options)
    }

    private enum Attempt: Sendable {
        case primary(Result<APIClient.TranscriptionResult, Error>)
        case backup(Result<APIClient.TranscriptionResult, Error>)
        case late
    }

    private func attempt(_ route: any SpeechToTextRoute, _ options: APIClient.TranscriptionOptions, _ chunk: AudioChunk,
                         policy: RetryPolicy? = nil, report: Bool, once: Bool = false) async throws -> APIClient.TranscriptionResult {
        var policy = policy ?? providerPolicy
        if once {
            policy.maxAttempts = 1
            policy.waitsOutLimits = false
        }
        return try await route.transcribeDetailedWithRetry(
            samples: chunk.samples, options: options, policy: policy,
            onRetry: { [weak self, observer] attempt, error in
                if ProcessInfo.processInfo.environment["OPENTYPELESS_DEBUG"] != nil {
                    FileHandle.standardError.write(Data("  chunk \(chunk.index) attempt \(attempt) failed: \(error)\n".utf8))
                }
                if error.isRateLimit { self?.noteHeldBack(chunk) }
                if report { observer?(chunk.index, .transcribing(attempt: attempt + 1)) }
            }
        )
    }

    /// `policy`, and with the recognizer on this computer to take over, no more retries once they can't help (see
    /// `OfflineFallback.takesOver`).
    private var providerPolicy: RetryPolicy {
        guard let offline else { return policy }
        var policy = self.policy
        let stopsEarly = policy.stopsEarly
        policy.stopsEarly = { [weak self] error in
            if stopsEarly?(error) == true { return true }
            let ready = self?.lock.withLock { self?.offlineReadyNow } ?? nil
            return OfflineFallback.takesOver(after: error, retriesLeft: true, networkDown: offline.networkDown(),
                                             ready: ready == true)
        }
        return policy
    }

    /// One chunk. With the recognizer on this computer to stand in (`offline`), on it while the network is down or once
    /// the dictation has gone over to it, and on it too when the provider can't be reached for it: the rest of the
    /// dictation then goes there too, without waiting on the network again.
    private func transcribe(_ chunk: AudioChunk, report: Bool, once: Bool) async throws -> (APIClient.TranscriptionResult, Answerer) {
        guard let offline, let offlineReady else { return try await transcribeOnProvider(chunk, report: report, once: once) }
        let switched = lock.withLock { switchedOffline }
        let down = offline.networkDown()
        // Readiness is only waited for (a moment, once) when it matters.
        if switched || down, OfflineFallback.skipsProvider(switched: switched, networkDown: down, ready: await offlineReady.value) {
            lock.withLock { switchedOffline = true }
            return (try await recognizeOffline(chunk, on: offline, report: report), .offline)
        }
        do {
            return try await transcribeOnProvider(chunk, report: report, once: once)
        } catch {
            guard !Task.isCancelled,
                  OfflineFallback.takesOver(after: APIError.from(error), retriesLeft: false, networkDown: offline.networkDown(),
                                            ready: await offlineReady.value) else { throw error }
            lock.withLock { switchedOffline = true }
            if ProcessInfo.processInfo.environment["OPENTYPELESS_DEBUG"] != nil {
                FileHandle.standardError.write(Data("  chunk \(chunk.index): provider unreachable (\(error)), recognised on this computer\n".utf8))
            }
            return (try await recognizeOffline(chunk, on: offline, report: report), .offline)
        }
    }

    /// One chunk on the recognizer on this computer, one at a time.
    private func recognizeOffline(_ chunk: AudioChunk, on offline: OfflineFallbackRoute,
                                  report: Bool) async throws -> APIClient.TranscriptionResult {
        await offlineGate.wait()
        do {
            let result = try await attempt(offline.route, options, chunk, policy: OnDeviceRoute.policy, report: report)
            await offlineGate.signal()
            return result
        } catch {
            await offlineGate.signal()
            throw error
        }
    }

    /// One chunk, on the primary route; with a backup route, the backup is asked too once the primary has failed,
    /// or is late (see `TranscriptionLatency`, and `raceSeconds` for a chunk sent after the recording ended) and the
    /// recording has ended, and whichever answers first is used; the other is cancelled.
    private func transcribeOnProvider(_ chunk: AudioChunk, report: Bool,
                                      once: Bool) async throws -> (APIClient.TranscriptionResult, Answerer) {
        let start = ProcessInfo.processInfo.systemUptime
        if client.isHeldBack(options) { noteHeldBack(chunk) }
        guard let backup else {
            let result = try await attempt(client, options, chunk, report: report, once: once)
            recordLatency(since: start, of: chunk)
            return (result, .primary)
        }
        let delay = hedgeDelay(for: chunk)
        // With another route to ask, no rate limit of this one's is waited out longer than a dictation's.
        var policy = providerPolicy
        if policy.waitsOutLimits {
            policy.waitsOutLimits = false
            policy.longestWait = min(policy.longestWait, RetryPolicy().longestWait)
        }
        return try await withThrowingTaskGroup(of: Attempt.self) { group in
            group.addTask { [policy] in
                do { return .primary(.success(try await self.attempt(self.client, self.options, chunk, policy: policy,
                                                                          report: report, once: once))) }
                catch { return .primary(.failure(error)) }
            }
            group.addTask {
                if delay > 0 { try? await Task.sleep(nanoseconds: UInt64(delay * 1_000_000_000)) }
                // While the user is still talking nothing waits on this chunk yet, so the backup isn't worth paying
                // for; once the recording ends, a chunk that is late by then is asked of the backup at once.
                await self.recordingEnded.wait()
                return .late
            }
            var backupStarted = false
            var primaryError: Error?
            var backupFailed = false
            while let outcome = try await group.next() {
                var askBackup = false
                switch outcome {
                case .late:
                    askBackup = primaryError == nil
                case let .primary(.success(result)):
                    group.cancelAll()
                    recordLatency(since: start, of: chunk)
                    return (result, .primary)
                case let .primary(.failure(error)):
                    if APIError.from(error) == .cancelled || backupFailed {
                        group.cancelAll()
                        throw error
                    }
                    primaryError = error
                    askBackup = true
                case let .backup(.success(result)):
                    group.cancelAll()
                    return (result, .backup)
                case .backup(.failure):
                    backupFailed = true
                    if let primaryError {
                        group.cancelAll()
                        throw primaryError
                    }
                }
                if askBackup, !backupStarted {
                    backupStarted = true
                    group.addTask {
                        do { return .backup(.success(try await self.attempt(backup.client, backup.options, chunk, report: report,
                                                                                 once: once))) }
                        catch { return .backup(.failure(error)) }
                    }
                }
            }
            throw primaryError ?? APIError.cancelled
        }
    }

    /// How long the primary route has for a chunk before the backup is asked too: nothing for a short chunk sent once
    /// the recording has ended (see `raceSeconds`), or while the key that ends it is down (the backup is asked at the release
    /// then, once `recordingEnded` opens), or while its provider has asked to be left alone, else until it's late.
    private func hedgeDelay(for chunk: AudioChunk) -> Double {
        if isEnding, chunk.duration <= Self.raceSeconds { return 0 }
        if client.isHeldBack(options) { return 0 }
        return latency.hedgeDelay(forAudioSeconds: chunk.duration)
    }

    private func noteHeldBack(_ chunk: AudioChunk) {
        lock.withLock { _ = heldBack.insert(chunk.index) }
    }

    private func recordLatency(since start: TimeInterval, of chunk: AudioChunk) {
        guard !lock.withLock({ heldBack.contains(chunk.index) }) else { return }
        latency.record(latency: ProcessInfo.processInfo.systemUptime - start, audioSeconds: chunk.duration)
    }

    /// How many chunks the backup route transcribed.
    public func backupChunkCount() -> Int {
        lock.withLock { answeredByBackup.values.filter { $0 }.count }
    }

    private func waitForAll() async {
        while true {
            let pending = lock.withLock {
                tasks.filter { results[$0.key]?.isFinished != true }.map(\.value)
            }
            if pending.isEmpty { return }
            for task in pending { await task.value }
        }
    }

    private func failedIndices() -> [Int] {
        lock.lock(); defer { lock.unlock() }
        return results.compactMap { if case .failed = $0.value { return $0.key } else { return nil } }.sorted()
    }

    private func errors(of failed: [Int]) -> [APIError] {
        // One that isn't known is as good as one that can't be mended.
        lock.withLock { failed.map { lastErrors[$0] ?? .badResponse("unknown") } }
    }

    private func snapshot() -> (String, [Int], String?) {
        lock.lock(); defer { lock.unlock() }
        var parts: [String] = []
        var failed: [Int] = []
        var lastError: String?
        for index in results.keys.sorted() {
            switch results[index]! {
            case let .done(text): parts.append(text)
            case let .failed(message): failed.append(index); lastError = message
            default: break
            }
        }
        return (TranscriptJoiner.join(parts), failed, lastError)
    }
}
