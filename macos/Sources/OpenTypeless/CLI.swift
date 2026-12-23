import Foundation
import TypelessCore

enum CLI {
    static func transcribe(path: String, polish: Bool, realtime: Bool) async -> Int32 {
        let settings = AppSettings.shared
        let url = URL(fileURLWithPath: path)
        let samples: [Int16]
        do {
            // The app's own reader: the audio track of audio and video files alike.
            samples = try await AudioFileDecoder.load(url)
        } catch {
            log("❌ Can't read audio: \(error.localizedDescription)")
            return 1
        }
        let duration = AudioFormat.seconds(forSampleCount: samples.count)
        if CommandLine.arguments.contains("--chunks-only") {
            printChunks(samples)
            return 0
        }
        let onDevice = settings.speechEngine == .onDevice || CommandLine.arguments.contains("--on-device")
        let language = settings.sttLanguage.isEmpty ? nil : settings.sttLanguage
        let client: any SpeechToTextRoute
        if onDevice {
            let route = OnDeviceRoute(recognizer: AppleSpeechRecognizer.shared)
            log("🎧 \(url.lastPathComponent): \(String(format: "%.1f", duration)) s")
            log("   STT: on this Mac (\(await route.locale(for: language) ?? "no model for this language"))"
                + (polish ? "; clean-up: \(settings.polishProvider.displayName) / \(settings.polishModel)" : ""))
            client = route
        } else {
            guard let sttEndpoint = settings.sttEndpoint else {
                log("❌ The speech-to-text provider's base URL is invalid")
                return 1
            }
            log("🎧 \(url.lastPathComponent): \(String(format: "%.1f", duration)) s")
            log("   STT: \(settings.sttProvider.displayName) / \(settings.sttModel)"
                + (polish ? "; clean-up: \(settings.polishProvider.displayName) / \(settings.polishModel)" : ""))
            client = APIClient(endpoint: sttEndpoint)
        }

        let start = Date()
        let pipeline = TranscriptionPipeline(
            client: client,
            options: .init(model: settings.sttModel, language: language, vocabulary: settings.dictationVocabulary),
            policy: onDevice ? OnDeviceRoute.policy : RetryPolicy(),
            maxConcurrentRequests: onDevice ? 1 : 3,
            observer: { index, state in
                let t = String(format: "%5.1fs", Date().timeIntervalSince(start))
                switch state {
                case let .transcribing(attempt) where attempt > 1: log("[\(t)] chunk \(index): attempt \(attempt)")
                case let .done(text): log("[\(t)] chunk \(index) ✅ \(text.prefix(40))…")
                case let .failed(message): log("[\(t)] chunk \(index) ❌ \(message)")
                case .skippedSilence: log("[\(t)] chunk \(index) silent, skipped")
                default: break
                }
            }
        )

        if realtime {
            // Feed audio at real speed, like a live microphone, to exercise the streaming path.
            let block = AudioFormat.sampleCount(forSeconds: 0.1)
            var i = 0
            while i < samples.count {
                pipeline.append(Array(samples[i..<min(i + block, samples.count)]))
                i += block
                try? await Task.sleep(nanoseconds: 100_000_000)
            }
        } else {
            pipeline.append(samples)
        }
        let released = Date()

        let raw: String
        do {
            raw = try await pipeline.finish()
        } catch {
            log("❌ Transcription failed: \(error.localizedDescription)")
            return 2
        }
        log(String(format: "⏱  Transcribed: %.1f s after release (%.1f s total)",
                   Date().timeIntervalSince(released), Date().timeIntervalSince(start))
            + (pipeline.tailWasSpeculative ? "; the last segment was transcribed ahead of time, at the final pause" : ""))
        print("\n===== Raw transcript (\(raw.count) chars) =====\n\(raw)\n")

        guard polish else { return 0 }
        return await cleanUp(raw)
    }

    /// `--polish-text <file>`: the clean-up alone, on a transcript in a text file.
    static func polishText(path: String) async -> Int32 {
        guard let raw = try? String(contentsOfFile: path, encoding: .utf8) else {
            log("❌ Can't read \(path)")
            return 1
        }
        let settings = AppSettings.shared
        log("📝 \(URL(fileURLWithPath: path).lastPathComponent): \(raw.count) chars, \(WordCount.count(raw)) words; clean-up: "
            + "\(settings.polishProvider.displayName) / \(settings.polishModel)")
        return await cleanUp(raw)
    }

    /// Cleans `raw` up the way the app does (in parts when it's long, each part checked) and prints the result.
    static func cleanUp(_ raw: String) async -> Int32 {
        let settings = AppSettings.shared
        guard let polishEndpoint = settings.polishEndpoint else {
            log("❌ The clean-up provider's base URL is invalid")
            return 3
        }
        let polishStart = Date()
        do {
            let models = await routes(polishEndpoint, settings)
            let outcome = try await SegmentedPolish.run(transcript: raw, primary: models.primary, backup: models.backup)
            log(String(format: "⏱  Clean-up took %.1f s (first token %.2f s, %@%@), %d part(s)", Date().timeIntervalSince(polishStart),
                       outcome.firstTokenSeconds, outcome.usedBackup ? "backup " : "", outcome.model, outcome.parts.count))
            for (index, part) in outcome.parts.enumerated() {
                let kept = part.answer.map { WordCount.count($0.result.text) } ?? 0
                log(String(format: "   part %d: %d → %d words, similarity %.2f%@", index + 1, WordCount.count(part.transcript), kept,
                           part.answer.map { PolishMetrics.similarity(part.transcript, $0.result.text) } ?? 0,
                           part.fallback.map { " — inserted as spoken (\($0.rawValue))" } ?? ""))
                if let error = part.error { log("     \(error.localizedDescription)") }
            }
            print("===== Cleaned up (\(outcome.text.count) chars, \(WordCount.count(outcome.text)) words) =====\n\(outcome.text)\n")
            return 0
        } catch {
            log("❌ Clean-up failed: \(error.localizedDescription)")
            return 3
        }
    }

    /// The clean-up's model and its backup, as the app sets them up.
    private static func routes(_ polishEndpoint: ProviderEndpoint,
                               _ settings: AppSettings) async -> (primary: PolishRoute, backup: PolishRoute?) {
        let usesOpenRouter = polishEndpoint.id == .openrouter || settings.polishBackupEndpoint?.id == .openrouter
        var models: [APIClient.ModelInfo]?
        if usesOpenRouter, let endpoint = settings.endpoint(for: .openrouter) {
            models = try? await APIClient(endpoint: endpoint).listModels()
        }
        func route(_ endpoint: ProviderEndpoint, _ model: String) -> PolishRoute {
            PolishRoute(client: APIClient(endpoint: endpoint), options: PolishOptions(
                model: model, vocabulary: settings.dictationVocabulary, misheard: settings.misheardHints,
                extraInstructions: settings.extraInstructions,
                modelInfo: endpoint.id == .openrouter ? models?.first { $0.id == model } : nil,
                host: endpoint.id == .openrouter ? settings.openRouterHost(for: model) : nil))
        }
        return (primary: route(polishEndpoint, settings.polishModel),
                backup: settings.polishBackupEndpoint.map { route($0, settings.polishBackupModel) })
    }

    /// `--measure-dictation <audio> [--runs 30]`: how long a dictation keeps its user waiting outside the providers
    /// (WO-208, see `DictationBench`). A line of JSON per dictation on standard output.
    static func measureDictation(path: String, runs: Int) async -> Int32 {
        let settings = AppSettings.shared
        guard let sttEndpoint = settings.sttEndpoint, let polishEndpoint = settings.polishEndpoint else {
            log("❌ A provider's base URL is invalid")
            return 1
        }
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent("opentypeless-measure-\(UUID().uuidString)")
        defer { try? FileManager.default.removeItem(at: folder) }
        do {
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            let samples = try await AudioFileDecoder.load(URL(fileURLWithPath: path))
            let models = await routes(polishEndpoint, settings)
            let setup = DictationBench.Setup(
                client: APIClient(endpoint: sttEndpoint),
                options: APIClient.TranscriptionOptions(model: settings.sttModel, language: settings.sttLanguage.isEmpty ? nil : settings.sttLanguage,
                                                        vocabulary: settings.dictationVocabulary),
                primary: models.primary, backup: models.backup, spokenLayout: settings.spokenLayoutCommands,
                replacements: settings.vocabularyReplacements, snippets: settings.snippets, language: AppLanguage.resolved.rawValue)
            log(String(format: "⏱  %d dictations of %.1f s after one to warm up", runs, AudioFormat.seconds(forSampleCount: samples.count)))
            try await DictationBench.measure(samples, runs: runs, folder: folder, setup: setup) { line in
                FileHandle.standardOutput.write(Data((line + "\n").utf8))
            }
            return 0
        } catch {
            log("❌ Measuring failed: \(error.localizedDescription)")
            return 2
        }
    }

    /// Shows where the chunker cuts and how quiet each cut point is (dBFS over ±100 ms).
    static func printChunks(_ samples: [Int16]) {
        let chunker = Chunker()
        var chunks = chunker.append(samples)
        if let tail = chunker.finish() { chunks.append(tail) }
        let radius = AudioFormat.sampleCount(forSeconds: 0.1)
        let speechRMS = AudioLevel.rms(samples)
        print(String(format: "Duration %.1f s, overall RMS %.1f dBFS, %d chunks", AudioFormat.seconds(forSampleCount: samples.count),
                     20 * log10(max(speechRMS, 1e-6)), chunks.count))
        for chunk in chunks {
            let end = chunk.startSample + chunk.samples.count
            let lo = max(0, end - radius), hi = min(samples.count, end + radius)
            let cutRMS = AudioLevel.rms(samples[lo..<hi])
            print(String(format: "  chunk %d: %6.2fs → %6.2fs (%.1fs), cut-point energy %.1f dBFS%@", chunk.index,
                         chunk.startTime, chunk.startTime + chunk.duration, chunk.duration,
                         20 * log10(max(cutRMS, 1e-6)), AudioLevel.isSilent(chunk.samples) ? " (silent)" : ""))
        }
    }

    static func log(_ message: String) {
        FileHandle.standardError.write(Data((message + "\n").utf8))
    }
}
