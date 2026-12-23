import Foundation
import Testing
@testable import TypelessCore

/// WO-205: a mode's answer looked at before it goes in, the same on both platforms (testdata/mode-answer-cases.json).
@Suite struct ModeAnswerCheckTests {
    struct Unwrap: Decodable {
        let name: String
        let answer: String
        let said: String
        let instruction: String
        let wanted: [String]?
        let text: String
    }

    struct Case: Decodable {
        let name: String
        let lang: String
        let instruction: String
        let said: String
        let answer: String
        let fault: String?
        let starred: [String]?
        let given: [String]?
    }

    struct Instruction: Decodable {
        let instruction: String
        let keeps: Bool
    }

    struct File: Decodable {
        let unwrap: [Unwrap]
        let cases: [Case]
        let instructions: [Instruction]
    }

    static func cases() throws -> File {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/mode-answer-cases.json"))
        return try JSONDecoder().decode(File.self, from: data)
    }

    @Test func onlyWhatCertainlyIsntTheTextComesOff() throws {
        for item in try Self.cases().unwrap {
            let examples = (item.wanted ?? []).map { ModeExample(said: "said", wanted: $0) }
            let text = ModeAnswerCheck.unwrapped(item.answer, said: item.said, instruction: item.instruction, examples: examples)
            #expect(text == item.text, "\(item.name)")
            // Taking it off again changes nothing.
            #expect(ModeAnswerCheck.unwrapped(text, said: item.said, instruction: item.instruction, examples: examples) == text)
        }
    }

    @Test func aLikelyFaultIsToldAndARightAnswerPassesUntouched() throws {
        let cases = try Self.cases().cases
        for item in cases {
            let unwrapped = ModeAnswerCheck.unwrapped(item.answer, said: item.said, instruction: item.instruction)
            #expect(unwrapped == item.answer, "\(item.name)")
            let fault = ModeAnswerCheck.fault(item.answer, said: item.said, instruction: item.instruction, starred: item.starred ?? [],
                                              given: item.given ?? [])
            #expect(fault?.rawValue == item.fault, "\(item.name)")
        }
        let four = cases.filter { ["en", "zh", "de", "fr"].contains($0.lang) }
        #expect(four.count >= 60)
        #expect(four.filter { $0.fault == nil }.count * 2 >= four.count)
    }

    @Test func anInstructionThatSumsUpOrTranslatesKeepsItSilent() throws {
        for item in try Self.cases().instructions {
            #expect(ModeAnswerCheck.keepsWhatWasSaid(item.instruction) == item.keeps, "\(item.instruction)")
        }
    }
}
