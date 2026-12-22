import Foundation
import Testing
@testable import TypelessCore

/// WO-153: subtitles from a transcribed file's chunks, byte for byte as Windows' (testdata/subtitle-cases.json).
@Suite struct SubtitleTests {
    static func cases() throws -> [String: Any] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/subtitle-cases.json"))
        return try JSONSerialization.jsonObject(with: data) as! [String: Any]
    }

    @Test func limits() throws {
        let cases = try Self.cases()
        #expect(cases["lineLimit"] as! Int == Subtitles.lineLimit)
        #expect(cases["cjkLineLimit"] as! Int == Subtitles.cjkLineLimit)
        #expect(cases["maxLines"] as! Int == Subtitles.maxLines)
        #expect(cases["maxMilliseconds"] as! Int == Subtitles.maxMilliseconds)
        #expect(cases["minMilliseconds"] as! Int == Subtitles.minMilliseconds)
        #expect(cases["floorMilliseconds"] as! Int == Subtitles.floorMilliseconds)
    }

    @Test func cuesAndFiles() throws {
        let items = try Self.cases()["cues"] as! [[String: Any]]
        #expect(items.count >= 10)
        for item in items {
            let name = item["name"] as! String
            let chunks = (item["chunks"] as! [[String: Any]]).map { chunk in
                ChunkTime(index: chunk["index"] as! Int, start: (chunk["start"] as! NSNumber).doubleValue,
                          end: (chunk["end"] as! NSNumber).doubleValue)
            }
            var texts: [Int: String] = [:]
            for (key, value) in item["texts"] as! [String: Any] { texts[Int(key)!] = value as? String }
            let cues = Subtitles.cues(chunks: chunks, texts: texts)
            let expected = (item["expected"] as! [[String: Any]]).map { cue in
                SubtitleCue(start: cue["start"] as! Int, end: cue["end"] as! Int, text: cue["text"] as! String)
            }
            #expect(cues.map { SubtitleCue(start: $0.start, end: $0.end, text: $0.text) } == expected, "\(name)")
            // Compared scalar by scalar: Swift's == on strings is canonical equivalence, the files are bytes.
            #expect(Array(Subtitles.srt(cues).utf8) == Array((item["srt"] as! String).utf8), "\(name)")
            #expect(Array(Subtitles.vtt(cues).utf8) == Array((item["vtt"] as! String).utf8), "\(name)")
            // WO-159: never overlapping, at least the floor and at most seven seconds, and never more than a second past
            // the chunk's end.
            var ends: [Int: Int] = [:]
            for chunk in chunks { ends[chunk.index] = Int((chunk.end * 1000).rounded(.toNearestOrAwayFromZero)) }
            for (i, cue) in cues.enumerated() {
                #expect(cue.end - cue.start >= Subtitles.floorMilliseconds, "\(name)")
                #expect(cue.end - cue.start <= Subtitles.maxMilliseconds, "\(name)")
                #expect(cue.end <= (ends[cue.chunk] ?? 0) + Subtitles.minMilliseconds, "\(name)")
                if i > 0 { #expect(cue.start >= cues[i - 1].end, "\(name)") }
            }
            #expect(!Subtitles.srt(cues).utf8.contains(13))
            #expect(!Subtitles.vtt(cues).utf8.contains(13))
        }
    }

    /// WO-162: the transcript as text and Markdown with timestamps, byte for byte as Windows'.
    @Test func timestampedText() throws {
        let cases = try Self.cases()
        #expect(cases["paragraphSeconds"] as! Int == Subtitles.paragraphSeconds)
        let items = cases["timestamped"] as! [[String: Any]]
        #expect(items.count >= 7)
        for item in items {
            let name = item["name"] as! String
            let chunks = (item["chunks"] as! [[String: Any]]).map { chunk in
                ChunkTime(index: chunk["index"] as! Int, start: (chunk["start"] as! NSNumber).doubleValue,
                          end: (chunk["end"] as! NSNumber).doubleValue)
            }
            var texts: [Int: String] = [:]
            for (key, value) in item["texts"] as! [String: Any] { texts[Int(key)!] = value as? String }
            let cues = Subtitles.cues(chunks: chunks, texts: texts)
            let title = item["title"] as! String
            let text = Subtitles.timestamped(cues: cues, format: .text, title: title)
            let markdown = Subtitles.timestamped(cues: cues, format: .markdown, title: title)
            #expect(Array(text.utf8) == Array((item["text"] as! String).utf8), "\(name)")
            #expect(Array(markdown.utf8) == Array((item["markdown"] as! String).utf8), "\(name)")
            #expect(!text.utf8.contains(13))
            #expect(!markdown.utf8.contains(13))
        }
        #expect(Subtitles.TextFormat.text.fileExtension == "txt")
        #expect(Subtitles.TextFormat.markdown.fileExtension == "md")
        #expect(Subtitles.clock(3_723_999) == "01:02:03")
    }

    /// WO-159: Swift's `Character` counts these as Windows' `Graphemes` does (Unicode 15.1: an Indic conjunct is one).
    @Test func graphemesCountAsWindowsDoes() throws {
        for item in try Self.cases()["graphemes"] as! [[String: Any]] {
            #expect((item["text"] as! String).count == item["count"] as! Int, "\(item["name"] as! String)")
        }
    }

    @Test func timestamps() throws {
        for item in try Self.cases()["timestamps"] as! [[String: Any]] {
            let milliseconds = item["milliseconds"] as! Int
            #expect(Subtitles.timestamp(milliseconds, separator: ",") == item["srt"] as! String)
            #expect(Subtitles.timestamp(milliseconds, separator: ".") == item["vtt"] as! String)
        }
    }

    @Test func fileStems() throws {
        for item in try Self.cases()["stems"] as! [[String: Any]] {
            #expect(Subtitles.fileStem(item["sourceName"] as? String) == item["expected"] as! String, "\(item["name"] as! String)")
        }
        #expect(Subtitles.Format.srt.fileExtension == "srt")
        #expect(Subtitles.Format.vtt.fileExtension == "vtt")
    }

    @Test func chunkTimesRoundTripThroughJSON() throws {
        let times = [ChunkTime(index: 0, start: 0, end: 24.5), ChunkTime(index: 1, start: 24.5, end: 31.25)]
        let data = try JSONEncoder().encode(times)
        #expect(try JSONDecoder().decode([ChunkTime].self, from: data) == times)
        // As Windows writes them.
        let windows = #"[{"index":0,"start":0,"end":24.5},{"index":1,"start":24.5,"end":31.25}]"#
        #expect(try JSONDecoder().decode([ChunkTime].self, from: Data(windows.utf8)) == times)
    }

    @Test func aPipelineTimesTheChunksOfARecording() async throws {
        // 40 s of steady sound, cut into two chunks (at most 28 s each), read from a WAV file as a file's recording is.
        let audio = (0..<AudioFormat.sampleCount(forSeconds: 40)).map { Int16(6000 * sin(Double($0) * 0.2)) }
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent("opentypeless-subtitles-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: folder) }
        let url = folder.appendingPathComponent("audio.wav")
        let writer = try WAVFileWriter(url: url)
        writer.append(audio)
        writer.close()
        let pipeline = TranscriptionPipeline(client: AnsweringRoute(), options: .init(model: "m"),
                                             policy: RetryPolicy(maxAttempts: 1, baseDelay: 0.01),
                                             maxConcurrentRequests: FileTranscription.maxConcurrentRequests, speculate: false)
        let reader = try WAVFileReader(url: url)
        _ = try await FileTranscription.feed(reader, to: pipeline, dictating: { false })
        let times = Subtitles.times(pipeline.chunkTimes())
        #expect(times.count == 2)
        #expect(times.map(\.index) == [0, 1])
        #expect(times.first?.start == 0)
        // Each starts where the one before ends, and the last ends with the audio, within one block read.
        if times.count == 2 {
            #expect(times[0].end == times[1].start)
            #expect(times[0].end > 0 && times[0].end <= 28)
            #expect(abs(times[1].end - 40) <= FileTranscription.blockSeconds)
            #expect(times[1].end <= 40)
        }
        // Timed by them, the transcript's cues fall within the audio.
        let cues = Subtitles.cues(chunks: times, texts: pipeline.completedTranscripts())
        #expect(cues.count == 2)
        #expect(cues.first?.start == 0)
        #expect((cues.last?.end ?? 0) <= 40_000)
    }
}

/// Answers every chunk with "Words." at once.
private struct AnsweringRoute: SpeechToTextRoute {
    func transcribeDetailedWithRetry(samples: [Int16], options: APIClient.TranscriptionOptions, policy: RetryPolicy,
                                     onRetry: ((Int, APIError) -> Void)?) async throws -> APIClient.TranscriptionResult {
        APIClient.TranscriptionResult(text: "Words.", usage: RequestUsage(audioSeconds: AudioFormat.seconds(forSampleCount: samples.count)))
    }
}
