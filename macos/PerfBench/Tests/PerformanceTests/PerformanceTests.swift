import Foundation
import Testing
// Not @testable: the bench package (PerfBench/Package.swift) builds TypelessCore in release as a path dependency, which
// can't be built with -enable-testing, so this file uses TypelessCore's public API only (WO-128).
import TypelessCore

/// Time budgets for the work that runs while the user dictates (on the audio thread, every 40 ms) and for work the app
/// does on the main thread, where anything slow freezes the window, the menu and the recording capsule.
///
/// Off by default: timings only mean something in an optimised build, so `scripts/perf.sh` runs them in release (CI
/// does too, and puts the results on the run's summary page). The inputs are sized so that work growing faster than
/// the input takes seconds instead of milliseconds, and budgets leave a wide margin for slow, shared CI machines.
/// The Windows suite (windows/tests/TypelessCore.Tests/PerformanceTests.cs) checks the same cases with the same numbers.
/// The budgets are Apple silicon's; the Intel runner, slower hardware, multiplies them (`Performance.scale`, WO-176).
/// Speech-to-text is answered by this target's own `MockOpenRouter` (below).
///
/// WO-117, WO-128: this file is in two test targets. `scripts/perf.sh` runs it in the bench package (`PerfBench`, target
/// `PerfBenchTests`), whose release build compiles only TypelessCore and this file: not the app, not TypelessCoreTests.
/// `scripts/test.sh` runs it in the main package's `TypelessCorePerfTests` (Package.swift points that target here), in
/// debug with the rest, skipped without `OPENTYPELESS_PERF`.
@Suite(.enabled(if: Performance.isEnabled), .serialized)
struct PerformanceTests {
    /// The audio thread's work for each 40 ms block of a 20-minute dictation: hand the samples on through the sink,
    /// append them to the WAV file and the transcription pipeline, and measure the level for the capsule. The pipeline
    /// follows the pauses and, since the audio pauses every 2 s, cuts a chunk at about every fourth pause (once 8 s are
    /// pending) and transcribes the tail ahead of time at the others, about 450 times, all answered at once by the mock
    /// server while the blocks keep coming.
    @Test func liveAudioKeepsUpWithTheMicrophone() async throws {
        let audio = Performance.speech(minutes: 20)
        MockOpenRouter.handler = { _, _ in (200, Data(#"{"text":"ok"}"#.utf8)) }
        // Twice, keeping the better result: a block that is slow by nature is slow both times, while a hiccup of a
        // shared CI machine rarely hits twice.
        var behind = Double.infinity, total = Double.infinity
        for _ in 0..<2 {
            let run = try await dictate(audio)
            XCTAssertTrue(run.chunks >= 40)
            behind = min(behind, run.behind)
            total = min(total, run.total)
        }
        // Everything the thread does per block is in here, and the microphone fills the next block 40 ms after the last.
        // What loses audio is falling further behind than the capture buffers hold, not one slow block: cutting a chunk
        // or starting a speculation copies about 1 MB, which a busy 2-core runner can stretch past 40 ms, and the blocks
        // waiting meanwhile are caught up at once. So the bound is how far the thread ever falls behind the microphone,
        // kept to one block; the total keeps the blocks' usual cost small.
        Performance.check("Live audio: furthest behind the microphone", behind, budget: 40)
        Performance.check("Live audio: 20 minutes, all blocks", total, budget: 1500)

        func dictate(_ audio: [Int16]) async throws -> (behind: Double, total: Double, chunks: Int) {
            let block = AudioFormat.sampleCount(forSeconds: 0.04)
            let url = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString + ".wav")
            defer { try? FileManager.default.removeItem(at: url) }
            let writer = try WAVFileWriter(url: url)
            let pipeline = TranscriptionPipeline(client: APIClient(endpoint: .openRouter(apiKey: "k"), session: MockOpenRouter.session()),
                                                 options: .init(model: "m"))
            let sink = AudioSink()
            sink.begin { samples in
                writer.append(samples)
                pipeline.append(samples)
            }
            // How far the thread is behind the microphone after each block: a block's time past its 40 ms adds to it,
            // time to spare takes it back down to none.
            var lag = 0.0, behind = 0.0
            let total = Performance.time {
                var offset = 0
                while offset + block <= audio.count {
                    let samples = Array(audio[offset..<(offset + block)])
                    let took = Performance.time {
                        sink.deliver(samples)
                        _ = AudioLevel.rms(samples)
                    }
                    lag = max(0, lag + took - 40)
                    behind = max(behind, lag)
                    offset += block
                }
            }
            sink.end()
            writer.close()
            _ = try await pipeline.finish()
            return (behind, total, pipeline.completedTranscripts().count)
        }
    }

    /// WO-208: what the release does on the main thread before anything else can: the last chunk cut and handed on to be
    /// sent, and the recording's file, whose minutes the disk hasn't taken yet, left to be closed.
    @Test func releaseSendsTheLastChunkAtOnce() async throws {
        MockOpenRouter.handler = { _, _ in (200, Data(#"{"text":"ok"}"#.utf8)) }
        let audio = Performance.speech(minutes: 5)
        let block = AudioFormat.sampleCount(forSeconds: 0.1)
        var best = Double.infinity
        for _ in 0..<3 {
            let url = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString + ".wav")
            defer { try? FileManager.default.removeItem(at: url) }
            let writer = try WAVFileWriter(url: url)
            let pipeline = TranscriptionPipeline(client: APIClient(endpoint: .openRouter(apiKey: "k"), session: MockOpenRouter.session()),
                                                 options: .init(model: "m"))
            for offset in stride(from: 0, to: audio.count, by: block) {
                let part = Array(audio[offset..<min(offset + block, audio.count)])
                writer.append(part)
                pipeline.append(part)
            }
            best = min(best, Performance.time {
                pipeline.endRecording()
                writer.closeLater()
            })
            _ = try await pipeline.finish()
        }
        Performance.check("Release: the last chunk sent, the file left to close", best, budget: 8)
    }

    /// Re-transcribing a saved recording hands all of it to the chunker at once, on the main thread. Cutting every
    /// 0.25–0.5 s instead of 18–28 s makes over 3,000 chunks out of 20 minutes, so any per-chunk work that grows with
    /// the recording (as removing each chunk from the front of the audio did) costs seconds.
    @Test func reTranscribingALongRecordingIsLinear() {
        let audio = Performance.speech(minutes: 20)
        var chunks = 0
        Performance.measure("Re-transcribe: chunk 20 minutes at once", budget: 300) {
            chunks = Chunker(config: .init(minSeconds: 0.25, maxSeconds: 0.5, windowSeconds: 0.05)).append(audio).count
        }
        XCTAssertTrue(chunks >= 2400)
    }

    /// When the user fixes a word in dictated text, the fix is found by comparing the whole dictation before and after,
    /// on the main thread. A 20-minute dictation is about 3,000 English words or 5,000 Chinese characters.
    @Test func learningFromAFixInALongDictation() {
        let words = ["the", "quick", "brown", "fox", "jumps", "over", "a", "lazy", "dog", "while", "we", "talk",
                     "about", "shipping", "the", "next", "release", "on", "time"]
        var english = (0..<3000).map { words[($0 * 7 + $0 / 3) % words.count] }
        english[1500] = "TypeList"
        let inserted = english.joined(separator: " ")
        english[1500] = "Typeless"
        let edited = english.joined(separator: " ")
        var learned: [String] = []
        Performance.measure("Learn from a fix: 20-minute English dictation", budget: 50) {
            learned = CorrectionLearner.review(original: inserted, edited: edited).learnable.map(\.corrected)
        }
        XCTAssertEqual(learned, ["Typeless"])

        let characters = Array("我们今天讨论一下这个项目的进展情况以及下一步的计划安排和具体细节")
        let chinese = String((0..<5000).map { characters[($0 * 7 + $0 / 3) % characters.count] })
        let middle = chinese.index(chinese.startIndex, offsetBy: 2500)
        let heard = String(chinese[..<middle]) + "罗级鼠标" + chinese[middle...]
        let fixed = String(chinese[..<middle]) + "罗技鼠标" + chinese[middle...]
        var skipped: String?
        Performance.measure("Learn from a fix: 20-minute Chinese dictation", budget: 50) {
            skipped = CorrectionLearner.review(original: heard, edited: fixed).skipped
        }
        XCTAssertNil(skipped)
    }

    /// Everything the Home page computes each time it's drawn (on macOS also while the pointer moves over the
    /// activity grid), after five years of dictating every day.
    @Test func homePageStatsAfterYearsOfUse() {
        let today = CalendarDay(year: 2026, month: 9, day: 29)
        var ledger = UsageLedger()
        for day in 0..<(5 * 365) {
            let date = today.adding(days: -day)
            for dictation in 0..<(1 + day % 6) {
                ledger.addDictation(on: date, words: 20 + (day * 13 + dictation * 7) % 400, seconds: 30)
            }
            ledger.addCost(on: date, transcription: 0.001, cleanup: 0.002, unpriced: 0)
        }
        var cells = 0
        Performance.measure("Home page: stats for five years of use", budget: 16) {
            _ = ledger.totals()
            _ = ledger.today(today)
            _ = ledger.month(today)
            cells = ledger.heatmap(today: today, weeks: 53, firstWeekday: 0).count * 7
        }
        XCTAssertEqual(cells, 53 * 7)
    }

    /// Once the last answer is in, every part of a long dictation is checked against what was said before any of it goes
    /// in: 60 parts of 300 English words are about two hours of speech. Comparing them letter by letter took 0.8 s.
    @Test func guardsOnALongCleanUp() {
        let words = ["the", "quick", "brown", "fox", "jumps", "over", "a", "lazy", "dog", "while", "we", "talk",
                     "about", "shipping", "next", "release", "on", "time"]
        let spoken = ["um"] + (0..<300).map { words[($0 * 7 + $0 / 3) % words.count] } + ["please"]
        var cleaned = Array(spoken.dropFirst())
        cleaned[cleaned.count - 1] = "thanks"
        let input = spoken.joined(separator: " "), output = cleaned.joined(separator: " ")
        Performance.measure("Clean-up's guards: 60 parts of 300 words", budget: 400) {
            for _ in 0..<60 {
                XCTAssertTrue(Prompts.fallback(input: input, output: output, truncated: false, context: "See you on Tuesday then") == nil)
            }
        }
    }

    /// Snippets are expanded in the whole dictation between the clean-up and the paste, while the user waits for the
    /// text: 50 snippets in a dictation of about 24,000 characters with a trigger in every sentence.
    @Test func snippetsInALongDictation() {
        let snippets = (0..<50).map { Snippet(trigger: "trigger number \($0)", expansion: "expansion \($0)") }
        let text = String(repeating: "我们今天讨论了缓存和数据库的性能，then trigger number 7 again. ", count: 400)
        var expanded = ""
        Performance.measure("Snippets: 50 in a 24,000-character dictation", budget: 100) {
            expanded = SnippetExpander.expand(text, with: snippets)
        }
        XCTAssertEqual(expanded.components(separatedBy: "expansion 7").count, 401)
    }

    /// Exporting History writes every dictation in one go: 5,000 dictations of 300–400 characters, in each format.
    @Test func exportingThousandsOfDictations() {
        let entry = HistoryExport.Entry(date: Date(timeIntervalSince1970: 1_791_786_725), utcOffsetMinutes: 480, duration: 42,
                                        status: "done", finalText: String(repeating: "明天下午三点开会，记得带上报告。", count: 20),
                                        rawText: String(repeating: "嗯明天下午三点开会 记得带上那个报告", count: 20), cost: 0.0005)
        let entries = Array(repeating: entry, count: 5000)
        var bytes = 0
        Performance.measure("Export History: 5,000 dictations in every format", budget: 2000) {
            bytes = HistoryExport.Format.allCases.reduce(0) { $0 + HistoryExport.data(entries, format: $1).count }
        }
        XCTAssertTrue(bytes > 0)
    }

    /// WO-190: Words at its limit, 1,000 words, 300 of them learned and 100 pairs. The rows are worked out when the words
    /// change, each with its text folded for the search; a keystroke in the field is one search of them, whose budget is
    /// half a frame at 60 Hz, which leaves the other half for the rows in sight. Windows' suite has the same case.
    @Test func aThousandWordsWhileTyping() {
        let learned = (0..<300).map { i in
            LearnedTerm(term: "Storybook \(i / 3 * 10 + i % 3 + 2)", heardAs: ["story brook \(i)", "stormy book \(i)"],
                        date: Date(timeIntervalSinceReferenceDate: Double(i) * 86_400))
        }
        let vocabulary = (0..<VocabularyTransfer.maxTerms).map { i in
            i % 10 == 1 ? "type list \(i) → Typeless \(i)" : "Storybook \(i)"
        }
        var rows: [WordList.Row] = []
        Performance.measure("Words: the rows of 1,000 words", budget: 40) {
            rows = WordList.rows(vocabulary: vocabulary, learned: learned)
        }
        XCTAssertEqual(rows.count, VocabularyTransfer.maxTerms)
        XCTAssertEqual(rows.filter { $0.learned != nil }.count, 300)
        var found = 0
        Performance.measure("Words: a keystroke's search of 1,000 words", budget: 8) {
            found = WordList.shown(rows, filter: .all, query: "brook 7").count
        }
        XCTAssertTrue(found > 0)
        Performance.measure("Words: a segment of 1,000 words", budget: 8) {
            found = WordList.shown(rows, filter: .replacements, query: "").count
        }
        XCTAssertEqual(found, 100)
    }

    /// WO-189: a model picker over 500 models (OpenRouter lists about 400) and the newest dictations: what it works out as
    /// it opens, and a keystroke's search. Its rows, marks and prices are made as they come on screen.
    @Test func fiveHundredModelsInThePicker() {
        let models = (0..<500).map { i in
            APIClient.ModelInfo(id: "maker-\(i % 40)/model-\(i)-flash-lite", name: "Maker \(i % 40): Model \(i) Flash Lite")
        }
        // The worst case for Used lately: none of them is this provider's, so all are looked at.
        let used: [String?] = Array(repeating: "other/model", count: ModelChoices.recordsRead)
        var listed = 0
        Performance.measure("Model picker: opening on 500 models", budget: 8) {
            let recent = ModelChoices.recent(used, models: models)
            let shared = ModelChoices.sharedNames(models)
            listed = ModelChoices.sections(models, recent: recent, query: "").count + shared.count
        }
        XCTAssertEqual(listed, 500)
        var found = 0
        Performance.measure("Model picker: a keystroke's search of 500 models", budget: 16) {
            found = ModelChoices.sections(models, recent: [models[7].id], query: "flash 7").recent.count
        }
        XCTAssertEqual(found, 1)
    }

    /// History at launch with 10,000 dictations kept (text is kept forever; WO-56), each about 2 KB of text: the main
    /// thread reads only the newest `HistoryLoading.firstPage` (listing the folders, picking the newest and decoding
    /// them), and the rest is read on a background thread, spread over the cores.
    @Test func historyLaunchWithTenThousandDictations() throws {
        let root = try SeededHistory.create(10_000)
        defer { try? FileManager.default.removeItem(at: root) }
        var others: [String] = []
        Performance.measure("History launch: newest 200 of 10,000 dictations (UI thread)", budget: 150) {
            let names = (try? FileManager.default.contentsOfDirectory(atPath: root.path)) ?? []
            let split = HistoryLoading.split(names)
            let records = HistoryLoading.concurrentMap(split.first) { SeededHistory.read(root.appendingPathComponent($0)) }
                .compactMap { $0 }.sorted { $0.date > $1.date }
            #expect(records.count == HistoryLoading.firstPage)
            others = split.others
        }
        Performance.measure("History launch: the other 9,800 (background)", budget: 3000, runs: 2) {
            let rest = HistoryLoading.concurrentMap(others) { SeededHistory.read(root.appendingPathComponent($0)) }
            #expect(rest.compactMap { $0 }.count == 9_800)
        }
    }

    /// History's search over 10,000 dictations of about 2 KB each (WO-56): folding them all once, the first time the page
    /// is shown (off the main thread); a rebuild after a new dictation; and a keystroke's search, debounced, also off it.
    @Test func searchingTenThousandDictations() {
        let documents = (0..<10_000).map { i in
            let sample = SeededHistory.texts(i)
            return HistorySearchIndex.Document(id: String(i), texts: [sample.cleaned, sample.raw])
        }
        var index = HistorySearchIndex()
        Performance.measure("History search: index 10,000 dictations (background)", budget: 2000, runs: 2) {
            index = HistorySearchIndex().updated(documents)
        }
        let withNew = [HistorySearchIndex.Document(id: "new", texts: ["a brand new dictation"])] + documents
        Performance.measure("History search: re-index after a new dictation (background)", budget: 100) {
            #expect(index.updated(withNew).count == 10_001)
        }
        var found: [String]?
        Performance.measure("History search: a keystroke over 10,000 dictations", budget: 30) {
            found = index.matches("Budget 7")
            #expect(index.matches("季度预算") != nil)
            #expect(index.matches("no such words anywhere") != nil)
        }
        // "budget 7", "budget 70"…, "budget 7000"…: 1 + 10 + 100 + 1000 numbers start with 7.
        #expect(found?.count == 1_111)
    }

    /// The Scratchpad's search over 500 notes (WO-185): the notes found and the line each match is in, on the main thread
    /// on every key, so within a frame. As on Windows (`ScratchpadTests.FiveHundredNotesFilterWithinAFrame`).
    @Test func searchingFiveHundredNotes() {
        let now = Date(timeIntervalSince1970: 1_798_000_000)
        let body = "The review moves to Thursday afternoon, and Sam brings the demo laptop. 下周三发布新版本，请王明准备演示。 "
        let notes = (0..<500).map { i in
            ScratchpadNote(id: "note\(i)", text: "Note \(i)\n- Crème brûlée \(i)\n" + String(repeating: body, count: 3),
                           created: now, modified: now)
        }
        var search = ScratchpadSearch()
        XCTAssertEqual(search.hits("warm", in: notes)?.count, 0) // the notes folded, as the first key does
        for (query, count) in [("sam brings", 500), ("王明准备", 500), ("creme", 500), ("nowhere to be found", 0)] {
            var found: [ScratchpadSearch.Hit]?
            Performance.measure("Scratchpad search: \(query) in 500 notes", budget: 16) { found = search.hits(query, in: notes) }
            #expect(found?.count == count)
        }
    }

    /// History's detail with a file's three kept versions of 60,000 characters each (WO-164, WO-176), worked out on the
    /// main thread on every update: each version's key, whether it folds and scrolls, and its folded preview, from one
    /// walk that stops early. The budget is one frame at 60 Hz.
    @Test func drawingThreeLongVersions() {
        let units = ["We moved the launch to March. ", "今天的会议改到下午三点。", "Meeting notes\n- Budget approved\n"]
        let first = Date(timeIntervalSince1970: 1_798_000_000)
        let versions = units.enumerated().map { i, unit in
            EarlierVersion(text: String(String(repeating: unit, count: 60_000 / unit.count + 1).prefix(60_000)), label: "",
                           at: first.addingTimeInterval(Double(i) * 60))
        }
        XCTAssertTrue(versions.allSatisfy { $0.text.count == 60_000 })
        var previews = 0
        Performance.measure("History: three 60,000-character versions drawn", budget: 16) {
            previews = versions.reduce(0) { $0 + RedoVersions.display($1).preview.count }
        }
        XCTAssertTrue(previews > 0)
        XCTAssertTrue(previews <= 3 * (RedoVersions.foldedLines + 1) * RedoVersions.charactersPerLine)
    }
}

/// A History folder of seeded dictations, saved as the apps save them (`Sessions/<id>/session.json`).
enum SeededHistory {
    struct Record: Codable {
        let id: String
        let date: Date
        let status: String
        let rawText: String
        let polishedText: String?
        let duration: Double
        let chunkTexts: [Int: String]
    }

    /// About 2 KB of text: a transcript and its clean-up of about 1,000 characters each, mixed Chinese and English.
    static func texts(_ i: Int) -> (raw: String, cleaned: String) {
        let raw = (0..<12).map { "嗯那个季度预算 budget \(i) 我们下周再讨论 um the release plan part \($0) ok " }.joined()
        let cleaned = (0..<12).map { "季度预算（Budget \(i)）下周再讨论。The release plan, part \($0). " }.joined()
        return (raw, cleaned)
    }

    static func create(_ count: Int) throws -> URL {
        let root = FileManager.default.temporaryDirectory.appendingPathComponent("history-" + UUID().uuidString, isDirectory: true)
        let start = Date(timeIntervalSince1970: 1_797_670_800)
        let names = DateFormatter()
        names.locale = Locale(identifier: "en_US_POSIX")
        names.timeZone = TimeZone(identifier: "UTC")
        names.dateFormat = "yyyyMMdd-HHmmss"
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        encoder.dateEncodingStrategy = .iso8601
        for i in 0..<count {
            let date = start.addingTimeInterval(-17 * 60 * Double(i))
            let id = names.string(from: date) + "-" + String(format: "%04X", i % 10_000)
            let folder = root.appendingPathComponent(id, isDirectory: true)
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            let sample = texts(i)
            let record = Record(id: id, date: date, status: "done", rawText: sample.raw, polishedText: sample.cleaned, duration: 42.5,
                                chunkTexts: [0: sample.raw])
            try encoder.encode(record).write(to: folder.appendingPathComponent("session.json"))
        }
        return root
    }

    static func read(_ folder: URL) -> Record? {
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        guard let data = try? Data(contentsOf: folder.appendingPathComponent("session.json")) else { return nil }
        return try? decoder.decode(Record.self, from: data)
    }
}

enum Performance {
    static let isEnabled = ProcessInfo.processInfo.environment["OPENTYPELESS_PERF"] == "1"

    /// What every budget is multiplied by, from `OPENTYPELESS_PERF_SCALE`: 1 unless that says more (WO-176). CI's Intel
    /// runner measures with 2.5, so that only work that grew several times over fails there.
    static let scale: Double = {
        guard let text = ProcessInfo.processInfo.environment["OPENTYPELESS_PERF_SCALE"], let value = Double(text),
              value.isFinite, value > 1 else { return 1 }
        return value
    }()

    /// Runs `work` a few times and checks the fastest run against `budget` (ms): that's what the code costs, the
    /// slower runs are the machine (other jobs on a shared runner, first-run warm-up).
    static func measure(_ name: String, budget: Double, runs: Int = 3, sourceLocation: SourceLocation = #_sourceLocation,
                        _ work: () -> Void) {
        let best = (0..<runs).map { _ in time(work) }.min()!
        check(name, best, budget: budget, sourceLocation: sourceLocation)
    }

    /// Records a timing (ms) for the summary (`OPENTYPELESS_PERF_REPORT`) and fails the test when it's over `budget` times
    /// `scale`, the limit the summary shows.
    static func check(_ name: String, _ milliseconds: Double, budget: Double, sourceLocation: SourceLocation = #_sourceLocation) {
        let limit = (budget * scale).rounded(.up)
        if let path = ProcessInfo.processInfo.environment["OPENTYPELESS_PERF_REPORT"], !path.isEmpty,
           let file = FileHandle(forWritingAtPath: path) {
            file.seekToEndOfFile()
            file.write(Data(String(format: "%@\t%.3f\t%.0f\n", name, milliseconds, limit).utf8))
            try? file.close()
        }
        #expect(milliseconds <= limit, "\(name): \(String(format: "%.1f", milliseconds)) ms, budget \(Int(limit)) ms",
                sourceLocation: sourceLocation)
    }

    /// Milliseconds `work` takes.
    static func time(_ work: () -> Void) -> Double {
        let start = DispatchTime.now().uptimeNanoseconds
        work()
        return Double(DispatchTime.now().uptimeNanoseconds - start) / 1_000_000
    }

    /// Speech-like audio: a tone that pauses for 0.4 s every 2 s, so the chunker finds a quiet spot to cut at.
    static func speech(minutes: Int) -> [Int16] {
        let count = AudioFormat.sampleCount(forSeconds: Double(minutes * 60))
        let period = AudioFormat.sampleCount(forSeconds: 2), pause = AudioFormat.sampleCount(forSeconds: 0.4)
        return (0..<count).map { i in i % period < pause ? 0 : Int16(8000 * sin(Double(i) * 0.3)) }
    }
}

/// A fake speech-to-text server, copied from TypelessCoreTests' (PipelineTests.swift), which this target can't see: it
/// answers each request with what `handler` returns.
final class MockOpenRouter: URLProtocol {
    nonisolated(unsafe) static var handler: ((URLRequest, Data) -> (Int, Data))?

    override class func canInit(with request: URLRequest) -> Bool { true }
    override class func canonicalRequest(for request: URLRequest) -> URLRequest { request }
    override func stopLoading() {}

    override func startLoading() {
        // URLSession starts loading a request even when it was cancelled first (a dropped speculative tail, say). A server
        // never sees such a request.
        guard task?.state == .running else { return }
        var body = request.httpBody ?? Data()
        if body.isEmpty, let stream = request.httpBodyStream {
            stream.open()
            var buffer = [UInt8](repeating: 0, count: 65536)
            while stream.hasBytesAvailable {
                let n = stream.read(&buffer, maxLength: buffer.count)
                if n <= 0 { break }
                body.append(buffer, count: n)
            }
            stream.close()
        }
        let (status, data) = Self.handler!(request, body)
        let response = HTTPURLResponse(url: request.url!, statusCode: status, httpVersion: nil, headerFields: nil)!
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        client?.urlProtocol(self, didLoad: data)
        client?.urlProtocolDidFinishLoading(self)
    }

    static func session() -> URLSession {
        let config = URLSessionConfiguration.ephemeral
        config.protocolClasses = [MockOpenRouter.self]
        return URLSession(configuration: config)
    }
}

// The XCTest-style shims this file uses, copied from TypelessCoreTests' (CoreTests.swift).
func XCTAssertEqual<T: Equatable>(_ a: T, _ b: T, sourceLocation: SourceLocation = #_sourceLocation) {
    #expect(a == b, sourceLocation: sourceLocation)
}
func XCTAssertTrue(_ v: Bool, sourceLocation: SourceLocation = #_sourceLocation) { #expect(v, sourceLocation: sourceLocation) }
func XCTAssertNil<T>(_ v: T?, sourceLocation: SourceLocation = #_sourceLocation) { #expect(v == nil, sourceLocation: sourceLocation) }
