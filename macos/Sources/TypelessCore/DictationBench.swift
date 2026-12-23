import Foundation

/// The waits a dictation's budgets are about (WO-208), measured on the app's own pipeline: from pressing the key that ends it,
/// and from letting go of it, to the request that carries the last of the audio, and from the last token of the clean-up to the text that is handed to the
/// paste. One process dictates the same short recording over and over, as the app does it: the audio comes in at speaking
/// speed and is written to a file, and at the release the last chunk goes out before that file is closed.
///
/// It stamps what it can see, the press, the release and the text being ready, by a clock that every process on the machine reads
/// alike; what the provider sees (the request in, the last token out) is stamped there, by `scripts/ci/fake_provider.py`,
/// and `scripts/ci/run_measurements.py` puts the two together. The microphone, the 100 ms it's left open after the release,
/// the capsule and the paste itself aren't in it. The same on Windows (`DictationBench`).
public enum DictationBench {
    /// One dictation: when the key was pressed to end it, when it was let go of and when the text was ready (`now`), the
    /// transcript and the text.
    public struct Run: Codable, Equatable, Sendable {
        public let pressed: Double
        public let released: Double
        public let ready: Double
        public let raw: String
        public let text: String

        /// A line of the command's output: one JSON object.
        public var line: String {
            (try? JSONEncoder().encode(self)).map { String(decoding: $0, as: UTF8.self) } ?? "{}"
        }
    }

    /// What a dictation is set up with: how the speech is recognised, who cleans it up, and what's put in afterwards
    /// (`language`: the app's, for the snippets' dates).
    public struct Setup: Sendable {
        public let client: any SpeechToTextRoute
        public let options: APIClient.TranscriptionOptions
        public let primary: PolishRoute
        public let backup: PolishRoute?
        public let spokenLayout: Bool
        public let replacements: [Correction]
        public let snippets: [Snippet]
        public let language: String

        public init(client: any SpeechToTextRoute, options: APIClient.TranscriptionOptions, primary: PolishRoute, backup: PolishRoute?,
                    spokenLayout: Bool, replacements: [Correction], snippets: [Snippet], language: String) {
            self.client = client
            self.options = options
            self.primary = primary
            self.backup = backup
            self.spokenLayout = spokenLayout
            self.replacements = replacements
            self.snippets = snippets
            self.language = language
        }
    }

    /// The machine's monotonic clock, in seconds: what Python's `time.perf_counter()` reads too, so stamps of two processes
    /// can be subtracted.
    public static var now: Double { ProcessInfo.processInfo.systemUptime }

    /// A block as a microphone delivers it.
    private static let blockSeconds = 0.1

    /// How long the key is held to end it: a hands-free recording that a digit could still switch to another mode ends as the
    /// key comes up (WO-221).
    public static let holdSeconds = 0.1

    /// Dictates `samples` once. `folder`: where the recording is written, and deleted again. `realtime`: at speaking speed;
    /// off for tests.
    public static func dictate(_ samples: [Int16], folder: URL, setup: Setup, realtime: Bool = true) async throws -> Run {
        let url = folder.appendingPathComponent("measure-\(UUID().uuidString).wav")
        defer { try? FileManager.default.removeItem(at: url) }
        let writer = try WAVFileWriter(url: url)
        let pipeline = TranscriptionPipeline(client: setup.client, options: setup.options)
        let block = AudioFormat.sampleCount(forSeconds: blockSeconds)
        for start in stride(from: 0, to: samples.count, by: block) {
            let part = Array(samples[start..<min(start + block, samples.count)])
            // A block comes in once it has been said.
            if realtime {
                try await Task.sleep(nanoseconds: UInt64(AudioFormat.seconds(forSampleCount: part.count) * 1_000_000_000))
            }
            writer.append(part)
            pipeline.append(part)
        }
        let pressed = now
        pipeline.stopPressed()
        if realtime { try await Task.sleep(nanoseconds: UInt64(holdSeconds * 1_000_000_000)) }
        let held = [Int16](repeating: 0, count: AudioFormat.sampleCount(forSeconds: holdSeconds))
        writer.append(held)
        pipeline.append(held)

        // As the app's release does it (`SessionController.stopCapture`).
        let released = now
        pipeline.endRecording()
        writer.closeLater()
        let raw = try await pipeline.finish()

        // And as it goes on (`polishAndDeliver`), up to the paste.
        let layout = SpokenLayout.layout(raw, enabled: setup.spokenLayout)
        let outcome = try await SegmentedPolish.run(transcript: layout.body, primary: setup.primary, backup: setup.backup)
        let replaced = VocabularyEntry.replace(outcome.text, pairs: setup.replacements).text
        // The clipboard is nobody's business here.
        let variables = SnippetVariables.Context(now: .now, language: setup.language, clipboard: { nil })
        let text = layout.around(SnippetExpander.expand(replaced, with: setup.snippets, variables: variables).text)
        return Run(pressed: pressed, released: released, ready: now, raw: raw, text: text)
    }

    /// `runs` dictations after one that warms everything up (the connection open, above all), each one's line handed to
    /// `print` as it ends. One that fails ends it: a number is missing then, and the caller says so.
    public static func measure(_ samples: [Int16], runs: Int, folder: URL, setup: Setup, realtime: Bool = true,
                               print: (String) -> Void) async throws {
        _ = try await dictate(samples, folder: folder, setup: setup, realtime: realtime)
        for _ in 0..<runs { print(try await dictate(samples, folder: folder, setup: setup, realtime: realtime).line) }
    }
}
