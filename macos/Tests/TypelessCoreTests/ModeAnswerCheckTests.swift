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
        let missing: String?
    }

    struct Note: Decodable {
        let missing: String
        let short: String
    }

    struct Instruction: Decodable {
        let instruction: String
        let keeps: Bool
    }

    struct File: Decodable {
        let unwrap: [Unwrap]
        let cases: [Case]
        let instructions: [Instruction]
        let notes: [Note]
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
            let found = ModeAnswerCheck.find(item.answer, said: item.said, instruction: item.instruction, starred: item.starred ?? [],
                                             given: item.given ?? [])
            #expect(found?.fault.rawValue == item.fault, "\(item.name)")
            // What's missing is named as it was said or starred (WO-219).
            if let missing = item.missing { #expect(found?.missing == missing, "\(item.name)") }
            let isNamed = found?.fault == .number || found?.fault == .word
            #expect(isNamed == (found?.missing != nil), "\(item.name)")
        }
        let four = cases.filter { ["en", "zh", "de", "fr"].contains($0.lang) }
        #expect(four.count >= 60)
        #expect(four.filter { $0.fault == nil }.count * 2 >= four.count)
    }

    /// WO-219: the note names the number or the word, a long one cut in its middle.
    @Test func theNoteNamesWhatsMissing() throws {
        for item in try Self.cases().notes {
            #expect(ModeAnswerCheck.short(item.missing) == item.short)
            #expect(ModeFault.number.note(missing: item.missing).contains(item.short))
        }
        #expect(ModeFinding(.word, missing: "Mira").note.contains("Mira"))
        // An entry from before has no name, and the other faults have none.
        #expect(ModeFault.number.note(missing: nil) == ModeFault.number.note)
        #expect(ModeFault.refusal.note(missing: "45") == ModeFault.refusal.note)
    }

    @Test func anInstructionThatSumsUpOrTranslatesKeepsItSilent() throws {
        for item in try Self.cases().instructions {
            #expect(ModeAnswerCheck.keepsWhatWasSaid(item.instruction) == item.keeps, "\(item.instruction)")
        }
    }
}
