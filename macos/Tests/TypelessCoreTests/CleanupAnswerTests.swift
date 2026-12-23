import Foundation
import Testing
@testable import TypelessCore

/// WO-213: a clean-up's extra line and quotation marks don't land in the text (testdata/cleanup-answer-cases.json). The answers
/// of a provider, a long dictation's parts among them, are in `QualityTests` and `EarlyPolishTests`.
@Suite struct CleanupAnswerTests {
    struct Off: Decodable {
        let name: String
        let answer: String
        let said: String
        let text: String
    }

    struct Stays: Decodable {
        let name: String
        let answer: String
        let said: String
    }

    struct File: Decodable {
        let off: [Off]
        let stays: [Stays]
    }

    static func cases() throws -> File {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/cleanup-answer-cases.json"))
        return try JSONDecoder().decode(File.self, from: data)
    }

    @Test func whatOnlyHandsTheTextOverComesOff() throws {
        for item in try Self.cases().off {
            let text = CleanupAnswer.tidied(item.answer, said: item.said)
            #expect(text == item.text, "\(item.name)")
            // Taking it off again changes nothing.
            #expect(CleanupAnswer.tidied(text, said: item.said) == text, "\(item.name)")
        }
    }

    @Test func whatMayHaveBeenSaidStays() throws {
        let cases = try Self.cases()
        for item in cases.stays {
            #expect(CleanupAnswer.tidied(item.answer, said: item.said) == item.answer, "\(item.name)")
        }
        #expect(cases.stays.count + cases.off.count >= 40)
        #expect(cases.stays.count >= 20)
    }

    /// Any answer of the cases to a speaker who said that very answer goes in whole: no line and no mark is lost.
    @Test func anAnswerThatWasSaidWordForWordStaysWhole() throws {
        let cases = try Self.cases()
        for answer in cases.off.map(\.answer) + cases.stays.map(\.answer) {
            #expect(CleanupAnswer.tidied(answer, said: answer) == answer)
        }
    }
}
