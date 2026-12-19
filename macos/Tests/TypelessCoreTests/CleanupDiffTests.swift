import Foundation
import Testing
@testable import TypelessCore

@Suite struct CleanupDiffTests {
    private struct DiffCase: Decodable {
        let name: String
        let raw: String
        let cleaned: String
        let repetitions: Int?
        let segments: [[String]]?
        let removedWords: Int
        let addedWords: Int

        private enum CodingKeys: String, CodingKey {
            case name, raw, cleaned, segments, removedWords, addedWords
            case repetitions = "repeat"
        }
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

    private static func counts(_ segments: [CleanupDiff.Segment]) -> [Int] {
        let summary = CleanupDiff.summary(segments)
        return [summary.removedWords, summary.addedWords]
    }

    /// testdata/cleanup-diff-cases.json, compared scalar by scalar.
    @Test func sharedCases() throws {
        let cases = try Self.cases()
        #expect(cases.count >= 16)
        for c in cases {
            let raw = String(repeating: c.raw, count: c.repetitions ?? 1)
            let cleaned = String(repeating: c.cleaned, count: c.repetitions ?? 1)
            let segments = CleanupDiff.diff(raw: raw, cleaned: cleaned)
            guard let expected = c.segments else {
                #expect(segments == nil, "\(c.name): expected too long to compare")
                continue
            }
            let actual = try #require(segments, "\(c.name): expected a comparison")
            let actualKeys = actual.map { [Self.scalars(Self.name($0.kind))] + [Self.scalars($0.text)] }
            let expectedKeys = expected.map { $0.map(Self.scalars) }
            #expect(actualKeys == expectedKeys, "\(c.name): got \(actual.map { "\(Self.name($0.kind)):\($0.text)" })")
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
        // 1,400 tokens a side, all different but the spaces: 1,399 × 1,399 cells, just under the cap.
        let under = try #require(CleanupDiff.diff(raw: String(repeating: "one two ", count: 350),
                                                  cleaned: String(repeating: "uno dos ", count: 350)))
        #expect(Self.counts(under) == [700, 700])
        #expect(CleanupDiff.diff(raw: String(repeating: "one two ", count: 400), cleaned: String(repeating: "uno dos ", count: 400)) == nil)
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

    /// The same words in a different order each time, like dictation, not a repeating pattern.
    private static func longText(_ count: Int) -> [String] {
        let words = ["the", "quick", "brown", "fox", "jumps", "over", "a", "lazy", "dog", "while", "we", "talk",
                     "about", "shipping", "the", "next", "release", "on", "time"]
        return (0..<count).map { words[($0 * 7 + $0 / 3) % words.count] }
    }

    /// History compares a dictation off the main thread when it's selected. Two 1,500-word texts with 10 % of the words
    /// changed: in one passage (compared), and spread through the whole text (over the cap, so the answer is "too long",
    /// found without building the table); and the most the cap lets through, two 700-word texts with every tenth word
    /// changed (about 1,960,000 cells). The same budgets as the Windows suite; run with `scripts/perf.sh`.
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
        result = []
        Performance.measure("What clean-up changed: 1,500 words, 10 % changed throughout", budget: 150) {
            result = CleanupDiff.diff(raw: words.joined(separator: " "), cleaned: spread.joined(separator: " "))
        }
        #expect(result == nil)

        let short1 = Self.longText(700)
        var short2 = short1
        for i in stride(from: 0, to: short2.count, by: 10) { short2[i] = "changed\(i)" }
        Performance.measure("What clean-up changed: 700 words, 10 % changed throughout (the cap)", budget: 150) {
            result = CleanupDiff.diff(raw: short1.joined(separator: " "), cleaned: short2.joined(separator: " "))
        }
        let capped = try #require(result)
        #expect(Self.counts(capped) == [70, 70])
    }
}
