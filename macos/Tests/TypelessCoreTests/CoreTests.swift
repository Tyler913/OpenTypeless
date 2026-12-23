import Foundation
import Testing
@testable import TypelessCore

struct WAVTests {
    @Test func testRoundTrip() {
        let samples: [Int16] = [0, 1, -1, 32767, -32768, 1234]
        let wav = WAV.encode(samples: samples)
        XCTAssertEqual(wav.count, 44 + samples.count * 2)
        XCTAssertEqual(wav.readLE32(at: 24), 16_000)
        XCTAssertEqual(wav.readLE32(at: 40), UInt32(samples.count * 2))
        XCTAssertEqual(WAV.decodeSamples(wav), samples)
    }

    @Test func testFileWriterProducesValidFile() throws {
        let url = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString + ".wav")
        defer { try? FileManager.default.removeItem(at: url) }
        let writer = try WAVFileWriter(url: url)
        writer.append([1, 2, 3])
        writer.finalize()
        writer.append([4, 5])
        writer.close()
        let data = try Data(contentsOf: url)
        XCTAssertEqual(WAV.decodeSamples(data), [1, 2, 3, 4, 5])
        XCTAssertEqual(data.readLE32(at: 4), UInt32(36 + 10))
    }

    /// WO-208: the header is right at once; only the wait for the disk is left to another thread.
    @Test func closingLaterLeavesAFinishedFileBehindAtOnce() throws {
        let url = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString + ".wav")
        defer { try? FileManager.default.removeItem(at: url) }
        let writer = try WAVFileWriter(url: url)
        writer.append([1, 2, 3])
        writer.closeLater()
        let data = try Data(contentsOf: url)
        #expect(data.readLE32(at: 40) == 6)
        #expect(WAV.decodeSamples(data) == [1, 2, 3])
        #expect(writer.failure == nil)
    }

    @Test func testUnfinalizedFileStillDecodes() throws {
        // The app quit or crashed mid-recording: the header still says 0 bytes, but the samples are all there.
        let url = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString + ".wav")
        defer { try? FileManager.default.removeItem(at: url) }
        let writer = try WAVFileWriter(url: url)
        defer { writer.close() }
        writer.append([1, 2, 3])
        writer.append([-4, 5])
        let data = try Data(contentsOf: url)
        XCTAssertEqual(data.readLE32(at: 40), 0)
        XCTAssertEqual(WAV.decodeSamples(data), [1, 2, 3, -4, 5])
        #expect(writer.failure == nil)
    }

    @Test func testUnknownOrOversizedDataSizeReadsToTheEnd() {
        let samples: [Int16] = [7, -8, 9]
        func patched(size: UInt32, extra: [UInt8] = []) -> Data {
            var wav = WAV.encode(samples: samples)
            wav.replaceSubrange(40..<44, with: Data(le: size))
            wav.append(contentsOf: extra)
            return wav
        }
        XCTAssertEqual(WAV.decodeSamples(patched(size: 0xFFFF_FFFF)), samples)
        XCTAssertEqual(WAV.decodeSamples(patched(size: 1000)), samples)
        // Whole samples only: half a sample at the end of a cut-off file is dropped.
        XCTAssertEqual(WAV.decodeSamples(patched(size: 0, extra: [0x01])), samples)
        // A size that fits is still trusted (whatever follows the chunk isn't audio).
        XCTAssertEqual(WAV.decodeSamples(patched(size: 4, extra: [0x01, 0x02])), [7, -8])
    }
}

struct ChunkerTests {
    /// Loud "speech" with a single quiet gap at `gapAt` seconds.
    private func signal(seconds: Double, gapsAt gaps: [Double]) -> [Int16] {
        let n = AudioFormat.sampleCount(forSeconds: seconds)
        var out = [Int16](repeating: 0, count: n)
        for i in 0..<n {
            let t = AudioFormat.seconds(forSampleCount: i)
            let inGap = gaps.contains { abs(t - $0) < 0.25 }
            out[i] = inGap ? 0 : Int16(8000 * sin(Double(i) * 0.3))
        }
        return out
    }

    @Test func testCutsAtQuietestPoint() {
        let chunker = Chunker()
        let audio = signal(seconds: 70, gapsAt: [23.0, 47.5])
        var chunks: [AudioChunk] = []
        // Feed in 100 ms blocks like the audio engine does.
        let block = AudioFormat.sampleCount(forSeconds: 0.1)
        var i = 0
        while i < audio.count {
            chunks += chunker.append(Array(audio[i..<min(i + block, audio.count)]))
            i += block
        }
        if let tail = chunker.finish() { chunks.append(tail) }

        XCTAssertEqual(chunks.count, 3)
        #expect(abs((chunks[0].duration) - (23.0)) < 0.1)
        #expect(abs((chunks[1].startTime) - (23.0)) < 0.1)
        #expect(abs((chunks[1].startTime + chunks[1].duration) - (47.5)) < 0.1)
        XCTAssertEqual(chunks.map(\.index), [0, 1, 2])
        // No audio lost or duplicated.
        XCTAssertEqual(chunks.reduce(0) { $0 + $1.samples.count }, audio.count)
        XCTAssertEqual(chunks.flatMap(\.samples), audio)
    }

    @Test func testNoChunkExceedsMax() {
        let chunker = Chunker()
        let audio = signal(seconds: 125, gapsAt: [])
        var chunks = chunker.append(audio)
        if let tail = chunker.finish() { chunks.append(tail) }
        for chunk in chunks { XCTAssertLessThanOrEqual(chunk.duration, 28.0 + 0.001) }
        XCTAssertEqual(chunks.flatMap(\.samples).count, audio.count)
    }

    @Test func testShortRecordingIsSingleChunk() {
        let chunker = Chunker()
        XCTAssertTrue(chunker.append(signal(seconds: 5, gapsAt: [])).isEmpty)
        #expect(abs((chunker.finish()?.duration ?? 0) - (5)) < 0.01)
        XCTAssertNil(chunker.finish())
    }

    @Test func testSilenceDetection() {
        XCTAssertTrue(AudioLevel.isSilent([Int16](repeating: 20, count: 16000)))
        XCTAssertFalse(AudioLevel.isSilent(signal(seconds: 1, gapsAt: [])))
    }
}

struct JoinerTests {
    @Test func testJoin() {
        XCTAssertEqual(TranscriptJoiner.join(["我想做一个", "语音输入软件。"]), "我想做一个语音输入软件。")
        XCTAssertEqual(TranscriptJoiner.join(["Hello there", "general Kenobi."]), "Hello there general Kenobi.")
        XCTAssertEqual(TranscriptJoiner.join(["Está listo.", "¿Lo mandamos?", "(sí)", ", hoy"]), "Está listo. ¿Lo mandamos? (sí), hoy")
        XCTAssertEqual(TranscriptJoiner.join(["done.", " Next"]), "done. Next")
        XCTAssertEqual(TranscriptJoiner.join(["", "  a ", ""]), "a")
    }

    @Test func testKoreanChunksGetASpace() {
        // Korean puts spaces between words, so chunks don't run together like Chinese or Japanese ones do.
        XCTAssertEqual(TranscriptJoiner.join(["안녕하세요", "반갑습니다"]), "안녕하세요 반갑습니다")
        XCTAssertEqual(TranscriptJoiner.join(["오늘은", "OpenTypeless"]), "오늘은 OpenTypeless")
        XCTAssertEqual(TranscriptJoiner.join(["今日は", "いい天気"]), "今日はいい天気")
        XCTAssertEqual(TranscriptJoiner.join(["안녕하세요", "。"]), "안녕하세요。")
        // Counting still treats Hangul as CJK.
        #expect(TranscriptJoiner.isCJK("한"))
        #expect(!TranscriptJoiner.joinsWithoutSpace("한"))
    }
}

struct SSEParserTests {
    @Test func testParsesContentAndDone() {
        let p = SSEParser()
        XCTAssertEqual(p.parse(line: ": OPENROUTER PROCESSING"), [])
        XCTAssertEqual(p.parse(line: ""), [])
        XCTAssertEqual(p.parse(line: #"data: {"choices":[{"delta":{"content":"你好"}}]}"#), [.content("你好")])
        XCTAssertEqual(p.parse(line: #"data: {"choices":[{"delta":{},"finish_reason":"length"}]}"#),
                       [.finished(reason: "length")])
        XCTAssertEqual(p.parse(line: "data: [DONE]"), [.done])
        if case .error = p.parse(line: #"data: {"error":{"message":"boom"}}"#).first {} else { XCTFail() }
        // An integer code is the status to classify the error by; a string code isn't one.
        XCTAssertEqual(p.parse(line: #"data: {"error":{"code":402,"message":"boom"}}"#), [.error("boom", status: 402)])
        XCTAssertEqual(p.parse(line: #"data: {"error":{"code":"server_error","message":"boom"}}"#), [.error("boom")])
    }

    @Test func testTruncation() {
        XCTAssertTrue(APIClient.isTruncated(finishReason: "length", receivedDone: true))
        XCTAssertTrue(APIClient.isTruncated(finishReason: "content_filter", receivedDone: true))
        XCTAssertTrue(APIClient.isTruncated(finishReason: nil, receivedDone: false))
        XCTAssertFalse(APIClient.isTruncated(finishReason: nil, receivedDone: true))
        XCTAssertFalse(APIClient.isTruncated(finishReason: "stop", receivedDone: false))
    }
}

struct RetryTests {
    @Test func testClassification() {
        XCTAssertTrue(APIError.http(status: 429, message: "").isRetryable)
        XCTAssertTrue(APIError.http(status: 503, message: "").isRetryable)
        XCTAssertTrue(APIError.timeout(seconds: 1).isRetryable)
        XCTAssertFalse(APIError.http(status: 401, message: "").isRetryable)
        XCTAssertFalse(APIError.http(status: 402, message: "").isRetryable)
        XCTAssertFalse(APIError.missingAPIKey("x").isRetryable)
    }

    @Test func testRetriesThenSucceeds() async throws {
        let policy = RetryPolicy(maxAttempts: 3, baseDelay: 0.01)
        var calls = 0
        let value = try await policy.run { _ -> Int in
            calls += 1
            if calls < 3 { throw APIError.http(status: 502, message: "bad gateway") }
            return 42
        }
        XCTAssertEqual(value, 42)
        XCTAssertEqual(calls, 3)
    }

    @Test func testDoesNotRetryAuthErrors() async {
        let policy = RetryPolicy(maxAttempts: 3, baseDelay: 0.01)
        var calls = 0
        do {
            _ = try await policy.run { _ -> Int in calls += 1; throw APIError.http(status: 401, message: "") }
            XCTFail()
        } catch {}
        XCTAssertEqual(calls, 1)
    }

    @Test func testTimeoutsCanBeLeftUnretried() async {
        let policy = RetryPolicy(maxAttempts: 3, baseDelay: 0.01, retriesTimeouts: false)
        var calls = 0
        do {
            _ = try await policy.run { _ -> Int in calls += 1; throw APIError.timeout(seconds: 10) }
            XCTFail()
        } catch {}
        XCTAssertEqual(calls, 1)
        calls = 0
        let value = try? await policy.run { _ -> Int in
            calls += 1
            if calls < 2 { throw APIError.http(status: 503, message: "") }
            return 7
        }
        XCTAssertEqual(value, 7)
        XCTAssertEqual(calls, 2)
    }

    @Test func testPolishTimeoutScalesWithLength() {
        XCTAssertTrue(abs(APIClient.polishTimeout(for: "好的收到") - 20.2) < 0.001)
        XCTAssertTrue(abs(APIClient.polishTimeout(for: String(repeating: "字", count: 600)) - 50) < 0.001)
        XCTAssertEqual(APIClient.polishTimeout(for: String(repeating: "字", count: 5000)), 120)
    }

    @Test func testTimeout() async {
        do {
            _ = try await withTimeout(0.05) { try await Task.sleep(nanoseconds: 2_000_000_000); return 1 }
            XCTFail()
        } catch let error as APIError {
            XCTAssertEqual(error, .timeout(seconds: 0.05))
        } catch { XCTFail("\(error)") }
    }
}

struct PromptTests {
    @Test func testSanitize() {
        XCTAssertEqual(Prompts.sanitizePolishOutput("```\nhello\n```"), "hello")
        XCTAssertEqual(Prompts.sanitizePolishOutput("<transcript>\nhi\n</transcript>"), "hi")
    }

    @Test func testAnswerDetection() {
        XCTAssertFalse(Prompts.looksLikeAnAnswer(input: String(repeating: "嗯", count: 300), output: String(repeating: "字", count: 250)))
        XCTAssertTrue(Prompts.looksLikeAnAnswer(input: "帮我写一个快速排序", output: String(repeating: "x", count: 800)))
    }

    @Test func testReasoningConfig() {
        let mandatory = APIClient.ModelInfo(id: "g", name: "g", supportedParameters: ["reasoning"],
                                                   reasoningMandatory: true, reasoningEfforts: ["high", "low", "minimal"])
        XCTAssertEqual(ReasoningConfig.body(for: mandatory)?["effort"] as? String, "minimal")
        let optional = APIClient.ModelInfo(id: "q", name: "q", supportedParameters: ["reasoning"],
                                                  reasoningMandatory: false, reasoningEfforts: [])
        XCTAssertEqual(ReasoningConfig.body(for: optional)?["enabled"] as? Bool, false)
        let none = APIClient.ModelInfo(id: "n", name: "n", supportedParameters: [],
                                              reasoningMandatory: false, reasoningEfforts: [])
        XCTAssertNil(ReasoningConfig.body(for: none))
    }
}

// Minimal XCTest-style shims over swift-testing (the Command Line Tools ship Testing, not XCTest).
func XCTAssertEqual<T: Equatable>(_ a: T, _ b: T, sourceLocation: SourceLocation = #_sourceLocation) {
    #expect(a == b, sourceLocation: sourceLocation)
}
func XCTAssertTrue(_ v: Bool, sourceLocation: SourceLocation = #_sourceLocation) { #expect(v, sourceLocation: sourceLocation) }
func XCTAssertFalse(_ v: Bool, sourceLocation: SourceLocation = #_sourceLocation) { #expect(!v, sourceLocation: sourceLocation) }
func XCTAssertNil<T>(_ v: T?, sourceLocation: SourceLocation = #_sourceLocation) { #expect(v == nil, sourceLocation: sourceLocation) }
func XCTAssertLessThanOrEqual<T: Comparable>(_ a: T, _ b: T, sourceLocation: SourceLocation = #_sourceLocation) {
    #expect(a <= b, sourceLocation: sourceLocation)
}
func XCTFail(_ message: String = "", sourceLocation: SourceLocation = #_sourceLocation) {
    Issue.record(Comment(rawValue: message), sourceLocation: sourceLocation)
}

extension WAVTests {

    @Test func unfinalizedDataAfterAnOddSizedMetadataChunk() {
        for size: UInt32 in [0, .max, 1000] {
            var data = WAV.encode(samples: [7, -8, .min, .max])
            data.replaceSubrange(40..<44, with: Data(le: size))
            // RIFF chunks with odd lengths have a pad byte; the data header is no longer at offset 36.
            var metadata = Data("JUNK".utf8)
            metadata.append(Data(le: UInt32(3)))
            metadata.append(contentsOf: [1, 2, 3, 0])
            data.insert(contentsOf: metadata, at: 36)
            data.append(0x12) // a torn final sample is ignored
            #expect(WAV.decodeSamples(data) == [7, -8, .min, .max])
        }
        #expect(WAV.decodeSamples(WAV.header(dataByteCount: 0)) == [])
    }

    @Test func writeAndFinalizeFailuresKeepTheFirstErrorAndSavedAudio() throws {
        let url = FileManager.default.temporaryDirectory.appendingPathComponent("\(UUID()).wav")
        defer { try? FileManager.default.removeItem(at: url) }
        let writer = try WAVFileWriter(url: url)
        defer { writer.close() }
        writer.append([7, -8])
        // Test-only fault injection: no production hook and no full disk required. Closing the underlying handle
        // makes its throwing I/O fail while the writer still believes the recording is open.
        let handle = try #require(Mirror(reflecting: writer).children.first { $0.label == "handle" }?.value as? FileHandle)
        try handle.close()
        writer.append([])
        #expect(writer.failure == nil)
        writer.append([9])
        let first = try #require(writer.failure) as NSError
        writer.append([10])
        writer.finalize()
        #expect((writer.failure as NSError?) == first)
        let data = try Data(contentsOf: url)
        #expect(data.readLE32(at: 40) == 0)
        #expect(WAV.decodeSamples(data) == [7, -8])
    }

    @Test func finalizeFailureIsReportedEvenWithoutAnAppendFailure() throws {
        let url = FileManager.default.temporaryDirectory.appendingPathComponent("\(UUID()).wav")
        defer { try? FileManager.default.removeItem(at: url) }
        let writer = try WAVFileWriter(url: url)
        defer { writer.close() }
        writer.append([1, 2])
        let handle = try #require(Mirror(reflecting: writer).children.first { $0.label == "handle" }?.value as? FileHandle)
        try handle.close()
        writer.finalize()
        #expect(writer.failure != nil)
        #expect(try WAV.decodeSamples(Data(contentsOf: url)) == [1, 2])
    }
}

extension JoinerTests {
    private struct JoiningFile: Decodable {
        struct Case: Decodable { let id: String; let parts: [String]; let text: String }
        struct Language: Decodable { let text: String; let japanese: Bool }
        let cases: [Case]
        let japanese: [Language]
    }

    /// WO-214: the same on both platforms (testdata/joining-cases.json).
    @Test func sharedJoiningCases() throws {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/joining-cases.json"))
        let file = try JSONDecoder().decode(JoiningFile.self, from: data)
        for item in file.cases {
            #expect(TranscriptJoiner.join(item.parts) == item.text, "\(item.id)")
            // A part at a time, as a clean-up's parts are joined.
            #expect(SegmentedPolish.join(item.parts) == item.text, "\(item.id)")
        }
        for item in file.japanese { #expect(TranscriptJoiner.isJapanese([item.text]) == item.japanese, "\(item.text)") }
    }

    @Test func koreanSpacingSurvivesEmptyChunksAndPunctuation() {
        #expect(TranscriptJoiner.join([" 오늘은 ", "\n", "좋아요", ",", "정말", "!", "Next", "한국어", "123"]) == "오늘은 좋아요, 정말! Next 한국어 123")
        // Decomposed and compatibility Jamo still need word spacing.
        #expect(TranscriptJoiner.join(["한", "글"]) == "한 글")
        #expect(TranscriptJoiner.join(["ㄱㄴ", "ㄷㄹ"]) == "ㄱㄴ ㄷㄹ")
    }
}

extension ChunkerTests {

    @Test func pauseRequiresItsLastSampleAndLayoutIsVersioned() throws {
        #expect(Chunker.layout == 2) // saved chunkTexts from layout 1 must not be reused
        let chunker = Chunker()
        let speech = [Int16](repeating: 6000, count: 144_000) // 9 seconds, exactly 300 VAD frames
        #expect(chunker.append(speech).isEmpty)
        #expect(chunker.append([Int16](repeating: 0, count: 4_799)).isEmpty)
        let ready = chunker.append([0]) // exactly ten whole quiet frames (0.3 s)
        #expect(ready.count == 1)
        let first = try #require(ready.first)
        #expect(first.index == 0 && first.startSample == 0 && first.samples.count == 146_400)
        let tail = try #require(chunker.finish())
        #expect(tail.index == 1 && tail.startSample == 146_400 && tail.samples.count == 2_400)
        #expect(first.samples + tail.samples == speech + [Int16](repeating: 0, count: 4_800))
        #expect(chunker.finish() == nil)
    }
}
