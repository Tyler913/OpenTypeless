import Foundation
import TypelessCore

/// `OpenTypeless --measure-soak <file.json> [--soak-runs 100] [--recording-audio <long.wav>]`: many dictations in a row
/// through what the app itself keeps between them (its `SessionController`, the recorder, History, the capsule, the
/// paste), as a press and a release of the dictation key would start and end them. The microphone is
/// OPENTYPELESS_TEST_AUDIO (`TestAudioPlayer`); the providers are scripts/ci/fake_provider.py, which drops a few of the
/// requests on purpose. Told, in the JSON that scripts/ci/run_measurements.py reads: the footprint after every tenth
/// dictation and once malloc has given back what it can at the end; how each dictation ended (the record it left, and
/// whether the app went back to idle); one long recording's CPU (the process, the main thread, which draws the capsule,
/// and the thread that delivers the audio) and the footprint's peak; a dictation whose microphone goes away a second in.
/// As Windows' SoakMeasure.
enum SoakMeasure {
    /// The report's path, when the app was launched to soak.
    static let file: String? = argument("--measure-soak")
    /// Launched as usual to be measured on CI's runner (this or `IdleMeasure`): no login item, no update check there.
    static var measuresLaunch: Bool { IdleMeasure.file != nil || file != nil }

    private static var runs: Int {
        guard let value = argument("--soak-runs").flatMap(Int.init), value > 0 else { return 100 }
        return value
    }

    /// The memory is taken after every this many dictations.
    private static let every = 10
    /// The longest a dictation may take to be over once its key is let go; past it, it counts as stuck.
    private static let endLimit: TimeInterval = 60
    /// At most this much of the long recording is recorded.
    private static let maxRecording: TimeInterval = 60

    private struct Failure: LocalizedError {
        let errorDescription: String?
    }

    private static func argument(_ flag: String) -> String? {
        let arguments = CommandLine.arguments
        guard let index = arguments.firstIndex(of: flag), arguments.count > index + 1 else { return nil }
        return arguments[index + 1]
    }

    /// Soaks, and ends the app.
    @MainActor static func run(to file: String, controller: SessionController) {
        Task { @MainActor in
            do {
                while !HistoryStore.shared.isLoaded { await pause(0.1) }
                await pause(3)
                guard let audio = TestAudioPlayer.path else {
                    throw Failure(errorDescription: "OPENTYPELESS_TEST_AUDIO isn't set: there is no microphone to dictate into")
                }
                let seconds = try length(audio)
                // The microphone is that recording: no privacy setting of the runner's stands in its way.
                Permissions.assumeGranted = true

                // One to warm up (the connections, the capsule's window, the paste), not counted in the memory's line.
                var outcomes = [await dictate(controller, seconds: seconds, number: 0)]
                var memory = [point(0)]
                let begun = ProcessInfo.processInfo.systemUptime
                for number in 1...runs {
                    outcomes.append(await dictate(controller, seconds: seconds, number: number))
                    if number % every == 0 { memory.append(point(number)) }
                }
                var report: [String: Any] = [
                    "runs": runs, "audio_seconds": seconds, "memory": memory, "outcomes": outcomes,
                    "seconds": ((ProcessInfo.processInfo.systemUptime - begun) * 10).rounded() / 10,
                ]
                MemoryUse.giveBack()
                report["collected"] = MemoryUse.snapshot
                if let recording = argument("--recording-audio") {
                    report["recording"] = try await self.recording(controller, audio: recording)
                }
                report["microphone_lost"] = await microphoneLost(controller, seconds: seconds)
                report["history"] = HistoryStore.shared.records.count
                try JSONSerialization.data(withJSONObject: report, options: [.sortedKeys]).write(to: URL(fileURLWithPath: file))
                exit(0)
            } catch {
                try? error.localizedDescription.write(toFile: file + ".error.txt", atomically: true, encoding: .utf8)
                fputs("soaking failed: \(error.localizedDescription)\n", stderr)
                exit(1)
            }
        }
    }

    /// One dictation: the key held for `hold` (the recording's length and a moment), then let go of; how it ended once
    /// the app is idle again, or that it wasn't within `endLimit`.
    @MainActor private static func dictate(_ controller: SessionController, seconds: TimeInterval, number: Int,
                                           hold: TimeInterval? = nil) async -> [String: Any] {
        let before = Set(HistoryStore.shared.records.map(\.id))
        let started = ProcessInfo.processInfo.systemUptime
        controller.hotkeyPressed()
        await pause(hold ?? seconds + 0.3)
        controller.hotkeyReleased()
        let ended = await idle(controller)
        let made = HistoryStore.shared.records.first { !before.contains($0.id) }
        let outcome: [String: Any] = [
            "number": number,
            "ms": ((ProcessInfo.processInfo.systemUptime - started) * 1000).rounded(),
            "ended": ended,
            "state": controller.state.rawValue,
            "status": json(made?.status.rawValue),
            "error": json(made?.error),
            "text": json(made.map { $0.polishedText ?? $0.rawText }),
        ]
        if !ended {
            // Stuck: Esc, so that the next one gets a chance, and the count says what happened.
            controller.escapePressed()
            _ = await idle(controller)
        }
        // As a person would: not the instant the last one is pasted.
        await pause(0.3)
        return outcome
    }

    /// Whether the app is idle again within `endLimit`.
    @MainActor private static func idle(_ controller: SessionController) async -> Bool {
        let limit = ProcessInfo.processInfo.systemUptime + endLimit
        while controller.state != .idle {
            if ProcessInfo.processInfo.systemUptime > limit { return false }
            await pause(0.05)
        }
        return true
    }

    /// One long recording: CPU in percent of one core while it records (the process, the main thread, which draws the
    /// capsule, and the thread that delivers the audio), and the footprint's peak, taken every 250 ms.
    @MainActor private static func recording(_ controller: SessionController, audio: String) async throws -> [String: Any] {
        let usual = TestAudioPlayer.path
        // Read as each recording starts, so this one plays the long file.
        setenv("OPENTYPELESS_TEST_AUDIO", audio, 1)
        defer {
            if let usual { setenv("OPENTYPELESS_TEST_AUDIO", usual, 1) } else { unsetenv("OPENTYPELESS_TEST_AUDIO") }
        }
        let seconds = try min(length(audio), maxRecording)
        let before = Set(HistoryStore.shared.records.map(\.id))
        let processBefore = IdleMeasure.Usage.now.cpu
        let mainBefore = ThreadCPU.current
        let started = ProcessInfo.processInfo.systemUptime
        controller.hotkeyPressed()
        var peak = MemoryUse.megabytes ?? 0
        while ProcessInfo.processInfo.systemUptime - started < seconds {
            await pause(0.25)
            peak = max(peak, MemoryUse.megabytes ?? 0)
        }
        let recorded = ProcessInfo.processInfo.systemUptime - started
        let processCPU = IdleMeasure.Usage.now.cpu - processBefore
        let mainCPU = ThreadCPU.current - mainBefore
        controller.hotkeyReleased()
        let ended = await idle(controller)
        // The audio's thread has ended as the recording stopped; what it used is kept as it ends.
        await pause(0.5)
        let made = HistoryStore.shared.records.first { !before.contains($0.id) }
        return [
            "seconds": (recorded * 10).rounded() / 10,
            "process_cpu_percent": percent(processCPU, recorded),
            "ui_thread_cpu_percent": percent(mainCPU, recorded),
            "capture_thread_cpu_percent": percent(TestAudioPlayer.lastThreadCPU, recorded),
            "cores": ProcessInfo.processInfo.activeProcessorCount,
            "peak_memory": peak,
            "ended": ended,
            "status": json(made?.status.rawValue),
            "error": json(made?.error),
        ]
    }

    /// A dictation whose microphone goes away a second in, with the key still held for three.
    @MainActor private static func microphoneLost(_ controller: SessionController, seconds: TimeInterval) async -> [String: Any] {
        setenv("OPENTYPELESS_TEST_AUDIO_LOST_AFTER", "1", 1)
        defer { unsetenv("OPENTYPELESS_TEST_AUDIO_LOST_AFTER") }
        return await dictate(controller, seconds: seconds, number: -1, hold: max(3, seconds + 0.3))
    }

    private static func point(_ dictations: Int) -> [String: Double] {
        var point = MemoryUse.snapshot
        point["dictations"] = Double(dictations)
        return point
    }

    private static func length(_ audio: String) throws -> TimeInterval {
        guard let data = FileManager.default.contents(atPath: audio), let samples = WAV.decodeSamples(data) else {
            throw Failure(errorDescription: "\(audio) is not a WAV file")
        }
        return AudioFormat.seconds(forSampleCount: samples.count)
    }

    private static func percent(_ cpu: TimeInterval, _ seconds: TimeInterval) -> Double {
        (100 * cpu / max(seconds, 0.001) * 100).rounded() / 100
    }

    private static func json(_ value: String?) -> Any { value ?? NSNull() }

    private static func pause(_ seconds: TimeInterval) async {
        try? await Task.sleep(nanoseconds: UInt64(seconds * 1_000_000_000))
    }
}
