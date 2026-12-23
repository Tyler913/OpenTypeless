import Foundation
import Testing
@testable import TypelessCore

@Suite struct CleanupDiffTests {
    private struct DiffCase: Decodable {
        let name: String
        let raw: String?
        let cleaned: String?
        let repetitions: Int?
        let generate: Generator?
        let segments: [[String]]?
        let segmentCount: Int?
        let checksum: String?
        let removedWords: Int
        let addedWords: Int

        private enum CodingKeys: String, CodingKey {
            case name, raw, cleaned, generate, segments, segmentCount, checksum, removedWords, addedWords
            case repetitions = "repeat"
        }
    }

    /// A case's "generate": texts built instead of given (the fixture's _generateComment).
    private struct Generator: Decodable {
        let seed: UInt32
        let length: Int
        let delete: UInt32
        let replace: UInt32
        let insert: UInt32
    }

    private struct SpokenCase: Decodable {
        let name: String
        let raw: String
        let cleaned: String
        let labels: [String]?
        let spoken: String
    }

    private struct CaseFile: Decodable {
        let cases: [DiffCase]
        let spoken: [SpokenCase]
        let alphabet: String
    }

    /// testdata/cleanup-diff-cases.json, shared with the Windows tests so both apps show the same changes.
    private static func caseFile() throws -> CaseFile {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/cleanup-diff-cases.json"))
        return try JSONDecoder().decode(CaseFile.self, from: data)
    }

    private static func cases() throws -> [DiffCase] {
        try caseFile().cases
    }

    /// testdata/cleanup-diff-cases.json "spoken": the Changes view's accessible label, compared scalar by scalar.
    @Test func spokenSummaries() throws {
        let cases = try Self.caseFile().spoken
        #expect(cases.count >= 8)
        for c in cases {
            let labels = c.labels ?? ["Removed: {0}.", "Added: {0}.", ", "]
            let segments = try #require(CleanupDiff.diff(raw: c.raw, cleaned: c.cleaned), "\(c.name)")
            let spoken = CleanupDiff.spokenSummary(
                segments,
                removed: { labels[0].replacingOccurrences(of: "{0}", with: $0) },
                added: { labels[1].replacingOccurrences(of: "{0}", with: $0) },
                separator: labels[2])
            #expect(Self.scalars(spoken) == Self.scalars(c.spoken), "\(c.name): got \(spoken)")
        }
    }

    @Test func spokenWordsJoinChineseRuns() {
        #expect(CleanupDiff.spokenWords("Um, 那个嗯 so，就是") == ["Um", "那个嗯", "so", "就是"])
        #expect(CleanupDiff.spokenWords("我们 toggle 吧").count == 3)
        #expect(CleanupDiff.spokenWords(" ,. ").isEmpty)
    }

    private static func name(_ kind: CleanupDiff.Kind) -> String {
        switch kind {
        case .same: return "same"
        case .removed: return "removed"
        case .added: return "added"
        }
    }

    /// A string as its scalars, so strings compare as Windows compares them, not by canonical equivalence.
    private static func scalars(_ text: String) -> [UInt32] {
        text.unicodeScalars.map(\.value)
    }

    /// A transcript of `length` picked characters and its clean-up, as the Windows tests build it.
    private static func generate(seed: UInt32, length: Int, delete: UInt32, replace: UInt32, insert: UInt32,
                                 alphabet: String) -> (raw: String, cleaned: String) {
        let letters = Array(alphabet.unicodeScalars)
        var state = seed
        func next() -> UInt32 {
            state = state &* 1_664_525 &+ 1_013_904_223
            return state >> 8
        }
        func pick() -> Unicode.Scalar { letters[Int(next() % UInt32(letters.count))] }
        var raw = String.UnicodeScalarView()
        for _ in 0..<length { raw.append(pick()) }
        var cleaned = String.UnicodeScalarView()
        for letter in raw {
            // Left out below `delete`, replaced below `delete + replace`, kept otherwise.
            let draw = next() % 100
            if draw >= delete { cleaned.append(draw < delete + replace ? pick() : letter) }
            if next() % 100 < insert { cleaned.append(pick()) }
        }
        return (String(raw), String(cleaned))
    }

    /// The texts of a case: given (and repeated), or built from its "generate".
    private static func texts(_ c: DiffCase, alphabet: String) -> (raw: String, cleaned: String) {
        if let g = c.generate {
            return generate(seed: g.seed, length: g.length, delete: g.delete, replace: g.replace, insert: g.insert,
                            alphabet: alphabet)
        }
        return (String(repeating: c.raw ?? "", count: c.repetitions ?? 1),
                String(repeating: c.cleaned ?? "", count: c.repetitions ?? 1))
    }

    /// FNV-1a 64 of the segments, one step per 32-bit value: the kind, each scalar, then 0xFFFFFFFF.
    private static func checksum(_ segments: [CleanupDiff.Segment]) -> String {
        var hash: UInt64 = 0xcbf2_9ce4_8422_2325
        func step(_ value: UInt32) { hash = (hash ^ UInt64(value)) &* 0x100_0000_01b3 }
        for segment in segments {
            switch segment.kind {
            case .same: step(0)
            case .removed: step(1)
            case .added: step(2)
            }
            for scalar in segment.text.unicodeScalars { step(scalar.value) }
            step(0xFFFF_FFFF)
        }
        let hex = String(hash, radix: 16)
        return String(repeating: "0", count: 16 - hex.count) + hex
    }

    private static func counts(_ segments: [CleanupDiff.Segment]) -> [Int] {
        let summary = CleanupDiff.summary(segments)
        return [summary.removedWords, summary.addedWords]
    }

    /// testdata/cleanup-diff-cases.json, compared scalar by scalar.
    @Test func sharedCases() throws {
        let file = try Self.caseFile()
        let cases = file.cases
        #expect(cases.count >= 16)
        for c in cases {
            let (raw, cleaned) = Self.texts(c, alphabet: file.alphabet)
            let segments = CleanupDiff.diff(raw: raw, cleaned: cleaned)
            let actual: [CleanupDiff.Segment]
            if let checksum = c.checksum {
                // A long case: how many segments and their checksum, as the Windows suite finds them.
                actual = try #require(segments, "\(c.name): expected a comparison")
                #expect(actual.count == c.segmentCount, "\(c.name): \(actual.count) segments")
                #expect(Self.checksum(actual) == checksum, "\(c.name): checksum \(Self.checksum(actual))")
            } else if let expected = c.segments {
                actual = try #require(segments, "\(c.name): expected a comparison")
                let actualKeys = actual.map { [Self.scalars(Self.name($0.kind))] + [Self.scalars($0.text)] }
                let expectedKeys = expected.map { $0.map(Self.scalars) }
                #expect(actualKeys == expectedKeys, "\(c.name): got \(actual.map { "\(Self.name($0.kind)):\($0.text)" })")
            } else {
                #expect(segments == nil, "\(c.name): expected too long to compare")
                continue
            }
            #expect(Self.counts(actual) == [c.removedWords, c.addedWords], "\(c.name): \(Self.counts(actual))")
            Self.expectProperties(c.name, raw: raw, cleaned: cleaned, actual)
        }
    }

    /// What isn't removed is the cleaned-up text exactly, what isn't added is the transcript but for whitespace, and the
    /// segments are tidy: none empty, no two neighbours of one kind, no change that is only whitespace.
    private static func expectProperties(_ name: String, raw: String, cleaned: String, _ segments: [CleanupDiff.Segment]) {
        let shown = segments.filter { $0.kind != .removed }.map(\.text).joined()
        #expect(scalars(shown) == scalars(cleaned), "\(name): the cleaned-up text isn't kept: \(shown)")
        let spoken = segments.filter { $0.kind != .added }.map(\.text).joined()
        #expect(withoutWhitespace(spoken) == withoutWhitespace(raw), "\(name): the transcript isn't kept: \(spoken)")
        for (i, segment) in segments.enumerated() {
            #expect(!segment.text.unicodeScalars.isEmpty, "\(name): an empty segment")
            if i > 0 { #expect(segments[i - 1].kind != segment.kind, "\(name): two segments of one kind in a row") }
            if segment.kind != .same {
                let onlyWhitespace = segment.text.unicodeScalars.allSatisfy { $0.properties.isWhitespace }
                #expect(!onlyWhitespace, "\(name): a change of whitespace alone")
            }
        }
    }

    private static func withoutWhitespace(_ text: String) -> [UInt32] {
        text.unicodeScalars.filter { !$0.properties.isWhitespace }.map(\.value)
    }

    @Test func tokensFollowWordsCharactersAndSpaces() {
        func tokens(_ text: String) -> [[UInt32]] { CleanupDiff.tokens(text).map(Self.scalars) }
        func expected(_ list: [String]) -> [[UInt32]] { list.map(Self.scalars) }
        #expect(tokens("don't e-mail it\u{2019}s -x-\n\n")
            == expected(["don't", " ", "e-mail", " ", "it\u{2019}s", " ", "-", "x", "-", "\n\n"]))
        // Chinese characters and kana one by one; Latin words inside Chinese stay whole.
        #expect(tokens("我想加 toggle，ふーん") == expected(["我", "想", "加", " ", "toggle", "，", "ふ", "ー", "ん"]))
        // A decomposed accent stays in its word; an emoji is a token of its own, scalar by scalar.
        #expect(tokens("cafe\u{301} \u{1F44D}\u{1F3FD}") == expected(["cafe\u{301}", " ", "\u{1F44D}", "\u{1F3FD}"]))
        #expect(tokens("3.5%") == expected(["3", ".", "5", "%"]))
        #expect(tokens("").isEmpty)
    }

    @Test func longDictationsAreComparedUpToTheCap() throws {
        // 1,400 tokens a side, all different but the spaces: 1,399 × 1,399 cells, just under the whole table.
        let under = try #require(CleanupDiff.diff(raw: String(repeating: "one two ", count: 350),
                                                  cleaned: String(repeating: "uno dos ", count: 350)))
        #expect(Self.counts(under) == [700, 700])
        // Past the whole table it's compared in parts; past the cap (23,999 × 23,999 cells) it's too long.
        let parts = try #require(CleanupDiff.diff(raw: String(repeating: "one two ", count: 400),
                                                  cleaned: String(repeating: "uno dos ", count: 400)))
        #expect(Self.counts(parts) == [800, 800])
        #expect(CleanupDiff.diff(raw: String(repeating: "one two ", count: 6000), cleaned: String(repeating: "uno dos ", count: 6000)) == nil)
        // A fix in the middle of a very long dictation: the shared start and end aren't in the table.
        let words = Self.longText(3000)
        var fixedWords = words
        fixedWords[1500] = "Typeless"
        let fix = try #require(CleanupDiff.diff(raw: words.joined(separator: " "), cleaned: fixedWords.joined(separator: " ")))
        let changes = fix.filter { $0.kind != .same }
        #expect(changes.map { Self.name($0.kind) } == ["removed", "added"])
        #expect(changes.map(\.text) == [words[1500], "Typeless"])
        #expect(Self.counts(fix) == [1, 1])
    }

    /// Compared in parts (split down to tables of a few cells), the changes are still a longest common subsequence: as
    /// many unchanged tokens as the whole table finds, and the texts kept, for words, spaces, Chinese and punctuation.
    @Test func partsKeepAsMuchAsTheWholeTable() throws {
        let pieces = ["we", "so", "um", "ship", " ", "  ", "\n", "的", "那", "个", "，", "。", ",", ".", "So", "it"]
        var state: UInt32 = 12345
        func next(_ below: Int) -> Int {
            state = state &* 1_664_525 &+ 1_013_904_223
            return Int((state >> 8) % UInt32(below))
        }
        func text(_ count: Int) -> String { (0..<count).map { _ in pieces[next(pieces.count)] }.joined() }
        func kept(_ segments: [CleanupDiff.Segment]) -> Int {
            segments.filter { $0.kind == .same }.map { CleanupDiff.tokens($0.text).count }.reduce(0, +)
        }
        func keys(_ segments: [CleanupDiff.Segment]) -> [[UInt32]] {
            segments.map { Self.scalars(Self.name($0.kind) + ":" + $0.text) }
        }
        for round in 0..<300 {
            let raw = text(next(60))
            let cleaned = next(3) == 0
                ? text(next(60))
                : raw.unicodeScalars.map { next(5) == 0 ? pieces[next(pieces.count)] : String($0) }.joined()
            let whole = try #require(CleanupDiff.diff(raw: raw, cleaned: cleaned, ignoringCase: false, tableCells: .max))
            for tableCells in [0, 1, 7, 40] {
                let split = try #require(CleanupDiff.diff(raw: raw, cleaned: cleaned, ignoringCase: false, tableCells: tableCells))
                #expect(kept(split) == kept(whole), "round \(round), tables of \(tableCells)")
                Self.expectProperties("round \(round), tables of \(tableCells)", raw: raw, cleaned: cleaned, split)
            }
            // Within the whole table the comparison is the whole table's, as it always was.
            #expect(keys(try #require(CleanupDiff.diff(raw: raw, cleaned: cleaned))) == keys(whole))
        }
    }

    @Test func summaryLeavesOutCapitalsAndAccentEncoding() throws {
        typealias S = CleanupDiff.Segment
        #expect(Self.counts([S(.removed, "hello"), S(.added, "Hello")]) == [0, 0])
        #expect(Self.counts([S(.removed, "Cafe\u{301}"), S(.added, "caf\u{E9}")]) == [0, 0])
        // Only within one change: a word removed here and added further on is two changes.
        #expect(Self.counts([S(.removed, "so"), S(.same, " we "), S(.added, "So")]) == [1, 1])
        #expect(Self.counts([S(.removed, "um see"), S(.added, "See you")]) == [1, 1])
        #expect(Self.counts([S(.removed, "那个嗯")]) == [3, 0])
        #expect(Self.counts([]) == [0, 0])
        #expect(!CleanupDiff.hasChanges(try #require(CleanupDiff.diff(raw: "red , green", cleaned: "red, green"))))
        #expect(CleanupDiff.hasChanges(try #require(CleanupDiff.diff(raw: "hello", cleaned: "Hello"))))
    }

    /// A strike covers the words, not the spaces round them (round 13a: "~~um so ~~I").
    @Test func strikePartsLeaveTheEdgeSpacesUnstruck() throws {
        func parts(_ text: String) -> [String] {
            let p = CleanupDiff.strikeParts(text)
            return [p.lead, p.body, p.trail]
        }
        #expect(parts("um so ") == ["", "um so", " "])
        #expect(parts(" , uh,") == [" ", ", uh,", ""])
        #expect(parts("\n嗯  ") == ["\n", "嗯", "  "])
        #expect(parts("like") == ["", "like", ""])
        #expect(parts(" ") == [" ", "", ""])
        #expect(parts("") == ["", "", ""])
        let segments = try #require(CleanupDiff.diff(raw: "um so I think we should, uh, ship it Friday",
                                                     cleaned: "So I think we should ship it Friday.", ignoringCase: true))
        for segment in segments { #expect(parts(segment.text).joined() == segment.text) }
    }

    /// The strength samples: "so" → "So" is the same word, shown with the cleaned-up capital, not a strike and a re-add.
    @Test func ignoringCaseKeepsACapitalisedWord() throws {
        let segments = try #require(CleanupDiff.diff(raw: "um so I think we should, uh, ship it Friday",
                                                     cleaned: "So I think we should ship it Friday.", ignoringCase: true))
        let pairs = segments.map { "\(Self.name($0.kind)):\($0.text)" }
        #expect(pairs == ["removed:um ", "same:So I think we should", "removed:,", "same: ", "removed:uh, ", "same:ship it Friday",
                          "added:."])
        let german = try #require(CleanupDiff.diff(raw: "ähm, also ich denke, wir sollten, äh, Freitag releasen",
                                                   cleaned: "Ich denke, wir sollten Freitag releasen.", ignoringCase: true))
        #expect(german.first.map { "\(Self.name($0.kind)):\($0.text)" } == "removed:ähm, also ")
        #expect(german.dropFirst().first?.text.hasPrefix("Ich denke") == true)
        // Without it a capital is a change, as History shows it.
        #expect(CleanupDiff.diff(raw: "so we", cleaned: "So we")?.first?.kind == .removed)
    }

    /// WO-180: what was said with the dropped words struck, for Style's Before line (shared with the Windows tests).
    @Test func struckRunsFollowSharedCases() throws {
        let folder = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: folder.appendingPathComponent("testdata/cleanup-diff-cases.json"))
        let root = try #require(try JSONSerialization.jsonObject(with: data) as? [String: Any])
        let cases = try #require(root["struck"] as? [[String: Any]])
        #expect(cases.count >= 5)
        for c in cases {
            let raw = try #require(c["raw"] as? String)
            let cleaned = try #require(c["cleaned"] as? String)
            let expected = try #require(c["runs"] as? [[Any]]).map { ($0[0] as? String ?? "", $0[1] as? Bool ?? false) }
            let actual = CleanupDiff.struckRuns(raw: raw, cleaned: cleaned)
            #expect(actual.map(\.text) == expected.map(\.0), "\(raw)")
            #expect(actual.map(\.isStruck) == expected.map(\.1), "\(raw)")
            #expect(actual.map(\.text).joined() == raw)
        }
    }

    /// The same words in a different order each time, like dictation, not a repeating pattern.
    private static func longText(_ count: Int) -> [String] {
        let words = ["the", "quick", "brown", "fox", "jumps", "over", "a", "lazy", "dog", "while", "we", "talk",
                     "about", "shipping", "the", "next", "release", "on", "time"]
        return (0..<count).map { words[($0 * 7 + $0 / 3) % words.count] }
    }

    /// History compares a dictation off the main thread when it's selected. Two 1,500-word texts with 10 % of the words
    /// changed: in one passage, and spread through the whole text (past the whole table, so compared in parts); the
    /// most the whole table takes, two 700-word texts with every tenth word changed (about 1,960,000 cells); and two
    /// 10,000-character Chinese texts that differ throughout (100,000,000 cells, in parts). The same budgets as the
    /// Windows suite; run with `scripts/perf.sh`.
    @Test(.enabled(if: Performance.isEnabled)) func comparingLongDictations() throws {
        let words = Self.longText(1500)
        var passage = words
        for i in 700..<850 { passage[i] = "changed\(i)" }
        var result: [CleanupDiff.Segment]?
        Performance.measure("What clean-up changed: 1,500 words, 10 % changed in one passage", budget: 150) {
            result = CleanupDiff.diff(raw: words.joined(separator: " "), cleaned: passage.joined(separator: " "))
        }
        #expect(result != nil)

        var spread = words
        for i in stride(from: 0, to: spread.count, by: 10) { spread[i] = "changed\(i)" }
        result = nil
        Performance.measure("What clean-up changed: 1,500 words, 10 % changed throughout", budget: 150) {
            result = CleanupDiff.diff(raw: words.joined(separator: " "), cleaned: spread.joined(separator: " "))
        }
        let spreadResult = try #require(result)
        #expect(Self.counts(spreadResult) == [150, 150])

        let short1 = Self.longText(700)
        var short2 = short1
        for i in stride(from: 0, to: short2.count, by: 10) { short2[i] = "changed\(i)" }
        Performance.measure("What clean-up changed: 700 words, 10 % changed throughout (the whole table)", budget: 150) {
            result = CleanupDiff.diff(raw: short1.joined(separator: " "), cleaned: short2.joined(separator: " "))
        }
        let capped = try #require(result)
        #expect(Self.counts(capped) == [70, 70])

        let alphabet = try Self.caseFile().alphabet
        let (raw, cleaned) = Self.generate(seed: 10, length: 10_000, delete: 0, replace: 100, insert: 0, alphabet: alphabet)
        Performance.measure("What clean-up changed: 10,000 Chinese characters, different throughout", budget: 1000) {
            result = CleanupDiff.diff(raw: raw, cleaned: cleaned)
        }
        #expect(result != nil)
    }
}

/// The part of TypelessCorePerfTests' `Performance` (PerformanceTests.swift) that `comparingLongDictations` uses, copied
/// when that file moved to its own target (WO-117): it runs, and is skipped, exactly as before.
enum Performance {
    static let isEnabled = ProcessInfo.processInfo.environment["OPENTYPELESS_PERF"] == "1"

    /// Runs `work` a few times and checks the fastest run against `budget` (ms).
    static func measure(_ name: String, budget: Double, runs: Int = 3, sourceLocation: SourceLocation = #_sourceLocation,
                        _ work: () -> Void) {
        let best = (0..<runs).map { _ in time(work) }.min()!
        check(name, best, budget: budget, sourceLocation: sourceLocation)
    }

    /// Records a timing (ms) for the summary (`OPENTYPELESS_PERF_REPORT`) and fails the test when it's over budget.
    static func check(_ name: String, _ milliseconds: Double, budget: Double, sourceLocation: SourceLocation = #_sourceLocation) {
        if let path = ProcessInfo.processInfo.environment["OPENTYPELESS_PERF_REPORT"], !path.isEmpty,
           let file = FileHandle(forWritingAtPath: path) {
            file.seekToEndOfFile()
            file.write(Data(String(format: "%@\t%.3f\t%.0f\n", name, milliseconds, budget).utf8))
            try? file.close()
        }
        #expect(milliseconds <= budget, "\(name): \(String(format: "%.1f", milliseconds)) ms, budget \(Int(budget)) ms",
                sourceLocation: sourceLocation)
    }

    /// Milliseconds `work` takes.
    static func time(_ work: () -> Void) -> Double {
        let start = DispatchTime.now().uptimeNanoseconds
        work()
        return Double(DispatchTime.now().uptimeNanoseconds - start) / 1_000_000
    }
}
