import Foundation
import Testing
@testable import TypelessCore

/// Trimming silence and noticing pauses, checked against the cases shared with the Windows tests.
@Suite struct VoiceActivityTests {
    /// testdata/voice-activity-cases.json, shared with the Windows tests so both apps agree.
    static func cases() throws -> [String: Any] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/voice-activity-cases.json"))
        return try JSONSerialization.jsonObject(with: data) as! [String: Any]
    }

    /// The audio a shared case describes (see the file's comment).
    static func signal(_ segments: [[String: Any]]) -> [Int16] {
        var samples: [Int16] = []
        var state = 1
        for segment in segments {
            let count = AudioFormat.sampleCount(forSeconds: (segment["seconds"] as! NSNumber).doubleValue)
            let amplitude = ((segment["amplitude"] ?? segment["noise"]) as? NSNumber)?.doubleValue ?? 0
            let tones = (segment["tones"] as? [[NSNumber]] ?? []).map { ($0[0].doubleValue, $0[1].doubleValue) }
            for i in 0..<count {
                switch segment["kind"] as! String {
                case "tone":
                    samples.append(Int16(amplitude * sin(Double(i) * 0.2)))
                case "noise", "mix":
                    state = (state * 1_103_515_245 + 12345) % 2_147_483_648
                    let noise = amplitude * (2.0 * Double(state) / 2_147_483_648 - 1)
                    samples.append(Int16(tones.reduce(noise) { $0 + $1.0 * sin(Double(i) * $1.1) }))
                default:
                    samples.append(0)
                }
            }
        }
        return samples
    }

    @Test func trimmingMatchesSharedCases() throws {
        for item in try Self.cases()["trim"] as! [[String: Any]] {
            let (start, end) = VoiceActivity.speechBounds(Self.signal(item["segments"] as! [[String: Any]]))
            #expect(start == item["start"] as! Int && end == item["end"] as! Int, "\(item["name"]!): got \(start)…\(end)")
        }
    }

    @Test func steadyNoiseMatchesSharedCases() throws {
        for item in try Self.cases()["steadyNoise"] as! [[String: Any]] {
            let audio = Self.signal(item["segments"] as! [[String: Any]])
            #expect(VoiceActivity.isSteadyNoise(audio) == item["expected"] as! Bool, "\(item["name"]!)")
        }
    }

    @Test func pausesMatchSharedCases() throws {
        for item in try Self.cases()["pauses"] as! [[String: Any]] {
            let name = item["name"] as! String
            let tracker = PauseTracker()
            let audio = Self.signal(item["segments"] as! [[String: Any]])
            // Delivered in uneven blocks, as a microphone does.
            for i in stride(from: 0, to: audio.count, by: 1234) { tracker.append(Array(audio[i..<min(i + 1234, audio.count)])) }
            #expect(tracker.sampleCount == audio.count)
            let pressedAt = item["pressedAt"] as? Int
            #expect(tracker.lastSpeechEnd(pressedAt: pressedAt) == item["lastSpeechEnd"] as? Int, "\(name)")
            for check in item["speechAfter"] as! [[String: Any]] {
                let actual = tracker.speechAfter(check["sample"] as! Int, before: check["before"] as? Int, pressedAt: pressedAt)
                #expect(actual == check["expected"] as! Bool, "\(name): speech after \(check["sample"]!)")
            }
        }
    }

    @Test func chunksMatchSharedCases() throws {
        for item in try Self.cases()["chunks"] as! [[String: Any]] {
            let name = item["name"] as! String
            let audio = Self.signal(item["segments"] as! [[String: Any]])
            // Live (uneven blocks, as a microphone delivers them) and in one go (a retry of the saved recording) alike.
            for block in [1234, 640, audio.count] {
                let chunker = Chunker()
                var chunks: [AudioChunk] = []
                for i in stride(from: 0, to: audio.count, by: block) { chunks += chunker.append(Array(audio[i..<min(i + block, audio.count)])) }
                if let tail = chunker.finish() { chunks.append(tail) }
                #expect(chunks.dropFirst().map(\.startSample) == item["cuts"] as! [Int], "\(name), blocks of \(block)")
                #expect(chunks.flatMap(\.samples) == audio && chunks.map(\.index) == Array(chunks.indices), "\(name)")
            }
        }
    }

    @Test func noSoundMatchesSharedCases() throws {
        for item in try Self.cases()["noSound"] as! [[String: Any]] {
            let name = item["name"] as! String
            let audio = Self.signal(item["segments"] as! [[String: Any]])
            var watch = NoSoundWatch()
            var shownAt: Int?, clearedAt: Int?
            for i in stride(from: 0, to: audio.count, by: 640) {
                let end = min(i + 640, audio.count)
                let level = AudioLevel.rms(audio[i..<end])
                switch watch.update(level: level, at: Double(end) / Double(AudioFormat.sampleRate)) {
                case .shown?: shownAt = shownAt ?? end
                case .cleared?: clearedAt = clearedAt ?? end
                case nil: break
                }
            }
            #expect(shownAt == item["shownAt"] as? Int, "\(name): shown at \(String(describing: shownAt))")
            #expect(clearedAt == item["clearedAt"] as? Int, "\(name): cleared at \(String(describing: clearedAt))")
        }
    }

    @Test func noSoundNamesTheDeviceAsTheSharedCasesSay() throws {
        for item in try Self.cases()["displayName"] as! [[String: Any]] {
            let actual = NoSoundWatch.displayName(item["device"] as! String)
            #expect(actual == item["expected"] as! String, "\(item["name"]!): got \(actual)")
            #expect(actual.count <= 32, "\(item["name"]!)")
        }
    }

    @Test func noSoundShortensALongDeviceNameInTheMiddle() {
        #expect(NoSoundWatch.displayName("MacBook Pro Microphone", limit: 10) == "MacBo…hone")
        #expect(NoSoundWatch.displayName("Microphone (Realtek(R) Audio)", limit: 10) == "Realt…udio")
        #expect(NoSoundWatch.displayName("") == "")
    }

    @Test func noSoundShowsByTheClockWhenNothingArrives() {
        var watch = NoSoundWatch()
        #expect(watch.update(level: nil, at: 2.9) == nil)
        #expect(watch.update(level: nil, at: 3.0) == .shown)
        #expect(watch.update(level: nil, at: 3.5) == nil)
        #expect(watch.isShowing)
        #expect(watch.update(level: 0.05, at: 3.6) == .cleared)
        #expect(!watch.isShowing)
        #expect(watch.update(level: 0, at: 9) == nil)
    }

    @Test func forgettingCutAudioIgnoresItsSpeech() {
        let tracker = PauseTracker()
        tracker.append(LatencyAudio.tone(1))
        tracker.append(LatencyAudio.silence(1))
        tracker.forget(before: AudioFormat.sampleCount(forSeconds: 1.2))
        #expect(tracker.lastSpeechEnd() == nil)
        #expect(tracker.sampleCount == AudioFormat.sampleCount(forSeconds: 2))
    }

    @Test func backupCleanUpStartsInTheSlowTail() {
        // gemini-3.1-flash-lite's first token: 0.41 s at the median, 0.49 s at p90 (eval/README.md).
        #expect((0.5...0.6).contains(HedgedPolish.defaultHedgeDelay))
    }
}

enum LatencyAudio {
    static func tone(_ seconds: Double) -> [Int16] {
        (0..<AudioFormat.sampleCount(forSeconds: seconds)).map { Int16(6000 * sin(Double($0) * 0.2)) }
    }

    static func silence(_ seconds: Double) -> [Int16] {
        [Int16](repeating: 0, count: AudioFormat.sampleCount(forSeconds: seconds))
    }

    /// Feeds audio in 0.1 s blocks, like the microphone.
    static func feed(_ pipeline: TranscriptionPipeline, _ audio: [Int16]) {
        let block = AudioFormat.sampleCount(forSeconds: 0.1)
        for i in stride(from: 0, to: audio.count, by: block) { pipeline.append(Array(audio[i..<min(i + block, audio.count)])) }
    }
}

/// Thread-safe list for what a callback or the mock server saw.
final class Recorded<T>: @unchecked Sendable {
    private let lock = NSLock()
    private var items: [T] = []
    func add(_ item: T) { lock.withLock { items.append(item) } }
    var all: [T] { lock.withLock { items } }
}

/// Resumes a waiting test once, from any thread.
final class Signal<T: Sendable>: @unchecked Sendable {
    private let lock = NSLock()
    private var value: T?
    private var waiter: CheckedContinuation<T, Never>?

    func send(_ newValue: T) {
        let waiting = lock.withLock { () -> CheckedContinuation<T, Never>? in
            guard value == nil else { return nil }
            value = newValue
            defer { waiter = nil }
            return waiter
        }
        waiting?.resume(returning: newValue)
    }

    func wait() async -> T {
        await withCheckedContinuation { continuation in
            let ready = lock.withLock { () -> T? in
                if value == nil { waiter = continuation }
                return value
            }
            if let ready { continuation.resume(returning: ready) }
        }
    }
}

// What shortens the wait after the key is released. Shares MockOpenRouter.handler with the pipeline tests, so it runs
// in the same serialized suite.
extension PipelineTests {
    /// Answers each transcription with the number of samples it was sent, and records those numbers.
    private func answerWithSampleCounts(delay: TimeInterval = 0) -> Recorded<Int> {
        let sent = Recorded<Int>()
        MockOpenRouter.handler = { _, body in
            let json = try! JSONSerialization.jsonObject(with: body) as! [String: Any]
            let data = (json["input_audio"] as! [String: String])["data"]!
            let samples = WAV.decodeSamples(Data(base64Encoded: data)!)!
            sent.add(samples.count)
            return (200, try! JSONSerialization.data(withJSONObject: ["text": "[\(samples.count)]"]))
        }
        MockOpenRouter.delay = { _ in delay }
        return sent
    }

    private func client() -> APIClient {
        APIClient(endpoint: .openRouter(apiKey: "k"), session: MockOpenRouter.session())
    }

    @Test func silenceIsTrimmedBeforeSending() async throws {
        let sent = answerWithSampleCounts()
        defer { MockOpenRouter.delay = nil }
        let audio = LatencyAudio.silence(1) + LatencyAudio.tone(2) + LatencyAudio.silence(1)
        let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"), speculate: false)
        pipeline.append(audio)
        _ = try await pipeline.finish()
        let (start, end) = VoiceActivity.speechBounds(audio)
        #expect(sent.all == [end - start])
        #expect(end - start < audio.count - AudioFormat.sampleCount(forSeconds: 1))
    }

    @Test func speculativeTailAnswersWhenTheSpeakerPausedBeforeRelease() async throws {
        // Every request takes 0.6 s; the speaker stops talking, waits, then lets go of the key.
        let sent = answerWithSampleCounts(delay: 0.6)
        defer { MockOpenRouter.delay = nil }
        let announced = Signal<String>()
        let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"),
                                             onSpeculation: { text in if let text { announced.send(text) } })
        LatencyAudio.feed(pipeline, LatencyAudio.tone(3) + LatencyAudio.silence(0.6))
        let speculative = await announced.wait()

        let start = Date()
        let text = try await pipeline.finish()
        // Nothing was left to send: the text was there at once, not a request (0.6 s) later.
        #expect(Date().timeIntervalSince(start) < 0.4)
        #expect(pipeline.tailWasSpeculative)
        #expect(text == speculative)
        #expect(sent.all.count == 1)
    }

    /// WO-208: the app ends the recording before anything that takes a moment, so the last chunk is on its way by the time
    /// it closes the file and draws; waiting for the text then neither sends nor cuts anything twice.
    @Test func endingTheRecordingSendsTheTailBeforeAnyoneWaitsForTheText() async throws {
        let sent = answerWithSampleCounts()
        defer { MockOpenRouter.delay = nil }
        let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"), speculate: false)
        LatencyAudio.feed(pipeline, LatencyAudio.tone(2))
        #expect(sent.all.isEmpty)
        pipeline.endRecording()
        for _ in 0..<1000 where sent.all.isEmpty { try await Task.sleep(nanoseconds: 10_000_000) }
        #expect(sent.all.count == 1)
        // What still comes in is dropped, as after `finish`, and a second end does nothing.
        pipeline.append(LatencyAudio.tone(1))
        pipeline.endRecording()
        let text = try await pipeline.finish()
        #expect(text == "[\(sent.all.first ?? -1)]")
        #expect(sent.all.count == 1)
    }

    @Test func endingTheRecordingTakesTheSpeculativeTail() async throws {
        let sent = answerWithSampleCounts(delay: 0.5)
        defer { MockOpenRouter.delay = nil }
        let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"))
        LatencyAudio.feed(pipeline, LatencyAudio.tone(3) + LatencyAudio.silence(0.4))
        pipeline.endRecording()
        #expect(pipeline.tailWasSpeculative)
        let text = try await pipeline.finish()
        #expect(sent.all.count == 1)
        #expect(text == "[\(sent.all.first ?? -1)]")
    }

    /// WO-208: what the budgets are measured with dictates as the app does, once to warm up and then once per line, the
    /// release stamped before the last of the audio is sent and the text after the last of the clean-up.
    @Test func theBenchPrintsALineForEachDictationAfterTheFirst() async throws {
        let transcriptions = Recorded<Double>()
        MockOpenRouter.delay = nil
        MockOpenRouter.handler = { request, _ in
            if request.url?.path.hasSuffix("/chat/completions") == true {
                return (200, Data("data: {\"choices\":[{\"delta\":{\"content\":\"Hello, Jon.\"}}]}\n\ndata: [DONE]\n\n".utf8))
            }
            transcriptions.add(DictationBench.now)
            return (200, Data(#"{"text":"hello jon"}"#.utf8))
        }
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent("opentypeless-bench-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: folder) }
        let setup = DictationBench.Setup(client: client(), options: .init(model: "m"),
                                         primary: PolishRoute(client: client(), options: PolishOptions(model: "p")), backup: nil,
                                         spokenLayout: true, replacements: [Correction(heard: "Jon", corrected: "John")],
                                         snippets: [], language: "en")
        var lines: [String] = []
        try await DictationBench.measure(LatencyAudio.tone(1), runs: 2, folder: folder, setup: setup, realtime: false) { lines.append($0) }

        #expect(lines.count == 2)
        #expect(transcriptions.all.count == 3)
        for (line, sent) in zip(lines, transcriptions.all.dropFirst()) {
            let run = try JSONDecoder().decode(DictationBench.Run.self, from: Data(line.utf8))
            #expect(run.raw == "hello jon")
            #expect(run.text == "Hello, John.")
            #expect(run.pressed <= run.released)
            #expect(run.released <= sent && sent <= run.ready)
        }
        #expect(try FileManager.default.contentsOfDirectory(atPath: folder.path).isEmpty)
    }

    @Test func releaseWhileTheSpeculationIsOutWaitsForIt() async throws {
        let sent = answerWithSampleCounts(delay: 0.5)
        defer { MockOpenRouter.delay = nil }
        let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"))
        LatencyAudio.feed(pipeline, LatencyAudio.tone(3) + LatencyAudio.silence(0.4))
        let text = try await pipeline.finish()
        #expect(pipeline.tailWasSpeculative)
        #expect(sent.all.count == 1)
        #expect(text == "[\(sent.all.first ?? -1)]")
    }

    /// A retry feeds its whole recording in large blocks, one after the other, and its pipeline doesn't speculate: a block
    /// that happens to end in a pause sends nothing ahead of time (with speculation on, the same audio sends a tail that
    /// the next block makes useless, see `speakingAgainDropsTheSpeculation`).
    @Test func withoutSpeculationABlockEndingInAPauseSendsNothingAhead() async throws {
        let sent = answerWithSampleCounts(delay: 0.2)
        defer { MockOpenRouter.delay = nil }
        let announcements = Recorded<String?>()
        let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"), speculate: false,
                                             onSpeculation: { announcements.add($0) })
        pipeline.append(LatencyAudio.tone(2) + LatencyAudio.silence(0.5))
        // Long enough for a speculation (answered in 0.2 s) to have come back, had one been sent.
        try await Task.sleep(nanoseconds: 1_500_000_000)
        #expect(sent.all.isEmpty)
        pipeline.append(LatencyAudio.tone(1))
        let text = try await pipeline.finish()

        let counts = sent.all
        #expect(!pipeline.tailWasSpeculative)
        #expect(counts.count == 1)
        #expect((counts.first ?? 0) > AudioFormat.sampleCount(forSeconds: 2.9))
        #expect(text == "[\(counts.first ?? -1)]")
        #expect(announcements.all.isEmpty)
    }

    @Test func speakingAgainDropsTheSpeculation() async throws {
        let sent = answerWithSampleCounts(delay: 0.2)
        defer { MockOpenRouter.delay = nil }
        let announcements = Recorded<String?>()
        let announced = Signal<String>()
        let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"),
                                             onSpeculation: { text in
                                                 announcements.add(text)
                                                 if let text { announced.send(text) }
                                             })
        LatencyAudio.feed(pipeline, LatencyAudio.tone(2) + LatencyAudio.silence(0.5))
        // Waits for the speculation (answered in 0.2 s) to come back and be announced, however busy the runner: a fixed
        // 1.5 s sleep wasn't always enough on CI's Intel machines (3.17.0's first run).
        _ = await announced.wait()
        LatencyAudio.feed(pipeline, LatencyAudio.tone(1))
        let text = try await pipeline.finish()

        // The tail was sent again, with the words after the pause.
        let counts = sent.all
        #expect(!pipeline.tailWasSpeculative)
        #expect(counts.count == 2)
        #expect(counts.count == 2 && counts[1] > counts[0] + AudioFormat.sampleCount(forSeconds: 0.9))
        #expect(text == "[\(counts.last ?? -1)]")
        #expect(announcements.all == ["[\(counts.first ?? -1)]", nil])
    }

    @Test func speculationCoversEarlierChunks() async throws {
        _ = answerWithSampleCounts()
        defer { MockOpenRouter.delay = nil }
        let announced = Signal<String>()
        let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"),
                                             onSpeculation: { text in if let text, text.contains("] [") { announced.send(text) } })
        // Cut once, at the pause 10 s in (8 s were pending); the 3 s after it are the tail, transcribed ahead of time at
        // the next pause.
        LatencyAudio.feed(pipeline, LatencyAudio.tone(10) + LatencyAudio.silence(0.5) + LatencyAudio.tone(3) + LatencyAudio.silence(0.5))
        let speculative = await announced.wait()
        #expect(try await pipeline.finish() == speculative)
        #expect(pipeline.tailWasSpeculative)
    }

    @Test func knowsWhenTheAudioEndsInACoveredPause() async throws {
        _ = answerWithSampleCounts()
        defer { MockOpenRouter.delay = nil }
        let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"))
        LatencyAudio.feed(pipeline, LatencyAudio.tone(2))
        // Still talking: whatever the microphone has yet to hand over matters.
        #expect(!pipeline.endsInCoveredPause)
        LatencyAudio.feed(pipeline, LatencyAudio.silence(0.5))
        #expect(pipeline.endsInCoveredPause)
        LatencyAudio.feed(pipeline, LatencyAudio.tone(0.5))
        #expect(!pipeline.endsInCoveredPause)
        // Waits for every request, so none reaches the next test's mock.
        _ = try await pipeline.finish()
    }

    @Test func theKeysClickDoesNotVoidTheSpeculation() async throws {
        let sent = answerWithSampleCounts(delay: 0.3)
        defer { MockOpenRouter.delay = nil }
        let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"))
        // The key clicks as it's let go, 60 ms before the recording stops.
        LatencyAudio.feed(pipeline, LatencyAudio.tone(3) + LatencyAudio.silence(0.6))
        pipeline.append(LatencyAudio.tone(0.03) + LatencyAudio.silence(0.06))
        let text = try await pipeline.finish()
        #expect(pipeline.tailWasSpeculative)
        #expect(sent.all.count == 1)
        #expect(text == "[\(sent.all.first ?? -1)]")
    }

    @Test func aWordSaidBeforeTheReleaseStillVoidsTheSpeculation() async throws {
        let sent = answerWithSampleCounts(delay: 0.3)
        defer { MockOpenRouter.delay = nil }
        let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"))
        LatencyAudio.feed(pipeline, LatencyAudio.tone(3) + LatencyAudio.silence(0.6))
        pipeline.append(LatencyAudio.tone(0.3))
        _ = try await pipeline.finish()
        #expect(!pipeline.tailWasSpeculative)
        // The whole tail went out after all (the speculative request may reach the server after it, so not "last").
        #expect(sent.all.contains(AudioFormat.sampleCount(forSeconds: 3.9)))
    }

    /// WO-221: hands-free, the recording ends as the key comes up. What was sent ahead in the pause before the press stands,
    /// however long the key is held and however it clicks: the press costs nothing.
    @Test func thePressThatStopsKeepsWhatWasSentAhead() async throws {
        defer { MockOpenRouter.delay = nil }
        for held in [0.1, 0.3, 0.9] {
            let sent = answerWithSampleCounts()
            let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"))
            LatencyAudio.feed(pipeline, LatencyAudio.tone(3) + LatencyAudio.silence(0.6))
            pipeline.stopPressed()
            LatencyAudio.feed(pipeline, LatencyAudio.silence(0.03) + LatencyAudio.tone(0.06) + LatencyAudio.silence(held - 0.09))
            #expect(pipeline.endsInCoveredPause, "\(held) s")
            pipeline.append(LatencyAudio.tone(0.03) + LatencyAudio.silence(0.06))
            let text = try await pipeline.finish()
            #expect(pipeline.tailWasSpeculative, "\(held) s")
            #expect(sent.all.count == 1)
            #expect(text == "[\(sent.all.first ?? -1)]")
        }
    }

    /// A pause that began just before the press is sent ahead while the key is still held.
    @Test func aPauseGoesOnThroughThePress() async throws {
        let sent = answerWithSampleCounts()
        defer { MockOpenRouter.delay = nil }
        let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"))
        LatencyAudio.feed(pipeline, LatencyAudio.tone(3) + LatencyAudio.silence(0.1))
        pipeline.stopPressed()
        #expect(!pipeline.endsQuietAfterStopPress)
        LatencyAudio.feed(pipeline, LatencyAudio.tone(0.05))
        #expect(!pipeline.endsQuietAfterStopPress)
        // The quiet inside a word isn't its end.
        LatencyAudio.feed(pipeline, LatencyAudio.silence(0.06))
        #expect(!pipeline.endsQuietAfterStopPress)
        LatencyAudio.feed(pipeline, LatencyAudio.silence(0.05))
        #expect(pipeline.endsQuietAfterStopPress)
        #expect(!pipeline.endsInCoveredPause)
        LatencyAudio.feed(pipeline, LatencyAudio.silence(0.05))
        #expect(pipeline.endsInCoveredPause)
        _ = try await pipeline.finish()
        #expect(pipeline.tailWasSpeculative)
        #expect(sent.all.count == 1)
    }

    /// What's said with the key held is part of the dictation: all of it is sent, whatever went ahead.
    @Test func aWordSaidWhileTheKeyIsHeldIsSent() async throws {
        defer { MockOpenRouter.delay = nil }
        for word in [0.08, 0.09, 0.15, 0.2, 0.5] {
            _ = answerWithSampleCounts()
            let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"))
            LatencyAudio.feed(pipeline, LatencyAudio.tone(3) + LatencyAudio.silence(0.6))
            pipeline.stopPressed()
            let held = LatencyAudio.silence(0.05) + LatencyAudio.tone(word) + LatencyAudio.silence(0.2)
            LatencyAudio.feed(pipeline, held)
            #expect(!pipeline.endsInCoveredPause)
            let text = try await pipeline.finish()
            #expect(!pipeline.tailWasSpeculative)
            #expect(text == "[\(AudioFormat.sampleCount(forSeconds: 3.6) + held.count)]")
        }
    }

    /// After a chunk cut at a pause, the rest of it and the clicks of a long press are nothing to transcribe.
    @Test func thePressAfterAPauseThatWasCutAtSendsNothing() async throws {
        let sent = answerWithSampleCounts()
        defer { MockOpenRouter.delay = nil }
        let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"))
        LatencyAudio.feed(pipeline, LatencyAudio.tone(9) + LatencyAudio.silence(0.8))
        pipeline.stopPressed()
        LatencyAudio.feed(pipeline, LatencyAudio.silence(0.04) + LatencyAudio.tone(0.03) + LatencyAudio.silence(0.4))
        LatencyAudio.feed(pipeline, LatencyAudio.tone(0.03) + LatencyAudio.silence(0.05))
        let text = try await pipeline.finish()
        #expect(text == "[\(AudioFormat.sampleCount(forSeconds: 9.15))]")
        #expect(sent.all.count == 1)
    }

    /// WO-221: a digit with the key takes the stop back, and the recording goes on without a gap and without a sample twice:
    /// the audio the text was made of is the recording, sample by sample, wherever the presses fell, and cut where it's cut
    /// without them.
    @Test func aDigitTakesTheStopBackWithoutLosingOrDoublingASample() async throws {
        defer { MockOpenRouter.delay = nil }
        MockOpenRouter.delay = nil
        let expected = try await cuts(presses: false)
        let withPresses = try await cuts(presses: true)
        #expect(withPresses == expected)
    }

    /// How long each part is that the text of one recording was made of, with a press, its click and its digit after every
    /// stretch of it, or without: in the middle of a word, right after one, in a short pause, in one long enough to have been
    /// sent ahead, and in one that is cut at.
    private func cuts(presses: Bool) async throws -> [Int] {
        let stretches: [(quiet: Double, tone: Double, pause: Double)] = [
            (0, 1.23, 0), (0.3, 2, 0), (0, 1.5, 0.12), (0, 2, 0.5), (0, 3, 0.7), (0, 9, 0.35), (0, 0.4, 1.1),
        ]
        let sent = Recorded<[Int16]>()
        let numbers = NSLock()
        MockOpenRouter.handler = { _, body in
            let json = try! JSONSerialization.jsonObject(with: body) as! [String: Any]
            let data = (json["input_audio"] as! [String: String])["data"]!
            let samples = WAV.decodeSamples(Data(base64Encoded: data)!)!
            let number = numbers.withLock { () -> Int in
                sent.add(samples)
                return sent.all.count - 1
            }
            return (200, try! JSONSerialization.data(withJSONObject: ["text": "part\(number)"]))
        }
        let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"), trimSilence: false)
        let press = LatencyAudio.silence(0.02) + LatencyAudio.tone(0.04) + LatencyAudio.silence(0.25)
        var recording: [Int16] = []
        for stretch in stretches {
            let said = LatencyAudio.silence(stretch.quiet) + LatencyAudio.tone(stretch.tone) + LatencyAudio.silence(stretch.pause)
            recording += said
            LatencyAudio.feed(pipeline, said)
            if presses { pipeline.stopPressed() }
            recording += press
            LatencyAudio.feed(pipeline, press)
            if presses { pipeline.stopTakenBack() }
        }
        let end = LatencyAudio.tone(0.5)
        recording += end
        LatencyAudio.feed(pipeline, end)
        let text = try await pipeline.finish()
        let all = sent.all
        let parts = text.split(separator: " ").compactMap { Int($0.dropFirst("part".count)) }.map { all[$0] }
        let heard = parts.flatMap { $0 }
        #expect(heard.count == recording.count)
        #expect(heard == recording)
        return parts.map(\.count)
    }

    /// The shortest word, said right as the key goes down, looks like its click. Once a digit has taken the stop back it's
    /// speech like any other, also when nothing more is said.
    @Test func afterADigitWhatSoundedLikeTheClickIsSent() async throws {
        defer { MockOpenRouter.delay = nil }
        for quiet in [0, 0.1, 1.0] {
            _ = answerWithSampleCounts()
            let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"), trimSilence: false)
            LatencyAudio.feed(pipeline, LatencyAudio.tone(3) + LatencyAudio.silence(0.6))
            pipeline.stopPressed()
            LatencyAudio.feed(pipeline, LatencyAudio.silence(0.03) + LatencyAudio.tone(0.06) + LatencyAudio.silence(0.3))
            #expect(pipeline.endsInCoveredPause)
            pipeline.stopTakenBack()
            #expect(!pipeline.endsInCoveredPause)
            LatencyAudio.feed(pipeline, LatencyAudio.silence(quiet))
            let text = try await pipeline.finish()
            // What was sent ahead before the word isn't the answer: at least everything up to 0.3 s after it is.
            let heard = Int(text.trimmingCharacters(in: CharacterSet(charactersIn: "[]"))) ?? 0
            #expect(heard >= AudioFormat.sampleCount(forSeconds: 3.99), "\(quiet) s: \(heard)")
        }
    }

    @Test func nothingIsLeftToSendAfterAPauseThatWasCutAt() async throws {
        let sent = answerWithSampleCounts()
        defer { MockOpenRouter.delay = nil }
        let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"))
        // 9 s of speech, a pause (cut at, and sent, as it began), then the key's click: the tail is the rest of the
        // pause and the click, nothing to transcribe.
        LatencyAudio.feed(pipeline, LatencyAudio.tone(9) + LatencyAudio.silence(0.8))
        pipeline.append(LatencyAudio.tone(0.03) + LatencyAudio.silence(0.05))
        let text = try await pipeline.finish()
        #expect(sent.all == [AudioFormat.sampleCount(forSeconds: 9.15)])
        #expect(text == "[\(AudioFormat.sampleCount(forSeconds: 9.15))]")
        #expect(pipeline.transcriptionProgress()?.total == 2)
    }

    @Test func aPauseBegunBeforeThePauseCutIsNotSentTwice() async throws {
        let sent = answerWithSampleCounts()
        defer { MockOpenRouter.delay = nil }
        let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"))
        // Transcribed ahead of time 7.3 s in; the pause goes on past 8 s, which isn't cut at.
        LatencyAudio.feed(pipeline, LatencyAudio.tone(7) + LatencyAudio.silence(2))
        _ = try await pipeline.finish()
        #expect(pipeline.tailWasSpeculative)
        #expect(sent.all.count == 1)
    }

    @Test func latchWakesWaitersAndCancelledTasks() async throws {
        let latch = AsyncLatch()
        defer { latch.open() } // release tasks even if registration fails an assertion
        // Inspect under the latch's own lock: a "started" signal before wait() or a sleep doesn't prove a waiter
        // was registered. Reflection stays in the test so no production-only testing API is needed.
        let lock = try #require(Mirror(reflecting: latch).children.first { $0.label == "lock" }?.value as? NSLock)
        func pending() throws -> Int {
            try lock.withLock {
                let waiters = try #require(Mirror(reflecting: latch).children.first { $0.label == "waiters" }?.value
                    as? [Int: CheckedContinuation<Void, Never>])
                return waiters.count
            }
        }
        func registered(_ count: Int) async throws {
            let deadline = ContinuousClock.now.advanced(by: .seconds(5))
            while try pending() != count, ContinuousClock.now < deadline { await Task.yield() }
            try #require(pending() == count, "waiters must be registered before cancelling or opening")
        }
        let cancelled = Task { await latch.wait() }
        let waiting = Task { await latch.wait(); return true }
        let alsoWaiting = Task { await latch.wait(); return true }
        try await registered(3)
        cancelled.cancel()
        await cancelled.value // returns while the latch stays closed and the other two remain pending
        #expect(try pending() == 2)
        latch.open()
        #expect(await waiting.value)
        #expect(await alsoWaiting.value)
        #expect(try pending() == 0)
        latch.open() // idempotent; must not resume any continuation twice
        await latch.wait() // already open
    }

    @Test func noSpeculationWithoutSpeech() async throws {
        let sent = answerWithSampleCounts()
        defer { MockOpenRouter.delay = nil }
        let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"))
        LatencyAudio.feed(pipeline, LatencyAudio.silence(2))
        #expect(try await pipeline.finish() == "")
        #expect(sent.all.isEmpty)
        #expect(!pipeline.tailWasSpeculative)
    }

    @Test func cancelStopsTheSpeculation() async throws {
        _ = answerWithSampleCounts(delay: 5)
        defer { MockOpenRouter.delay = nil }
        let pipeline = TranscriptionPipeline(client: client(), options: .init(model: "m"))
        LatencyAudio.feed(pipeline, LatencyAudio.tone(2) + LatencyAudio.silence(0.5))
        pipeline.cancel()
        let start = Date()
        await #expect(throws: (any Error).self) { try await pipeline.finish() }
        #expect(Date().timeIntervalSince(start) < 2)
    }

    @Test func preconnectWarmsEachHostOnceWithoutTheKey() async throws {
        let requests = Recorded<URLRequest>()
        MockOpenRouter.handler = { request, _ in
            // A transcription or clean-up still on its way from an earlier test (one cancelled late) isn't this one's.
            let path = request.url?.path ?? ""
            if !path.hasSuffix("/transcriptions"), !path.hasSuffix("/chat/completions") { requests.add(request) }
            return (404, Data())
        }
        let now = Recorded<Double>()
        now.add(100)
        let preconnector = Preconnector(minimumInterval: 20, clock: { now.all.reduce(0, +) })
        let session = MockOpenRouter.session()
        let openRouter = APIClient(endpoint: .openRouter(apiKey: "k"), session: session)
        let groq = APIClient(endpoint: ProviderEndpoint(id: .groq, baseURL: URL(string: ProviderID.groq.defaultBaseURL)!, apiKey: "g"),
                             session: session)

        // Speech-to-text and clean-up on the same host share one connection; a missing route is skipped.
        for task in preconnector.warm([openRouter, groq, openRouter, nil]) { await task.value }
        #expect(requests.all.count == 2)
        #expect(requests.all.allSatisfy { $0.httpMethod == "HEAD" && $0.value(forHTTPHeaderField: "Authorization") == nil })
        #expect(requests.all.contains { $0.url?.absoluteString == "https://openrouter.ai/api/v1" })

        now.add(5) // warmed moments ago
        #expect(preconnector.warm([openRouter, groq]).isEmpty)
        now.add(20)
        for task in preconnector.warm([openRouter]) { await task.value }
        #expect(requests.all.count == 3)
    }
}
