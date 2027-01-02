import Foundation
import Testing
@testable import TypelessCore

/// Random recordings through `TranscriptionPipeline`, with a provider that fails, is late, answers out of order and turns
/// requests down, and a dictation that is cancelled at any moment. Every sample carries the number of its word, and the
/// provider answers with how much of each word it heard, so a word lost, sent twice or put in the wrong place shows.
/// Windows runs the same (`PipelineRandomTests.cs`).
@Suite struct PipelineRandomTests {
    @Test(.timeLimit(.minutes(10)))
    func everyWordIsInTheTextOrInAFailure() async {
        await RandomRuns.check(500, atOnce: 16) { random, steps in
            await PipelineWorld(random: random, steps: steps).run()
        }
    }

    /// Esc between the cut of a chunk and its request, on two threads: here as the first of three chunks is told of.
    @Test func aChunkCutAsTheDictationIsCancelledIsNotSent() async {
        let provider = Provider(random: SeededRandom(seed: 1), trouble: 0), hold = Holder()
        let pipeline = TranscriptionPipeline(client: provider, options: APIClient.TranscriptionOptions(model: "fake"),
                                             chunkConfig: Chunker.Config(minSeconds: 0.5, maxSeconds: 1, pauseCutSeconds: 5), speculate: false,
                                             observer: { index, state in
            guard index == 0, state == .queued else { return }
            hold.pipeline?.cancel()
            provider.cancelled()
        })
        hold.pipeline = pipeline
        var speech = Speech()
        speech.say(3.5)
        pipeline.append(speech.samples)
        await #expect(throws: APIError.cancelled) { try await pipeline.finish() }
        #expect(provider.found == nil)
        #expect(provider.requestCount <= 1) // the first one's may have been on its way
    }
}

/// What was said: silence with words in it, each a number. Their samples go above and below zero by their place, so that
/// no two pieces of a word are the same audio.
private struct Speech {
    static let rate = AudioFormat.sampleCount(forSeconds: 1)
    static let silence: Int16 = 10, click: Int16 = 900, firstWord: Int16 = 1000

    private(set) var samples: [Int16] = []
    private(set) var words: [(number: Int, start: Int, count: Int)] = []

    mutating func add(_ value: Int16, _ seconds: Double) {
        for place in samples.count..<(samples.count + Int(seconds * Double(Self.rate))) {
            let isBelow = (UInt64(place) &* 0x9E37_79B9_7F4A_7C15) >> 63 == 1
            samples.append(isBelow ? -value : value)
        }
    }

    mutating func say(_ seconds: Double) {
        let number = words.count, start = samples.count
        add(Self.firstWord + Int16(number), seconds)
        words.append((number, start, samples.count - start))
    }

    /// The transcript of some audio: "w3x4800" is 4800 samples of word 3.
    static func transcript(_ samples: [Int16]) -> String {
        var parts: [(word: Int16, count: Int)] = []
        for sample in samples.lazy.map(abs) where sample >= firstWord {
            if parts.last?.word == sample { parts[parts.count - 1].count += 1 } else { parts.append((sample, 1)) }
        }
        return parts.map { "w\($0.word - firstWord)x\($0.count)" }.joined(separator: " ")
    }

    static func read(_ text: String) -> [(word: Int, count: Int)]? {
        var parts: [(word: Int, count: Int)] = []
        for token in text.split(separator: " ") {
            let numbers = token.dropFirst().split(separator: "x").compactMap { Int($0) }
            guard token.first == "w", numbers.count == 2 else { return nil }
            parts.append((numbers[0], numbers[1]))
        }
        return parts
    }
}

private final class Provider: SpeechToTextRoute, @unchecked Sendable {
    private let lock = NSLock()
    private var random: SeededRandom
    private let trouble: Int
    private var requests: [[Int16]: Int] = [:]
    private var problem: String?
    private var isCancelled = false

    /// `trouble`: how many requests of a hundred go wrong.
    init(random: SeededRandom, trouble: Int) {
        self.random = random
        self.trouble = trouble
    }

    var found: String? { lock.withLock { problem } }
    /// How often the audio asked for most was sent.
    var mostRequests: Int { lock.withLock { requests.values.max() ?? 0 } }
    var requestCount: Int { lock.withLock { requests.values.reduce(0, +) } }
    func cancelled() { lock.withLock { isCancelled = true } }

    func transcribeDetailedWithRetry(samples: [Int16], options: APIClient.TranscriptionOptions, policy: RetryPolicy,
                                     onRetry: ((Int, APIError) -> Void)?) async throws -> APIClient.TranscriptionResult {
        let text = Speech.transcript(samples)
        return try await policy.run(onRetry: onRetry) { _ in
            let (delay, error) = self.lock.withLock { () -> (UInt64, APIError?) in
                self.requests[samples, default: 0] += 1
                // One that is cancelled is over before it begins.
                if self.isCancelled, !Task.isCancelled { self.problem = "audio is sent after the dictation was cancelled" }
                let delay = self.random.pick([0, 0, 200_000, 1_000_000, 4_000_000])
                guard self.random.chance(self.trouble) else { return (UInt64(delay), nil) }
                let errors: [APIError] = [.http(status: 500, message: ""), .http(status: 429, message: "", retryAfter: 0.002), .timeout(seconds: 1),
                                          .network("gone"), .http(status: 503, message: ""), .http(status: 401, message: "")]
                return (UInt64(delay), self.random.pick(errors))
            }
            if delay > 0 { try await Task.sleep(nanoseconds: delay) }
            if let error { throw error }
            return APIClient.TranscriptionResult(text: text, usage: nil)
        }
    }

    func isHeldBack(_ options: APIClient.TranscriptionOptions) -> Bool { lock.withLock { random.chance(5) } }
}

/// The pipeline, for an observer that is there before it.
private final class Holder: @unchecked Sendable { weak var pipeline: TranscriptionPipeline? }

private final class PipelineWorld: @unchecked Sendable {
    private var random: SeededRandom
    private let steps: Steps
    private var speech = Speech()
    private let config: Chunker.Config
    private let attempts: Int
    private let lock = NSLock()
    private var told: [String] = []
    private var changes = 0
    /// How often each chunk was said to be sent.
    private var sent: [Int: Int] = [:]

    init(random: SeededRandom, steps: Steps) {
        self.random = random
        self.steps = steps
        let maxSeconds = self.random.pick([0.8, 1.2, 1.8])
        config = Chunker.Config(minSeconds: maxSeconds / 2, maxSeconds: maxSeconds, windowSeconds: 0.1,
                                pauseCutSeconds: self.random.pick([0.5, 0.7, 5]), pauseSeconds: 0.3)
        attempts = 1 + self.random.below(4)
    }

    func run() async -> String? {
        let trouble = random.pick([0, 20, 50, 90])
        let provider = Provider(random: SeededRandom(seed: random.next()), trouble: trouble)
        let cancels = random.chance(35) ? random.below(3) : nil
        steps.note("chunks of \(config.minSeconds) to \(config.maxSeconds) s, pauses from \(config.pauseCutSeconds) s, \(attempts) attempts, \(trouble)% go wrong")
        // Cancelled by the audio's thread between two blocks, from another one, or as a chunk changes.
        let cancelAt = cancels == 0 ? random.below(60) : -1, cancelChange = cancels == 2 ? 1 + random.below(12) : -1
        var pipeline: TranscriptionPipeline!
        let hold = Holder()
        pipeline = TranscriptionPipeline(client: provider, options: APIClient.TranscriptionOptions(model: "fake"), chunkConfig: config,
                                         policy: RetryPolicy(maxAttempts: attempts, baseDelay: 0.0005),
                                         maxConcurrentRequests: 1 + random.below(3), speculate: random.chance(70),
                                         onSpeculation: { [self] in if let text = $0 { lock.withLock { told.append(text) } } },
                                         observer: { [self] index, state in
            let change = lock.withLock { () -> Int in
                if case .transcribing = state { sent[index, default: 0] += 1 }
                changes += 1
                return changes
            }
            guard change == cancelChange else { return }
            steps.note("cancelled as chunk \(index) is \(state)")
            hold.pipeline?.cancel()
            provider.cancelled()
        })
        hold.pipeline = pipeline
        let settled = Settled()
        pipeline.onSettled { settled.add($0) }
        var later: Task<Void, Never>?
        if cancels == 1 {
            let delay = UInt64(random.below(6000)) * 1000
            later = Task { [pipeline, steps] in
                try? await Task.sleep(nanoseconds: delay)
                steps.note("cancelled from another thread")
                pipeline!.cancel()
                provider.cancelled()
            }
        }
        // The recording, a block at a time.
        var blocks = 0
        func record(_ value: Int16?, _ seconds: Double) async {
            let from = speech.samples.count
            if let value { speech.add(value, seconds) } else { speech.say(seconds) }
            var rest = speech.samples[from...]
            while !rest.isEmpty {
                let block = rest.prefix(random.pick([640, 640, 3000, 40000]))
                rest = rest.dropFirst(block.count)
                if blocks == cancelAt {
                    steps.note("cancelled before block \(blocks)")
                    pipeline.cancel()
                    provider.cancelled()
                }
                pipeline.append(Array(block))
                blocks += 1
                if random.chance(5) { try? await Task.sleep(nanoseconds: 1_000_000) }
            }
        }
        for _ in 0..<(1 + random.below(5)) {
            let spoken = random.pick([0.3, 0.4, 0.7, 1.3]), pause = random.pick([0.06, 0.2, 0.35, 0.7])
            steps.note("word \(speech.words.count) for \(spoken) s, quiet for \(pause) s")
            await record(nil, spoken)
            await record(Speech.silence, pause)
            if random.chance(15) {
                let takenBack = random.chance(50)
                steps.note("the key is pressed to stop" + (takenBack ? ", a digit takes it back" : ""))
                pipeline.stopPressed()
                await record(Speech.click, 0.03)
                if takenBack { pipeline.stopTakenBack() } else { break }
            }
        }
        if random.chance(30) { pipeline.endRecording() }
        let outcome = await result(of: pipeline)
        await later?.value
        // Whatever still runs after a cancel has to have wound down.
        try? await Task.sleep(nanoseconds: 2_000_000)
        return provider.found ?? settled.found ?? speculated() ?? check(outcome, provider, isCancelled: cancels != nil, pipeline)
    }

    private enum Outcome { case text(String), failure(PipelineFailure), cancelled, other(Error) }

    private func result(of pipeline: TranscriptionPipeline) async -> Outcome {
        do { return .text(try await pipeline.finish()) }
        catch let failure as PipelineFailure { return .failure(failure) }
        catch APIError.cancelled { return .cancelled }
        catch { return .other(error) }
    }

    private func check(_ outcome: Outcome, _ provider: Provider, isCancelled: Bool, _ pipeline: TranscriptionPipeline) -> String? {
        // All its attempts, all once more in the last round, and before that all for the same audio sent ahead at a pause and
        // dropped, when the chunk is then cut in that pause.
        if provider.mostRequests > 3 * attempts { return "the same audio is sent \(provider.mostRequests) times" }
        switch outcome {
        case let .text(text):
            return lost(text).map { "\($0) in \"\(text)\", and nothing is said to have failed" }
        case let .failure(failure):
            if failure.failedChunks.isEmpty || failure.errors.count != failure.failedChunks.count { return "a failure that names no chunk" }
            // One that time could mend had its attempts, and at least one more in the last round. (What was sent ahead of time
            // isn't told of.)
            let last = pipeline.chunkTimes().keys.max()
            for (index, error) in zip(failure.failedChunks, failure.errors) where error.isRetryable && !(index == last && pipeline.tailWasSpeculative) {
                let times = lock.withLock { sent[index] ?? 0 }
                if times <= attempts { return "chunk \(index) is given up after \(times) attempts" }
            }
            let times = pipeline.chunkTimes()
            if let gone = lost(failure.partialText, except: failure.failedChunks.map { times[$0]! }) {
                return "\(gone) in \"\(failure.partialText)\", and it isn't said to have failed (chunks \(failure.failedChunks) are)"
            }
            return nil
        case .cancelled: return isCancelled ? nil : "cancelled by nobody"
        case let .other(error): return "\(error)"
        }
    }

    /// What's missing from `text`, or not in its place. Not the last 0.3 s (the key's click, a breath), nor what was said at
    /// `except`, in seconds.
    private func lost(_ text: String, except: [(start: Double, end: Double)] = []) -> String? {
        guard let parts = Speech.read(text) else { return "no transcript" }
        if zip(parts, parts.dropFirst()).contains(where: { $0.word > $1.word }) { return "the words are out of order" }
        var heard: [Int: Int] = [:]
        for part in parts { heard[part.word, default: 0] += part.count }
        let end = speech.samples.count - AudioFormat.sampleCount(forSeconds: 0.3)
        for word in speech.words {
            let count = heard[word.number] ?? 0
            if count > word.count { return "word \(word.number) is there twice" }
            let late = max(0, word.start + word.count - max(end, word.start))
            let failed = except.reduce(0) { sum, range in
                let from = Int((range.start * Double(Speech.rate)).rounded()), to = Int((range.end * Double(Speech.rate)).rounded())
                return sum + max(0, min(to, word.start + word.count) - max(from, word.start))
            }
            if count + late + failed < word.count { return "\(word.count - count) of \(word.count) samples of word \(word.number) are missing" }
        }
        return nil
    }

    /// What was told ahead of time is what had been said by then.
    private func speculated() -> String? {
        for text in lock.withLock({ told }) {
            guard let parts = Speech.read(text), let last = parts.last else { return "no transcript ahead of time: \"\(text)\"" }
            var heard: [Int: Int] = [:]
            for part in parts { heard[part.word, default: 0] += part.count }
            for word in speech.words where word.number <= last.word && heard[word.number] != word.count {
                return "ahead of time, word \(word.number) is \(heard[word.number] ?? 0) samples of \(word.count)"
            }
        }
        return nil
    }

    /// The transcript of what's settled only grows.
    private final class Settled: @unchecked Sendable {
        private let lock = NSLock()
        private var last = ""
        private var problem: String?
        var found: String? { lock.withLock { problem } }
        func add(_ text: String) {
            lock.withLock {
                if !text.hasPrefix(last) { problem = "what had settled changes: \"\(last)\", then \"\(text)\"" }
                last = text
            }
        }
    }
}
