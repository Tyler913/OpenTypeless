import Foundation
import Testing
@testable import TypelessCore

/// WO-60: vocabulary entries and their "heard → written" pairs, on testdata/vocabulary-entry-cases.json (shared with
/// Windows).
@Suite struct VocabularyEntryTests {
    private struct Pair: Decodable {
        let heard: String
        let written: String
    }

    private struct ParseCase: Decodable {
        let text: String
        let heard: String?
        let term: String
        let stored: String
    }

    private struct ReplaceCase: Decodable {
        let id: String
        let pairs: [Pair]?
        let text: String
        let expected: String
        let count: Int
    }

    private struct ProposalCase: Decodable {
        let heard: String
        let term: String
        let pair: Bool
    }

    private struct Proposals: Decodable {
        let commonWords: [String]
        let cases: [ProposalCase]
    }

    private struct CaseFile: Decodable {
        let pairs: [Pair]
        let parse: [ParseCase]
        let replace: [ReplaceCase]
        let proposals: Proposals
    }

    private static func fixture() throws -> CaseFile {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/vocabulary-entry-cases.json"))
        return try JSONDecoder().decode(CaseFile.self, from: data)
    }

    private static func corrections(_ pairs: [Pair]) -> [Correction] {
        pairs.map { Correction(heard: $0.heard, corrected: $0.written) }
    }

    @Test func parsesSharedCases() throws {
        for c in try Self.fixture().parse {
            let entry = VocabularyEntry(c.text)
            #expect(entry.heard == c.heard, "\(c.text)")
            #expect(entry.term == c.term, "\(c.text)")
            #expect(entry.text == c.stored, "\(c.text)")
            #expect(VocabularyEntry.normalized(c.text) == c.stored, "\(c.text)")
        }
    }

    /// Compared scalar by scalar, as Windows compares strings.
    @Test func replacesSharedCases() throws {
        let file = try Self.fixture()
        #expect(file.replace.count >= 20)
        for c in file.replace {
            let result = VocabularyEntry.replace(c.text, pairs: Self.corrections(c.pairs ?? file.pairs))
            #expect(Array(result.text.unicodeScalars) == Array(c.expected.unicodeScalars), "\(c.id): \(result.text)")
            #expect(result.count == c.count, "\(c.id): \(result.count) changes")
        }
    }

    /// The hints get the written side; the pairs come out in order; a plain term is no pair.
    @Test func termsAndPairsOfAVocabulary() {
        let entries = ["Claude", "TypeList → Typeless", "克劳德 -> Claude", "张三"]
        #expect(VocabularyEntry.terms(entries) == ["Claude", "Typeless", "Claude", "张三"])
        #expect(VocabularyEntry.pairs(entries) == [Correction(heard: "TypeList", corrected: "Typeless"),
                                                   Correction(heard: "克劳德", corrected: "Claude")])
        #expect(VocabularyEntry.pairs(["Claude", "OpenRouter"]).isEmpty)
    }

    /// Snippets still take the full stop after a trigger said alone; pairs don't (the shared engine's two modes).
    @Test func snippetsKeepTheirOwnPunctuationRules() {
        #expect(SnippetExpander.expand("TypeList.", with: [Snippet(trigger: "TypeList", expansion: "Typeless")]) == "Typeless")
        #expect(VocabularyEntry.replace("TypeList.", pairs: [Correction(heard: "TypeList", corrected: "Typeless")]).text == "Typeless.")
    }

    /// Which learned misheard forms Vocabulary offers to turn into a pair.
    @Test func proposesSharedCases() throws {
        let proposals = try Self.fixture().proposals
        let common = Set(proposals.commonWords)
        for c in proposals.cases {
            let pair = CorrectionLearner.proposedPair(heard: c.heard, term: c.term, isCommonWord: { common.contains($0) })
            #expect((pair != nil) == c.pair, "\(c.heard) → \(c.term)")
            if let pair {
                #expect(pair == Correction(heard: c.heard.trimmingCharacters(in: .whitespacesAndNewlines),
                                           corrected: c.term.trimmingCharacters(in: .whitespacesAndNewlines)))
            }
        }
    }
}
