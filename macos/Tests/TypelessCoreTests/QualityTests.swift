import Foundation
import Testing
@testable import TypelessCore

/// A provider that streams the pieces it was given, an event each (`QualityTests`, whose one test is alone with it).
final class QualityServer: URLProtocol {
    nonisolated(unsafe) private static var events: [Data] = []
    private static let lock = NSLock()

    override class func canInit(with request: URLRequest) -> Bool { true }
    override class func canonicalRequest(for request: URLRequest) -> URLRequest { request }
    override func stopLoading() {}

    override func startLoading() {
        let events = Self.lock.withLock { Self.events }
        let response = HTTPURLResponse(url: request.url!, statusCode: 200, httpVersion: nil,
                                       headerFields: ["Content-Type": "text/event-stream"])!
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        for event in events { client?.urlProtocol(self, didLoad: event) }
        client?.urlProtocolDidFinishLoading(self)
    }

    static func route(_ pieces: [String], cut: Bool, options: PolishOptions) throws -> PolishRoute {
        var data: [Data] = []
        for piece in pieces {
            let event: [String: Any] = ["choices": [["delta": ["content": piece]]]]
            data.append(Data("data: ".utf8) + (try JSONSerialization.data(withJSONObject: event)) + Data("\n\n".utf8))
        }
        let reason = cut ? "length" : "stop"
        data.append(Data("data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"\(reason)\"}]}\n\ndata: [DONE]\n\n".utf8))
        let made = data
        lock.withLock { events = made }
        let config = URLSessionConfiguration.ephemeral
        config.protocolClasses = [QualityServer.self]
        let client = APIClient(endpoint: .openRouter(apiKey: "fake"), session: URLSession(configuration: config))
        return PolishRoute(client: client, options: options)
    }
}

/// WO-206: quality as a number that needs no key. testdata/quality/<language>.json holds made-up recordings: what the speech
/// model answered part by part, what the clean-up or a mode answered as it streams, and what should reach the text. They go
/// through the app's own steps, as a dictation does, and each language gets a score: how many come out exactly right, and how
/// many edits a thousand characters the texts are off. The Windows app's tests run the same files (`QualityTests`), and both
/// have to come to testdata/quality/baseline.json, which that side writes again after a change for the better:
/// `QUALITY_RENEW=1 dotnet test windows/tests/TypelessCore.Tests --filter QualityTests`.
struct QualityTests {
    static let languages = ["en", "zh", "ja", "ko", "es", "pt", "ru", "fr", "de"]

    struct Mode: Decodable {
        let instruction: String
        let answer: [String]
    }

    struct Recording: Decodable {
        let name: String
        let parts: [String]
        /// What should reach the text.
        let text: String
        let cleanup: [String]?
        /// The clean-up's answer was cut off by its limit.
        let cut: Bool?
        let mode: Mode?
        let vocabulary: [String]?
        let starred: [String]?
        let snippets: [String: String]?
        /// The text around the cursor; without it nothing is fitted to it.
        let before: String?
        let after: String?
        /// The words a dictionary knows, for that.
        let common: [String]?
        /// What the notice should say of a mode's answer.
        let fault: String?
    }

    struct Recordings: Decodable { let recordings: [Recording] }

    struct Outcome: Decodable, Equatable {
        var right = 0
        var of = 0
        var distance = 0
    }

    struct Baseline: Decodable, Equatable {
        let all: Outcome
        let languages: [String: Outcome]
        let wrong: [String]
    }

    struct Score {
        var right = 0
        var of = 0
        var edits = 0
        var length = 0

        mutating func add(_ other: Score) {
            right += other.right
            of += other.of
            edits += other.edits
            length += other.length
        }

        /// With its edits a thousand characters of the texts there should be.
        var result: Outcome { Outcome(right: right, of: of, distance: length == 0 ? 0 : edits * 1000 / length) }
        func row(_ name: String) -> String { "| \(name) | \(right) of \(of) | \(result.distance) |\n" }
    }

    static func read<T: Decodable>(_ name: String, as type: T.Type) throws -> T {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        return try JSONDecoder().decode(type, from: Data(contentsOf: root.appendingPathComponent("testdata/quality/\(name).json")))
    }

    /// The steps between the speech model and the text, in the order `SessionController.polishAndDeliver` has them.
    static func steps(_ recording: Recording) async throws -> (text: String, fault: ModeFault?) {
        let vocabulary = recording.vocabulary ?? []
        let layout = SpokenLayout.layout(TranscriptJoiner.join(recording.parts), enabled: true)
        let terms = vocabulary.map { VocabularyEntry($0).term }
        var text = layout.body
        var fault: ModeFault?
        if let mode = recording.mode {
            var options = PolishOptions(model: "fake", vocabulary: terms)
            options.customInstruction = mode.instruction
            let result = try await CustomModes.run(transcript: layout.body,
                                                   primary: QualityServer.route(mode.answer, cut: false, options: options),
                                                   backup: nil, starred: recording.starred ?? [])
            if result.fallbacks.isEmpty {
                text = result.text
                fault = result.fault
            }
        } else if let cleanup = recording.cleanup {
            let options = PolishOptions(model: "fake", vocabulary: terms, dictatedLineBreaks: layout.dictatedBreaks)
            let result = try await SegmentedPolish.run(transcript: layout.body,
                                                       primary: QualityServer.route(cleanup, cut: recording.cut ?? false, options: options),
                                                       backup: nil)
            if result.fallbacks.count < result.parts.count { text = result.text }
        }
        text = VocabularyEntry.replace(text, pairs: VocabularyEntry.pairs(vocabulary)).text
        let snippets = (recording.snippets ?? [:]).map { Snippet(trigger: $0.key, expansion: $0.value) }
        text = layout.around(SnippetExpander.expand(text, with: snippets))
        let common = Set(recording.common ?? [])
        text = InsertionJoiner.fit(text, before: recording.before, after: recording.after, vocabulary: terms,
                                   isCommonWord: { common.contains($0) }).text
        return (text, fault)
    }

    /// How many characters have to be changed, added or taken out to make one text the other.
    static func edits(_ from: String, _ to: String) -> Int {
        let x = Array(from.unicodeScalars), y = Array(to.unicodeScalars)
        var row = Array(0...y.count)
        for (i, a) in x.enumerated() {
            var diagonal = row[0]
            row[0] = i + 1
            for (j, b) in y.enumerated() {
                let above = row[j + 1]
                row[j + 1] = min(min(above, row[j]) + 1, diagonal + (a == b ? 0 : 1))
                diagonal = above
            }
        }
        return row[y.count]
    }

    /// Scalar by scalar, as Windows compares: `==` takes two compositions of a letter for one.
    static func isSame(_ a: String, _ b: String) -> Bool { a.unicodeScalars.elementsEqual(b.unicodeScalars) }

    @Test func itIsWhatTheBaselineSays() async throws {
        var all = Score()
        var found: [String: Outcome] = [:]
        var wrong: [String] = []
        var details = ""
        var table = "### Quality of the made-up recordings\n\n| | Exactly right | Edits a thousand characters |\n|---|---|---|\n"
        for language in Self.languages {
            var score = Score()
            for recording in try Self.read(language, as: Recordings.self).recordings {
                let (text, fault) = try await Self.steps(recording)
                let isRight = Self.isSame(text, recording.text) && fault?.rawValue == recording.fault
                score.add(Score(right: isRight ? 1 : 0, of: 1, edits: Self.edits(text, recording.text),
                                length: recording.text.unicodeScalars.count))
                if isRight { continue }
                wrong.append("\(language): \(recording.name)")
                details += "\(language): \(recording.name): got \(text.debugDescription) (\(fault?.rawValue ?? "no fault"))\n"
            }
            found[language] = score.result
            table += score.row(language)
            all.add(score)
        }
        table += all.row("**all**")
        if let path = ProcessInfo.processInfo.environment["GITHUB_STEP_SUMMARY"], let summary = FileHandle(forWritingAtPath: path) {
            defer { try? summary.close() }
            try summary.seekToEnd()
            try summary.write(contentsOf: Data((table + "\n").utf8))
        }
        let baseline = try Self.read("baseline", as: Baseline.self)
        #expect(baseline == Baseline(all: all.result, languages: found, wrong: wrong),
                "The quality changed. When it's for the better, renew testdata/quality/baseline.json (see QualityTests).\n\(table)\n\(details)")
    }
}
