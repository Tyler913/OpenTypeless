import Foundation
import Testing
@testable import TypelessCore

/// WO-201: the sample at the top of a mode's page, the same on both platforms (testdata/mode-sample-cases.json).
@Suite struct ModeSampleTests {
    struct TranslationCase: Decodable {
        let name: String
        let target: String
        let ui: String
        let said: String
        let got: String
    }

    struct OwnCase: Decodable {
        let name: String
        let examples: [[String]]
        let trial: [String]?
        let starter: [String]?
        let expected: [String]?
    }

    struct StarterCase: Decodable {
        let name: String
        let starter: String?
        let instruction: String
        let sample: String?
    }

    struct TriedCase: Decodable {
        let name: String
        let examples: [[String]]
        let starter: [String]?
        let expected: [String]?
    }

    struct File: Decodable {
        let tried: [TriedCase]
        let translations: [TranslationCase]
        let own: [OwnCase]
        let starters: [StarterCase]
    }

    static func cases() throws -> File {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/mode-sample-cases.json"))
        return try JSONDecoder().decode(File.self, from: data)
    }

    /// The sentence in `language`, as a translation into it shows it.
    private static func sentence(_ language: String) throws -> String {
        let code = language == "zh" ? "zh-Hans" : language
        let ui = try #require(AppLanguage(rawValue: language == "en" ? "de" : "en"))
        return ModeSamples.translation(into: code, ui: ui).got
    }

    @Test func translationsFollowSharedCases() throws {
        var all = Set<String>()
        for language in AppLanguage.supported { all.insert(try Self.sentence(language.rawValue)) }
        #expect(all.count == AppLanguage.supported.count)
        for item in try Self.cases().translations {
            let ui = try #require(AppLanguage(rawValue: item.ui), "\(item.name)")
            let sample = ModeSamples.translation(into: item.target, ui: ui)
            let said = try Self.sentence(item.said)
            let got = try Self.sentence(item.got)
            #expect(sample.said == said, "\(item.name)")
            #expect(sample.got == got, "\(item.name)")
            #expect(sample.said != sample.got, "\(item.name)")
        }
    }

    @Test func ownModesFollowSharedCases() throws {
        for item in try Self.cases().own {
            let trial = item.trial.map { ModeExample(said: $0[0], wanted: $0[1]) }
            let starter = item.starter.map { ModeSample(said: $0[0], got: $0[1]) }
            let sample = ModeSamples.own(examples: item.examples.map { ModeExample(said: $0[0], wanted: $0[1]) }, trial: trial,
                                         starter: starter)
            #expect(sample.map { [$0.said, $0.got] } == item.expected, "\(item.name)")
        }
        #expect(ModeSamples.own(examples: nil, trial: nil, starter: nil) == nil)
    }

    /// 4.0: whole, on the stage.
    @Test func triedModesFollowSharedCases() throws {
        for item in try Self.cases().tried {
            let starter = item.starter.map { ModeSample(said: $0[0], got: $0[1]) }
            let sample = ModeSamples.tried(examples: item.examples.map { ModeExample(said: $0[0], wanted: $0[1]) }, starter: starter)
            #expect(sample.map { [$0.said, $0.got] } == item.expected, "\(item.name)")
        }
        #expect(ModeSamples.tried(examples: nil, starter: nil) == nil)
    }

    /// WO-223: a line of its own each, so the last one always has its place.
    @Test func aResultsLinesFollowSharedCases() throws {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/mode-sample-cases.json"))
        let file = try #require(try JSONSerialization.jsonObject(with: data) as? [String: Any])
        for item in try #require(file["lines"] as? [[String: Any]]) {
            let got = try #require(item["got"] as? String)
            let lines = ModeSamples.lines(of: got)
            let expected = try #require(item["lines"] as? [[Any]])
            #expect(lines.map(\.text) == expected.compactMap { $0[0] as? String }, "\(got)")
            #expect(lines.map(\.limit) == expected.compactMap { $0[1] as? Int }, "\(got)")
        }
    }

    /// WO-223: a mode made from a starter keeps its sample once its instruction is another, after it's read again too.
    @Test func aModeKeepsItsStartersSample() throws {
        let starters = CustomModes.starters
        #expect(starters.map(\.id) == ["email", "bullets", "meeting", "formal", "prompt", "commit"])
        for item in try Self.cases().starters {
            var instruction = item.instruction
            if instruction.hasPrefix("=") {
                instruction = try #require(starters.first { $0.id == item.instruction.dropFirst() }).instruction
            }
            let mode = CustomMode(id: "x", name: "X", instruction: instruction, starter: item.starter)
            let wanted = starters.first { $0.id == item.sample }.map { ModeSample(said: $0.said, got: $0.wanted) }
            #expect(ModeSamples.starter(of: mode) == wanted, "\(item.name)")
        }
        for starter in starters {
            let made = CustomMode(id: "x", name: starter.name, instruction: starter.instruction)
            // Its name alone changes nothing; the first letter typed in the instruction notes it, the next ones leave it.
            #expect(CustomModes.edited(made, name: "Another", instruction: starter.instruction, existing: [made]).mode.starter == nil)
            let first = CustomModes.edited(made, name: starter.name, instruction: starter.instruction + " B", existing: [made]).mode
            let edited = CustomModes.edited(first, name: starter.name, instruction: "Do something else.", existing: [first]).mode
            #expect(edited.starter == starter.id)
            let read = CustomModes.decode(CustomModes.encode([edited])).modes
            #expect(read == [edited])
            #expect(ModeSamples.starter(of: edited) == ModeSample(said: starter.said, got: starter.wanted))
        }
        let own = CustomMode(id: "x", name: "X", instruction: "Do as I say.")
        #expect(CustomModes.edited(own, name: "X", instruction: starters[0].instruction, existing: [own]).mode.starter == nil)
    }

    /// A mode made from a starter has its sample while its instruction is the starter's, in every language.
    @Test func startersHaveASample() throws {
        for language in AppLanguage.supported {
            try inLanguage(language) {
                for starter in CustomModes.starters {
                    let sample = try #require(ModeSamples.starter(for: " \(starter.instruction)\n"), "\(language) \(starter.name)")
                    #expect(sample == ModeSample(said: starter.said, got: starter.wanted))
                    // Whole on the page: said on a line, the result on three.
                    let shown = try #require(ModeSamples.own(examples: nil, trial: nil, starter: sample))
                    #expect(shown.said == starter.said && !shown.got.hasSuffix("…"), "\(language) \(starter.name)")
                }
                #expect(ModeSamples.starter(for: CustomModes.starters[0].instruction + " Be brief.") == nil)
                #expect(ModeSamples.edit.selected != nil && ModeSamples.ask.selected == nil)
            }
        }
        #expect(ModeSamples.starter(for: "") == nil)
    }
}
