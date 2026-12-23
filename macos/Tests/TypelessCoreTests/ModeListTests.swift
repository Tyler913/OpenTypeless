import Foundation
import Testing
@testable import TypelessCore

/// WO-188: the speaker's modes as a list, the same on both platforms (testdata/mode-list-cases.json).
@Suite struct ModeListTests {
    struct ExampleCase: Decodable {
        let name: String
        let starters: [String]
        let modes: [String]
        let added: [String]
    }

    struct NameCase: Decodable {
        let name: String
        let wanted: String
        let modes: [String]
        let expected: String
    }

    struct BlankCase: Decodable {
        let name: String
        let instruction: String
        let kept: Bool
    }

    struct MoveCase: Decodable {
        let name: String
        let modes: [String]
        let move: String
        let by: Int
        let moved: Bool
        let expected: [String]
    }

    struct File: Decodable {
        let examples: [ExampleCase]
        let freeNames: [NameCase]
        let blank: [BlankCase]
        let moves: [MoveCase]
    }

    static func cases() throws -> File {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/mode-list-cases.json"))
        return try JSONDecoder().decode(File.self, from: data)
    }

    static func named(_ names: [String]) -> [CustomMode] {
        names.map { CustomMode(id: $0, name: $0, instruction: "Do it.") }
    }

    @Test func examplesFollowSharedCases() throws {
        for item in try Self.cases().examples {
            let starters = item.starters.map { CustomModes.Starter(name: $0, instruction: "Do \($0)") }
            let examples = ModeList.examples(starters, beside: Self.named(item.modes))
            #expect(examples.map(\.name) == item.starters, "\(item.name)")
            #expect(examples.map(\.instruction) == starters.map(\.instruction), "\(item.name)")
            #expect(examples.filter(\.isAdded).map(\.name) == item.added, "\(item.name)")
        }
    }

    @Test func freeNamesFollowSharedCases() throws {
        for item in try Self.cases().freeNames {
            let modes = Self.named(item.modes)
            let name = ModeList.freeName(item.wanted, beside: modes)
            #expect(name == item.expected, "\(item.name)")
            #expect(CustomModes.validate(name: name, instruction: "Do it.", existing: modes) == nil, "\(item.name)")
        }
        // Every example's name, twice over, in the language of the run.
        for starter in CustomModes.starters {
            let taken = [CustomMode(name: starter.name, instruction: starter.instruction)]
            let name = ModeList.freeName(starter.name, beside: taken)
            #expect(CustomModes.validate(name: name, instruction: starter.instruction, existing: taken) == nil, "\(starter.name)")
        }
    }

    @Test func blankModesFollowSharedCases() throws {
        for item in try Self.cases().blank {
            let instruction = item.instruction == "LONG" ? String(repeating: "x", count: CustomModes.instructionLimit + 1) : item.instruction
            #expect(ModeList.keepsBlank(instruction: instruction) == item.kept, "\(item.name)")
        }
    }

    @Test func movesFollowSharedCases() throws {
        for item in try Self.cases().moves {
            let modes = Self.named(item.modes)
            #expect(ModeList.canMove(item.move, by: item.by, in: modes) == item.moved, "\(item.name)")
            #expect(ModeList.moved(item.move, by: item.by, in: modes).map(\.id) == item.expected, "\(item.name)")
        }
    }
}
