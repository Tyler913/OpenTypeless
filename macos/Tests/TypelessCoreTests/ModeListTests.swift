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

    struct CopyCase: Decodable {
        let name: String
        let modes: [String]
        let copy: String
        let expected: [String]?
    }

    struct DragCase: Decodable {
        let name: String
        let modes: [String]
        let move: String
        let to: Int
        let expected: [String]
    }

    struct IconCase: Decodable {
        let name: String
        let starter: String?
        let instruction: String
        let icon: String
    }

    struct LineCase: Decodable {
        let name: String
        let instruction: String
        let starter: String?
        let line: String?
    }

    struct File: Decodable {
        let examples: [ExampleCase]
        let freeNames: [NameCase]
        let blank: [BlankCase]
        let moves: [MoveCase]
        let copies: [CopyCase]
        let drags: [DragCase]
        let icons: [IconCase]
        let lines: [LineCase]
    }

    /// "=email": the starter's own instruction, in the language of the run.
    static func instruction(_ text: String) throws -> String {
        guard text.hasPrefix("=") else { return text }
        return try #require(CustomModes.starters.first { $0.id == String(text.dropFirst()) }).instruction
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

    @Test func dragsFollowSharedCases() throws {
        for item in try Self.cases().drags {
            #expect(ModeList.moved(item.move, to: item.to, in: Self.named(item.modes)).map(\.id) == item.expected, "\(item.name)")
        }
    }

    @Test func iconsFollowSharedCases() throws {
        for item in try Self.cases().icons {
            let mode = CustomMode(name: "Mine", instruction: try Self.instruction(item.instruction), starter: item.starter)
            #expect(ModeIcon.of(mode).rawValue == item.icon, "\(item.name)")
        }
        // Every starter has one, and a different one.
        let icons = CustomModes.starters.compactMap { ModeIcon.icon(starter: $0.id) }
        #expect(icons.count == CustomModes.starters.count)
        #expect(Set(icons).count == icons.count)
    }

    @Test func linesFollowSharedCases() throws {
        for item in try Self.cases().lines {
            let mode = CustomMode(name: "Mine", instruction: try Self.instruction(item.instruction))
            let starter = CustomModes.starters.first { $0.id == item.starter }
            #expect(ModeList.line(of: mode) == item.line ?? starter?.line, "\(item.name)")
        }
    }

    /// WO-202: a copy's name and place, and that it has everything the mode has but its ID.
    @Test func copiesFollowSharedCases() throws {
        for item in try Self.cases().copies {
            let modes = item.modes.map {
                CustomMode(id: $0, name: $0, instruction: "Do \($0).", isOn: false, context: .clipboard, model: "a-model",
                           modelProvider: "gemini", examples: [ModeExample(said: "a", wanted: "b")])
            }
            let list = ModeList.duplicating(item.copy, as: "NEW", in: modes)
            #expect(list?.map(\.name) == item.expected, "\(item.name)")
            guard let after = list, let original = modes.first(where: { $0.id == item.copy }) else { continue }
            var copy = try #require(after.first { $0.id == "NEW" }, "\(item.name)")
            #expect(CustomModes.validate(name: copy.name, instruction: copy.instruction, existing: modes) == nil, "\(item.name)")
            copy.id = original.id
            copy.name = original.name
            #expect(copy == original, "\(item.name)")
        }
    }

    /// WO-202: each starter's own line, short enough for one line at the chooser's width in every language.
    @Test func startersHaveALineOfTheirOwn() {
        for language in AppLanguage.supported {
            inLanguage(language) {
                let starters = CustomModes.starters
                for starter in starters {
                    #expect(!starter.line.isEmpty && !starter.line.contains("\n"), "\(language) \(starter.name)")
                    #expect(starter.line.count <= 40, "\(language): \(starter.line)")
                }
                #expect(Set(starters.map(\.line)).count == starters.count, "\(language)")
                #expect(ModeList.examples(starters, beside: []).map(\.line) == starters.map(\.line), "\(language)")
            }
        }
    }
}
