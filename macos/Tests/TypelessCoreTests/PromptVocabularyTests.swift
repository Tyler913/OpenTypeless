import Foundation
import Testing
@testable import TypelessCore

/// WO-87: a long vocabulary is cut to the terms a transcript needs before it goes in the clean-up's prompt
/// (testdata/vocabulary-prompt-cases.json, shared with the Windows tests).
@Suite struct PromptVocabularyTests {
    private struct Misheard: Decodable { let heard: String; let corrected: String }

    private struct Case: Decodable {
        let id: String
        let before: Int
        let terms: [String]
        let after: Int
        let transcript: String
        var misheard: [Misheard]?
        var unchanged: Bool?
        var count: Int?
        var includes: [String]?
        var excludes: [String]?
        var first: [String]?

        var vocabulary: [String] {
            let fillers = { (range: ClosedRange<Int>) in range.map { String(format: "Filler%04d", $0) } }
            return (before > 0 ? fillers(1...before) : []) + terms
                + (after > 0 ? fillers((before + 1)...(before + after)) : [])
        }
    }

    private struct CaseFile: Decodable {
        let max: Int
        let cases: [Case]
    }

    private func load() throws -> CaseFile {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/vocabulary-prompt-cases.json"))
        return try JSONDecoder().decode(CaseFile.self, from: data)
    }

    @Test func picksFollowSharedCases() throws {
        let file = try load()
        #expect(file.max == VocabularyHints.maxPromptVocabulary)
        #expect(file.cases.count >= 10)
        for c in file.cases {
            let misheard = (c.misheard ?? []).map { Correction(heard: $0.heard, corrected: $0.corrected) }
            let picked = VocabularyHints.forPrompt(c.vocabulary, transcript: c.transcript, misheard: misheard)
            if c.unchanged == true {
                #expect(picked == c.vocabulary, "\(c.id)")
                continue
            }
            #expect(picked.count == c.count, "\(c.id)")
            for term in c.includes ?? [] { #expect(picked.contains(term), "\(c.id): \(term)") }
            for term in c.excludes ?? [] { #expect(!picked.contains(term), "\(c.id): \(term)") }
            if let first = c.first { #expect(Array(picked.prefix(first.count)) == first, "\(c.id)") }
            // Kept in the list's own order.
            let positions = picked.compactMap { c.vocabulary.firstIndex(of: $0) }
            #expect(positions == positions.sorted(), "\(c.id)")
        }
    }

    /// The prompt itself: a short list goes in whole, byte for byte as before, and a long one only as picked, unless the
    /// eval asks for all of it.
    @Test func thePromptListsThePickedTerms() {
        let long = (1...400).map { String(format: "Filler%04d", $0) } + ["OpenRouter"]
        var options = PolishOptions(model: "m", vocabulary: long)
        let picked = APIClient.polishMessages(transcript: "send it through open router", options: options)[0]
        #expect(picked.contains("OpenRouter"))
        #expect(!picked.contains("Filler0001"))
        #expect(picked.contains("Filler0400"))
        options.fullVocabulary = true
        #expect(APIClient.polishMessages(transcript: "send it through open router", options: options)[0].contains("Filler0001"))
        var short = PolishOptions(model: "m", vocabulary: (1...150).map { String(format: "Filler%04d", $0) })
        let picked150 = APIClient.polishMessages(transcript: "hi", options: short)
        short.fullVocabulary = true
        #expect(picked150 == APIClient.polishMessages(transcript: "hi", options: short))
    }

    /// A question's selection counts as what was said.
    @Test func aQuestionsSelectionCounts() {
        let long = ["Zettelkasten"] + (1...400).map { String(format: "Filler%04d", $0) }
        var options = PolishOptions(model: "m", vocabulary: long, ask: true)
        options.selection = "My Zettelkasten has 300 notes."
        #expect(APIClient.polishMessages(transcript: "what is this?", options: options)[0].contains("Zettelkasten"))
    }
}
